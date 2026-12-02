using System.Net.WebSockets;
using WebSocket.Rx.IntegrationTests.Internal;

namespace WebSocket.Rx.IntegrationTests;

public class IntegrationDisposeTests(ITestOutputHelper output) : ReactiveWebSocketServerTestBase(output)
{
    [Fact(Timeout = 15000)]
    public async Task Integration_ServerAndClient_BothDispose_ShouldCleanupProperly()
    {
        // Arrange
        var client = new ReactiveWebSocketClient(new Uri(_webSocketUrl));
        var connectionTask = WaitForEventAsync(_server.ClientConnected);
        await client.StartAsync(TestContext.Current.CancellationToken);
        await connectionTask.ConfigureAwait(true);

        // Act
        await client.DisposeAsync();
        await _server.DisposeAsync();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.True(client.IsDisposed);
            Assert.True(_server.IsDisposed);
        });
    }

    [Fact(Timeout = 15000)]
    public async Task Integration_MultipleClientsAndServer_AllDispose_ShouldCleanupProperly()
    {
        // Arrange
        var clients = new List<ReactiveWebSocketClient>();
        for (var i = 0; i < 5; i++)
        {
            var client = new ReactiveWebSocketClient(new Uri(_webSocketUrl));
            var connectionTask = WaitForEventAsync(_server.ClientConnected);
            await client.StartAsync(TestContext.Current.CancellationToken);
            await connectionTask.ConfigureAwait(true);
            clients.Add(client);
        }

        Assert.Equal(5, _server.ClientCount);

        // Act
        foreach (var client in clients)
        {
            await client.DisposeAsync();
        }

        await _server.DisposeAsync();

        // Assert
        Assert.Multiple(() =>
        {
            foreach (var client in clients)
            {
                Assert.True(client.IsDisposed);
            }

            Assert.True(_server.IsDisposed);
            Assert.Equal(0, _server.ClientCount);
        });
    }

    [Fact(Timeout = 15000)]
    public async Task Integration_DisposeUnderLoad_ShouldHandleGracefully()
    {
        // Arrange
        var client = new ReactiveWebSocketClient(new Uri(_webSocketUrl));
        var connectionTask = WaitForEventAsync(_server.ClientConnected);
        await client.StartAsync(TestContext.Current.CancellationToken);
        await connectionTask.ConfigureAwait(true);

        var sendTask = Task.Run(async () =>
        {
            for (var i = 0; i < 100; i++)
            {
                try
                {
                    await client.SendAsync($"Message {i}".AsMemory(), WebSocketMessageType.Text).ConfigureAwait(false);
                    await Task.Yield();
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }, TestContext.Current.CancellationToken);

        await Task.Yield();

        // Act
        await client.DisposeAsync();
        await _server.DisposeAsync();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.True(client.IsDisposed);
            Assert.True(_server.IsDisposed);
        });

        await sendTask.ConfigureAwait(true);
    }

    [Fact(Timeout = 15000)]
    public async Task Integration_ConcurrentDispose_ShouldBeThreadSafe()
    {
        // Act
        var ct = TestContext.Current.CancellationToken;
        var disposeTasks = Enumerable.Range(0, 10)
            .Select(_ => Task.Run(async () => await _server.DisposeAsync().ConfigureAwait(false), ct))
            .ToArray();

        await Task.WhenAll(disposeTasks);

        // Assert
        Assert.True(_server.IsDisposed);
    }
}
