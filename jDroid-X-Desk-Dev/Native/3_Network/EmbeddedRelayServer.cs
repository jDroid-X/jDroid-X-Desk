using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Threading;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Runtime.InteropServices;
using System.Net.Sockets;
using System.Drawing.Imaging;
using System.Security.Cryptography;
using System.Reflection;
using Microsoft.Win32;
using System.Text.RegularExpressions;

namespace JDroidXDesk.Native
{
    public class EmbeddedRelayServer
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetHandleInformation(IntPtr hObject, int dwMask, int dwFlags);
        private const int HANDLE_FLAG_INHERIT = 0x00000001;

        private static void DisableHandleInheritance(TcpListener listener)
        {
            try
            {
                if (listener != null && listener.Server != null)
                {
                    SetHandleInformation(listener.Server.Handle, HANDLE_FLAG_INHERIT, 0);
                }
            }
            catch { }
        }

        private static readonly EmbeddedRelayServer _instance = new EmbeddedRelayServer();
        public static EmbeddedRelayServer Instance { get { return _instance; } }

        private TcpListener _listener;
        private Thread _listenThread;
        private TcpListener _adminListener;
        private Thread _adminListenThread;
        private volatile bool _isRunning;
        private int _port = 8088;
        private int _adminPort = 12345;
        private string _activeEngine = "jdroidRelay";
        [ThreadStatic]
        private static bool _requestKeepAlive = false;

        private static string GetConnectionHeader()
        {
            return _requestKeepAlive ? "Connection: keep-alive\r\nKeep-Alive: timeout=115, max=500\r\n" : "Connection: close\r\n";
        }
        private readonly object _syncLock = new object();
        private readonly Dictionary<string, byte[]> _binaryFrames = new Dictionary<string, byte[]>();
        private readonly Dictionary<string, string> _base64Frames = new Dictionary<string, string>();
        private readonly Dictionary<string, byte[]> _audioChunks = new Dictionary<string, byte[]>();
        private readonly Dictionary<string, Dictionary<string, object>> _registeredDevices = new Dictionary<string, Dictionary<string, object>>();
        private readonly Dictionary<string, List<Dictionary<string, object>>> _inputQueues = new Dictionary<string, List<Dictionary<string, object>>>();
        private readonly Dictionary<string, string> _fsResponses = new Dictionary<string, string>();
        private readonly DateTime _startTime = DateTime.UtcNow;
        private DateTime _lastViewerActivityTime = DateTime.MinValue;
        private readonly Dictionary<string, DateTime> _viewerActivityByTarget = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private string _lastViewerEndpoint = "";
        private string _lastViewerSourceId = "";

        public bool IsRunning { get { return _isRunning; } }
        public int Port { get { return _port; } }
        public int AdminPort { get { return _adminPort; } }
        public string ActiveEngine { get { return _activeEngine; } set { _activeEngine = value; } }
        public string LastViewerEndpoint { get { return _lastViewerEndpoint; } set { _lastViewerEndpoint = value; } }
        public string LastViewerSourceId { get { return _lastViewerSourceId; } set { _lastViewerSourceId = value; } }

        public event Action OnWindowShowRequested;
        public event Action<string> OnWindowShowWithModeRequested;
        public static event Action OnViewerActivity;

        public static void NotifyViewerActivity()
        {
            try
            {
                if (OnViewerActivity != null)
                {
                    OnViewerActivity();
                }
            }
            catch { }
        }

        public void RequestWindowShow(string requestedMode = null)
        {
            try
            {
                if (OnWindowShowWithModeRequested != null)
                {
                    OnWindowShowWithModeRequested(requestedMode);
                }
                else if (OnWindowShowRequested != null)
                {
                    OnWindowShowRequested();
                }
            }
            catch { }
        }

        private readonly HashSet<string> _approvedViewers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _rejectedViewers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private string _hostDeskId = "";
        private string _hostPasscode = "";

        private string _hostClipboardText = "";
        public void UpdateHostClipboard(string text) { _hostClipboardText = text ?? ""; }
        public string GetHostClipboard() { return _hostClipboardText; }

        public void SetHostIdentity(string deskId, string passcode)
        {
            _hostDeskId = deskId;
            _hostPasscode = passcode;
            HostPasscode = passcode;
        }

        public bool HasActiveViewers(string targetId = null)
        {
            if (!string.IsNullOrEmpty(targetId))
            {
                string clean = targetId.Replace("-", "").Replace(" ", "").Trim();
                lock (_syncLock)
                {
                    DateTime ts;
                    if (_viewerActivityByTarget.TryGetValue(targetId, out ts) && (DateTime.UtcNow - ts).TotalSeconds < 4) return true;
                    if (!string.IsNullOrEmpty(clean) && _viewerActivityByTarget.TryGetValue(clean, out ts) && (DateTime.UtcNow - ts).TotalSeconds < 4) return true;
                }
            }
            return (DateTime.UtcNow - _lastViewerActivityTime).TotalSeconds < 4;
        }

        public bool HasApprovedViewers()
        {
            lock (_syncLock)
            {
                return _approvedViewers.Count > 0;
            }
        }

        public void AuthorizeViewer(string endpointOrIp)
        {
            if (string.IsNullOrEmpty(endpointOrIp)) return;
            string clean = ExtractCleanIp(endpointOrIp);
            lock (_syncLock)
            {
                _approvedViewers.Add(clean);
                _approvedViewers.Add(endpointOrIp.Trim());
                _rejectedViewers.Remove(clean);
                _rejectedViewers.Remove(endpointOrIp.Trim());
            }
            RecordViewerActivity();
        }

        public void RejectViewer(string endpointOrIp)
        {
            if (string.IsNullOrEmpty(endpointOrIp)) return;
            string clean = ExtractCleanIp(endpointOrIp);
            lock (_syncLock)
            {
                _rejectedViewers.Add(clean);
                _rejectedViewers.Add(endpointOrIp.Trim());
                _approvedViewers.Remove(clean);
                _approvedViewers.Remove(endpointOrIp.Trim());
                _lastViewerActivityTime = DateTime.MinValue;
            }
        }

        public string HostPasscode { get; set; }

        public bool IsViewerAuthorized(string endpointOrIp, string sourceId = null)
        {
            lock (_syncLock)
            {
                if (!string.IsNullOrEmpty(sourceId))
                {
                    string cleanSrc = ExtractCleanIp(sourceId);
                    if (_rejectedViewers.Contains(cleanSrc) || _rejectedViewers.Contains(sourceId.Trim())) return false;
                    if (_approvedViewers.Contains(cleanSrc) || _approvedViewers.Contains(sourceId.Trim())) return true;
                }
                if (!string.IsNullOrEmpty(endpointOrIp))
                {
                    string clean = ExtractCleanIp(endpointOrIp);
                    if (_rejectedViewers.Contains(clean) || _rejectedViewers.Contains(endpointOrIp.Trim())) return false;
                    if (_approvedViewers.Contains(clean) || _approvedViewers.Contains(endpointOrIp.Trim())) return true;
                    if (clean == "127.0.0.1" || clean == "::1" || clean == "localhost" || clean.StartsWith("::ffff:127.0.0.1"))
                    {
                        // Allow local gateway proxy (Port 7700 / Cloudflare Edge Tunnel Ingress)
                        return true;
                    }
                }
                return false;
            }
        }

        public static string ExtractCleanIp(string ep)
        {
            if (string.IsNullOrEmpty(ep)) return "";
            string ip = ep.Trim();
            if (ip.StartsWith("["))
            {
                int closeB = ip.IndexOf(']');
                if (closeB > 0) return ip.Substring(1, closeB - 1);
            }
            int colon = ip.IndexOf(':');
            if (colon > 0) return ip.Substring(0, colon);
            return ip;
        }

        public void DisconnectAllViewers()
        {
            lock (_syncLock)
            {
                _lastViewerActivityTime = DateTime.MinValue;
                _viewerActivityByTarget.Clear();
                _lastViewerEndpoint = "";
                _approvedViewers.Clear();
            }
        }

        public void RecordViewerActivity(string targetId = null)
        {
            DateTime now = DateTime.UtcNow;
            _lastViewerActivityTime = now;
            if (!string.IsNullOrEmpty(targetId))
            {
                string clean = targetId.Replace("-", "").Replace(" ", "").Trim();
                lock (_syncLock)
                {
                    _viewerActivityByTarget[targetId] = now;
                    if (!string.IsNullOrEmpty(clean)) _viewerActivityByTarget[clean] = now;
                }
            }
            NotifyViewerActivity();
        }

        public static bool IsPortInUse(int port)
        {
            try
            {
                IPGlobalProperties ipProps = IPGlobalProperties.GetIPGlobalProperties();
                IPEndPoint[] listeners = ipProps.GetActiveTcpListeners();
                for (int i = 0; i < listeners.Length; i++)
                {
                    if (listeners[i].Port == port) return true;
                }
            }
            catch { }
            return false;
        }

        public void Start(int port, int adminPort = 12345)
        {
            _port = port > 0 ? port : 8088;
            _adminPort = adminPort > 0 ? adminPort : 12345;

            // 1. Primary Relay Listener (Port 8088)
            if (_listener == null && !IsPortInUse(_port))
            {
                try
                {
                    _listener = new TcpListener(IPAddress.Any, _port);
                    _listener.Start();
                    DisableHandleInheritance(_listener);
                    _isRunning = true;
                    _listenThread = new Thread(new ThreadStart(ListenLoop))
                    {
                        IsBackground = true,
                        Name = "jDroid-X-NativeRelay"
                    };
                    _listenThread.Start();
                }
                catch
                {
                    _isRunning = false;
                }
            }
            else if (IsPortInUse(_port))
            {
                _isRunning = true;
            }

            // 2. Secondary Admin & Engine Switch Listener (Port 12345):
            // Only bind when Node.js server.js is absent so Express owns :12345 cleanly without EADDRINUSE conflicts
            bool hasNodeServer = DependencySupervisor.Instance.ResolveGatewayFile("server.js") != null;
            if (!hasNodeServer && _adminListener == null && !IsPortInUse(_adminPort))
            {
                try
                {
                    _adminListener = new TcpListener(IPAddress.Any, _adminPort);
                    _adminListener.Start();
                    DisableHandleInheritance(_adminListener);
                    _adminListenThread = new Thread(new ThreadStart(AdminListenLoop))
                    {
                        IsBackground = true,
                        Name = "jDroid-X-NativeAdmin"
                    };
                    _adminListenThread.Start();
                }
                catch { }
            }
        }

        public void Stop()
        {
            _isRunning = false;
            if (_listener != null)
            {
                try { _listener.Stop(); } catch { }
                _listener = null;
            }
            if (_adminListener != null)
            {
                try { _adminListener.Stop(); } catch { }
                _adminListener = null;
            }
        }

        private void AdminListenLoop()
        {
            while (_adminListener != null)
            {
                try
                {
                    TcpClient client = _adminListener.AcceptTcpClient();
                    ThreadPool.QueueUserWorkItem(new WaitCallback(ProcessClient), client);
                }
                catch
                {
                    break;
                }
            }
        }

