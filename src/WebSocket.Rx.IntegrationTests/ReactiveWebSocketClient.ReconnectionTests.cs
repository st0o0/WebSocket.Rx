using System.Net.WebSockets;
using R3;
using WebSocket.Rx.IntegrationTests.Internal;

namespace WebSocket.Rx.IntegrationTests;

public class ReactiveWebSocketClientReconnectionTests(ITestOutputHelper output)
    : ReactiveWebSocketClientTestBase(output)
{
    [Fact(Timeout = 30000)]
    public async Task Reconnect_WhenStarted_ShouldReconnect()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);

        var reconnectionTask = WaitForEventAsync(_client.ConnectionHappened, c => c.Reason == ConnectReason.Reconnected);

        // Act
        await _client.ReconnectAsync(TestContext.Current.CancellationToken);
        await reconnectionTask.ConfigureAwait(true);

        // Assert
        Assert.True(_client.IsRunning);
    }

    [Fact(Timeout = 30000)]
    public async Task Reconnect_WhenNotStarted_ShouldDoNothing()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));
        var connectionCount = 0;
        _client.ConnectionHappened.Subscribe(_ => connectionCount++);

        // Act
        await _client.ReconnectAsync(TestContext.Current.CancellationToken);
        await Task.Yield();

        // Assert
        Assert.Equal(0, connectionCount);
    }

    [Fact(Timeout = 30000)]
    public async Task ReconnectOrFail_WhenNotStarted_ShouldThrow()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _client.ReconnectOrFailAsync(TestContext.Current.CancellationToken));
    }

    [Fact(Timeout = 30000)]
    public async Task ReconnectOrFail_WhenStarted_ShouldReconnect()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);

        var reconnectionTask = WaitForEventAsync(_client.ConnectionHappened, c => c.Reason == ConnectReason.Reconnected);

        // Act
        await _client.ReconnectOrFailAsync(TestContext.Current.CancellationToken);
        await reconnectionTask.ConfigureAwait(true);
        Assert.True(_client.IsRunning);
    }

    [Fact(Timeout = 30000)]
    public async Task AutoReconnect_OnConnectionLost_ShouldReconnect()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));
        _client.IsReconnectionEnabled = true;
        _client.ConnectTimeout = TimeSpan.FromSeconds(2);

        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);
        Assert.True(_client.IsRunning);

        // Act - dispose the server to force TCP connection closed, then restart for reconnection
        var port = _server.Port;
        await _server.DisposeAsync();

        await WaitForConditionAsync(() => !_client.IsRunning, errorMessage: "Client should detect disconnect");

        var server2 = new WebSocketTestServer(port);
        await server2.StartAsync();

        try
        {
            // Assert - client should auto-reconnect to the new server
            await WaitForConditionAsync(() => _client.IsRunning,
                errorMessage: "_client should reconnect to new server");
            Assert.True(_client.IsRunning);
        }
        finally
        {
            await server2.DisposeAsync();
        }
    }

    [Fact(Timeout = 30000)]
    public async Task AutoReconnect_WhenReconnectedConnectionIsDroppedImmediately_ShouldKeepReconnecting()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl))
        {
            IsReconnectionEnabled = true,
            ConnectTimeout = TimeSpan.FromMilliseconds(200)
        };
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);
        await WaitUntilAsync(_client.ConnectionHappened, () => _server.ClientCount == 1);
        _server.ConnectionsToDrop = 5;

        // Act - drop the live connection; the next five reconnects are accepted and aborted at once
        await _server.DisconnectAllAsync();

        // Assert - the client must end up on a surviving connection
        await WaitUntilAsync(_client.ConnectionHappened,
            () => _server.DroppedConnections == 5 && _server.ClientCount == 1 && _client.IsRunning);
        Assert.Equal(1, _server.ClientCount);
    }

    [Fact(Timeout = 30000)]
    public async Task AutoReconnect_WhenDisabled_ShouldNotReconnect()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));
        _client.IsReconnectionEnabled = false;

        var reconnectCount = 0;
        _client.ConnectionHappened
            .Where(c => c.Reason == ConnectReason.Reconnected)
            .Subscribe(_ => reconnectCount++);

        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);

        // Act - stop the client (simulates disconnection) and wait for it to settle
        await _client.StopAsync(WebSocketCloseStatus.NormalClosure, "Test disconnect",
            TestContext.Current.CancellationToken);
        await Task.Yield();

        // Assert - no reconnection should have occurred
        Assert.Equal(0, reconnectCount);
    }
}
