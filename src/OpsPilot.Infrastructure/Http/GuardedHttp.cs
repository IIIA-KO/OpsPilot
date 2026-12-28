using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;

namespace OpsPilot.Infrastructure.Http;

internal static class GuardedHttp
{
    private const int BufferSize = 16 * 1024;

    public static HttpClient CreateClient(IAddressPolicy policy, IHostResolver resolver, TimeSpan connectTimeout) =>
        new(new SocketsHttpHandler
        {
            // A proxy would connect for us, and the address check would see only the proxy.
            UseProxy = false,
            AllowAutoRedirect = false,
            UseCookies = false,
            // Trace headers would tell the other system about our requests.
            ActivityHeadersPropagator = DistributedContextPropagator.CreateNoOutputPropagator(),
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            // A connection attempt can go on after its request was cancelled.
            ConnectTimeout = connectTimeout,
            ConnectCallback = (context, cancellationToken) =>
                ConnectAsync(policy, resolver, context.DnsEndPoint, cancellationToken),
        })
        {
            Timeout = Timeout.InfiniteTimeSpan,
        };

    // Null when the body is larger than allowed.
    public static async Task<byte[]?> ReadAsync(
        HttpResponseMessage response,
        int maximumBytes,
        CancellationToken cancellationToken
    )
    {
        await using Stream body = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        byte[] chunk = new byte[BufferSize];
        int read;
        while ((read = await body.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > maximumBytes)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    public static TimeSpan? RetryAfter(HttpResponseMessage response, DateTimeOffset now)
    {
        RetryConditionHeaderValue? header = response.Headers.RetryAfter;
        TimeSpan? delay = header?.Delta ?? header?.Date - now;

        return delay > TimeSpan.Zero ? delay : null;
    }

    public static string Reason(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            switch (current)
            {
                case BlockedAddressException:
                    return "blocked address";
                case SocketException socket:
                    return $"socket error {socket.SocketErrorCode}";
                default:
                    break;
            }
        }

        return exception is HttpRequestException request ? $"HTTP error {request.HttpRequestError}" : exception.GetType().Name;
    }

    private static async ValueTask<Stream> ConnectAsync(
        IAddressPolicy policy,
        IHostResolver resolver,
        DnsEndPoint endpoint,
        CancellationToken cancellationToken
    )
    {
        IPAddress[] addresses = await resolver.ResolveAsync(endpoint.Host, cancellationToken);
        if (addresses.Length == 0 || !addresses.All(x => policy.Allows(endpoint.Host, x)))
        {
            throw new BlockedAddressException();
        }

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            // The checked addresses, never the name: a second lookup could answer with another address.
            await socket.ConnectAsync(addresses, endpoint.Port, cancellationToken);

            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}
