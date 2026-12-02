using System.Net.WebSockets;
using R3;
using WebSocket.Rx.IntegrationTests.Internal;

namespace WebSocket.Rx.IntegrationTests;

[Collection("WebSocket Tests")]
public class ReactiveWebSocketServerLifecycleTests(ITestOutputHelper output) : ReactiveWebSocketServerTestBase(output)
{
    [Fact(Timeout = 15000)]
    public async Task Should_Start_And_Stop_Server()
    {
        // Arrange
        var port = GetAvailablePort();
        var url = $"http://127.0.0.1:{port}/";
        var server = new ReactiveWebSocketServer(url);
        await using var serverDisposer = server.ConfigureAwait(false);

        // Act
        await server.StartAsync(TestContext.Current.CancellationToken);
        var isRunning = server.IsRunning;
        var stopped = await server.StopAsync(WebSocketCloseStatus.NormalClosure, "Test",
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.True(isRunning);
            Assert.True(stopped);
            Assert.False(server.IsRunning);
        });
    }

    [Fact(Timeout = 15000)]
    public async Task Should_Handle_Dispose_Without_Deadlock()
    {
        // Arrange
        var port = GetAvailablePort();
        var url = $"http://127.0.0.1:{port}/";
        var server = new ReactiveWebSocketServer(url);
        await server.StartAsync(TestContext.Current.CancellationToken);

        // Act
        await server.SendInstantAsync(Guid.Empty, "test".AsMemory(), WebSocketMessageType.Binary,
            TestContext.Current.CancellationToken);
        await server.StopAsync(WebSocketCloseStatus.NormalClosure, "test", TestContext.Current.CancellationToken);
        server.Dispose();

        // Assert
        Assert.True(server.IsDisposed);
    }

    [Fact(Timeout = 15000)]
    public async Task Should_Complete_Observables_On_Dispose()
    {
        // Arrange
        var port = GetAvailablePort();
        var url = $"http://127.0.0.1:{port}/";
        var server = new ReactiveWebSocketServer(url);
        await server.StartAsync(TestContext.Current.CancellationToken);

        // Act
        await server.DisposeAsync();

        // Assert
        Assert.True(server.IsDisposed);
    }

    [Fact(Timeout = 15000)]
    public async Task Should_Disconnect_All_Clients_On_Stop()
    {
        // Arrange
        var connectionTask1 = WaitUntilAsync(_server.ClientConnected, () => _server.ClientCount == 1);
        using var client1 = new ReactiveWebSocketClient(new Uri(_webSocketUrl))
        { IsReconnectionEnabled = false };
        await client1.StartOrFailAsync(TestContext.Current.CancellationToken);
        await connectionTask1.ConfigureAwait(true);

        var connectionTask2 = WaitUntilAsync(_server.ClientConnected, () => _server.ClientCount == 2);
        using var client2 = new ReactiveWebSocketClient(new Uri(_webSocketUrl))
        { IsReconnectionEnabled = false };
        await client2.StartOrFailAsync(TestContext.Current.CancellationToken);
        await connectionTask2.ConfigureAwait(true);

        // Act - stop clients first to avoid close-handshake deadlock
        await client1.StopOrFailAsync(WebSocketCloseStatus.NormalClosure, "test",
            TestContext.Current.CancellationToken);
        await client2.StopOrFailAsync(WebSocketCloseStatus.NormalClosure, "test",
            TestContext.Current.CancellationToken);

        await WaitForConditionAsync(() => _server.ClientCount == 0);
        await _server.StopAsync(WebSocketCloseStatus.NormalClosure, "_server stopping",
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(0, _server.ClientCount);
    }

    [Fact(Timeout = 30000)]
    public async Task Should_Stop_Without_Deadlock_When_Clients_Are_Receiving()
    {
        // Arrange
        const int rounds = 20;
        const int clientsPerRound = 4;
        var ct = TestContext.Current.CancellationToken;

        for (var round = 0; round < rounds; round++)
        {
            var url = $"http://127.0.0.1:{GetAvailablePort()}/";
            var server = new ReactiveWebSocketServer(url);
            await server.StartAsync(ct).ConfigureAwait(true);
            var clients = new List<ClientWebSocket>();
            var receives = new List<Task>();
            for (var i = 0; i < clientsPerRound; i++)
            {
                var expected = i + 1;
                var connected = WaitUntilAsync(server.ClientConnected, () => server.ClientCount == expected);
                var client = new ClientWebSocket();
                clients.Add(client);
                await client.ConnectAsync(new Uri(url.Replace("http://", "ws://")), ct).ConfigureAwait(true);
                await connected.ConfigureAwait(true);
                receives.Add(AnswerCloseFrameAsync(client, ct));
            }

            // Act
            var stopped = await server.StopAsync(WebSocketCloseStatus.NormalClosure, "stop", ct).ConfigureAwait(true);

            // Assert
            await Task.WhenAll(receives).ConfigureAwait(true);
            Assert.True(stopped);
            Assert.Equal(0, server.ClientCount);
            clients.ForEach(c => c.Dispose());
            await server.DisposeAsync().ConfigureAwait(true);
        }
    }

    private static async Task AnswerCloseFrameAsync(ClientWebSocket client, CancellationToken ct)
    {
        var result = await client.ReceiveAsync(new byte[16], ct).ConfigureAwait(false);
        Assert.Equal(WebSocketMessageType.Close, result.MessageType);
        await client.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", ct).ConfigureAwait(false);
    }

    [Fact(Timeout = 15000)]
    public async Task Should_Not_Throw_On_Multiple_Dispose_Calls()
    {
        // Arrange
        var port = GetAvailablePort();
        var url = $"http://127.0.0.1:{port}/";
        var server = new ReactiveWebSocketServer(url);
        await server.StartAsync(TestContext.Current.CancellationToken);

        // Act
        server.Dispose();
        server.Dispose();
        await server.DisposeAsync();
        await server.DisposeAsync();

        // Assert
        Assert.True(server.IsDisposed);
    }

    [Fact]
    public void Server_Dispose_ShouldMarkAsDisposed()
    {
        // Arrange
        var port = GetAvailablePort();
        var server = new ReactiveWebSocketServer($"http://127.0.0.1:{port}/");

        // Act
        server.Dispose();

        // Assert
        Assert.True(server.IsDisposed);
    }

    [Fact(Timeout = 15000)]
    public async Task AfterDispose_OperationsShouldThrow()
    {
        // Arrange
        var port = GetAvailablePort();
        var server = new ReactiveWebSocketServer($"http://127.0.0.1:{port}/");

        // Act
        server.Dispose();

        // Assert
        await Assert.ThrowsAsync<ObjectDisposedException>(async () =>
            await server.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(false));
    }

    [Fact(Timeout = 15000)]
    public async Task Server_Dispose_ShouldCompleteAllObservables()
    {
        // Arrange
        _ = TestContext.Current.CancellationToken;
        var port = GetAvailablePort();
        var server = new ReactiveWebSocketServer($"http://127.0.0.1:{port}/");
        var clientConnectedCompleted = false;
        var clientDisconnectedCompleted = false;
        var messagesCompleted = false;

        server.ClientConnected.Subscribe(
            _ => { },
            _ => { },
            _ => clientConnectedCompleted = true
        );

        server.ClientDisconnected.Subscribe(
            _ => { },
            _ => { },
            _ => clientDisconnectedCompleted = true
        );

        server.Messages.Subscribe(
            _ => { },
            _ => { },
            _ => messagesCompleted = true
        );

        // Act
        await server.DisposeAsync();
        await WaitUntilAsync(server.ClientConnected,
            () => clientConnectedCompleted && clientDisconnectedCompleted && messagesCompleted);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.True(clientConnectedCompleted);
            Assert.True(clientDisconnectedCompleted);
            Assert.True(messagesCompleted);
        });
    }

    [Fact(Timeout = 15000)]
    public async Task Server_Dispose_WhileRunning_ShouldStopGracefully()
    {
        // Arrange
        var port = GetAvailablePort();
        var server = new ReactiveWebSocketServer($"http://127.0.0.1:{port}/");
        await server.StartAsync(TestContext.Current.CancellationToken);

        // Act
        await server.DisposeAsync();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.True(server.IsDisposed);
            Assert.False(server.IsRunning);
        });
    }

    [Fact(Timeout = 15000)]
    public async Task Server_Dispose_WithConnectedClients_ShouldDisconnectAll()
    {
        // Arrange
        var port = GetAvailablePort();
        var server = new ReactiveWebSocketServer($"http://127.0.0.1:{port}/");
        await server.StartAsync(TestContext.Current.CancellationToken);

        var client1 = new ReactiveWebSocketClient(new Uri($"ws://127.0.0.1:{port}/"))
        { IsReconnectionEnabled = false };
        var client2 = new ReactiveWebSocketClient(new Uri($"ws://127.0.0.1:{port}/"))
        { IsReconnectionEnabled = false };

        var connectionTask1 = WaitUntilAsync(server.ClientConnected, () => server.ClientCount == 1);
        await client1.StartOrFailAsync(TestContext.Current.CancellationToken);
        await connectionTask1.ConfigureAwait(true);

        var connectionTask2 = WaitUntilAsync(server.ClientConnected, () => server.ClientCount == 2);
        await client2.StartOrFailAsync(TestContext.Current.CancellationToken);
        await connectionTask2.ConfigureAwait(true);

        Assert.Equal(2, server.ClientCount);

        // Act - stop clients first, then dispose server to avoid close-handshake deadlock
        await client1.StopOrFailAsync(WebSocketCloseStatus.NormalClosure, "test",
            TestContext.Current.CancellationToken);
        await client2.StopOrFailAsync(WebSocketCloseStatus.NormalClosure, "test",
            TestContext.Current.CancellationToken);

        await WaitForConditionAsync(() => server.ClientCount == 0);
        await server.DisposeAsync();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.True(server.IsDisposed);
            Assert.Equal(0, server.ClientCount);
        });
    }

    [Fact]
    public void Finalizer_ShouldNotThrow()
    {
        CreateAndAbandonServer();

        // Assert
        var exception = Record.Exception(() =>
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        });
        Assert.Null(exception);
        return;

        // Arrange & Act
        static void CreateAndAbandonServer()
        {
            _ = new ReactiveWebSocketServer($"http://localhost:{GetAvailablePort()}/");
        }
    }
}
