using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Diagnostics;
using System.Threading;
using System.Collections.Generic;
using System.Web.Script.Serialization;

namespace JDroidXDesk.Native
{
    public class DependencyHealthReport
    {
        public bool GatewayPort7700Active { get; set; }
        public bool LocalRelay8088Active { get; set; }
        public bool LanDiscovery8089Active { get; set; }
        public bool CloudflareTunnelActive { get; set; }
        public bool CloudflareEdgeResponding { get; set; }
        public bool NodeJsInstalled { get; set; }
        public string NodeJsPath { get; set; }
        public string ActiveRelayUrl { get; set; }
        public List<string> BrokenIntegrations { get; set; }
        public bool AllHealthy { get { return BrokenIntegrations == null || BrokenIntegrations.Count == 0; } }
        public DateTime Timestamp { get; set; }

        public DependencyHealthReport()
        {
            BrokenIntegrations = new List<string>();
            Timestamp = DateTime.Now;
        }
    }

    /// <summary>
    /// Autonomous Enterprise Dependency, Port Validation & Self-Healing Engine (OOPS MVC Service)
    /// Continuously audits Port 7700 (Cloud Gateway), Port 8088 (Local Relay), Port 8089 (Discovery),
    /// Cloudflare edge tunnel, and external runtime dependencies.
    /// Provides 0-latency auto-start and non-intrusive operator alerts.
    /// </summary>
    public class DependencySupervisor
    {
        private static DependencySupervisor _instance;
        private static readonly object _lock = new object();

        public static DependencySupervisor Instance
        {
            get
            {
                if (_instance == null)
                {
                    lock (_lock)
                    {
                        if (_instance == null) _instance = new DependencySupervisor();
                    }
                }
                return _instance;
            }
        }

        public const int GATEWAY_PORT = 7700;
        public const int LOCAL_RELAY_PORT = 8088;
        public const int LAN_DISCOVERY_PORT = 8089;
        public const string CLOUDFLARE_CUSTOM_DOMAIN = "https://desk.jdroid-x.com";

        public DependencyHealthReport LastReport { get; private set; }
        public bool IsMonitoring { get; private set; }
        public bool AutoStartEnabled { get; set; }

        public event Action<DependencyHealthReport> OnHealthEvaluated;
        public event Action<string> OnIntegrationBroken;
        public event Action<string> OnSelfHealed;

        private Timer _monitorTimer;
        private bool _isEvaluating;
        private static readonly object _serviceLaunchLock = new object();

        private DependencySupervisor()
        {
            AutoStartEnabled = true;
            LastReport = new DependencyHealthReport();
        }

        public void Start(int intervalMs = 6000)
        {
            if (IsMonitoring) return;
            IsMonitoring = true;
            _monitorTimer = new Timer(state => EvaluateHealthAsync(), null, 500, intervalMs);
        }

        public void Stop()
        {
            IsMonitoring = false;
            if (_monitorTimer != null)
            {
                _monitorTimer.Dispose();
                _monitorTimer = null;
            }
        }

        public void EvaluateHealthAsync(Action<DependencyHealthReport> onDone = null)
        {
            if (_isEvaluating) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                _isEvaluating = true;
                try
                {
                    DependencyHealthReport report = RunHealthAudit();
                    LastReport = report;

                    if (onDone != null) onDone(report);
                    if (OnHealthEvaluated != null) OnHealthEvaluated(report);

                    // Self-healing check: if Port 7700 is down and autostart enabled, trigger recovery
                    if (!report.GatewayPort7700Active && AutoStartEnabled)
                    {
                        if (OnIntegrationBroken != null)
                        {
                            OnIntegrationBroken("Port 7700 (Central Ingress Gateway) is inactive. Initiating automated recovery...");
                        }
                        AutostartGateway();
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine("[SUPERVISOR ERROR] Health audit failed: " + ex.Message);
                }
                finally
                {
                    _isEvaluating = false;
                }
            });
        }

