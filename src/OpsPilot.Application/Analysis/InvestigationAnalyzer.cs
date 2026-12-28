using Microsoft.Extensions.Logging;
using OpsPilot.AI.Abstractions;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Evidence;
using OpsPilot.Application.Investigations;
using OpsPilot.Application.Jobs;
using OpsPilot.Domain;
using OpsPilot.Domain.Analysis;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Analysis;

public sealed partial class InvestigationAnalyzer
{
    private const int FirstVersion = 1;
    private const int MaximumCalls = 2;
    private const int MaximumReportedProblems = 20;

    // A low estimate: identifiers and numbers, which fill the evidence, need more tokens than prose.
    private const int CharactersPerToken = 2;

    // A high estimate, so that only a server that ignores the output limit exceeds it.
    private const int MaximumCharactersPerToken = 8;

    private readonly InvestigationContextBuilder _contextBuilder;
    private readonly IAnalysisRepository _repository;
    private readonly IWorkspaceAISettings _settings;
    private readonly IJobQueue _jobQueue;
    private readonly AIProviderOptions _options;
    private readonly AnalysisSlots _slots;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<InvestigationAnalyzer> _logger;
    private readonly IAIProvider? _provider;

    public InvestigationAnalyzer(
        InvestigationContextBuilder contextBuilder,
        IAnalysisRepository repository,
        IWorkspaceAISettings settings,
        IJobQueue jobQueue,
        AIProviderOptions options,
        AnalysisSlots slots,
        TimeProvider timeProvider,
        ILogger<InvestigationAnalyzer> logger,
        IAIProvider? provider = null
    )
    {
        this._contextBuilder = contextBuilder;
        this._repository = repository;
        this._settings = settings;
        this._jobQueue = jobQueue;
        this._options = options;
        this._slots = slots;
        this._timeProvider = timeProvider;
        this._logger = logger;
        this._provider = provider;
    }

    public async Task<Result<InvestigationResult>> AnalyzeAsync(
        InvestigationDetails investigation,
        ClaimedJob job,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(investigation);
        ArgumentNullException.ThrowIfNull(job);

        if (this._provider is not { } provider)
        {
            return AnalysisErrors.NotConfigured;
        }

        // Taken first: consent withdrawn during the wait must count, and nothing may be recorded as sent before.
        if (!await this._slots.TryTakeAsync(cancellationToken))
        {
            return job.Attempts < job.MaxAttempts
                ? throw new TransientJobException(AIProviderErrors.Busy.Description)
                {
                    RetryAfter = TimeSpan.FromSeconds(this._options.TimeoutSeconds),
                }
                : AIProviderErrors.Busy;
        }

        try
        {
            return await this.AnalyzeAsync(provider, investigation, job, cancellationToken);
        }
        finally
        {
            this._slots.Release();
        }
    }

    private async Task<Result<InvestigationResult>> AnalyzeAsync(
        IAIProvider provider,
        InvestigationDetails investigation,
        ClaimedJob job,
        CancellationToken cancellationToken
    )
    {
        if (!await this._settings.IsAnalysisEnabledAsync(job.WorkspaceId, cancellationToken))
        {
            return AnalysisErrors.NotEnabled;
        }

        int budget = this._options.MaximumInputTokens * CharactersPerToken
            - AnalysisPrompt.Instructions.Length
            - AnalysisPrompt.ResponseSchema.Length;
        InvestigationContext context = await this._contextBuilder.BuildAsync(investigation, budget, cancellationToken);
        if (context.EvidenceIds.Count == 0)
        {
            return context.TotalEvidenceCount == 0 ? AnalysisErrors.NoEvidence : AnalysisErrors.ContextTooSmall;
        }

        var origin = new AnalysisOrigin(provider.Name, provider.Model, AnalysisPrompt.Version);
        if (!await this.RecordAsync(job, origin, context, cancellationToken))
        {
            // The write that ends the job sees the cancellation or the lost lease and settles it.
            return InvestigationErrors.ProcessingInterrupted;
        }

        Result<InvestigationResult> result = await this.AskAsync(provider, origin, context, job, cancellationToken);
        if (result is Error error && AIProviderErrors.IsTransient(error) && job.Attempts < job.MaxAttempts)
        {
            throw new TransientJobException(error.Description) { RetryAfter = (error as ThrottledError)?.RetryAfter };
        }

        return result;
    }

