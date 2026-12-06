using System;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using SocketIOClient.Transport;
using SocketIOClient.Transport.WebSockets;

namespace HuntAlerts.Messaging;

internal sealed class BoundedWebSocket(IClientWebSocket inner) : IClientWebSocket
{
    public WebSocketState State => inner.State;
    public Task ConnectAsync(Uri uri, CancellationToken token) => inner.ConnectAsync(uri, token);
    public Task DisconnectAsync(CancellationToken token) => inner.DisconnectAsync(token);
    public Task SendAsync(byte[] bytes, TransportMessageType type, bool end, CancellationToken token) => inner.SendAsync(bytes, type, end, token);
    private const int MaxMessageBytes = 32 * 1024;
    private int received;
    public async Task<WebSocketReceiveResult> ReceiveAsync(int size, CancellationToken token)
    {
        var result = await inner.ReceiveAsync(size, token).ConfigureAwait(false);
        if (result.Count > MaxMessageBytes - received)
        {
            inner.Dispose();
            throw new IOException("Socket message exceeds the 32 KiB limit.");
        }
        received += result.Count;
        if (result.EndOfMessage) received = 0;
        return result;
    }
    public void AddHeader(string key, string value) => inner.AddHeader(key, value);
    public void SetProxy(IWebProxy proxy) => inner.SetProxy(proxy);
    public void Dispose() => inner.Dispose();
}
