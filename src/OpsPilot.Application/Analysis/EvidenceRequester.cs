using System.Text.RegularExpressions;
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
using OpsPilot.Domain.Evidence;
using OpsPilot.Domain.Investigations;
using OpsPilot.Integrations.Abstractions;

namespace OpsPilot.Application.Analysis;

// Lets the AI ask for more evidence before it writes the report. A failed call, answer or query only ends the asking.
public sealed partial class EvidenceRequester
{
    // More than this in one answer is not stored, so that a broken answer cannot fill the table.
    private const int MaximumStoredPerRound = 20;

    // Redaction costs time for every character, and no honest field is this long.
    private const int MaximumFieldLength = 4000;

    private static readonly TimeSpan ShortestCall = TimeSpan.FromSeconds(30);

    private readonly InvestigationContextBuilder _contextBuilder;
    private readonly AnalysisCalls _calls;
    private readonly IAnalysisRepository _analyses;
    private readonly IEvidenceRepository _evidence;
    private readonly EvidenceCollector _collector;
    private readonly AIProviderConnector _connector;
    private readonly IJobQueue _jobQueue;
    private readonly SensitiveDataRedactor _redactor;
    private readonly EvidenceRequestOptions _options;
    private readonly IntegrationLimits _integrationLimits;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<EvidenceRequester> _logger;

    public EvidenceRequester(
        InvestigationContextBuilder contextBuilder,
        AnalysisCalls calls,
        IAnalysisRepository analyses,
        IEvidenceRepository evidence,
        EvidenceCollector collector,
        AIProviderConnector connector,
        IJobQueue jobQueue,
        SensitiveDataRedactor redactor,
        EvidenceRequestOptions options,
        IntegrationLimits integrationLimits,
        TimeProvider timeProvider,
        ILogger<EvidenceRequester> logger
    )
    {
        this._contextBuilder = contextBuilder;
        this._calls = calls;
        this._analyses = analyses;
        this._evidence = evidence;
        this._collector = collector;
        this._connector = connector;
        this._jobQueue = jobQueue;
        this._redactor = redactor;
        this._options = options;
        this._integrationLimits = integrationLimits;
        this._timeProvider = timeProvider;
        this._logger = logger;
    }

    // The available time ends early enough for the report and its correction.
    public async Task<AITokens> RunAsync(
        InvestigationDetails investigation,
        ClaimedJob job,
        AIProviderConnection connection,
        AIProviderLimits limits,
        int characters,
        TimeSpan available,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(investigation);
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(limits);

        var used = new AITokens(null, null);
        // A further analysis compares providers, so all of them must see the same evidence.
        if (job.Type != JobType.AnalyzeInvestigation)
        {
            return used;
        }

        long started = this._timeProvider.GetTimestamp();
        // Counted from the stored calls, so that neither a new attempt nor a retry by the user gives more rounds.
        int round = (await this._analyses.ListRequestsAsync(job.WorkspaceId, job.InvestigationId, cancellationToken))
            .Count(x => x.Purpose == AnalysisRequestPurpose.EvidenceRequests);
        while (++round <= this._options.MaximumRounds && await this._calls.MayRequestEvidenceAsync(job, cancellationToken))
        {
            TimeSpan left = available
                - this._timeProvider.GetElapsedTime(started)
                - TimeSpan.FromSeconds(this._options.CollectionTimeLimitSeconds);
            if (left < ShortestCall)
            {
                this.LogNoTime(job.InvestigationId, round);
                return used;
            }

            var timeout = TimeSpan.FromSeconds(Math.Min(limits.TimeoutSeconds, left.TotalSeconds));
            (bool goOn, AITokens tokens) = await this.RunRoundAsync(
                investigation,
                job,
                connection,
                new Call(round, characters, timeout, limits.MaximumOutputTokens),
                cancellationToken
            );
            used = used.Plus(tokens.Input, tokens.Output);
            if (!goOn)
            {
                return used;
            }
        }

        return used;
    }

