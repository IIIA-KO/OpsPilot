using Microsoft.Extensions.Logging;
using OpsPilot.AI.Abstractions;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.AIProviders;
using OpsPilot.Application.Evidence;
using OpsPilot.Application.Investigations;
using OpsPilot.Application.Jobs;
using OpsPilot.Application.Security;
using OpsPilot.Domain;
using OpsPilot.Domain.AIProviders;
using OpsPilot.Domain.Analysis;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Analysis;

public sealed partial class InvestigationAnalyzer
{
    private const int MaximumCalls = 2;
    private const int MaximumReportedProblems = 20;

    // A low estimate: identifiers and numbers, which fill the evidence, need more tokens than prose.
    private const int CharactersPerToken = 2;

    // A high estimate, so that only a server that ignores the output limit exceeds it.
    internal const int MaximumCharactersPerToken = 8;

    private readonly InvestigationContextBuilder _contextBuilder;
    private readonly IAnalysisRepository _repository;
    private readonly AnalysisCalls _calls;
    private readonly EvidenceRequester _requester;
    private readonly AIProviderConnector _connector;
    private readonly AILimits _limits;
    private readonly JobOptions _jobOptions;
    private readonly SensitiveDataRedactor _redactor;
    private readonly AnalysisSlots _slots;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<InvestigationAnalyzer> _logger;

    public InvestigationAnalyzer(
        InvestigationContextBuilder contextBuilder,
        IAnalysisRepository repository,
        AnalysisCalls calls,
        EvidenceRequester requester,
        AIProviderConnector connector,
        AILimits limits,
        JobOptions jobOptions,
        SensitiveDataRedactor redactor,
        AnalysisSlots slots,
        TimeProvider timeProvider,
        ILogger<InvestigationAnalyzer> logger
    )
    {
        this._contextBuilder = contextBuilder;
        this._repository = repository;
        this._calls = calls;
        this._requester = requester;
        this._connector = connector;
        this._limits = limits;
        this._jobOptions = jobOptions;
        this._redactor = redactor;
        this._slots = slots;
        this._timeProvider = timeProvider;
        this._logger = logger;
    }

    public async Task<Result<InvestigationResult>> AnalyzeAsync(
        InvestigationDetails investigation,
        ClaimedJob job,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(investigation);
        ArgumentNullException.ThrowIfNull(job);

        long started = this._timeProvider.GetTimestamp();
        Result<AIProviderConnection> allowed = await this._calls.ReadAllowedAsync(job, cancellationToken);
        if (allowed is not AIProviderConnection waiting)
        {
            return (Error)allowed.Value!;
        }

        // Leaves enough of the job's time for the analysis and its correction.
        var timeout = TimeSpan.FromSeconds(waiting.Limits.CappedAt(this._limits.PerProvider).TimeoutSeconds);
        TimeSpan spare = TimeSpan.FromSeconds(this._jobOptions.AnalysisTimeLimitSeconds) - MaximumCalls * timeout;

        // Taken first: consent withdrawn during the wait must count, and nothing may be recorded as sent before.
        if (!await this._slots.TryTakeAsync(spare > TimeSpan.Zero ? spare : TimeSpan.Zero, cancellationToken))
        {
            return job.Attempts < job.MaxAttempts
                ? throw new TransientJobException(AIProviderErrors.Busy.Description) { RetryAfter = timeout }
                : AIProviderErrors.Busy;
        }

        try
        {
            return await this.AnalyzeWithSlotAsync(investigation, job, started, cancellationToken);
        }
        finally
        {
            this._slots.Release();
        }
    }

    private async Task<Result<InvestigationResult>> AnalyzeWithSlotAsync(
        InvestigationDetails investigation,
        ClaimedJob job,
        long started,
        CancellationToken cancellationToken
    )
    {
        Result<AIProviderConnection> allowed = await this._calls.ReadAllowedAsync(job, cancellationToken);
        if (allowed is not AIProviderConnection connection)
        {
            return (Error)allowed.Value!;
        }

        AIProviderLimits limits = connection.Limits.CappedAt(this._limits.PerProvider);
        Result<IAIProvider> connected = this._connector.Connect(
            connection,
            TimeSpan.FromSeconds(limits.TimeoutSeconds),
            limits.MaximumOutputTokens
        );
        if (connected.Value is not IAIProvider provider)
        {
            return (Error)connected.Value!;
        }

        int characters = limits.MaximumInputTokens * CharactersPerToken;
        long asked = this._timeProvider.GetTimestamp();
        AITokens used = await this._requester.RunAsync(
            investigation,
            job,
            connection,
            limits,
            characters,
            TimeSpan.FromSeconds(this._jobOptions.AnalysisTimeLimitSeconds - MaximumCalls * limits.TimeoutSeconds)
                - this._timeProvider.GetElapsedTime(started),
            cancellationToken
        );

        int budget = characters
            - AnalysisPrompt.Instructions.Length
            - AnalysisPrompt.ResponseSchema.Length;
        InvestigationContext context = await this._contextBuilder.BuildAsync(investigation, budget, cancellationToken);
        if (context.EvidenceIds.Count == 0)
        {
            return context.TotalEvidenceCount == 0 ? AnalysisErrors.NoEvidence : AnalysisErrors.ContextTooSmall;
        }

        var origin = new AnalysisOrigin(
            provider.Name,
            provider.Model,
            AnalysisPrompt.Version,
            connection.Id,
            connection.Name
        );
        if (!await this._calls.RecordAsync(
            job, AnalysisRequestPurpose.Analysis, origin, context.Json, context, cancellationToken))
        {
            // The write that ends the job sees the cancellation or the lost lease and settles it.
            return InvestigationErrors.ProcessingInterrupted;
        }

        var target = new Target(provider, connection.BaseUrl, limits.MaximumOutputTokens, origin, used, asked);
        Result<InvestigationResult> result = await this.AskAsync(target, context, job, cancellationToken);
        if (result is Error error && IsRetried(error, job))
        {
            throw new TransientJobException(error.Description) { RetryAfter = (error as ThrottledError)?.RetryAfter };
        }

        return result;
    }

