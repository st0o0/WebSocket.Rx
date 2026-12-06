using System.Net.WebSockets;
using System.Text;
using R3;
using WebSocket.Rx.IntegrationTests.Internal;

namespace WebSocket.Rx.IntegrationTests;

public class ReactiveWebSocketClientEncodingTests(ITestOutputHelper output) : ReactiveWebSocketClientTestBase(output)
{
    [Fact(Timeout = 15000)]
    public async Task MessageEncoding_CustomEncoding_ShouldUseCustomEncoding()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));
        _client.MessageEncoding = Encoding.ASCII;

        var receivedMessage = "";
        var messageReceivedSource = new Subject<byte[]>();
        _server.OnBytesReceived += msg => messageReceivedSource.OnNext(msg);

        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);
        await WaitUntilAsync(_client.ConnectionHappened, () => _client.IsRunning);

        // Act
        var receiveTask = WaitForEventAsync(messageReceivedSource, msg =>
        {
            receivedMessage = Encoding.ASCII.GetString(msg);
            return receivedMessage == "ASCII Text";
        });
        _client.TrySend("ASCII Text".AsMemory(), WebSocketMessageType.Binary);
        await receiveTask.ConfigureAwait(true);

        // Assert
        Assert.Equal("ASCII Text", receivedMessage);
    }

    [Fact(Timeout = 15000)]
    public async Task MessageReceived_WithTextConversion_ShouldConvertToText()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));
        _client.IsTextMessageConversionEnabled = true;

        string? receivedText = null;
        _client.MessageReceived.Subscribe(msg => receivedText = msg.Text.ToString());

        var connectTask = WaitForEventAsync(_client.ConnectionHappened);
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);
        await connectTask.ConfigureAwait(true);
        await WaitForConditionAsync(() => _server.ClientCount > 0);

        // Act
        var messageTask = WaitForEventAsync(_client.MessageReceived, msg => msg.Text.ToString() == "Converted Text");
        await _server.SendToAllAsync("Converted Text");
        var received = await messageTask.ConfigureAwait(true);

        // Assert
        Assert.Equal("Converted Text", received.Text.ToString());
    }

    [Fact(Timeout = 15000)]
    public async Task MessageReceived_WithoutTextConversion_ShouldNotConvertToText()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));
        _client.IsTextMessageConversionEnabled = false;

        char[]? receivedText = null;
        byte[]? receivedBinary = null;
        _client.MessageReceived.Subscribe(msg =>
        {
            receivedText = msg.Text.ToArray();
            receivedBinary = msg.Binary.ToArray();
        });
        var connectTask = WaitForEventAsync(_client.ConnectionHappened);
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);
        await connectTask.ConfigureAwait(true);
        await WaitForConditionAsync(() => _server.ClientCount > 0);

        // Act
        var receiveTask = WaitUntilAsync(_client.MessageReceived, () => receivedBinary != null);
        await _server.SendBinaryToAllAsync("No Conversion"u8.ToArray());
        await receiveTask.ConfigureAwait(true);

        // Assert
        Assert.NotNull(receivedText);
        Assert.Empty(receivedText);
        Assert.NotNull(receivedBinary);
        Assert.NotEmpty(receivedBinary);
    }
}
