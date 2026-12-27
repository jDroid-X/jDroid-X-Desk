using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Threading;
using System.Web.Script.Serialization;

namespace JDroidXDesk.Native
{
    /// <summary>
    /// OOPS MVC Network Controller responsible for relay candidate URL resolution,
    /// winning relay caching, and failed-relay cooldown tracking (zero WinForms UI dependency).
    /// </summary>
    public class RelaySessionController
    {
        private readonly Dictionary<string, DateTime> _failedRelayCooldown = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private readonly object _cooldownLock = new object();
        private readonly DateTime _bootUtc = DateTime.UtcNow;
        private volatile string _cachedWinningRelayUrl = null;
        public int BootGraceSeconds { get; set; }
        public int DefaultCooldownSeconds { get; set; }
        public string ConfiguredDomain { get; set; }

        public RelaySessionController()
        {
            BootGraceSeconds = 20;
            DefaultCooldownSeconds = 30;
            ConfiguredDomain = "https://desk.jdroid-x.com";
        }

        public string CachedWinningRelayUrl
        {
            get { return _cachedWinningRelayUrl; }
            set { _cachedWinningRelayUrl = value; }
        }

        public bool IsRelayInCooldown(string url)
        {
            if (string.IsNullOrEmpty(url)) return false;
            lock (_cooldownLock)
            {
                DateTime until;
                if (_failedRelayCooldown.TryGetValue(url, out until))
                {
                    if (DateTime.UtcNow < until) return true;
                    _failedRelayCooldown.Remove(url);
                }
                return false;
            }
        }

