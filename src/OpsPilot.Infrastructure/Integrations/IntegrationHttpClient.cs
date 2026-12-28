using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using OpsPilot.Domain;
using OpsPilot.Infrastructure.Http;
using OpsPilot.Integrations.Abstractions;

namespace OpsPilot.Infrastructure.Integrations;

internal sealed partial class IntegrationHttpClient : IIntegrationHttpClient, IDisposable
{
    private static readonly TimeSpan MaximumWaitForSlot = TimeSpan.FromSeconds(5);

    private readonly IntegrationLimits _limits;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<IntegrationHttpClient> _logger;
    private readonly SemaphoreSlim _slots;
    private readonly HttpClient _client;

    public IntegrationHttpClient(
        IAddressPolicy policy,
        IHostResolver resolver,
        IntegrationLimits limits,
        TimeProvider timeProvider,
        ILogger<IntegrationHttpClient> logger
    )
    {
        this._limits = limits;
        this._timeProvider = timeProvider;
        this._logger = logger;
        this._slots = new SemaphoreSlim(limits.MaximumConcurrentRequests);
        this._client = GuardedHttp.CreateClient(policy, resolver, TimeSpan.FromSeconds(limits.MaximumTimeoutSeconds));
    }

    public async Task<Result<JsonDocument>> GetJsonAsync(
        IntegrationConnection connection,
        string path,
        IReadOnlyDictionary<string, string> query,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(query);

        TimeSpan wait = connection.Timeout < MaximumWaitForSlot ? connection.Timeout : MaximumWaitForSlot;
        if (!await this._slots.WaitAsync(wait, cancellationToken))
        {
            return this.Fail(connection, ProviderErrors.Busy, "no free slot");
        }

        using var timeLimit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeLimit.CancelAfter(connection.Timeout);

        try
        {
            return await this.SendAsync(connection, path, query, timeLimit.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return this.Fail(connection, ProviderErrors.Timeout, "timeout");
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or BlockedAddressException)
        {
            // Only the kind of failure: exception messages can name internal hosts and addresses.
            return this.Fail(connection, ProviderErrors.Unavailable, GuardedHttp.Reason(exception));
        }
        catch (JsonException)
        {
            return this.Fail(connection, ProviderErrors.InvalidResponse, "invalid JSON");
        }
        finally
        {
            this._slots.Release();
        }
    }

    public void Dispose()
    {
        this._client.Dispose();
        this._slots.Dispose();
    }

    private async Task<Result<JsonDocument>> SendAsync(
        IntegrationConnection connection,
        string path,
        IReadOnlyDictionary<string, string> query,
        CancellationToken cancellationToken
    )
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, BuildUri(connection.BaseUri, path, query));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("OpsPilot", null));
        request.Headers.Authorization = Authorization(connection.Credentials);

        using HttpResponseMessage response = await this._client.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken
        );
        if (response.StatusCode != HttpStatusCode.OK)
        {
            return this.Fail(connection, this.FromResponse(response), $"HTTP status {(int)response.StatusCode}");
        }

        return await GuardedHttp.ReadAsync(response, this._limits.MaximumResponseBytes, cancellationToken) is { } body
            ? JsonDocument.Parse(body)
            : this.Fail(connection, ProviderErrors.QueryLimitExceeded, "response too large");
    }

    private Error Fail(IntegrationConnection connection, Error error, string reason)
    {
        this.LogFailure(connection.IntegrationId, connection.ProviderType.ToString(), error.Code, reason);

        return error;
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Request to integration {IntegrationId} ({Provider}) failed with {ErrorCode}: {Reason}"
    )]
    private partial void LogFailure(Guid integrationId, string provider, string errorCode, string reason);

    private Error FromResponse(HttpResponseMessage response)
    {
        Error error = FromStatus(response.StatusCode);
        if (response.StatusCode is not (HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable))
        {
            return error;
        }

        return GuardedHttp.RetryAfter(response, this._timeProvider.GetUtcNow()) is { } delay
            ? new ThrottledError(error, delay)
            : error;
    }

    private static Error FromStatus(HttpStatusCode status) =>
        status switch
        {
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => ProviderErrors.Unauthorized,
            HttpStatusCode.TooManyRequests => ProviderErrors.RateLimited,
            HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity => ProviderErrors.QueryRejected,
            HttpStatusCode.RequestTimeout or HttpStatusCode.GatewayTimeout => ProviderErrors.Timeout,
            >= HttpStatusCode.InternalServerError => ProviderErrors.Unavailable,
            _ => ProviderErrors.InvalidResponse,
        };

    private static Uri BuildUri(Uri baseUri, string path, IReadOnlyDictionary<string, string> query)
    {
        string parameters = string.Join(
            '&',
            query.Select(x => $"{Uri.EscapeDataString(x.Key)}={Uri.EscapeDataString(x.Value)}")
        );

        return new Uri($"{baseUri.AbsoluteUri.TrimEnd('/')}/{path}?{parameters}", UriKind.Absolute);
    }

    private static AuthenticationHeaderValue? Authorization(IntegrationCredentials? credentials) =>
        credentials switch
        {
            null => null,
            { Type: AuthenticationType.BearerToken } => new AuthenticationHeaderValue("Bearer", credentials.Secret),
            { Type: AuthenticationType.Basic } => new AuthenticationHeaderValue(
                "Basic",
                Convert.ToBase64String(Encoding.UTF8.GetBytes($"{credentials.UserName}:{credentials.Secret}"))
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(credentials), credentials.Type, null),
        };
}
