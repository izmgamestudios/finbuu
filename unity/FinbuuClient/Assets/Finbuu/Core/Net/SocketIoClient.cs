// unity/FinbuuClient/Assets/Finbuu/Core/Net/SocketIoClient.cs
// Minimal Socket.IO 4.x client over System.Net.WebSockets (WebSocket transport only, default namespace, text frames).
// No third-party socket library: one file we fully control, testable outside Unity (see unity/tests).
// Threading: frames are received on a background task; every callback goes through `dispatch`
// (the Unity layer passes a main-thread queue, tests pass a direct call).
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace Finbuu.Core.Net
{
    public sealed class SocketIoClient : IDisposable
    {
        public event Action Connected;                // socket.io namespace connected (sid assigned)
        public event Action<string> Disconnected;     // reason
        public event Action<Exception> Error;

        public string Sid { get; private set; }
        public bool IsConnected { get; private set; }

        private readonly Action<Action> _dispatch;
        private readonly Dictionary<string, List<Action<JToken>>> _handlers = new Dictionary<string, List<Action<JToken>>>();
        private readonly ConcurrentDictionary<int, Action<JToken>> _acks = new ConcurrentDictionary<int, Action<JToken>>();
        private readonly SemaphoreSlim _sendLock = new SemaphoreSlim(1, 1);
        private ClientWebSocket _ws;
        private CancellationTokenSource _cts;
        private int _nextAck;
        private int _pingTimeoutMs = 45000;
        private DateTime _lastServerPing = DateTime.UtcNow;

        public SocketIoClient(Action<Action> dispatch = null) { _dispatch = dispatch ?? (a => a()); }

        // http://host:3000  ->  ws://host:3000/socket.io/?EIO=4&transport=websocket
        public static Uri BuildEndpoint(string serverUrl)
        {
            var b = new UriBuilder(serverUrl.TrimEnd('/'));
            b.Scheme = b.Scheme == "https" || b.Scheme == "wss" ? "wss" : "ws";
            b.Path = b.Path.TrimEnd('/') + "/socket.io/";
            b.Query = "EIO=4&transport=websocket";
            return b.Uri;
        }

        public void On(string evt, Action<JToken> handler)
        {
            lock (_handlers)
            {
                if (!_handlers.TryGetValue(evt, out var list)) _handlers[evt] = list = new List<Action<JToken>>();
                list.Add(handler);
            }
        }

        public void Off(string evt) { lock (_handlers) _handlers.Remove(evt); }

        public async Task ConnectAsync(string serverUrl, CancellationToken ct = default)
        {
            Close("reconnect");
            _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            _ws = new ClientWebSocket();
            _ws.Options.KeepAliveInterval = TimeSpan.Zero;   // Engine.IO has its own ping/pong
            await _ws.ConnectAsync(BuildEndpoint(serverUrl), _cts.Token).ConfigureAwait(false);
            _lastServerPing = DateTime.UtcNow;
            var ws = _ws; var token = _cts.Token;
            _ = Task.Run(() => ReceiveLoop(ws, token));
            _ = Task.Run(() => Watchdog(ws, token));
        }

        public void Emit(string evt, object data = null, Action<JToken> ack = null)
        {
            if (!IsConnected) return;
            int? id = null;
            if (ack != null) { id = Interlocked.Increment(ref _nextAck); _acks[id.Value] = ack; }
            _ = SendAsync(SocketIoPacket.EncodeEvent(evt, data, id));
        }

        public Task<JToken> EmitWithAckAsync(string evt, object data = null, int timeoutMs = 8000)
        {
            var tcs = new TaskCompletionSource<JToken>();
            if (!IsConnected) { tcs.SetException(new InvalidOperationException("not connected")); return tcs.Task; }
            var id = Interlocked.Increment(ref _nextAck);
            _acks[id] = r => tcs.TrySetResult(r);
            _ = SendAsync(SocketIoPacket.EncodeEvent(evt, data, id));
            _ = Task.Delay(timeoutMs).ContinueWith(_ => { if (_acks.TryRemove(id, out var __)) tcs.TrySetException(new TimeoutException(evt)); });
            return tcs.Task;
        }

        private async Task SendAsync(string frame)
        {
            var ws = _ws;
            if (ws == null || ws.State != WebSocketState.Open) return;
            var bytes = Encoding.UTF8.GetBytes(frame);
            await _sendLock.WaitAsync().ConfigureAwait(false);
            try { await ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None).ConfigureAwait(false); }
            catch (Exception e) { RaiseError(e); }
            finally { _sendLock.Release(); }
        }

        private async Task ReceiveLoop(ClientWebSocket ws, CancellationToken ct)
        {
            var buffer = new byte[16 * 1024];
            var reason = "transport close";
            try
            {
                using (var ms = new MemoryStream())
                {
                    while (!ct.IsCancellationRequested && ws.State == WebSocketState.Open)
                    {
                        ms.SetLength(0);
                        WebSocketReceiveResult r;
                        do
                        {
                            r = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), ct).ConfigureAwait(false);
                            if (r.MessageType == WebSocketMessageType.Close) { reason = "server close"; return; }
                            ms.Write(buffer, 0, r.Count);
                        } while (!r.EndOfMessage);
                        if (r.MessageType != WebSocketMessageType.Text) continue;   // binary attachments are not used by this server
                        Handle(Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length));
                    }
                }
            }
            catch (OperationCanceledException) { reason = "client close"; }
            catch (Exception e) { reason = "transport error"; RaiseError(e); }
            finally { if (ReferenceEquals(ws, _ws)) MarkDisconnected(reason); }
        }

        // Server pings every pingInterval; if none arrives within interval + timeout, the link is dead.
        private async Task Watchdog(ClientWebSocket ws, CancellationToken ct)
        {
            try
            {
                while (!ct.IsCancellationRequested && ws.State == WebSocketState.Open)
                {
                    await Task.Delay(1000, ct).ConfigureAwait(false);
                    if ((DateTime.UtcNow - _lastServerPing).TotalMilliseconds > _pingTimeoutMs)
                    {
                        try { ws.Abort(); } catch { /* already closed */ }
                        return;
                    }
                }
            }
            catch (OperationCanceledException) { /* closing */ }
        }

        private void Handle(string frame)
        {
            SocketIoPacket p;
            try { p = SocketIoPacket.Parse(frame); }
            catch (Exception e) { RaiseError(new FormatException("bad frame: " + Truncate(frame), e)); return; }

            switch (p.Engine)
            {
                case EngineType.Open:
                    var interval = p.Data?.Value<int?>("pingInterval") ?? 25000;
                    var timeout = p.Data?.Value<int?>("pingTimeout") ?? 20000;
                    _pingTimeoutMs = interval + timeout;
                    _ = SendAsync(SocketIoPacket.ConnectDefaultNamespace);
                    return;
                case EngineType.Ping:
                    _lastServerPing = DateTime.UtcNow;
                    _ = SendAsync(SocketIoPacket.Pong);
                    return;
                case EngineType.Close:
                    try { _ws?.Abort(); } catch { /* closing */ }
                    return;
                case EngineType.Message:
                    break;
                default:
                    return;
            }
            if (p.Namespace != "/") return;
            switch (p.Socket)
            {
                case SocketType.Connect:
                    Sid = p.Data?.Value<string>("sid");
                    IsConnected = true;
                    _dispatch(() => Connected?.Invoke());
                    break;
                case SocketType.ConnectError:
                    RaiseError(new InvalidOperationException("connect_error: " + p.Data));
                    break;
                case SocketType.Disconnect:
                    try { _ws?.Abort(); } catch { /* closing */ }
                    break;
                case SocketType.Ack:
                    if (p.AckId.HasValue && _acks.TryRemove(p.AckId.Value, out var cb)) { var arg = p.FirstArg; _dispatch(() => cb(arg)); }
                    break;
                case SocketType.Event:
                    var name = p.EventName;
                    if (name == null) return;
                    List<Action<JToken>> list;
                    lock (_handlers) { if (!_handlers.TryGetValue(name, out var l)) return; list = new List<Action<JToken>>(l); }
                    var data = p.FirstArg;
                    _dispatch(() => { foreach (var h in list) SafeInvoke(h, data, name); });
                    break;
            }
        }

        private void SafeInvoke(Action<JToken> h, JToken data, string evt)
        {
            try { h(data); }
            catch (Exception e) { Error?.Invoke(new Exception("handler '" + evt + "' failed", e)); }
        }

        private void MarkDisconnected(string reason)
        {
            var was = IsConnected;
            IsConnected = false;
            _acks.Clear();
            if (was || reason != "client close") _dispatch(() => Disconnected?.Invoke(reason));
        }

        private void RaiseError(Exception e) => _dispatch(() => Error?.Invoke(e));
        private static string Truncate(string s) => s.Length > 120 ? s.Substring(0, 120) + "…" : s;

        public void Close(string reason = "client close")
        {
            var ws = _ws; _ws = null;
            var cts = _cts; _cts = null;
            if (ws == null) return;
            var was = IsConnected;
            IsConnected = false;
            try { cts?.Cancel(); } catch { /* disposed */ }
            try { ws.Abort(); ws.Dispose(); } catch { /* closing */ }
            cts?.Dispose();
            if (was) _dispatch(() => Disconnected?.Invoke(reason));
        }

        public void Dispose() => Close();
    }
}
