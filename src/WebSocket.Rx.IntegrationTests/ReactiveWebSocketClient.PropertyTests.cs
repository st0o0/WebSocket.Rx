using System.Net.WebSockets;
using System.Text;
using WebSocket.Rx.IntegrationTests.Internal;

namespace WebSocket.Rx.IntegrationTests;

public class ReactiveWebSocketClientPropertyTests(ITestOutputHelper output) : ReactiveWebSocketClientTestBase(output)
{
    [Fact]
    public void Properties_DefaultValues_ShouldBeCorrect()
    {
        // Arrange & Act
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));

        // Assert
        Assert.Multiple(() =>
        {
            Assert.Equal(TimeSpan.FromSeconds(10), _client.ConnectTimeout);
            Assert.True(_client.IsReconnectionEnabled);
            Assert.True(_client.IsTextMessageConversionEnabled);
            Assert.Equal(Encoding.UTF8, _client.MessageEncoding);
        });
    }

    [Fact(Timeout = 15000)]
    public async Task NativeClient_WhenConnected_ShouldNotBeNull()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));

        // Act
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.NotNull(_client.NativeClient);
            Assert.Equal(WebSocketState.Open, _client.NativeClient.State);
        });
    }

    [Fact(Timeout = 15000)]
    public async Task SenderRunning_WhenConnected_ShouldBeTrue()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));

        // Act
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);
        await Task.Yield();

        // Assert
        Assert.True(_client.SenderRunning);
    }
}
