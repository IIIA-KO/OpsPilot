using Microsoft.Extensions.Logging.Abstractions;
using OpsPilot.Application.Demo;
using OpsPilot.Domain;
using OpsPilot.Infrastructure.Demo;
using OpsPilot.Testing;

namespace OpsPilot.Infrastructure.Tests;

public sealed class DemoIncidentsClientTests
{
    private const string Empty = """{"incidents":[],"run":null,"nextStartAt":null,"services":[],"errorLogs":[]}""";

    private readonly ControllableTimeProvider _time = new(TestHost.Start);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task GetState_ShouldAskOnceForEveryoneWithinTwoSeconds()
    {
        var release = new TaskCompletionSource();
        await using var stub = new ProviderStub(async (request, connection, cancellationToken) =>
        {
            await release.Task.WaitAsync(cancellationToken);
            await ProviderStub.Json(Empty)(request, connection, cancellationToken);
        });
        using DemoIncidentsClient client = this.Client(stub);

        using var impatient = new CancellationTokenSource();
        Task<Result<DemoState>> gone = client.GetStateAsync(impatient.Token);
        Task<Result<DemoState>>[] waiting = [.. Enumerable.Range(0, 10).Select(_ => client.GetStateAsync(Token))];
        await impatient.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => gone);
        release.SetResult();

        Assert.All(await Task.WhenAll(waiting), x => Assert.IsType<DemoState>(x.Value));
        await client.GetStateAsync(Token);
        Assert.Single(stub.Requests);

        this._time.Advance(TimeSpan.FromSeconds(2));
        await client.GetStateAsync(Token);
        Assert.Equal(2, stub.Requests.Count);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"incidents":null,"run":null,"nextStartAt":null,"services":[],"errorLogs":[]}""")]
    [InlineData("""{"incidents":[null],"run":null,"nextStartAt":null,"services":[],"errorLogs":[]}""")]
    [InlineData("""{"incidents":[{"id":"../stop","name":"n","service":"s","summary":"s","symptoms":"s","whatHappens":"w","durationSeconds":1}],"run":null,"nextStartAt":null,"services":[],"errorLogs":[]}""")]
    [InlineData("""{"incidents":[],"run":null,"nextStartAt":null,"services":[{"name":"a","requestsPerMinute":"1","errorPercent":0,"p95Milliseconds":1}],"errorLogs":[]}""")]
    public async Task GetState_ShouldReportUnavailable_WhenTheAnswerIsNotValid(string body)
    {
        await using var stub = new ProviderStub(ProviderStub.Json(body));
        using DemoIncidentsClient client = this.Client(stub);

        Result<DemoState> result = await client.GetStateAsync(Token);

        Assert.Equal(DemoErrors.Unavailable, result.Value);
    }

    [Theory]
    [InlineData("too many lines")]
    [InlineData("text too long")]
    [InlineData("too large")]
    [InlineData("error status")]
    [InlineData("redirect")]
    [InlineData("endless")]
    public async Task GetState_ShouldReportUnavailable_WhenTheServiceMisbehaves(string problem)
    {
        await using var target = new ProviderStub(ProviderStub.Json(Empty));
        string line = """{"time":"2026-12-30T10:00:00Z","service":"a","message":"m"}""";
        StubResponse response = problem switch
        {
            "too many lines" => ProviderStub.Json(Empty.Replace("\"errorLogs\":[]", $"\"errorLogs\":[{string.Join(',', Enumerable.Repeat(line, 21))}]", StringComparison.Ordinal)),
            "text too long" => ProviderStub.Json(Empty.Replace("\"errorLogs\":[]", $"\"errorLogs\":[{line.Replace("\"m\"", $"\"{new string('m', 2001)}\"", StringComparison.Ordinal)}]", StringComparison.Ordinal)),
            "too large" => ProviderStub.Json(Empty + new string(' ', 300_000)),
            "error status" => ProviderStub.Json(Empty, 500),
            "redirect" => ProviderStub.Respond(302, string.Empty, $"Location: {target.Address}incidents\r\n"),
            _ => async (_, connection, cancellationToken) =>
            {
                await ProviderStub.WriteAsync(connection, "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\n\r\n{", cancellationToken);
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
            ,
        };
        await using var stub = new ProviderStub(response);
        using DemoIncidentsClient client = this.Client(stub);

        Result<DemoState> result = await client.GetStateAsync(Token);

        Assert.Equal(DemoErrors.Unavailable, result.Value);
        Assert.Empty(target.Requests);
        await client.GetStateAsync(Token);
        Assert.Single(stub.Requests);
    }

    [Fact]
    public async Task Start_ShouldReplaceTheCachedState()
    {
        await using var stub = new ProviderStub(ProviderStub.Json(Empty));
        using DemoIncidentsClient client = this.Client(stub);
        await client.GetStateAsync(Token);
        stub.Response = ProviderStub.Json(Empty.Replace("\"nextStartAt\":null", "\"nextStartAt\":\"2026-12-30T10:00:00Z\"", StringComparison.Ordinal));

        await client.StartAsync("database-timeout", Token);
        Result<DemoState> after = await client.GetStateAsync(Token);

        Assert.NotNull(Assert.IsType<DemoState>(after.Value).NextStartAt);
        Assert.Equal(2, stub.Requests.Count);
    }

    private DemoIncidentsClient Client(ProviderStub stub) =>
        new(
            new DemoOptions { IncidentServiceUrl = stub.Address.ToString(), RequestTimeoutSeconds = 1 },
            this._time,
            NullLogger<DemoIncidentsClient>.Instance
        );
}