    private async Task<(bool GoOn, AITokens Used)> RunRoundAsync(
        InvestigationDetails investigation,
        ClaimedJob job,
        AIProviderConnection connection,
        Call call,
        CancellationToken cancellationToken
    )
    {
        var none = new AITokens(null, null);
        IReadOnlyList<EvidenceRequest> earlier =
            await this._evidence.ListRequestsAsync(job.WorkspaceId, job.InvestigationId, cancellationToken);
        int remaining = this._options.MaximumRequests - earlier.Count(x => x.Outcome != EvidenceRequestOutcome.Rejected);
        IReadOnlyList<EvidenceSignal> signals =
            await this._collector.ListRequestableSignalsAsync(investigation, cancellationToken);
        QueryTimeRange window = this.Window(investigation);
        if (remaining <= 0 || signals.Count == 0 || window.Duration <= TimeSpan.Zero)
        {
            return (false, none);
        }

        var allowance = new EvidenceAllowance(
            signals,
            window.Start,
            window.End,
            Math.Min(remaining, this._options.MaximumRequestsPerRound),
            this._options.MaximumItemsPerRequest
        );
        InvestigationContext context = await this._contextBuilder.BuildAsync(
            investigation,
            call.Characters
                - EvidenceRequestPrompt.Instructions.Length
                - EvidenceRequestPrompt.ResponseSchema.Length,
            cancellationToken,
            allowance
        );
        if (context.EvidenceIds.Count == 0)
        {
            return (false, none);
        }

        if (this._connector.Connect(connection, call.Timeout, call.MaximumOutputTokens).Value is not IAIProvider provider)
        {
            return (false, none);
        }

        var origin = new AnalysisOrigin(
            provider.Name,
            provider.Model,
            EvidenceRequestPrompt.Version,
            connection.Id,
            connection.Name
        );
        if (!await this._calls.RecordAsync(
            job, AnalysisRequestPurpose.EvidenceRequests, origin, context.Json, context, cancellationToken))
        {
            return (false, none);
        }

        // Asked again right before the call: the workspace may have withdrawn it in the meantime.
        if (await this._calls.ReadAllowedAsync(job, cancellationToken) is not AIProviderConnection current
            || current.BaseUrl != connection.BaseUrl
            || !await this._calls.MayRequestEvidenceAsync(job, cancellationToken))
        {
            return (false, none);
        }

        Result<AICompletion> answer = await provider.CompleteAsync(
            new AIRequest(EvidenceRequestPrompt.Instructions, [new(AIRole.User, context.Json)], EvidenceRequestPrompt.ResponseSchema),
            cancellationToken
        );
        if (answer is not AICompletion completion)
        {
            this.LogFailed(job.InvestigationId, call.Round, (answer.Value as Error)?.Code ?? "no answer");
            return (false, none);
        }

        var used = new AITokens(completion.InputTokens, completion.OutputTokens);
        if (completion.FinishReason != AIFinishReason.Completed
            || completion.Text.Length > (long)call.MaximumOutputTokens * InvestigationAnalyzer.MaximumCharactersPerToken
            || EvidenceRequestReader.Read(completion.Text, MaximumStoredPerRound) is not { } requested)
        {
            this.LogFailed(job.InvestigationId, call.Round, "the answer could not be used");
            return (false, used);
        }

        if (requested.DroppedCount > 0)
        {
            this.LogDropped(job.InvestigationId, call.Round, requested.DroppedCount);
        }

        if (requested.Items.Count == 0)
        {
            return (false, used);
        }

        List<CollectedRequest> collected =
            await this.CollectAsync(investigation, job, call.Round, allowance, requested.Items, earlier, cancellationToken);

        return (await this.SaveAsync(job, collected, cancellationToken), used);
    }

    private async Task<List<CollectedRequest>> CollectAsync(
        InvestigationDetails investigation,
        ClaimedJob job,
        int round,
        EvidenceAllowance allowance,
        IReadOnlyList<RequestedEvidence> requested,
        IReadOnlyList<EvidenceRequest> earlier,
        CancellationToken cancellationToken
    )
    {
        using var timeLimit = new CancellationTokenSource(
            TimeSpan.FromSeconds(this._options.CollectionTimeLimitSeconds),
            this._timeProvider
        );
        using var queries = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeLimit.Token);
        HashSet<(string?, string?, DateTimeOffset?, DateTimeOffset?)> asked =
        [
            .. earlier
                .Where(x => x.Outcome is EvidenceRequestOutcome.Collected or EvidenceRequestOutcome.NoData)
                .Select(x => (x.Signal, x.ServiceName, x.From, x.To)),
        ];
        List<CollectedRequest> collected = [];
        Dictionary<Guid, Error> stopped = [];
        int accepted = 0;
        foreach (RequestedEvidence request in requested)
        {
            DateTimeOffset now = this._timeProvider.GetUtcNow();
            var key = new EvidenceRequestKey(
                Guid.CreateVersion7(now), job.WorkspaceId, job.InvestigationId, job.Id, round, collected.Count + 1);
            // The AI repeats text from the telemetry, so its words can contain a secret.
            RequestedEvidence safe = request with
            {
                Signal = this.Redact(request.Signal),
                ServiceName = this.Redact(request.ServiceName),
                Reason = this.Redact(request.Reason),
            };
            Error? problem = Check(request, safe, allowance, this._integrationLimits);
            if (problem is null && accepted >= allowance.MaximumRequests)
            {
                problem = EvidenceRequestErrors.LimitReached;
            }

            if (problem is null && !asked.Add((safe.Signal, safe.ServiceName, safe.From, safe.To)))
            {
                problem = EvidenceRequestErrors.Duplicate;
            }

            // Asked again before every query, so that switching it off works at once.
            if (problem is null && !await this._calls.MayRequestEvidenceAsync(job, cancellationToken))
            {
                problem = EvidenceRequestErrors.SwitchedOff;
            }

            CollectedRequest result;
            if (problem is not null)
            {
                result = new CollectedRequest(EvidenceRequest.Rejected(key, safe, problem, now), []);
            }
            else
            {
                accepted++;
                result = await this._collector.CollectRequestedAsync(
                    investigation,
                    key,
                    safe,
                    allowance.Signals.Single(x => x.ToString() == request.Signal),
                    new QueryTimeRange(safe.From!.Value, safe.To!.Value),
                    this._options,
                    stopped,
                    queries.Token,
                    cancellationToken
                );
            }

            this.LogRequest(
                job.InvestigationId, round, key.Position, result.Request.Outcome, result.Items.Count, result.Request.ErrorCode);
            collected.Add(result);
        }

