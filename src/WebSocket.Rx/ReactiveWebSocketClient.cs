using System.Buffers;
using System.Net.WebSockets;
using System.Text;
using System.Threading.Channels;
using Microsoft.IO;
using R3;
using WebSocket.Rx.Internal;

namespace WebSocket.Rx;

public class ReactiveWebSocketClient : IReactiveWebSocketClient
{
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly SemaphoreSlim _disposeLock = new(1, 1);
    protected internal int DisposedValue;

    protected internal readonly RecyclableMemoryStreamManager MemoryStreamManager;
    protected internal CancellationTokenSource? MainCts;
    protected internal CancellationTokenSource? ReconnectCts;
    internal readonly AsyncLock ConnectionLock = new();

    protected internal volatile bool IsReconnecting;
    private readonly object _reconnectGate = new();
    private bool _reconnectRequested;
    private volatile bool _isStarted;
    private volatile bool _isRunning;

    protected internal readonly Subject<Message> MessageReceivedSource = new();
    protected internal readonly Subject<Connected> ConnectionHappenedSource = new();
    protected internal readonly Subject<Disconnected> DisconnectionHappenedSource = new();
    protected internal readonly Subject<ErrorOccurred> ErrorOccurredSource = new();

    internal ChannelWriter<Payload> SendWriter => SendChannel.Writer;

    internal Channel<Payload> SendChannel =
        Channel.CreateUnbounded<Payload>(new UnboundedChannelOptions { SingleReader = true });

    protected internal Task? SendLoopTask;
    protected internal Task? ReceiveLoopTask;

    public ReactiveWebSocketClient(Uri url, RecyclableMemoryStreamManager? memoryStreamManager = null)
    {
        Url = url ?? throw new ArgumentNullException(nameof(url));
        MemoryStreamManager = memoryStreamManager ?? new RecyclableMemoryStreamManager();
    }

    public Uri Url { get; set; }
    public TimeSpan ConnectTimeout { get; set; } = TimeSpan.FromSeconds(10);
    public TimeSpan KeepAliveInterval { get; set; } = TimeSpan.FromSeconds(30);
    public TimeSpan KeepAliveTimeout { get; set; } = TimeSpan.FromSeconds(10);
    public bool IsReconnectionEnabled { get; set; } = true;
    public bool IsStarted { get => _isStarted; internal set => _isStarted = value; }
    public bool IsRunning { get => _isRunning; internal set => _isRunning = value; }
    public bool IsDisposed => DisposedValue != 0;
    public bool SenderRunning => SendLoopTask?.Status is TaskStatus.Running or TaskStatus.WaitingForActivation;
    public bool IsInsideLock => ConnectionLock.IsLocked;
    public bool IsTextMessageConversionEnabled { get; set; } = true;
    public Encoding MessageEncoding { get; set; } = Encoding.UTF8;
    public ClientWebSocket NativeClient { get; private set; } = new();

    public Observable<Message> MessageReceived => MessageReceivedSource.AsObservable();
    public Observable<Connected> ConnectionHappened => ConnectionHappenedSource.AsObservable();
    public Observable<Disconnected> DisconnectionHappened => DisconnectionHappenedSource.AsObservable();
    public Observable<ErrorOccurred> ErrorOccurred => ErrorOccurredSource.AsObservable();

