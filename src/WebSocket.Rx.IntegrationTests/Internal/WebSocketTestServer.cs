using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;

namespace WebSocket.Rx.IntegrationTests.Internal;

public class WebSocketTestServer(int? port = null) : IAsyncDisposable
{
    private sealed class Connection(CancellationTokenSource cts)
    {
        public CancellationTokenSource Cts { get; } = cts;
        public System.Net.WebSockets.WebSocket? Socket { get; set; }
        public Task Handler { get; set; } = Task.CompletedTask;
    }

    private readonly int? _requestedPort = port;
    private readonly HttpListener _httpListener = new();
    private readonly ConcurrentDictionary<Connection, byte> _connections = new();
    private readonly CancellationTokenSource _cts = new();
    private Task? _serverTask;
    private int _connectionsToDrop;
    private int _droppedConnections;

    public int Port { get; private set; } = port ?? 0;
    public string Url => $"http://127.0.0.1:{Port}/";
    public string WebSocketUrl => $"ws://127.0.0.1:{Port}/";
    public int ClientCount => _connections.Keys.Count(c => c.Socket?.State == WebSocketState.Open);
    public int ConnectionsToDrop { set => Volatile.Write(ref _connectionsToDrop, value); }
    public int DroppedConnections => Volatile.Read(ref _droppedConnections);
    public event Action<string>? OnMessageReceived;
    public event Action<byte[]>? OnBytesReceived;

    public Task StartAsync()
    {
        if (_requestedPort is { } fixedPort)
        {
            Port = fixedPort;
            StartListener();
            return Task.CompletedTask;
        }

        const int maxAttempts = 10;
        for (var attempt = 1; ; attempt++)
        {
            Port = GetAvailablePort();
            try
            {
                StartListener();
                return Task.CompletedTask;
            }
            catch (HttpListenerException ex) when (attempt < maxAttempts)
            {
                System.Diagnostics.Trace.WriteLine($"Test server start on port {Port} failed: {ex.Message}");
            }
        }
    }

    private void StartListener()
    {
        _httpListener.Prefixes.Clear();
        _httpListener.Prefixes.Add(Url);
        _httpListener.Start();
        _serverTask = Task.Run(() => AcceptConnectionsAsync(_cts.Token));
    }

    private async Task AcceptConnectionsAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                var context = await _httpListener.GetContextAsync().ConfigureAwait(false);

                if (context.Request.IsWebSocketRequest)
                {
                    var connection = new Connection(CancellationTokenSource.CreateLinkedTokenSource(cancellationToken));
                    _connections.TryAdd(connection, 0);
                    connection.Handler = HandleWebSocketConnectionAsync(context, connection);
                }
                else
                {
                    context.Response.StatusCode = 400;
                    context.Response.Close();
                }
            }
            catch (Exception) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (HttpListenerException)
            {
                break;
            }
        }
    }

    private async Task HandleWebSocketConnectionAsync(HttpListenerContext context, Connection connection)
    {
        WebSocketContext? wsContext = null;

        try
        {
            wsContext = await context.AcceptWebSocketAsync(null).ConfigureAwait(false);
            connection.Socket = wsContext.WebSocket;

            if (Interlocked.Decrement(ref _connectionsToDrop) >= 0)
            {
                wsContext.WebSocket.Abort();
                Interlocked.Increment(ref _droppedConnections);
                return;
            }

            await ReceiveLoopAsync(wsContext.WebSocket, connection.Cts.Token).ConfigureAwait(false);
        }
        catch (Exception)
        {
            context.Response.StatusCode = 500;
            context.Response.Close();
        }
        finally
        {
            wsContext?.WebSocket.Dispose();
        }
    }

    private async Task ReceiveLoopAsync(System.Net.WebSockets.WebSocket webSocket, CancellationToken cancellationToken)
    {
        var buffer = new byte[1024 * 4];

        try
        {
            while (webSocket.State == WebSocketState.Open && !cancellationToken.IsCancellationRequested)
            {
                var result = await webSocket.ReceiveAsync(new ArraySegment<byte>(buffer), cancellationToken).ConfigureAwait(false);

                if (result.MessageType == WebSocketMessageType.Close)
                {
                    using var closeCts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    await webSocket.CloseAsync(
                        WebSocketCloseStatus.NormalClosure,
                        "Closing",
                        closeCts.Token
                    ).ConfigureAwait(false);
                    break;
                }

                switch (result.MessageType)
                {
                    case WebSocketMessageType.Text:
                        {
                            var message = Encoding.UTF8.GetString(buffer, 0, result.Count);
                            OnMessageReceived?.Invoke(message);
                            break;
                        }
                    case WebSocketMessageType.Binary:
                        {
                            var bytes = new byte[result.Count];
                            Array.Copy(buffer, bytes, result.Count);
                            OnBytesReceived?.Invoke(bytes);
                            break;
                        }
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.WriteLine($"Test cleanup: {ex.Message}");
        }
    }

    public Task SendToAllAsync(string message)
        => SendToAllAsync(Encoding.UTF8.GetBytes(message), WebSocketMessageType.Text);

    public Task SendBinaryToAllAsync(byte[] data)
        => SendToAllAsync(data, WebSocketMessageType.Binary);

    private async Task SendToAllAsync(byte[] data, WebSocketMessageType type)
    {
        foreach (var client in _connections.Keys.Select(c => c.Socket))
        {
            if (client?.State is not WebSocketState.Open)
            {
                continue;
            }

            try
            {
                await client.SendAsync(
                    new ArraySegment<byte>(data),
                    type,
                    true,
                    CancellationToken.None
                ).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.WriteLine($"Test cleanup: {ex.Message}");
            }
        }
    }

    public async Task DisconnectAllAsync()
    {
        // Each receive loop owns its socket: cancelling the loop makes it abort and dispose the
        // socket itself, so no second thread calls Abort() on a socket with a pending receive.
        var connections = _connections.Keys.ToList();
        foreach (var connection in connections)
        {
            await connection.Cts.CancelAsync().ConfigureAwait(false);
        }

        try
        {
            await Task.WhenAll(connections.Select(c => c.Handler)).WaitAsync(TimeSpan.FromSeconds(5))
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.WriteLine($"Test cleanup: {ex.Message}");
        }

        foreach (var connection in connections)
        {
            _connections.TryRemove(connection, out _);
            connection.Cts.Dispose();
        }
    }

    private static int GetAvailablePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private int _disposed;

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.CompareExchange(ref _disposed, 1, 0) != 0)
        {
            return;
        }

        // Stop listening before dropping connections, otherwise a client that reconnects right after the
        // drop can still be accepted by this dying server.
        try
        {
            _httpListener.Stop();
            _httpListener.Close();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.WriteLine($"Test cleanup: {ex.Message}");
        }

        await _cts.CancelAsync().ConfigureAwait(false);

        if (_serverTask != null)
        {
            try
            {
                await _serverTask.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.WriteLine($"Test cleanup: {ex.Message}");
            }
        }

        await DisconnectAllAsync().ConfigureAwait(false);
        _cts.Dispose();

        GC.SuppressFinalize(this);
    }
}
