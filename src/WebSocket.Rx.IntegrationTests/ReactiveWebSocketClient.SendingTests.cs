using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using R3;
using WebSocket.Rx.IntegrationTests.Internal;

namespace WebSocket.Rx.IntegrationTests;

public class ReactiveWebSocketClientSendingTests(ITestOutputHelper output) : ReactiveWebSocketClientTestBase(output)
{
    [Fact(Timeout = 15000)]
    public async Task Send_String_WhenConnected_ShouldSendMessage()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));
        var tcs = new TaskCompletionSource<string>();
        _server.OnMessageReceived += msg => tcs.TrySetResult(msg);
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);

        // Act
        var result = _client.TrySend("Hello World".AsMemory(), WebSocketMessageType.Text);
        var received = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.True(result);
            Assert.Equal("Hello World", received);
        });
    }

    [Fact(Timeout = 15000)]
    public async Task Send_ByteArray_WhenConnected_ShouldSendMessage()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));
        var tcs = new TaskCompletionSource<byte[]>();
        _server.OnBytesReceived += bytes => tcs.TrySetResult(bytes);
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);

        var testData = new byte[] { 1, 2, 3, 4, 5 };

        // Act
        var result = _client.TrySend(testData, WebSocketMessageType.Binary);
        var received = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.True(result);
            Assert.Equal(testData, received);
        });
    }

    [Fact]
    public void Send_WhenNotRunning_ShouldReturnFalse()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));

        // Act
        var result = _client.TrySend("test".AsMemory(), WebSocketMessageType.Binary);

        // Assert
        Assert.False(result);
    }

    [Fact(Timeout = 15000)]
    public async Task Send_EmptyString_ShouldReturnFalse()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);

        // Act
        var result = _client.TrySend("".AsMemory(), WebSocketMessageType.Text);

        // Assert
        Assert.False(result);
    }

    [Fact(Timeout = 15000)]
    public async Task SendInstant_String_WhenConnected_ShouldSendImmediately()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));
        var tcs = new TaskCompletionSource<string>();
        _server.OnBytesReceived += msg => tcs.TrySetResult(Encoding.UTF8.GetString(msg));
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);

        // Act
        await _client.SendInstantAsync("Instant".AsMemory(), WebSocketMessageType.Binary,
            TestContext.Current.CancellationToken);
        var received = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("Instant", received);
    }

    [Fact(Timeout = 15000)]
    public async Task SendInstantAsync_ByteArray_WhenConnected_ShouldSendMessage()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);

        var tcs = new TaskCompletionSource<byte[]>();
        _server.OnBytesReceived += bytes => tcs.TrySetResult(bytes);

        var testData = new byte[] { 5, 4, 3, 2, 1 };

        // Act
        var result = await _client.SendInstantAsync(testData, WebSocketMessageType.Binary,
            TestContext.Current.CancellationToken);
        var receivedBytes = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.True(result);
            Assert.Equal(testData, receivedBytes);
        });
    }

    [Fact(Timeout = 15000)]
    public async Task SendAsBinaryAsync_String_WhenConnected_ShouldSendMessageAsBinary()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);

        var tcs = new TaskCompletionSource<byte[]>();
        _server.OnBytesReceived += bytes => tcs.TrySetResult(bytes);

        // Act
        var result = await _client.SendAsync("BinaryString".AsMemory(), WebSocketMessageType.Binary,
            TestContext.Current.CancellationToken);
        var receivedBytes = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.True(result);
            Assert.Equal(_client.MessageEncoding.GetBytes("BinaryString"), receivedBytes);
        });
    }

    [Fact(Timeout = 15000)]
    public async Task SendAsTextAsync_String_WhenConnected_ShouldSendMessageAsText()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);

        var tcs = new TaskCompletionSource<string>();
        _server.OnMessageReceived += msg => tcs.TrySetResult(msg);

        // Act
        var result = await _client.SendAsync("Hello Text".AsMemory(), WebSocketMessageType.Text,
            TestContext.Current.CancellationToken);
        var receivedText = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.True(result);
            Assert.Equal("Hello Text", receivedText);
        });
    }

    [Fact(Timeout = 15000)]
    public async Task SendInstant_Observable_ShouldSendMessages()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));
        var receivedMessages = new ConcurrentQueue<string>();
        var tcs = new TaskCompletionSource<bool>();
        _server.OnBytesReceived += bytes =>
        {
            receivedMessages.Enqueue(Encoding.UTF8.GetString(bytes));
            if (receivedMessages.Count >= 2)
            {
                tcs.TrySetResult(true);
            }
        };
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);

        var messages = Observable.Return(Message.Create("Msg1"u8.ToArray()))
            .Concat(Observable.Return(Message.Create("Msg2"u8.ToArray())));

        // Act
        using var subscription = _client.SendInstant(messages).Subscribe();
        await tcs.Task.WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.Contains("Msg1", receivedMessages);
            Assert.Contains("Msg2", receivedMessages);
        });
    }
}
