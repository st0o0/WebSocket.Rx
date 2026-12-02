namespace WebSocket.Rx.IntegrationTests.Internal;

public abstract class ReactiveWebSocketClientTestBase(ITestOutputHelper output) : TestBase(output), IAsyncLifetime
{
    protected WebSocketTestServer _server = null!;
    protected ReactiveWebSocketClient? _client;

    public async ValueTask InitializeAsync()
    {
        _server = new WebSocketTestServer();
        await _server.StartAsync().ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        if (_client is not null)
        {
            await _client.DisposeAsync().ConfigureAwait(false);
        }

        await _server.DisposeAsync().ConfigureAwait(false);
    }
}
