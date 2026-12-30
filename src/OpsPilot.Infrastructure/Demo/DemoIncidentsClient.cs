using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Demo;
using OpsPilot.Domain;
using OpsPilot.Domain.Investigations;
using OpsPilot.Infrastructure.Http;

namespace OpsPilot.Infrastructure.Demo;

// The address comes from the operator, never from a request, so the SSRF policy of integrations does not apply.
internal sealed partial class DemoIncidentsClient : IDemoIncidents, IDisposable
{
    private const int MaximumResponseBytes = 256 * 1024;
    private const int MaximumItems = 20;
    private const int NameMaxLength = 200;
    private const int ServiceMaxLength = 100;
    private const int SummaryMaxLength = 500;
    private const int ExplanationMaxLength = 4000;
    private const int MessageMaxLength = 2000;

    private static readonly TimeSpan CacheLifetime = TimeSpan.FromSeconds(2);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.Strict,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    private readonly HttpClient _client;
    private readonly DemoOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<DemoIncidentsClient> _logger;
    private readonly Lock _gate = new();
    private Task<Cached>? _cached;

    public DemoIncidentsClient(DemoOptions options, TimeProvider timeProvider, ILogger<DemoIncidentsClient> logger)
    {
        this._options = options;
        this._timeProvider = timeProvider;
        this._logger = logger;
        this._client = new HttpClient(new SocketsHttpHandler
        {
            UseProxy = false,
            AllowAutoRedirect = false,
            UseCookies = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            ConnectTimeout = TimeSpan.FromSeconds(options.RequestTimeoutSeconds),
        })
        {
            Timeout = Timeout.InfiniteTimeSpan,
        };
    }

    public async Task<Result<DemoState>> GetStateAsync(CancellationToken cancellationToken)
    {
        Task<Cached> read;
        lock (this._gate)
        {
            if (this._cached is not { } current
                || current.IsCompleted
                    && (!current.IsCompletedSuccessfully
                        || this._timeProvider.GetUtcNow() - current.Result.ReadAt >= CacheLifetime))
            {
                // Detached from the caller: everyone who waits shares this read.
                this._cached = current = Task.Run(this.ReadAsync, CancellationToken.None);
            }

            read = current;
        }

        return (await read.WaitAsync(cancellationToken)).State;
    }

    public async Task<Result<DemoState>> StartAsync(string incidentId, CancellationToken cancellationToken)
    {
        Result<DemoState> started = await this.SendAsync(
            HttpMethod.Post,
            $"incidents/{Uri.EscapeDataString(incidentId)}/start",
            cancellationToken
        );
        if (started is DemoState)
        {
            lock (this._gate)
            {
                // Replaces the read that may be running, which saw the state before the start.
                this._cached = Task.FromResult(new Cached(started, this._timeProvider.GetUtcNow()));
            }
        }

        return started;
    }

    public void Dispose() => this._client.Dispose();

    private async Task<Cached> ReadAsync()
    {
        // Failures are cached as well, so that a broken service is not asked by every visitor.
        Result<DemoState> state = await this.SendAsync(HttpMethod.Get, "incidents", CancellationToken.None);

        return new Cached(state, this._timeProvider.GetUtcNow());
    }

    private async Task<Result<DemoState>> SendAsync(HttpMethod method, string path, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(this._options.RequestTimeoutSeconds));
        try
        {
            using var request = new HttpRequestMessage(
                method,
                new Uri($"{this._options.IncidentServiceUrl.TrimEnd('/')}/{path}", UriKind.Absolute)
            );
            using HttpResponseMessage response = await this._client.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                timeout.Token
            );
            if (method == HttpMethod.Post && response.StatusCode == HttpStatusCode.NotFound)
            {
                return DemoErrors.IncidentNotFound;
            }

            if (method == HttpMethod.Post && response.StatusCode == HttpStatusCode.Conflict)
            {
                return DemoErrors.IncidentRunning;
            }

            if (response.StatusCode != HttpStatusCode.OK)
            {
                return this.Fail($"status {(int)response.StatusCode}");
            }

            byte[]? body = await GuardedHttp.ReadAsync(response, MaximumResponseBytes, timeout.Token);
            if (body is null)
            {
                return this.Fail("answer too large");
            }

            DemoState? state = JsonSerializer.Deserialize<DemoState>(body, Json);

            return state is not null && IsValid(state) ? state : this.Fail("answer not valid");
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested
            && exception is HttpRequestException or IOException or JsonException or OperationCanceledException)
        {
            return this.Fail(exception is OperationCanceledException ? "timeout" : GuardedHttp.Reason(exception));
        }
    }

    private Error Fail(string reason)
    {
        LogFailed(this._logger, reason);

        return DemoErrors.Unavailable;
    }

    private static bool IsValid(DemoState state) =>
        state.Incidents.Count <= MaximumItems
        && state.Services.Count <= MaximumItems
        && state.ErrorLogs.Count <= MaximumItems
        && state.Incidents.All(x => x is not null
            && IsId(x.Id)
            && IsText(x.Name, NameMaxLength)
            && IsText(x.Service, ServiceMaxLength)
            && IsText(x.Summary, SummaryMaxLength)
            && IsText(x.Symptoms, Investigation.DescriptionMaxLength)
            && IsText(x.WhatHappens, ExplanationMaxLength)
            && x.DurationSeconds > 0)
        && (state.Run is not { } run
            || run.Id != Guid.Empty && IsId(run.IncidentId) && run.From < run.To && run.StartedAt <= run.EndsAt)
        && state.Services.All(x => x is not null
            && IsText(x.Name, ServiceMaxLength)
            && x.RequestsPerMinute >= 0
            && x.ErrorPercent >= 0
            && x.P95Milliseconds >= 0)
        && state.ErrorLogs.All(x => x is not null
            && IsText(x.Service, ServiceMaxLength)
            && IsText(x.Message, MessageMaxLength));

    private static bool IsId(string value) => StartDemoIncidentHandler.IncidentId().IsMatch(value);

    private static bool IsText(string value, int maximumLength) =>
        value.Length <= maximumLength && !value.Any(x => char.IsControl(x) && x is not ('\n' or '\r' or '\t'));

    [LoggerMessage(LogLevel.Warning, "The demo incident service did not answer as expected: {Reason}.")]
    private static partial void LogFailed(ILogger logger, string reason);

    private sealed record Cached(Result<DemoState> State, DateTimeOffset ReadAt);
}
