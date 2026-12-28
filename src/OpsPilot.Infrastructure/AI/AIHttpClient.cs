using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using OpsPilot.AI.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Infrastructure.Http;

namespace OpsPilot.Infrastructure.AI;

internal sealed partial class AIHttpClient : IAIHttpClient, IDisposable
{
    private const int MaximumErrorBytes = 16_384;

    private static readonly TimeSpan ErrorBodyTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(15);

    private readonly AIProviderOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AIHttpClient> _logger;
    private readonly HttpClient _client;

    public AIHttpClient(
        IAddressPolicy policy,
        IHostResolver resolver,
        AIProviderOptions options,
        TimeProvider timeProvider,
        ILogger<AIHttpClient> logger
    )
    {
        this._options = options;
        this._timeProvider = timeProvider;
        this._logger = logger;
        this._client = GuardedHttp.CreateClient(policy, resolver, ConnectTimeout);
    }

    public async Task<Result<JsonDocument>> PostJsonAsync(
        Uri address,
        IReadOnlyDictionary<string, string> headers,
        string body,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(headers);
        ArgumentNullException.ThrowIfNull(body);

        using var timeLimit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeLimit.CancelAfter(TimeSpan.FromSeconds(this._options.TimeoutSeconds));

        try
        {
            return await this.SendAsync(address, headers, body, timeLimit.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return this.Fail(AIProviderErrors.Timeout, "timeout");
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or BlockedAddressException)
        {
            // Only the kind of failure: exception messages can name internal hosts and addresses.
            return this.Fail(AIProviderErrors.Unavailable, GuardedHttp.Reason(exception));
        }
        catch (JsonException)
        {
            return this.Fail(AIProviderErrors.InvalidResponse, "invalid JSON");
        }
    }

    public void Dispose() => this._client.Dispose();

    private async Task<Result<JsonDocument>> SendAsync(
        Uri address,
        IReadOnlyDictionary<string, string> headers,
        string body,
        CancellationToken cancellationToken
    )
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, address);
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("OpsPilot", null));
        foreach ((string name, string value) in headers)
        {
            // Add would parse the value and quote it, the API key included, in its exception.
            request.Headers.TryAddWithoutValidation(name, value);
        }

        using HttpResponseMessage response = await this._client.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken
        );
        if (response.StatusCode != HttpStatusCode.OK)
        {
            // The text of the provider goes nowhere: it can quote the request.
            Error error = await HasNoCreditAsync(response, cancellationToken)
                ? AIProviderErrors.NoCredit
                : this.FromResponse(response);

            return this.Fail(error, $"HTTP status {(int)response.StatusCode}");
        }

        return await GuardedHttp.ReadAsync(response, this._options.MaximumResponseBytes, cancellationToken) is { } content
            ? JsonDocument.Parse(content)
            : this.Fail(AIProviderErrors.InvalidResponse, "response too large");
    }

    // OpenAI answers with 429 to a missing credit too, and waiting does not help then.
    private static async Task<bool> HasNoCreditAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.StatusCode != HttpStatusCode.TooManyRequests)
        {
            return response.StatusCode == HttpStatusCode.PaymentRequired;
        }

        // The status already says enough, so a body that stalls or breaks off must not hide it.
        using var timeLimit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeLimit.CancelAfter(ErrorBodyTimeout);

        try
        {
            if (await GuardedHttp.ReadAsync(response, MaximumErrorBytes, timeLimit.Token) is not { } content)
            {
                return false;
            }

            using var document = JsonDocument.Parse(content);

            return document.RootElement is { ValueKind: JsonValueKind.Object } root
                && root.TryGetProperty("error", out JsonElement error)
                && error.ValueKind == JsonValueKind.Object
                && error.TryGetProperty("type", out JsonElement type)
                && type.ValueKind == JsonValueKind.String
                && type.ValueEquals("insufficient_quota");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
        // Half of a surrogate pair is an InvalidOperationException.
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or IOException or HttpRequestException)
        {
            return false;
        }
    }

    private Error FromResponse(HttpResponseMessage response)
    {
        Error error = response.StatusCode switch
        {
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => AIProviderErrors.Unauthorized,
            HttpStatusCode.NotFound => AIProviderErrors.ModelNotFound,
            HttpStatusCode.RequestEntityTooLarge => AIProviderErrors.RequestTooLarge,
            HttpStatusCode.TooManyRequests => AIProviderErrors.RateLimited,
            HttpStatusCode.RequestTimeout or >= HttpStatusCode.InternalServerError => AIProviderErrors.Unavailable,
            >= HttpStatusCode.BadRequest => AIProviderErrors.RequestRejected,
            _ => AIProviderErrors.InvalidResponse,
        };

        return AIProviderErrors.IsTransient(error)
            && GuardedHttp.RetryAfter(response, this._timeProvider.GetUtcNow()) is { } delay
                ? new ThrottledError(error, delay)
                : error;
    }

    private Error Fail(Error error, string reason)
    {
        this.LogFailure(error.Code, reason);

        return error;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Request to the AI provider failed with {ErrorCode}: {Reason}")]
    private partial void LogFailure(string errorCode, string reason);
}