    // A slow model would hold the job slot again for minutes, and the user can start another run.
    private static bool IsRetried(Error error, ClaimedJob job) =>
        AIProviderErrors.IsTransient(error)
        && job.Attempts < job.MaxAttempts
        && (job.Type != JobType.ReanalyzeInvestigation || error.Code != AIProviderErrors.Timeout.Code);

    private async Task<Result<InvestigationResult>> AskAsync(
        Target target,
        InvestigationContext context,
        ClaimedJob job,
        CancellationToken cancellationToken
    )
    {
        List<AIMessage> messages = [new(AIRole.User, context.Json)];
        AITokens used = target.Used;

        for (int call = 1; ; call++)
        {
            // Asked again right before every call: the workspace may have withdrawn it in the meantime.
            Result<AIProviderConnection> allowed = await this._calls.ReadAllowedAsync(job, cancellationToken);
            if (allowed is not AIProviderConnection current)
            {
                return (Error)allowed.Value!;
            }

            if (current.BaseUrl != target.BaseUrl)
            {
                return AnalysisErrors.ProviderChanged;
            }

            Result<AICompletion> answer = await target.Provider.CompleteAsync(
                new AIRequest(AnalysisPrompt.Instructions, messages, AnalysisPrompt.ResponseSchema),
                cancellationToken
            );
            if (answer is Error error)
            {
                return error;
            }

            if (answer is not AICompletion completion)
            {
                return AIProviderErrors.InvalidResponse;
            }

            used = used.Plus(completion.InputTokens, completion.OutputTokens);

            switch (completion.FinishReason)
            {
                case AIFinishReason.Truncated:
                    return AnalysisErrors.Truncated;
                case AIFinishReason.Refused:
                    return AnalysisErrors.Refused;
                default:
                    break;
            }

            bool isTooLong = completion.Text.Length > (long)target.MaximumOutputTokens * MaximumCharactersPerToken;
            CheckedReport read = isTooLong
                ? new CheckedReport(null, ["$: is longer than the output limit"])
                : AnalysisReportReader.Read(completion.Text, context);
            if (read.Report is { } answered)
            {
                AnalysisReport report = ConfidenceLimits.Apply(answered, context);
                IReadOnlyList<InvestigationResult> earlier =
                    await this._repository.ListResultsAsync(job.WorkspaceId, job.InvestigationId, cancellationToken);

                return new InvestigationResult(
                    job.WorkspaceId,
                    job.InvestigationId,
                    // Safe, because an investigation has at most one active job.
                    earlier.Select(x => x.Version).DefaultIfEmpty().Max() + 1,
                    target.Origin,
                    report.SchemaVersion,
                    AnalysisReportReader.Serialize(report, this._redactor),
                    new AnalysisUsage(used.Input, used.Output, this._timeProvider.GetElapsedTime(target.Started)),
                    new EvidenceCoverage(context.EvidenceIds.Count, context.TotalEvidenceCount),
                    this._timeProvider.GetUtcNow()
                );
            }

            this.LogRejected(
                job.InvestigationId,
                call,
                read.Problems.Count,
                string.Join("; ", read.Problems.Take(MaximumReportedProblems))
            );
            if (call == MaximumCalls || isTooLong || string.IsNullOrWhiteSpace(completion.Text))
            {
                return AnalysisErrors.InvalidOutput;
            }

            messages.Add(new AIMessage(AIRole.Assistant, completion.Text));
            messages.Add(new AIMessage(AIRole.User, Correction(read.Problems)));
        }
    }

    private static string Correction(IReadOnlyList<string> problems) =>
        "Your answer was rejected. Return the complete corrected JSON, with no other text. Problems:\n"
        + string.Join('\n', problems.Take(MaximumReportedProblems).Select(x => $"- {x}"));

    private sealed record Target(
        IAIProvider Provider,
        string BaseUrl,
        int MaximumOutputTokens,
        AnalysisOrigin Origin,
        AITokens Used,
        long Started
    );

    [LoggerMessage(
        LogLevel.Warning,
        "Answer {Call} of the AI provider for investigation {InvestigationId} was rejected with {ProblemCount} problem(s): {Problems}"
    )]
    private partial void LogRejected(Guid investigationId, int call, int problemCount, string problems);
}
