using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;

namespace WebSocket.Rx.IntegrationTests.Internal;

public abstract class ReactiveWebSocketServerTestBase(ITestOutputHelper output) : TestBase(output), IAsyncLifetime
{
    protected ReactiveWebSocketServer _server = null!;
    protected string _serverUrl = string.Empty;
    protected string _webSocketUrl = string.Empty;

    public async ValueTask InitializeAsync()
    {
        const int maxRetries = 10;
        for (var i = 0; i < maxRetries; i++)
        {
            try
            {
                var port = GetAvailablePort();
                _serverUrl = $"http://127.0.0.1:{port}/";
                _webSocketUrl = _serverUrl.Replace("http://", "ws://");
                _server = new ReactiveWebSocketServer(_serverUrl);
                await _server.StartAsync().ConfigureAwait(false);
                _output.WriteLine($"Server started on {_serverUrl}");
                return;
            }
            catch (Exception ex) when (ex is HttpListenerException or SocketException && i < maxRetries - 1)
            {
                _output.WriteLine($"Failed to start server on attempt {i + 1}: {ex.Message}. Retrying...");
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _server.DisposeAsync().ConfigureAwait(false);
    }

    protected static int GetAvailablePort()
    {
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)socket.LocalEndPoint!).Port;
    }

    protected async Task<ClientWebSocket> ConnectClientAsync(CancellationToken ct = default)
    {
        var client = new ClientWebSocket();
        await client.ConnectAsync(new Uri(_webSocketUrl), ct).ConfigureAwait(false);
        return client;
    }

    protected static async Task<string> ReceiveTextAsync(ClientWebSocket client, CancellationToken ct = default)
    {
        var buffer = new byte[1024 * 64];
        using var ms = new MemoryStream();
        WebSocketReceiveResult result;
        do
        {
            result = await client.ReceiveAsync(buffer, ct).ConfigureAwait(false);
            ms.Write(buffer, 0, result.Count);
        } while (!result.EndOfMessage);

        return Encoding.UTF8.GetString(ms.ToArray());
    }

    protected static async Task SendTextAsync(ClientWebSocket client, string message, CancellationToken ct = default)
    {
        var bytes = Encoding.UTF8.GetBytes(message);
        await client.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, ct).ConfigureAwait(false);
    }
}