        private void ResolveConnectionPorts(out int gatewayPort, out int localRelayPort, out string customDomain)
        {
            string tunnelId;
            ResolveConnectionPorts(out gatewayPort, out localRelayPort, out customDomain, out tunnelId);
        }

        private void ResolveConnectionPorts(out int gatewayPort, out int localRelayPort, out string customDomain, out string tunnelId)
        {
            gatewayPort = GATEWAY_PORT;
            localRelayPort = LOCAL_RELAY_PORT;
            customDomain = CLOUDFLARE_CUSTOM_DOMAIN;
            tunnelId = "ad79a58a-f017-49a0-a560-7f654565a482";

            try
            {
                string userDir = InstallationManager.GetUserDataDirectory();
                string dbPath = Path.Combine(userDir, "database.json");
                if (!File.Exists(dbPath))
                {
                    dbPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "database.json");
                }
                if (File.Exists(dbPath))
                {
                    string txt = File.ReadAllText(dbPath);
                    var dict = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(txt);
                    if (dict != null && dict.ContainsKey("settings") && dict["settings"] is Dictionary<string, object>)
                    {
                        var s = dict["settings"] as Dictionary<string, object>;
                        if (s.ContainsKey("connection") && s["connection"] is Dictionary<string, object>)
                        {
                            var c = s["connection"] as Dictionary<string, object>;
                            if (c.ContainsKey("localPort") && c["localPort"] != null)
                            {
                                int gp;
                                if (int.TryParse(c["localPort"].ToString(), out gp) && gp > 0) gatewayPort = gp;
                            }
                            if (c.ContainsKey("relayPort") && c["relayPort"] != null)
                            {
                                int p;
                                if (int.TryParse(c["relayPort"].ToString(), out p) && p > 0) localRelayPort = p;
                            }
                            if (c.ContainsKey("customDomain") && c["customDomain"] != null && !string.IsNullOrEmpty(c["customDomain"].ToString()))
                            {
                                customDomain = c["customDomain"].ToString();
                            }
                            if (c.ContainsKey("tunnelId") && c["tunnelId"] != null && !string.IsNullOrEmpty(c["tunnelId"].ToString()))
                            {
                                tunnelId = c["tunnelId"].ToString().Trim();
                            }
                        }
                    }
                }
            }
            catch { }
        }

        public DependencyHealthReport RunHealthAudit()
        {
            DependencyHealthReport r = new DependencyHealthReport();

            int gatewayPort;
            int localRelayPort;
            string customDomain;
            ResolveConnectionPorts(out gatewayPort, out localRelayPort, out customDomain);

            // 1. Audit Ingress Port 7700 (Node.js Gateway)
            r.GatewayPort7700Active = ProbeTcpPort("127.0.0.1", gatewayPort, 600);

            // 2. Audit Local Embedded Relay Port
            r.LocalRelay8088Active = ProbeTcpPort("127.0.0.1", localRelayPort, 500);

            // 3. Audit LAN Discovery Port 8089 (UDP)
            r.LanDiscovery8089Active = LanDiscoveryEngine.Instance != null && LanDiscoveryEngine.Instance.IsRunning;

            // 4. Audit Cloudflare Tunnel Daemon & Edge Ping (sync external state into CloudflareTunnelEngine)
            r.CloudflareTunnelActive = IsProcessRunning("cloudflared");
            r.CloudflareEdgeResponding = ProbeHttpEndpoint(customDomain.TrimEnd('/') + "/ping", 1500);
            CloudflareTunnelEngine.SyncExternalTunnelState(r.CloudflareTunnelActive, r.CloudflareEdgeResponding, customDomain);

            // 5. Audit Node.js Runtime Availability
            string nodePath;
            r.NodeJsInstalled = TryFindNodeExecutable(out nodePath);
            r.NodeJsPath = nodePath;

            // Compile Broken Integrations Ledger
            if (!r.GatewayPort7700Active)
            {
                r.BrokenIntegrations.Add(string.Format("Cloud Ingress Gateway on Port {0} is inactive.", gatewayPort));
            }
            if (!r.CloudflareTunnelActive && !r.CloudflareEdgeResponding)
            {
                r.BrokenIntegrations.Add("Cloudflare Tunnel is disconnected (Risk of Error 1033).");
            }
            if (!r.LocalRelay8088Active)
            {
                r.BrokenIntegrations.Add(string.Format("Local Embedded Relay on Port {0} is offline.", localRelayPort));
            }
            if (!r.NodeJsInstalled)
            {
                r.BrokenIntegrations.Add("Node.js runtime not found on system PATH.");
            }

            return r;
        }

        /// <summary>
        /// Single SSOT resolver for local Gateway assets (run-services.ps1, server.js, cloudflared.exe, colab_relay_server.py).
        /// Priority: (1) JDROID_GATEWAY_DIR / JDROID_DESKBRIDGE_DIR env override, (2) exeDir\gateway\..., (3) legacy exeDir\DeskBridge\..., (4) legacy exeDir\....
        /// </summary>
        public string ResolveGatewayFile(params string[] relativeParts)
        {
            if (relativeParts == null || relativeParts.Length == 0) return null;
            string relPath = Path.Combine(relativeParts);
            bool needsNodeModules = relPath.EndsWith("server.js", StringComparison.OrdinalIgnoreCase) ||
                                    relPath.EndsWith("run-services.ps1", StringComparison.OrdinalIgnoreCase);

            // 1. Explicit env override
            string envGateway = Environment.GetEnvironmentVariable("JDROID_GATEWAY_DIR");
            if (string.IsNullOrWhiteSpace(envGateway)) envGateway = Environment.GetEnvironmentVariable("JDROID_DESKBRIDGE_DIR");
            if (!string.IsNullOrWhiteSpace(envGateway))
            {
                string envCandidate = Path.Combine(envGateway.Trim(), relPath);
                if (File.Exists(envCandidate)) return envCandidate;
            }

            string baseDir = AppDomain.CurrentDomain.BaseDirectory;

            // 2. Canonical segregated gateway\ folder (and legacy DeskBridge\ fallback)
            foreach (string folder in new[] { "gateway", "DeskBridge" })
            {
                string segregated = Path.Combine(baseDir, folder, relPath);
                if (File.Exists(segregated))
                {
                    if (!needsNodeModules ||
                        Directory.Exists(Path.Combine(baseDir, "node_modules")) ||
                        Directory.Exists(Path.Combine(baseDir, folder, "node_modules")))
                    {
                        return segregated;
                    }
                }
            }

            // 3. Legacy root layout (only if node_modules exists when launching Node Gateway)
            string legacy = Path.Combine(baseDir, relPath);
            if (File.Exists(legacy))
            {
                if (!needsNodeModules || Directory.Exists(Path.Combine(baseDir, "node_modules")))
                {
                    return legacy;
                }
            }

            return null;
        }

        public string ResolveDeskBridgeFile(params string[] relativeParts)
        {
            return ResolveGatewayFile(relativeParts);
        }

        public string ResolveRunServicesScript()
        {
            return ResolveDeskBridgeFile("scripts", "run-services.ps1");
        }

        public bool EnsureHostServicesOnce(int waitTimeoutMs = 6500)
        {
            Mutex svcMutex = null;
            bool acquired = false;
            try
            {
                int gatewayPort;
                int localRelayPort;
                string customDomain;
                string tunnelId;
                ResolveConnectionPorts(out gatewayPort, out localRelayPort, out customDomain, out tunnelId);

                bool nodeUp = ProbeTcpPort("127.0.0.1", gatewayPort, 250);
                bool cfUp = IsProcessRunning("cloudflared");
                if (nodeUp && cfUp) return true;

                bool createdNew;
                svcMutex = new Mutex(false, @"Global\jDroid-X-Desk-ServiceLauncher-Mutex-2026", out createdNew);
                try
                {
                    acquired = svcMutex.WaitOne(150);
                }
                catch (AbandonedMutexException)
                {
                    acquired = true;
                }

                if (!acquired)
                {
                    // Another launcher instance holds the lock; wait briefly for gateway port instead of double-spawning
                    int steps = Math.Max(1, waitTimeoutMs / 400);
                    for (int i = 0; i < steps; i++)
                    {
                        Thread.Sleep(400);
                        if (ProbeTcpPort("127.0.0.1", gatewayPort, 300)) return true;
                    }
                    return ProbeTcpPort("127.0.0.1", gatewayPort, 300);
                }

                lock (_serviceLaunchLock)
                {
                    nodeUp = ProbeTcpPort("127.0.0.1", gatewayPort, 250);
                    cfUp = IsProcessRunning("cloudflared");
                    if (nodeUp && cfUp) return true;

                    string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                    string runServicesPs1 = ResolveRunServicesScript();

                    // Keep cross-process mutex held while run-services.ps1 runs (-MutexHeld) to eliminate spawn race window
                    if (!string.IsNullOrEmpty(runServicesPs1) && File.Exists(runServicesPs1))
                    {
                        string psWorkDir = Path.GetDirectoryName(Path.GetDirectoryName(runServicesPs1)) ?? baseDir;
                        string psDirName = Path.GetFileName(psWorkDir);
                        if (string.Equals(psDirName, "gateway", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(psDirName, "DeskBridge", StringComparison.OrdinalIgnoreCase))
                        {
                            DirectoryInfo parent = Directory.GetParent(psWorkDir);
                            if (parent != null) psWorkDir = parent.FullName;
                        }
                        ProcessStartInfo psiSup = new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + runServicesPs1 + "\" -Silent -MutexHeld")
                        {
                            WorkingDirectory = psWorkDir,
                            WindowStyle = ProcessWindowStyle.Hidden,
                            CreateNoWindow = true,
                            UseShellExecute = false
                        };
                        Process p = Process.Start(psiSup);
                        if (p != null)
                        {
                            p.WaitForExit(Math.Max(1500, waitTimeoutMs));
                        }
                        if (ProbeTcpPort("127.0.0.1", gatewayPort, 400))
                        {
                            if (OnSelfHealed != null)
                            {
                                OnSelfHealed(string.Format("🟢 Ingress Port {0} & Tunnel verified via single-flight supervisor.", gatewayPort));
                            }
                            return true;
                        }
                        return ProbeTcpPort("127.0.0.1", gatewayPort, 400);
                    }

                    // Fallback direct node/cloudflared start when scripts/run-services.ps1 is absent
                    if (!nodeUp)
                    {
                        string nodeExe;
                        string serverJs = ResolveDeskBridgeFile("server.js");
                        if (!string.IsNullOrEmpty(serverJs) && File.Exists(serverJs) && TryFindNodeExecutable(out nodeExe))
                        {
                            string srvWorkDir = Path.GetDirectoryName(serverJs) ?? baseDir;
                            string srvDirName = Path.GetFileName(srvWorkDir);
                            if (string.Equals(srvDirName, "gateway", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(srvDirName, "DeskBridge", StringComparison.OrdinalIgnoreCase))
                            {
                                DirectoryInfo parent = Directory.GetParent(srvWorkDir);
                                if (parent != null) srvWorkDir = parent.FullName;
                            }
                            ProcessStartInfo psi = new ProcessStartInfo
                            {
                                FileName = nodeExe,
                                Arguments = string.Format("\"{0}\"", serverJs),
                                WorkingDirectory = srvWorkDir,
                                CreateNoWindow = true,
                                UseShellExecute = false
                            };
                            Process.Start(psi);
                        }
                    }

                    if (!cfUp)
                    {
                        string cfBin = ResolveDeskBridgeFile("cloudflared.exe") ?? "cloudflared.exe";
                        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                        string configPath = Path.Combine(userProfile, ".cloudflared", "config.yml");
                        if (File.Exists(cfBin) || File.Exists(configPath))
                        {
                            string tunnelArgs = File.Exists(configPath)
                                ? string.Format("--config \"{0}\" tunnel run {1}", configPath, tunnelId)
                                : string.Format("tunnel --protocol http2 --url http://127.0.0.1:{0}", gatewayPort);
                            ProcessStartInfo psiCf = new ProcessStartInfo
                            {
                                FileName = cfBin,
                                Arguments = tunnelArgs,
                                WorkingDirectory = baseDir,
                                WindowStyle = ProcessWindowStyle.Hidden,
                                CreateNoWindow = true,
                                UseShellExecute = false
                            };
                            try { Process.Start(psiCf); } catch { }
                        }
                    }

                    if (waitTimeoutMs > 0)
                    {
                        int steps = Math.Max(1, waitTimeoutMs / 500);
                        for (int i = 0; i < steps; i++)
                        {
                            Thread.Sleep(500);
                            if (ProbeTcpPort("127.0.0.1", gatewayPort, 400)) return true;
                        }
                    }
                    return ProbeTcpPort("127.0.0.1", gatewayPort, 500);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[SUPERVISOR RECOVERY ERROR] " + ex.Message);
                return false;
            }
            finally
            {
                if (acquired && svcMutex != null)
                {
                    try { svcMutex.ReleaseMutex(); } catch { }
                }
                if (svcMutex != null)
                {
                    try { svcMutex.Dispose(); } catch { }
                }
            }
        }

        public bool AutostartGateway()
        {
            return EnsureHostServicesOnce(3500);
        }

        public static bool ProbeTcpPort(string host, int port, int timeoutMs = 600)
        {
            try
            {
                using (TcpClient client = new TcpClient())
                {
                    IAsyncResult ar = client.BeginConnect(host, port, null, null);
                    bool success = ar.AsyncWaitHandle.WaitOne(timeoutMs);
                    if (!success) return false;
                    client.EndConnect(ar);
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool ProbeHttpEndpoint(string url, int timeoutMs = 1200)
        {
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "GET";
                req.Timeout = timeoutMs;
                req.ReadWriteTimeout = timeoutMs;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    return resp.StatusCode == HttpStatusCode.OK;
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool IsProcessRunning(string processName)
        {
            try
            {
                Process[] procs = Process.GetProcessesByName(processName);
                return procs != null && procs.Length > 0;
            }
            catch
            {
                return false;
            }
        }

        public static bool TryFindNodeExecutable(out string foundPath)
        {
            foundPath = null;
            try
            {
                string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
                string[] paths = pathEnv.Split(';');
                foreach (string p in paths)
                {
                    if (string.IsNullOrEmpty(p)) continue;
                    string cand = Path.Combine(p.Trim(), "node.exe");
                    if (File.Exists(cand))
                    {
                        foundPath = cand;
                        return true;
                    }
                }

                // Check common standard installation locations
                string[] standardPaths = new string[]
                {
                    @"C:\jDroid-X-AI-Tools\NodeJS\node.exe",
                    @"C:\Program Files\nodejs\node.exe",
                    @"C:\Program Files (x86)\nodejs\node.exe",
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\nodejs\node.exe")
                };

                foreach (string sp in standardPaths)
                {
                    if (File.Exists(sp))
                    {
                        foundPath = sp;
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        // =========================================================================
        // KAGGLE SERVICE (DESKBRIDGE) LIFECYCLE & 3-MINUTE OVERLAP HANDOVER
        // =========================================================================
        public const string KaggleNotebookUrl = "https://www.kaggle.com/code/jdroidx/jdroid-x-deskbridgenb/edit";
        public const int OverlapHandoverSeconds = 180;

        private readonly object _kaggleLock = new object();
        private DateTime? _overlapStartUtc = null;
        private DateTime _lastWakeLaunchUtc = DateTime.MinValue;
        private string _cachedEdgeMode = "SLEEP";
        private bool _cachedKaggleActive = false;
        private bool _cachedLocalAiPaused = false;
        private int _cachedActiveNodes = 0;
        private bool _cachedAuthConfigured = false;
        public string CachedEdgeMode { get { return _cachedEdgeMode; } }
        public bool CachedKaggleActive { get { return _cachedKaggleActive; } }
        public bool CachedLocalAiPaused { get { return _cachedLocalAiPaused; } }
        public int CachedActiveNodes { get { return _cachedActiveNodes; } }
        public bool CachedAuthConfigured { get { return _cachedAuthConfigured; } }

        private static string HttpJsonRequest(string url, string method, string jsonBody, int timeoutMs = 1500)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = method;
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.ContentType = "application/json";
            req.UserAgent = "jDroid-X-Desk-Tray/1.0";
            if (!string.IsNullOrEmpty(jsonBody))
            {
                byte[] bytes = System.Text.Encoding.UTF8.GetBytes(jsonBody);
                req.ContentLength = bytes.Length;
                using (Stream reqStream = req.GetRequestStream())
                {
                    reqStream.Write(bytes, 0, bytes.Length);
                }
            }
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader reader = new StreamReader(resp.GetResponseStream()))
            {
                return reader.ReadToEnd();
            }
        }

        public bool PostBridgeAction(int gwPort, string routePath, string jsonBody)
        {
            try
            {
                string url = "http://127.0.0.1:" + gwPort + routePath;
                HttpJsonRequest(url, "POST", jsonBody, 2500);
                return true;
            }
            catch { return false; }
        }

        public bool RefreshKaggleBridgeState(int gwPort, bool localAllUp, out bool wakeRequestedTrigger, out bool handoverTriggered)
        {
            wakeRequestedTrigger = false;
            handoverTriggered = false;
            try
            {
                string raw = HttpJsonRequest("http://127.0.0.1:" + gwPort + "/api/bridge/status", "GET", null, 1500);
                JavaScriptSerializer js = new JavaScriptSerializer();
                var root = js.Deserialize<Dictionary<string, object>>(raw);
                if (root == null) return false;

                string edgeMode = "SLEEP";
                int activeNodes = 0;
                if (root.ContainsKey("edge") && root["edge"] is Dictionary<string, object>)
                {
                    var edge = (Dictionary<string, object>)root["edge"];
                    if (edge.ContainsKey("mode") && edge["mode"] != null) edgeMode = edge["mode"].ToString();
                    if (edge.ContainsKey("activeNodes") && edge["activeNodes"] != null)
                        int.TryParse(edge["activeNodes"].ToString(), out activeNodes);
                }

                bool localAiPaused = false;
                if (root.ContainsKey("localAiOffload") && root["localAiOffload"] is Dictionary<string, object>)
                {
                    var ai = (Dictionary<string, object>)root["localAiOffload"];
                    if (ai.ContainsKey("paused") && ai["paused"] != null)
                        bool.TryParse(ai["paused"].ToString(), out localAiPaused);
                }

                bool authConfigured = false;
                if (root.ContainsKey("authConfigured") && root["authConfigured"] != null)
                    bool.TryParse(root["authConfigured"].ToString(), out authConfigured);

                bool kaggleActive = string.Equals(edgeMode, "ACTIVE", StringComparison.OrdinalIgnoreCase);

                lock (_kaggleLock)
                {
                    _cachedEdgeMode = edgeMode;
                    _cachedKaggleActive = kaggleActive;
                    _cachedActiveNodes = activeNodes;
                    _cachedLocalAiPaused = localAiPaused;
                    _cachedAuthConfigured = authConfigured;

                    // 3-Minute Overlap Handover: pause ONLY redundant local AI/offload, keep :8088/:7700/cloudflared UP
                    if (localAllUp && kaggleActive)
                    {
                        if (_overlapStartUtc == null) _overlapStartUtc = DateTime.UtcNow;
                        else if (!localAiPaused && (DateTime.UtcNow - _overlapStartUtc.Value).TotalSeconds >= OverlapHandoverSeconds)
                        {
                            if (PostBridgeAction(gwPort, "/api/bridge/local-ai-pause", "{\"paused\":true,\"reason\":\"kaggle_3min_handover\"}"))
                            {
                                _cachedLocalAiPaused = true;
                                handoverTriggered = true;
                            }
                        }
                    }
                    else
                    {
                        _overlapStartUtc = null;
                        if (localAiPaused && !kaggleActive)
                        {
                            if (PostBridgeAction(gwPort, "/api/bridge/local-ai-pause", "{\"paused\":false,\"reason\":\"kaggle_inactive\"}"))
                            {
                                _cachedLocalAiPaused = false;
                            }
                        }
                    }

                    // Tray-assisted wake when desk.jdroid-x.com sets WAKING_REQUESTED (single-flight 180s cooldown)
                    if (string.Equals(edgeMode, "WAKING_REQUESTED", StringComparison.OrdinalIgnoreCase)
                        && (DateTime.UtcNow - _lastWakeLaunchUtc).TotalSeconds >= OverlapHandoverSeconds)
                    {
                        _lastWakeLaunchUtc = DateTime.UtcNow;
                        wakeRequestedTrigger = true;
                    }
                }
                return true;
            }
            catch { return false; }
        }

        public void StopHostServices(int stopPort)
        {
            try
            {
                Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -Command \"Get-NetTCPConnection -LocalPort " + stopPort + " -ErrorAction SilentlyContinue | Select-Object -ExpandProperty OwningProcess -Unique | ForEach-Object { Stop-Process -Id $_ -Force -ErrorAction SilentlyContinue }; Stop-Process -Name cloudflared -Force -ErrorAction SilentlyContinue\"")
                {
                    WindowStyle = ProcessWindowStyle.Hidden,
                    CreateNoWindow = true,
                    UseShellExecute = false
                });
            }
            catch { }
        }

        public void OpenLocalWebUrlWhenReady(string url, int gatewayPort = 7700, int waitMs = 6500)
        {
            if (string.IsNullOrWhiteSpace(url)) return;
            if (ProbeTcpPort("127.0.0.1", gatewayPort, 150))
            {
                try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
                return;
            }
            ThreadPool.QueueUserWorkItem(delegate {
                EnsureHostServicesOnce(waitMs);
                int elapsed = 0;
                while (elapsed < waitMs && !ProbeTcpPort("127.0.0.1", gatewayPort, 250))
                {
                    Thread.Sleep(250);
                    elapsed += 250;
                }
                try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
            });
        }

        public void OpenKaggleSessionPage()
        {
            try { Process.Start(new ProcessStartInfo(KaggleNotebookUrl) { UseShellExecute = true }); } catch { }
        }

        public bool StartKaggleService(int gwPort)
        {
            bool ok = PostBridgeAction(gwPort, "/api/bridge/wake", "{\"deskId\":\"tray-manual\",\"source\":\"tray_start\"}");
            lock (_kaggleLock) { _lastWakeLaunchUtc = DateTime.UtcNow; }
            OpenKaggleSessionPage();
            return ok;
        }

        public bool StopKaggleService(int gwPort)
        {
            bool ok = PostBridgeAction(gwPort, "/api/bridge/sleep", "{\"deskId\":\"kaggle-worker\",\"force\":true}");
            PostBridgeAction(gwPort, "/api/bridge/local-ai-pause", "{\"paused\":false,\"reason\":\"kaggle_stopped\"}");
            lock (_kaggleLock)
            {
                _overlapStartUtc = null;
                _cachedEdgeMode = "SLEEP";
                _cachedKaggleActive = false;
                _cachedLocalAiPaused = false;
            }
            OpenKaggleSessionPage();
            return ok;
        }
    }
}
