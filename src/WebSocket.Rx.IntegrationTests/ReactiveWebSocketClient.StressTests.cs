using System.Net.WebSockets;
using R3;
using WebSocket.Rx.IntegrationTests.Internal;

namespace WebSocket.Rx.IntegrationTests;

public class ReactiveWebSocketClientStressTests(ITestOutputHelper output) : ReactiveWebSocketClientTestBase(output)
{
    [Fact(Timeout = 30000)]
    public async Task LargeMessage_ShouldSendAndReceiveCorrectly()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));
        _client.IsTextMessageConversionEnabled = true;

        var largeMessage = new string('A', 1024 * 1024);
        var messageReceivedTask = WaitForEventAsync(_client.MessageReceived, msg => msg.Text.ToString() == largeMessage);

        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);
        await WaitForConditionAsync(() => _server.ClientCount > 0);

        // Act
        await _server.SendToAllAsync(largeMessage);
        var received = await messageReceivedTask.ConfigureAwait(true);

        // Assert
        Assert.Equal(largeMessage, received.Text.ToString());
    }

    [Fact(Timeout = 30000)]
    public async Task RapidConnectDisconnect_ShouldHandleGracefully()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));

        // Act
        for (var i = 0; i < 5; i++)
        {
            await _client.StartOrFailAsync(TestContext.Current.CancellationToken);
            await _client.StopAsync(WebSocketCloseStatus.NormalClosure, "Rapid test",
                TestContext.Current.CancellationToken);
            await WaitUntilAsync(_client.DisconnectionHappened, () => !_client.IsRunning);
        }

        // Assert
        Assert.False(_client.IsRunning);
    }

    [Fact(Timeout = 30000)]
    public async Task InactivityTimeout_OnConnectionLost_ShouldReconnectQuickly()
    {
        // Arrange
        var server2 = new WebSocketTestServer();
        await server2.StartAsync();

        _client = new ReactiveWebSocketClient(new Uri(server2.WebSocketUrl));
        _client.KeepAliveInterval = TimeSpan.FromMilliseconds(50);
        _client.KeepAliveTimeout = TimeSpan.FromSeconds(1);
        _client.ConnectTimeout = TimeSpan.FromSeconds(2);
        _client.IsReconnectionEnabled = true;

        var reconnectionTask = WaitForEventAsync(_client.ConnectionHappened, c => c.Reason == ConnectReason.Reconnected);

        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);

        // Act - dispose the server to force TCP connection closed
        await server2.DisposeAsync();

        // Restart a server on the same URL so the client can reconnect
        var server3 = new WebSocketTestServer(server2.Port);
        await server3.StartAsync();

        try
        {
            // Assert
            var result = await reconnectionTask.ConfigureAwait(true);
            Assert.Equal(ConnectReason.Reconnected, result.Reason);
        }
        finally
        {
            await server3.DisposeAsync();
        }
    }

    [Fact(Timeout = 30000)]
    public async Task MultipleReconnects_InParallel_ShouldNotCauseConcurrencyIssues()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);

        // Act
        var tasks = new Task[10];
        for (var i = 0; i < 10; i++)
        {
            tasks[i] = Task.Run(async () => await _client.ReconnectAsync(TestContext.Current.CancellationToken).ConfigureAwait(false),
                TestContext.Current.CancellationToken);
        }

        await Task.WhenAll(tasks);

        // Assert - parallel reconnects must not deadlock or corrupt state
        Assert.True(_client.IsStarted);

        // Individual reconnects may fail under load; verify the client is still functional
        await _client.ReconnectOrFailAsync(TestContext.Current.CancellationToken);
        Assert.Multiple(() =>
        {
            Assert.True(_client.IsStarted);
            Assert.True(_client.IsRunning);
        });
    }
}
