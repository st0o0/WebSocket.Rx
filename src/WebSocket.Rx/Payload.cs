using System.Buffers;
using System.Net.WebSockets;

namespace WebSocket.Rx;

public readonly struct Payload : IDisposable
{
    private readonly RentedBuffer? _rented;

    public ReadOnlyMemory<byte> Data { get; }
    public WebSocketMessageType Type { get; }

    public Payload(ReadOnlyMemory<byte> data, WebSocketMessageType messageType)
    {
        Data = data;
        Type = messageType;
        _rented = null;
    }

    public Payload(byte[] rentedBuffer, int length, WebSocketMessageType messageType)
        : this(rentedBuffer, length, messageType, ArrayPool<byte>.Shared)
    {
    }

    internal Payload(byte[] rentedBuffer, int length, WebSocketMessageType messageType, ArrayPool<byte> pool)
    {
        Data = rentedBuffer.AsMemory(0, length);
        Type = messageType;
        _rented = new RentedBuffer(rentedBuffer, pool);
    }

    public void Dispose()
    {
        _rented?.Release();
    }

    private sealed class RentedBuffer(byte[] buffer, ArrayPool<byte> pool)
    {
        private byte[]? _buffer = buffer;

        public void Release()
        {
            var owned = Interlocked.Exchange(ref _buffer, null);
            if (owned is not null)
            {
                pool.Return(owned);
            }
        }
    }
}
