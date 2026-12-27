using System.Diagnostics;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using OpsPilot.Domain;
using OpsPilot.Infrastructure.Integrations;
using OpsPilot.Integrations.Abstractions;
using OpsPilot.Testing;

namespace OpsPilot.Integrations.Tests;

public sealed class IntegrationHttpClientTests
{
    private const string Secret = "sentinel-secret";

    private static readonly Dictionary<string, string> NoQuery = [];

    [Fact]
    public async Task Get_ShouldKeepPathPrefixAndEscapeQuery()
    {
        await using var stub = new ProviderStub(ProviderStub.Json("{}"));
        using var transport = new TestTransport();

        using JsonDocument body = Assert.IsType<JsonDocument>((await transport.Client.GetJsonAsync(
            TestTransport.Connection(new Uri(stub.Address, "/monitoring/prom")),
            "api/v1/query",
            new Dictionary<string, string> { ["query"] = "up{a=\"b\"} & 1" },
            TestContext.Current.CancellationToken
        )).Value);

        Assert.StartsWith(
            "GET /monitoring/prom/api/v1/query?query=up%7Ba%3D%22b%22%7D%20%26%201 HTTP/1.1",
            Assert.Single(stub.Requests),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Get_ShouldSendCredentials_AndNoTraceHeaders()
    {
        await using var stub = new ProviderStub(ProviderStub.Json("{}"));
        using var transport = new TestTransport();
        using Activity activity = new Activity("test").SetIdFormat(ActivityIdFormat.W3C).Start();

        await GetAsync(transport, stub.Address, IntegrationCredentials.BearerToken(Secret));
        await GetAsync(transport, stub.Address, IntegrationCredentials.Basic("user", Secret));
        await GetAsync(transport, stub.Address);

        string[] requests = [.. stub.Requests];
        Assert.Contains($"Authorization: Bearer {Secret}", requests[0], StringComparison.Ordinal);
        Assert.Contains(
            $"Authorization: Basic {Convert.ToBase64String(Encoding.UTF8.GetBytes($"user:{Secret}"))}",
            requests[1],
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("Authorization", requests[2], StringComparison.Ordinal);
        Assert.All(requests, x => Assert.DoesNotContain("traceparent", x, StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(401, "Integrations.Unauthorized", false)]
    [InlineData(403, "Integrations.Unauthorized", false)]
    [InlineData(400, "Integrations.QueryRejected", false)]
    [InlineData(422, "Integrations.QueryRejected", false)]
    [InlineData(404, "Integrations.InvalidResponse", false)]
    [InlineData(429, "Integrations.RateLimited", true)]
    [InlineData(408, "Integrations.Timeout", true)]
    [InlineData(504, "Integrations.Timeout", true)]
    [InlineData(500, "Integrations.Unavailable", true)]
    [InlineData(503, "Integrations.Unavailable", true)]
    [InlineData(204, "Integrations.InvalidResponse", false)]
    public async Task Get_ShouldMapStatusAndHideProviderText(int status, string code, bool transient)
    {
        await using var stub = new ProviderStub(ProviderStub.Json(status == 204 ? "" : $"{{\"error\":\"{Secret}\"}}", status));
        using var transport = new TestTransport();

        Error error = await FailAsync(transport, stub.Address, IntegrationCredentials.BearerToken(Secret));

        Assert.Equal(code, error.Code);
        Assert.Equal(transient, ProviderErrors.IsTransient(error.Code));
        Assert.DoesNotContain(Secret, error.Description, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, Assert.Single(transport.Logs), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(429, "Retry-After: 42", 42)]
    [InlineData(503, "Retry-After: 42", 42)]
    [InlineData(500, "Retry-After: 42", null)]
    [InlineData(429, "Retry-After: soon", null)]
    [InlineData(429, "Retry-After: -5", null)]
    [InlineData(429, "Retry-After: Sun, 06 Nov 1994 08:49:37 GMT", null)]
    public async Task Get_ShouldReadHowLongTheProviderAsksToWait(int status, string header, int? seconds)
    {
        await using var stub = new ProviderStub(ProviderStub.Respond(status, "{}", $"{header}\r\n"));
        using var transport = new TestTransport();

        Error error = await FailAsync(transport, stub.Address);

        Assert.True(ProviderErrors.IsTransient(error.Code));
        Assert.Equal(seconds, (error as ThrottledError)?.RetryAfter.TotalSeconds);
    }

    [Fact]
    public async Task Get_ShouldReadRetryDate()
    {
        string date = DateTimeOffset.UtcNow.AddMinutes(10).ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        await using var stub = new ProviderStub(ProviderStub.Respond(429, "{}", $"Retry-After: {date}\r\n"));
        using var transport = new TestTransport();

        ThrottledError error = Assert.IsType<ThrottledError>(await FailAsync(transport, stub.Address));

        Assert.InRange(error.RetryAfter, TimeSpan.FromMinutes(9), TimeSpan.FromMinutes(10));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("")]
    [InlineData("{\"a\":")]
    public async Task Get_ShouldReturnInvalidResponse_WhenBodyIsNotJson(string body)
    {
        await using var stub = new ProviderStub(ProviderStub.Json(body));
        using var transport = new TestTransport();

        Assert.Equal(ProviderErrors.InvalidResponse, await FailAsync(transport, stub.Address));
    }

    [Fact]
    public async Task Get_ShouldNotFollowRedirect()
    {
        await using var target = new ProviderStub(ProviderStub.Json("{}"));
        await using var stub = new ProviderStub(ProviderStub.Respond(302, "", $"Location: {target.Address}\r\n"));
        using var transport = new TestTransport();

        Error error = await FailAsync(transport, stub.Address, IntegrationCredentials.BearerToken(Secret));

        Assert.Equal(ProviderErrors.InvalidResponse, error);
        Assert.Empty(target.Requests);
    }

    [Fact]
    public async Task Get_ShouldNotConnect_WhenAnyResolvedAddressIsBlocked()
    {
        await using var stub = new ProviderStub(ProviderStub.Json("{}"));
        using var transport = new TestTransport(policy: new AddressPolicy(Options.Create(new EndpointOptions())))
        {
            Resolve = _ => [IPAddress.Parse("8.8.8.8"), IPAddress.Loopback],
        };

        Error error = await FailAsync(transport, new Uri($"http://mixed.test:{stub.Port}"));

        Assert.Equal(ProviderErrors.Unavailable, error);
        Assert.Contains("blocked address", Assert.Single(transport.Logs), StringComparison.Ordinal);
        Assert.Empty(stub.Requests);
    }

    [Fact]
    public async Task Get_ShouldConnectToTheCheckedAddress_WithoutASecondLookup()
    {
        await using var stub = new ProviderStub(ProviderStub.Json("{}"));
        using var transport = new TestTransport();

        (await GetAsync(transport, new Uri($"http://rebinding.test:{stub.Port}"))).Dispose();

        Assert.Equal(1, transport.Resolutions);
        Assert.Contains($"Host: rebinding.test:{stub.Port}", Assert.Single(stub.Requests), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Get_ShouldGiveSameAnswer_WhenHostIsUnknownRefusedOrBlocked()
    {
        var closed = new ProviderStub(ProviderStub.Json("{}"));
        Uri refused = closed.Address;
        await closed.DisposeAsync();
        using var transport = new TestTransport();
        using var unknown = new TestTransport
        {
            Resolve = _ => throw new SocketException((int)SocketError.HostNotFound),
        };
        using var blocked = new TestTransport(policy: new AddressPolicy(Options.Create(new EndpointOptions())));

        Assert.Equal(ProviderErrors.Unavailable, await FailAsync(transport, refused));
        Assert.Equal(ProviderErrors.Unavailable, await FailAsync(unknown, new Uri("http://internal-name.test")));
        Assert.Equal(ProviderErrors.Unavailable, await FailAsync(blocked, refused));
        Assert.DoesNotContain("internal-name", string.Concat(unknown.Logs), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Get_ShouldStopReading_WhenBodyIsTooLarge(bool withLength)
    {
        long sent = 0;
        await using var stub = new ProviderStub(async (_, connection, cancellationToken) =>
        {
            string length = withLength ? "Content-Length: 1000000000\r\n" : "";
            await ProviderStub.WriteAsync(connection, $"HTTP/1.1 200 OK\r\n{length}Connection: close\r\n\r\n", cancellationToken);
            byte[] chunk = Encoding.UTF8.GetBytes(new string(' ', 8192));
            while (true)
            {
                await connection.WriteAsync(chunk, cancellationToken);
                Interlocked.Add(ref sent, chunk.Length);
            }
        });
        using var transport = new TestTransport(new IntegrationLimits { MaximumResponseBytes = 64 * 1024 });

        Assert.Equal(ProviderErrors.QueryLimitExceeded, await FailAsync(transport, stub.Address));
        Assert.True(Interlocked.Read(ref sent) < 50_000_000);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Get_ShouldReturnTimeout_WhenHeadersOrBodyNeverArrive(bool withHeaders)
    {
        await using var stub = new ProviderStub(Hang(withHeaders));
        using var transport = new TestTransport();

        Result<JsonDocument> result = await transport.Client.GetJsonAsync(
            TestTransport.Connection(stub.Address, timeout: TimeSpan.FromMilliseconds(300)),
            "path",
            NoQuery,
            TestContext.Current.CancellationToken
        );

        Assert.Equal(ProviderErrors.Timeout, Assert.IsType<Error>(result.Value));
    }

    [Fact]
    public async Task Get_ShouldThrowCancellation_WhenCallerCancels()
    {
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        StubResponse hang = Hang(withHeaders: true);
        await using var stub = new ProviderStub(async (request, connection, cancellationToken) =>
        {
            await caller.CancelAsync();
            await hang(request, connection, cancellationToken);
        });
        using var transport = new TestTransport();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            transport.Client.GetJsonAsync(TestTransport.Connection(stub.Address), "path", NoQuery, caller.Token));
        Assert.Empty(transport.Logs);
    }

    [Fact]
    public async Task Get_ShouldLimitConcurrentRequests()
    {
        int running = 0;
        int highest = 0;
        StubResponse answer = ProviderStub.Json("{}");
        await using var stub = new ProviderStub(async (request, connection, cancellationToken) =>
        {
            int now = Interlocked.Increment(ref running);
            InterlockedMaximum(ref highest, now);
            await Task.Yield();
            Interlocked.Decrement(ref running);
            await answer(request, connection, cancellationToken);
        });
        using var transport = new TestTransport(new IntegrationLimits { MaximumConcurrentRequests = 2 });

        await Task.WhenAll(Enumerable.Range(0, 20).Select(async _ => (await GetAsync(transport, stub.Address)).Dispose()));

        Assert.Equal(20, stub.Requests.Count);
        Assert.InRange(highest, 1, 2);
    }

    [Fact]
    public async Task Get_ShouldReturnBusyWithoutSending_WhenNoSlotIsFree()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        StubResponse hang = Hang(withHeaders: false);
        await using var stub = new ProviderStub(async (request, connection, cancellationToken) =>
        {
            started.TrySetResult();
            await hang(request, connection, cancellationToken);
        });
        using var transport = new TestTransport(new IntegrationLimits { MaximumConcurrentRequests = 1 });
        using var first = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        Task<Result<JsonDocument>> running =
            transport.Client.GetJsonAsync(TestTransport.Connection(stub.Address), "path", NoQuery, first.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Result<JsonDocument> second = await transport.Client.GetJsonAsync(
            TestTransport.Connection(stub.Address, timeout: TimeSpan.FromMilliseconds(100)),
            "path",
            NoQuery,
            TestContext.Current.CancellationToken
        );

        Assert.Equal(ProviderErrors.Busy, Assert.IsType<Error>(second.Value));
        Assert.Single(stub.Requests);
        await first.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
    }

    [Fact]
    public async Task Get_ShouldRejectUntrustedCertificate()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using X509Certificate2 created =
            request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        using X509Certificate2 certificate =
            X509CertificateLoader.LoadPkcs12(created.Export(X509ContentType.Pkcs12), password: null);
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        Task<string?> server = ServeAsync(listener, certificate);
        using var transport = new TestTransport();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;

        Error error = await FailAsync(transport, new Uri($"https://localhost:{port}"), IntegrationCredentials.BearerToken(Secret));

        Assert.Equal(ProviderErrors.Unavailable, error);
        Assert.Contains("SecureConnectionError", Assert.Single(transport.Logs), StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, await server ?? "", StringComparison.Ordinal);
    }

    private static async Task<string?> ServeAsync(TcpListener listener, X509Certificate2 certificate)
    {
        using TcpClient client = await listener.AcceptTcpClientAsync(TestContext.Current.CancellationToken);
        await using var stream = new SslStream(client.GetStream());
        try
        {
            await stream.AuthenticateAsServerAsync(certificate);
            byte[] buffer = new byte[1024];
            int read = await stream.ReadAsync(buffer, TestContext.Current.CancellationToken);

            return Encoding.UTF8.GetString(buffer, 0, read);
        }
        catch (Exception exception) when (exception is IOException or AuthenticationException)
        {
            return null;
        }
    }

    private static void InterlockedMaximum(ref int target, int value)
    {
        int current;
        while ((current = Volatile.Read(ref target)) < value)
        {
            Interlocked.CompareExchange(ref target, value, current);
        }
    }

    private static StubResponse Hang(bool withHeaders) =>
        async (_, connection, cancellationToken) =>
        {
            if (withHeaders)
            {
                await ProviderStub.WriteAsync(connection, "HTTP/1.1 200 OK\r\nContent-Length: 100\r\n\r\n{", cancellationToken);
            }

            await Task.Delay(Timeout.Infinite, cancellationToken);
        };

    private static async Task<JsonDocument> GetAsync(
        TestTransport transport,
        Uri address,
        IntegrationCredentials? credentials = null
    ) =>
        Assert.IsType<JsonDocument>((await transport.Client.GetJsonAsync(
            TestTransport.Connection(address, credentials),
            "path",
            NoQuery,
            TestContext.Current.CancellationToken
        )).Value);

    private static async Task<Error> FailAsync(
        TestTransport transport,
        Uri address,
        IntegrationCredentials? credentials = null
    ) =>
        Assert.IsAssignableFrom<Error>((await transport.Client.GetJsonAsync(
            TestTransport.Connection(address, credentials),
            "path",
            NoQuery,
            TestContext.Current.CancellationToken
        )).Value);
}