        public void UpdateFrame(string targetId, byte[] rawBytes, string b64)
        {
            if (string.IsNullOrEmpty(targetId)) return;
            lock (_syncLock)
            {
                if (rawBytes != null && rawBytes.Length > 0)
                {
                    _binaryFrames[targetId] = rawBytes;
                    Monitor.PulseAll(_syncLock);
                }
                if (!string.IsNullOrEmpty(b64))
                {
                    _base64Frames[targetId] = b64;
                }
            }
        }

        public void UpdateAudioChunk(string targetId, byte[] wavBytes)
        {
            if (string.IsNullOrEmpty(targetId) || wavBytes == null || wavBytes.Length == 0) return;
            lock (_syncLock)
            {
                _audioChunks[targetId] = wavBytes;
            }
        }

        public byte[] GetAudioChunk(string targetId)
        {
            if (string.IsNullOrEmpty(targetId)) return null;
            lock (_syncLock)
            {
                if (_audioChunks.ContainsKey(targetId))
                    return _audioChunks[targetId];
            }
            return null;
        }

        public void StoreLocalBinaryFrame(string targetId, byte[] jpgBytes)
        {
            if (string.IsNullOrEmpty(targetId) || jpgBytes == null || jpgBytes.Length == 0) return;
            lock (_syncLock)
            {
                _binaryFrames[targetId] = jpgBytes;
                Monitor.PulseAll(_syncLock);
            }
        }

        private static string NormalizeInputQueueKey(string targetId)
        {
            if (string.IsNullOrEmpty(targetId)) return "";
            string clean = System.Text.RegularExpressions.Regex.Replace(targetId, @"\D", "");
            return !string.IsNullOrEmpty(clean) ? clean : targetId;
        }

        public List<Dictionary<string, object>> GetPendingInputEvents(string targetId)
        {
            if (string.IsNullOrEmpty(targetId)) return null;
            string key = NormalizeInputQueueKey(targetId);
            lock (_syncLock)
            {
                List<Dictionary<string, object>> combined = null;
                if (_inputQueues.ContainsKey(key) && _inputQueues[key].Count > 0)
                {
                    combined = new List<Dictionary<string, object>>(_inputQueues[key]);
                    _inputQueues[key].Clear();
                }
                if (key != targetId && _inputQueues.ContainsKey(targetId) && _inputQueues[targetId].Count > 0)
                {
                    if (combined == null) combined = new List<Dictionary<string, object>>();
                    combined.AddRange(_inputQueues[targetId]);
                    _inputQueues[targetId].Clear();
                }
                return combined;
            }
        }

        private void ListenLoop()
        {
            try { ThreadPool.SetMinThreads(64, 64); } catch { }
            while (_isRunning && _listener != null)
            {
                try
                {
                    TcpClient client = _listener.AcceptTcpClient();
                    Thread clientThread = new Thread(() => ProcessClient(client)) { IsBackground = true };
                    clientThread.Start();
                }
                catch
                {
                    if (!_isRunning) break;
                }
            }
        }

        private void ProcessClient(object state)
        {
            TcpClient client = state as TcpClient;
            if (client == null) return;

            try
            {
                client.SendTimeout = 4000;
                client.NoDelay = true;

                using (NetworkStream stream = client.GetStream())
                {
                    byte[] chunkBuffer = new byte[8192];
                    List<byte> rxBuffer = new List<byte>();

                    for (int reqIdx = 0; reqIdx < 500 && _isRunning && client.Connected; reqIdx++)
                    {
                        client.ReceiveTimeout = (reqIdx == 0) ? 4000 : 120000;
                        int headerEndIndex = -1;

                        while (rxBuffer.Count < 32768)
                        {
                            for (int i = 0; i <= rxBuffer.Count - 4; i++)
                            {
                                if (rxBuffer[i] == '\r' && rxBuffer[i + 1] == '\n' && rxBuffer[i + 2] == '\r' && rxBuffer[i + 3] == '\n')
                                {
                                    headerEndIndex = i;
                                    break;
                                }
                            }
                            if (headerEndIndex >= 0) break;

                            int read = stream.Read(chunkBuffer, 0, chunkBuffer.Length);
                            if (read <= 0) return;
                            for (int k = 0; k < read; k++) rxBuffer.Add(chunkBuffer[k]);
                        }

                        if (headerEndIndex < 0) return;

                        string headerText = System.Text.Encoding.ASCII.GetString(rxBuffer.GetRange(0, headerEndIndex).ToArray());
                        string[] lines = headerText.Split(new[] { "\r\n" }, StringSplitOptions.None);
                        if (lines.Length == 0) return;

                        string[] requestLine = lines[0].Split(' ');
                        if (requestLine.Length < 2) return;

                        string method = requestLine[0].ToUpperInvariant();
                        string fullUrl = requestLine[1];
                        string httpVersion = requestLine.Length >= 3 ? requestLine[2].ToUpperInvariant() : "HTTP/1.0";
                        string path = fullUrl.Split('?')[0];

                        Dictionary<string, string> headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        for (int i = 1; i < lines.Length; i++)
                        {
                            int colon = lines[i].IndexOf(':');
                            if (colon > 0)
                            {
                                string k = lines[i].Substring(0, colon).Trim();
                                string v = lines[i].Substring(colon + 1).Trim();
                                headers[k] = v;
                            }
                        }

                        int contentLength = 0;
                        if (headers.ContainsKey("Content-Length"))
                        {
                            int.TryParse(headers["Content-Length"], out contentLength);
                            if (contentLength < 0) contentLength = 0;
                        }

                        int frameEnd = headerEndIndex + 4 + contentLength;
                        while (rxBuffer.Count < frameEnd)
                        {
                            int read = stream.Read(chunkBuffer, 0, chunkBuffer.Length);
                            if (read <= 0) return;
                            for (int k = 0; k < read; k++) rxBuffer.Add(chunkBuffer[k]);
                        }

                        byte[] bodyBytes = contentLength > 0
                            ? rxBuffer.GetRange(headerEndIndex + 4, contentLength).ToArray()
                            : new byte[0];
                        rxBuffer.RemoveRange(0, frameEnd);

                        string connHdr = headers.ContainsKey("Connection") ? headers["Connection"].Trim() : "";
                        bool keepAlive = httpVersion.Contains("1.1")
                            ? !connHdr.Equals("close", StringComparison.OrdinalIgnoreCase)
                            : connHdr.Equals("keep-alive", StringComparison.OrdinalIgnoreCase);
                        if (path.StartsWith("/api/relay/stream_bin/") || path == "/api/download-exe" || path == "/download/exe" || path == "/download-exe")
                        {
                            keepAlive = false;
                        }
                        _requestKeepAlive = keepAlive;

                        if (method == "OPTIONS")
                        {
                            SendSimpleResponse(stream, 200, "text/plain", "");
                            if (!keepAlive) break;
                            continue;
                        }

                        HandleHttpRequest(client, stream, method, fullUrl, path, headers, bodyBytes);
                        if (!keepAlive || !_requestKeepAlive) break;
                    }
                }
            }
            catch
            {
            }
            finally
            {
                _requestKeepAlive = false;
                try { client.Close(); } catch { }
            }
        }

