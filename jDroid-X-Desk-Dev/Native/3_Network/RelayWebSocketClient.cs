using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace JDroidXDesk
{
    /// <summary>
    /// Persistent .NET 4.5+ ClientWebSocket transport for /ws/relay (eliminates per-frame/input HTTPS handshake RTT).
    /// Automatically returns false on .NET 4.0 or connection errors so callers fall back seamlessly to HTTP /api/relay/*.
    /// </summary>
    public static class RelayWebSocketClient
    {
        private class WsChannel
        {
            public ClientWebSocket Socket;
            public CancellationTokenSource Cts;
            public readonly SemaphoreSlim SendLock = new SemaphoreSlim(1, 1);
            public volatile bool Connecting;
            public DateTime NextRetryUtc = DateTime.MinValue;
            public Action<string> OnTextMessage;
            public Action<byte[]> OnBinaryMessage;
        }

        private static readonly ConcurrentDictionary<string, WsChannel> _channels = new ConcurrentDictionary<string, WsChannel>(StringComparer.OrdinalIgnoreCase);

        private static string BuildWsUri(string baseUrl, string role, string deskId, string targetId)
        {
            string trimmed = (baseUrl ?? "").Trim().TrimEnd('/');
            string wsBase;
            if (trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                wsBase = "wss://" + trimmed.Substring(8);
            else if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                wsBase = "ws://" + trimmed.Substring(7);
            else
                return null;

            return string.Format("{0}/ws/relay?role={1}&deskId={2}&targetId={3}",
                wsBase,
                Uri.EscapeDataString(role ?? "viewer"),
                Uri.EscapeDataString(deskId ?? ""),
                Uri.EscapeDataString(targetId ?? ""));
        }

        private static WsChannel GetOrConnect(string channelKey, string wsUri, Action<string> onText, Action<byte[]> onBinary)
        {
            if (string.IsNullOrEmpty(wsUri)) return null;
            WsChannel ch = _channels.GetOrAdd(channelKey, _ => new WsChannel());
            if (onText != null) ch.OnTextMessage = onText;
            if (onBinary != null) ch.OnBinaryMessage = onBinary;

            if (ch.Socket != null && ch.Socket.State == WebSocketState.Open) return ch;
            if (ch.Connecting || DateTime.UtcNow < ch.NextRetryUtc) return ch;

            ch.Connecting = true;
            ThreadPool.QueueUserWorkItem(delegate {
                try
                {
                    if (ch.Cts != null) { try { ch.Cts.Cancel(); ch.Cts.Dispose(); } catch { } }
                    if (ch.Socket != null) { try { ch.Socket.Dispose(); } catch { } }
                    ch.Cts = new CancellationTokenSource();
                    ClientWebSocket ws = new ClientWebSocket();
                    ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(15);
                    using (CancellationTokenSource connCts = new CancellationTokenSource(TimeSpan.FromSeconds(4)))
                    {
                        ws.ConnectAsync(new Uri(wsUri), connCts.Token).GetAwaiter().GetResult();
                    }
                    ch.Socket = ws;
                    ch.Connecting = false;
                    StartReceiveLoop(ch);
                }
                catch
                {
                    ch.NextRetryUtc = DateTime.UtcNow.AddSeconds(5);
                    ch.Connecting = false;
                }
            });
            return ch;
        }

        private static void StartReceiveLoop(WsChannel ch)
        {
            ThreadPool.QueueUserWorkItem(delegate {
                byte[] buffer = new byte[256 * 1024];
                try
                {
                    while (ch.Socket != null && ch.Socket.State == WebSocketState.Open && !ch.Cts.IsCancellationRequested)
                    {
                        using (MemoryStream ms = new MemoryStream())
                        {
                            WebSocketReceiveResult res;
                            do
                            {
                                res = ch.Socket.ReceiveAsync(new ArraySegment<byte>(buffer), ch.Cts.Token).GetAwaiter().GetResult();
                                if (res.MessageType == WebSocketMessageType.Close) return;
                                if (res.Count > 0) ms.Write(buffer, 0, res.Count);
                            } while (!res.EndOfMessage);

                            byte[] data = ms.ToArray();
                            if (res.MessageType == WebSocketMessageType.Text && ch.OnTextMessage != null)
                            {
                                string txt = Encoding.UTF8.GetString(data);
                                try { ch.OnTextMessage(txt); } catch { }
                            }
                            else if (res.MessageType == WebSocketMessageType.Binary && ch.OnBinaryMessage != null)
                            {
                                try { ch.OnBinaryMessage(data); } catch { }
                            }
                        }
                    }
                }
                catch
                {
                    ch.NextRetryUtc = DateTime.UtcNow.AddSeconds(3);
                }
            });
        }

        private static readonly ConcurrentDictionary<string, byte[]> _latestViewerFrames = new ConcurrentDictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

        public static void EnsureViewerChannel(string baseUrl, string viewerDeskId, string targetDeskId)
        {
            try
            {
                string key = "viewer|" + baseUrl + "|" + targetDeskId;
                string wsUri = BuildWsUri(baseUrl, "viewer", viewerDeskId, targetDeskId);
                GetOrConnect(key, wsUri, null, delegate(byte[] frameBytes) {
                    if (frameBytes != null && frameBytes.Length > 100)
                    {
                        _latestViewerFrames[key] = frameBytes;
                    }
                });
            }
            catch { }
        }

        public static byte[] TryConsumeViewerFrame(string baseUrl, string targetDeskId)
        {
            byte[] data;
            string key = "viewer|" + baseUrl + "|" + targetDeskId;
            return _latestViewerFrames.TryRemove(key, out data) ? data : null;
        }

        public static void EnsureHostChannel(string baseUrl, string hostDeskId, Action<string> onInputJson)
        {
            try
            {
                string wsUri = BuildWsUri(baseUrl, "host", hostDeskId, hostDeskId);
                GetOrConnect("host|" + baseUrl + "|" + hostDeskId, wsUri, onInputJson, null);
            }
            catch { }
        }

        public static bool TrySendBinaryFrame(string baseUrl, string hostDeskId, byte[] rawBytes)
        {
            if (rawBytes == null || rawBytes.Length == 0) return false;
            try
            {
                string key = "host|" + baseUrl + "|" + hostDeskId;
                WsChannel ch = GetOrConnect(key, BuildWsUri(baseUrl, "host", hostDeskId, hostDeskId), null, null);
                if (ch == null || ch.Socket == null || ch.Socket.State != WebSocketState.Open) return false;
                if (!ch.SendLock.Wait(25)) return false;
                try
                {
                    if (ch.Socket.State != WebSocketState.Open) return false;
                    ch.Socket.SendAsync(new ArraySegment<byte>(rawBytes), WebSocketMessageType.Binary, true, CancellationToken.None).GetAwaiter().GetResult();
                    return true;
                }
                finally
                {
                    ch.SendLock.Release();
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool TrySendInputJson(string baseUrl, string srcDeskId, string targetDeskId, string inputJson)
        {
            if (string.IsNullOrEmpty(inputJson)) return false;
            try
            {
                string key = "viewer|" + baseUrl + "|" + targetDeskId;
                WsChannel ch = GetOrConnect(key, BuildWsUri(baseUrl, "viewer", srcDeskId, targetDeskId), null, null);
                if (ch == null || ch.Socket == null || ch.Socket.State != WebSocketState.Open) return false;
                if (!ch.SendLock.Wait(25)) return false;
                try
                {
                    if (ch.Socket.State != WebSocketState.Open) return false;
                    byte[] bytes = Encoding.UTF8.GetBytes(inputJson);
                    ch.Socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None).GetAwaiter().GetResult();
                    return true;
                }
                finally
                {
                    ch.SendLock.Release();
                }
            }
            catch
            {
                return false;
            }
        }
    }
}