    #region Start/Stop

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await StartOrFailAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                ErrorOccurredSource.OnNext(new ErrorOccurred(ErrorSource.Connection, ex));
            }
        }
    }

    public async Task StartOrFailAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();

        using (await ConnectionLock.LockAsync(cancellationToken).ConfigureAwait(false))
        {
            if (IsStarted)
            {
                return;
            }

            await ConnectInternalAsync(ConnectReason.Initialized, true, cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<bool> StopAsync(WebSocketCloseStatus status, string statusDescription,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await StopOrFailAsync(status, statusDescription, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                ErrorOccurredSource.OnNext(new ErrorOccurred(ErrorSource.Disconnection, ex));
            }
            return false;
        }
    }

    public async Task<bool> StopOrFailAsync(WebSocketCloseStatus status, string statusDescription,
        CancellationToken cancellationToken = default)
    {
        using (await ConnectionLock.LockAsync(cancellationToken).ConfigureAwait(false))
        {
            if (!IsStarted)
            {
                return false;
            }

            IsStarted = false;
            IsRunning = false;

            ReconnectCts?.Cancel();
            MainCts?.Cancel();

            if (NativeClient.State is WebSocketState.Open or WebSocketState.CloseReceived)
            {
                try
                {
                    using var closeCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    closeCts.CancelAfter(TimeSpan.FromSeconds(5));
                    await NativeClient.CloseAsync(status, statusDescription, closeCts.Token).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    ErrorOccurredSource.OnNext(new ErrorOccurred(ErrorSource.Disconnection, ex));
                    NativeClient.Try(x => x.Abort());
                }
            }

            DisconnectionHappenedSource.OnNext(new Disconnected(DisconnectReason.ClientInitiated));

            await CleanupAsync().ConfigureAwait(false);

            return true;
        }
    }

    protected async Task CleanupAsync()
    {
        if (IsDisposed)
        {
            return;
        }

        var tasks = new[]
        {
            SendLoopTask ?? Task.CompletedTask,
            ReceiveLoopTask ?? Task.CompletedTask
        };


        try
        {
            await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
        }
        catch (TimeoutException ex)
        {
            System.Diagnostics.Trace.WriteLine($"Cleanup timed out waiting for loops: {ex.Message}");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.WriteLine($"Cleanup error waiting for loops: {ex.Message}");
        }

        if (!IsDisposed)
        {
            NativeClient.Try(x => x.Abort());
        }
    }

    #endregion

    #region Reconnection

    public async Task ReconnectAsync(CancellationToken cancellationToken = default)
    {
        if (!IsStarted)
        {
            return;
        }

        try
        {
            using (await ConnectionLock.LockAsync(cancellationToken).ConfigureAwait(false))
            {
                await ReconnectInternalAsync(false, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            ErrorOccurredSource.OnNext(new ErrorOccurred(ErrorSource.Reconnection, ex));
        }
    }

    public async Task ReconnectOrFailAsync(CancellationToken cancellationToken = default)
    {
        if (!IsStarted)
        {
            throw new InvalidOperationException("Client not started");
        }

        using (await ConnectionLock.LockAsync(cancellationToken).ConfigureAwait(false))
        {
            await ReconnectInternalAsync(true, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task ReconnectInternalAsync(bool throwOnError, CancellationToken cancellationToken = default)
    {
        if (IsDisposed || !IsStarted)
        {
            return;
        }

        lock (_reconnectGate)
        {
            if (IsReconnecting)
            {
                return;
            }

            IsReconnecting = true;
        }

        IsRunning = false;

        try
        {
            MainCts?.Cancel();

            NativeClient.Try(x => x.Abort());
            NativeClient.Dispose();

            await Task.WhenAll(
                SendLoopTask ?? Task.CompletedTask,
                ReceiveLoopTask ?? Task.CompletedTask
            ).ConfigureAwait(false);

            await ConnectInternalAsync(ConnectReason.Reconnected, throwOnError, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            ErrorOccurredSource.OnNext(new ErrorOccurred(ErrorSource.Reconnection, ex));
            if (throwOnError)
            {
                throw;
            }
        }
        finally
        {
            lock (_reconnectGate)
            {
                IsReconnecting = false;
            }
        }
    }

    private bool TakeReconnectRequest()
    {
        lock (_reconnectGate)
        {
            var requested = _reconnectRequested;
            _reconnectRequested = false;
            return requested;
        }
    }

    private async Task ConnectInternalAsync(ConnectReason reason, bool throwOnError,
        CancellationToken cancellationToken = default)
    {
        MainCts?.Try(x => x.Dispose());
        MainCts = new CancellationTokenSource();
        NativeClient = new ClientWebSocket
        {
            Options =
            {
                KeepAliveInterval = KeepAliveInterval,
                KeepAliveTimeout = KeepAliveTimeout
            }
        };

        try
        {
            using var timeoutCts = new CancellationTokenSource(ConnectTimeout);
            using var linkedCts = CancellationTokenSource
                .CreateLinkedTokenSource(MainCts.Token, timeoutCts.Token, cancellationToken);

            await NativeClient.ConnectAsync(Url, linkedCts.Token).ConfigureAwait(false);

            IsStarted = true;
            IsRunning = true;

            var loopToken = MainCts.Token;
            SendLoopTask = Task.Run(() => SendLoopAsync(loopToken), CancellationToken.None);
            ReceiveLoopTask = Task.Run(() => ReceiveLoopAsync(loopToken), CancellationToken.None);

            ConnectionHappenedSource.OnNext(new Connected(reason));
        }
        catch (Exception ex)
        {
            NativeClient.Dispose();
            MainCts?.Cancel();

            ErrorOccurredSource.OnNext(new ErrorOccurred(ErrorSource.Connection, ex));

            if (throwOnError)
            {
                throw;
            }
        }
    }

    private async Task ScheduleReconnectAsync()
    {
        if (!IsReconnectionEnabled || IsDisposed || !IsStarted)
        {
            return;
        }

        lock (_reconnectGate)
        {
            if (IsReconnecting)
            {
                _reconnectRequested = true;
                return;
            }
        }

        var cts = new CancellationTokenSource();
        var oldCts = Interlocked.Exchange(ref ReconnectCts, cts);
        oldCts?.Try(x => x.Cancel());

        try
        {
            while (!IsDisposed && IsStarted && IsReconnectionEnabled && !cts.Token.IsCancellationRequested)
            {
                lock (_reconnectGate)
                {
                    _reconnectRequested = false;
                }

                using (await ConnectionLock.LockAsync(cts.Token).ConfigureAwait(false))
                {
                    await ReconnectInternalAsync(throwOnError: false, cts.Token).ConfigureAwait(false);
                }

                if (IsRunning && !TakeReconnectRequest())
                {
                    return;
                }

                await Task.Delay(ConnectTimeout, cts.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException ex)
        {
            System.Diagnostics.Trace.WriteLine($"Reconnect scheduling cancelled: {ex.Message}");
        }
        catch (Exception ex)
        {
            ErrorOccurredSource.OnNext(new ErrorOccurred(ErrorSource.Reconnection, ex));
        }
    }

    #endregion

    #region Send/Receive Loops

    protected async Task SendLoopAsync(CancellationToken ct)
    {
        try
        {
            await foreach (var payload in SendChannel.Reader.ReadAllAsync(ct).ConfigureAwait(false))
            {
                if (IsDisposed)
                {
                    payload.Dispose();
                    break;
                }

                using (payload)
                {
                    await SendAsync(payload.Data, payload.Type, true, ct).ConfigureAwait(false);
                }
            }
        }
        catch (ChannelClosedException ex)
        {
            System.Diagnostics.Trace.WriteLine($"Send channel closed during shutdown: {ex.Message}");
        }
        catch (OperationCanceledException ex)
        {
            System.Diagnostics.Trace.WriteLine($"Send loop cancelled: {ex.Message}");
        }
        catch (Exception ex)
        {
            ErrorOccurredSource.OnNext(new ErrorOccurred(ErrorSource.SendLoop, ex));

            if (!IsDisposed && IsReconnectionEnabled)
            {
                _ = ScheduleReconnectAsync();
            }
        }
    }

    protected virtual async Task<bool> SendAsync(ReadOnlyMemory<byte> data, WebSocketMessageType type,
        bool endOfMessage,
        CancellationToken cancellationToken = default)
    {
        await _sendLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (NativeClient.State is not WebSocketState.Open)
            {
                return false;
            }

            await NativeClient
                .SendAsync(data, type, endOfMessage, cancellationToken)
                .ConfigureAwait(false);
            return true;
        }
        finally
        {
            _sendLock.Release();
        }
    }

    private async Task ReceiveLoopAsync(CancellationToken cancellationToken)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(1024 * 16);

        try
        {
            while (!IsDisposed && NativeClient.State is WebSocketState.Open &&
                   !cancellationToken.IsCancellationRequested)
            {
                var ms = MemoryStreamManager.GetStream();
                await using var msDisposer = ms.ConfigureAwait(false);
                WebSocketReceiveResult result;

                do
                {
                    result = await NativeClient
                        .ReceiveAsync(buffer, cancellationToken)
                        .ConfigureAwait(false);

                    ms.Write(buffer, 0, result.Count);
                } while (!result.EndOfMessage);

                if (result.MessageType == WebSocketMessageType.Close)
                {
                    using var closeCts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    await NativeClient
                        .CloseAsync(
                            result.CloseStatus ?? WebSocketCloseStatus.NormalClosure,
                            result.CloseStatusDescription ?? "", closeCts.Token)
                        .ConfigureAwait(false);

                    var @event = new Disconnected(DisconnectReason.ServerInitiated, NativeClient.CloseStatus,
                        NativeClient.CloseStatusDescription, NativeClient.SubProtocol);
                    DisconnectionHappenedSource.OnNext(@event);
                    if (!@event.IsClosingCanceled && !IsReconnectionEnabled)
                    {
                        return;
                    }
                    _ = ScheduleReconnectAsync().ConfigureAwait(false);
                    return;
                }

                var messageBytes = ms.GetBuffer().AsMemory(0, (int)ms.Length);
                Message message;

                if (IsTextMessageConversionEnabled && result.MessageType == WebSocketMessageType.Text)
                {
                    message = Message.Create(MessageEncoding.GetString(messageBytes.Span).AsMemory());
                }
                else
                {
                    message = Message.Create(messageBytes);
                }

                MessageReceivedSource.OnNext(message);
            }
        }
        catch (OperationCanceledException ex)
        {
            System.Diagnostics.Trace.WriteLine($"Receive loop cancelled: {ex.Message}");
        }
        catch (WebSocketException ex)
        {
            var reason = ex.NativeErrorCode switch
            {
                // KeepAlive  
                10060 or 110 => DisconnectReason.TimedOut,

                // Connection lost
                10054 or 104 => DisconnectReason.Dropped,

                // Aborted/Cancelled
                10053 or 995 => DisconnectReason.ClientInitiated,

                _ => DisconnectReason.Undefined
            };

            var @event = new Disconnected(reason, Exception: ex);
            DisconnectionHappenedSource.OnNext(@event);
            if (@event.IsReconnectionCanceled)
            {
                return;
            }
            _ = ScheduleReconnectAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            ErrorOccurredSource.OnNext(new ErrorOccurred(ErrorSource.ReceiveLoop, ex));

            if (!IsDisposed && IsReconnectionEnabled)
            {
                var @event = new Disconnected(DisconnectReason.Closed);
                DisconnectionHappenedSource.OnNext(@event);
                if (@event.IsReconnectionCanceled)
                {
                    return;
                }
                _ = ScheduleReconnectAsync().ConfigureAwait(false);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    #endregion

    #region Send Methods

    public async Task<bool> SendInstantAsync(ReadOnlyMemory<char> message, WebSocketMessageType type,
        CancellationToken cancellationToken = default)
    {
        if (message.IsEmpty)
        {
            return false;
        }

        var maxByteCount = MessageEncoding.GetMaxByteCount(message.Length);
        var rent = ArrayPool<byte>.Shared.Rent(maxByteCount);

        try
        {
            var actualBytes = MessageEncoding.GetBytes(message.Span, rent);

            return await SendAsync(rent.AsMemory(0, actualBytes), type, true, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            ErrorOccurredSource.OnNext(new ErrorOccurred(ErrorSource.Send, ex));
            return false;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rent);
        }
    }

    public async Task<bool> SendInstantAsync(ReadOnlyMemory<byte> message, WebSocketMessageType type,
        CancellationToken cancellationToken = default)
    {
        if (message.IsEmpty)
        {
            return false;
        }

        try
        {
            return await SendAsync(message, type, true, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            ErrorOccurredSource.OnNext(new ErrorOccurred(ErrorSource.Send, ex));
            return false;
        }
    }

    public async Task<bool> SendAsync(ReadOnlyMemory<char> message, WebSocketMessageType type,
        CancellationToken cancellationToken = default)
        => !message.IsEmpty && await WriteAsync(message.ToPayload(MessageEncoding, type), cancellationToken)
            .ConfigureAwait(false);

    public async Task<bool> SendAsync(ReadOnlyMemory<byte> message, WebSocketMessageType type,
        CancellationToken cancellationToken = default)
        => !message.IsEmpty && await WriteAsync(new Payload(message, type), cancellationToken).ConfigureAwait(false);

    public bool TrySend(ReadOnlyMemory<char> message, WebSocketMessageType type)
        => !message.IsEmpty && TryWrite(message.ToPayload(MessageEncoding, type));

    public bool TrySend(ReadOnlyMemory<byte> message, WebSocketMessageType type)
        => !message.IsEmpty && TryWrite(new Payload(message, type));

    private async Task<bool> WriteAsync(Payload payload, CancellationToken cancellationToken = default)
    {
        if (!IsRunning)
        {
            payload.Dispose();
            return false;
        }

        try
        {
            await SendWriter.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            payload.Dispose();
            throw;
        }

        return true;
    }

    private bool TryWrite(Payload payload)
    {
        if (IsRunning && SendWriter.TryWrite(payload))
        {
            return true;
        }

        payload.Dispose();
        return false;
    }

    protected internal void CompleteSendChannel()
    {
        SendChannel.Writer.TryComplete();

        if (SendLoopTask is { IsCompleted: false })
        {
            return;
        }

        while (SendChannel.Reader.TryRead(out var pending))
        {
            pending.Dispose();
        }
    }

    public void StreamFakeMessage(Message message)
    {
        MessageReceivedSource.OnNext(message);
    }

    #endregion

    #region Dispose

    protected void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.CompareExchange(ref DisposedValue, 1, 0) != 0)
        {
            return;
        }

        await DisposeAsyncCore(skipFlag: true).ConfigureAwait(false);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (!disposing)
        {
            return;
        }

        if (Interlocked.CompareExchange(ref DisposedValue, 1, 0) != 0)
        {
            return;
        }

        _ = DisposeAsyncCore(skipFlag: true);
    }

    protected virtual async ValueTask DisposeAsyncCore(bool skipFlag = false)
    {
        if (!skipFlag && Interlocked.CompareExchange(ref DisposedValue, 1, 0) != 0)
        {
            return;
        }

        await _disposeLock.WaitAsync().ConfigureAwait(false);
        try
        {
            ReconnectCts?.Cancel();
            MainCts?.Cancel();

            await StopAsync(WebSocketCloseStatus.NormalClosure, "Disposing").ConfigureAwait(false);

            var tasks = new[]
            {
                SendLoopTask ?? Task.CompletedTask,
                ReceiveLoopTask ?? Task.CompletedTask
            };

            try
            {
                await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
            }
            catch (TimeoutException ex)
            {
                System.Diagnostics.Trace.WriteLine($"Dispose timed out waiting for loops: {ex.Message}");
            }
            catch (Exception ex)
            {
                ErrorOccurredSource.OnNext(new ErrorOccurred(ErrorSource.Dispose, ex));
            }

            CompleteSendChannel();

            ReconnectCts?.Dispose();
            MainCts?.Dispose();

            NativeClient.Dispose();

            CompleteSubjects();
            IsRunning = false;
            IsStarted = false;
        }
        finally
        {
            if (!_disposeLock.CurrentCount.Equals(0))
            {
                _disposeLock.Release();
            }

            _disposeLock.Dispose();
        }
    }

    private void CompleteSubjects()
    {
        try
        {
            MessageReceivedSource.OnCompleted();
            ConnectionHappenedSource.OnCompleted();
            DisconnectionHappenedSource.OnCompleted();
            ErrorOccurredSource.OnCompleted();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.WriteLine($"Error completing subjects during disposal: {ex.Message}");
        }

        MessageReceivedSource.Dispose();
        ConnectionHappenedSource.Dispose();
        DisconnectionHappenedSource.Dispose();
        ErrorOccurredSource.Dispose();
    }

    ~ReactiveWebSocketClient()
    {
        Dispose(false);
    }

    #endregion
}
