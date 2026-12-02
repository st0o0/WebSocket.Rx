using System.Collections.Concurrent;
using WebSocket.Rx.Internal;

namespace WebSocket.Rx.UnitTests;

public class AsyncLockTests
{
    [Fact]
    public void Constructor_CreatesValidInstance()
    {
        // Act
        var asyncLock = new AsyncLock();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.False(asyncLock.IsLocked);
            Assert.NotNull(asyncLock);
        });
    }

    [Fact(Timeout = 5000)]
    public async Task LockAsync_ReleasesAfterDispose()
    {
        var asyncLock = new AsyncLock();

        using (await asyncLock.LockAsync(TestContext.Current.CancellationToken).ConfigureAwait(true))
        {
            Assert.True(asyncLock.IsLocked);
        }

        Assert.False(asyncLock.IsLocked);
    }

    [Fact(Timeout = 5000)]
    public async Task LockAsync_FastPath_ReturnsImmediately()
    {
        var asyncLock = new AsyncLock();

        var lockTask = asyncLock.LockAsync(TestContext.Current.CancellationToken);

        Assert.True(lockTask.IsCompletedSuccessfully);
        using var releaser = await lockTask.ConfigureAwait(true);
        Assert.True(asyncLock.IsLocked);
    }

    [Fact(Timeout = 10000)]
    public async Task Lock_NonReentrantBehavior()
    {
        var asyncLock = new AsyncLock();

        var first = await asyncLock.LockAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
        Assert.True(asyncLock.IsLocked);

        var secondTask = asyncLock.LockAsync(TestContext.Current.CancellationToken);

        Assert.False(secondTask.IsCompleted);

        first.Dispose();
        using var second = await secondTask.WaitAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
        Assert.True(asyncLock.IsLocked);
    }

    [Fact(Timeout = 10000)]
    public async Task LockAsync_SlowPath_WaitsAndAcquires()
    {
        var asyncLock = new AsyncLock();
        var holder = await asyncLock.LockAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

        var lockTask = asyncLock.LockAsync(TestContext.Current.CancellationToken);
        Assert.False(lockTask.IsCompleted);

        holder.Dispose();
        using var releaser = await lockTask.ConfigureAwait(true);
        Assert.True(asyncLock.IsLocked);
    }

    [Fact(Timeout = 10000)]
    public async Task LockAsync_ContinueWithPath_ExecutesCorrectly()
    {
        // Arrange
        var asyncLock = new AsyncLock();

        using (await asyncLock.LockAsync(TestContext.Current.CancellationToken).ConfigureAwait(true))
        {
            await Task.Yield();
        }

        var lockTask = asyncLock.LockAsync(TestContext.Current.CancellationToken);
        using var releaser = await lockTask.ConfigureAwait(true);

        Assert.True(asyncLock.IsLocked);
    }

    [Fact(Timeout = 10000)]
    public async Task MultipleConcurrentLocks_SerializesCorrectly()
    {
        var asyncLock = new AsyncLock();
        var order = new List<int>();
        const int taskCount = 10;

        var tasks = Enumerable.Range(0, taskCount)
            .Select(i => Task.Run(async () =>
            {
                using var _ = await asyncLock.LockAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
                lock (order)
                {
                    order.Add(i);
                }
            })).ToArray();

        await Task.WhenAll(tasks);

        Assert.Multiple(() =>
        {
            Assert.Equal(taskCount, order.Count);
            Assert.Equal(taskCount, order.Distinct().Count());
        });
    }

    [Fact(Timeout = 30000)]
    public async Task MultipleConcurrentLocks_NoOverlaps()
    {
        var asyncLock = new AsyncLock();
        var concurrentHolders = 0;
        var observedHolders = new ConcurrentBag<int>();

        var tasks = Enumerable.Range(0, 5).Select(_ => Task.Run(async () =>
        {
            using var t = await asyncLock.LockAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
            observedHolders.Add(Interlocked.Increment(ref concurrentHolders));
            await Task.Yield();
            Interlocked.Decrement(ref concurrentHolders);
        })).ToArray();

        await Task.WhenAll(tasks);

        Assert.Multiple(() =>
        {
            Assert.Equal(5, observedHolders.Count);
            Assert.All(observedHolders, holders => Assert.Equal(1, holders));
            Assert.Equal(0, concurrentHolders);
        });
    }

    [Fact(Timeout = 10000)]
    public async Task Releaser_MultipleDisposeCalls_Idempotent()
    {
        var asyncLock = new AsyncLock();
        var releaser = await asyncLock.LockAsync(TestContext.Current.CancellationToken);

        releaser.Dispose();
        Assert.False(asyncLock.IsLocked);

        releaser.Dispose();
        Assert.False(asyncLock.IsLocked);
    }

    [Fact(Timeout = 5000)]
    public async Task ExceptionInCriticalSection_ReleasesLock()
    {
        // Arrange
        var asyncLock = new AsyncLock();

        // Assert
        await Assert.ThrowsAsync<InvalidOperationException>(TestMethod);
        Assert.False(asyncLock.IsLocked);
        return;

        // Act
        async Task TestMethod()
        {
            using var releaser = await asyncLock.LockAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
            throw new InvalidOperationException("Test exception");
        }
    }

    [Fact(Timeout = 10000)]
    public async Task IsLocked_ReflectsRealTimeState()
    {
        var asyncLock = new AsyncLock();

        Assert.False(asyncLock.IsLocked);

        using var releaser = await asyncLock.LockAsync(TestContext.Current.CancellationToken);
        Assert.True(asyncLock.IsLocked);
    }

    [Fact(Timeout = 10000)]
    public async Task StressTest_100ConcurrentLocks()
    {
        // Arrange
        var asyncLock = new AsyncLock();
        var tasks = Enumerable.Range(0, 100).Select(_ => Task.Run(async () =>
        {
            using var t = await asyncLock.LockAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
        })).ToArray();

        // Act
        await Task.WhenAll(tasks);

        // Assert
        Assert.False(asyncLock.IsLocked);
    }

    [Fact]
    public async Task LockAsync_WithAlreadyCancelledToken_ShouldThrow()
    {
        var asyncLock = new AsyncLock();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await asyncLock.LockAsync(cts.Token).ConfigureAwait(false));
    }

    [Theory(Timeout = 10000)]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(10)]
    public async Task RepeatedLockUnlock_CorrectState(int iterations)
    {
        var asyncLock = new AsyncLock();

        for (var i = 0; i < iterations; i++)
        {
            Assert.False(asyncLock.IsLocked);
            var releaser = await asyncLock.LockAsync(TestContext.Current.CancellationToken);

            try
            {
                Assert.True(asyncLock.IsLocked);
            }
            finally
            {
                releaser.Dispose();
            }

            Assert.False(asyncLock.IsLocked);
        }
    }
}
