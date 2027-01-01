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
    public partial class MainForm
    {
        // ======================================================================
        // GOOGLE COLAB CENTRAL CLOUD RELAY & jDroid-X SIGNALING BROKER
        // ======================================================================

        private System.Windows.Forms.Timer signalingHeartbeatTimer;
        private volatile string activeSessionToken = null;
        private System.Threading.Timer sessionLeaseRenewTimer = null;
        private string activeLeaseRelayUrl = null;
        private volatile int lastStreamedFrameWidth = 1280;
        private volatile int lastStreamedFrameHeight = 720;
        private int lastCloudInputPollTick = 0;
        private int lastLocalInputPollTick = 0;
        private int lastFpsCalcTick = 0;
        private volatile bool isCloudInputPolling = false;
        private volatile bool isLocalInputPolling = false;
        private int _isPaintPending = 0;
        private int inputPollConsecutiveErrors = 0;
        private Bitmap _reusableScaledBmp = null;
        private bool IsRelayInCooldown(string url)
        {
            return relayController.IsRelayInCooldown(url);
        }

        private void MarkRelayFailed(string url, int cooldownSec = -1)
        {
            int effectiveCooldown = cooldownSec > 0 ? cooldownSec : ((db != null && db.Settings != null && db.Settings.connection != null && db.Settings.connection.relayCooldownSeconds > 0) ? db.Settings.connection.relayCooldownSeconds : 30);
            relayController.MarkRelayFailed(url, effectiveCooldown);
        }

        private void ClearRelayCooldown(string url)
        {
            relayController.ClearRelayCooldown(url);
        }
        private volatile bool isCloudFramePushing = false;
        private volatile string activeHostLanRelayUrl = null;
        private volatile string lastHostViewerId = "";
        private int lastDispatchedKeyCode = 0;
        private int lastDispatchedKeyTick = 0;
        private readonly Queue<string> inputSendQueue = new Queue<string>();
        private readonly object inputSendLock = new object();
        private bool isInputSenderRunning = false;
        private int lastPushedFrameTick = 0;
        private int hostFramePushCounter = 0;
        private volatile bool isUdpInputHandlerBound = false;
        private volatile bool isLanUdpVerified = false;
        private volatile string verifiedUdpHostIp = null;

        public void StartSignalingHeartbeatLoop()
        {
            if (signalingHeartbeatTimer != null) return;
            try {
                int hbMs = (db != null && db.Settings != null && db.Settings.connection != null && db.Settings.connection.heartbeatIntervalMs >= 1000) ? db.Settings.connection.heartbeatIntervalMs : 15000;
                signalingHeartbeatTimer = new System.Windows.Forms.Timer { Interval = hbMs };
                signalingHeartbeatTimer.Tick += (s, e) => {
                    RegisterWithColabRelay();
                    // LAN Discovery Watchdog: Ensure beacon is permanently running
                    try {
                        if (currentHostDesktop != null && !string.IsNullOrEmpty(currentHostDesktop.RemoteId))
                        {
                            int p = (db != null && db.Settings != null && db.Settings.connection != null && db.Settings.connection.relayPort > 0) ? db.Settings.connection.relayPort : 8088;
                            int discP = (db != null && db.Settings != null && db.Settings.connection != null && db.Settings.connection.discoveryPort > 0) ? db.Settings.connection.discoveryPort : 8089;
                            LanDiscoveryEngine.Instance.Start(currentHostDesktop.RemoteId, p, discP);
                        }
                    } catch { }
                };
                signalingHeartbeatTimer.Start();
                RegisterWithColabRelay();
            } catch { }
        }

        private void RegisterWithColabRelay()
        {
            ThreadPool.QueueUserWorkItem(delegate {
                try {
                    if (currentHostDesktop == null || string.IsNullOrEmpty(currentHostDesktop.RemoteId)) return;
                    bool relayEnabled = (db != null && db.Settings != null && db.Settings.connection != null && db.Settings.connection.colabCloudRelay);
                    List<string> candidateUrls = GetRelayCandidateUrls(null, true);
                    string localLanIp = "";
                    try
                    {
                        foreach (var ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                        {
                            if (ni.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                            if (ni.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Loopback) continue;
                            foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                            {
                                if (ua.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                                {
                                    string ipStr = ua.Address.ToString();
                                    if (!ipStr.StartsWith("127.") && !ipStr.StartsWith("169.254.")) { localLanIp = ipStr; break; }
                                }
                            }
                            if (!string.IsNullOrEmpty(localLanIp)) break;
                        }
                    }
                    catch { }
                    int localHttpPort = (db != null && db.Settings != null && db.Settings.connection != null && db.Settings.connection.relayPort > 0) ? db.Settings.connection.relayPort : 8088;
                    string lanEpStr = !string.IsNullOrEmpty(localLanIp) ? ("http://" + localLanIp + ":" + localHttpPort) : "";
                    string json = string.Format("{{\"id\":\"{0}\",\"name\":\"{1}\",\"role\":\"{2}\",\"passcode\":\"{3}\",\"lanEndpoint\":\"{4}\"}}",
                        currentHostDesktop.RemoteId, currentHostDesktop.Name, currentHostDesktop.Role, currentHostDesktop.Passcode, lanEpStr);
                    byte[] bytes = System.Text.Encoding.UTF8.GetBytes(json);

                    if (!P2PUdpEngine.Instance.IsRunning)
                    {
                        int cfgUdpPort = GetConfiguredP2PUdpPort();
                        P2PUdpEngine.Instance.Start(cfgUdpPort);
                    }
                    int p2pPort = P2PUdpEngine.Instance.LocalPort;
                    string p2pEp = P2PUdpEngine.Instance.PublicReflexiveEndPoint != null ? P2PUdpEngine.Instance.PublicReflexiveEndPoint.ToString() : "";

                    string fallbackDom = (db != null && db.Settings != null && db.Settings.connection != null && !string.IsNullOrEmpty(db.Settings.connection.customDomain))
                        ? db.Settings.connection.customDomain.TrimEnd('/')
                        : "https://desk.jdroid-x.com";
                    string tUrl = (CloudflareTunnelEngine.IsRunning && !string.IsNullOrEmpty(CloudflareTunnelEngine.ActiveTunnelUrl))
                        ? CloudflareTunnelEngine.ActiveTunnelUrl
                        : ((db != null && db.Settings != null && db.Settings.connection != null && !string.IsNullOrEmpty(db.Settings.connection.customDomain)
                            && !db.Settings.connection.customDomain.Contains("127.0.0.1") && !db.Settings.connection.customDomain.ToLower().Contains("localhost"))
                            ? db.Settings.connection.customDomain
                            : (!string.IsNullOrEmpty(lanEpStr) ? lanEpStr : fallbackDom));
                    string hbJson = string.Format("{{\"deskId\":\"{0}\",\"name\":\"{1}\",\"os\":\"Windows\",\"version\":\"{2}\",\"tunnelUrl\":\"{3}\",\"localIp\":\"{4}\",\"p2pPort\":{5},\"publicEp\":\"{6}\"}}",
                        currentHostDesktop.RemoteId, currentHostDesktop.Name, RuntimeLogger.GetAppVersion(), tUrl, localLanIp ?? "", p2pPort, p2pEp);
                    byte[] hbBytes = System.Text.Encoding.UTF8.GetBytes(hbJson);

                    bool cloudOk = false;
                    List<string> regErrors = new List<string>();
                    foreach (string rUrl in candidateUrls)
                    {
                        if (IsLocalRelayUrl(rUrl) || IsRelayInCooldown(rUrl)) continue;
                        try {
                            if (relayEnabled)
                            {
                                string endpoint = rUrl.TrimEnd('/') + "/api/relay/register";
                                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(endpoint);
                                req.Method = "POST";
                                req.ContentType = "application/json";
                                req.Timeout = 3500;
                                req.ContentLength = bytes.Length;
                                using (Stream os = req.GetRequestStream())
                                {
                                    os.Write(bytes, 0, bytes.Length);
                                }
                                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse()) { }
                            }

                            // Register presence with jDroid-X Central Signaling & Heartbeat Engine
                            string hbEndpoint = rUrl.TrimEnd('/') + "/api/signaling/heartbeat";
                            HttpWebRequest hbReq = (HttpWebRequest)WebRequest.Create(hbEndpoint);
                            hbReq.Method = "POST";
                            hbReq.ContentType = "application/json";
                            hbReq.Timeout = 3500;
                            hbReq.ContentLength = hbBytes.Length;
                            using (Stream os = hbReq.GetRequestStream())
                            {
                                os.Write(hbBytes, 0, hbBytes.Length);
                            }
                            using (HttpWebResponse hbResp = (HttpWebResponse)hbReq.GetResponse())
                            {
                                if ((int)hbResp.StatusCode == 200)
                                {
                                    if (!rUrl.Contains("127.0.0.1") && !rUrl.Contains("localhost")) cloudOk = true;
                                }
                            }
                        }
                        catch (Exception exReg)
                        {
                            // Do not spam logs for stale quick-tunnel URLs; only retain if all cloud candidates fail
                            if (!rUrl.Contains(".trycloudflare.com"))
                            {
                                regErrors.Add(rUrl + " failed: " + exReg.Message);
                            }
                        }
                    }
                    if (!cloudOk && regErrors.Count > 0)
                    {
                        foreach (string errMsg in regErrors) RuntimeLogger.LogWarn("REG_SYNC", errMsg);
                    }
                } catch { }
            });
        }

        // ======================================================================
        // LIVE BIDIRECTIONAL SCREEN STREAMING & RELAY ENGINE
        // ======================================================================

        private static ImageCodecInfo GetJpegEncoder()
        {
            ImageCodecInfo[] codecs = ImageCodecInfo.GetImageEncoders();
            foreach (ImageCodecInfo codec in codecs)
            {
                if (codec.FormatID == ImageFormat.Jpeg.Guid)
                    return codec;
            }
            return null;
        }

        private static ImageCodecInfo GetCachedJpegEncoder()
        {
            if (cachedJpegEncoder == null)
            {
                cachedJpegEncoder = GetJpegEncoder();
            }
            return cachedJpegEncoder;
        }

        private void StartScreenStreamer()
        {
            if (isScreenStreamingActive) return;
            isScreenStreamingActive = true;
            try { SetThreadExecutionState(ES_CONTINUOUS | ES_SYSTEM_REQUIRED | ES_DISPLAY_REQUIRED | ES_AWAYMODE_REQUIRED); } catch { }
            try { WasapiAudioCaptureService.Instance.Start(); } catch { }
            StartHostDaemon();
            screenStreamerThread = new Thread(new ThreadStart(ScreenStreamerWorker)) { IsBackground = true };
            screenStreamerThread.Start();
            try { if (hostWakeEvent != null) hostWakeEvent.Set(); } catch { }
            RuntimeLogger.LogInfo("STREAM", "Dedicated producer ScreenStreamerWorker activated (decoupled from 12ms HostDaemonWorker input loop).");
        }

        private void StopScreenStreamer()
        {
            isScreenStreamingActive = false;
            try { SetThreadExecutionState(ES_CONTINUOUS); } catch { }
            try { WasapiAudioCaptureService.Instance.Stop(); } catch { }
            try { SetHostPrivacyCurtain(false); } catch { }
            if (screenStreamerThread != null && screenStreamerThread.IsAlive)
            {
                try { screenStreamerThread.Join(300); } catch { }
            }
            screenStreamerThread = null;
        }

        private void ScreenStreamerWorker()
        {
            while (isScreenStreamingActive && isHostDaemonRunning)
            {
                int frameIntervalMs = 33;
                try
                {
                    int targetFps = (db != null && db.Settings != null && db.Settings.display != null && db.Settings.display.targetFps >= 10 && db.Settings.display.targetFps <= 120)
                        ? db.Settings.display.targetFps
                        : 30;
                    frameIntervalMs = Math.Max(16, Math.Min(100, 1000 / targetFps));
                }
                catch { }

                int startTk = Environment.TickCount;
                try
                {
                    string hostDeskKey = currentHostDesktop != null ? currentHostDesktop.RemoteId : null;
                    if (isHostServingRemoteClient || EmbeddedRelayServer.Instance.HasActiveViewers(hostDeskKey))
                    {
                        PushLocalHostFrame();
                    }
                }
                catch { }

                int elapsed = unchecked(Environment.TickCount - startTk);
                int sleepMs = Math.Max(2, frameIntervalMs - elapsed);
                Thread.Sleep(sleepMs);
            }
        }


        // ======================================================================
        // HOST DAEMON & BIDIRECTIONAL REMOTE ADMIN INPUT ENGINE
        // ======================================================================

        public void StartHostDaemon()
        {
            EnsureUdpInputListener();
            if (isHostDaemonRunning) return;
            isHostDaemonRunning = true;
            hostDaemonThread = new Thread(new ThreadStart(HostDaemonWorker)) { IsBackground = true };
            hostDaemonThread.Start();
        }

        private void EnsureUdpInputListener()
        {
            if (isUdpInputHandlerBound) return;
            isUdpInputHandlerBound = true;
            try
            {
                P2PUdpEngine.Instance.OnPacketReceived += delegate(byte[] data, IPEndPoint remoteEp) {
                    try
                    {
                        if (data == null || data.Length < 2) return;
                        string raw = System.Text.Encoding.UTF8.GetString(data);
                        if (raw == "JDROID_UDP_PING")
                        {
                            byte[] pong = System.Text.Encoding.UTF8.GetBytes("JDROID_UDP_PONG:" + (remoteEp != null ? remoteEp.Address.ToString() : ""));
                            P2PUdpEngine.Instance.SetRemotePeer(remoteEp.Address.ToString(), remoteEp.Port);
                            P2PUdpEngine.Instance.SendPacket(pong);
                            return;
                        }
                        if (raw.StartsWith("JDROID_UDP_PONG:"))
                        {
                            if (remoteEp != null)
                            {
                                verifiedUdpHostIp = remoteEp.Address.ToString();
                                isLanUdpVerified = true;
                            }
                            return;
                        }
                        if (raw.StartsWith("{"))
                        {
                            JavaScriptSerializer ser = new JavaScriptSerializer();
                            Dictionary<string, object> dict = ser.Deserialize<Dictionary<string, object>>(raw);
                            if (dict != null)
                            {
                                ExecuteRemoteInputEvent(dict);
                                try { if (hostWakeEvent != null) hostWakeEvent.Set(); } catch { }
                            }
                        }
                    }
                    catch { }
                };
                P2PUdpEngine.Instance.OnPublicEndpointUpdated += delegate(IPEndPoint pubEp) {
                    try { RegisterWithColabRelay(); } catch { }
                };
                P2PUdpEngine.Instance.Start(GetConfiguredP2PUdpPort());
            }
            catch { }
        }

        public void StopHostDaemon()
        {
            isHostDaemonRunning = false;
            try { if (hostWakeEvent != null) hostWakeEvent.Set(); } catch { }
            if (hostDaemonThread != null && hostDaemonThread.IsAlive)
            {
                try { hostDaemonThread.Join(400); } catch { }
            }
            hostDaemonThread = null;
        }

        private void HostDaemonWorker()
        {
            // Initial warm-up: Push single baseline keyframe on boot so initial thumbnail exists
            try { PushLocalHostFrame(); } catch { }

            while (isHostDaemonRunning)
            {
                // Decouple input draining from local screen encoding so one-way viewing doesn't waste CPU/Wi-Fi
                string hostDeskKey = currentHostDesktop != null ? currentHostDesktop.RemoteId : null;
                bool isInputActive = isSessionActive || isHostServingRemoteClient || EmbeddedRelayServer.Instance.HasActiveViewers(hostDeskKey);
                bool shouldPushLocalFrames = isHostServingRemoteClient || EmbeddedRelayServer.Instance.HasActiveViewers(hostDeskKey);

                try
                {
                    // 1. Drain pending in-memory input events FIRST (sub-ms, never blocked by screen capture)
                    if (currentHostDesktop != null)
                    {
                        List<Dictionary<string, object>> localInputs = EmbeddedRelayServer.Instance.GetPendingInputEvents(currentHostDesktop.RemoteId);
                        if (localInputs != null && localInputs.Count > 0)
                        {
                            for (int li = 0; li < localInputs.Count; li++)
                            {
                                ExecuteRemoteInputEvent(localInputs[li]);
                            }
                        }
                    }

                    // 2. Poll Local/LAN and WAN relays on independent non-blocking channels
                    //    so a slow/timing-out WAN poll NEVER freezes 12ms local/LAN input!
                    if (db != null && currentHostDesktop != null)
                    {
                        int nowPollTick = Environment.TickCount;
                        bool hasLocalGateway = DependencySupervisor.Instance.ResolveGatewayFile("server.js") != null;
                        bool useLocalGateway = hasLocalGateway && (inputPollConsecutiveErrors < 3 || inputPollConsecutiveErrors % 30 == 0);
                        int baseIdlePoll = inputPollConsecutiveErrors > 0 ? Math.Min(5000, 1000 * inputPollConsecutiveErrors) : 500;
                        int localPollIntervalMs = isInputActive ? 12 : baseIdlePoll;
                        int cloudPollIntervalMs = isInputActive ? 35 : baseIdlePoll;

                        string myIdForPoll = currentHostDesktop.RemoteId;
                        int gwPort = (db != null && db.Settings != null && db.Settings.connection != null && db.Settings.connection.localPort > 0) ? db.Settings.connection.localPort : 7700;
                        string cfgDomain = (db != null && db.Settings != null && db.Settings.connection != null && !string.IsNullOrEmpty(db.Settings.connection.customDomain)) ? db.Settings.connection.customDomain.TrimEnd('/') : "https://desk.jdroid-x.com";

                        Action<string> onWsInput = delegate(string wsJson) {
                            try
                            {
                                JavaScriptSerializer wsSer = new JavaScriptSerializer();
                                Dictionary<string, object> wsDict = wsSer.Deserialize<Dictionary<string, object>>(wsJson);
                                if (wsDict != null && wsDict.ContainsKey("type") && Convert.ToString(wsDict["type"]) == "input" && wsDict.ContainsKey("event"))
                                {
                                    Dictionary<string, object> ev = wsDict["event"] as Dictionary<string, object>;
                                    if (ev != null) ExecuteRemoteInputEvent(ev);
                                }
                            }
                            catch { }
                        };

                        // 2a. Local/LAN channel (12ms cadence, never blocked by WAN)
                        string localPollUrl = !string.IsNullOrEmpty(activeHostLanRelayUrl)
                            ? activeHostLanRelayUrl
                            : (useLocalGateway ? ("http://127.0.0.1:" + gwPort) : null);
                        if (!string.IsNullOrEmpty(localPollUrl))
                        {
                            RelayWebSocketClient.EnsureHostChannel(localPollUrl, myIdForPoll, onWsInput);
                            if (isLocalInputPolling && unchecked(nowPollTick - lastLocalInputPollTick) >= 2500) isLocalInputPolling = false;
                            if (unchecked(nowPollTick - lastLocalInputPollTick) >= localPollIntervalMs && !isLocalInputPolling)
                            {
                                lastLocalInputPollTick = nowPollTick;
                                isLocalInputPolling = true;
                                PollRelayInputsOnce(localPollUrl, myIdForPoll, true, delegate { isLocalInputPolling = false; });
                            }
                        }

                        // 2b. WAN Cloud channel (35ms cadence when active, independent of local channel)
                        if (!string.IsNullOrEmpty(cfgDomain) && (isInputActive || string.IsNullOrEmpty(localPollUrl)))
                        {
                            RelayWebSocketClient.EnsureHostChannel(cfgDomain, myIdForPoll, onWsInput);
                            if (isCloudInputPolling && unchecked(nowPollTick - lastCloudInputPollTick) >= 5000) isCloudInputPolling = false;
                            if (unchecked(nowPollTick - lastCloudInputPollTick) >= cloudPollIntervalMs && !isCloudInputPolling)
                            {
                                lastCloudInputPollTick = nowPollTick;
                                isCloudInputPolling = true;
                                PollRelayInputsOnce(cfgDomain, myIdForPoll, false, delegate { isCloudInputPolling = false; });
                            }
                        }
                    }
                }
                catch { }

                // Dynamic throttle: 12ms wake cadence for snappy mouse/keyboard/drag while screen capture stays capped at ~30 FPS
                if (hostWakeEvent != null)
                {
                    hostWakeEvent.WaitOne(isInputActive ? 12 : 1000);
                }
                else
                {
                    Thread.Sleep(isInputActive ? 12 : 500);
                }
            }
        }

        private void PollRelayInputsOnce(string pollBaseUrl, string myIdForPoll, bool isLocalChannel, Action onComplete)
        {
            ThreadPool.QueueUserWorkItem(delegate {
                try
                {
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(pollBaseUrl + "/api/relay/pull_input/" + myIdForPoll);
                    req.Method = "GET";
                    req.KeepAlive = true;
                    req.ServicePoint.UseNagleAlgorithm = false;
                    req.Timeout = isLocalChannel ? 500 : 3000;
                    req.Proxy = null;
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    using (StreamReader reader = new StreamReader(resp.GetResponseStream()))
                    {
                        inputPollConsecutiveErrors = 0;
                        string jsonStr = reader.ReadToEnd();
                        JavaScriptSerializer ser = new JavaScriptSerializer();
                        ser.MaxJsonLength = 16 * 1024 * 1024;
                        Dictionary<string, object> dict = ser.Deserialize<Dictionary<string, object>>(jsonStr);
                        if (dict != null && dict.ContainsKey("success") && Convert.ToBoolean(dict["success"]))
                        {
                            object rawList = dict.ContainsKey("inputs") ? dict["inputs"] : (dict.ContainsKey("events") ? dict["events"] : null);
                            System.Collections.IEnumerable list = rawList as System.Collections.IEnumerable;
                            if (list != null)
                            {
                                foreach (object item in list)
                                {
                                    Dictionary<string, object> evDict = item as Dictionary<string, object>;
                                    if (evDict != null)
                                    {
                                        ExecuteRemoteInputEvent(evDict);
                                    }
                                }
                            }
                        }
                    }
                }
                catch (Exception exPoll)
                {
                    inputPollConsecutiveErrors = Math.Min(100, inputPollConsecutiveErrors + 1);
                    if (isLocalChannel && !string.IsNullOrEmpty(activeHostLanRelayUrl) && string.Equals(pollBaseUrl, activeHostLanRelayUrl, StringComparison.OrdinalIgnoreCase) && inputPollConsecutiveErrors >= 3)
                    {
                        RuntimeLogger.LogWarn("INPUT_POLL", "Clearing dead LAN relay URL after 3 failures: " + activeHostLanRelayUrl);
                        activeHostLanRelayUrl = null;
                    }
                    if (inputPollConsecutiveErrors == 1 || inputPollConsecutiveErrors == 10 || inputPollConsecutiveErrors == 50)
                    {
                        RuntimeLogger.LogWarn("INPUT_POLL", "Input poll error (" + inputPollConsecutiveErrors + "x on " + pollBaseUrl + "): " + exPoll.Message);
                    }
                }
                finally { if (onComplete != null) onComplete(); }
            });
        }

        private void PushLocalHostFrame()
        {
            try
            {
                if (db == null || db.Settings == null || db.Settings.connection == null || currentHostDesktop == null)
                    return;
                bool hasLocalEmbeddedViewers = EmbeddedRelayServer.Instance.HasActiveViewers(currentHostDesktop.RemoteId);
                if (isCloudFramePushing && !hasLocalEmbeddedViewers)
                    return;

                List<string> candidateUrls = GetRelayCandidateUrls(null, true);
                Rectangle screenRect = GetActiveHostScreenBounds();
                int sw = screenRect.Width;
                int sh = screenRect.Height;
                int cfgCloudW = (db != null && db.Settings != null && db.Settings.display != null && db.Settings.display.cloudMaxWidthPx >= 640) ? db.Settings.display.cloudMaxWidthPx : 1280;
                int tw = Math.Min(cfgCloudW, sw);
                int th = (int)(sh * ((float)tw / sw));
                lastStreamedFrameWidth = tw;
                lastStreamedFrameHeight = th;

                // Audio chunk update
                try {
                    byte[] curWav = WasapiAudioCaptureService.Instance.GetLatestWavChunk();
                    if (curWav != null && curWav.Length > 0)
                    {
                        EmbeddedRelayServer.Instance.UpdateAudioChunk(currentHostDesktop.RemoteId, curWav);
                    }
                } catch { }

                byte[] rawBytes = null;
                DxgiCaptureService.Instance.CaptureScreenInto(screenRect, delegate(Bitmap fullBmp)
                {
                    using (Graphics g = Graphics.FromImage(fullBmp))
                    {
                        // Real OS Hardware Cursor Blitting
                        try {
                            CURSORINFO pci;
                            pci.cbSize = Marshal.SizeOf(typeof(CURSORINFO));
                            if (GetCursorInfo(out pci) && pci.flags == CURSOR_SHOWING)
                            {
                                int cursorX = pci.ptScreenPos.x - screenRect.Left;
                                int cursorY = pci.ptScreenPos.y - screenRect.Top;
                                if (cursorX >= 0 && cursorX < sw && cursorY >= 0 && cursorY < sh)
                                {
                                    IntPtr hdc = g.GetHdc();
                                    try {
                                        DrawIcon(hdc, cursorX, cursorY, pci.hCursor);
                                    } finally {
                                        g.ReleaseHdc(hdc);
                                    }
                                }
                            }
                        } catch { }
                    }

                    if (_reusableScaledBmp == null || _reusableScaledBmp.Width != tw || _reusableScaledBmp.Height != th)
                    {
                        if (_reusableScaledBmp != null) { try { _reusableScaledBmp.Dispose(); } catch { } }
                        _reusableScaledBmp = new Bitmap(tw, th, PixelFormat.Format32bppArgb);
                    }
                    Bitmap scaledBmp = _reusableScaledBmp;
                    {
                        using (Graphics sg = Graphics.FromImage(scaledBmp))
                        {
                            sg.CompositingMode = CompositingMode.SourceCopy;
                            sg.CompositingQuality = CompositingQuality.HighSpeed;
                            sg.InterpolationMode = InterpolationMode.Low;
                            sg.PixelOffsetMode = PixelOffsetMode.HighSpeed;
                            sg.DrawImage(fullBmp, 0, 0, tw, th);
                        }

                        // Wire TileCodecService: skip redundant JPEG encode + network flood when screen is static
                        int nowTick = Environment.TickCount;
                        int elapsedSincePush = unchecked(nowTick - lastPushedFrameTick);
                        bool forceKey = (++hostFramePushCounter % 30 == 0) || elapsedSincePush >= 1000 || lastPushedFrameTick == 0;
                        TileFrameDiffResult diff = TileCodecService.Instance.EncodeDifferentialFrame(scaledBmp, forceKey);
                        if (diff != null && diff.DirtyCount == 0 && !forceKey)
                        {
                            return;
                        }
                        lastPushedFrameTick = nowTick;

                        using (MemoryStream ms = new MemoryStream())
                        {
                            ImageCodecInfo jpgEncoder = GetCachedJpegEncoder();
                            using (EncoderParameters ep = new EncoderParameters(1))
                            using (EncoderParameter epParam = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, (db != null && db.Settings != null && db.Settings.display != null && db.Settings.display.cloudJpegQuality >= 10 && db.Settings.display.cloudJpegQuality <= 95) ? (long)db.Settings.display.cloudJpegQuality : 45L))
                            {
                                ep.Param[0] = epParam;
                                if (jpgEncoder != null) scaledBmp.Save(ms, jpgEncoder, ep);
                                else scaledBmp.Save(ms, ImageFormat.Jpeg);
                            }
                            rawBytes = ms.ToArray();
                            EmbeddedRelayServer.Instance.StoreLocalBinaryFrame(currentHostDesktop.RemoteId, rawBytes);
                        }
                    }
                });

                if (rawBytes != null && rawBytes.Length > 0 && !isCloudFramePushing)
                {
                    isCloudFramePushing = true;
                    string targetId = currentHostDesktop.RemoteId;
                    byte[] localRawBytes = rawBytes;
                    ThreadPool.QueueUserWorkItem(delegate {
                        try
                        {
                            List<string> pushUrls = new List<string>();
                            string lanDirect = activeHostLanRelayUrl;
                            if (!string.IsNullOrEmpty(lanDirect)) pushUrls.Add(lanDirect);
                            foreach (string cu in candidateUrls) { if (!pushUrls.Contains(cu)) pushUrls.Add(cu); }
                            foreach (string rUrl in pushUrls)
                            {
                                if (pushUrls.Count > 1 && IsRelayInCooldown(rUrl)) continue;
                                // 0. Persistent WebSocket binary push (zero TLS handshake overhead; falls back to HTTP push_bin)
                                if (RelayWebSocketClient.TrySendBinaryFrame(rUrl, targetId, localRawBytes))
                                {
                                    ClearRelayCooldown(rUrl);
                                    cachedWinningRelayUrl = rUrl;
                                    lastWinningCheckTime = DateTime.Now;
                                    bytesTransferred += localRawBytes.Length;
                                    break;
                                }
                                // 1. Fast binary push first
                                try
                                {
                                    HttpWebRequest reqBin = (HttpWebRequest)WebRequest.Create(rUrl + "/api/relay/push_bin?targetId=" + targetId);
                                    reqBin.Method = "POST";
                                    reqBin.ContentType = "image/jpeg";
                                    reqBin.Headers["X-Target-Id"] = targetId;
                                    reqBin.KeepAlive = true;
                                    reqBin.ServicePoint.Expect100Continue = false;
                                    reqBin.Timeout = rUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? 2500 : 1500;
                                    reqBin.Proxy = null;
                                    reqBin.ContentLength = localRawBytes.Length;
                                    using (Stream os = reqBin.GetRequestStream())
                                    {
                                        os.Write(localRawBytes, 0, localRawBytes.Length);
                                    }
                                    using (HttpWebResponse resp = (HttpWebResponse)reqBin.GetResponse())
                                    {
                                        ClearRelayCooldown(rUrl);
                                        cachedWinningRelayUrl = rUrl;
                                        lastWinningCheckTime = DateTime.Now;
                                        bytesTransferred += localRawBytes.Length;
                                        break;
                                    }
                                }
                                catch (Exception exStream)
                                {
                                    RuntimeLogger.LogWarn("STREAM_BIN", rUrl + " error: " + exStream.Message + " -> falling back to push_frame");
                                }

                                // 2. Fallback to json base64 push
                                try
                                {
                                    string localB64 = Convert.ToBase64String(localRawBytes);
                                    string postJson = string.Format("{{\"targetId\":\"{0}\",\"frame\":\"data:image/jpeg;base64,{1}\"}}", targetId, localB64);
                                    byte[] bytes = System.Text.Encoding.UTF8.GetBytes(postJson);
                                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(rUrl + "/api/relay/push_frame");
                                    req.Method = "POST";
                                    req.ContentType = "application/json";
                                    req.Timeout = 1000;
                                    req.Proxy = null;
                                    req.ContentLength = bytes.Length;
                                    using (Stream os = req.GetRequestStream())
                                    {
                                        os.Write(bytes, 0, bytes.Length);
                                    }
                                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                                    {
                                        cachedWinningRelayUrl = rUrl;
                                        lastWinningCheckTime = DateTime.Now;
                                        bytesTransferred += bytes.Length;
                                        break;
                                    }
                                }
                                catch (Exception exStream)
                                {
                                    RuntimeLogger.LogWarn("STREAM_BIN", rUrl + " error: " + exStream.Message);
                                    MarkRelayFailed(rUrl, 30);
                                }
                            }
                        }
                        catch { }
                        finally { isCloudFramePushing = false; }
                    });
                }
            }
            catch { }
        }

        private void ExecuteRemoteInputEvent(Dictionary<string, object> ev)
        {
            try
            {
                if (ev == null) return;
                // Auto-unwrap if payload is wrapped inside "event" property
                if (!ev.ContainsKey("type") && ev.ContainsKey("event") && ev["event"] is Dictionary<string, object>)
                {
                    ev = ev["event"] as Dictionary<string, object>;
                }
                if (!ev.ContainsKey("type")) return;
                string type = ev["type"] as string;

                if (type == "session_start")
                {
                    string src = ev.ContainsKey("sourceId") ? (ev["sourceId"] as string) : "Remote Desk";
                    string viewerKey = string.IsNullOrWhiteSpace(src) ? "DEFAULT" : src.Trim();
                    lock (activeHostViewers) { activeHostViewers.Add(viewerKey); }
                    isHostServingRemoteClient = true;
                    lastPushedFrameTick = 0;
                    try { TileCodecService.Instance.ResetDeltaCache(); } catch { }
                    try { if (hostWakeEvent != null) hostWakeEvent.Set(); } catch { }
                    StartScreenStreamer();
                    if (ev.ContainsKey("viewerLanUrl") && ev["viewerLanUrl"] != null)
                    {
                        string vLanUrl = Convert.ToString(ev["viewerLanUrl"]).Trim().TrimEnd('/');
                        if (!string.IsNullOrEmpty(vLanUrl) && !vLanUrl.Contains("127.0.0.1"))
                        {
                            ThreadPool.QueueUserWorkItem(delegate {
                                try
                                {
                                    HttpWebRequest pReq = (HttpWebRequest)WebRequest.Create(vLanUrl + "/api/ping");
                                    pReq.Method = "GET";
                                    pReq.Timeout = 600;
                                    pReq.Proxy = null;
                                    using (HttpWebResponse pResp = (HttpWebResponse)pReq.GetResponse())
                                    {
                                        if (pResp.StatusCode == HttpStatusCode.OK)
                                        {
                                            activeHostLanRelayUrl = vLanUrl;
                                            cachedWinningRelayUrl = vLanUrl;
                                        }
                                    }
                                }
                                catch (Exception exLan)
                                {
                                    RuntimeLogger.LogWarn("HOST_LAN_PROBE", vLanUrl + " probe error: " + exLan.Message);
                                }
                            });
                        }
                    }
                    if (miniDeskForm != null && !miniDeskForm.IsDisposed)
                    {
                        miniDeskForm.NotifyHostSessionActive(src);
                    }
                    return;
                }
                else if (type == "session_close")
                {
                    string srcClose = ev.ContainsKey("sourceId") ? (ev["sourceId"] as string) : "";
                    int remainingViewers = 0;
                    lock (activeHostViewers)
                    {
                        if (!string.IsNullOrWhiteSpace(srcClose)) activeHostViewers.Remove(srcClose.Trim());
                        else activeHostViewers.Clear();
                        remainingViewers = activeHostViewers.Count;
                    }
                    if (remainingViewers == 0)
                    {
                        isHostServingRemoteClient = false;
                        activeHostLanRelayUrl = null;
                        StopScreenStreamer();
                        if (miniDeskForm != null && !miniDeskForm.IsDisposed)
                        {
                            miniDeskForm.NotifyHostSessionClosed();
                        }
                        DispatchToUi(() => { TryApplyDeferredUpdateIfIdle(); });
                    }
                    return;
                }

                if (type == "mouse" || type == "wheel")
                {
                    if (!hostPermissionAllowInput) return; // jDroid-X Permission Gate

                    // Ensure host knows it is actively serving client
                    if (ev.ContainsKey("sourceId"))
                    {
                        string srcIdVal = Convert.ToString(ev["sourceId"]);
                        if (!string.IsNullOrEmpty(srcIdVal)) lastHostViewerId = srcIdVal;
                    }
                    if (!isHostServingRemoteClient)
                    {
                        isHostServingRemoteClient = true;
                        if (miniDeskForm != null && !miniDeskForm.IsDisposed && !isSessionActive)
                        {
                            miniDeskForm.NotifyHostSessionActive(ev.ContainsKey("sourceId") ? Convert.ToString(ev["sourceId"]) : "Remote Desk");
                        }
                    }

                    string action = ev.ContainsKey("action") ? (ev["action"] as string) : (ev.ContainsKey("act") ? (ev["act"] as string) : (type == "wheel" ? "wheel" : "move"));
                    int rx = ev.ContainsKey("x") ? Convert.ToInt32(ev["x"]) : 0;
                    int ry = ev.ContainsKey("y") ? Convert.ToInt32(ev["y"]) : 0;
                    string btn = ev.ContainsKey("btn") ? (ev["btn"] as string) : "Left";

                    Rectangle sRect = GetActiveHostScreenBounds();
                    int hostSw = sRect.Width;
                    int hostSh = sRect.Height;
                    int evFw = ev.ContainsKey("frameW") ? Convert.ToInt32(ev["frameW"]) : 0;
                    int evFh = ev.ContainsKey("frameH") ? Convert.ToInt32(ev["frameH"]) : 0;
                    int tw = evFw > 0 ? evFw : (lastStreamedFrameWidth > 0 ? lastStreamedFrameWidth : Math.Min(1280, hostSw));
                    int th = evFh > 0 ? evFh : (lastStreamedFrameHeight > 0 ? lastStreamedFrameHeight : (int)(hostSh * ((float)tw / hostSw)));
                    int realX = tw > 0 ? (int)((float)rx / tw * hostSw) : rx;
                    int realY = th > 0 ? (int)((float)ry / th * hostSh) : ry;

                    realX = sRect.Left + Math.Max(0, Math.Min(hostSw - 1, realX));
                    realY = sRect.Top + Math.Max(0, Math.Min(hostSh - 1, realY));

                    string actLower = (action ?? "move").ToLowerInvariant();
                    int wheelDelta = 0;
                    if (actLower == "wheel" || actLower == "hwheel")
                    {
                        wheelDelta = ev.ContainsKey("delta") ? Convert.ToInt32(ev["delta"]) : (ev.ContainsKey("deltaY") ? -Convert.ToInt32(ev["deltaY"]) : 120);
                    }
                    InputInjectionService.Instance.InjectMouse(realX, realY, actLower, btn, wheelDelta);
                }
                else if (type == "key")
                {
                    if (!hostPermissionAllowInput) return; // jDroid-X Permission Gate

                    if (ev.ContainsKey("sourceId"))
                    {
                        string srcIdVal = Convert.ToString(ev["sourceId"]);
                        if (!string.IsNullOrEmpty(srcIdVal)) lastHostViewerId = srcIdVal;
                    }
                    if (!isHostServingRemoteClient)
                    {
                        isHostServingRemoteClient = true;
                        if (miniDeskForm != null && !miniDeskForm.IsDisposed && !isSessionActive)
                        {
                            miniDeskForm.NotifyHostSessionActive(ev.ContainsKey("sourceId") ? Convert.ToString(ev["sourceId"]) : "Remote Desk");
                        }
                    }

                    string action = ev.ContainsKey("action") ? (ev["action"] as string) : (ev.ContainsKey("act") ? (ev["act"] as string) : "down");
                    int keyCode = ev.ContainsKey("keyCode") ? Convert.ToInt32(ev["keyCode"]) : (ev.ContainsKey("key") ? Convert.ToInt32(ev["key"]) : 0);
                    if (keyCode > 0 && keyCode < 256)
                    {
                        if (string.Equals(action, "tap", StringComparison.OrdinalIgnoreCase))
                        {
                            bool useCtrl = ev.ContainsKey("ctrl") && Convert.ToBoolean(ev["ctrl"]);
                            bool useAlt = ev.ContainsKey("alt") && Convert.ToBoolean(ev["alt"]);
                            bool useShift = ev.ContainsKey("shift") && Convert.ToBoolean(ev["shift"]);
                            var combo = new List<ushort>(4);
                            if (useCtrl && keyCode != 0x11) combo.Add(0x11);  // VK_CONTROL
                            if (useAlt && keyCode != 0x12) combo.Add(0x12);   // VK_MENU
                            if (useShift && keyCode != 0x10) combo.Add(0x10); // VK_SHIFT
                            combo.Add((ushort)keyCode);
                            InputInjectionService.Instance.InjectKeyCombo(combo.ToArray());
                        }
                        else
                        {
                            bool isUp = string.Equals(action, "up", StringComparison.OrdinalIgnoreCase);
                            InputInjectionService.Instance.InjectKey((ushort)keyCode, isUp);
                        }
                    }
                }
                else if (type == "text" && ev.ContainsKey("text"))
                {
                    if (!hostPermissionAllowInput) return;
                    InputInjectionService.Instance.InjectUnicodeText(ev["text"] as string);
                }
                else if (type == "clipboard")
                {
                    if (hostPermissionAllowClipboard)
                    {
                        string format = ev.ContainsKey("format") ? (ev["format"] as string) : "text";
                        if (format == "image" && ev.ContainsKey("data"))
                        {
                            string b64 = ev["data"] as string;
                            if (!string.IsNullOrEmpty(b64))
                            {
                                Thread t = new Thread(() => {
                                    try {
                                        byte[] imgBytes = Convert.FromBase64String(b64);
                                        using (MemoryStream ms = new MemoryStream(imgBytes))
                                        using (Image img = Image.FromStream(ms))
                                        {
                                            Clipboard.SetImage(new Bitmap(img));
                                        }
                                        ShowToast("📋 Remote screenshot/image copied to host clipboard.");
                                    } catch { }
                                });
                                t.SetApartmentState(ApartmentState.STA);
                                t.IsBackground = true;
                                t.Start();
                            }
                        }
                        else
                        {
                            string text = ev.ContainsKey("text") ? (ev["text"] as string) : "";
                            if (!string.IsNullOrEmpty(text) && text != lastReceivedClipboardText)
                            {
                                lastReceivedClipboardText = text;
                                lastLocalClipboardText = text;
                                Thread t = new Thread(() => {
                                    try { Clipboard.SetText(text); } catch { }
                                });
                                t.SetApartmentState(ApartmentState.STA);
                                t.IsBackground = true;
                                t.Start();
                                ShowToast("📋 Remote clipboard received and synced to host.");
                            }
                        }
                    }
                }
                else if (type == "chat")
                {
                    string sender = ev.ContainsKey("sender") ? (ev["sender"] as string) : "Remote Desk";
                    string text = ev.ContainsKey("text") ? (ev["text"] as string) : "";
                    if (!string.IsNullOrEmpty(text))
                    {
                        if (this.IsHandleCreated && !this.IsDisposed)
                        {
                            this.BeginInvoke(new Action(() => {
                                ModernNotificationToast.ShowToast("💬 Message from " + sender, text, "info");
                                ShowToast("💬 [" + sender + "]: " + text);
                            }));
                        }
                    }
                }
                else if (type == "admin_cmd")
                {
                    string cmd = ev.ContainsKey("cmd") ? (ev["cmd"] as string) : "";
                    if (cmd.StartsWith("switch_monitor"))
                    {
                        int mIdx = 0;
                        if (cmd.Contains(":")) int.TryParse(cmd.Substring(cmd.IndexOf(':') + 1), out mIdx);
                        else if (cmd.Contains("_")) int.TryParse(cmd.Substring(cmd.LastIndexOf('_') + 1), out mIdx);
                        SetActiveHostMonitorIndex(mIdx);
                        try { if (hostWakeEvent != null) hostWakeEvent.Set(); } catch { }
                        string dispLabel = (activeHostMonitorIndex == -1) ? "All (Combined)" : (activeHostMonitorIndex + 1).ToString();
                        ShowToast("🖥️ Switched to Display " + dispLabel);
                    }
                    else if (cmd == "switch_sides")
                    {
                        string viewerDeskId = ev.ContainsKey("viewerDeskId") ? (ev["viewerDeskId"] as string) : "";
                        HandleSwitchSidesRequested(viewerDeskId);
                    }
                    else
                    {
                        ExecuteAdminCommand(cmd);
                    }
                }
                else if (type == "fs_request")
                {
                    ThreadPool.QueueUserWorkItem(delegate { HandleHostFsRequest(ev); });
                }
                else if (type == "session_close" || type == "disconnect")
                {
                    string closeReason = ev.ContainsKey("reason") ? Convert.ToString(ev["reason"]) : "Remote desk closed the session.";
                    if (this.IsHandleCreated && !this.IsDisposed)
                    {
                        this.BeginInvoke(new Action(() => {
                            if (isSessionActive || currentConnectionState == SessionConnectionState.Connected)
                            {
                                AbortSessionConnection("Connection Closed: " + closeReason);
                                ShowToast("Connection Closed", closeReason, "warning");
                            }
                            else
                            {
                                EmbeddedRelayServer.Instance.DisconnectAllViewers();
                                if (lblRemoteStatus != null)
                                {
                                    lblRemoteStatus.Text = "● Ready";
                                    lblRemoteStatus.ForeColor = Color.FromArgb(148, 163, 184);
                                }
                                ShowToast("Viewer Disconnected", "Remote desk ended session: " + closeReason, "info");
                            }
                        }));
                    }
                }
            }
            catch { }
        }

        private void HandleHostFsRequest(Dictionary<string, object> ev)
        {
            string requestId = (ev != null && ev.ContainsKey("requestId")) ? Convert.ToString(ev["requestId"]) : "";
            if (string.IsNullOrEmpty(requestId)) return;

            JavaScriptSerializer ser = new JavaScriptSerializer();
            ser.MaxJsonLength = 16 * 1024 * 1024;
            Dictionary<string, object> resp = new Dictionary<string, object>();
            resp["requestId"] = requestId;

            if (!hostPermissionAllowFiles)
            {
                resp["success"] = false;
                resp["error"] = "File transfer permission revoked by host.";
            }
            else
            {
                string action = ev.ContainsKey("action") ? Convert.ToString(ev["action"]).ToLowerInvariant() : "list";
                string reqPath = ev.ContainsKey("path") ? Convert.ToString(ev["path"]) : "";
                try
                {
                    if (action == "list")
                    {
                        int offset = ev.ContainsKey("offset") ? Convert.ToInt32(ev["offset"]) : 0;
                        int limit = ev.ContainsKey("limit") ? Convert.ToInt32(ev["limit"]) : FileTransferService.DefaultPageSize;
                        FileTransferService.FsListResult listRes = FileTransferService.ListDirectoryBatch(reqPath, offset, limit);
                        resp["success"] = listRes.success;
                        resp["error"] = listRes.error;
                        resp["directory"] = listRes.directory;
                        resp["parentDirectory"] = listRes.parentDirectory;
                        resp["offset"] = listRes.offset;
                        resp["limit"] = listRes.limit;
                        resp["totalCount"] = listRes.totalCount;
                        resp["hasMore"] = listRes.hasMore;
                        resp["freeBytes"] = listRes.freeBytes;
                        resp["files"] = listRes.files;
                    }
                    else if (action == "drives")
                    {
                        resp["success"] = true;
                        resp["drives"] = FileTransferService.GetReadyDriveLines();
                    }
                    else if (action == "mkdir")
                    {
                        string folderName = ev.ContainsKey("folderName") ? FileTransferService.SanitizeFileName(Convert.ToString(ev["folderName"])) : "NewFolder";
                        string baseDir = FileTransferService.ResolveSafeDirectory(reqPath, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
                        string target = Path.Combine(baseDir, folderName);
                        if (!Directory.Exists(target)) Directory.CreateDirectory(target);
                        resp["success"] = true;
                        resp["directory"] = target;
                    }
                    else if (action == "chunk_get")
                    {
                        long offset = ev.ContainsKey("offset") ? Convert.ToInt64(ev["offset"]) : 0;
                        int chunkSize = ev.ContainsKey("chunkSize") ? Math.Min(524288, Math.Max(4096, Convert.ToInt32(ev["chunkSize"]))) : FileTransferService.DefaultChunkSizeBytes;
                        if (string.IsNullOrEmpty(reqPath) || !File.Exists(reqPath))
                        {
                            resp["success"] = false;
                            resp["error"] = "Remote file not found.";
                        }
                        else
                        {
                            FileInfo fi = new FileInfo(reqPath);
                            int toRead = (int)Math.Min(chunkSize, Math.Max(0, fi.Length - offset));
                            byte[] buf = new byte[toRead];
                            using (FileStream fs = new FileStream(reqPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                            {
                                fs.Seek(offset, SeekOrigin.Begin);
                                int read = fs.Read(buf, 0, toRead);
                                if (read < toRead) Array.Resize(ref buf, read);
                            }
                            bool isFinal = (offset + buf.Length) >= fi.Length;
                            resp["success"] = true;
                            resp["fileName"] = fi.Name;
                            resp["totalSize"] = fi.Length;
                            resp["offset"] = offset;
                            resp["isFinal"] = isFinal;
                            resp["chunkBase64"] = Convert.ToBase64String(buf);
                            if (isFinal) resp["sha256"] = FileTransferService.ComputeFileSha256(reqPath);
                        }
                    }
                    else if (action == "chunk_put")
                    {
                        string transferId = ev.ContainsKey("transferId") ? Convert.ToString(ev["transferId"]) : Guid.NewGuid().ToString("N");
                        string fileName = ev.ContainsKey("fileName") ? Convert.ToString(ev["fileName"]) : "upload.bin";
                        long offset = ev.ContainsKey("offset") ? Convert.ToInt64(ev["offset"]) : 0;
                        bool isFinal = !ev.ContainsKey("isFinal") || Convert.ToBoolean(ev["isFinal"]);
                        string expectedSha = ev.ContainsKey("sha256") ? Convert.ToString(ev["sha256"]) : "";
                        string conflictPolicy = ev.ContainsKey("conflictPolicy") ? Convert.ToString(ev["conflictPolicy"]) : "overwrite";
                        string b64 = ev.ContainsKey("chunkBase64") ? Convert.ToString(ev["chunkBase64"]) : "";
                        byte[] chunkBytes = string.IsNullOrEmpty(b64) ? new byte[0] : Convert.FromBase64String(b64);
                        string targetDir = FileTransferService.ResolveSafeDirectory(reqPath, Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "transfers"));

                        string finalPath, computedSha, errMsg;
                        bool ok = FileTransferService.WriteChunkAndMaybeCommit(
                            targetDir, transferId, fileName, offset, chunkBytes, isFinal, expectedSha, conflictPolicy,
                            out finalPath, out computedSha, out errMsg);
                        resp["success"] = ok;
                        resp["error"] = errMsg;
                        resp["finalPath"] = finalPath;
                        resp["sha256"] = computedSha;
                    }
                    else if (action == "abort" || action == "fs_abort")
                    {
                        string transferId = ev.ContainsKey("transferId") ? Convert.ToString(ev["transferId"]) : "";
                        string targetDir = FileTransferService.ResolveSafeDirectory(reqPath, Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "transfers"));
                        if (!string.IsNullOrEmpty(transferId))
                        {
                            string tempPath = Path.Combine(targetDir, "temp_" + FileTransferService.SanitizeFileName(transferId) + ".part");
                            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
                        }
                        resp["success"] = true;
                        resp["status"] = "ABORTED";
                    }
                    else
                    {
                        resp["success"] = false;
                        resp["error"] = "Unsupported fs_request action: " + action;
                    }
                }
                catch (Exception ex)
                {
                    resp["success"] = false;
                    resp["error"] = ex.Message;
                }
            }

            List<string> postUrls = new List<string>();
            if (!string.IsNullOrEmpty(activeHostLanRelayUrl)) postUrls.Add(activeHostLanRelayUrl.TrimEnd('/'));
            string cfgDomain = (relayController != null && !string.IsNullOrEmpty(relayController.ConfiguredDomain))
                ? relayController.ConfiguredDomain.TrimEnd('/')
                : "";
            if (!string.IsNullOrEmpty(cfgDomain) && !postUrls.Contains(cfgDomain)) postUrls.Add(cfgDomain);
            int localPort = (db != null && db.Settings != null && db.Settings.connection != null && db.Settings.connection.localPort > 0) ? db.Settings.connection.localPort : 7700;
            string localGw = "http://127.0.0.1:" + localPort;
            if (!postUrls.Contains(localGw)) postUrls.Add(localGw);
            string embGw = "http://127.0.0.1:" + EmbeddedRelayServer.Instance.Port;
            if (!postUrls.Contains(embGw)) postUrls.Add(embGw);

            string jsonBody = ser.Serialize(resp);
            byte[] bodyData = System.Text.Encoding.UTF8.GetBytes(jsonBody);
            foreach (string baseUrl in postUrls)
            {
                try
                {
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(baseUrl + "/api/relay/files/fs-response");
                    req.Method = "POST";
                    req.ContentType = "application/json";
                    req.Timeout = 2500;
                    req.Proxy = null;
                    using (Stream reqStream = req.GetRequestStream()) reqStream.Write(bodyData, 0, bodyData.Length);
                    using (HttpWebResponse r = (HttpWebResponse)req.GetResponse())
                    {
                        if ((int)r.StatusCode >= 200 && (int)r.StatusCode < 300) break;
                    }
                }
                catch { }
            }
        }

        private void ExecuteAdminCommand(string cmd)
        {
            if (string.IsNullOrEmpty(cmd)) return;
            try
            {
                switch (cmd.ToLowerInvariant())
                {
                    case "taskmgr":
                        Process.Start(new ProcessStartInfo("taskmgr.exe") { UseShellExecute = true });
                        break;
                    case "cmd":
                        Process.Start(new ProcessStartInfo("cmd.exe") { UseShellExecute = true });
                        break;
                    case "powershell":
                        Process.Start(new ProcessStartInfo("powershell.exe") { UseShellExecute = true });
                        break;
                    case "explorer":
                        if (hostPermissionAllowFiles)
                        {
                            Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true });
                        }
                        break;
                    case "lock":
                        try { Process.Start("rundll32.exe", "user32.dll,LockWorkStation"); } catch { }
                        break;
                    case "cad":
                    case "sas_ctrl_alt_del":
                        if (!InputInjectionService.Instance.TrySendCtrlAltDel())
                        {
                            try { Process.Start("taskmgr.exe"); } catch { }
                        }
                        break;
                    case "block_input":
                        ApplyHostLocalInputBlock(!isLocalInputBlockedByRemote);
                        break;
                    case "block_input_on":
                        ApplyHostLocalInputBlock(true);
                        break;
                    case "block_input_off":
                        ApplyHostLocalInputBlock(false);
                        break;
                    case "request_keyframe":
                        TriggerHostKeyframeWake();
                        RuntimeLogger.LogInfo("STREAM", "Host keyframe requested by remote viewer — woke HostDaemonWorker (1-in-flight safe).");
                        break;
                    case "elevate":
                        if (!IsRunningElevated())
                        {
                            if (this.IsHandleCreated && !this.IsDisposed)
                            {
                                this.BeginInvoke(new Action(() => {
                                    DialogResult dr = MessageBox.Show(
                                        "The remote operator has requested Administrator Elevation (UAC) to interact with administrative dialogs and Secure Desktop.\n\nAllow jDroid-X-Desk to restart with Administrator privileges?",
                                        "jDroid-X UAC Elevation Request",
                                        MessageBoxButtons.YesNo,
                                        MessageBoxIcon.Question);
                                    if (dr == DialogResult.Yes)
                                    {
                                        string curSession = (connectedTargetDesktop != null) ? connectedTargetDesktop.RemoteId : (currentHostDesktop != null ? currentHostDesktop.RemoteId : null);
                                        RequestProcessElevation(curSession);
                                    }
                                }));
                            }
                        }
                        else
                        {
                            ShowToast("🛡️ Workstation is already running with Administrator privileges.");
                        }
                        break;
                    case "restart":
                        try { Process.Start(new ProcessStartInfo("shutdown.exe", "/r /t 10 /c \"Remote reboot initiated by jDroid-X operator\"") { UseShellExecute = false, CreateNoWindow = true }); } catch { }
                        break;
                    case "privacy_mode_on":
                        isPrivacyModeActive = true;
                        SetHostPrivacyCurtain(true);
                        ShowToast("⦸ Remote Privacy Screen Curtain enabled by operator.");
                        break;
                    case "privacy_mode_off":
                        isPrivacyModeActive = false;
                        SetHostPrivacyCurtain(false);
                        ShowToast("⦸ Remote Privacy Screen Curtain disabled.");
                        break;
                    case "key_win":
                        InputInjectionService.Instance.InjectKeyCombo(0x5B); // VK_LWIN
                        break;
                    case "key_esc":
                        InputInjectionService.Instance.InjectKeyCombo(0x1B); // VK_ESCAPE
                        break;
                    case "key_tab":
                        InputInjectionService.Instance.InjectKeyCombo(0x09); // VK_TAB
                        break;
                    case "key_alttab":
                        InputInjectionService.Instance.InjectKeyCombo(0x12, 0x09); // Alt + Tab
                        break;
                    case "key_altf4":
                        InputInjectionService.Instance.InjectKeyCombo(0x12, 0x73); // Alt + F4
                        break;
                    case "paste_keystrokes":
                        InputInjectionService.Instance.InjectKeyCombo(0x11, 0x56); // Ctrl + V
                        break;
                    case "audio_toggle":
                        try {
                            bool active = WasapiAudioCaptureService.Instance.IsRunning;
                            if (active) WasapiAudioCaptureService.Instance.Stop();
                            else WasapiAudioCaptureService.Instance.Start();
                            ShowToast(WasapiAudioCaptureService.Instance.IsRunning ? "🔊 Audio loopback active" : "🔇 Audio loopback muted");
                        } catch { }
                        break;
                }
            }
            catch { }
        }

        private Form hostPrivacyCurtainForm = null;

        private void SetHostPrivacyCurtain(bool active)
        {
            try
            {
                if (this.InvokeRequired)
                {
                    this.BeginInvoke(new Action<bool>(SetHostPrivacyCurtain), active);
                    return;
                }
                if (active)
                {
                    if (hostPrivacyCurtainForm == null || hostPrivacyCurtainForm.IsDisposed)
                    {
                        hostPrivacyCurtainForm = new Form
                        {
                            FormBorderStyle = FormBorderStyle.None,
                            WindowState = FormWindowState.Normal,
                            TopMost = true,
                            ShowInTaskbar = false,
                            BackColor = Color.FromArgb(15, 23, 42),
                            Opacity = 0.98,
                            StartPosition = FormStartPosition.Manual,
                            Bounds = SystemInformation.VirtualScreen
                        };
                        Label lbl = new Label
                        {
                            Text = "🔒 Privacy Screen Curtain Active\njDroid-X Remote Maintenance in Progress",
                            ForeColor = Color.FromArgb(241, 245, 249),
                            Font = new Font("Segoe UI", 22, FontStyle.Bold),
                            TextAlign = ContentAlignment.MiddleCenter,
                            Dock = DockStyle.Fill
                        };
                        hostPrivacyCurtainForm.Controls.Add(lbl);
                    }
                    hostPrivacyCurtainForm.Show();
                    hostPrivacyCurtainForm.BringToFront();
                }
                else
                {
                    if (hostPrivacyCurtainForm != null && !hostPrivacyCurtainForm.IsDisposed)
                    {
                        hostPrivacyCurtainForm.Hide();
                    }
                }
            }
            catch { }
        }

        public bool MapCanvasToRemote(int clientX, int clientY, int cw, int ch, out int remoteX, out int remoteY)
        {
            remoteX = 0;
            remoteY = 0;
            if (cw <= 0 || ch <= 0) return false;
            int imgW = 1280;
            int imgH = 720;
            lock (frameLock)
            {
                if (latestRemoteFrame != null)
                {
                    imgW = latestRemoteFrame.Width;
                    imgH = latestRemoteFrame.Height;
                }
            }

            Rectangle rect = GetDisplayedFrameRect(imgW, imgH, cw, ch, smartFitMode);
            if (smartFitMode == "SmartFit")
            {
                float ratio = (float)rect.Width / imgW;
                if (clientX < rect.X || clientX > rect.X + rect.Width || clientY < rect.Y || clientY > rect.Y + rect.Height)
                    return false;
                remoteX = (int)((clientX - rect.X) / ratio);
                remoteY = (int)((clientY - rect.Y) / ratio);
            }
            else if (smartFitMode == "Original 1:1")
            {
                remoteX = clientX;
                remoteY = clientY;
            }
            else
            {
                remoteX = (int)((float)clientX / cw * imgW);
                remoteY = (int)((float)clientY / ch * imgH);
            }
            return true;
        }

        public bool MapCanvasToRemote(int clientX, int clientY, out int remoteX, out int remoteY)
        {
            int cw = (viewportCanvas != null) ? viewportCanvas.Width : 0;
            int ch = (viewportCanvas != null) ? viewportCanvas.Height : 0;
            return MapCanvasToRemote(clientX, clientY, cw, ch, out remoteX, out remoteY);
        }

        private void SendRemoteInput(string eventType, Dictionary<string, object> details)
        {
            lastUserActivityUtc = DateTime.UtcNow;
            if (!isSessionActive || string.IsNullOrEmpty(activeReceiverTargetId)) return;
            try
            {
                details["type"] = eventType;
                if ((eventType == "mouse" || eventType == "wheel") && !details.ContainsKey("frameW"))
                {
                    int fw = 1280, fh = 720;
                    lock (frameLock)
                    {
                        if (latestRemoteFrame != null) { fw = latestRemoteFrame.Width; fh = latestRemoteFrame.Height; }
                    }
                    details["frameW"] = fw;
                    details["frameH"] = fh;
                }
                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["targetId"] = activeReceiverTargetId;
                payload["sourceId"] = currentHostDesktop != null ? currentHostDesktop.RemoteId : "Remote Desk";
                payload["sender"] = payload["sourceId"];
                payload["event"] = details;

                JavaScriptSerializer ser = new JavaScriptSerializer();
                string json = ser.Serialize(payload);
                lock (inputSendLock)
                {
                    if (inputSendQueue.Count > 64 && eventType == "mouse" && Convert.ToString(details["action"]) == "move")
                    {
                        return;
                    }
                    inputSendQueue.Enqueue(json);
                    if (!isInputSenderRunning)
                    {
                        isInputSenderRunning = true;
                        ThreadPool.QueueUserWorkItem(delegate { ProcessInputSendQueue(); });
                    }
                }
            }
            catch { }
        }

        private int GetConfiguredRelayPort()
        {
            return (db != null && db.Settings != null && db.Settings.connection != null && db.Settings.connection.relayPort > 0)
                ? db.Settings.connection.relayPort
                : 8088;
        }

        public int GetConfiguredLocalGatewayPort()
        {
            if (db != null && db.Settings != null && db.Settings.connection != null)
            {
                if (db.Settings.connection.localPort > 0 && db.Settings.connection.localPort != 7070)
                    return db.Settings.connection.localPort;
                if (db.Settings.connection.tunnelPort > 0)
                    return db.Settings.connection.tunnelPort;
            }
            return 7700;
        }

        public int GetConfiguredDiscoveryPort()
        {
            return (db != null && db.Settings != null && db.Settings.connection != null && db.Settings.connection.discoveryPort > 0)
                ? db.Settings.connection.discoveryPort
                : 8089;
        }

        public int GetConfiguredP2PUdpPort()
        {
            return (db != null && db.Settings != null && db.Settings.connection != null && db.Settings.connection.p2pUdpPort > 0)
                ? db.Settings.connection.p2pUdpPort
                : 8090;
        }

        private bool IsLocalRelayUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return false;
            int p = GetConfiguredRelayPort();
            return url.StartsWith("http://127.0.0.1:" + p) || url.StartsWith("http://localhost:" + p);
        }

        private void ProcessInputSendQueue()
        {
            while (true)
            {
                string json = null;
                lock (inputSendLock)
                {
                    if (inputSendQueue.Count == 0)
                    {
                        isInputSenderRunning = false;
                        return;
                    }
                    json = inputSendQueue.Dequeue();
                    // Coalesce consecutive mouse-move events so stale moves never backlog clicks or keyboard input
                    while (inputSendQueue.Count > 0 && json.Contains("\"action\":\"move\""))
                    {
                        string nextJson = inputSendQueue.Peek();
                        if (nextJson.Contains("\"action\":\"move\""))
                        {
                            json = inputSendQueue.Dequeue();
                        }
                        else
                        {
                            break;
                        }
                    }
                }
                try
                {
                    List<string> candidateUrls = new List<string>();
                    if (!string.IsNullOrEmpty(cachedWinningRelayUrl))
                    {
                        candidateUrls.Add(cachedWinningRelayUrl);
                    }
                    foreach (string u in GetRelayCandidateUrls(activeReceiverTargetId))
                    {
                        if (!candidateUrls.Contains(u)) candidateUrls.Add(u);
                    }
                    byte[] bytes = System.Text.Encoding.UTF8.GetBytes(json);

                    // Fast-Path: Send high-frequency mouse moves directly over verified LAN UDP (sub-1ms).
                    // Discrete events (click/down/up/key/wheel/text/cmd) always use reliable HTTP so packets can never vanish silently.
                    bool isMoveOnly = json.Contains("\"action\":\"move\"");
                    if (isMoveOnly && isLanUdpVerified && !string.IsNullOrEmpty(verifiedUdpHostIp) && P2PUdpEngine.Instance.IsRunning)
                    {
                        try
                        {
                            P2PUdpEngine.Instance.SetRemotePeer(verifiedUdpHostIp, GetConfiguredP2PUdpPort());
                            if (P2PUdpEngine.Instance.SendPacket(bytes))
                            {
                                continue;
                            }
                        }
                        catch { }
                    }

                    string srcId = currentHostDesktop != null ? currentHostDesktop.RemoteId : "Remote Desk";
                    bool targetIsLoopback = !string.IsNullOrEmpty(activeReceiverTargetId) && (activeReceiverTargetId.Contains("127.0.0.1") || activeReceiverTargetId.ToLower().Contains("localhost"));
                    foreach (string rUrl in candidateUrls)
                    {
                        if (!targetIsLoopback && IsLocalRelayUrl(rUrl)) continue;
                        if (candidateUrls.Count > 1 && IsRelayInCooldown(rUrl)) continue;
                        if (RelayWebSocketClient.TrySendInputJson(rUrl, srcId, activeReceiverTargetId, json, activeSessionToken))
                        {
                            ClearRelayCooldown(rUrl);
                            break;
                        }
                        try
                        {
                            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(rUrl + "/api/relay/push_input");
                            req.Method = "POST";
                            req.ContentType = "application/json";
                            req.KeepAlive = true;
                            req.ServicePoint.Expect100Continue = false;
                            req.ServicePoint.UseNagleAlgorithm = false;
                            bool isLocalOrLan = rUrl.StartsWith("http://127.0.0.1") || rUrl.StartsWith("http://192.168.") || rUrl.StartsWith("http://10.") || rUrl.StartsWith("http://172.");
                            req.Timeout = isLocalOrLan ? 450 : 4500;
                            req.Proxy = null;
                            req.Headers["X-Source-Id"] = srcId;
                            req.Headers["X-Target-Id"] = activeReceiverTargetId;
                            string tok = activeSessionToken;
                            if (!string.IsNullOrEmpty(tok)) req.Headers["X-Session-Token"] = tok;
                            req.ContentLength = bytes.Length;
                            using (Stream os = req.GetRequestStream())
                            {
                                os.Write(bytes, 0, bytes.Length);
                            }
                            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                            {
                                if (resp.StatusCode == HttpStatusCode.OK)
                                {
                                    ClearRelayCooldown(rUrl);
                                    break;
                                }
                            }
                        }
                        catch (Exception exSend)
                        {
                            if (string.Equals(rUrl, cachedWinningRelayUrl, StringComparison.OrdinalIgnoreCase))
                            {
                                MarkRelayFailed(rUrl, 5);
                                cachedWinningRelayUrl = null;
                            }
                            else
                            {
                                MarkRelayFailed(rUrl, 30);
                            }
                            RuntimeLogger.LogWarn("INPUT_SEND", "push_input failed on " + rUrl + ": " + exSend.Message);
                        }
                    }
                }
                catch { }
            }
        }

        public void DispatchRemoteMouseDown(int clientX, int clientY, MouseButtons btn, int cw = -1, int ch = -1)
        {
            if (isSessionActive || currentConnectionState == SessionConnectionState.Connected)
            {
                int w = (cw > 0) ? cw : (viewportCanvas != null ? viewportCanvas.Width : 0);
                int h = (ch > 0) ? ch : (viewportCanvas != null ? viewportCanvas.Height : 0);
                int rx, ry;
                if (MapCanvasToRemote(clientX, clientY, w, h, out rx, out ry))
                {
                    Dictionary<string, object> ev = new Dictionary<string, object>();
                    ev["action"] = "down";
                    ev["x"] = rx;
                    ev["y"] = ry;
                    ev["btn"] = btn == MouseButtons.Right ? "Right" : (btn == MouseButtons.Middle ? "Middle" : "Left");
                    SendRemoteInput("mouse", ev);
                }
            }
        }

        public void DispatchRemoteMouseUp(int clientX, int clientY, MouseButtons btn, int cw = -1, int ch = -1)
        {
            if (isSessionActive || currentConnectionState == SessionConnectionState.Connected)
            {
                int w = (cw > 0) ? cw : (viewportCanvas != null ? viewportCanvas.Width : 0);
                int h = (ch > 0) ? ch : (viewportCanvas != null ? viewportCanvas.Height : 0);
                int rx, ry;
                if (MapCanvasToRemote(clientX, clientY, w, h, out rx, out ry))
                {
                    Dictionary<string, object> ev = new Dictionary<string, object>();
                    ev["action"] = "up";
                    ev["x"] = rx;
                    ev["y"] = ry;
                    ev["btn"] = btn == MouseButtons.Right ? "Right" : (btn == MouseButtons.Middle ? "Middle" : "Left");
                    SendRemoteInput("mouse", ev);
                }
            }
        }

        public void DispatchRemoteMouseMove(int clientX, int clientY, int cw = -1, int ch = -1)
        {
            if (isSessionActive || currentConnectionState == SessionConnectionState.Connected)
            {
                int moveThrottleMs = (db != null && db.Settings != null && db.Settings.display != null && db.Settings.display.mouseMoveThrottleMs > 0)
                    ? db.Settings.display.mouseMoveThrottleMs
                    : 16;
                if ((DateTime.Now - lastMouseMoveSent).TotalMilliseconds < moveThrottleMs) return;
                lastMouseMoveSent = DateTime.Now;

                int w = (cw > 0) ? cw : (viewportCanvas != null ? viewportCanvas.Width : 0);
                int h = (ch > 0) ? ch : (viewportCanvas != null ? viewportCanvas.Height : 0);
                int rx, ry;
                if (MapCanvasToRemote(clientX, clientY, w, h, out rx, out ry))
                {
                    Dictionary<string, object> ev = new Dictionary<string, object>();
                    ev["action"] = "move";
                    ev["x"] = rx;
                    ev["y"] = ry;
                    ev["btn"] = "None";
                    SendRemoteInput("mouse", ev);
                }
            }
        }

        public void DispatchRemoteMouseClick(int clientX, int clientY, MouseButtons btn, int cw = -1, int ch = -1)
        {
            if (isSessionActive || currentConnectionState == SessionConnectionState.Connected)
            {
                int w = (cw > 0) ? cw : (viewportCanvas != null ? viewportCanvas.Width : 0);
                int h = (ch > 0) ? ch : (viewportCanvas != null ? viewportCanvas.Height : 0);
                int rx, ry;
                if (MapCanvasToRemote(clientX, clientY, w, h, out rx, out ry))
                {
                    Dictionary<string, object> ev = new Dictionary<string, object>();
                    ev["action"] = "click";
                    ev["x"] = rx;
                    ev["y"] = ry;
                    ev["btn"] = btn == MouseButtons.Right ? "Right" : (btn == MouseButtons.Middle ? "Middle" : "Left");
                    SendRemoteInput("mouse", ev);
                }
            }
        }

        public void DispatchRemoteMouseDoubleClick(int clientX, int clientY, MouseButtons btn, int cw = -1, int ch = -1)
        {
            if (isSessionActive || currentConnectionState == SessionConnectionState.Connected)
            {
                int w = (cw > 0) ? cw : (viewportCanvas != null ? viewportCanvas.Width : 0);
                int h = (ch > 0) ? ch : (viewportCanvas != null ? viewportCanvas.Height : 0);
                int rx, ry;
                if (MapCanvasToRemote(clientX, clientY, w, h, out rx, out ry))
                {
                    Dictionary<string, object> ev = new Dictionary<string, object>();
                    ev["action"] = "dblclick";
                    ev["x"] = rx;
                    ev["y"] = ry;
                    ev["btn"] = btn == MouseButtons.Right ? "Right" : "Left";
                    SendRemoteInput("mouse", ev);
                }
            }
        }

        public void DispatchRemoteMouseWheel(int delta, int clientX, int clientY, int cw = -1, int ch = -1)
        {
            if (isSessionActive || currentConnectionState == SessionConnectionState.Connected)
            {
                int w = (cw > 0) ? cw : (viewportCanvas != null ? viewportCanvas.Width : 0);
                int h = (ch > 0) ? ch : (viewportCanvas != null ? viewportCanvas.Height : 0);
                int rx, ry;
                if (MapCanvasToRemote(clientX, clientY, w, h, out rx, out ry))
                {
                    Dictionary<string, object> ev = new Dictionary<string, object>();
                    ev["action"] = "wheel";
                    ev["delta"] = delta;
                    ev["x"] = rx;
                    ev["y"] = ry;
                    SendRemoteInput("wheel", ev);
                }
            }
        }

        public bool DispatchRemoteKey(Keys keyData)
        {
            if (isSessionActive || currentConnectionState == SessionConnectionState.Connected)
            {
                Keys pureKey = keyData & Keys.KeyCode;
                int kc = (int)pureKey;
                if (kc <= 0 || kc >= 256) return false;

                // Ignore bare modifier presses; modifier state is carried on the actual key event
                if (pureKey == Keys.ShiftKey || pureKey == Keys.LShiftKey || pureKey == Keys.RShiftKey ||
                    pureKey == Keys.ControlKey || pureKey == Keys.LControlKey || pureKey == Keys.RControlKey ||
                    pureKey == Keys.Menu || pureKey == Keys.LMenu || pureKey == Keys.RMenu)
                {
                    return false;
                }

                int nowTk = Environment.TickCount;
                int dedupMs = (db != null && db.Settings != null && db.Settings.access != null && db.Settings.access.keyDedupMs >= 0) ? db.Settings.access.keyDedupMs : 25;
                if (kc == lastDispatchedKeyCode && unchecked(nowTk - lastDispatchedKeyTick) < dedupMs)
                {
                    return true;
                }
                lastDispatchedKeyCode = kc;
                lastDispatchedKeyTick = nowTk;

                Dictionary<string, object> ev = new Dictionary<string, object>();
                ev["action"] = "tap";
                ev["keyCode"] = kc;
                if ((keyData & Keys.Shift) == Keys.Shift) ev["shift"] = true;
                if ((keyData & Keys.Control) == Keys.Control) ev["ctrl"] = true;
                if ((keyData & Keys.Alt) == Keys.Alt) ev["alt"] = true;
                SendRemoteInput("key", ev);

                return true;
            }
            return false;
        }

        private void SendRemoteAdminCommand(string cmd)
        {
            Dictionary<string, object> ev = new Dictionary<string, object>();
            ev["cmd"] = cmd;
            SendRemoteInput("admin_cmd", ev);
        }

        private void SendDirectAdminCommand(string targetDeskId, Dictionary<string, object> ev)
        {
            if (string.IsNullOrEmpty(targetDeskId) || ev == null) return;
            ThreadPool.QueueUserWorkItem(delegate {
                try
                {
                    ev["type"] = "admin_cmd";
                    Dictionary<string, object> payload = new Dictionary<string, object>();
                    payload["targetId"] = targetDeskId;
                    payload["sourceId"] = currentHostDesktop != null ? currentHostDesktop.RemoteId : "Remote Desk";
                    payload["event"] = ev;

                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    byte[] bytes = System.Text.Encoding.UTF8.GetBytes(ser.Serialize(payload));
                    foreach (string rUrl in GetRelayCandidateUrls(targetDeskId))
                    {
                        if (IsRelayInCooldown(rUrl)) continue;
                        try
                        {
                            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(rUrl + "/api/relay/push_input");
                            req.Method = "POST";
                            req.ContentType = "application/json";
                            req.KeepAlive = true;
                            req.ServicePoint.Expect100Continue = false;
                            req.ServicePoint.UseNagleAlgorithm = false;
                            req.Timeout = 1500;
                            req.Proxy = null;
                            string tok = activeSessionToken;
                            if (!string.IsNullOrEmpty(tok)) req.Headers["X-Session-Token"] = tok;
                            req.ContentLength = bytes.Length;
                            using (Stream os = req.GetRequestStream()) os.Write(bytes, 0, bytes.Length);
                            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                            {
                                if (resp.StatusCode == HttpStatusCode.OK) break;
                            }
                        }
                        catch { }
                    }
                }
                catch { }
            });
        }

        private void SendRemoteDisconnectSignal(string targetId, string reason = "User Disconnected")
        {
            if (string.IsNullOrEmpty(targetId)) return;
            ThreadPool.QueueUserWorkItem(delegate {
                try
                {
                    List<string> candidateUrls = GetRelayCandidateUrls(targetId);
                    Dictionary<string, object> payload = new Dictionary<string, object>();
                    payload["targetId"] = targetId;
                    payload["reason"] = reason;
                    string mySenderId = currentHostDesktop != null ? currentHostDesktop.RemoteId : "Remote Desk";
                    payload["sender"] = mySenderId;
                    payload["sourceId"] = mySenderId;

                    Dictionary<string, object> ev = new Dictionary<string, object>();
                    ev["type"] = "session_close";
                    ev["reason"] = reason;
                    ev["sender"] = mySenderId;
                    ev["sourceId"] = mySenderId;
                    payload["event"] = ev;

                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    string json = ser.Serialize(payload);
                    byte[] bytes = System.Text.Encoding.UTF8.GetBytes(json);

                    foreach (string rUrl in candidateUrls)
                    {
                        if (IsLocalRelayUrl(rUrl) || IsRelayInCooldown(rUrl)) continue;
                        try
                        {
                            // 1. Send session_close input event
                            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(rUrl + "/api/relay/push_input");
                            req.Method = "POST";
                            req.ContentType = "application/json";
                            req.Timeout = 800;
                            req.ContentLength = bytes.Length;
                            using (Stream os = req.GetRequestStream())
                            {
                                os.Write(bytes, 0, bytes.Length);
                            }
                            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse()) { }

                            // 2. Clear relay buffers
                            HttpWebRequest reqDisc = (HttpWebRequest)WebRequest.Create(rUrl + "/api/relay/disconnect");
                            reqDisc.Method = "POST";
                            reqDisc.ContentType = "application/json";
                            reqDisc.Timeout = 800;
                            reqDisc.ContentLength = bytes.Length;
                            using (Stream os = reqDisc.GetRequestStream())
                            {
                                os.Write(bytes, 0, bytes.Length);
                            }
                            using (HttpWebResponse respDisc = (HttpWebResponse)reqDisc.GetResponse()) { }
                        }
                        catch { }
                    }
                }
                catch { }
            });
        }

        private void CheckAndSyncAppVersion(string targetDeskId)
        {
            if (string.IsNullOrEmpty(targetDeskId)) return;
            // Never overwrite a local dev-workspace compiled binary with an older peer EXE
            if (InstallationManager.IsDevWorkspaceDirectory()) return;
            ThreadPool.QueueUserWorkItem(delegate {
                try
                {
                    string localExePath = Application.ExecutablePath;
                    if (!File.Exists(localExePath)) return;
                    FileInfo localFi = new FileInfo(localExePath);
                    long localExeSize = localFi.Length;
                    long localExeSizeKb = localExeSize / 1024;
                    DateTime localBuildUtc = localFi.LastWriteTimeUtc;

                    List<string> candidateUrls = GetRelayCandidateUrls(targetDeskId);
                    foreach (string rUrl in candidateUrls)
                    {
                        if (IsLocalRelayUrl(rUrl) || IsRelayInCooldown(rUrl)) continue;
                        try
                        {
                            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(rUrl + "/api/version");
                            req.Method = "GET";
                            req.Timeout = 2500;
                            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                            using (StreamReader sr = new StreamReader(resp.GetResponseStream()))
                            {
                                string json = sr.ReadToEnd();
                                JavaScriptSerializer ser = new JavaScriptSerializer();
                                Dictionary<string, object> dict = ser.Deserialize<Dictionary<string, object>>(json);
                                if (dict != null && dict.ContainsKey("exeSize"))
                                {
                                    long remoteExeSize = Convert.ToInt64(dict["exeSize"]);
                                    long remoteExeSizeKb = remoteExeSize / 1024;
                                    string remoteVerStr = (dict.ContainsKey("version") && dict["version"] != null) ? dict["version"].ToString().Trim() : "";
                                    string localVerStr = AutoUpdateManager.GetCurrentVersionString();
                                    string remoteBuildStr = (dict.ContainsKey("buildTimeUtc") && dict["buildTimeUtc"] != null) ? dict["buildTimeUtc"].ToString().Trim() : "";
                                    string remoteSha = (dict.ContainsKey("sha256") && dict["sha256"] != null) ? dict["sha256"].ToString().Trim() : null;

                                    bool shouldUpdate = AutoUpdateManager.IsRemoteBuildNewer(
                                        localVerStr, localExeSize, localBuildUtc, localExePath,
                                        remoteVerStr, remoteExeSize, remoteBuildStr, remoteSha,
                                        false, true);

                                    if (shouldUpdate)
                                    {
                                        string verLabel = !string.IsNullOrEmpty(remoteVerStr) ? ("v" + remoteVerStr + " ") : "";
                                        DispatchToUi(() => {
                                            ShowToast("Updating Application", string.Format("Remote Desk is on a newer build {0}({1} KB vs {2} KB). Downloading update in background...", verLabel, remoteExeSizeKb, localExeSizeKb), "info");
                                        });

                                        string updateFilePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "jDroid-X-Desk.exe.update");
                                        string dlUrl = rUrl + "/api/download-exe";
                                        string dlErr;
                                        if (AutoUpdateManager.DownloadUpdatePackage(dlUrl, updateFilePath, remoteExeSize, remoteSha, out dlErr))
                                        {
                                            HandleDownloadedUpdateReady(updateFilePath, "Peer Desk Sync " + verLabel.Trim());
                                        }
                                        break;
                                    }
                                }
                            }
                        }
                        catch { }
                    }
                }
                catch { }
            });
        }

        private void ApplyUpdateAndRestart(string updateFilePath)
        {
            try
            {
                AutoUpdateManager.IsUpdatingRestart = true;
                isSessionActive = false;
                AbortSessionConnection("Application restarting for update");
                bool isTrayOnly = (trayIcon != null && trayIcon.Visible && !this.Visible && (miniDeskForm == null || !miniDeskForm.Visible));
                bool isMiniVisible = (miniDeskForm != null && !miniDeskForm.IsDisposed && miniDeskForm.Visible);
                string launchModeArg = AutoUpdateManager.GetCurrentLaunchModeArg(MainForm.IsHeadlessMode, isTrayOnly, isMiniVisible);
                StopHostDaemon();
                StopScreenStreamer();
                StopFrameReceiver();
                StopLocalPythonRelay();
                EmbeddedRelayServer.Instance.Stop();
                LanDiscoveryEngine.Instance.Stop();
                try { CloudflareTunnelEngine.StopTunnel(); } catch { }
                try { if (db != null) db.FlushIfDirty(); } catch { }
                AutoUpdateManager.ApplyUpdateAndRestart(Application.ExecutablePath, updateFilePath, launchModeArg);
            }
            catch (Exception ex)
            {
                AutoUpdateManager.IsUpdatingRestart = false;
                ShowToast("Update Error", "Failed to apply update: " + ex.Message, "error");
            }
        }

        private void SendRemoteConnectSignal(string targetId)
        {
            if (string.IsNullOrEmpty(targetId)) return;
            ThreadPool.QueueUserWorkItem(delegate {
                try
                {
                    List<string> candidateUrls = GetRelayCandidateUrls(targetId);
                    Dictionary<string, object> payload = new Dictionary<string, object>();
                    payload["targetId"] = targetId;
                    payload["sender"] = currentHostDesktop != null ? currentHostDesktop.RemoteId : "Remote Desk";

                    Dictionary<string, object> ev = new Dictionary<string, object>();
                    ev["type"] = "session_start";
                    ev["sourceId"] = payload["sender"];
                    ev["clientTier"] = (ActiveMiniForm != null ? "mini" : (IsHeadlessMode ? "headless" : "desk"));
                    string myLanIp = LanDiscoveryEngine.GetPrimaryLocalIp();
                    if (!string.IsNullOrEmpty(myLanIp) && myLanIp != "127.0.0.1")
                    {
                        ev["viewerLanUrl"] = "http://" + myLanIp + ":" + GetConfiguredRelayPort();
                    }
                    payload["event"] = ev;

                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    string json = ser.Serialize(payload);
                    byte[] bytes = System.Text.Encoding.UTF8.GetBytes(json);

                    bool targetIsLoopback = !string.IsNullOrEmpty(targetId) && (targetId.Contains("127.0.0.1") || targetId.ToLower().Contains("localhost"));
                    foreach (string rUrl in candidateUrls)
                    {
                        if (!targetIsLoopback && IsLocalRelayUrl(rUrl)) continue;
                        try
                        {
                            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(rUrl + "/api/relay/push_input");
                            req.Method = "POST";
                            req.ContentType = "application/json";
                            req.Timeout = 1000;
                            req.Proxy = null;
                            req.ContentLength = bytes.Length;
                            using (Stream os = req.GetRequestStream())
                            {
                                os.Write(bytes, 0, bytes.Length);
                            }
                            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse()) { }
                        }
                        catch { }
                    }
                }
                catch { }
            });
        }

        private void StartFrameReceiver(string targetRemoteId)
        {
            StopFrameReceiver();
            isFrameReceiverActive = true;
            try
            {
                string myIp = LanDiscoveryEngine.GetPrimaryLocalIp();
                if (!string.IsNullOrEmpty(myIp) && myIp != "127.0.0.1")
                {
                    LanDiscoveryEngine.Instance.SendConnectSignal(targetRemoteId, "http://" + myIp + ":8088");
                }
            }
            catch { }
            activeReceiverTargetId = targetRemoteId;
            ManualResetEvent leaseReadyEvent = AcquireAndRenewSessionLease(targetRemoteId);
            try
            {
                List<string> candidateCheck = GetRelayCandidateUrls(targetRemoteId);
                if (candidateCheck != null && candidateCheck.Exists(u => u.StartsWith("https://")))
                {
                    leaseReadyEvent.WaitOne(1500); // C-1: Bounded wait so WAN stream_bin carries X-Session-Token
                }
            }
            catch { }
            RuntimeLogger.LogInfo("CONN_START", "Initiating session to " + targetRemoteId + " (v" + RuntimeLogger.GetAppVersion() + ")");
            bytesTransferred = 0;
            framesReceivedCount = 0;
            lastFramesCount = 0;
            currentMeasuredFps = 0;
            lastMeasuredRttMs = 0;
            isLanUdpVerified = false;
            verifiedUdpHostIp = null;
            EnsureUdpInputListener();
            ThreadPool.QueueUserWorkItem(delegate {
                try
                {
                    List<string> urls = GetRelayCandidateUrls(targetRemoteId);
                    foreach (string u in urls)
                    {
                        Uri parsed;
                        if (Uri.TryCreate(u, UriKind.Absolute, out parsed) && parsed.Scheme == "http" &&
                            (parsed.Host.StartsWith("192.168.") || parsed.Host.StartsWith("10.") || parsed.Host.StartsWith("172.")))
                        {
                            P2PUdpEngine.Instance.SetRemotePeer(parsed.Host, GetConfiguredP2PUdpPort());
                            P2PUdpEngine.Instance.SendPacket(System.Text.Encoding.UTF8.GetBytes("JDROID_UDP_PING"));
                            break;
                        }
                    }
                }
                catch { }
            });
            SendRemoteConnectSignal(targetRemoteId);
            frameReceiverThread = new Thread(new ThreadStart(FrameReceiverWorker)) { IsBackground = true };
            frameReceiverThread.Start();
        }

        private ManualResetEvent AcquireAndRenewSessionLease(string targetRemoteId)
        {
            ManualResetEvent doneSignal = new ManualResetEvent(false);
            if (string.IsNullOrEmpty(targetRemoteId)) { doneSignal.Set(); return doneSignal; }
            ThreadPool.QueueUserWorkItem(delegate {
                try
                {
                    int renewMs = 45000;
                    try
                    {
                        if (this.db != null && this.db.Settings != null && this.db.Settings.security != null && this.db.Settings.security.leaseRenewIntervalMs >= 10000)
                        {
                            renewMs = this.db.Settings.security.leaseRenewIntervalMs;
                        }
                    }
                    catch { }
                    List<string> urls = GetRelayCandidateUrls(targetRemoteId);
                    string srcId = currentHostDesktop != null ? currentHostDesktop.RemoteId : "PRIMARY-LOCAL";
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    byte[] body = System.Text.Encoding.UTF8.GetBytes(ser.Serialize(new Dictionary<string, object> {
                        { "targetId", targetRemoteId },
                        { "sourceId", srcId }
                    }));
                    foreach (string rUrl in urls)
                    {
                        if (IsLocalRelayUrl(rUrl)) continue;
                        try
                        {
                            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(rUrl + "/api/sessions");
                            req.Method = "POST";
                            req.ContentType = "application/json";
                            req.Timeout = 1500;
                            req.Proxy = null;
                            req.ContentLength = body.Length;
                            using (Stream os = req.GetRequestStream()) os.Write(body, 0, body.Length);
                            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                            using (StreamReader sr = new StreamReader(resp.GetResponseStream()))
                            {
                                var parsed = ser.Deserialize<Dictionary<string, object>>(sr.ReadToEnd());
                                if (parsed != null && parsed.ContainsKey("sessionToken") && parsed["sessionToken"] != null)
                                {
                                    string prevTok = activeSessionToken;
                                    if (!string.IsNullOrEmpty(prevTok))
                                    {
                                        try { RevokeSessionLease(targetRemoteId); } catch { }
                                    }
                                    activeSessionToken = parsed["sessionToken"].ToString();
                                    activeLeaseRelayUrl = rUrl;
                                    if (sessionLeaseRenewTimer != null) { try { sessionLeaseRenewTimer.Dispose(); } catch { } }
                                    sessionLeaseRenewTimer = new System.Threading.Timer(_ => {
                                        string tok = activeSessionToken;
                                        string leaseUrl = activeLeaseRelayUrl;
                                        if (string.IsNullOrEmpty(tok) || string.IsNullOrEmpty(leaseUrl)) return;
                                        try
                                        {
                                            HttpWebRequest rReq = (HttpWebRequest)WebRequest.Create(leaseUrl + "/api/security/lease/renew");
                                            rReq.Method = "POST";
                                            rReq.ContentType = "application/json";
                                            rReq.Timeout = 2000;
                                            rReq.Proxy = null;
                                            rReq.Headers["X-Session-Token"] = tok;
                                            rReq.ContentLength = 2;
                                            using (Stream ros = rReq.GetRequestStream()) ros.Write(new byte[] { 123, 125 }, 0, 2);
                                            using (HttpWebResponse rResp = (HttpWebResponse)rReq.GetResponse()) { }
                                        }
                                        catch { }
                                    }, null, renewMs, renewMs);
                                    break;
                                }
                            }
                        }
                        catch { }
                    }
                }
                catch { }
                finally { try { doneSignal.Set(); } catch { } }
            });
            return doneSignal;
        }

        private void RevokeSessionLease(string targetRemoteId)
        {
            if (sessionLeaseRenewTimer != null)
            {
                try { sessionLeaseRenewTimer.Dispose(); } catch { }
                sessionLeaseRenewTimer = null;
            }
            string tok = activeSessionToken;
            string leaseUrl = activeLeaseRelayUrl;
            activeSessionToken = null;
            activeLeaseRelayUrl = null;
            if (string.IsNullOrEmpty(tok) || string.IsNullOrEmpty(leaseUrl)) return;
            ThreadPool.QueueUserWorkItem(delegate {
                try
                {
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(leaseUrl + "/api/security/lease/revoke");
                    req.Method = "POST";
                    req.ContentType = "application/json";
                    req.Timeout = 1200;
                    req.Proxy = null;
                    req.Headers["X-Session-Token"] = tok;
                    byte[] body = System.Text.Encoding.UTF8.GetBytes("{\"targetId\":\"" + (targetRemoteId ?? "") + "\"}");
                    req.ContentLength = body.Length;
                    using (Stream os = req.GetRequestStream()) os.Write(body, 0, body.Length);
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse()) { }
                }
                catch { }
            });
        }

        private void StopFrameReceiver()
        {
            isFrameReceiverActive = false;
            RevokeSessionLease(activeReceiverTargetId);
            if (frameReceiverThread != null && frameReceiverThread.IsAlive)
            {
                try { frameReceiverThread.Join(300); } catch { }
            }
            frameReceiverThread = null;
        }

        private static int ReadExactBytes(Stream stream, byte[] buffer, int offset, int count)
        {
            int totalRead = 0;
            while (totalRead < count)
            {
                int read = stream.Read(buffer, offset + totalRead, count - totalRead);
                if (read <= 0) break;
                totalRead += read;
            }
            return totalRead;
        }

        private void ProcessAndRenderFrame(byte[] imgBytes, int rttMs)
        {
            if (imgBytes == null || imgBytes.Length == 0) return;
            try
            {
                Bitmap independentBmp = null;
                using (MemoryStream ms = new MemoryStream(imgBytes))
                using (Image temp = Image.FromStream(ms))
                {
                    independentBmp = new Bitmap(temp.Width, temp.Height, PixelFormat.Format32bppPArgb);
                    using (Graphics gCopy = Graphics.FromImage(independentBmp))
                    {
                        gCopy.DrawImage(temp, 0, 0, temp.Width, temp.Height);
                    }
                }

                Bitmap recordCopy = null;
                if (isRecordingSession)
                {
                    try { recordCopy = (Bitmap)independentBmp.Clone(); } catch { }
                }

                Image oldFrame = null;
                lock (frameLock)
                {
                    oldFrame = latestRemoteFrame;
                    latestRemoteFrame = independentBmp;
                    framesReceivedCount++;
                    bytesTransferred += imgBytes.Length;
                    lastMeasuredRttMs = Math.Max(1, rttMs);
                    int nowFpsTick = Environment.TickCount;
                    if (lastFpsCalcTick == 0) { lastFpsCalcTick = nowFpsTick; lastFramesCount = framesReceivedCount; }
                    else
                    {
                        int elapsedMs = unchecked(nowFpsTick - lastFpsCalcTick);
                        if (elapsedMs >= 1000)
                        {
                            currentMeasuredFps = (float)(framesReceivedCount - lastFramesCount) * 1000f / elapsedMs;
                            lastFramesCount = framesReceivedCount;
                            lastFpsCalcTick = nowFpsTick;
                            if (framesReceivedCount % 30 == 0 || lastMeasuredRttMs >= 250)
                            {
                                RuntimeLogger.LogInfo("STREAM_STAT", string.Format("target={0} route={1} fps={2:F1} rtt={3}ms frameKb={4:F1} udpLan={5}",
                                    activeReceiverTargetId,
                                    string.IsNullOrEmpty(cachedWinningRelayUrl) ? "unknown" : cachedWinningRelayUrl,
                                    currentMeasuredFps,
                                    lastMeasuredRttMs,
                                    imgBytes.Length / 1024.0,
                                    isLanUdpVerified));
                            }
                        }
                    }
                }

                if (oldFrame != null)
                {
                    try { oldFrame.Dispose(); } catch { }
                }

                if (recordCopy != null)
                {
                    try { RecordFrameIfActive(recordCopy); }
                    finally { try { recordCopy.Dispose(); } catch { } }
                }

                if (miniDeskForm != null && !miniDeskForm.IsDisposed)
                {
                    miniDeskForm.NotifyFrameUpdated();
                }

                if (currentConnectionState == SessionConnectionState.Connecting)
                {
                    sessionStartTime = DateTime.Now;
                    currentConnectionState = SessionConnectionState.Connected;
                    if (pendingOutgoingMonitorIndex.HasValue)
                    {
                        int mIdx = pendingOutgoingMonitorIndex.Value;
                        pendingOutgoingMonitorIndex = null;
                        int wireIdx = (mIdx == -1) ? 3 : mIdx;
                        currentClientMonitorIdx = wireIdx;
                        ForwardRemoteAdminCommand("switch_monitor:" + wireIdx);
                    }
                    DispatchToUi(() => {
                        if (connectingAnimationTimer != null) connectingAnimationTimer.Stop();
                        sessionStartTime = DateTime.Now;
                        sessionTelemetryTimer.Start();

                        if (btnDisconnect != null)
                        {
                            btnDisconnect.Text = "✕ Disconnect";
                            btnDisconnect.NormalColor = Color.FromArgb(239, 68, 68);
                        }
                        if (lblRemoteStatus != null)
                        {
                            lblRemoteStatus.Text = "● Connected";
                            lblRemoteStatus.ForeColor = Color.FromArgb(16, 185, 129);
                        }
                        if (btnCardConnect != null)
                        {
                            btnCardConnect.Text = "✕ Disconnect";
                            btnCardConnect.NormalColor = Color.FromArgb(239, 68, 68);
                        }

                        if (sessionFloatingToolbar != null && !sessionFloatingToolbar.Visible) sessionFloatingToolbar.Visible = true;
                        if (panelWelcomeCards != null && panelWelcomeCards.Visible) panelWelcomeCards.Visible = false;
                        if (viewportCanvas != null && !viewportCanvas.Visible) viewportCanvas.Visible = true;

                        db.AddLog("SESSION_START", "P2P_CONNECT", "Live stream established with " + (connectedTargetDesktop != null ? connectedTargetDesktop.Name : activeReceiverTargetId));
                        ShowToast("P2P Session Live: " + (connectedTargetDesktop != null ? connectedTargetDesktop.Name : activeReceiverTargetId));
                    });
                }

                if (viewportCanvas != null && viewportCanvas.IsHandleCreated && !viewportCanvas.IsDisposed)
                {
                    if (Interlocked.CompareExchange(ref _isPaintPending, 1, 0) == 0)
                    {
                        viewportCanvas.BeginInvoke(new Action(() => {
                            Interlocked.Exchange(ref _isPaintPending, 0);
                            if (viewportCanvas != null && !viewportCanvas.IsDisposed) viewportCanvas.Invalidate();
                        }));
                    }
                }

                if (miniDeskForm != null && !miniDeskForm.IsDisposed && miniDeskForm.Visible)
                {
                    miniDeskForm.OnRemoteFrameReceived(imgBytes.Length);
                }
            }
            catch { }
        }

        private void FrameReceiverWorker()
        {
            DateTime workerStart = DateTime.Now;
            DateTime lastFrameReceivedUtc = DateTime.UtcNow;
            while (isFrameReceiverActive && isSessionActive)
            {
                bool successFrame = false;
                try {
                    // Check connecting timeout (45 seconds)
                    if (currentConnectionState == SessionConnectionState.Connecting)
                    {
                        TimeSpan elapsed = DateTime.Now - workerStart;
                        if (elapsed.TotalSeconds > ConnectionTimeoutSeconds)
                        {
                            RuntimeLogger.LogError("CONN_TIMEOUT", ConnectionTimeoutSeconds + "s timeout awaiting frames from " + activeReceiverTargetId + " (lastRoute=" + (cachedWinningRelayUrl ?? "none") + ")");
                            DispatchToUi(() => {
                                AbortSessionConnection("Connection Timeout: Remote Desk (" + activeReceiverTargetId + ") is not streaming frames or Colab Relay is offline.");
                            });
                            break;
                        }
                        else if (elapsed.TotalSeconds > 15)
                        {
                            connectionStageMessage = "Awaiting Live Video Stream Frames from Desk " + activeReceiverTargetId + "...";
                            connectingProgressPct = Math.Min(90, (int)(20 + elapsed.TotalSeconds * 2.0));
                        }
                        else if (elapsed.TotalSeconds > 3)
                        {
                            connectionStageMessage = "Negotiating P2P Stream via Colab Relay...";
                            connectingProgressPct = Math.Min(65, (int)(15 + elapsed.TotalSeconds * 4.0));
                        }
                    }

                    if (db != null && db.Settings != null && db.Settings.connection != null && !string.IsNullOrEmpty(activeReceiverTargetId))
                    {
                        List<string> candidateUrls = GetRelayCandidateUrls(activeReceiverTargetId);

                        foreach (string rUrl in candidateUrls)
                        {
                            if (candidateUrls.Count > 1 && IsRelayInCooldown(rUrl)) continue;
                            try {
                                Stopwatch swWs = Stopwatch.StartNew();
                                string viewerSelfId = currentHostDesktop != null ? currentHostDesktop.RemoteId : "";
                                RelayWebSocketClient.EnsureViewerChannel(rUrl, viewerSelfId, activeReceiverTargetId, activeSessionToken);
                                byte[] wsBytes = RelayWebSocketClient.TryConsumeViewerFrame(rUrl, activeReceiverTargetId);
                                if (wsBytes != null && wsBytes.Length > 0)
                                {
                                    swWs.Stop();
                                    cachedWinningRelayUrl = rUrl;
                                    ProcessAndRenderFrame(wsBytes, (int)swWs.ElapsedMilliseconds);
                                    successFrame = true;
                                    break;
                                }

                                // 0. Try High-Speed Persistent Asynchronous Binary Stream (Zero RTT / 60 FPS Engine)
                                try {
                                    HttpWebRequest reqStream = (HttpWebRequest)WebRequest.Create(rUrl + "/api/relay/stream_bin/" + activeReceiverTargetId);
                                    reqStream.Method = "GET";
                                    reqStream.Proxy = null;
                                    bool isLanUrl = rUrl.StartsWith("http://192.168.") || rUrl.StartsWith("http://10.") || rUrl.StartsWith("http://172.") || rUrl.StartsWith("http://127.0.0.1");
                                    reqStream.Timeout = isLanUrl ? 1200 : 4000;
                                    reqStream.ReadWriteTimeout = 4500;
                                    if (currentHostDesktop != null && !string.IsNullOrEmpty(currentHostDesktop.RemoteId))
                                    {
                                        reqStream.Headers["X-Source-Id"] = currentHostDesktop.RemoteId;
                                    }
                                    if (connectedTargetDesktop != null && !string.IsNullOrEmpty(connectedTargetDesktop.Passcode))
                                    {
                                        reqStream.Headers["X-Passcode"] = connectedTargetDesktop.Passcode;
                                    }
                                    string streamTok = activeSessionToken;
                                    if (!string.IsNullOrEmpty(streamTok))
                                    {
                                        reqStream.Headers["X-Session-Token"] = streamTok;
                                    }
                                    using (HttpWebResponse respStream = (HttpWebResponse)reqStream.GetResponse())
                                    {
                                        if (respStream.StatusCode == HttpStatusCode.OK && respStream.ContentType != null && respStream.ContentType.Contains("octet-stream"))
                                        {
                                            using (Stream ns = respStream.GetResponseStream())
                                            {
                                                byte[] headerBuf = new byte[8];
                                                bool gotRealFrameOnThisStream = false;
                                                DateTime streamStartUtc = DateTime.UtcNow;
                                                while (isFrameReceiverActive && isSessionActive)
                                                {
                                                    Stopwatch swStream = Stopwatch.StartNew();
                                                    int hRead = ReadExactBytes(ns, headerBuf, 0, 8);
                                                    if (hRead < 8)
                                                    {
                                                        // Transient EOF: fall back to pull_bin / next candidate instead of instantly dropping session.
                                                        // Only abort if no frame has arrived for >8s while connected.
                                                        double silentSec = (DateTime.UtcNow - lastFrameReceivedUtc).TotalSeconds;
                                                        if (currentConnectionState == SessionConnectionState.Connected && silentSec > 8.0)
                                                        {
                                                            RuntimeLogger.LogWarn("STREAM_BIN", rUrl + " EOF after " + silentSec.ToString("F1") + "s without frames; closing session.");
                                                            isFrameReceiverActive = false;
                                                            DispatchToUi(() => {
                                                                AbortSessionConnection("Connection Closed by Remote Desk (Stream Terminated).");
                                                                ShowToast("Connection Closed", "Remote Desk disconnected or stopped streaming frames.", "warning");
                                                            });
                                                        }
                                                        else
                                                        {
                                                            RuntimeLogger.LogWarn("STREAM_BIN", rUrl + " transient EOF (silent " + silentSec.ToString("F1") + "s); falling back to pull_bin/reconnect.");
                                                        }
                                                        break;
                                                    }

                                                    // Keepalive heartbeat ping
                                                    if (headerBuf[0] == 'P' && headerBuf[1] == 'I' && headerBuf[2] == 'N' && headerBuf[3] == 'G')
                                                    {
                                                        if (!gotRealFrameOnThisStream && (DateTime.UtcNow - streamStartUtc).TotalSeconds > 2.5)
                                                        {
                                                            RuntimeLogger.LogWarn("STREAM_BIN", rUrl + " sent PING only (no keyframe within 2.5s), trying next candidate");
                                                            MarkRelayFailed(rUrl, 10);
                                                            break;
                                                        }
                                                        continue;
                                                    }

                                                    if (headerBuf[0] == 'J' && headerBuf[1] == 'D' && headerBuf[2] == 'X' && headerBuf[3] == 'D')
                                                    {
                                                        if (!gotRealFrameOnThisStream && cachedWinningRelayUrl != rUrl)
                                                        {
                                                            RuntimeLogger.LogInfo("CONN_ROUTE", "stream_bin connected via " + rUrl + " for " + activeReceiverTargetId);
                                                        }
                                                        cachedWinningRelayUrl = rUrl;
                                                        gotRealFrameOnThisStream = true;
                                                        int fLen = (headerBuf[4] << 24) | (headerBuf[5] << 16) | (headerBuf[6] << 8) | headerBuf[7];
                                                        if (fLen <= 0 || fLen > 10 * 1024 * 1024) break;

                                                        byte[] fBytes = new byte[fLen];
                                                        int bRead = ReadExactBytes(ns, fBytes, 0, fLen);
                                                        if (bRead < fLen) break;

                                                        swStream.Stop();
                                                        lastFrameReceivedUtc = DateTime.UtcNow;
                                                        ProcessAndRenderFrame(fBytes, (int)swStream.ElapsedMilliseconds);
                                                        successFrame = true;
                                                    }
                                                    else
                                                    {
                                                        break; // Out of sync, reconnect
                                                    }
                                                }
                                                if (successFrame) break;
                                            }
                                        }
                                    }
                                }
                                catch (WebException wex)
                                {
                                    HttpWebResponse fResp = wex.Response as HttpWebResponse;
                                    RuntimeLogger.LogWarn("STREAM_BIN", rUrl + " -> " + (fResp != null ? ((int)fResp.StatusCode).ToString() : wex.Status.ToString()) + ": " + wex.Message);
                                    if (fResp != null && fResp.StatusCode == HttpStatusCode.Forbidden)
                                    {
                                        if (currentConnectionState == SessionConnectionState.Connecting)
                                        {
                                            connectionStageMessage = "Waiting for Remote Desk (" + activeReceiverTargetId + ") to Accept Connection...";
                                            if (lblRemoteStatus != null)
                                            {
                                                DispatchToUi(() => {
                                                    if (lblRemoteStatus != null)
                                                    {
                                                        lblRemoteStatus.Text = "● Awaiting Acceptance...";
                                                        lblRemoteStatus.ForeColor = Color.FromArgb(245, 158, 11);
                                                    }
                                                });
                                            }
                                            Thread.Sleep(500);
                                            break;
                                        }
                                    }
                                    else if ((fResp != null && (fResp.StatusCode == HttpStatusCode.NotFound || fResp.StatusCode == HttpStatusCode.BadGateway || fResp.StatusCode == HttpStatusCode.ServiceUnavailable))
                                        || wex.Status == WebExceptionStatus.Timeout || wex.Status == WebExceptionStatus.ConnectFailure || wex.Status == WebExceptionStatus.NameResolutionFailure)
                                    {
                                        MarkRelayFailed(rUrl, 30);
                                        continue;
                                    }
                                }
                                catch (Exception exStream)
                                {
                                    RuntimeLogger.LogWarn("STREAM_BIN", rUrl + " error: " + exStream.Message);
                                    MarkRelayFailed(rUrl, 30);
                                    continue;
                                }

                                if (successFrame) break;

                                Stopwatch sw = Stopwatch.StartNew();
                                byte[] imgBytes = RelayWebSocketClient.TryConsumeViewerFrame(rUrl, activeReceiverTargetId);

                                // 1. Try High-Speed RAW Binary Stream Pull (0 Base64, 0 JSON overhead - 60 FPS)
                                if (imgBytes == null || imgBytes.Length == 0) try {
                                    HttpWebRequest reqBin = (HttpWebRequest)WebRequest.Create(rUrl + "/api/relay/pull_bin/" + activeReceiverTargetId);
                                    reqBin.Method = "GET";
                                    reqBin.Timeout = 1200;
                                    reqBin.Proxy = null;
                                    reqBin.KeepAlive = true;
                                    reqBin.ServicePoint.UseNagleAlgorithm = false;
                                    if (currentHostDesktop != null && !string.IsNullOrEmpty(currentHostDesktop.RemoteId))
                                    {
                                        reqBin.Headers["X-Source-Id"] = currentHostDesktop.RemoteId;
                                    }
                                    if (connectedTargetDesktop != null && !string.IsNullOrEmpty(connectedTargetDesktop.Passcode))
                                    {
                                        reqBin.Headers["X-Passcode"] = connectedTargetDesktop.Passcode;
                                    }
                                    string pullBinTok = activeSessionToken;
                                    if (!string.IsNullOrEmpty(pullBinTok))
                                    {
                                        reqBin.Headers["X-Session-Token"] = pullBinTok;
                                    }
                                    using (HttpWebResponse respBin = (HttpWebResponse)reqBin.GetResponse())
                                    {
                                        if (respBin.StatusCode == HttpStatusCode.OK && respBin.ContentType != null && respBin.ContentType.StartsWith("image/"))
                                        {
                                            using (Stream s = respBin.GetResponseStream())
                                            using (MemoryStream ms = new MemoryStream())
                                            {
                                                s.CopyTo(ms);
                                                byte[] b = ms.ToArray();
                                                if (b != null && b.Length > 100) imgBytes = b;
                                            }
                                        }
                                    }
                                }
                                catch (WebException wex)
                                {
                                    HttpWebResponse fResp = wex.Response as HttpWebResponse;
                                    RuntimeLogger.LogWarn("STREAM_BIN", rUrl + " -> " + (fResp != null ? ((int)fResp.StatusCode).ToString() : wex.Status.ToString()) + ": " + wex.Message);
                                    if (fResp != null && fResp.StatusCode == HttpStatusCode.Forbidden)
                                    {
                                        if (currentConnectionState == SessionConnectionState.Connecting)
                                        {
                                            connectionStageMessage = "Waiting for Remote Desk (" + activeReceiverTargetId + ") to Accept Connection...";
                                            if (lblRemoteStatus != null)
                                            {
                                                DispatchToUi(() => {
                                                    if (lblRemoteStatus != null)
                                                    {
                                                        lblRemoteStatus.Text = "● Awaiting Acceptance...";
                                                        lblRemoteStatus.ForeColor = Color.FromArgb(245, 158, 11);
                                                    }
                                                });
                                            }
                                            Thread.Sleep(500);
                                            break;
                                        }
                                    }
                                    else if ((fResp != null && (fResp.StatusCode == HttpStatusCode.NotFound || fResp.StatusCode == HttpStatusCode.BadGateway || fResp.StatusCode == HttpStatusCode.ServiceUnavailable))
                                        || wex.Status == WebExceptionStatus.Timeout || wex.Status == WebExceptionStatus.ConnectFailure || wex.Status == WebExceptionStatus.NameResolutionFailure)
                                    {
                                        MarkRelayFailed(rUrl, 30);
                                        continue;
                                    }
                                }
                                catch (Exception exStream)
                                {
                                    RuntimeLogger.LogWarn("STREAM_BIN", rUrl + " error: " + exStream.Message);
                                    MarkRelayFailed(rUrl, 30);
                                    continue;
                                }

                                // 2. Fallback to JSON Base64 pull
                                if (imgBytes == null)
                                {
                                    try {
                                        HttpWebRequest req = (HttpWebRequest)WebRequest.Create(rUrl + "/api/relay/pull_frame/" + activeReceiverTargetId);
                                        req.Method = "GET";
                                        req.Timeout = 1800;
                                        req.Proxy = null;
                                        req.KeepAlive = true;
                                        req.ServicePoint.UseNagleAlgorithm = false;
                                        if (currentHostDesktop != null && !string.IsNullOrEmpty(currentHostDesktop.RemoteId))
                                        {
                                            req.Headers["X-Source-Id"] = currentHostDesktop.RemoteId;
                                        }
                                        if (connectedTargetDesktop != null && !string.IsNullOrEmpty(connectedTargetDesktop.Passcode))
                                        {
                                            req.Headers["X-Passcode"] = connectedTargetDesktop.Passcode;
                                        }
                                        string pullFrameTok = activeSessionToken;
                                        if (!string.IsNullOrEmpty(pullFrameTok))
                                        {
                                            req.Headers["X-Session-Token"] = pullFrameTok;
                                        }
                                        using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                                        using (StreamReader reader = new StreamReader(resp.GetResponseStream()))
                                        {
                                            string jsonStr = reader.ReadToEnd();
                                            JavaScriptSerializer ser = new JavaScriptSerializer();
                                        ser.MaxJsonLength = 16 * 1024 * 1024;
                                            Dictionary<string, object> dict = ser.Deserialize<Dictionary<string, object>>(jsonStr);
                                            if (dict != null && dict.ContainsKey("success") && Convert.ToBoolean(dict["success"]) && dict.ContainsKey("frame"))
                                            {
                                                string frameVal = dict["frame"] as string;
                                                if (!string.IsNullOrEmpty(frameVal))
                                                {
                                                    int commaIdx = frameVal.IndexOf(',');
                                                    string rawB64 = commaIdx >= 0 ? frameVal.Substring(commaIdx + 1) : frameVal;
                                                    imgBytes = Convert.FromBase64String(rawB64);
                                                }
                                            }
                                        }
                                    } catch { }
                                }

                                if (imgBytes != null && imgBytes.Length > 0)
                                {
                                    sw.Stop();
                                    cachedWinningRelayUrl = rUrl;
                                    ProcessAndRenderFrame(imgBytes, (int)sw.ElapsedMilliseconds);
                                    successFrame = true;
                                    break;
                                }
                            } catch { }
                        }
                    }
                } catch { }

                // Anti-Freeze Radar: Detect sudden disconnection or termination of remote host ONLY AFTER Connected
                if (currentConnectionState == SessionConnectionState.Connected)
                {
                    if (successFrame)
                    {
                        lastFrameReceivedUtc = DateTime.UtcNow;
                    }
                    else if ((DateTime.UtcNow - lastFrameReceivedUtc).TotalSeconds > 8.0)
                    {
                        DispatchToUi(() => {
                            AbortSessionConnection("Connection Lost: Remote Desk is no longer transmitting frames or closed the application.");
                            ShowToast("Connection Closed", "Remote Desk stopped transmitting frames or closed the application.", "warning");
                        });
                        break;
                    }
                }
                else if (successFrame)
                {
                    lastFrameReceivedUtc = DateTime.UtcNow;
                }

                Thread.Sleep(successFrame ? 4 : 200);
            }
        }


        private void SyncFromGitHubBackend()
        {
            ThreadPool.QueueUserWorkItem(delegate {
                try {
                    if (db == null || db.Settings == null || db.Settings.connection == null) return;
                    string ghUrl = db.Settings.connection.githubBackendUrl.TrimEnd('/');
                    if (string.IsNullOrEmpty(ghUrl)) ghUrl = UpdateSourceResolver.GITHUB_RAW_DEV;

                    // AnyDesk/UltraViewer Parity: Append cache-buster timestamp to defeat Fastly 5-min CDN lag
                    long cacheBuster = DateTime.UtcNow.Ticks;

                    using (WebClient client = new WebClient()) {
                        client.Headers.Add("User-Agent", "jDroid-X-Desk/3.0");

                        // 1. Resolve Active Relay Beacon (Dead-Drop Resolver)
                        try {
                            string beaconUrl = ghUrl + "/active_beacon.json?t=" + cacheBuster;
                            string beaconJson = client.DownloadString(beaconUrl);
                            if (!string.IsNullOrEmpty(beaconJson)) {
                                JavaScriptSerializer ser = new JavaScriptSerializer();
                                Dictionary<string, object> beacon = ser.Deserialize<Dictionary<string, object>>(beaconJson);
                                if (beacon != null && beacon.ContainsKey("relay_url") && beacon["relay_url"] != null) {
                                    string discoveredRelay = beacon["relay_url"].ToString().Trim();
                                    string curRelay = db.Settings.connection.relayServer;
                                    if (!string.IsNullOrEmpty(discoveredRelay) && IsPublicCloudUrl(discoveredRelay) &&
                                        (string.IsNullOrEmpty(curRelay) || !IsPublicCloudUrl(curRelay))) {
                                        if (curRelay != discoveredRelay) {
                                            db.Settings.connection.relayServer = discoveredRelay;
                                            db.Save();
                                        }
                                    }
                                }
                            }
                        } catch { }

                        // 2. Synchronize local schema manifest if local DB empty
                        try {
                            string manifestUrl = ghUrl + "/database.json?t=" + cacheBuster;
                            string cloudJson = client.DownloadString(manifestUrl);
                            if (!string.IsNullOrEmpty(cloudJson)) {
                                if (!File.Exists(db.DbPath)) {
                                    File.WriteAllText(db.DbPath, cloudJson);
                                    db.Load();
                                    SyncDynamicDesktopsFromDatabase();
                                }
                                db.AddLog("CLOUD_SYNC", "GITHUB_OK", "Connected to GitHub SSOT: " + ghUrl);
                            }
                        } catch { }
                    }
                } catch { }
            });
        }

        // ======================================================================
        // SYSTEM TRAY & UTILITIES
        // ======================================================================

        private bool IsLocalTcpPortOpen(int port, int timeoutMs = 150)
        {
            try
            {
                using (System.Net.Sockets.TcpClient tc = new System.Net.Sockets.TcpClient())
                {
                    IAsyncResult ar = tc.BeginConnect("127.0.0.1", port, null, null);
                    bool ok = ar.AsyncWaitHandle.WaitOne(timeoutMs);
                    if (ok && tc.Connected) { tc.EndConnect(ar); return true; }
                    return false;
                }
            }
            catch { return false; }
        }

        private volatile bool trayServicesTransitioning = false;

        private static readonly Dictionary<string, Bitmap> _trayBallIconCache = new Dictionary<string, Bitmap>();
        private static Bitmap GetStatusBallIcon(string colorKey)
        {
            Bitmap cached;
            if (_trayBallIconCache.TryGetValue(colorKey, out cached) && cached != null) return cached;
            Color fill = Color.FromArgb(234, 88, 12);
            Color border = Color.FromArgb(194, 65, 12);
            if (colorKey == "green") { fill = Color.FromArgb(22, 163, 74); border = Color.FromArgb(21, 128, 61); }
            else if (colorKey == "red") { fill = Color.FromArgb(220, 38, 38); border = Color.FromArgb(185, 28, 28); }
            Bitmap bmp = new Bitmap(16, 16);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (SolidBrush br = new SolidBrush(fill))
                using (Pen pen = new Pen(border, 1f))
                {
                    g.FillEllipse(br, 2, 2, 11, 11);
                    g.DrawEllipse(pen, 2, 2, 11, 11);
                }
            }
            _trayBallIconCache[colorKey] = bmp;
            return bmp;
        }

        private void SetupTraySupervisor()
        {
            trayMenu = new ContextMenuStrip();
            trayMenu.ShowImageMargin = true;
            trayMenu.Items.Add("📱 Open Mini Desk", null, (s, e) => {
                if (miniDeskForm != null) miniDeskForm.RestoreFromTray();
                else ShowMiniDesk();
            });
            trayMenu.Items.Add("🖥️ Open Full Desk Console", null, (s, e) => { ShowFullConsole(); });
            trayMenu.Items.Add("📋 Copy My Desk ID", null, (s, e) => {
                if (currentHostDesktop != null && !string.IsNullOrEmpty(currentHostDesktop.RemoteId))
                {
                    Clipboard.SetText(currentHostDesktop.RemoteId);
                    ShowToast("Desk ID Copied", currentHostDesktop.RemoteId + " copied to clipboard.", "info");
                }
                else
                {
                    ShowToast("Desk ID Unavailable", "Local Desk ID is still initializing.", "warning");
                }
            });
            trayMenu.Items.Add("🛑 Disconnect Remote Session", null, (s, e) => {
                if (isSessionActive) DisconnectActiveSession();
                if (isHostServingRemoteClient)
                {
                    isHostServingRemoteClient = false;
                    if (miniDeskForm != null) miniDeskForm.RestoreFromTray();
                }
            });
            trayMenu.Items.Add("🔄 Check for Updates... (v" + AutoUpdateManager.GetCurrentVersionString() + ")", null, (s, e) => { CheckForUpdates(false); });

            // Unified Server Activity Submenu with True Color Green/Orange/Red GDI+ Status Balls
            ToolStripMenuItem serverActivityMenu = new ToolStripMenuItem("Server Activity • Checking...", GetStatusBallIcon("orange"));
            int trayGwPort = GetConfiguredLocalGatewayPort();
            int trayRelayPort = GetConfiguredRelayPort();
            string trayPublicUrl = (db != null && db.Settings != null && db.Settings.connection != null && !string.IsNullOrEmpty(db.Settings.connection.customDomain)) ? db.Settings.connection.customDomain.TrimEnd('/') : "https://desk.jdroid-x.com";

            ToolStripMenuItem miStatusGw = new ToolStripMenuItem("Gateway (:" + trayGwPort + "): Checking...", GetStatusBallIcon("orange"));
            ToolStripMenuItem miStatusRelay = new ToolStripMenuItem("Relay (:" + trayRelayPort + "): Checking...", GetStatusBallIcon("orange"));
            ToolStripMenuItem miStatusTunnel = new ToolStripMenuItem("Tunnel (cloudflared): Checking...", GetStatusBallIcon("orange"));
            ToolStripMenuItem miStatusKaggle = new ToolStripMenuItem("Kaggle Service (DeskBridge): Inactive", GetStatusBallIcon("red"));
            ToolStripMenuItem miStatusLocalAi = new ToolStripMenuItem("Local AI/Offload: Active", GetStatusBallIcon("green"));
            serverActivityMenu.DropDownItems.Add(miStatusGw);
            serverActivityMenu.DropDownItems.Add(miStatusRelay);
            serverActivityMenu.DropDownItems.Add(miStatusTunnel);
            serverActivityMenu.DropDownItems.Add(miStatusKaggle);
            serverActivityMenu.DropDownItems.Add(miStatusLocalAi);
            serverActivityMenu.DropDownItems.Add(new ToolStripSeparator());
            serverActivityMenu.DropDownItems.Add("Start Kaggle Service (3h CPU)", GetStatusBallIcon("green"), (s, e) => {
                int port = GetConfiguredLocalGatewayPort();
                ThreadPool.QueueUserWorkItem(delegate {
                    bool ok = DependencySupervisor.Instance.StartKaggleService(port);
                    if (!ok && !DependencySupervisor.Instance.CachedAuthConfigured)
                        ShowToast("Kaggle Auth Warning", "Opened Kaggle Draft Session; local bridge.env/User secrets missing for Edge wake.", "warning");
                });
                ShowToast("Kaggle Service (DeskBridge)", "Signaled Edge wake & opened Kaggle Draft Session (3h CPU cap).", "info");
            });
            serverActivityMenu.DropDownItems.Add("Stop Kaggle Service", GetStatusBallIcon("red"), (s, e) => {
                int port = GetConfiguredLocalGatewayPort();
                ThreadPool.QueueUserWorkItem(delegate {
                    bool ok = DependencySupervisor.Instance.StopKaggleService(port);
                    if (!ok && !DependencySupervisor.Instance.CachedAuthConfigured)
                        ShowToast("Kaggle Auth Warning", "Opened Kaggle to stop session; local bridge secrets missing for Edge sleep sync.", "warning");
                });
                ShowToast("Kaggle Service (DeskBridge)", "Marked Edge SLEEP & opened Kaggle to stop session.", "info");
            });
            serverActivityMenu.DropDownItems.Add(new ToolStripSeparator());

            serverActivityMenu.DropDownItems.Add("🌐 Open Web Portal (Port " + trayGwPort + ")", null, (s, e) => {
                int p = GetConfiguredLocalGatewayPort();
                DependencySupervisor.Instance.OpenLocalWebUrlWhenReady("http://localhost:" + p + "/jdroid-x-desk/index.html", p);
            });
            serverActivityMenu.DropDownItems.Add("🎛️ Open Feature Matrix", null, (s, e) => {
                int p = GetConfiguredLocalGatewayPort();
                DependencySupervisor.Instance.OpenLocalWebUrlWhenReady("http://localhost:" + p + "/features.html", p);
            });
            serverActivityMenu.DropDownItems.Add("🔗 Copy Public URL (" + trayPublicUrl.Replace("https://", "").Replace("http://", "") + ")", null, (s, e) => {
                try
                {
                    string dynUrl = (db != null && db.Settings != null && db.Settings.connection != null && !string.IsNullOrEmpty(db.Settings.connection.customDomain)) ? db.Settings.connection.customDomain.TrimEnd('/') : trayPublicUrl;
                    Clipboard.SetText(dynUrl);
                    ShowToast("Public URL Copied", dynUrl + " copied to clipboard.", "info");
                }
                catch { }
            });
            serverActivityMenu.DropDownItems.Add(new ToolStripSeparator());

            serverActivityMenu.DropDownItems.Add("▶️ Start All Services", null, (s, e) => {
                trayServicesTransitioning = true;
                serverActivityMenu.Image = GetStatusBallIcon("orange");
                serverActivityMenu.Text = "Server Activity • Starting...";
                ThreadPool.QueueUserWorkItem(delegate {
                    try { DependencySupervisor.Instance.EnsureHostServicesOnce(6500); } catch { }
                    finally { trayServicesTransitioning = false; }
                });
                ShowToast("jDroid-X Services", "Starting Gateway, Relay & Tunnel...", "info");
            });

            serverActivityMenu.DropDownItems.Add("🔄 Restart All Services", null, (s, e) => {
                try
                {
                    trayServicesTransitioning = true;
                    serverActivityMenu.Image = GetStatusBallIcon("orange");
                    serverActivityMenu.Text = "Server Activity • Restarting...";
                    string psPath = DependencySupervisor.Instance.ResolveRunServicesScript();
                    if (!string.IsNullOrEmpty(psPath) && File.Exists(psPath))
                    {
                        Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + psPath + "\" -Restart")
                        {
                            WindowStyle = ProcessWindowStyle.Hidden,
                            CreateNoWindow = true,
                            UseShellExecute = false
                        });
                        ShowToast("jDroid-X Services", "Services are restarting in the background...", "info");
                        ThreadPool.QueueUserWorkItem(delegate { Thread.Sleep(4000); trayServicesTransitioning = false; });
                    }
                    else
                    {
                        trayServicesTransitioning = false;
                        ShowToast("Services Script", "run-services.ps1 not found on this machine.", "warning");
                    }
                }
                catch { trayServicesTransitioning = false; }
            });

            ToolStripMenuItem autoStartItem = new ToolStripMenuItem("🚀 Start with Windows (24/7 Host)");
            autoStartItem.Checked = InstallationManager.IsAutoStartEnabled();
            autoStartItem.Click += (s, e) => {
                bool nextState = !InstallationManager.IsAutoStartEnabled();
                if (InstallationManager.SetAutoStartEnabled(nextState))
                {
                    autoStartItem.Checked = nextState;
                    ShowToast(
                        nextState ? "Autostart Enabled" : "Autostart Disabled",
                        nextState ? "jDroid-X Desk will start silently in tray on Windows boot." : "jDroid-X Desk will not auto-launch on Windows boot.",
                        "info");
                }
            };
            serverActivityMenu.DropDownItems.Add(autoStartItem);

            serverActivityMenu.DropDownItems.Add("🛑 Stop All Services", null, (s, e) => {
                try
                {
                    trayServicesTransitioning = true;
                    serverActivityMenu.Image = GetStatusBallIcon("orange");
                    serverActivityMenu.Text = "Server Activity • Stopping...";
                    int stopPort = GetConfiguredLocalGatewayPort();
                    DependencySupervisor.Instance.StopHostServices(stopPort);
                    ShowToast("jDroid-X Services", "Port " + stopPort + " gateway & cloudflared stopped.", "info");
                    ThreadPool.QueueUserWorkItem(delegate { Thread.Sleep(2500); trayServicesTransitioning = false; });
                }
                catch { trayServicesTransitioning = false; }
            });

            // Refresh true-color Red / Orange / Green GDI+ status balls & metadata on every tray right-click
            trayMenu.Opening += (s, e) => {
                int gwP = GetConfiguredLocalGatewayPort();
                int relP = GetConfiguredRelayPort();
                bool gwUp = IsLocalTcpPortOpen(gwP, 120);
                bool relUp = EmbeddedRelayServer.Instance.IsRunning || IsLocalTcpPortOpen(relP, 120);
                bool tunUp = false;
                try { tunUp = Process.GetProcessesByName("cloudflared").Length > 0; } catch { }

                miStatusGw.Image = GetStatusBallIcon(gwUp ? "green" : "red");
                miStatusGw.Text = "Gateway (:" + gwP + "): " + (gwUp ? "Active" : "Stopped");
                miStatusRelay.Image = GetStatusBallIcon(relUp ? "green" : "red");
                miStatusRelay.Text = "Relay (:" + relP + "): " + (relUp ? "Active" : "Stopped");
                miStatusTunnel.Image = GetStatusBallIcon(tunUp ? "green" : "red");
                miStatusTunnel.Text = "Tunnel (cloudflared): " + (tunUp ? "Active" : "Stopped");

                string kMode = DependencySupervisor.Instance.CachedEdgeMode ?? "SLEEP";
                bool kActive = DependencySupervisor.Instance.CachedKaggleActive;
                bool kWaking = string.Equals(kMode, "WAKING_REQUESTED", StringComparison.OrdinalIgnoreCase);
                miStatusKaggle.Image = GetStatusBallIcon(kActive ? "green" : (kWaking ? "orange" : "red"));
                miStatusKaggle.Text = "Kaggle Service (DeskBridge): " + (kActive ? "Active" : (kWaking ? "Waking..." : "Inactive"));
                bool aiPaused = DependencySupervisor.Instance.CachedLocalAiPaused;
                miStatusLocalAi.Image = GetStatusBallIcon(aiPaused ? "orange" : "green");
                miStatusLocalAi.Text = "Local AI/Offload: " + (aiPaused ? "Paused (Kaggle Handover)" : "Active");

                int upCount = (gwUp ? 1 : 0) + (relUp ? 1 : 0) + (tunUp ? 1 : 0);
                string colorKey;
                string label;
                if (trayServicesTransitioning) { colorKey = "orange"; label = "In Progress"; }
                else if (upCount == 3) { colorKey = "green"; label = "Active (3/3)"; }
                else if (upCount > 0) { colorKey = "orange"; label = "Partial (" + upCount + "/3)"; }
                else { colorKey = "red"; label = "Stopped (0/3)"; }

                serverActivityMenu.Image = GetStatusBallIcon(colorKey);
                serverActivityMenu.Text = "Server Activity • " + label;
                autoStartItem.Checked = InstallationManager.IsAutoStartEnabled();

                bool localAllUp = (upCount == 3);
                ThreadPool.QueueUserWorkItem(delegate {
                    bool wakeReq, handoverTrig;
                    DependencySupervisor.Instance.RefreshKaggleBridgeState(gwP, localAllUp, out wakeReq, out handoverTrig);
                });
            };

            System.Windows.Forms.Timer kaggleSyncTimer = new System.Windows.Forms.Timer { Interval = 30000 };
            kaggleSyncTimer.Tick += (s, e) => {
                int gwP = GetConfiguredLocalGatewayPort();
                int relP = GetConfiguredRelayPort();
                ThreadPool.QueueUserWorkItem(delegate {
                    bool gwUp = IsLocalTcpPortOpen(gwP, 120);
                    bool relUp = EmbeddedRelayServer.Instance.IsRunning || IsLocalTcpPortOpen(relP, 120);
                    bool tunUp = false;
                    try { tunUp = Process.GetProcessesByName("cloudflared").Length > 0; } catch { }
                    bool wakeReq, handoverTrig;
                    if (DependencySupervisor.Instance.RefreshKaggleBridgeState(gwP, gwUp && relUp && tunUp, out wakeReq, out handoverTrig))
                    {
                        if (handoverTrig)
                            ShowToast("Kaggle 3m Handover", "Local AI/Offload paused; :8088/:7700/Tunnel remain UP.", "info");
                        if (wakeReq)
                        {
                            ShowToast("Web Wake Request", "desk.jdroid-x.com requested Kaggle wake — opening Kaggle Draft Session.", "info");
                            DependencySupervisor.Instance.OpenKaggleSessionPage();
                        }
                    }
                });
            };
            kaggleSyncTimer.Start();

            trayMenu.Items.Add(serverActivityMenu);
            trayMenu.Items.Add("⚖️ License & Disclaimer", null, (s, e) => {
                ShowLicenseAndDisclaimerDialog();
            });

            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add("Exit Application", null, (s, e) => {
                CleanShutdown();
            });

            Icon appIcon = null;
            try
            {
                appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch
            {
                try
                {
                    string icoPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", "app.ico");
                    if (File.Exists(icoPath)) appIcon = new Icon(icoPath);
                }
                catch { }
            }
            if (appIcon == null) appIcon = SystemIcons.Application;

            trayIcon = new NotifyIcon {
                Text = "jDroid-X-Desk Remote Workstation",
                Icon = appIcon,
                ContextMenuStrip = trayMenu,
                Visible = !MainForm.IsHeadlessMode
            };
            if (!MainForm.IsHeadlessMode)
            {
                InstallationManager.EnsureTrayIconPromoted();
                ThreadPool.QueueUserWorkItem(delegate {
                    try
                    {
                        Thread.Sleep(1500);
                        if (InstallationManager.EnsureTrayIconPromoted())
                        {
                            DispatchToUi(() => {
                                try
                                {
                                    if (trayIcon != null && !MainForm.IsHeadlessMode)
                                    {
                                        trayIcon.Visible = false;
                                        trayIcon.Visible = true;
                                    }
                                }
                                catch { }
                            });
                        }
                    }
                    catch { }
                });
            }

            Action restoreAction = () => {
                // When an active viewer session is running on Full Desk viewportCanvas, restore Full Desk directly
                if (this.isSessionActive && (miniDeskForm == null || miniDeskForm.IsDisposed || !miniDeskForm.Visible))
                {
                    ShowFullConsole();
                    return;
                }
                if (miniDeskForm != null && !miniDeskForm.IsDisposed)
                {
                    miniDeskForm.RestoreFromTray();
                }
                else if (this.Visible && this.WindowState != FormWindowState.Minimized)
                {
                    this.WindowState = FormWindowState.Normal;
                    this.BringToFront();
                }
                else
                {
                    string modePref = (db != null && db.Settings != null && db.Settings.general != null) ? db.Settings.general.startupMode : "mini";
                    if (modePref == "desk") ShowFullConsole();
                    else ShowMiniDesk();
                }
            };

            trayIcon.DoubleClick += (s, e) => restoreAction();
            trayIcon.Click += (s, e) => {
                // If left clicked, restore window immediately
                var me = e as MouseEventArgs;
                if (me == null || me.Button == MouseButtons.Left)
                {
                    restoreAction();
                }
            };
        }

        public void ShowTrayNotification(string title, string message, ToolTipIcon icon = ToolTipIcon.Info)
        {
            try
            {
                if (trayIcon != null)
                {
                    trayIcon.ShowBalloonTip(2500, title, message, icon);
                }
            }
            catch { }
        }

        private void ShowToast(string message)
        {
            ShowToast("jDroid-X-Desk", message, "info");
        }

        private void ShowToast(string title, string message, string type = "info")
        {
            try
            {
                if (this.IsHandleCreated && this.InvokeRequired)
                {
                    this.BeginInvoke((Action)(() => ModernNotificationToast.ShowToast(title, message, type)));
                    return;
                }
            }
            catch { }
            ModernNotificationToast.ShowToast(title, message, type);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing && !AutoUpdateManager.IsUpdatingRestart)
            {
                e.Cancel = true;
                this.Hide();
                trayIcon.ShowBalloonTip(1500, "jDroid-X-Desk", "Minimized to system tray.", ToolTipIcon.Info);
            }
            else
            {
                if (isSessionActive && !string.IsNullOrEmpty(activeReceiverTargetId))
                {
                    SendRemoteDisconnectSignal(activeReceiverTargetId, "Application closed by user.");
                }
                if (currentHostDesktop != null && !string.IsNullOrEmpty(currentHostDesktop.RemoteId))
                {
                    SendRemoteDisconnectSignal(currentHostDesktop.RemoteId, "Host application closed.");
                }
                StopHostDaemon();
                StopScreenStreamer();
                StopFrameReceiver();
                StopLocalPythonRelay();
                EmbeddedRelayServer.Instance.Stop();
                LanDiscoveryEngine.Instance.Stop();
                try { CloudflareTunnelEngine.StopTunnel(); } catch { }
                try { if (db != null) db.FlushIfDirty(); } catch { }
                base.OnFormClosing(e);
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (currentConnectionState == SessionConnectionState.Connected && activeViewKey == "Console" && viewportCanvas != null && viewportCanvas.Visible && (txtTargetId == null || !txtTargetId.Focused))
            {
                if (DispatchRemoteKey(keyData))
                    return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            CheckClipboardForColabUrl();
        }

        private void CheckClipboardForColabUrl()
        {
            try
            {
                if (!isColabConnected && Clipboard.ContainsText())
                {
                    string clip = Clipboard.GetText().Trim();
                    if (clip.Contains(".trycloudflare.com"))
                    {
                        int startIdx = clip.IndexOf("https://");
                        if (startIdx < 0) startIdx = clip.IndexOf("http://");
                        if (startIdx >= 0)
                        {
                            int endIdx = clip.IndexOfAny(new char[] { ' ', '\r', '\n', '\t' }, startIdx);
                            clip = endIdx > startIdx ? clip.Substring(startIdx, endIdx - startIdx) : clip.Substring(startIdx);
                        }
                        clip = clip.TrimEnd('/');
                        if (db != null && db.Settings != null && db.Settings.connection != null)
                        {
                            if (db.Settings.connection.relayServer != clip)
                            {
                                db.Settings.connection.relayServer = clip;
                                db.Save();
                                try {
                                    File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "colab_tunnel.txt"), clip);
                                } catch { }
                                cachedWinningRelayUrl = clip;
                                lastWinningCheckTime = DateTime.MinValue;
                                ShowToast("Auto-detected active Colab Tunnel from clipboard: " + clip);
                                ThreadPool.QueueUserWorkItem(delegate { PingColabServer(); });
                                if (activeViewKey == "Console") BuildWelcomeCardsContent();
                            }
                        }
                    }
                }
            }
            catch { }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x02000000; // WS_EX_COMPOSITED (Turn on offscreen compositing for all child controls)
                return cp;
            }
        }

        public static void SetDoubleBuffered(Control c)
        {
            if (c == null) return;
            try
            {
                PropertyInfo pi = typeof(Control).GetProperty("DoubleBuffered", BindingFlags.NonPublic | BindingFlags.Instance);
                if (pi != null) pi.SetValue(c, true, null);
            }
            catch { }
            foreach (Control child in c.Controls)
            {
                SetDoubleBuffered(child);
            }
        }
    }
}
