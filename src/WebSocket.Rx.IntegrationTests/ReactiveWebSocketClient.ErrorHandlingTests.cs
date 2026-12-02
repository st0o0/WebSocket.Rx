using System.Net.WebSockets;
using R3;
using WebSocket.Rx.IntegrationTests.Internal;

namespace WebSocket.Rx.IntegrationTests;

public class ReactiveWebSocketClientErrorHandlingTests(ITestOutputHelper output)
    : ReactiveWebSocketClientTestBase(output)
{
    private const string InvalidUrl = "ws://localhost:9999/invalid";

    [Fact(Timeout = 15000)]
    public async Task Send_EmptyByteArray_ShouldReturnFalse()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);

        // Act
        var result = _client.TrySend(new ReadOnlyMemory<byte>([]), WebSocketMessageType.Binary);

        // Assert
        Assert.False(result);
    }

    [Fact(Timeout = 15000)]
    public async Task SendAsText_EmptyByteArray_ShouldReturnFalse()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);

        // Act
        var result = _client.TrySend(new ReadOnlyMemory<char>([]), WebSocketMessageType.Text);

        // Assert
        Assert.False(result);
    }

    [Fact(Timeout = 15000)]
    public async Task SendInstant_WhenNotConnected_ShouldNotThrow()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(InvalidUrl));

        // Act & Assert
        var exception = await Record.ExceptionAsync(async () =>
        {
            await _client.SendInstantAsync("test".AsMemory(), WebSocketMessageType.Binary,
                TestContext.Current.CancellationToken).ConfigureAwait(false);
            await _client.SendInstantAsync(new byte[] { 1, 2, 3 }, WebSocketMessageType.Binary,
                TestContext.Current.CancellationToken).ConfigureAwait(false);
        });
        Assert.Null(exception);
    }

    [Fact(Timeout = 15000)]
    public async Task ConnectTimeout_WhenServerNotResponding_ShouldTimeout()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(InvalidUrl));
        _client.ConnectTimeout = TimeSpan.FromMilliseconds(50);

        var errorTask = WaitForEventAsync(_client.ErrorOccurred, e => e.Source == ErrorSource.Connection);

        // Act
        await _client.StartAsync(TestContext.Current.CancellationToken);
        var error = await errorTask.ConfigureAwait(true);

        // Assert
        Assert.Equal(ErrorSource.Connection, error.Source);
    }

    [Fact(Timeout = 15000)]
    public async Task DisconnectionHappened_WithException_ShouldIncludeException()
    {
        // Arrange
        // The endpoint closes every connection at once, so the default ConnectTimeout cannot win
        // the race and the failure is always a WebSocketException.
        using var endpoint = new RejectingEndpoint();
        _client = new ReactiveWebSocketClient(endpoint.WebSocketUri);

        var errorTask = WaitForEventAsync(_client.ErrorOccurred);

        // Act
        await _client.StartAsync(TestContext.Current.CancellationToken);
        var error = await errorTask.ConfigureAwait(true);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.Equal(ErrorSource.Connection, error.Source);
            Assert.IsType<WebSocketException>(error.Exception);
        });
    }

    [Fact]
    public void Send_NullString_ShouldReturnFalse()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(InvalidUrl));

        // Act
        var result = _client.TrySend((ReadOnlyMemory<char>)null!, WebSocketMessageType.Text);

        // Assert
        Assert.False(result);
    }

    [Fact(Timeout = 15000)]
    public async Task SendInstant_NullString_ShouldNotThrow()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);

        // Act & Assert
        var exception = await Record.ExceptionAsync(() =>
            _client.SendInstantAsync((ReadOnlyMemory<char>)null!, WebSocketMessageType.Binary,
                TestContext.Current.CancellationToken));
        Assert.Null(exception);
    }
}
