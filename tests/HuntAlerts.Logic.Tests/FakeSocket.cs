using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using SocketIOClient.Transport;
using SocketIOClient.Transport.WebSockets;

internal sealed class FakeSocket : IClientWebSocket
{
    public int Count;
    public bool End;
    public bool Disposed;
    public WebSocketState State => WebSocketState.Open;
    public Task ConnectAsync(Uri uri, CancellationToken token) => Task.CompletedTask;
    public Task DisconnectAsync(CancellationToken token) => Task.CompletedTask;
    public Task SendAsync(byte[] bytes, TransportMessageType type, bool end, CancellationToken token) => Task.CompletedTask;
    public Task<WebSocketReceiveResult> ReceiveAsync(int size, CancellationToken token) => Task.FromResult(new WebSocketReceiveResult { Count = Count, Buffer = new byte[Count], EndOfMessage = End });
    public void AddHeader(string key, string value) { }
    public void SetProxy(IWebProxy proxy) { }
    public void Dispose() => Disposed = true;
}
