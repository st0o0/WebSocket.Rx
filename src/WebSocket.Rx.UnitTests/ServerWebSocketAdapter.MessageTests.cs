using System.Net;
using System.Net.WebSockets;
using NSubstitute;
using WebSocket.Rx.UnitTests.Internal;

namespace WebSocket.Rx.UnitTests;

public class ServerWebSocketAdapterMessageTests(ITestOutputHelper output) : ServerWebSocketAdapterTestBase(output)
{
    [Fact]
    public void Send_WithByteArray_ShouldQueueMessage()
    {
        // Arrange
        _adapter = new ReactiveWebSocketServer.ServerWebSocketAdapter(_mockWebSocket,
            new Metadata(Guid.Empty, IPAddress.Any, 0));
        var testData = new byte[] { 1, 2, 3, 4 };

        // Act
        var result = _adapter.TrySend(testData.AsMemory(), WebSocketMessageType.Binary);

        // Assert
        Assert.True(result);
    }

    [Fact]
    public void Send_WithString_ShouldQueueEncodedMessage()
    {
        // Arrange
        _adapter = new ReactiveWebSocketServer.ServerWebSocketAdapter(_mockWebSocket,
            new Metadata(Guid.Empty, IPAddress.Any, 0));
        const string testMessage = "Test message";

        // Act
        var result = _adapter.TrySend(testMessage.AsMemory(), WebSocketMessageType.Binary);

        // Assert
        Assert.True(result);
    }

    [Fact]
    public void Send_WithEmptyByteArray_ShouldReturnFalse()
    {
        // Arrange
        _adapter = new ReactiveWebSocketServer.ServerWebSocketAdapter(_mockWebSocket,
            new Metadata(Guid.Empty, IPAddress.Any, 0));

        // Act
        var result = _adapter.TrySend(new ReadOnlyMemory<char>([]), WebSocketMessageType.Binary);

        // Assert
        Assert.False(result);
    }

    [Fact]
    public void SendAsText_WithValidMessage_ShouldQueueTextMessage()
    {
        // Arrange
        _adapter = new ReactiveWebSocketServer.ServerWebSocketAdapter(_mockWebSocket,
            new Metadata(Guid.Empty, IPAddress.Any, 0));
        const string testMessage = "Text message";

        // Act
        var result = _adapter.TrySend(testMessage.AsMemory(), WebSocketMessageType.Text);

        // Assert
        Assert.True(result);
    }

    [Fact(Timeout = 5000)]
    public async Task SendInstant_WithByteArray_ShouldSendImmediately()
    {
        // Arrange
        _mockWebSocket.SendAsync(
                Arg.Any<ReadOnlyMemory<byte>>(),
                Arg.Any<WebSocketMessageType>(),
                Arg.Any<bool>(),
                Arg.Any<CancellationToken>())
            .Returns(ValueTask.CompletedTask);

        _adapter = new ReactiveWebSocketServer.ServerWebSocketAdapter(_mockWebSocket,
            new Metadata(Guid.Empty, IPAddress.Any, 0));
        var testData = new byte[] { 1, 2, 3 };

        // Act
        await _adapter.SendInstantAsync(testData.AsMemory(), WebSocketMessageType.Binary,
            TestContext.Current.CancellationToken);

        // Assert
        await _mockWebSocket.Received(1).SendAsync(
            Arg.Any<ReadOnlyMemory<byte>>(),
            WebSocketMessageType.Binary,
            true,
            Arg.Any<CancellationToken>());
    }

    [Fact(Timeout = 5000)]
    public async Task SendInstant_WithString_ShouldSendEncodedMessage()
    {
        // Arrange
        _mockWebSocket.SendAsync(
                Arg.Any<ReadOnlyMemory<byte>>(),
                Arg.Any<WebSocketMessageType>(),
                Arg.Any<bool>(),
                Arg.Any<CancellationToken>())
            .Returns(ValueTask.CompletedTask);

        _adapter = new ReactiveWebSocketServer.ServerWebSocketAdapter(_mockWebSocket,
            new Metadata(Guid.Empty, IPAddress.Any, 0));
        const string testMessage = "Instant message";

        // Act
        await _adapter.SendInstantAsync(testMessage.AsMemory(), WebSocketMessageType.Binary,
            TestContext.Current.CancellationToken);

        // Assert
        await _mockWebSocket.Received(1).SendAsync(
            Arg.Any<ReadOnlyMemory<byte>>(),
            WebSocketMessageType.Binary,
            true,
            Arg.Any<CancellationToken>());
    }

    [Fact(Timeout = 5000)]
    public async Task SendInstant_WithClosedSocket_ShouldNotSend()
    {
        // Arrange
        _mockWebSocket.State.Returns(WebSocketState.Closed);
        _adapter = new ReactiveWebSocketServer.ServerWebSocketAdapter(_mockWebSocket,
            new Metadata(Guid.Empty, IPAddress.Any, 0));
        var testData = new byte[] { 1, 2, 3 };

        // Act
        await _adapter.SendInstantAsync(testData, WebSocketMessageType.Binary, TestContext.Current.CancellationToken);

        // Assert
        await _mockWebSocket.DidNotReceive().SendAsync(
            Arg.Any<ReadOnlyMemory<byte>>(),
            Arg.Any<WebSocketMessageType>(),
            Arg.Any<bool>(),
            Arg.Any<CancellationToken>());
    }

    [Fact(Timeout = 5000)]
    public async Task StopAsync_ShouldCloseWebSocketGracefully()
    {
        // Arrange
        _mockWebSocket.CloseOutputAsync(
                Arg.Any<WebSocketCloseStatus>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        _adapter = new ReactiveWebSocketServer.ServerWebSocketAdapter(_mockWebSocket,
            new Metadata(Guid.Empty, IPAddress.Any, 0));

        // Act
        var result = await _adapter.StopAsync(
            WebSocketCloseStatus.NormalClosure,
            "Test stop",
            TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result);
        await _mockWebSocket.Received(1).CloseOutputAsync(
            WebSocketCloseStatus.NormalClosure,
            "Test stop",
            Arg.Any<CancellationToken>());
    }

    [Fact(Timeout = 5000)]
    public async Task StopAsync_WhenCloseOutputAsyncThrows_ShouldAbortConnection()
    {
        // Arrange
        _mockWebSocket.CloseOutputAsync(
                Arg.Any<WebSocketCloseStatus>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>())
            .Returns(_ => throw new WebSocketException());

        _adapter = new ReactiveWebSocketServer.ServerWebSocketAdapter(_mockWebSocket,
            new Metadata(Guid.Empty, IPAddress.Any, 0));

        // Act
        var result = await _adapter.StopAsync(
            WebSocketCloseStatus.NormalClosure,
            "Test",
            TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result);
        _mockWebSocket.Received(1).Abort();
    }
}
