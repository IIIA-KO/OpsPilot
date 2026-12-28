using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace OpsPilot.Testing;

public delegate Task StubResponse(string request, Stream connection, CancellationToken cancellationToken);

// A raw server, because a web framework cannot send the broken and endless answers that some tests need.
public sealed class ProviderStub : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly ConcurrentQueue<string> _requests = new();
    private readonly Task _loop;

    public ProviderStub(StubResponse response)
    {
        this.Response = response;
        this._listener.Start();
        this._loop = this.AcceptAsync();
    }

    public StubResponse Response { get; set; }

    public int Port => ((IPEndPoint)this._listener.LocalEndpoint).Port;

    public Uri Address => new($"http://127.0.0.1:{this.Port}");

    public IReadOnlyCollection<string> Requests => this._requests;

    public static StubResponse Json(string body, int status = 200) => Respond(status, body);

    public static StubResponse Respond(int status, string body, string headers = "") =>
        (_, connection, cancellationToken) => WriteAsync(
            connection,
            $"HTTP/1.1 {status} Stub\r\nContent-Type: application/json\r\nContent-Length: {Encoding.UTF8.GetByteCount(body)}\r\nConnection: close\r\n{headers}\r\n{body}",
            cancellationToken
        );

    public static Task WriteAsync(Stream connection, string text, CancellationToken cancellationToken) =>
        connection.WriteAsync(Encoding.UTF8.GetBytes(text), cancellationToken).AsTask();

    public async ValueTask DisposeAsync()
    {
        await this._stop.CancelAsync();
        await this._loop;
        this._listener.Dispose();
        this._stop.Dispose();
    }

    private async Task AcceptAsync()
    {
        List<Task> connections = [];
        try
        {
            while (true)
            {
                connections.Add(this.HandleAsync(await this._listener.AcceptTcpClientAsync(this._stop.Token)));
            }
        }
        catch (Exception exception) when (exception is OperationCanceledException or SocketException or ObjectDisposedException)
        {
            await Task.WhenAll(connections);
        }
    }

    private static async Task ReadBodyAsync(StreamReader reader, StringBuilder request, CancellationToken cancellationToken)
    {
        const string Header = "Content-Length: ";
        string? length = request.ToString().Split(Environment.NewLine)
            .FirstOrDefault(x => x.StartsWith(Header, StringComparison.OrdinalIgnoreCase));
        int remaining = length is null ? 0 : int.Parse(length[Header.Length..], CultureInfo.InvariantCulture);
        char[] buffer = new char[4096];
        request.AppendLine();
        while (remaining > 0 && await reader.ReadAsync(buffer, cancellationToken) is > 0 and int read)
        {
            request.Append(buffer, 0, read);
            remaining -= Encoding.UTF8.GetByteCount(buffer, 0, read);
        }
    }

    private async Task HandleAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                NetworkStream stream = client.GetStream();
                using var reader = new StreamReader(stream, leaveOpen: true);
                var request = new StringBuilder();
                while (await reader.ReadLineAsync(this._stop.Token) is { Length: > 0 } line)
                {
                    request.AppendLine(line);
                }

                await ReadBodyAsync(reader, request, this._stop.Token);
                this._requests.Enqueue(request.ToString());
                await this.Response(request.ToString(), stream, this._stop.Token);
            }
            catch (Exception exception) when (exception is IOException or OperationCanceledException)
            {
                // The client went away or the test ended.
            }
        }
    }
}