        public void MarkRelayFailed(string url, int cooldownSec = -1)
        {
            if (string.IsNullOrEmpty(url)) return;
            if (!string.IsNullOrEmpty(_cachedWinningRelayUrl) && string.Equals(_cachedWinningRelayUrl.TrimEnd('/'), url.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
            {
                _cachedWinningRelayUrl = null;
            }
            int effectiveCooldown = cooldownSec > 0 ? cooldownSec : (DefaultCooldownSeconds > 0 ? DefaultCooldownSeconds : 30);
            string domain = !string.IsNullOrEmpty(ConfiguredDomain) ? ConfiguredDomain.TrimEnd('/') : "https://desk.jdroid-x.com";
            // Cold-boot grace for Master named tunnel while cloudflared connects
            if ((DateTime.UtcNow - _bootUtc).TotalSeconds < BootGraceSeconds &&
                url.StartsWith(domain, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            lock (_cooldownLock)
            {
                _failedRelayCooldown[url] = DateTime.UtcNow.AddSeconds(effectiveCooldown);
            }
        }

        public void ClearRelayCooldown(string url)
        {
            if (string.IsNullOrEmpty(url)) return;
            lock (_cooldownLock)
            {
                _failedRelayCooldown.Remove(url);
            }
        }

        public List<string> GetRelayCandidateUrls(string targetId, ConnectionSettings connSettings)
        {
            List<string> candidateUrls = new List<string>();

            // 0a. Direct IP or Endpoint entered by user (e.g. 192.168.1.15 or 192.168.1.15:8088)
            if (!string.IsNullOrEmpty(targetId))
            {
                string raw = targetId.Trim();
                if (raw.Contains(".") && !raw.Contains(" "))
                {
                    string ep = raw;
                    if (!ep.StartsWith("http://") && !ep.StartsWith("https://")) ep = "http://" + ep;
                    int colonIdx = ep.LastIndexOf(':');
                    if (colonIdx <= 5) ep += ":8088";
                    ep = ep.TrimEnd('/');
                    if (!candidateUrls.Contains(ep)) candidateUrls.Add(ep);
                }
            }

            int localGatewayPort = (connSettings != null && connSettings.localPort > 0) ? connSettings.localPort : 7700;
            int relayPort = (connSettings != null && connSettings.relayPort > 0) ? connSettings.relayPort : 8088;

            // 0b. Zero-Config LAN P2P Auto-Discovery resolution (jDroid-X style via UDP beacon)
            if (!string.IsNullOrEmpty(targetId))
            {
                string lanEp;
                if (LanDiscoveryEngine.Instance.TryGetDeskEndpoint(targetId, out lanEp))
                {
                    if (!candidateUrls.Contains(lanEp)) candidateUrls.Add(lanEp);
                }
                else
                {
                    LanDiscoveryEngine.Instance.BroadcastQuery(targetId);
                    Thread.Sleep(50);
                    if (LanDiscoveryEngine.Instance.TryGetDeskEndpoint(targetId, out lanEp))
                    {
                        if (!candidateUrls.Contains(lanEp)) candidateUrls.Add(lanEp);
                    }
                    else
                    {
                        // 0c. Relay-Assisted LAN Endpoint Lookup (resilient when UDP 8089 broadcast is blocked by router/firewall)
                        try
                        {
                            HttpWebRequest dReq = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + localGatewayPort + "/api/relay/devices");
                            dReq.Method = "GET";
                            dReq.Timeout = 600;
                            dReq.Proxy = null;
                            using (HttpWebResponse dResp = (HttpWebResponse)dReq.GetResponse())
                            using (StreamReader sr = new StreamReader(dResp.GetResponseStream()))
                            {
                                string dJson = sr.ReadToEnd();
                                JavaScriptSerializer ser = new JavaScriptSerializer();
                                Dictionary<string, object> dRoot = ser.Deserialize<Dictionary<string, object>>(dJson);
                                if (dRoot != null && dRoot.ContainsKey("data") && dRoot["data"] is IEnumerable)
                                {
                                    string cleanTarget = targetId.Replace("-", "").Replace(" ", "");
                                    foreach (object item in (IEnumerable)dRoot["data"])
                                    {
                                        Dictionary<string, object> dev = item as Dictionary<string, object>;
                                        if (dev == null) continue;
                                        string dId = dev.ContainsKey("id") ? Convert.ToString(dev["id"]).Replace("-", "").Replace(" ", "") : "";
                                        string dLan = dev.ContainsKey("lanEndpoint") ? Convert.ToString(dev["lanEndpoint"]) : "";
                                        if (dId == cleanTarget && !string.IsNullOrEmpty(dLan) && dLan.StartsWith("http"))
                                        {
                                            if (!candidateUrls.Contains(dLan)) candidateUrls.Add(dLan);
                                            break;
                                        }
                                    }
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            RuntimeLogger.LogWarn("DISCOVERY", "Relay-assisted LAN lookup failed on port " + localGatewayPort + ": " + ex.Message);
                        }
                    }
                }

                string tunEp;
                if (LanDiscoveryEngine.Instance.TryGetDeskEndpoint(targetId + "_tunnel", out tunEp))
                {
                    if (!IsRelayInCooldown(tunEp) && !candidateUrls.Contains(tunEp)) candidateUrls.Add(tunEp);
                }

                // 0d. Cloud Signaling Directory lookup (10s cache) for fresh peer localIp & tunnelUrl
                try
                {
                    string dirBase = (connSettings != null && !string.IsNullOrEmpty(connSettings.customDomain) && connSettings.customDomain.StartsWith("http"))
                        ? connSettings.customDomain.TrimEnd('/')
                        : (!string.IsNullOrEmpty(ConfiguredDomain) ? ConfiguredDomain.TrimEnd('/') : "https://desk.jdroid-x.com");
                    if (!IsRelayInCooldown(dirBase) && !dirBase.Contains("127.0.0.1") && !dirBase.Contains("localhost"))
                    {
                        List<Dictionary<string, object>> dirNodes = GetCachedSignalingDirectory(dirBase);
                        if (dirNodes != null)
                        {
                            string cleanTarget = targetId.Replace("-", "").Replace(" ", "");
                            foreach (var node in dirNodes)
                            {
                                if (node == null || !node.ContainsKey("deskId")) continue;
                                string nid = Convert.ToString(node["deskId"]).Replace("-", "").Replace(" ", "");
                                if (nid == cleanTarget)
                                {
                                    string nLocalIp = node.ContainsKey("localIp") ? Convert.ToString(node["localIp"]) : "";
                                    if (!string.IsNullOrEmpty(nLocalIp) && nLocalIp != "127.0.0.1" && nLocalIp != "0.0.0.0")
                                    {
                                        string nLanUrl = "http://" + nLocalIp + ":" + relayPort;
                                        if (!IsRelayInCooldown(nLanUrl) && !candidateUrls.Contains(nLanUrl)) candidateUrls.Add(nLanUrl);
                                    }
                                    string nTun = node.ContainsKey("tunnelUrl") ? Convert.ToString(node["tunnelUrl"]).TrimEnd('/') : "";
                                    if (!string.IsNullOrEmpty(nTun) && nTun.StartsWith("http") && !IsRelayInCooldown(nTun) && !candidateUrls.Contains(nTun))
                                    {
                                        candidateUrls.Add(nTun);
                                    }
                                    break;
                                }
                            }
                        }
                    }
                }
                catch { }
            }

            // 1. Prioritize verified winning cache for 0ms discovery overhead (remote targets only, never self-registration)
            string winning = _cachedWinningRelayUrl;
            if (!string.IsNullOrEmpty(targetId) && !string.IsNullOrEmpty(winning) && !candidateUrls.Contains(winning))
            {
                candidateUrls.Add(winning);
            }

            bool isExplicitLoopback = !string.IsNullOrEmpty(targetId) && (targetId.Contains("127.0.0.1") || targetId.ToLower().Contains("localhost"));
            bool isSelfRegistration = string.IsNullOrEmpty(targetId);

            // 2. Active Local Cloudflare Tunnel (ONLY for self-registration or explicit loopback; never route remote targets through our own local tunnel)
            if ((isExplicitLoopback || isSelfRegistration) && CloudflareTunnelEngine.IsRunning && !string.IsNullOrEmpty(CloudflareTunnelEngine.ActiveTunnelUrl))
            {
                if (!candidateUrls.Contains(CloudflareTunnelEngine.ActiveTunnelUrl))
                    candidateUrls.Add(CloudflareTunnelEngine.ActiveTunnelUrl);
            }

            // 3. Local tunnel text files (written by Colab or launch scripts)
            try
            {
                string[] tunnelFiles = new string[] { "colab_tunnel.txt", "colab_url.txt", "tunnel.txt" };
                foreach (string tf in tunnelFiles)
                {
                    string p = tf;
                    if (!File.Exists(p)) p = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, tf);
                    if (File.Exists(p))
                    {
                        string line = File.ReadAllText(p).Trim();
                        if (!string.IsNullOrEmpty(line) && line.Contains(".trycloudflare.com"))
                        {
                            if (!line.StartsWith("http")) line = "https://" + line;
                            line = line.TrimEnd('/');
                            if (!candidateUrls.Contains(line)) candidateUrls.Add(line);
                            break;
                        }
                    }
                }
            }
            catch { }

            // 4. Configured relay server & custom domain from settings (any valid HTTP/HTTPS endpoint)
            if (connSettings != null)
            {
                string configuredRelay = connSettings.relayServer;
                if (!string.IsNullOrEmpty(configuredRelay) && configuredRelay.Contains("freemodels.club"))
                {
                    configuredRelay = "https://desk.jdroid-x.com";
                    connSettings.relayServer = configuredRelay;
                }
                if (!string.IsNullOrEmpty(configuredRelay) && configuredRelay.StartsWith("http") && !configuredRelay.Contains("freemodels.club"))
                {
                    configuredRelay = configuredRelay.TrimEnd('/');
                    if (!candidateUrls.Contains(configuredRelay)) candidateUrls.Add(configuredRelay);
                }
                string cd = connSettings.customDomain;
                if (!string.IsNullOrEmpty(cd) && cd.StartsWith("http") && !cd.Contains("freemodels.club"))
                {
                    cd = cd.TrimEnd('/');
                    if (!candidateUrls.Contains(cd)) candidateUrls.Add(cd);
                }
            }

            // 5. Local Central Relay Gateway (port 7700) — only prioritize first for self-registration/loopback;
            // for remote desks, keep after LAN/Tunnel/Cloud so an empty local 7700 stream_bin never traps the viewer.
            string localGatewayUrl = "http://127.0.0.1:" + localGatewayPort;
            if (isSelfRegistration || isExplicitLoopback)
            {
                if (!candidateUrls.Contains(localGatewayUrl)) candidateUrls.Insert(0, localGatewayUrl);
            }

            // 6. Online Cloud Middle Bridge & Cloudflare Ingress (Always-On Outbound Rendezvous)
            string cloudBridge = (connSettings != null && !string.IsNullOrEmpty(connSettings.customDomain) && connSettings.customDomain.StartsWith("http"))
                ? connSettings.customDomain.TrimEnd('/')
                : (!string.IsNullOrEmpty(ConfiguredDomain) ? ConfiguredDomain.TrimEnd('/') : "https://desk.jdroid-x.com");
            if (!candidateUrls.Contains(cloudBridge))
            {
                candidateUrls.Add(cloudBridge);
            }

            // Local EmbeddedRelayServer loopback (8088) is ONLY permitted when targetId is explicitly localhost or self-registration
            string localRelayUrl = "http://127.0.0.1:" + relayPort;
            if (isExplicitLoopback || isSelfRegistration)
            {
                if (!candidateUrls.Contains(localRelayUrl)) candidateUrls.Add(localRelayUrl);
            }
            else
            {
                // Keep local Node gateway (7700) and local relay (8088) as fallbacks for 0ms host rendezvous & reverse-pushed LAN frames
                if (!candidateUrls.Contains(localGatewayUrl)) candidateUrls.Add(localGatewayUrl);
                if (!candidateUrls.Contains(localRelayUrl)) candidateUrls.Add(localRelayUrl);
            }

            // 6b. YAML fallbacks
            try
            {
                string yamlPath = "windows_rdp.yaml";
                if (!File.Exists(yamlPath))
                {
                    string alt = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "windows_rdp.yaml");
                    if (File.Exists(alt)) yamlPath = alt;
                }
                if (File.Exists(yamlPath))
                {
                    string[] lines = File.ReadAllLines(yamlPath);
                    foreach (string line in lines)
                    {
                        if (line.Contains("custom_domain:"))
                        {
                            int idx = line.IndexOf(':');
                            if (idx >= 0)
                            {
                                string cd = line.Substring(idx + 1).Trim().Trim('"', '\'');
                                if (!string.IsNullOrEmpty(cd) && !candidateUrls.Contains(cd)) candidateUrls.Add(cd);
                            }
                        }
                    }
                }
            }
            catch { }

            // 7. General configured relay fallback
            if (connSettings != null)
            {
                string configuredRelay = connSettings.relayServer;
                if (!string.IsNullOrEmpty(configuredRelay))
                {
                    configuredRelay = configuredRelay.TrimEnd('/');
                    if (!configuredRelay.StartsWith("http://") && !configuredRelay.StartsWith("https://")) configuredRelay = "http://" + configuredRelay;
                    if (!candidateUrls.Contains(configuredRelay)) candidateUrls.Add(configuredRelay);
                }
            }

            return candidateUrls;
        }

        private DateTime _dirCacheUtc = DateTime.MinValue;
        private List<Dictionary<string, object>> _dirCacheNodes = null;
        private readonly object _dirCacheLock = new object();

        private List<Dictionary<string, object>> GetCachedSignalingDirectory(string dirBase)
        {
            lock (_dirCacheLock)
            {
                if (_dirCacheNodes != null && (DateTime.UtcNow - _dirCacheUtc).TotalSeconds < 10)
                    return _dirCacheNodes;
            }
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(dirBase + "/api/signaling/directory");
                req.Method = "GET";
                req.Timeout = 1000;
                req.Proxy = null;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream()))
                {
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    var root = ser.Deserialize<Dictionary<string, object>>(sr.ReadToEnd());
                    object rawList = null;
                    if (root != null)
                    {
                        if (root.ContainsKey("data")) rawList = root["data"];
                        else if (root.ContainsKey("nodes")) rawList = root["nodes"];
                    }
                    if (rawList is IEnumerable)
                    {
                        var list = new List<Dictionary<string, object>>();
                        foreach (object item in (IEnumerable)rawList)
                        {
                            var d = item as Dictionary<string, object>;
                            if (d != null) list.Add(d);
                        }
                        lock (_dirCacheLock)
                        {
                            _dirCacheNodes = list;
                            _dirCacheUtc = DateTime.UtcNow;
                        }
                        return list;
                    }
                }
            }
            catch { }
            return null;
        }
    }
}
