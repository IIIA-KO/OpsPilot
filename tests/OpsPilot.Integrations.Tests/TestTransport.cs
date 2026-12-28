using System.Collections.Concurrent;
using System.Net;
using Microsoft.Extensions.Logging;
using OpsPilot.Domain.Integrations;
using OpsPilot.Infrastructure.Http;
using OpsPilot.Infrastructure.Integrations;
using OpsPilot.Integrations.Abstractions;

namespace OpsPilot.Integrations.Tests;

internal sealed class TestTransport : IAddressPolicy, IHostResolver, ILogger<IntegrationHttpClient>, IDisposable
{
    public TestTransport(IntegrationLimits? limits = null, IAddressPolicy? policy = null)
    {
        this.Client = new IntegrationHttpClient(policy ?? this, this, limits ?? new IntegrationLimits(), TimeProvider.System, this);
    }

    public IntegrationHttpClient Client { get; }

    public ConcurrentQueue<string> Logs { get; } = new();

    public Func<string, IPAddress[]> Resolve { get; set; } = _ => [IPAddress.Loopback];

    public int Resolutions { get; private set; }

    public static IntegrationConnection Connection(
        Uri address,
        IntegrationCredentials? credentials = null,
        TimeSpan? timeout = null,
        IntegrationProviderType provider = IntegrationProviderType.Prometheus
    ) => new(Guid.NewGuid(), provider, address, timeout ?? TimeSpan.FromSeconds(30), credentials);

    public bool Allows(string host, IPAddress address) => true;

    public Task<IPAddress[]> ResolveAsync(string host, CancellationToken cancellationToken)
    {
        this.Resolutions++;

        return Task.FromResult(this.Resolve(host));
    }

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter
    ) => this.Logs.Enqueue($"{formatter(state, exception)} {exception}");

    public void Dispose() => this.Client.Dispose();
}
