using System.Net.WebSockets;
using NSubstitute;

namespace WebSocket.Rx.UnitTests.Internal;

public abstract class ServerWebSocketAdapterTestBase(ITestOutputHelper output) : TestBase(output), IAsyncLifetime
{
    protected readonly System.Net.WebSockets.WebSocket
        _mockWebSocket = Substitute.For<System.Net.WebSockets.WebSocket>();

    protected ReactiveWebSocketServer.ServerWebSocketAdapter? _adapter;

    public async ValueTask InitializeAsync()
    {
        _mockWebSocket.State.Returns(WebSocketState.Open);
        await Task.CompletedTask.ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        if (_adapter is not null)
        {
            await _adapter.DisposeAsync().ConfigureAwait(false);
        }
    }
}