    private async Task<Result<InvestigationResult>> AskAsync(
        IAIProvider provider,
        AnalysisOrigin origin,
        InvestigationContext context,
        ClaimedJob job,
        CancellationToken cancellationToken
    )
    {
        long started = this._timeProvider.GetTimestamp();
        List<AIMessage> messages = [new(AIRole.User, context.Json)];
        int? inputTokens = null;
        int? outputTokens = null;

        for (int call = 1; ; call++)
        {
            // Asked again right before every call: the workspace may have withdrawn it in the meantime.
            if (!await this._settings.IsAnalysisEnabledAsync(job.WorkspaceId, cancellationToken))
            {
                return AnalysisErrors.NotEnabled;
            }

            Result<AICompletion> answer = await provider.CompleteAsync(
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

            inputTokens = Sum(inputTokens, completion.InputTokens);
            outputTokens = Sum(outputTokens, completion.OutputTokens);

            switch (completion.FinishReason)
            {
                case AIFinishReason.Truncated:
                    return AnalysisErrors.Truncated;
                case AIFinishReason.Refused:
                    return AnalysisErrors.Refused;
                default:
                    break;
            }

            bool isTooLong = completion.Text.Length > (long)this._options.MaximumOutputTokens * MaximumCharactersPerToken;
            CheckedReport read = isTooLong
                ? new CheckedReport(null, ["$: is longer than the output limit"])
                : AnalysisReportReader.Read(completion.Text, context);
            if (read.Report is { } answered)
            {
                AnalysisReport report = ConfidenceLimits.Apply(answered, context);

                return new InvestigationResult(
                    job.WorkspaceId,
                    job.InvestigationId,
                    FirstVersion,
                    origin,
                    report.SchemaVersion,
                    AnalysisReportReader.Serialize(report),
                    new AnalysisUsage(inputTokens, outputTokens, this._timeProvider.GetElapsedTime(started)),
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

    // Saved before anything is sent, so that a crash or a failed call cannot hide what left the server.
    private async Task<bool> RecordAsync(
        ClaimedJob job,
        AnalysisOrigin origin,
        InvestigationContext context,
        CancellationToken cancellationToken
    )
    {
        DateTimeOffset now = this._timeProvider.GetUtcNow();
        bool recorded = false;
        JobWriteResult write = await this._jobQueue.WriteAsync(
            job,
            investigation =>
            {
                recorded = investigation is { Status: InvestigationStatus.Analyzing, CancellationRequestedAt: null };
                if (recorded)
                {
                    this._repository.Add(new AnalysisRequest(
                        job.WorkspaceId,
                        job.InvestigationId,
                        job.Id,
                        origin,
                        context.Json,
                        context.EvidenceIds,
                        now
                    ));
                }

                return JobDisposition.Keep;
            },
            now,
            cancellationToken
        );

        return write.LeaseHeld && recorded;
    }

    private static string Correction(IReadOnlyList<string> problems) =>
        "Your answer was rejected. Return the complete corrected JSON, with no other text. Problems:\n"
        + string.Join('\n', problems.Take(MaximumReportedProblems).Select(x => $"- {x}"));

    private static int? Sum(int? total, int? value) => value is null ? total : (total ?? 0) + value;

    [LoggerMessage(
        LogLevel.Warning,
        "Answer {Call} of the AI provider for investigation {InvestigationId} was rejected with {ProblemCount} problem(s): {Problems}"
    )]
    private partial void LogRejected(Guid investigationId, int call, int problemCount, string problems);
}