        private void HandleHttpRequest(TcpClient client, NetworkStream stream, string method, string fullUrl, string path, Dictionary<string, string> headers, byte[] bodyBytes)
        {
            {
                {
                    bool isRealViewerSession = path.StartsWith("/api/relay/stream_bin") ||
                                               path.StartsWith("/api/relay/pull_bin") || 
                                               path.StartsWith("/api/relay/pull_frame") || 
                                               path.StartsWith("/api/relay/frame_bin") ||
                                               path.StartsWith("/api/relay/frame") ||
                                               path.StartsWith("/view") ||
                                               (path.StartsWith("/api/relay/push_input") && method == "POST");
                    if (isRealViewerSession)
                    {
                        _lastViewerActivityTime = DateTime.UtcNow;
                        NotifyViewerActivity();
                        try
                        {
                            if (client.Client != null && client.Client.RemoteEndPoint != null)
                            {
                                _lastViewerEndpoint = client.Client.RemoteEndPoint.ToString();
                            }
                        }
                        catch { }
                    }

                    Dictionary<string, string> queryParams = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    if (fullUrl.Contains("?"))
                    {
                        string qStr = fullUrl.Substring(fullUrl.IndexOf('?') + 1);
                        string[] pairs = qStr.Split('&');
                        for (int i = 0; i < pairs.Length; i++)
                        {
                            string[] kv = pairs[i].Split(new[] { '=' }, 2);
                            if (kv.Length == 2) queryParams[kv[0]] = Uri.UnescapeDataString(kv[1]);
                            else if (kv.Length == 1) queryParams[kv[0]] = "";
                        }
                    }

                    JavaScriptSerializer serializer = new JavaScriptSerializer();

                    string clientIp = "";
                    try
                    {
                        if (client.Client != null && client.Client.RemoteEndPoint != null)
                        {
                            clientIp = ExtractCleanIp(client.Client.RemoteEndPoint.ToString());
                        }
                    }
                    catch { }
                    if (headers.ContainsKey("CF-Connecting-IP"))
                    {
                        string cfip = headers["CF-Connecting-IP"].Trim();
                        if (!string.IsNullOrEmpty(cfip)) clientIp = ExtractCleanIp(cfip);
                    }
                    else if (headers.ContainsKey("X-Forwarded-For"))
                    {
                        string xff = headers["X-Forwarded-For"].Split(',')[0].Trim();
                        if (!string.IsNullOrEmpty(xff)) clientIp = ExtractCleanIp(xff);
                    }
                    if (isRealViewerSession && !string.IsNullOrEmpty(clientIp))
                    {
                        _lastViewerEndpoint = clientIp;
                    }
                    string sourceDeskId = headers.ContainsKey("X-Source-Id") ? headers["X-Source-Id"].Trim() : (headers.ContainsKey("X-Source-Desk-Id") ? headers["X-Source-Desk-Id"].Trim() : (queryParams.ContainsKey("sourceId") ? queryParams["sourceId"].Trim() : ""));
                    if (isRealViewerSession && !string.IsNullOrEmpty(sourceDeskId))
                    {
                        _lastViewerSourceId = sourceDeskId;
                    }
                    if (isRealViewerSession && !string.IsNullOrEmpty(clientIp))
                    {
                        NotifyViewerActivity();
                    }
                    string reqPasscode = headers.ContainsKey("X-Passcode") ? headers["X-Passcode"].Trim() : (queryParams.ContainsKey("passcode") ? queryParams["passcode"].Trim() : "");
                    if (!string.IsNullOrEmpty(reqPasscode) && !string.IsNullOrEmpty(HostPasscode))
                    {
                        if (string.Equals(reqPasscode, HostPasscode, StringComparison.Ordinal))
                        {
                            AuthorizeViewer(clientIp);
                            if (!string.IsNullOrEmpty(sourceDeskId)) AuthorizeViewer(sourceDeskId);
                        }
                    }

                    if (path == "/api/window/show" || path == "/restore" || path == "/api/restore" || path == "/show")
                    {
                        string wakeMode = queryParams.ContainsKey("mode") ? queryParams["mode"] : "";
                        RequestWindowShow(wakeMode);
                        Dictionary<string, object> showResp = new Dictionary<string, object>();
                        showResp["success"] = true;
                        showResp["action"] = "window_restored";
                        showResp["mode"] = wakeMode;
                        showResp["message"] = "Native workspace window command processed.";
                        showResp["timestamp"] = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds;
                        SendJsonResponse(stream, 200, serializer.Serialize(showResp));
                        return;
                    }

                    if (path == "/" || path == "/ping" || path == "/api/relay/ping" || path == "/wake" || path == "/api/relay/status" || path == "/status" || path == "/api/settings" || path == "/api/admin/metrics")
                    {
                        int devCount = 0;
                        int frameCount = 0;
                        lock (_syncLock)
                        {
                            devCount = _registeredDevices.Count;
                            frameCount = _binaryFrames.Count;
                        }

                        Dictionary<string, object> status = new Dictionary<string, object>();
                        status["success"] = true;
                        status["status"] = "AWAKE";
                        status["service"] = "jDroid-X Native C# Embedded Relay Server";
                        status["engine"] = "NativeNetEngine";
                        status["port"] = _port;
                        status["active_devices"] = devCount;
                        status["frames_buffered"] = frameCount;
                        status["uptime_sec"] = (int)(DateTime.UtcNow - _startTime).TotalSeconds;
                        status["timestamp"] = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds;

                        SendJsonResponse(stream, 200, serializer.Serialize(status));
                        return;
                    }

                    if (path == "/api/hardware-id")
                    {
                        DeskIdentityInfo idInfo = DeskIdentityService.Instance.GetOrCreateIdentity(AppDomain.CurrentDomain.BaseDirectory);
                        Dictionary<string, object> hw = new Dictionary<string, object>();
                        hw["success"] = true;
                        hw["deviceId"] = !string.IsNullOrEmpty(_hostDeskId) ? _hostDeskId : (idInfo != null ? idInfo.DeskId : "");
                        hw["hardwareId"] = hw["deviceId"];
                        hw["formattedId"] = hw["deviceId"];
                        hw["passcode"] = !string.IsNullOrEmpty(_hostPasscode) ? _hostPasscode : (idInfo != null ? idInfo.Passcode : "");
                        hw["machineName"] = Environment.MachineName;
                        hw["isNative"] = true;
                        SendJsonResponse(stream, 200, serializer.Serialize(hw));
                        return;
                    }

                    if (path == "/api/admin/engine/switch")
                    {
                        string bodyStr = System.Text.Encoding.UTF8.GetString(bodyBytes);
                        Dictionary<string, object> pDict = serializer.Deserialize<Dictionary<string, object>>(bodyStr);
                        string swEng = "jdroidRelay";
                        if (pDict != null)
                        {
                            if (pDict.ContainsKey("engineId")) swEng = Convert.ToString(pDict["engineId"]);
                            else if (pDict.ContainsKey("engine")) swEng = Convert.ToString(pDict["engine"]);
                        }
                        else if (queryParams.ContainsKey("engine"))
                        {
                            swEng = queryParams["engine"];
                        }
                        _activeEngine = swEng;
                        Dictionary<string, object> resp = new Dictionary<string, object>();
                        resp["success"] = true;
                        resp["engine"] = swEng;
                        resp["message"] = "Engine switched to " + swEng + " via Native Embedded Gateway";
                        SendJsonResponse(stream, 200, serializer.Serialize(resp));
                        return;
                    }

                    if (path == "/api/admin/config")
                    {
                        Dictionary<string, object> cfg = new Dictionary<string, object>();
                        cfg["success"] = true;
                        Dictionary<string, object> data = new Dictionary<string, object>();
                        data["activeEngine"] = _activeEngine;
                        data["hardwareAcceleration"] = "native_gdi_direct";
                        Dictionary<string, object> limits = new Dictionary<string, object>();
                        limits["maxConcurrentSessions"] = 10;
                        limits["maxFps"] = 60;
                        limits["idleTimeoutMinutes"] = 15;
                        data["processingLimits"] = limits;
                        cfg["data"] = data;

                        SendJsonResponse(stream, 200, serializer.Serialize(cfg));
                        return;
                    }

                    if (path == "/api/relay/devices" && method == "GET")
                    {
                        List<Dictionary<string, object>> devs = new List<Dictionary<string, object>>();
                        lock (_syncLock)
                        {
                            devs.AddRange(_registeredDevices.Values);
                        }
                        Dictionary<string, object> resp = new Dictionary<string, object>();
                        resp["success"] = true;
                        resp["devices"] = devs;
                        resp["data"] = devs;
                        SendJsonResponse(stream, 200, serializer.Serialize(resp));
                        return;
                    }

                    if (path == "/api/discovered-desks" || path == "/api/relay/discovered")
                    {
                        List<DiscoveredDeskInfo> dList = LanDiscoveryEngine.Instance.GetDiscoveredDesks();
                        Dictionary<string, object> dResp = new Dictionary<string, object>();
                        dResp["success"] = true;
                        dResp["desks"] = dList;
                        dResp["count"] = dList.Count;
                        SendJsonResponse(stream, 200, serializer.Serialize(dResp));
                        return;
                    }

                    if (path == "/api/discovered-desks/probe")
                    {
                        LanDiscoveryEngine.Instance.BroadcastQuery("*");
                        SendJsonResponse(stream, 200, "{\"success\":true,\"probed\":true}");
                        return;
                    }

                    if (path == "/api/relay/register" && method == "POST")
                    {
                        string bodyStr = System.Text.Encoding.UTF8.GetString(bodyBytes);
                        Dictionary<string, object> devDict = serializer.Deserialize<Dictionary<string, object>>(bodyStr);
                        if (devDict != null)
                        {
                            string devId = devDict.ContainsKey("id") ? Convert.ToString(devDict["id"]) : "";
                            if (!string.IsNullOrEmpty(devId))
                            {
                                lock (_syncLock)
                                {
                                    _registeredDevices[devId] = devDict;
                                }
                            }
                        }
                        SendJsonResponse(stream, 200, "{\"success\":true,\"registered\":true}");
                        return;
                    }

                    if ((path == "/api/signaling/heartbeat" || path == "/api/relay/heartbeat") && method == "POST")
                    {
                        string bodyStr = System.Text.Encoding.UTF8.GetString(bodyBytes);
                        Dictionary<string, object> hbDict = serializer.Deserialize<Dictionary<string, object>>(bodyStr);
                        string deskId = "";
                        if (hbDict != null)
                        {
                            if (hbDict.ContainsKey("deskId")) deskId = Convert.ToString(hbDict["deskId"]);
                            else if (hbDict.ContainsKey("id")) deskId = Convert.ToString(hbDict["id"]);
                            if (!string.IsNullOrEmpty(deskId))
                            {
                                hbDict["lastHeartbeat"] = DateTime.UtcNow.ToString("o");
                                hbDict["status"] = "ONLINE";
                                lock (_syncLock)
                                {
                                    _registeredDevices[deskId] = hbDict;
                                }
                            }
                        }
                        SendJsonResponse(stream, 200, "{\"success\":true,\"status\":\"ONLINE\",\"deskId\":\"" + deskId + "\",\"timestamp\":\"" + DateTime.UtcNow.ToString("o") + "\"}");
                        return;
                    }

                    if ((path == "/api/signaling/directory" || path == "/api/signaling/nodes") && method == "GET")
                    {
                        List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();
                        lock (_syncLock)
                        {
                            foreach (KeyValuePair<string, Dictionary<string, object>> kvp in _registeredDevices)
                            {
                                list.Add(kvp.Value);
                            }
                        }
                        string jsonRes = "{\"success\":true,\"nodes\":" + serializer.Serialize(list) + ",\"count\":" + list.Count + "}";
                        SendJsonResponse(stream, 200, jsonRes);
                        return;
                    }

                    if (path == "/api/signaling/status" && method == "GET")
                    {
                        SendJsonResponse(stream, 200, "{\"success\":true,\"status\":\"ONLINE\",\"activeDirectoryCount\":" + _registeredDevices.Count + "}");
                        return;
                    }

                    if (path == "/api/relay/push_bin" && method == "POST")
                    {
                        string tid = queryParams.ContainsKey("targetId") ? queryParams["targetId"] : "";
                        if (string.IsNullOrEmpty(tid) && headers.ContainsKey("X-Target-Id")) tid = headers["X-Target-Id"];
                        if (!string.IsNullOrEmpty(tid) && bodyBytes.Length > 0)
                        {
                            lock (_syncLock)
                            {
                                _binaryFrames[tid] = bodyBytes;
                                Monitor.PulseAll(_syncLock);
                            }
                        }
                        SendJsonResponse(stream, 200, string.Format("{{\"success\":true,\"bytes\":{0}}}", bodyBytes.Length));
                        return;
                    }

                    if ((path == "/api/relay/push_frame" || path == "/api/relay/push") && method == "POST")
                    {
                        string bodyStr = System.Text.Encoding.UTF8.GetString(bodyBytes);
                        Dictionary<string, object> payload = serializer.Deserialize<Dictionary<string, object>>(bodyStr);
                        if (payload != null)
                        {
                            string target = payload.ContainsKey("targetId") ? Convert.ToString(payload["targetId"]) : "";
                            string frame = payload.ContainsKey("frame") ? Convert.ToString(payload["frame"]) : "";
                            if (!string.IsNullOrEmpty(target) && !string.IsNullOrEmpty(frame))
                            {
                                lock (_syncLock)
                                {
                                    _base64Frames[target] = frame;
                                    try
                                    {
                                        string pureB64 = frame;
                                        if (pureB64.Contains(",")) pureB64 = pureB64.Substring(pureB64.IndexOf(',') + 1);
                                        _binaryFrames[target] = Convert.FromBase64String(pureB64);
                                        Monitor.PulseAll(_syncLock);
                                    }
                                    catch { }
                                }
                            }
                        }
                        SendJsonResponse(stream, 200, "{\"success\":true}");
                        return;
                    }

                    if (path == "/api/relay/authorize" && method == "POST")
                    {
                        string bodyStr = System.Text.Encoding.UTF8.GetString(bodyBytes);
                        Dictionary<string, object> payload = serializer.Deserialize<Dictionary<string, object>>(bodyStr);
                        string vTarget = payload != null && payload.ContainsKey("viewer") ? Convert.ToString(payload["viewer"]) : "";
                        string action = payload != null && payload.ContainsKey("action") ? Convert.ToString(payload["action"]) : "accept";
                        if (!string.IsNullOrEmpty(vTarget))
                        {
                            if (action.ToLower() == "accept") AuthorizeViewer(vTarget);
                            else RejectViewer(vTarget);
                        }
                        SendJsonResponse(stream, 200, "{\"success\":true,\"action\":\"" + action + "\"}");
                        return;
                    }

                    if (path == "/api/relay/frame_bin" || path.StartsWith("/api/relay/pull_bin/"))
                    {
                        if (!IsViewerAuthorized(clientIp, sourceDeskId))
                        {
                            SendJsonResponse(stream, 403, "{\"success\":false,\"status\":\"AWAITING_AUTHORIZATION\",\"message\":\"Remote desk has not accepted the connection request yet.\"}");
                            return;
                        }
                        string tid = queryParams.ContainsKey("targetId") ? queryParams["targetId"] : "";
                        if (string.IsNullOrEmpty(tid) && path.StartsWith("/api/relay/pull_bin/"))
                        {
                            tid = path.Substring("/api/relay/pull_bin/".Length).Trim('/');
                        }
                        byte[] fData = null;
                        lock (_syncLock)
                        {
                            bool isDefaultReq = string.IsNullOrEmpty(tid) || tid.Equals("DEFAULT", StringComparison.OrdinalIgnoreCase);
                            if (!isDefaultReq)
                            {
                                string cleanTid = tid.Replace("-", "").Replace(" ", "");
                                if (_binaryFrames.ContainsKey(tid)) fData = _binaryFrames[tid];
                                else if (_binaryFrames.ContainsKey(cleanTid)) fData = _binaryFrames[cleanTid];
                            }
                            else if (_binaryFrames.Count == 1)
                            {
                                foreach (var kvp in _binaryFrames) { fData = kvp.Value; break; }
                            }
                        }
                        if (fData != null && fData.Length > 0)
                        {
                            RecordViewerActivity(tid);
                            SendBinaryResponse(stream, 200, "image/jpeg", fData);
                        }
                        else
                        {
                            SendSimpleResponse(stream, 204, "text/plain", "");
                        }
                        return;
                    }

                    if (path == "/api/relay/frame" || path.StartsWith("/api/relay/pull_frame/"))
                    {
                        if (!IsViewerAuthorized(clientIp, sourceDeskId))
                        {
                            SendJsonResponse(stream, 403, "{\"success\":false,\"status\":\"AWAITING_AUTHORIZATION\",\"message\":\"Remote desk has not accepted the connection request yet.\"}");
                            return;
                        }
                        string tid = queryParams.ContainsKey("targetId") ? queryParams["targetId"] : "";
                        if (string.IsNullOrEmpty(tid) && path.StartsWith("/api/relay/pull_frame/"))
                        {
                            tid = path.Substring("/api/relay/pull_frame/".Length).Trim('/');
                        }
                        string b64 = "";
                        lock (_syncLock)
                        {
                            bool isDefaultFrameReq = string.IsNullOrEmpty(tid) || tid.Equals("DEFAULT", StringComparison.OrdinalIgnoreCase);
                            if (!isDefaultFrameReq)
                            {
                                string cleanTid = tid.Replace("-", "").Replace(" ", "");
                                if (_base64Frames.ContainsKey(tid)) b64 = _base64Frames[tid];
                                else if (_base64Frames.ContainsKey(cleanTid)) b64 = _base64Frames[cleanTid];
                            }
                            else if (_base64Frames.Count == 1)
                            {
                                foreach (var kvp in _base64Frames) { b64 = kvp.Value; break; }
                            }
                        }
                        if (!string.IsNullOrEmpty(b64)) RecordViewerActivity(tid);
                        Dictionary<string, object> resp = new Dictionary<string, object>();
                        resp["success"] = true;
                        resp["frame"] = b64;
                        SendJsonResponse(stream, 200, serializer.Serialize(resp));
                        return;
                    }

                    if (path.StartsWith("/api/relay/stream_bin/"))
                    {
                        if (!IsViewerAuthorized(clientIp, sourceDeskId))
                        {
                            SendJsonResponse(stream, 403, "{\"success\":false,\"status\":\"AWAITING_AUTHORIZATION\",\"message\":\"Remote desk has not accepted the connection request yet.\"}");
                            return;
                        }
                        string tid = path.Substring("/api/relay/stream_bin/".Length).Trim('/');
                        client.ReceiveTimeout = 0;
                        client.SendTimeout = 0;

                        string streamHeaders = "HTTP/1.1 200 OK\r\n" +
                                               "Content-Type: application/octet-stream\r\n" +
                                               "Cache-Control: no-cache, no-store, must-revalidate\r\n" +
                                               "Pragma: no-cache\r\n" +
                                               "Connection: close\r\n" +
                                               "Access-Control-Allow-Origin: *\r\n\r\n";
                        byte[] shBytes = System.Text.Encoding.ASCII.GetBytes(streamHeaders);
                        stream.Write(shBytes, 0, shBytes.Length);
                        stream.Flush();

                        byte[] lastSentFrame = null;
                        Stopwatch pingSw = Stopwatch.StartNew();
                        RecordViewerActivity(tid);

                        while (_isRunning && client.Connected)
                        {
                            byte[] currentFrame = null;
                            lock (_syncLock)
                            {
                                bool isDefaultStreamReq = string.IsNullOrEmpty(tid) || tid.Equals("DEFAULT", StringComparison.OrdinalIgnoreCase);
                                if (!isDefaultStreamReq)
                                {
                                    string cleanTid = tid.Replace("-", "").Replace(" ", "");
                                    if (_binaryFrames.ContainsKey(tid)) currentFrame = _binaryFrames[tid];
                                    else if (_binaryFrames.ContainsKey(cleanTid)) currentFrame = _binaryFrames[cleanTid];
                                }
                                else if (_binaryFrames.Count == 1)
                                {
                                    foreach (var kvp in _binaryFrames) { currentFrame = kvp.Value; break; }
                                }
                            }

                            if (currentFrame != null && (lastSentFrame == null || !ReferenceEquals(currentFrame, lastSentFrame)))
                            {
                                lastSentFrame = currentFrame;
                                byte[] pktHeader = new byte[8];
                                pktHeader[0] = (byte)'J';
                                pktHeader[1] = (byte)'D';
                                pktHeader[2] = (byte)'X';
                                pktHeader[3] = (byte)'D';
                                int len = currentFrame.Length;
                                pktHeader[4] = (byte)((len >> 24) & 0xFF);
                                pktHeader[5] = (byte)((len >> 16) & 0xFF);
                                pktHeader[6] = (byte)((len >> 8) & 0xFF);
                                pktHeader[7] = (byte)(len & 0xFF);

                                stream.Write(pktHeader, 0, 8);
                                stream.Write(currentFrame, 0, currentFrame.Length);
                                stream.Flush();
                                RecordViewerActivity(tid);
                                pingSw.Restart();
                            }
                            else
                            {
                                if (pingSw.ElapsedMilliseconds > 2000)
                                {
                                    byte[] pingPkt = new byte[8];
                                    pingPkt[0] = (byte)'P';
                                    pingPkt[1] = (byte)'I';
                                    pingPkt[2] = (byte)'N';
                                    pingPkt[3] = (byte)'G';
                                    stream.Write(pingPkt, 0, 8);
                                    stream.Flush();
                                    RecordViewerActivity(tid);
                                    pingSw.Restart();
                                }
                                lock (_syncLock)
                                {
                                    Monitor.Wait(_syncLock, 16);
                                }
                            }
                        }
                        return;
                    }

                    if ((path == "/api/relay/push_input" || path == "/api/relay/input") && method == "POST")
                    {
                        string bodyStr = System.Text.Encoding.UTF8.GetString(bodyBytes);
                        string reqPass = headers.ContainsKey("X-Passcode") ? headers["X-Passcode"].Trim() : "";
                        bool hasValidPasscode = !string.IsNullOrEmpty(reqPass) && !string.IsNullOrEmpty(HostPasscode) &&
                                                string.Equals(reqPass, HostPasscode, StringComparison.Ordinal);
                        if (!hasValidPasscode && !IsViewerAuthorized(clientIp, sourceDeskId))
                        {
                            SendJsonResponse(stream, 403, "{\"success\":false,\"status\":\"INPUT_BLOCKED_UNAUTHORIZED\",\"message\":\"Remote desk has not accepted the connection request yet.\"}");
                            return;
                        }
                        Dictionary<string, object> payload = serializer.Deserialize<Dictionary<string, object>>(bodyStr);
                        if (payload != null)
                        {
                            string target = payload.ContainsKey("targetId") ? Convert.ToString(payload["targetId"]) : "";
                            if (!string.IsNullOrEmpty(target))
                            {
                                Dictionary<string, object> eventToQueue = payload;
                                if (payload.ContainsKey("event") && payload["event"] is Dictionary<string, object>)
                                {
                                    eventToQueue = payload["event"] as Dictionary<string, object>;
                                    if (!eventToQueue.ContainsKey("targetId")) eventToQueue["targetId"] = target;
                                    if (!eventToQueue.ContainsKey("type") && payload.ContainsKey("type")) eventToQueue["type"] = payload["type"];
                                }
                                string qKey = NormalizeInputQueueKey(target);
                                lock (_syncLock)
                                {
                                    if (!_inputQueues.ContainsKey(qKey)) _inputQueues[qKey] = new List<Dictionary<string, object>>();
                                    _inputQueues[qKey].Add(eventToQueue);
                                    if (_inputQueues[qKey].Count > 120) _inputQueues[qKey].RemoveAt(0);
                                }
                                NotifyViewerActivity();
                            }
                        }
                        SendJsonResponse(stream, 200, "{\"success\":true}");
                        return;
                    }

                    if (path == "/api/relay/input" || path.StartsWith("/api/relay/pull_input/"))
                    {
                        string tid = queryParams.ContainsKey("targetId") ? queryParams["targetId"] : "";
                        if (string.IsNullOrEmpty(tid) && path.StartsWith("/api/relay/pull_input/"))
                        {
                            tid = path.Substring("/api/relay/pull_input/".Length).Trim('/');
                            if (tid.Contains("?")) tid = tid.Substring(0, tid.IndexOf('?')).Trim('/');
                        }
                        string qKey = NormalizeInputQueueKey(tid);
                        List<Dictionary<string, object>> events = new List<Dictionary<string, object>>();
                        lock (_syncLock)
                        {
                            if (!string.IsNullOrEmpty(qKey) && _inputQueues.ContainsKey(qKey))
                            {
                                events.AddRange(_inputQueues[qKey]);
                                _inputQueues[qKey].Clear();
                            }
                            if (!string.IsNullOrEmpty(tid) && tid != qKey && _inputQueues.ContainsKey(tid))
                            {
                                events.AddRange(_inputQueues[tid]);
                                _inputQueues[tid].Clear();
                            }
                        }
                        Dictionary<string, object> resp = new Dictionary<string, object>();
                        resp["success"] = true;
                        resp["inputs"] = events;
                        resp["events"] = events;
                        SendJsonResponse(stream, 200, serializer.Serialize(resp));
                        return;
                    }

                    if ((path == "/api/relay/disconnect" || path == "/api/relay/close_session") && method == "POST")
                    {
                        string bodyStr = System.Text.Encoding.UTF8.GetString(bodyBytes);
                        Dictionary<string, object> payload = serializer.Deserialize<Dictionary<string, object>>(bodyStr);
                        string target = payload != null && payload.ContainsKey("targetId") ? Convert.ToString(payload["targetId"]) : "";
                        string reason = payload != null && payload.ContainsKey("reason") ? Convert.ToString(payload["reason"]) : "Remote desk closed connection";
                        if (!string.IsNullOrEmpty(target))
                        {
                            lock (_syncLock)
                            {
                                _binaryFrames.Remove(target);
                                _base64Frames.Remove(target);
                                if (!_inputQueues.ContainsKey(target)) _inputQueues[target] = new List<Dictionary<string, object>>();
                                Dictionary<string, object> closeEv = new Dictionary<string, object>();
                                closeEv["type"] = "session_close";
                                closeEv["reason"] = reason;
                                closeEv["targetId"] = target;
                                _inputQueues[target].Add(closeEv);
                            }
                        }
                        SendJsonResponse(stream, 200, "{\"success\":true,\"message\":\"Session closed and frames flushed\"}");
                        return;
                    }

                    // Audio Loopback Chunk Push & Pull Endpoints
                    if ((path == "/api/relay/audio/chunk" || path == "/api/relay/audio") && method == "POST")
                    {
                        string tid = queryParams.ContainsKey("targetId") ? queryParams["targetId"] : "DEFAULT";
                        byte[] audioData = null;
                        if (headers.ContainsKey("content-type") && headers["content-type"].Contains("application/json"))
                        {
                            try {
                                string bStr = System.Text.Encoding.UTF8.GetString(bodyBytes);
                                Dictionary<string, object> aPayload = serializer.Deserialize<Dictionary<string, object>>(bStr);
                                if (aPayload != null)
                                {
                                    if (aPayload.ContainsKey("targetId")) tid = Convert.ToString(aPayload["targetId"]);
                                    if (aPayload.ContainsKey("chunk")) audioData = Convert.FromBase64String(Convert.ToString(aPayload["chunk"]));
                                }
                            } catch { }
                        }
                        else
                        {
                            audioData = bodyBytes;
                        }

                        if (audioData != null && audioData.Length > 0)
                        {
                            UpdateAudioChunk(tid, audioData);
                            SendJsonResponse(stream, 200, string.Format("{{\"success\":true,\"targetId\":\"{0}\",\"bytes\":{1}}}", tid, audioData.Length));
                        }
                        else
                        {
                            SendJsonResponse(stream, 400, "{\"success\":false,\"error\":\"No audio payload provided\"}");
                        }
                        return;
                    }

                    if (path == "/api/relay/audio/chunk" || path.StartsWith("/api/relay/audio/chunk/") || path == "/api/relay/audio")
                    {
                        string tid = queryParams.ContainsKey("targetId") ? queryParams["targetId"] : "";
                        if (string.IsNullOrEmpty(tid) && path.StartsWith("/api/relay/audio/chunk/"))
                        {
                            tid = path.Substring("/api/relay/audio/chunk/".Length).Trim('/');
                        }
                        if (string.IsNullOrEmpty(tid)) tid = "DEFAULT";

                        byte[] chunk = GetAudioChunk(tid);
                        if (chunk != null && chunk.Length > 0)
                        {
                            if (queryParams.ContainsKey("json") || (headers.ContainsKey("accept") && headers["accept"].Contains("application/json")))
                            {
                                string cJson = string.Format("{{\"success\":true,\"targetId\":\"{0}\",\"chunk\":\"{1}\",\"size\":{2}}}", tid, Convert.ToBase64String(chunk), chunk.Length);
                                SendJsonResponse(stream, 200, cJson);
                            }
                            else
                            {
                                string rawResp = "HTTP/1.1 200 OK\r\n" +
                                                 "Content-Type: audio/wav\r\n" +
                                                 "Content-Length: " + chunk.Length + "\r\n" +
                                                 "Access-Control-Allow-Origin: *\r\n" +
                                                 "Cache-Control: no-cache\r\n\r\n";
                                byte[] rawHead = System.Text.Encoding.ASCII.GetBytes(rawResp);
                                stream.Write(rawHead, 0, rawHead.Length);
                                stream.Write(chunk, 0, chunk.Length);
                                stream.Flush();
                            }
                        }
                        else
                        {
                            SendJsonResponse(stream, 204, "");
                        }
                        return;
                    }

                    // Multi-Monitor Enumeration & Switching Endpoints
                    if (path == "/api/relay/monitors" && method == "GET")
                    {
                        List<Dictionary<string, object>> mons = new List<Dictionary<string, object>>();
                        Screen[] allScreens = Screen.AllScreens;
                        for (int mi = 0; mi < allScreens.Length; mi++)
                        {
                            Dictionary<string, object> mInfo = new Dictionary<string, object>();
                            mInfo["id"] = mi;
                            mInfo["index"] = mi;
                            mInfo["name"] = allScreens[mi].DeviceName;
                            mInfo["isPrimary"] = allScreens[mi].Primary;
                            mInfo["width"] = allScreens[mi].Bounds.Width;
                            mInfo["height"] = allScreens[mi].Bounds.Height;
                            mInfo["left"] = allScreens[mi].Bounds.Left;
                            mInfo["top"] = allScreens[mi].Bounds.Top;
                            mInfo["resolution"] = allScreens[mi].Bounds.Width + "x" + allScreens[mi].Bounds.Height;
                            mons.Add(mInfo);
                        }
                        Dictionary<string, object> mResp = new Dictionary<string, object>();
                        mResp["success"] = true;
                        mResp["monitors"] = mons;
                        SendJsonResponse(stream, 200, serializer.Serialize(mResp));
                        return;
                    }

                    if (path == "/api/relay/monitors/switch" && method == "POST")
                    {
                        int targetIdx = 0;
                        try {
                            string bStr = System.Text.Encoding.UTF8.GetString(bodyBytes);
                            Dictionary<string, object> mDict = serializer.Deserialize<Dictionary<string, object>>(bStr);
                            if (mDict != null && mDict.ContainsKey("monitorIndex"))
                            {
                                targetIdx = Convert.ToInt32(mDict["monitorIndex"]);
                            }
                        } catch { }
                        MainForm.SetActiveHostMonitorIndex(targetIdx);
                        SendJsonResponse(stream, 200, string.Format("{{\"success\":true,\"activeMonitor\":{0}}}", targetIdx));
                        return;
                    }

                    if (path == "/api/relay/keyframe" && method == "POST")
                    {
                        bool accepted = MainForm.MainInstance != null && MainForm.MainInstance.TriggerHostKeyframeWake();
                        SendJsonResponse(stream, accepted ? 200 : 429, string.Format("{{\"success\":{0}}}", accepted ? "true" : "false"));
                        return;
                    }

                    // UAC Elevation Status & Elevation Trigger
                    if (path == "/api/system/elevation/status" && method == "GET")
                    {
                        bool isElevated = SessionElevationService.Instance.IsElevated();
                        bool isSecureDesk = SessionElevationService.Instance.IsSecureDesktopActive();

                        Dictionary<string, object> elResp = new Dictionary<string, object>();
                        elResp["success"] = true;
                        elResp["isElevated"] = isElevated;
                        elResp["integrityLevel"] = isElevated ? "High" : "Medium";
                        elResp["uiAccessAvailable"] = isElevated;
                        elResp["secureDesktopCapable"] = isElevated;
                        elResp["secureDesktopActive"] = isSecureDesk;
                        elResp["platform"] = "win32";
                        SendJsonResponse(stream, 200, serializer.Serialize(elResp));
                        return;
                    }

                    if (path == "/api/system/elevation/elevate" && method == "POST")
                    {
                        bool ok = SessionElevationService.Instance.RelaunchElevated();
                        SendJsonResponse(stream, 200, string.Format("{{\"success\":{0},\"elevateTriggered\":{1}}}", ok ? "true" : "false", ok ? "true" : "false"));
                        return;
                    }

                    if (path == "/api/version" || path == "/api/app-info")
                    {
                        string localExe = Application.ExecutablePath;
                        long sz = 0;
                        string buildTimeUtc = "";
                        string exeSha256 = "";
                        try
                        {
                            if (File.Exists(localExe))
                            {
                                FileInfo fi = new FileInfo(localExe);
                                sz = fi.Length;
                                buildTimeUtc = fi.LastWriteTimeUtc.ToString("o");
                                exeSha256 = AutoUpdateManager.ComputeFileSha256(localExe) ?? "";
                            }
                        }
                        catch { }
                        Dictionary<string, object> vInfo = new Dictionary<string, object>();
                        vInfo["success"] = true;
                        vInfo["name"] = "jDroid-X-Desk";
                        string asmVer = "2.5.1.5";
                        try { asmVer = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version.ToString(); } catch { }
                        vInfo["version"] = asmVer;
                        vInfo["exeSize"] = sz;
                        vInfo["exeSizeKb"] = sz / 1024;
                        vInfo["sha256"] = exeSha256;
                        vInfo["buildTimeUtc"] = buildTimeUtc;
                        vInfo["downloadUrl"] = "/api/download-exe";
                        vInfo["timestamp"] = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds;
                        SendJsonResponse(stream, 200, serializer.Serialize(vInfo));
                        return;
                    }

                    if (path == "/api/download-exe" || path == "/download/exe" || path == "/download-exe")
                    {
                        string localExe = Application.ExecutablePath;
                        if (File.Exists(localExe))
                        {
                            byte[] exeBytes = null;
                            using (FileStream fs = new FileStream(localExe, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                            {
                                exeBytes = new byte[fs.Length];
                                fs.Read(exeBytes, 0, exeBytes.Length);
                            }
                            string dlHeaders = "HTTP/1.1 200 OK\r\n" +
                                               "Content-Type: application/octet-stream\r\n" +
                                               "Content-Disposition: attachment; filename=\"jDroid-X-Desk.exe\"\r\n" +
                                               "Content-Length: " + exeBytes.Length + "\r\n" +
                                               "Cache-Control: no-cache, no-store\r\n" +
                                               "Connection: close\r\n" +
                                               "Access-Control-Allow-Origin: *\r\n\r\n";
                            byte[] dh = System.Text.Encoding.ASCII.GetBytes(dlHeaders);
                            stream.Write(dh, 0, dh.Length);
                            stream.Write(exeBytes, 0, exeBytes.Length);
                            stream.Flush();
                            return;
                        }
                        SendSimpleResponse(stream, 404, "application/json", "{\"success\":false,\"error\":\"Executable not found\"}");
                        return;
                    }

                    if (path == "/api/relay/files/list" && method == "GET")
                    {
                        string reqPass = headers.ContainsKey("X-Passcode") ? headers["X-Passcode"].Trim() : "";
                        bool hasValidPasscode = !string.IsNullOrEmpty(reqPass) && !string.IsNullOrEmpty(HostPasscode) &&
                                                string.Equals(reqPass, HostPasscode, StringComparison.Ordinal);
                        if (!hasValidPasscode && !IsViewerAuthorized(clientIp, sourceDeskId))
                        {
                            SendJsonResponse(stream, 403, "{\"success\":false,\"error\":\"Unauthorized file list request.\"}");
                            return;
                        }
                        string reqPath = queryParams.ContainsKey("path") ? Uri.UnescapeDataString(queryParams["path"]) : "";
                        int offset = 0;
                        int limit = FileTransferService.DefaultPageSize;
                        if (queryParams.ContainsKey("offset")) int.TryParse(queryParams["offset"], out offset);
                        if (queryParams.ContainsKey("limit")) int.TryParse(queryParams["limit"], out limit);
                        string defaultTransferDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "transfers");
                        string targetDir = string.IsNullOrEmpty(reqPath) ? defaultTransferDir : reqPath;
                        if (!Directory.Exists(targetDir) && string.IsNullOrEmpty(reqPath)) Directory.CreateDirectory(targetDir);
                        FileTransferService.FsListResult listRes = FileTransferService.ListDirectoryBatch(targetDir, offset, limit);
                        SendJsonResponse(stream, listRes.success ? 200 : 400, serializer.Serialize(listRes));
                        return;
                    }

                    if (path == "/api/relay/files/upload" && method == "POST")
                    {
                        string reqPass = headers.ContainsKey("X-Passcode") ? headers["X-Passcode"].Trim() : "";
                        bool hasValidPasscode = !string.IsNullOrEmpty(reqPass) && !string.IsNullOrEmpty(HostPasscode) &&
                                                string.Equals(reqPass, HostPasscode, StringComparison.Ordinal);
                        if (!hasValidPasscode && !IsViewerAuthorized(clientIp, sourceDeskId))
                        {
                            SendJsonResponse(stream, 403, "{\"success\":false,\"error\":\"Unauthorized file transfer.\"}");
                            return;
                        }
                        string transferDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "transfers");
                        string transferId = headers.ContainsKey("X-Transfer-Id") ? headers["X-Transfer-Id"] : ("XFER-" + DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                        string fileName = headers.ContainsKey("X-File-Name") ? Uri.UnescapeDataString(headers["X-File-Name"]) : "";
                        string expectedSha = headers.ContainsKey("X-Sha256") ? headers["X-Sha256"] : "";
                        string conflictPolicy = headers.ContainsKey("X-Conflict-Policy") ? headers["X-Conflict-Policy"] : "overwrite";
                        long offset = 0;
                        if (headers.ContainsKey("X-Chunk-Offset")) long.TryParse(headers["X-Chunk-Offset"], out offset);
                        bool isFinal = !headers.ContainsKey("X-Is-Final") || string.Equals(headers["X-Is-Final"], "true", StringComparison.OrdinalIgnoreCase) || headers["X-Is-Final"] == "1";
                        byte[] chunkBytes = bodyBytes;

                        if (string.IsNullOrEmpty(fileName))
                        {
                            string bodyStr = System.Text.Encoding.UTF8.GetString(bodyBytes);
                            Dictionary<string, object> payload = serializer.Deserialize<Dictionary<string, object>>(bodyStr);
                            if (payload != null)
                            {
                                fileName = payload.ContainsKey("filename") ? Convert.ToString(payload["filename"]) : "";
                                if (payload.ContainsKey("sessionTransferId")) transferId = Convert.ToString(payload["sessionTransferId"]);
                                if (payload.ContainsKey("sha256")) expectedSha = Convert.ToString(payload["sha256"]);
                                string b64 = payload.ContainsKey("content") ? Convert.ToString(payload["content"]) : "";
                                int commaIdx = b64.IndexOf(',');
                                if (b64.StartsWith("data:", StringComparison.OrdinalIgnoreCase) && commaIdx > 0) b64 = b64.Substring(commaIdx + 1);
                                chunkBytes = Convert.FromBase64String(b64);
                                isFinal = true;
                                offset = 0;
                            }
                        }

                        if (string.IsNullOrEmpty(fileName))
                        {
                            SendJsonResponse(stream, 400, "{\"success\":false,\"error\":\"Filename is required.\"}");
                            return;
                        }

                        string finalPath, computedSha, errMsg;
                        bool ok = FileTransferService.WriteChunkAndMaybeCommit(
                            transferDir, transferId, fileName, offset, chunkBytes, isFinal, expectedSha, conflictPolicy,
                            out finalPath, out computedSha, out errMsg);
                        if (!ok)
                        {
                            SendJsonResponse(stream, 400, serializer.Serialize(new Dictionary<string, object> { { "success", false }, { "error", errMsg } }));
                            return;
                        }
                        Dictionary<string, object> okResp = new Dictionary<string, object>();
                        okResp["success"] = true;
                        okResp["transferId"] = transferId;
                        okResp["filename"] = FileTransferService.SanitizeFileName(fileName);
                        okResp["size"] = chunkBytes != null ? chunkBytes.Length : 0;
                        okResp["status"] = isFinal ? "COMPLETED" : "CHUNK_OK";
                        if (!string.IsNullOrEmpty(computedSha)) okResp["sha256"] = computedSha;
                        SendJsonResponse(stream, 200, serializer.Serialize(okResp));
                        return;
                    }

                    if (path == "/api/relay/files/abort" && method == "POST")
                    {
                        string reqPass = headers.ContainsKey("X-Passcode") ? headers["X-Passcode"].Trim() : "";
                        bool hasValidPasscode = !string.IsNullOrEmpty(reqPass) && !string.IsNullOrEmpty(HostPasscode) &&
                                                string.Equals(reqPass, HostPasscode, StringComparison.Ordinal);
                        if (!hasValidPasscode && !IsViewerAuthorized(clientIp, sourceDeskId))
                        {
                            SendJsonResponse(stream, 403, "{\"success\":false,\"error\":\"Unauthorized abort request.\"}");
                            return;
                        }
                        string bodyStr = System.Text.Encoding.UTF8.GetString(bodyBytes);
                        Dictionary<string, object> payload = serializer.Deserialize<Dictionary<string, object>>(bodyStr);
                        string transferId = (payload != null && payload.ContainsKey("transferId")) ? Convert.ToString(payload["transferId"]) : "";
                        string transferDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "transfers");
                        string tempPath = Path.Combine(transferDir, "temp_" + FileTransferService.SanitizeFileName(transferId) + ".part");
                        try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
                        SendJsonResponse(stream, 200, "{\"success\":true,\"status\":\"ABORTED\"}");
                        return;
                    }

                    if (path == "/api/relay/files/download" || path.StartsWith("/api/relay/files/download/"))
                    {
                        string reqPass = headers.ContainsKey("X-Passcode") ? headers["X-Passcode"].Trim() : "";
                        bool hasValidPasscode = !string.IsNullOrEmpty(reqPass) && !string.IsNullOrEmpty(HostPasscode) &&
                                                string.Equals(reqPass, HostPasscode, StringComparison.Ordinal);
                        if (!hasValidPasscode && !IsViewerAuthorized(clientIp, sourceDeskId))
                        {
                            SendJsonResponse(stream, 403, "{\"success\":false,\"error\":\"Unauthorized download request.\"}");
                            return;
                        }
                        string fn = queryParams.ContainsKey("filename") ? Uri.UnescapeDataString(queryParams["filename"]) : "";
                        if (string.IsNullOrEmpty(fn) && path.StartsWith("/api/relay/files/download/"))
                            fn = Uri.UnescapeDataString(path.Substring("/api/relay/files/download/".Length));
                        string transferDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "transfers");
                        string fullPath = Path.Combine(transferDir, FileTransferService.SanitizeFileName(fn));
                        if (!File.Exists(fullPath))
                        {
                            SendJsonResponse(stream, 404, "{\"success\":false,\"error\":\"File not found\"}");
                            return;
                        }
                        FileInfo fi = new FileInfo(fullPath);
                        string dlHeaders = "HTTP/1.1 200 OK\r\nContent-Type: application/octet-stream\r\nContent-Disposition: attachment; filename=\"" + FileTransferService.SanitizeFileName(fn) + "\"\r\nContent-Length: " + fi.Length + "\r\nConnection: close\r\nAccess-Control-Allow-Origin: *\r\n\r\n";
                        byte[] dh = System.Text.Encoding.ASCII.GetBytes(dlHeaders);
                        stream.Write(dh, 0, dh.Length);
                        byte[] streamBuf = new byte[65536];
                        using (FileStream fs = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536))
                        {
                            int read;
                            while ((read = fs.Read(streamBuf, 0, streamBuf.Length)) > 0)
                            {
                                stream.Write(streamBuf, 0, read);
                            }
                        }
                        stream.Flush();
                        return;
                    }

                    if (path == "/api/relay/files/fs-request" && method == "POST")
                    {
                        string reqPass = headers.ContainsKey("X-Passcode") ? headers["X-Passcode"].Trim() : "";
                        bool hasValidPasscode = !string.IsNullOrEmpty(reqPass) && !string.IsNullOrEmpty(HostPasscode) &&
                                                string.Equals(reqPass, HostPasscode, StringComparison.Ordinal);
                        if (!hasValidPasscode && !IsViewerAuthorized(clientIp, sourceDeskId))
                        {
                            SendJsonResponse(stream, 403, "{\"success\":false,\"error\":\"Unauthorized FS request.\"}");
                            return;
                        }
                        string bodyStr = System.Text.Encoding.UTF8.GetString(bodyBytes);
                        Dictionary<string, object> payload = serializer.Deserialize<Dictionary<string, object>>(bodyStr);
                        string target = (payload != null && payload.ContainsKey("targetId")) ? Convert.ToString(payload["targetId"]) : "";
                        string reqId = (payload != null && payload.ContainsKey("requestId")) ? Convert.ToString(payload["requestId"]) : Guid.NewGuid().ToString("N");
                        if (!string.IsNullOrEmpty(target))
                        {
                            payload["type"] = "fs_request";
                            payload["requestId"] = reqId;
                            string qKey = NormalizeInputQueueKey(target);
                            lock (_syncLock)
                            {
                                if (!_inputQueues.ContainsKey(qKey)) _inputQueues[qKey] = new List<Dictionary<string, object>>();
                                _inputQueues[qKey].Add(payload);
                                if (_inputQueues[qKey].Count > 120) _inputQueues[qKey].RemoveAt(0);
                            }
                        }
                        SendJsonResponse(stream, 200, serializer.Serialize(new Dictionary<string, object> { { "success", true }, { "requestId", reqId } }));
                        return;
                    }

                    if (path == "/api/relay/files/fs-response")
                    {
                        if (method == "POST")
                        {
                            string bodyStr = System.Text.Encoding.UTF8.GetString(bodyBytes);
                            Dictionary<string, object> payload = serializer.Deserialize<Dictionary<string, object>>(bodyStr);
                            string reqId = (payload != null && payload.ContainsKey("requestId")) ? Convert.ToString(payload["requestId"]) : "";
                            if (!string.IsNullOrEmpty(reqId))
                            {
                                lock (_syncLock)
                                {
                                    _fsResponses[reqId] = bodyStr;
                                    if (_fsResponses.Count > 100) _fsResponses.Clear();
                                }
                            }
                            SendJsonResponse(stream, 200, "{\"success\":true}");
                            return;
                        }
                        else
                        {
                            string reqId = queryParams.ContainsKey("requestId") ? queryParams["requestId"] : "";
                            string respJson = null;
                            lock (_syncLock)
                            {
                                if (!string.IsNullOrEmpty(reqId) && _fsResponses.ContainsKey(reqId))
                                {
                                    respJson = _fsResponses[reqId];
                                    _fsResponses.Remove(reqId);
                                }
                            }
                            if (respJson == null)
                            {
                                SendJsonResponse(stream, 202, "{\"success\":false,\"pending\":true}");
                            }
                            else
                            {
                                SendJsonResponse(stream, 200, respJson);
                            }
                            return;
                        }
                    }

                    if (path == "/api/relay/connect" && method == "POST")
                    {
                        string bodyStr = System.Text.Encoding.UTF8.GetString(bodyBytes);
                        Dictionary<string, object> payload = null;
                        try { payload = serializer.Deserialize<Dictionary<string, object>>(bodyStr); } catch { }
                        string src = (payload != null && payload.ContainsKey("sourceId")) ? Convert.ToString(payload["sourceId"]) : sourceDeskId;
                        if (!string.IsNullOrEmpty(src)) _lastViewerSourceId = src;
                        if (!string.IsNullOrEmpty(clientIp)) _lastViewerEndpoint = clientIp;
                        NotifyViewerActivity();
                        bool authorized = IsViewerAuthorized(clientIp, src);
                        SendJsonResponse(stream, 200, "{\"success\":true,\"authorized\":" + (authorized ? "true" : "false") + "}");
                        return;
                    }

                    if (path == "/view" || path.StartsWith("/view/") || path == "/web")
                    {
                        string tid = queryParams.ContainsKey("targetId") ? queryParams["targetId"] : "";
                        if (string.IsNullOrEmpty(tid) && path.StartsWith("/view/"))
                        {
                            tid = path.Substring("/view/".Length).Trim('/');
                        }
                        string html = GetHtml5ViewerSource(tid);
                        SendHtmlResponse(stream, html);
                        return;
                    }

                    SendJsonResponse(stream, 200, "{\"success\":true,\"message\":\"jDroid-X Native Relay ready\"}");
                }
            }
        }

        private static void SendJsonResponse(Stream stream, int statusCode, string json)
        {
            byte[] body = System.Text.Encoding.UTF8.GetBytes(json);
            string headers = string.Format("HTTP/1.1 {0} OK\r\n" +
                                           "Content-Type: application/json; charset=utf-8\r\n" +
                                           "Content-Length: {1}\r\n" +
                                           "Access-Control-Allow-Origin: *\r\n" +
                                           "Access-Control-Allow-Private-Network: true\r\n" +
                                           "Access-Control-Allow-Methods: GET, POST, OPTIONS\r\n" +
                                           "Access-Control-Allow-Headers: *\r\n" +
                                           "{2}\r\n", statusCode, body.Length, GetConnectionHeader());
            byte[] headerBytes = System.Text.Encoding.ASCII.GetBytes(headers);
            stream.Write(headerBytes, 0, headerBytes.Length);
            stream.Write(body, 0, body.Length);
            stream.Flush();
        }

        private static void SendBinaryResponse(Stream stream, int statusCode, string contentType, byte[] data)
        {
            string headers = string.Format("HTTP/1.1 {0} OK\r\n" +
                                           "Content-Type: {1}\r\n" +
                                           "Content-Length: {2}\r\n" +
                                           "Access-Control-Allow-Origin: *\r\n" +
                                           "Access-Control-Allow-Private-Network: true\r\n" +
                                           "Access-Control-Allow-Methods: GET, POST, OPTIONS\r\n" +
                                           "Access-Control-Allow-Headers: *\r\n" +
                                           "{3}\r\n", statusCode, contentType, data.Length, GetConnectionHeader());
            byte[] headerBytes = System.Text.Encoding.ASCII.GetBytes(headers);
            stream.Write(headerBytes, 0, headerBytes.Length);
            stream.Write(data, 0, data.Length);
            stream.Flush();
        }

        private static void SendSimpleResponse(Stream stream, int statusCode, string contentType, string text)
        {
            byte[] body = System.Text.Encoding.UTF8.GetBytes(text);
            string headers = string.Format("HTTP/1.1 {0} OK\r\n" +
                                           "Content-Type: {1}\r\n" +
                                           "Content-Length: {2}\r\n" +
                                           "Access-Control-Allow-Origin: *\r\n" +
                                           "Access-Control-Allow-Private-Network: true\r\n" +
                                           "Access-Control-Allow-Methods: GET, POST, OPTIONS\r\n" +
                                           "Access-Control-Allow-Headers: *\r\n" +
                                           "{3}\r\n", statusCode, contentType, body.Length, GetConnectionHeader());
            byte[] headerBytes = System.Text.Encoding.ASCII.GetBytes(headers);
            stream.Write(headerBytes, 0, headerBytes.Length);
            if (body.Length > 0) stream.Write(body, 0, body.Length);
            stream.Flush();
        }

        private static void SendHtmlResponse(Stream stream, string html)
        {
            byte[] body = System.Text.Encoding.UTF8.GetBytes(html);
            string headers = string.Format("HTTP/1.1 200 OK\r\n" +
                                           "Content-Type: text/html; charset=utf-8\r\n" +
                                           "Content-Length: {0}\r\n" +
                                           "Access-Control-Allow-Origin: *\r\n" +
                                           "{1}\r\n", body.Length, GetConnectionHeader());
            byte[] headerBytes = System.Text.Encoding.ASCII.GetBytes(headers);
            stream.Write(headerBytes, 0, headerBytes.Length);
            stream.Write(body, 0, body.Length);
            stream.Flush();
        }

        private static string GetHtml5ViewerSource(string targetId)
        {
            string safeTarget = (targetId ?? "").Replace("\\", "\\\\").Replace("'", "\\'");
            return "<!DOCTYPE html>\r\n" +
                   "<html lang=\"en\">\r\n" +
                   "<head>\r\n" +
                   "<meta charset=\"UTF-8\">\r\n" +
                   "<meta name=\"viewport\" content=\"width=device-width, initial-scale=1.0, maximum-scale=5.0, user-scalable=yes, viewport-fit=cover\">\r\n" +
                   "<title>jDroid-X-Desk | Live Remote Desktop Web Viewer</title>\r\n" +
                   "<style>\r\n" +
                   "* { box-sizing: border-box; margin: 0; padding: 0; }\r\n" +
                   "html, body { background: #070b12; color: #f1f5f9; font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, Helvetica, Arial, sans-serif; overflow: hidden; height: 100vh; height: 100dvh; width: 100vw; display: flex; flex-direction: column; touch-action: manipulation; }\r\n" +
                   "#hud { min-height: 44px; background: rgba(15, 23, 42, 0.95); border-bottom: 1px solid rgba(56, 189, 248, 0.2); display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: 6px; padding: 6px 10px; font-size: 12px; z-index: 100; backdrop-filter: blur(12px); }\r\n" +
                   ".hud-left { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; min-width: 0; }\r\n" +
                   ".hud-right { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; }\r\n" +
                   ".badge { display: inline-flex; align-items: center; gap: 6px; padding: 3px 8px; border-radius: 9999px; background: rgba(16, 185, 129, 0.15); border: 1px solid rgba(16, 185, 129, 0.4); color: #34d399; font-weight: 600; font-size: 11px; white-space: nowrap; }\r\n" +
                   ".pulse { width: 8px; height: 8px; border-radius: 50%; background: #10b981; box-shadow: 0 0 10px #10b981; animation: pulse 1.5s infinite; flex-shrink: 0; }\r\n" +
                   "@keyframes pulse { 0% { opacity: 0.4; } 50% { opacity: 1; } 100% { opacity: 0.4; } }\r\n" +
                   ".hud-title { font-weight: 700; color: #38bdf8; letter-spacing: 0.3px; white-space: nowrap; }\r\n" +
                   ".btn { background: #1e293b; color: #cbd5e1; border: 1px solid #334155; padding: 6px 10px; min-height: 34px; border-radius: 6px; cursor: pointer; font-size: 12px; transition: all 0.15s ease; touch-action: manipulation; white-space: nowrap; }\r\n" +
                   ".btn:hover, .btn.active { background: #334155; color: #fff; border-color: #38bdf8; }\r\n" +
                   "#viewport-container { flex: 1; min-height: 0; position: relative; display: flex; align-items: center; justify-content: center; background: #030712; overflow: hidden; touch-action: none; }\r\n" +
                   "#screen { max-width: 100%; max-height: 100%; object-fit: contain; cursor: crosshair; touch-action: none; user-select: none; -webkit-user-select: none; transform-origin: center center; }\r\n" +
                   "#stats { font-family: monospace; font-size: 11px; color: #94a3b8; white-space: nowrap; }\r\n" +
                   "#mobile-kbd-input { position: fixed; left: -9999px; top: 0; width: 1px; height: 1px; opacity: 0.01; font-size: 16px; }\r\n" +
                   "@media (max-width: 640px) { .badge { display: none; } #hud { padding: 4px 8px; } .btn { padding: 5px 8px; font-size: 11px; } }\r\n" +
                   "</style>\r\n" +
                   "</head>\r\n" +
                   "<body>\r\n" +
                   "<div id=\"hud\">\r\n" +
                   "  <div class=\"hud-left\">\r\n" +
                   "    <div class=\"pulse\"></div>\r\n" +
                   "    <span class=\"hud-title\">jDroid-X View</span>\r\n" +
                   "    <span class=\"badge\">PORT 8088</span>\r\n" +
                   "    <span id=\"stats\">Target: " + (string.IsNullOrEmpty(targetId) ? "AUTO" : targetId) + " | <span id=\"fps\">0</span> FPS | <span id=\"lat\">0</span>ms</span>\r\n" +
                   "  </div>\r\n" +
                   "  <div class=\"hud-right\">\r\n" +
                   "    <button type=\"button\" class=\"btn\" id=\"btn-touch-mode\" onclick=\"toggleTouchMode()\">Touch: Direct</button>\r\n" +
                   "    <button type=\"button\" class=\"btn\" onclick=\"focusKeyboard()\">⌨ Keys</button>\r\n" +
                   "    <button type=\"button\" class=\"btn\" onclick=\"toggleFullscreen()\">⛶</button>\r\n" +
                   "  </div>\r\n" +
                   "</div>\r\n" +
                   "<div id=\"viewport-container\">\r\n" +
                   "  <img id=\"screen\" src=\"\" alt=\"Connecting to remote desk...\">\r\n" +
                   "</div>\r\n" +
                   "<textarea id=\"mobile-kbd-input\" autocapitalize=\"off\" autocomplete=\"off\" autocorrect=\"off\" spellcheck=\"false\"></textarea>\r\n" +
                   "<script>\r\n" +
                   "var targetId = '" + safeTarget + "';\r\n" +
                   "var img = document.getElementById('screen');\r\n" +
                   "var fpsSpan = document.getElementById('fps');\r\n" +
                   "var latSpan = document.getElementById('lat');\r\n" +
                   "var kbdInput = document.getElementById('mobile-kbd-input');\r\n" +
                   "var lastFrameTime = performance.now();\r\n" +
                   "var frames = 0;\r\n" +
                   "var isFetching = false;\r\n" +
                   "var touchMode = 'direct';\r\n" +
                   "var viewerToken = localStorage.getItem('jdx_view_id') || ('WEB-' + Math.random().toString(36).slice(2, 8));\r\n" +
                   "var urlPasscode = (new URLSearchParams(window.location.search)).get('passcode') || '';\r\n" +
                   "try { localStorage.setItem('jdx_view_id', viewerToken); } catch(_) {}\r\n" +
                   "function buildHeaders(extra) { var h = Object.assign({ 'X-Source-Id': viewerToken, 'X-Source-Desk-Id': viewerToken }, extra || {}); if (urlPasscode) h['X-Passcode'] = urlPasscode; return h; }\r\n" +
                   "fetch('/api/relay/connect', { method: 'POST', headers: buildHeaders({ 'Content-Type': 'application/json' }), body: JSON.stringify({ targetId: targetId || 'AUTO', sourceId: viewerToken, viewerType: 'mobile-html5' }) }).catch(function(){});\r\n" +
                   "function toggleTouchMode() { touchMode = (touchMode === 'direct') ? 'trackpad' : 'direct'; document.getElementById('btn-touch-mode').textContent = 'Touch: ' + (touchMode === 'direct' ? 'Direct' : 'Trackpad'); }\r\n" +
                   "function focusKeyboard() { kbdInput.value = ''; kbdInput.focus(); }\r\n" +
                   "function fetchFrame() {\r\n" +
                   "  if (isFetching) return;\r\n" +
                   "  isFetching = true;\r\n" +
                   "  var start = performance.now();\r\n" +
                   "  var url = '/api/relay/frame_bin?targetId=' + encodeURIComponent(targetId) + '&t=' + Date.now();\r\n" +
                   "  fetch(url, { headers: buildHeaders() })\r\n" +
                   "    .then(function(res) { if (res.status === 200) return res.blob(); return null; })\r\n" +
                   "    .then(function(blob) {\r\n" +
                   "      if (blob) {\r\n" +
                   "        var oldSrc = img.src;\r\n" +
                   "        img.src = URL.createObjectURL(blob);\r\n" +
                   "        if (oldSrc.indexOf('blob:') === 0) URL.revokeObjectURL(oldSrc);\r\n" +
                   "        frames++;\r\n" +
                   "        latSpan.textContent = Math.round(performance.now() - start);\r\n" +
                   "      }\r\n" +
                   "      isFetching = false;\r\n" +
                   "    })\r\n" +
                   "    .catch(function() { isFetching = false; });\r\n" +
                   "}\r\n" +
                   "setInterval(fetchFrame, 33);\r\n" +
                   "setInterval(function() {\r\n" +
                   "  var now = performance.now();\r\n" +
                   "  var elapsed = Math.max(0.1, (now - lastFrameTime) / 1000);\r\n" +
                   "  fpsSpan.textContent = Math.round(frames / elapsed);\r\n" +
                   "  frames = 0;\r\n" +
                   "  lastFrameTime = now;\r\n" +
                   "}, 1000);\r\n" +
                   "var lastMoveTs = 0, cursorX = 640, cursorY = 360;\r\n" +
                   "function mapBtn(b) { return b === 2 ? 'Right' : (b === 1 ? 'Middle' : 'Left'); }\r\n" +
                   "function postInput(payload) {\r\n" +
                   "  fetch('/api/relay/push_input', {\r\n" +
                   "    method: 'POST',\r\n" +
                   "    headers: buildHeaders({ 'Content-Type': 'application/json' }),\r\n" +
                   "    body: JSON.stringify(payload)\r\n" +
                   "  }).catch(function() {});\r\n" +
                   "}\r\n" +
                   "function mapClientToFrame(cx, cy) {\r\n" +
                   "  var rect = img.getBoundingClientRect();\r\n" +
                   "  if (!rect.width || !rect.height) return null;\r\n" +
                   "  var fw = img.naturalWidth || 1280;\r\n" +
                   "  var fh = img.naturalHeight || 720;\r\n" +
                   "  var rx = Math.max(0, Math.min(fw, Math.round((cx - rect.left) * (fw / rect.width))));\r\n" +
                   "  var ry = Math.max(0, Math.min(fh, Math.round((cy - rect.top) * (fh / rect.height))));\r\n" +
                   "  return { x: rx, y: ry, fw: fw, fh: fh };\r\n" +
                   "}\r\n" +
                   "function sendInput(action, ev) {\r\n" +
                   "  var pt = mapClientToFrame(ev.clientX, ev.clientY);\r\n" +
                   "  if (!pt) return;\r\n" +
                   "  cursorX = pt.x; cursorY = pt.y;\r\n" +
                   "  var evType = (action === 'wheel') ? 'wheel' : 'mouse';\r\n" +
                   "  var evBody = { type: evType, action: action, x: pt.x, y: pt.y, frameW: pt.fw, frameH: pt.fh, btn: mapBtn(ev.button || 0) };\r\n" +
                   "  if (action === 'wheel') evBody.delta = ev.deltaY < 0 ? 120 : -120;\r\n" +
                   "  postInput({ targetId: targetId, type: evType, event: evBody });\r\n" +
                   "}\r\n" +
                   "function sendKey(action, ev) {\r\n" +
                   "  var evBody = { type: 'key', action: action, keyCode: ev.keyCode, key: ev.key, shift: !!ev.shiftKey, ctrl: !!ev.ctrlKey, alt: !!ev.altKey };\r\n" +
                   "  postInput({ targetId: targetId, type: 'key', event: evBody });\r\n" +
                   "}\r\n" +
                   "img.addEventListener('mousedown', function(e) { sendInput('down', e); e.preventDefault(); });\r\n" +
                   "img.addEventListener('mouseup', function(e) { sendInput('up', e); e.preventDefault(); });\r\n" +
                   "img.addEventListener('dblclick', function(e) { sendInput('dblclick', e); e.preventDefault(); });\r\n" +
                   "img.addEventListener('mousemove', function(e) { var now = Date.now(); if (now - lastMoveTs >= 16) { lastMoveTs = now; sendInput('move', e); } });\r\n" +
                   "img.addEventListener('wheel', function(e) { sendInput('wheel', e); e.preventDefault(); }, { passive: false });\r\n" +
                   "var tStartX = 0, tStartY = 0, tLastX = 0, tLastY = 0, tMoved = false, lpTimer = null, twoFingerY = 0;\r\n" +
                   "img.addEventListener('touchstart', function(e) {\r\n" +
                   "  e.preventDefault();\r\n" +
                   "  if (e.touches.length === 2) {\r\n" +
                   "    clearTimeout(lpTimer);\r\n" +
                   "    twoFingerY = (e.touches[0].clientY + e.touches[1].clientY) / 2;\r\n" +
                   "    return;\r\n" +
                   "  }\r\n" +
                   "  if (e.touches.length !== 1) return;\r\n" +
                   "  var t = e.touches[0]; tStartX = tLastX = t.clientX; tStartY = tLastY = t.clientY; tMoved = false;\r\n" +
                   "  if (touchMode === 'direct') {\r\n" +
                   "    sendInput('move', { clientX: t.clientX, clientY: t.clientY, button: 0 });\r\n" +
                   "    lpTimer = setTimeout(function() { if (!tMoved) { sendInput('click', { clientX: t.clientX, clientY: t.clientY, button: 2 }); tMoved = true; } }, 520);\r\n" +
                   "  }\r\n" +
                   "}, { passive: false });\r\n" +
                   "img.addEventListener('touchmove', function(e) {\r\n" +
                   "  e.preventDefault();\r\n" +
                   "  if (e.touches.length === 2) {\r\n" +
                   "    var midY = (e.touches[0].clientY + e.touches[1].clientY) / 2;\r\n" +
                   "    var dy = midY - twoFingerY;\r\n" +
                   "    if (Math.abs(dy) >= 12) { twoFingerY = midY; postInput({ targetId: targetId, type: 'wheel', event: { type: 'wheel', action: 'wheel', x: cursorX, y: cursorY, frameW: img.naturalWidth || 1280, frameH: img.naturalHeight || 720, delta: dy > 0 ? 120 : -120 } }); }\r\n" +
                   "    return;\r\n" +
                   "  }\r\n" +
                   "  if (e.touches.length !== 1) return;\r\n" +
                   "  var t = e.touches[0];\r\n" +
                   "  if (Math.hypot(t.clientX - tStartX, t.clientY - tStartY) > 10) { tMoved = true; clearTimeout(lpTimer); }\r\n" +
                   "  var now = Date.now(); if (now - lastMoveTs < 16) return; lastMoveTs = now;\r\n" +
                   "  if (touchMode === 'trackpad') {\r\n" +
                   "    var fw = img.naturalWidth || 1280, fh = img.naturalHeight || 720;\r\n" +
                   "    cursorX = Math.max(0, Math.min(fw, Math.round(cursorX + (t.clientX - tLastX) * 1.6)));\r\n" +
                   "    cursorY = Math.max(0, Math.min(fh, Math.round(cursorY + (t.clientY - tLastY) * 1.6)));\r\n" +
                   "    tLastX = t.clientX; tLastY = t.clientY;\r\n" +
                   "    postInput({ targetId: targetId, type: 'mouse', event: { type: 'mouse', action: 'move', x: cursorX, y: cursorY, frameW: fw, frameH: fh, btn: 'Left' } });\r\n" +
                   "  } else {\r\n" +
                   "    sendInput('move', { clientX: t.clientX, clientY: t.clientY, button: 0 });\r\n" +
                   "  }\r\n" +
                   "}, { passive: false });\r\n" +
                   "img.addEventListener('touchend', function(e) {\r\n" +
                   "  e.preventDefault(); clearTimeout(lpTimer);\r\n" +
                   "  if (!tMoved && e.changedTouches && e.changedTouches.length === 1) {\r\n" +
                   "    if (touchMode === 'trackpad') {\r\n" +
                   "      var fw = img.naturalWidth || 1280, fh = img.naturalHeight || 720;\r\n" +
                   "      postInput({ targetId: targetId, type: 'mouse', event: { type: 'mouse', action: 'click', x: cursorX, y: cursorY, frameW: fw, frameH: fh, btn: 'Left' } });\r\n" +
                   "    } else {\r\n" +
                   "      var t = e.changedTouches[0];\r\n" +
                   "      sendInput('click', { clientX: t.clientX, clientY: t.clientY, button: 0 });\r\n" +
                   "    }\r\n" +
                   "  }\r\n" +
                   "}, { passive: false });\r\n" +
                   "img.addEventListener('contextmenu', function(e) { e.preventDefault(); });\r\n" +
                   "kbdInput.addEventListener('input', function() {\r\n" +
                   "  var txt = kbdInput.value;\r\n" +
                   "  if (txt) { postInput({ targetId: targetId, type: 'text', event: { type: 'text', text: txt } }); kbdInput.value = ''; }\r\n" +
                   "});\r\n" +
                   "kbdInput.addEventListener('keydown', function(e) {\r\n" +
                   "  if (e.key === 'Backspace' || e.key === 'Enter' || e.key === 'Tab' || e.key === 'Escape') { sendKey('down', e); sendKey('up', e); e.preventDefault(); }\r\n" +
                   "});\r\n" +
                   "window.addEventListener('keydown', function(e) { if (document.activeElement === kbdInput) return; sendKey('down', e); if (e.keyCode !== 116 && e.keyCode !== 123) e.preventDefault(); });\r\n" +
                   "window.addEventListener('keyup', function(e) { if (document.activeElement === kbdInput) return; sendKey('up', e); });\r\n" +
                   "function toggleFullscreen() {\r\n" +
                   "  if (!document.fullscreenElement) document.documentElement.requestFullscreen().catch(function(){});\r\n" +
                   "  else document.exitFullscreen().catch(function(){});\r\n" +
                   "}\r\n" +
                   "</script>\r\n" +
                   "</body>\r\n" +
                   "</html>";
        }
    }

    // ==========================================================================
    // 2.6 NATIVE P2P LAN DISCOVERY ENGINE (ZERO-CONFIG JDROID-X STYLE UDP BEACON)
    // ==========================================================================

}
