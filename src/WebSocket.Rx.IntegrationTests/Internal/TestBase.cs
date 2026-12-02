using R3;

namespace WebSocket.Rx.IntegrationTests.Internal;

public abstract class TestBase(ITestOutputHelper output)
{
    protected readonly ITestOutputHelper _output = output;
    protected const int DefaultHelperTimeoutMs = 30000;

    protected async Task<T> WaitForEventAsync<T>(
        Observable<T> observable,
        Func<T, bool>? predicate = null,
        int? timeoutMs = null)
    {
        var timeout = timeoutMs ?? DefaultHelperTimeoutMs;
        var tcs = new TaskCompletionSource<T>();
        using var cts = new CancellationTokenSource(timeout);
        await using var registration = cts.Token.Register(() =>
        {
            var msg = $"Event {typeof(T).Name} not received within {timeout}ms";
            try
            {
                _output.WriteLine($"[TIMEOUT] {msg}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.WriteLine($"Test cleanup: {ex.Message}");
            }

            tcs.TrySetException(new TimeoutException(msg));
        }).ConfigureAwait(false);

        using var subscription = observable.Subscribe(value =>
        {
            if (predicate == null || predicate(value))
            {
                tcs.TrySetResult(value);
            }
        });

        return await tcs.Task.ConfigureAwait(false);
    }

    protected async Task WaitUntilAsync<T>(
        Observable<T> observable,
        Func<bool> condition,
        int? timeoutMs = null)
    {
        var timeout = timeoutMs ?? DefaultHelperTimeoutMs;
        var tcs = new TaskCompletionSource<bool>();
        using var cts = new CancellationTokenSource(timeout);
        await using var registration = cts.Token.Register(() =>
        {
            var msg = $"Condition not met within {timeout}ms";
            try
            {
                _output.WriteLine($"[TIMEOUT] {msg}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.WriteLine($"Test cleanup: {ex.Message}");
            }

            tcs.TrySetException(new TimeoutException(msg));
        }).ConfigureAwait(false);

        if (condition())
        {
            return;
        }

        // Fallback polling for robustness
        using var intervalSubscription = Observable.Interval(TimeSpan.FromMilliseconds(5)).Subscribe(_ =>
        {
            try
            {
                if (condition())
                {
                    tcs.TrySetResult(true);
                }
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
            }
        });

        IDisposable? eventSubscription = null;
        try
        {
            eventSubscription = observable.Subscribe(_ =>
            {
                try
                {
                    if (condition())
                    {
                        tcs.TrySetResult(true);
                    }
                }
                catch (Exception ex)
                {
                    tcs.TrySetException(ex);
                }
            });
        }
        catch (ObjectDisposedException ex)
        {
            System.Diagnostics.Trace.WriteLine($"Test cleanup: {ex.Message}");
        }

        using (eventSubscription)
        {
            if (condition())
            {
                tcs.TrySetResult(true);
                return;
            }

            await tcs.Task.ConfigureAwait(false);
        }
    }

    protected async Task WaitForConditionAsync(
        Func<bool> condition,
        TimeSpan? timeout = null,
        string? errorMessage = null)
    {
        timeout ??= TimeSpan.FromMilliseconds(DefaultHelperTimeoutMs);

        if (!condition())
        {
            using var cts = new CancellationTokenSource(timeout.Value);
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(2));
            try
            {
                while (await timer.WaitForNextTickAsync(cts.Token).ConfigureAwait(false))
                {
                    if (condition())
                    {
                        return;
                    }
                }
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested)
            {
                _output.WriteLine($"Condition polling stopped after {timeout.Value.TotalSeconds}s");
            }
        }

        if (!condition())
        {
            var msg = errorMessage ?? $"Condition was not met within {timeout.Value.TotalSeconds}s";
            _output.WriteLine($"[TIMEOUT] {msg}");
            throw new TimeoutException(msg);
        }
    }
}
