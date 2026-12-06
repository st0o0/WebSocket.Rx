using System.Net;
using System.Net.WebSockets;
using R3;
using WebSocket.Rx.IntegrationTests.Internal;

namespace WebSocket.Rx.IntegrationTests;

[Collection("WebSocket Tests")]
public class ReactiveWebSocketServerStopTests(ITestOutputHelper output) : ReactiveWebSocketServerTestBase(output)
{
    [Fact(Timeout = 15000)]
    public async Task Stop_Should_Deliver_Close_Frame_With_Status_And_Description_To_Every_Client()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var clients = new List<ClientWebSocket>();
        var receives = new List<Task<WebSocketReceiveResult>>();
        for (var i = 0; i < 3; i++)
        {
            var expected = i + 1;
            var connected = WaitUntilAsync(_server.ClientConnected, () => _server.ClientCount == expected);
            var client = await ConnectClientAsync(ct).ConfigureAwait(true);
            clients.Add(client);
            await connected.ConfigureAwait(true);
            receives.Add(client.ReceiveAsync(new byte[16], ct));
        }

        // Act
        var stopTask = _server.StopAsync(WebSocketCloseStatus.EndpointUnavailable, "maintenance", ct);
        var results = await Task.WhenAll(receives).ConfigureAwait(true);
        await Task.WhenAll(clients.Select(c =>
            c.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", ct))).ConfigureAwait(true);
        var stopped = await stopTask.ConfigureAwait(true);

        // Assert
        Assert.True(stopped);
        Assert.Equal(0, _server.ClientCount);
        Assert.All(results, result =>
        {
            Assert.Equal(WebSocketMessageType.Close, result.MessageType);
            Assert.Equal(WebSocketCloseStatus.EndpointUnavailable, result.CloseStatus);
            Assert.Equal("maintenance", result.CloseStatusDescription);
        });
        Assert.All(clients, c =>
        {
            Assert.Equal(WebSocketState.Closed, c.State);
            Assert.Equal(WebSocketCloseStatus.EndpointUnavailable, c.CloseStatus);
            Assert.Equal("maintenance", c.CloseStatusDescription);
            c.Dispose();
        });
    }

    [Fact(Timeout = 15000)]
    public async Task Stop_Should_Not_Accept_New_Connections_While_Closing_Clients()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var connected = WaitUntilAsync(_server.ClientConnected, () => _server.ClientCount == 1);
        using var existing = await ConnectClientAsync(ct).ConfigureAwait(true);
        await connected.ConfigureAwait(true);
        var existingReceive = existing.ReceiveAsync(new byte[16], ct);

        // Act: the existing client does not answer the close frame until the late connection attempt was made
        var stopTask = _server.StopAsync(WebSocketCloseStatus.NormalClosure, "stopping", ct);
        var closeFrame = await existingReceive.ConfigureAwait(true);
        using var late = new ClientWebSocket();
        var lateError = await Record.ExceptionAsync(() => late.ConnectAsync(new Uri(_webSocketUrl), ct))
            .ConfigureAwait(true);
        await existing.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", ct).ConfigureAwait(true);
        var stopped = await stopTask.ConfigureAwait(true);

        // Assert
        Assert.True(stopped);
        Assert.Equal(WebSocketMessageType.Close, closeFrame.MessageType);
        Assert.IsType<WebSocketException>(lateError);
        Assert.Equal(0, _server.ClientCount);
    }

    [Fact(Timeout = 15000)]
    public async Task Stop_Should_Abort_Client_That_Does_Not_Answer_Within_Cancellation_Bound()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var connected = WaitUntilAsync(_server.ClientConnected, () => _server.ClientCount == 1);
        using var silent = await ConnectClientAsync(ct).ConfigureAwait(true);
        await connected.ConfigureAwait(true);
        using var bound = CancellationTokenSource.CreateLinkedTokenSource(ct);
        bound.CancelAfter(TimeSpan.FromMilliseconds(500));

        // Act: the client never reads, so it can never answer the close frame
        var stopped = await _server.StopAsync(WebSocketCloseStatus.NormalClosure, "stopping", bound.Token)
            .WaitAsync(TimeSpan.FromSeconds(10), ct).ConfigureAwait(true);

        // Assert
        Assert.True(stopped);
        Assert.Equal(0, _server.ClientCount);
        Assert.False(_server.IsRunning);

