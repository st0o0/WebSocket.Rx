using R3;
using WebSocket.Rx.IntegrationTests.Internal;

namespace WebSocket.Rx.IntegrationTests;

public class ReactiveWebSocketClientReceivingTests(ITestOutputHelper output) : ReactiveWebSocketClientTestBase(output)
{
    [Fact(Timeout = 15000)]
    public async Task MessageReceived_WhenServerSendsMessage_ShouldReceive()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));
        _client.IsTextMessageConversionEnabled = true;

        var messageTask = WaitForEventAsync(_client.MessageReceived);

        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);
        await WaitForConditionAsync(() => _server.ClientCount > 0);

        // Act
        await _server.SendToAllAsync("_server Message");
        var received = await messageTask.ConfigureAwait(true);

        // Assert
        Assert.Equal("_server Message", received.Text.ToString());
    }

    [Fact(Timeout = 15000)]
    public async Task MessageReceived_BinaryMessage_ShouldReceiveBinary()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));
        _client.IsTextMessageConversionEnabled = false;

        var messageTask = WaitForEventAsync(_client.MessageReceived);

        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);
        await WaitForConditionAsync(() => _server.ClientCount > 0);

        var testData = new byte[] { 1, 2, 3 };

        // Act
        await _server.SendBinaryToAllAsync(testData);
        var received = await messageTask.ConfigureAwait(true);

        // Assert
        Assert.Equal(testData, received.Binary.ToArray());
    }

    [Fact(Timeout = 15000)]
    public async Task StreamFakeMessage_ShouldTriggerObservable()
    {
        // Arrange
        _ = TestContext.Current.CancellationToken;
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));

        var messageTask = WaitForEventAsync(_client.MessageReceived);
        var fakeMessage = Message.Create("Fake".AsMemory());

        // Act
        _client.StreamFakeMessage(fakeMessage);
        var received = await messageTask.ConfigureAwait(true);

        // Assert
        Assert.Equal("Fake", received.Text.ToString());
    }
}