        return collected;
    }

    private static Error? Check(RequestedEvidence request, RequestedEvidence safe, EvidenceAllowance allowance, IntegrationLimits limits)
    {
        if (!allowance.Signals.Any(x => x.ToString() == request.Signal))
        {
            return EvidenceRequestErrors.UnknownSignal;
        }

        // A name that the redaction changed contains a secret and must not reach a query.
        if (string.IsNullOrWhiteSpace(request.ServiceName)
            || request.ServiceName.Length > Investigation.ServiceNameMaxLength
            || request.ServiceName.Any(char.IsControl)
            || request.ServiceName != safe.ServiceName)
        {
            return EvidenceRequestErrors.InvalidService;
        }

        return request is { From: { } from, To: { } to }
            && from < to
            && from >= allowance.Earliest
            && to <= allowance.Latest
            && to - from <= TimeSpan.FromHours(limits.MaximumQueryRangeHours)
                ? null
                : EvidenceRequestErrors.InvalidTimeRange;
    }

    private async Task<bool> SaveAsync(ClaimedJob job, List<CollectedRequest> collected, CancellationToken cancellationToken)
    {
        bool saved = false;
        JobWriteResult write = await this._jobQueue.WriteAsync(
            job,
            subject =>
            {
                saved = subject.Investigation is { Status: InvestigationStatus.Analyzing, CancellationRequestedAt: null };
                if (saved)
                {
                    foreach (CollectedRequest request in collected)
                    {
                        this._evidence.Add(request.Request, request.Items);
                    }
                }

                return JobDisposition.Keep;
            },
            this._timeProvider.GetUtcNow(),
            cancellationToken
        );

        return write.LeaseHeld && saved;
    }

    // Whole seconds, because the AI copies these times and the comparison is exact.
    private QueryTimeRange Window(InvestigationDetails investigation)
    {
        DateTimeOffset now = this._timeProvider.GetUtcNow();
        DateTimeOffset end = investigation.To < now ? investigation.To : now;

        return new QueryTimeRange(
            WholeSeconds(investigation.From.AddMinutes(-this._options.MaximumLookbackMinutes)),
            WholeSeconds(end)
        );
    }

    private static DateTimeOffset WholeSeconds(DateTimeOffset time) =>
        new(time.UtcTicks - time.UtcTicks % TimeSpan.TicksPerSecond, TimeSpan.Zero);

    private string? Redact(string? value)
    {
        if (value is null)
        {
            return null;
        }

        if (value.Length > MaximumFieldLength)
        {
            return SensitiveDataRedactor.Mask;
        }

        try
        {
            return this._redactor.Redact(StorableText.Cut(value, int.MaxValue));
        }
        catch (RegexMatchTimeoutException)
        {
            return SensitiveDataRedactor.Mask;
        }
    }

    private sealed record Call(int Round, int Characters, TimeSpan Timeout, int MaximumOutputTokens);

    [LoggerMessage(
        LogLevel.Information,
        "Evidence request {Round}.{Position} of the AI for investigation {InvestigationId}: outcome {Outcome}, {ItemCount} item(s), error {ErrorCode}."
    )]
    private partial void LogRequest(
        Guid investigationId,
        int round,
        int position,
        EvidenceRequestOutcome outcome,
        int itemCount,
        string? errorCode
    );

    [LoggerMessage(
        LogLevel.Warning,
        "Round {Round} of evidence requests for investigation {InvestigationId} failed: {Reason}. The report is written without it."
    )]
    private partial void LogFailed(Guid investigationId, int round, string reason);

    [LoggerMessage(
        LogLevel.Warning,
        "No time for round {Round} of evidence requests for investigation {InvestigationId}. Raise BackgroundJobs:AnalysisTimeLimitSeconds or lower the timeout of the provider."
    )]
    private partial void LogNoTime(Guid investigationId, int round);

    [LoggerMessage(
        LogLevel.Warning,
        "The AI asked for too much for investigation {InvestigationId} in round {Round}: {DroppedCount} request(s) were neither run nor stored."
    )]
    private partial void LogDropped(Guid investigationId, int round, int droppedCount);
}
