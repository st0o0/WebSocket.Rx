using System.Collections.Concurrent;
using System.Net.WebSockets;
using R3;
using WebSocket.Rx.IntegrationTests.Internal;

namespace WebSocket.Rx.IntegrationTests;

public class ReactiveWebSocketClientKeepAliveTests(ITestOutputHelper output) : ReactiveWebSocketClientTestBase(output)
{
    [Fact(Timeout = 30000)]
    public async Task KeepAliveInterval_ShouldBeConfigurable()
    {
        // Arrange
        var keepAliveInterval = TimeSpan.FromSeconds(5);
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl))
        {
            KeepAliveInterval = keepAliveInterval
        };

        // Act
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.Equal(keepAliveInterval, _client.KeepAliveInterval);
            Assert.Equal(keepAliveInterval, _client.NativeClient.Options.KeepAliveInterval);
        });
    }

    [Fact(Timeout = 30000)]
    public async Task KeepAliveTimeout_ShouldBeConfigurable()
    {
        // Arrange
        var keepAliveTimeout = TimeSpan.FromSeconds(15);
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl))
        {
            KeepAliveTimeout = keepAliveTimeout
        };

        // Act
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.Equal(keepAliveTimeout, _client.KeepAliveTimeout);
            Assert.Equal(keepAliveTimeout, _client.NativeClient.Options.KeepAliveTimeout);
        });
    }

    [Fact(Timeout = 30000)]
    public async Task KeepAlive_ShouldApplyDefaultValues()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl));

        // Act
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.Equal(TimeSpan.FromSeconds(30), _client.KeepAliveInterval);
            Assert.Equal(TimeSpan.FromSeconds(10), _client.KeepAliveTimeout);
            Assert.Equal(TimeSpan.FromSeconds(30), _client.NativeClient.Options.KeepAliveInterval);
            Assert.Equal(TimeSpan.FromSeconds(10), _client.NativeClient.Options.KeepAliveTimeout);
        });
    }

    [Fact(Timeout = 30000)]
    public async Task KeepAlive_ShouldBeAppliedBeforeConnection()
    {
        // Arrange
        var keepAliveInterval = TimeSpan.FromSeconds(2);
        var keepAliveTimeout = TimeSpan.FromSeconds(5);

        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl))
        {
            KeepAliveInterval = keepAliveInterval,
            KeepAliveTimeout = keepAliveTimeout
        };

        // Act
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.True(_client.IsStarted);
            Assert.True(_client.IsRunning);
            Assert.Equal(keepAliveInterval, _client.NativeClient.Options.KeepAliveInterval);
            Assert.Equal(keepAliveTimeout, _client.NativeClient.Options.KeepAliveTimeout);
        });
    }

    [Fact(Timeout = 30000)]
    public async Task KeepAlive_SettingsChangedAfterConnection_ShouldNotAffectCurrentConnection()
    {
        // Arrange
        var initialInterval = TimeSpan.FromSeconds(30);
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl))
        {
            KeepAliveInterval = initialInterval
        };

        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);
        var connectedInterval = _client.NativeClient.Options.KeepAliveInterval;

        // Act
        _client.KeepAliveInterval = TimeSpan.FromSeconds(5);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.Equal(initialInterval, connectedInterval);
            Assert.Equal(TimeSpan.FromSeconds(5), _client.KeepAliveInterval);
            Assert.Equal(initialInterval, _client.NativeClient.Options.KeepAliveInterval);
        });
    }

    [Fact(Timeout = 30000)]
    public async Task KeepAlive_AfterReconnect_ShouldApplyNewSettings()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl))
        {
            KeepAliveInterval = TimeSpan.FromSeconds(30),
            KeepAliveTimeout = TimeSpan.FromSeconds(10)
        };

        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);

        _client.KeepAliveInterval = TimeSpan.FromSeconds(5);
        _client.KeepAliveTimeout = TimeSpan.FromSeconds(3);

        // Act
        await _client.ReconnectOrFailAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.Equal(TimeSpan.FromSeconds(5), _client.NativeClient.Options.KeepAliveInterval);
            Assert.Equal(TimeSpan.FromSeconds(3), _client.NativeClient.Options.KeepAliveTimeout);
        });
    }

    [Fact(Timeout = 30000)]
    public async Task KeepAlive_WithZeroInterval_ShouldDisableKeepAlive()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl))
        {
            KeepAliveInterval = TimeSpan.Zero
        };

        // Act
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(TimeSpan.Zero, _client.KeepAliveInterval);
        Assert.Equal(TimeSpan.Zero, _client.NativeClient.Options.KeepAliveInterval);
    }

    [Fact(Timeout = 30000)]
    public async Task KeepAlive_ConnectionShouldStayAliveWithinInterval()
    {
        // Arrange
        var receivedMessages = new ConcurrentQueue<Message>();
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl))
        {
            KeepAliveInterval = TimeSpan.FromMilliseconds(500),
            IsTextMessageConversionEnabled = true
        };

        _client.MessageReceived.Subscribe(receivedMessages.Enqueue);

        // Act
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);
        await WaitForConditionAsync(() => _server.ClientCount > 0);
        var messageTask = WaitForEventAsync(_client.MessageReceived, m => m.Text.ToString() == "test");
        await _server.SendToAllAsync("test");
        await messageTask.ConfigureAwait(true);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.True(_client.IsRunning);
            Assert.Equal(WebSocketState.Open, _client.NativeClient.State);
            var item = Assert.Single(receivedMessages);
            Assert.Equal("test", item.Text.ToString());
        });
    }

    [Fact(Timeout = 30000)]
    public async Task KeepAlive_MultipleReconnects_ShouldMaintainSettings()
    {
        // Arrange
        var keepAliveInterval = TimeSpan.FromSeconds(3);
        var keepAliveTimeout = TimeSpan.FromSeconds(2);

        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl))
        {
            KeepAliveInterval = keepAliveInterval,
            KeepAliveTimeout = keepAliveTimeout
        };

        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);

        for (var i = 0; i < 3; i++)
        {
            await _client.ReconnectOrFailAsync(TestContext.Current.CancellationToken);

            Assert.Equal(keepAliveInterval, _client.NativeClient.Options.KeepAliveInterval);
            Assert.Equal(keepAliveTimeout, _client.NativeClient.Options.KeepAliveTimeout);
        }
    }

    [Fact(Timeout = 30000)]
    public async Task KeepAlive_VeryShortInterval_ShouldStillWork()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl))
        {
            KeepAliveInterval = TimeSpan.FromMilliseconds(100),
            KeepAliveTimeout = TimeSpan.FromMilliseconds(50)
        };

        // Act
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);
        await WaitForConditionAsync(() => _client.IsRunning, TimeSpan.FromMilliseconds(250));

        // Assert
        Assert.Multiple(() =>
        {
            Assert.True(_client.IsRunning);
            Assert.Equal(WebSocketState.Open, _client.NativeClient.State);
        });
    }

    [Fact(Timeout = 30000)]
    public async Task KeepAlive_VeryLongInterval_ShouldBeConfigurable()
    {
        // Arrange
        var longInterval = TimeSpan.FromMinutes(5);
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl))
        {
            KeepAliveInterval = longInterval
        };

        // Act
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.Equal(longInterval, _client.KeepAliveInterval);
            Assert.Equal(longInterval, _client.NativeClient.Options.KeepAliveInterval);
        });
    }

    [Fact(Timeout = 30000)]
    public async Task KeepAlive_TimeoutShorterThanInterval_ShouldBeAllowed()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl))
        {
            KeepAliveInterval = TimeSpan.FromSeconds(10),
            KeepAliveTimeout = TimeSpan.FromSeconds(3)
        };

        // Act
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.True(_client.KeepAliveTimeout < _client.KeepAliveInterval);
            Assert.Equal(WebSocketState.Open, _client.NativeClient.State);
        });
    }

    [Fact(Timeout = 30000)]
    public async Task KeepAlive_DuringMessageExchange_ShouldNotInterfere()
    {
        // Arrange
        var receivedCount = 0;
        var tcs = new TaskCompletionSource<bool>();
        _server.OnBytesReceived += _ =>
        {
            if (Interlocked.Increment(ref receivedCount) >= 5)
            {
                tcs.TrySetResult(true);
            }
        };

        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl))
        {
            KeepAliveInterval = TimeSpan.FromMilliseconds(200),
            KeepAliveTimeout = TimeSpan.FromMilliseconds(100)
        };

        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);

        // Act
        for (var i = 0; i < 5; i++)
        {
            await _client.SendInstantAsync($"Message {i}".AsMemory(), WebSocketMessageType.Binary,
                TestContext.Current.CancellationToken);
            await Task.Yield();
        }

        await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.Equal(5, receivedCount);
            Assert.True(_client.IsRunning);
            Assert.Equal(WebSocketState.Open, _client.NativeClient.State);
        });
    }

    [Fact(Timeout = 30000)]
    public async Task KeepAlive_AfterServerDisconnect_ShouldTriggerReconnectWithSameSettings()
    {
        // Arrange
        var disconnections = new ConcurrentQueue<Disconnected>();
        var reconnections = new ConcurrentQueue<Connected>();

        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl))
        {
            KeepAliveInterval = TimeSpan.FromSeconds(2),
            KeepAliveTimeout = TimeSpan.FromSeconds(1),
            IsReconnectionEnabled = true
        };

        _client.DisconnectionHappened.Subscribe(disconnections.Enqueue);
        _client.ConnectionHappened.Subscribe(reconnections.Enqueue);

        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);
        var initialInterval = _client.NativeClient.Options.KeepAliveInterval;

        // Act - dispose the server to force TCP disconnect, then restart for reconnection
        var port = _server.Port;
        await _server.DisposeAsync();

        var server2 = new WebSocketTestServer(port);
        await server2.StartAsync();

        try
        {
            await WaitForConditionAsync(() => disconnections.Count > 0);

            // Assert
            Assert.Multiple(() =>
            {
                Assert.True(!disconnections.IsEmpty);
                Assert.True(_client.IsStarted);
                Assert.Equal(initialInterval, _client.NativeClient.Options.KeepAliveInterval);
            });
        }
        finally
        {
            await server2.DisposeAsync();
        }
    }

    [Theory(Timeout = 30000)]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(30)]
    [InlineData(60)]
    public async Task KeepAlive_DifferentIntervals_ShouldAllWork(int seconds)
    {
        // Arrange
        var interval = TimeSpan.FromSeconds(seconds);
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl))
        {
            KeepAliveInterval = interval
        };

        // Act
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.Equal(interval, _client.KeepAliveInterval);
            Assert.Equal(WebSocketState.Open, _client.NativeClient.State);
            Assert.True(_client.IsRunning);
        });
    }

    [Fact(Timeout = 30000)]
    public async Task KeepAlive_SettingsBeforeStart_ShouldPersist()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl))
        {
            KeepAliveInterval = TimeSpan.FromSeconds(7),
            KeepAliveTimeout = TimeSpan.FromSeconds(4)
        };

        var intervalBeforeStart = _client.KeepAliveInterval;
        var timeoutBeforeStart = _client.KeepAliveTimeout;

        // Act
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.Equal(intervalBeforeStart, _client.KeepAliveInterval);
            Assert.Equal(timeoutBeforeStart, _client.KeepAliveTimeout);
            Assert.Equal(intervalBeforeStart, _client.NativeClient.Options.KeepAliveInterval);
            Assert.Equal(timeoutBeforeStart, _client.NativeClient.Options.KeepAliveTimeout);
        });
    }

    [Fact]
    public void KeepAlive_NegativeInterval_ShouldBeHandledByWebSocket()
    {
        // Arrange & Act
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl))
        {
            KeepAliveInterval = TimeSpan.FromSeconds(-1)
        };

        // Assert
        Assert.Equal(TimeSpan.FromSeconds(-1), _client.KeepAliveInterval);
    }

    [Fact(Timeout = 30000)]
    public async Task KeepAlive_InfiniteInterval_ShouldBeConfigurable()
    {
        // Arrange
        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl))
        {
            KeepAliveInterval = Timeout.InfiniteTimeSpan
        };

        // Act
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.Equal(Timeout.InfiniteTimeSpan, _client.KeepAliveInterval);
            Assert.True(_client.IsRunning);
        });
    }

    [Fact(Timeout = 30000)]
    public async Task KeepAlive_ConnectionStaysAliveWithoutActivity()
    {
        // Arrange
        var disconnectionCount = 0;

        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl))
        {
            KeepAliveInterval = TimeSpan.FromMilliseconds(200),
            KeepAliveTimeout = TimeSpan.FromMilliseconds(100)
        };

        _client.DisconnectionHappened.Subscribe(_ => Interlocked.Increment(ref disconnectionCount));

        // Act
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);
        using var waitSem = new SemaphoreSlim(0, 1);
        await waitSem.WaitAsync(TimeSpan.FromMilliseconds(600), TestContext.Current.CancellationToken);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.Equal(0, disconnectionCount);
            Assert.True(_client.IsRunning);
            Assert.Equal(WebSocketState.Open, _client.NativeClient.State);
        });
    }


    [Fact(Timeout = 30000)]
    public async Task KeepAlive_WithDisabledReconnection_ShouldStillMaintainConnection()
    {
        // Arrange
        var disconnectionCount = 0;

        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl))
        {
            KeepAliveInterval = TimeSpan.FromMilliseconds(300),
            KeepAliveTimeout = TimeSpan.FromMilliseconds(150),
            IsReconnectionEnabled = false
        };

        _client.DisconnectionHappened.Subscribe(_ => Interlocked.Increment(ref disconnectionCount));

        // Act
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);
        using var waitSem2 = new SemaphoreSlim(0, 1);
        await waitSem2.WaitAsync(TimeSpan.FromMilliseconds(1000), TestContext.Current.CancellationToken);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.Equal(0, disconnectionCount);
            Assert.True(_client.IsRunning);
            Assert.Equal(WebSocketState.Open, _client.NativeClient.State);
        });
    }

    [Fact(Timeout = 30000)]
    public async Task KeepAlive_LongIdlePeriod_ShouldKeepConnectionAlive()
    {
        // Arrange
        var disconnectionCount = 0;

        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl))
        {
            KeepAliveInterval = TimeSpan.FromMilliseconds(200),
            KeepAliveTimeout = TimeSpan.FromMilliseconds(100)
        };

        _client.DisconnectionHappened.Subscribe(_ => Interlocked.Increment(ref disconnectionCount));

        var messageReceived = false;
        _client.MessageReceived.Subscribe(_ => messageReceived = true);

        // Act
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);
        await WaitUntilAsync(_client.ConnectionHappened, () => _client.IsRunning);
        await WaitForConditionAsync(() => _server.ClientCount > 0);
        var receiveTask = WaitForEventAsync(_client.MessageReceived);
        await _server.SendToAllAsync("test");
        await receiveTask.ConfigureAwait(true);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.Equal(0, disconnectionCount);
            Assert.True(messageReceived);
            Assert.True(_client.IsRunning);
            Assert.Equal(WebSocketState.Open, _client.NativeClient.State);
        });
    }

    [Fact(Timeout = 30000)]
    public async Task KeepAlive_ServerRespondsToClientMessages_ShouldResetKeepAliveTimer()
    {
        // Arrange
        var disconnectionCount = 0;

        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl))
        {
            KeepAliveInterval = TimeSpan.FromMilliseconds(300),
            KeepAliveTimeout = TimeSpan.FromMilliseconds(150)
        };

        _client.DisconnectionHappened.Subscribe(_ => Interlocked.Increment(ref disconnectionCount));

        // Act
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);

        for (var i = 0; i < 5; i++)
        {
            await _client.SendInstantAsync($"msg{i}".AsMemory(), WebSocketMessageType.Binary,
                TestContext.Current.CancellationToken);
            await Task.Yield();
        }

        // Assert
        Assert.Multiple(() =>
        {
            Assert.Equal(0, disconnectionCount);
            Assert.True(_client.IsRunning);
            Assert.Equal(WebSocketState.Open, _client.NativeClient.State);
        });
    }

    [Fact(Timeout = 30000)]
    public async Task KeepAlive_ZeroInterval_DisablesKeepAlive_ConnectionStillWorks()
    {
        // Arrange
        var messageReceived = false;

        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl))
        {
            KeepAliveInterval = TimeSpan.Zero,
            IsTextMessageConversionEnabled = true
        };

        _client.MessageReceived.Subscribe(_ => messageReceived = true);

        // Act
        await _client.StartOrFailAsync(TestContext.Current.CancellationToken);
        await WaitUntilAsync(_client.ConnectionHappened, () => _client.IsRunning);
        await WaitForConditionAsync(() => _server.ClientCount > 0);
        var receiveTask = WaitForEventAsync(_client.MessageReceived);
        await _server.SendToAllAsync("test");
        await receiveTask.ConfigureAwait(true);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.True(messageReceived);
            Assert.True(_client.IsRunning);
            Assert.Equal(WebSocketState.Open, _client.NativeClient.State);
        });
    }

    [Fact(Timeout = 30000)]
    public async Task KeepAlive_MultipleClientsWithDifferentIntervals_ShouldWorkIndependently()
    {
        // Arrange
        var client2 = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl))
        {
            KeepAliveInterval = TimeSpan.FromMilliseconds(100),
            KeepAliveTimeout = TimeSpan.FromMilliseconds(50)
        };

        _client = new ReactiveWebSocketClient(new Uri(_server.WebSocketUrl))
        {
            KeepAliveInterval = TimeSpan.FromMilliseconds(400),
            KeepAliveTimeout = TimeSpan.FromMilliseconds(200)
        };

        try
        {
            // Act
            await _client.StartOrFailAsync(TestContext.Current.CancellationToken);
            await client2.StartOrFailAsync(TestContext.Current.CancellationToken);
            await WaitForConditionAsync(() => _client.IsRunning && client2.IsRunning, TimeSpan.FromMilliseconds(200));

            // Assert
            Assert.Multiple(() =>
            {
                Assert.True(_client.IsRunning);
                Assert.True(client2.IsRunning);
                Assert.Equal(WebSocketState.Open, _client.NativeClient.State);
                Assert.Equal(WebSocketState.Open, client2.NativeClient.State);
            });
        }
        finally
        {
            await client2.DisposeAsync();
        }
    }
}
