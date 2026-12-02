using System.Net;
using WebSocket.Rx.UnitTests.Internal;

namespace WebSocket.Rx.UnitTests;

public class ServerWebSocketAdapterLifecycleTests(ITestOutputHelper output) : ServerWebSocketAdapterTestBase(output)
{
    [Fact]
    public void Constructor_ShouldInitializeAdapter()
    {
        // Act
        _adapter = new ReactiveWebSocketServer.ServerWebSocketAdapter(_mockWebSocket,
            new Metadata(Guid.Empty, IPAddress.Any, 0));

        // Assert
        Assert.Equal(_mockWebSocket, _adapter.NativeServerSocket);
        Assert.True(_adapter.IsStarted);
        Assert.True(_adapter.IsRunning);
    }

    [Fact]
    public void Constructor_WithNullSocket_ShouldThrowArgumentNullException()
    {
        // Act & Assert
        Assert.Throws<ArgumentNullException>(() =>
            new ReactiveWebSocketServer.ServerWebSocketAdapter(null!, new Metadata(Guid.Empty, IPAddress.Any, 0)));
    }

    [Fact]
    public void Dispose_CalledTwice_ShouldNotThrow()
    {
        // Arrange
        _adapter = new ReactiveWebSocketServer.ServerWebSocketAdapter(_mockWebSocket,
            new Metadata(Guid.Empty, IPAddress.Any, 0));
        _adapter.Dispose();

        // Act
        var exception = Record.Exception(() => _adapter.Dispose());

        // Assert
        Assert.Null(exception);
    }

    [Fact(Timeout = 5000)]
    public async Task DisposeAsync_ShouldMarkAsDisposed()
    {
        // Arrange
        _adapter = new ReactiveWebSocketServer.ServerWebSocketAdapter(_mockWebSocket,
            new Metadata(Guid.Empty, IPAddress.Any, 0));

        // Act
        await _adapter.DisposeAsync().AsTask().WaitAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.True(_adapter.IsDisposed);
    }

    [Fact(Timeout = 5000)]
    public async Task Dispose_MultipleTimes_ShouldBeIdempotent()
    {
        // Arrange
        _adapter = new ReactiveWebSocketServer.ServerWebSocketAdapter(_mockWebSocket,
            new Metadata(Guid.Empty, IPAddress.Any, 0));

        // Act
        await _adapter.DisposeAsync().AsTask().WaitAsync(TestContext.Current.CancellationToken);
        await _adapter.DisposeAsync().AsTask().WaitAsync(TestContext.Current.CancellationToken);
        _adapter.Dispose();

        // Assert
        Assert.True(_adapter.IsDisposed);
    }
}