        // The server sends a close frame then aborts when the client doesn't answer.
        // Depending on timing the client either reads the buffered close frame
        // (no exception, state → CloseReceived) or hits the connection reset
        // (WebSocketException, state → Aborted). Both prove the server shut down.
        var receiveException = await Record.ExceptionAsync(() => silent.ReceiveAsync(new byte[16], ct))
            .ConfigureAwait(true);
        if (receiveException is not null)
        {
            var wsEx = Assert.IsType<WebSocketException>(receiveException);
            Assert.Equal(WebSocketError.ConnectionClosedPrematurely, wsEx.WebSocketErrorCode);
            Assert.Equal(WebSocketState.Aborted, silent.State);
        }
        else
        {
            Assert.Equal(WebSocketState.CloseReceived, silent.State);
        }
    }

    [Fact(Timeout = 15000)]
    public async Task Stop_With_Silent_Client_Should_Not_Deadlock_Concurrent_Dispose()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var connected = WaitUntilAsync(_server.ClientConnected, () => _server.ClientCount == 1);
        using var silent = await ConnectClientAsync(ct).ConfigureAwait(true);
        await connected.ConfigureAwait(true);
        using var bound = CancellationTokenSource.CreateLinkedTokenSource(ct);
        bound.CancelAfter(TimeSpan.FromMilliseconds(500));

        // Act
        var stopTask = _server.StopAsync(WebSocketCloseStatus.NormalClosure, "stopping", bound.Token);
        var disposeTask = _server.DisposeAsync().AsTask();
        var both = Task.WhenAll(stopTask, disposeTask);
        await both.WaitAsync(TimeSpan.FromSeconds(12), ct).ConfigureAwait(true);

        // Assert
        Assert.True(_server.IsDisposed);
        Assert.Equal(0, _server.ClientCount);
    }
}

[Collection("WebSocket Tests")]
public class ServerWebSocketAdapterStopTests(ITestOutputHelper output) : ReactiveWebSocketServerTestBase(output)
{
    [Fact(Timeout = 15000)]
    public async Task Concurrent_Stop_Calls_Should_Share_One_Close_Handshake()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var port = GetAvailablePort();
        using var listener = new HttpListener { Prefixes = { $"http://127.0.0.1:{port}/" } };
        listener.Start();
        var contextTask = listener.GetContextAsync();
        using var client = new ClientWebSocket();
        var connectTask = client.ConnectAsync(new Uri($"ws://127.0.0.1:{port}/"), ct);
        var context = await contextTask.WaitAsync(ct).ConfigureAwait(true);
        var webSocketContext = await context.AcceptWebSocketAsync(null).ConfigureAwait(true);
        await connectTask.ConfigureAwait(true);

        var adapter = new ReactiveWebSocketServer.ServerWebSocketAdapter(webSocketContext.WebSocket,
            new Metadata(Guid.NewGuid(), IPAddress.Loopback, port));
        await using var adapterDisposer = adapter.ConfigureAwait(true);
        var disconnects = new List<Disconnected>();
        using var subscription = adapter.DisconnectionHappened.Subscribe(x => disconnects.Add(x));
        adapter.Start();
        var closeFrameTask = client.ReceiveAsync(new byte[16], ct);

        // Act: the first stop is waiting for the client to answer when the second one is requested
        var first = adapter.StopAsync(WebSocketCloseStatus.EndpointUnavailable, "first", ct);
        var closeFrame = await closeFrameTask.ConfigureAwait(true);
        var second = adapter.StopAsync(WebSocketCloseStatus.InternalServerError, "second", ct);
        await client.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", ct).ConfigureAwait(true);
        var results = await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(10), ct).ConfigureAwait(true);

        // Assert
        Assert.Equal([true, true], results);
        Assert.Equal(WebSocketMessageType.Close, closeFrame.MessageType);
        Assert.Equal(WebSocketCloseStatus.EndpointUnavailable, closeFrame.CloseStatus);
        Assert.Equal("first", closeFrame.CloseStatusDescription);
        Assert.Equal(WebSocketState.Closed, client.State);
        Assert.Equal(WebSocketState.Closed, adapter.NativeServerSocket.State);
        Assert.Equal([new Disconnected(DisconnectReason.ServerInitiated)], disconnects);
    }
}
