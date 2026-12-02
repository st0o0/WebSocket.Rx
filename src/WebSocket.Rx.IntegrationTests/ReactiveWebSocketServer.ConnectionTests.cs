using System.Net.WebSockets;
using WebSocket.Rx.IntegrationTests.Internal;

namespace WebSocket.Rx.IntegrationTests;

public class ReactiveWebSocketServerConnectionTests(ITestOutputHelper output) : ReactiveWebSocketServerTestBase(output)
{
    [Fact(Timeout = 15000)]
    public async Task Should_Accept_Client_Connection()
    {
        // Arrange & Act
        var connectionTask = WaitUntilAsync(_server.ClientConnected, () => _server.ClientCount == 1);
        using var client = await ConnectClientAsync(TestContext.Current.CancellationToken);
        await connectionTask.ConfigureAwait(true);

        // Assert
        Assert.Equal(1, _server.ClientCount);
    }

    [Fact(Timeout = 15000)]
    public async Task Should_Handle_Multiple_Clients()
    {
        // Arrange & Act
        var connectionTask1 = WaitUntilAsync(_server.ClientConnected, () => _server.ClientCount >= 1);
        using var client1 = await ConnectClientAsync(TestContext.Current.CancellationToken);
        await connectionTask1.ConfigureAwait(true);

        var connectionTask2 = WaitUntilAsync(_server.ClientConnected, () => _server.ClientCount >= 2);
        using var client2 = await ConnectClientAsync(TestContext.Current.CancellationToken);
        await connectionTask2.ConfigureAwait(true);

        // Assert
        Assert.Equal(2, _server.ClientCount);
    }

    [Fact(Timeout = 15000)]
    public async Task Should_Detect_Client_Disconnect()
    {
        // Arrange
        var connectionTask = WaitUntilAsync(_server.ClientConnected, () => _server.ClientCount == 1);
        using (var client = await ConnectClientAsync(TestContext.Current.CancellationToken))
        {
            await connectionTask.ConfigureAwait(true);
        }

        // Act
        await WaitUntilAsync(_server.ClientDisconnected, () => _server.ClientCount == 0);

        // Assert
        Assert.Equal(0, _server.ClientCount);
    }

    [Fact(Timeout = 15000)]
    public async Task Should_Reject_Non_WebSocket_Requests()
    {
        // Arrange
        using var client = new HttpClient();

        // Act & Assert
        await Assert.ThrowsAnyAsync<Exception>(() =>
            client.GetStringAsync(_serverUrl, TestContext.Current.CancellationToken));

        // Note: No event will be fired for non-websocket requests as they are rejected before connection
        await Task.Yield();
        Assert.Equal(0, _server.ClientCount);
    }

    [Fact(Timeout = 15000)]
    public async Task Should_Handle_Unexpected_Client_Disconnect()
    {
        // Arrange
        var connectionTask = WaitUntilAsync(_server.ClientConnected, () => _server.ClientCount == 1);
        var client = await ConnectClientAsync(TestContext.Current.CancellationToken);
        await connectionTask.ConfigureAwait(true);

        // Act
        client.Abort();

        // Assert
        await WaitUntilAsync(_server.ClientDisconnected, () => _server.ClientCount == 0);
        Assert.Equal(0, _server.ClientCount);
    }

    [Fact(Timeout = 15000)]
    public async Task Should_Track_Connected_Clients()
    {
        // Arrange & Act
        var connectionTask1 = WaitUntilAsync(_server.ClientConnected, () => _server.ClientCount >= 1);
        using var client1 = await ConnectClientAsync(TestContext.Current.CancellationToken);
        await connectionTask1.ConfigureAwait(true);

        var connectionTask2 = WaitUntilAsync(_server.ClientConnected, () => _server.ClientCount >= 2);
        using var client2 = await ConnectClientAsync(TestContext.Current.CancellationToken);
        await connectionTask2.ConfigureAwait(true);

        // Assert
        var connectedClients = _server.ConnectedClients;
        Assert.Equal(2, connectedClients.Count);
        Assert.All(connectedClients.Values, Assert.NotNull);
    }

    [Fact(Timeout = 15000)]
    public async Task Should_Update_ClientCount_Correctly()
    {
        // Arrange
        Assert.Equal(0, _server.ClientCount);

        // Act
        var connectionTask1 = WaitUntilAsync(_server.ClientConnected, () => _server.ClientCount == 1);
        using var client1 = await ConnectClientAsync(TestContext.Current.CancellationToken);
        await connectionTask1.ConfigureAwait(true);

        var connectionTask2 = WaitUntilAsync(_server.ClientConnected, () => _server.ClientCount == 2);
        using var client2 = await ConnectClientAsync(TestContext.Current.CancellationToken);
        await connectionTask2.ConfigureAwait(true);

        client1.Dispose();
        await WaitUntilAsync(_server.ClientDisconnected, () => _server.ClientCount == 1);

        client2.Dispose();
        await WaitUntilAsync(_server.ClientDisconnected, () => _server.ClientCount == 0);

        // Assert
        Assert.Equal(0, _server.ClientCount);
    }

    [Fact(Timeout = 15000)]
    public async Task Should_Handle_Rapid_Connect_Disconnect()
    {
        // Act
        for (var i = 0; i < 10; i++)
        {
            var connectionTask = WaitUntilAsync(_server.ClientConnected, () => _server.ClientCount == 1);
            using var client = await ConnectClientAsync(TestContext.Current.CancellationToken);
            await connectionTask.ConfigureAwait(true);
        }

        // Assert
        await WaitUntilAsync(_server.ClientDisconnected, () => _server.ClientCount == 0);
        Assert.Equal(0, _server.ClientCount);
    }

    [Fact(Timeout = 15000)]
    public async Task Should_Handle_10_Concurrent_Clients()
    {
        // Arrange
        var clients = new List<ClientWebSocket>();
        try
        {
            // Act
            for (var i = 0; i < 10; i++)
            {
                var connectionTask = WaitUntilAsync(_server.ClientConnected, () => _server.ClientCount >= i + 1);
                clients.Add(await ConnectClientAsync(TestContext.Current.CancellationToken));
                await connectionTask.ConfigureAwait(true);
            }

            // Assert
            Assert.Equal(10, _server.ClientCount);
        }
        finally
        {
            foreach (var c in clients)
            {
                c.Dispose();
            }
        }
    }
}
