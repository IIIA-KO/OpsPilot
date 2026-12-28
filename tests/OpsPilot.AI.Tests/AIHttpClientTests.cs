using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using OpsPilot.AI.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Infrastructure.AI;
using OpsPilot.Infrastructure.Http;
using OpsPilot.Testing;

namespace OpsPilot.AI.Tests;

public sealed class AIHttpClientTests : IAddressPolicy, IHostResolver, ILogger<AIHttpClient>
{
    private const string Secret = "sentinel";

    private readonly ConcurrentQueue<string> _logs = new();

    public static TheoryData<int, string> Statuses =>
        new()
        {
            { 400, AIProviderErrors.RequestRejected.Code },
            { 401, AIProviderErrors.Unauthorized.Code },
            { 402, AIProviderErrors.NoCredit.Code },
            { 403, AIProviderErrors.Unauthorized.Code },
            { 404, AIProviderErrors.ModelNotFound.Code },
            { 408, AIProviderErrors.Unavailable.Code },
            { 413, AIProviderErrors.RequestTooLarge.Code },
            { 422, AIProviderErrors.RequestRejected.Code },
            { 429, AIProviderErrors.RateLimited.Code },
            { 500, AIProviderErrors.Unavailable.Code },
            { 529, AIProviderErrors.Unavailable.Code },
            { 204, AIProviderErrors.InvalidResponse.Code },
        };

