namespace WebSocket.Rx;

public enum ErrorSource
{
    Unknown = 0,
    Connection,
    Reconnection,
    Disconnection,
    Send,
    SendLoop,
    ReceiveLoop,
    Dispose
}
