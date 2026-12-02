using System.Net.WebSockets;
using R3;
using WebSocket.Rx.IntegrationTests.Internal;

namespace WebSocket.Rx.IntegrationTests;

public class ReactiveWebSocketClientLifecycleTests(ITestOutputHelper output) : ReactiveWebSocketClientTestBase(output)
{
    [Fact]
    public void Constructor_WithValidUri_ShouldSetProperties()
    {
        // Arrange & Act
        var uri = new Uri(_server.WebSocketUrl);
        _client = new ReactiveWebSocketClient(uri);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.Equal(uri, _client.Url);
            Assert.False(_client.IsStarted);
            Assert.False(_client.IsRunning);
            Assert.NotNull(_client.MessageReceived);
            Assert.NotNull(_client.ConnectionHappened);
            Assert.NotNull(_client.DisconnectionHappened);
        });
    }

    [Fact]
    public void Constructor_WithNullUri_ShouldThrowArgumentNullException()
    {
        // Act & Assert
        Assert.Throws<ArgumentNullException>(() => new ReactiveWebSocketClient(null!));
    }

    [Fact(Timeout = 15000)]
    public async Task StartOrFail_WhenNotStarted_ShouldConnect()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));
        var connected = false;
        _client.ConnectionHappened.Subscribe(_ => connected = true);

        // Act
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.True(_client.IsStarted);
            Assert.True(_client.IsRunning);
        });
        await WaitUntilAsync(_client.ConnectionHappened, () => _client.IsRunning);
        Assert.True(connected);
    }

    [Fact(Timeout = 15000)]
    public async Task StartOrFail_WhenAlreadyStarted_ShouldNotConnectAgain()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);
        var connectionCount = 0;
        _client.ConnectionHappened.Subscribe(_ => connectionCount++);

        // Act
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);
        await Task.Yield();

        // Assert
        Assert.Equal(0, connectionCount);
    }

    [Fact(Timeout = 15000)]
    public async Task Start_WithConnectionError_ShouldNotThrow()
    {
        // Arrange
        using var endpoint = new RejectingEndpoint();
        _client = new ReactiveWebSocketClient(endpoint.WebSocketUri);
        var error = false;
        _client.ErrorOccurred.Subscribe(d => error = true);

        // Act
        await _client.StartAsync(TestContext.Current.CancellationToken);

        // Assert
        await WaitForConditionAsync(() => error, TimeSpan.FromSeconds(5), "ErrorOccurred was not observed in time");
        Assert.True(error);
    }

    [Fact(Timeout = 15000)]
    public async Task StartOrFail_WithInvalidUri_ShouldThrow()
    {
        // Arrange
        using var endpoint = new RejectingEndpoint();
        _client = new ReactiveWebSocketClient(endpoint.WebSocketUri);

        // Act & Assert
        await Assert.ThrowsAnyAsync<Exception>(() => _client.StartOrFailAsync(TestContext.Current.CancellationToken));
    }

    [Fact(Timeout = 15000)]
    public async Task Stop_WhenRunning_ShouldDisconnect()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);
        var disconnected = new TaskCompletionSource<bool>();
        var disconnectedTask = disconnected.Task;
        _client.DisconnectionHappened
            .Where(x => x.Reason is DisconnectReason.ClientInitiated)
            .Take(1)
            .Subscribe(x => disconnected.SetResult(true));

        // Act
        var result = await _client.StopAsync(WebSocketCloseStatus.NormalClosure, "Test stop",
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.True(result);
            Assert.False(_client.IsStarted);
            Assert.False(_client.IsRunning);
        });
        Assert.True(await disconnectedTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        Assert.True(disconnectedTask.IsCompletedSuccessfully);
    }

    [Fact(Timeout = 15000)]
    public async Task Stop_WhenNotStarted_ShouldReturnFalse()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));

        // Act
        var result = await _client.StopAsync(WebSocketCloseStatus.NormalClosure, "Test",
            TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result);
    }

    [Fact(Timeout = 15000)]
    public async Task StopOrFail_WhenRunning_ShouldStopSuccessfully()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _client.StopOrFailAsync(WebSocketCloseStatus.NormalClosure, "Test",
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.True(result);
            Assert.False(_client.IsStarted);
        });
    }

    [Fact]
    public void Dispose_ShouldMarkAsDisposed()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));

        // Act
        _client.Dispose();

        // Assert
        Assert.True(_client.IsDisposed);
    }

    [Fact(Timeout = 15000)]
    public async Task DisposeAsync_ShouldMarkAsDisposed()
    {
        // Arrange
        _ = TestContext.Current.CancellationToken;
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));

        // Act
        await _client.DisposeAsync();

        // Assert
        Assert.True(_client.IsDisposed);
    }

    [Fact]
    public void Dispose_MultipleTimes_ShouldBeIdempotent()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));

        // Act
        _client.Dispose();
        _client.Dispose();
        _client.Dispose();

        // Assert
        Assert.True(_client.IsDisposed);
    }

    [Fact(Timeout = 15000)]
    public async Task DisposeAsync_MultipleTimes_ShouldBeIdempotent()
    {
        // Arrange
        _ = TestContext.Current.CancellationToken;
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));

        // Act
        await _client.DisposeAsync();
        await _client.DisposeAsync();
        await _client.DisposeAsync();

        // Assert
        Assert.True(_client.IsDisposed);
    }

    [Fact(Timeout = 15000)]
    public async Task AfterDispose_OperationsShouldThrowOrReturnFalse()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));

        // Act
        _client.Dispose();

        // Assert - StartOrFailAsync should throw ObjectDisposedException
        await Assert.ThrowsAsync<ObjectDisposedException>(
            () => _client.StartOrFailAsync(TestContext.Current.CancellationToken));

        // StartAsync swallows the exception silently after dispose
        await _client.StartAsync(TestContext.Current.CancellationToken);

        var result = _client.TrySend("test".AsMemory(), WebSocketMessageType.Text);
        Assert.False(result);
    }

    [Fact(Timeout = 15000)]
    public async Task Dispose_ShouldCompleteAllObservables()
    {
        // Arrange
        _ = TestContext.Current.CancellationToken;
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));
        var messageCompleted = false;
        var connectionCompleted = false;
        var disconnectionCompleted = false;

        _client.MessageReceived.Subscribe(
            _ => { },
            _ => { },
            _ => messageCompleted = true
        );

        _client.ConnectionHappened.Subscribe(
            _ => { },
            _ => { },
            _ => connectionCompleted = true
        );

        _client.DisconnectionHappened.Subscribe(
            _ => { },
            _ => { },
            _ => disconnectionCompleted = true
        );

        // Act
        await _client.DisposeAsync();
        await WaitForConditionAsync(() => messageCompleted && connectionCompleted && disconnectionCompleted);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.True(messageCompleted);
            Assert.True(connectionCompleted);
            Assert.True(disconnectionCompleted);
        });
    }

    [Fact(Timeout = 15000)]
    public async Task Dispose_WhileRunning_ShouldStopGracefully()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);

        // Act
        await _client.DisposeAsync();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.True(_client.IsDisposed);
            Assert.False(_client.IsRunning);
            Assert.False(_client.IsStarted);
        });
    }

    [Fact]
    public void Finalizer_ShouldNotThrow()
    {
        CreateAndAbandonClient();

        // Assert
        var exception = Record.Exception(() =>
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        });
        Assert.Null(exception);
        return;

        // Arrange & Act
        static void CreateAndAbandonClient()
        {
            var _ = new ReactiveWebSocketClient(new Uri("ws://localhost:8080"));
        }
    }
}