    [Fact]
    public async Task Post_ShouldSendBodyAndHeaders()
    {
        await using var stub = new ProviderStub(ProviderStub.Json("""{"ok":true}"""));

        Result<JsonDocument> result = await this.PostAsync(stub.Address);

        using JsonDocument answer = Assert.IsType<JsonDocument>(result.Value);
        Assert.True(answer.RootElement.GetProperty("ok").GetBoolean());
        string request = Assert.Single(stub.Requests);
        Assert.StartsWith("POST / HTTP/1.1", request, StringComparison.Ordinal);
        Assert.Contains($"x-api-key: {Secret}", request, StringComparison.Ordinal);
        Assert.Contains("Content-Type: application/json", request, StringComparison.Ordinal);
        Assert.EndsWith($$"""{"text":"{{Secret}}"}""", request, StringComparison.Ordinal);
        Assert.DoesNotContain("traceparent", request, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [MemberData(nameof(Statuses))]
    public async Task Post_ShouldNameTheReasonWithoutTheTextOfTheProvider(int status, string code)
    {
        await using var stub = new ProviderStub(ProviderStub.Respond(status, status == 204 ? "" : $"\"{Secret}\""));

        Error error = Assert.IsType<Error>((await this.PostAsync(stub.Address)).Value, exactMatch: false);

        Assert.Equal(code, error.Code);
        Assert.DoesNotContain(Secret, error.Description, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, Assert.Single(this._logs), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(429)]
    [InlineData(529)]
    public async Task Post_ShouldPassOnHowLongToWait(int status)
    {
        await using var stub = new ProviderStub(ProviderStub.Respond(status, "{}", "Retry-After: 42\r\n"));

        ThrottledError error = Assert.IsType<ThrottledError>((await this.PostAsync(stub.Address)).Value);

        Assert.Equal(TimeSpan.FromSeconds(42), error.RetryAfter);
    }

    [Theory]
    [InlineData("""{"error":{"message":"sentinel","type":"insufficient_quota"}}""", "Analysis.ProviderNoCredit")]
    [InlineData("""{"error":{"message":"insufficient_quota","type":"requests"}}""", "Analysis.ProviderRateLimited")]
    [InlineData("""{"error":"insufficient_quota"}""", "Analysis.ProviderRateLimited")]
    [InlineData("""[{"error":{"type":"insufficient_quota"}}]""", "Analysis.ProviderRateLimited")]
    [InlineData("<html>", "Analysis.ProviderRateLimited")]
    [InlineData("""{"\ud800":1}""", "Analysis.ProviderRateLimited")]
    [InlineData("""{"error":{"type":"insufficient_quo\ud800"}}""", "Analysis.ProviderRateLimited")]
    public async Task Post_ShouldTellMissingCreditFromTooManyRequests(string answer, string code)
    {
        await using var stub = new ProviderStub(ProviderStub.Respond(429, answer, "Retry-After: 42\r\n"));

        Error error = Assert.IsType<Error>((await this.PostAsync(stub.Address)).Value, exactMatch: false);

        Assert.Equal(code, error.Code);
        Assert.Equal(code != AIProviderErrors.NoCredit.Code, AIProviderErrors.IsTransient(error));
        Assert.DoesNotContain(Secret, $"{error.Description} {Assert.Single(this._logs)}", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Post_ShouldPassOnHowLongToWait_WhenTheBodyStallsOrBreaksOff(bool stalls)
    {
        await using var stub = new ProviderStub(async (_, connection, cancellationToken) =>
        {
            await ProviderStub.WriteAsync(
                connection,
                "HTTP/1.1 429 Stub\r\nContent-Length: 100\r\nConnection: close\r\nRetry-After: 42\r\n\r\n{",
                cancellationToken
            );
            if (stalls)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
        });

        ThrottledError error = Assert.IsType<ThrottledError>((await this.PostAsync(stub.Address)).Value);

        Assert.Equal(TimeSpan.FromSeconds(42), error.RetryAfter);
    }

    [Fact]
    public async Task Post_ShouldNotFollowRedirect()
    {
        await using var target = new ProviderStub(ProviderStub.Json("{}"));
        await using var stub = new ProviderStub(ProviderStub.Respond(307, "", $"Location: {target.Address}\r\n"));

        Assert.Equal(AIProviderErrors.InvalidResponse, (await this.PostAsync(stub.Address)).Value);
        Assert.Empty(target.Requests);
    }

    [Fact]
    public async Task Post_ShouldStopReading_WhenTheAnswerIsTooLarge()
    {
        await using var stub = new ProviderStub(ProviderStub.Json($"\"{new string('x', 70_000)}\""));

        Assert.Equal(
            AIProviderErrors.InvalidResponse,
            (await this.PostAsync(stub.Address, new AILimits { MaximumResponseBytes = 65_536 })).Value
        );
    }

    [Fact]
    public async Task Post_ShouldReturnError_WhenTheAnswerIsNotJson()
    {
        await using var stub = new ProviderStub(ProviderStub.Json("<html>"));

        Assert.Equal(AIProviderErrors.InvalidResponse, (await this.PostAsync(stub.Address)).Value);
    }

    [Fact]
    public async Task Post_ShouldTimeOut_WhenTheProviderDoesNotAnswer()
    {
        await using var stub = new ProviderStub((_, _, cancellationToken) => Task.Delay(Timeout.Infinite, cancellationToken));

        Assert.Equal(
            AIProviderErrors.Timeout,
            (await this.PostAsync(stub.Address, timeout: TimeSpan.FromSeconds(1))).Value
        );
    }

    [Fact]
    public async Task Post_ShouldThrow_WhenTheCallerCancels()
    {
        using var cancellation = new CancellationTokenSource();
        await using var stub = new ProviderStub(async (_, _, cancellationToken) =>
        {
            await cancellation.CancelAsync();
            await Task.Delay(Timeout.Infinite, cancellationToken);
        });
        using AIHttpClient client = this.Client();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => PostAsync(client, stub.Address, cancellation.Token));
    }

    [Theory]
    [InlineData("\"sentinel")]
    [InlineData("sentinel,part")]
    public async Task Post_ShouldSendAnUnusualKeyUnchanged(string key)
    {
        await using var stub = new ProviderStub(ProviderStub.Json("{}"));
        using AIHttpClient client = this.Client();

        Result<JsonDocument> result = await client.PostJsonAsync(
            stub.Address,
            new Dictionary<string, string> { ["Authorization"] = $"Bearer {key}" },
            "{}",
            TimeSpan.FromSeconds(30),
            TestContext.Current.CancellationToken
        );

        Assert.IsType<JsonDocument>(result.Value).Dispose();
        Assert.Contains($"Authorization: Bearer {key}\n", Assert.Single(stub.Requests), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Post_ShouldNotConnect_WhenOneOfSeveralAddressesIsBlocked()
    {
        await using var stub = new ProviderStub(ProviderStub.Json("{}"));
        using var client = new AIHttpClient(
            new OnlyLoopback(),
            new FixedResolver(IPAddress.Loopback, IPAddress.Parse("10.0.0.5")),
            new AILimits(),
            TimeProvider.System,
            this
        );

        Assert.Equal(
            AIProviderErrors.Unavailable,
            (await PostAsync(client, stub.Address, TestContext.Current.CancellationToken)).Value
        );
        Assert.Empty(stub.Requests);
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("169.254.169.254")]
    [InlineData("10.0.0.5")]
    public async Task Post_ShouldNotConnectToABlockedAddress(string address)
    {
        using var client = new AIHttpClient(
            new AddressPolicy(new EndpointOptions()),
            new FixedResolver(IPAddress.Parse(address)),
            new AILimits(),
            TimeProvider.System,
            this
        );

        Result<JsonDocument> result = await PostAsync(client, new Uri("https://ai.example.com"), TestContext.Current.CancellationToken);

        Assert.Equal(AIProviderErrors.Unavailable, result.Value);
        Assert.Contains("blocked address", Assert.Single(this._logs), StringComparison.Ordinal);
        Assert.DoesNotContain(address, Assert.Single(this._logs), StringComparison.Ordinal);
    }

    bool IAddressPolicy.Allows(string host, IPAddress address) => true;

    Task<IPAddress[]> IHostResolver.ResolveAsync(string host, CancellationToken cancellationToken) =>
        Task.FromResult<IPAddress[]>([IPAddress.Loopback]);

    IDisposable? ILogger.BeginScope<TState>(TState state) => null;

    bool ILogger.IsEnabled(LogLevel logLevel) => true;

    void ILogger.Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter
    ) => this._logs.Enqueue($"{formatter(state, exception)} {exception}");

    private AIHttpClient Client(AILimits? limits = null) =>
        new(this, this, limits ?? new AILimits(), TimeProvider.System, this);

    private async Task<Result<JsonDocument>> PostAsync(Uri address, AILimits? limits = null, TimeSpan? timeout = null)
    {
        using AIHttpClient client = this.Client(limits);

        return await PostAsync(client, address, TestContext.Current.CancellationToken, timeout);
    }

    private static Task<Result<JsonDocument>> PostAsync(
        AIHttpClient client,
        Uri address,
        CancellationToken cancellationToken,
        TimeSpan? timeout = null
    ) =>
        client.PostJsonAsync(
            address,
            new Dictionary<string, string> { ["x-api-key"] = Secret },
            $$"""{"text":"{{Secret}}"}""",
            timeout ?? TimeSpan.FromSeconds(30),
            cancellationToken
        );

    private sealed class FixedResolver(params IPAddress[] addresses) : IHostResolver
    {
        public Task<IPAddress[]> ResolveAsync(string host, CancellationToken cancellationToken) => Task.FromResult(addresses);
    }

    private sealed class OnlyLoopback : IAddressPolicy
    {
        public bool Allows(string host, IPAddress address) => IPAddress.IsLoopback(address);
    }
}
