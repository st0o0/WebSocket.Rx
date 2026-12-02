using System.Net.WebSockets;
using WebSocket.Rx.IntegrationTests.Internal;

namespace WebSocket.Rx.IntegrationTests;

public class ReactiveWebSocketServerSendingTests(ITestOutputHelper output) : ReactiveWebSocketServerTestBase(output)
{
    [Fact(Timeout = 15000)]
    public async Task Should_Send_Text_To_Specific_Client()
    {
        // Arrange
        var connectionTask = WaitForEventAsync(_server.ClientConnected);
        using var client = await ConnectClientAsync(TestContext.Current.CancellationToken);
        await connectionTask.ConfigureAwait(true);
        var clientId = _server.ConnectedClients.Keys.First();

        // Act
        await _server.SendInstantAsync(clientId, "Hello Client".AsMemory(), WebSocketMessageType.Binary,
            TestContext.Current.CancellationToken);

        // Assert
        var received = await ReceiveTextAsync(client, TestContext.Current.CancellationToken);
        Assert.Equal("Hello Client", received);
    }

    [Fact(Timeout = 15000)]
    public async Task Should_Send_Binary_To_Specific_Client()
    {
        // Arrange
        var connectionTask = WaitForEventAsync(_server.ClientConnected);
        using var client = await ConnectClientAsync(TestContext.Current.CancellationToken);
        await connectionTask.ConfigureAwait(true);
        var clientId = _server.ConnectedClients.Keys.First();
        var binaryData = new byte[] { 5, 4, 3, 2, 1 };

        // Act
        await _server.SendInstantAsync(clientId, binaryData, WebSocketMessageType.Binary,
            TestContext.Current.CancellationToken);

        // Assert
        var buffer = new byte[1024];
        var result = await client.ReceiveAsync(buffer, CancellationToken.None);
        Assert.Equal(binaryData, buffer.Take(result.Count));
    }

    [Fact(Timeout = 15000)]
    public async Task Should_Return_False_When_Sending_To_Non_Existent_Client()
    {
        // Act
        var result = await _server.SendInstantAsync(Guid.NewGuid(), "test".AsMemory(), WebSocketMessageType.Binary,
            TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result);
    }

    [Fact(Timeout = 15000)]
    public async Task Should_Send_Multiple_Messages_To_Same_Client()
    {
        // Arrange
        var connectionTask = WaitForEventAsync(_server.ClientConnected);
        using var client = await ConnectClientAsync(TestContext.Current.CancellationToken);
        await connectionTask.ConfigureAwait(true);
        var clientId = _server.ConnectedClients.Keys.First();

        // Act
        await _server.SendInstantAsync(clientId, "Msg 1".AsMemory(), WebSocketMessageType.Binary,
            TestContext.Current.CancellationToken);
        await _server.SendInstantAsync(clientId, "Msg 2".AsMemory(), WebSocketMessageType.Binary,
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("Msg 1", await ReceiveTextAsync(client, TestContext.Current.CancellationToken));
        Assert.Equal("Msg 2", await ReceiveTextAsync(client, TestContext.Current.CancellationToken));
    }

    [Fact(Timeout = 15000)]
    public async Task TrySendAsText_Should_Return_True_For_Existing_Client()
    {
        // Arrange
        var connectionTask = WaitForEventAsync(_server.ClientConnected);
        using var client = await ConnectClientAsync(TestContext.Current.CancellationToken);
        await connectionTask.ConfigureAwait(true);
        var clientId = _server.ConnectedClients.Keys.First();

        // Act
        var result = _server.TrySend(clientId, "test".AsMemory(), WebSocketMessageType.Text);

        // Assert
        Assert.True(result);
        Assert.Equal("test", await ReceiveTextAsync(client, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void TrySendAsText_Should_Return_False_For_Non_Existent_Client()
    {
        // Act
        var result = _server.TrySend(Guid.NewGuid(), "test".AsMemory(), WebSocketMessageType.Binary);

        // Assert
        Assert.False(result);
    }

    [Fact(Timeout = 15000)]
    public async Task TrySendAsBinary_Should_Return_True_For_Existing_Client()
    {
        // Arrange
        var connectionTask = WaitForEventAsync(_server.ClientConnected);
        using var client = await ConnectClientAsync(TestContext.Current.CancellationToken);
        await connectionTask.ConfigureAwait(true);
        var clientId = _server.ConnectedClients.Keys.First();

        // Act
        var result = _server.TrySend(clientId, "test".AsMemory(), WebSocketMessageType.Binary);

        // Assert
        Assert.True(result);
        Assert.Equal("test", await ReceiveTextAsync(client, TestContext.Current.CancellationToken));
    }

    [Fact(Timeout = 15000)]
    public async Task SendInstantAsync_Should_Send_Message_Immediately()
    {
        // Arrange
        var connectionTask = WaitForEventAsync(_server.ClientConnected);
        using var client = await ConnectClientAsync(TestContext.Current.CancellationToken);
        await connectionTask.ConfigureAwait(true);
        var clientId = _server.ConnectedClients.Keys.First();

        // Act
        await _server.SendInstantAsync(clientId, "Instant message".AsMemory(), WebSocketMessageType.Binary,
            TestContext.Current.CancellationToken);

        // Assert
        var received = await ReceiveTextAsync(client, TestContext.Current.CancellationToken);
        Assert.Equal("Instant message", received);
    }

    [Fact(Timeout = 15000)]
    public async Task Should_Handle_Client_Send_After_Disconnect()
    {
        // Arrange
        var connectionTask = WaitUntilAsync(_server.ClientConnected, () => _server.ClientCount == 1);
        var client = await ConnectClientAsync(TestContext.Current.CancellationToken);
        await connectionTask.ConfigureAwait(true);
        var clientId = _server.ConnectedClients.Keys.First();
        client.Dispose();
        await WaitUntilAsync(_server.ClientDisconnected, () => _server.ClientCount == 0);

        // Act
        var result = await _server.SendInstantAsync(clientId, "test".AsMemory(), WebSocketMessageType.Binary,
            TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result);
    }
}
