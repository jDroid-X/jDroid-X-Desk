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
    public class DatabaseContext
    {
        public string DbPath { get; private set; }
        public AppSettings Settings { get; set; }
        public ServerConfigModel ServerConfig { get; set; }
        public List<DeviceItem> Devices { get; set; }
        public List<GroupItem> Groups { get; set; }
        public List<SessionItem> Sessions { get; set; }
        public List<GuardianItem> Guardians { get; set; }
        public List<SafeZoneItem> SafeZones { get; set; }
        public List<ContactItem> Contacts { get; set; }
        public List<NotificationItem> Notifications { get; set; }
        public List<LogItem> Logs { get; set; }

        private JavaScriptSerializer serializer;
        private readonly object _saveLock = new object();
        // E-02: Named cross-process OS Mutex for dual-writer safety alongside Node.js db-context.js
        private const string DbMutexName = @"Local\jDroidXDesk_Database_Mutex";
        private static Mutex AcquireDbMutex(int timeoutMs = 2000)
        {
            try
            {
                bool createdNew;
                var mtx = new Mutex(false, DbMutexName, out createdNew);
                if (mtx.WaitOne(timeoutMs)) return mtx;
                mtx.Dispose();
                return null;
            }
            catch (AbandonedMutexException ex)
            {
                return ex.Mutex;
            }
            catch
            {
                return null;
            }
        }
        private volatile bool _dirty = false;
        private System.Threading.Timer _debounceTimer = null;
        private const int SaveDebounceMs = 2500;
        private Dictionary<string, object> _preservedExtraKeys = new Dictionary<string, object>();
        private static readonly HashSet<string> _knownKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "settings", "serverConfig", "devices", "groups", "sessions",
            "guardians", "safeZones", "contacts", "notifications", "logs"
        };

        public DatabaseContext()
        {
            serializer = new JavaScriptSerializer();
            DbPath = Path.Combine(InstallationManager.GetUserDataDirectory(), "database.json");
            Load();
        }

        public void Load()
        {
            if (!File.Exists(DbPath))
            {
                InstallationManager.ExtractEmbeddedResource("database.json", DbPath, false);
            }

            if (File.Exists(DbPath))
            {
                try
                {
                    string json = null;
                    for (int attempt = 0; attempt < 3; attempt++)
                    {
                        try
                        {
                            using (FileStream fs = new FileStream(DbPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                            using (StreamReader sr = new StreamReader(fs))
                            {
                                json = sr.ReadToEnd();
                            }
                            if (!string.IsNullOrEmpty(json)) break;
                        }
                        catch (IOException)
                        {
                            System.Threading.Thread.Sleep(25);
                        }
                    }
                    if (string.IsNullOrEmpty(json)) throw new IOException("Empty or locked database.json");
                    Dictionary<string, object> dict = serializer.Deserialize<Dictionary<string, object>>(json);

                    if (dict.ContainsKey("settings"))
                    {
                        string sJson = serializer.Serialize(dict["settings"]);
                        Settings = serializer.Deserialize<AppSettings>(sJson);
                    }
                    else Settings = new AppSettings();

                    if (Settings == null) Settings = new AppSettings();
                    if (Settings.general == null) Settings.general = new GeneralSettings();
                    if (Settings.general.deletedWorkstations == null) Settings.general.deletedWorkstations = new List<string>();
                    if (Settings.general.recentDeskIds == null) Settings.general.recentDeskIds = new List<string>();
                    if (Settings.general.lastConnectedDeskId == null) Settings.general.lastConnectedDeskId = "";
                    if (Settings.connection == null) Settings.connection = new ConnectionSettings();
                    if (Settings.connection.localPort <= 0 || Settings.connection.localPort == 7070) Settings.connection.localPort = 7700;
                    if (Settings.connection.tunnelPort <= 0) Settings.connection.tunnelPort = Settings.connection.localPort;
                    if (Settings.connection.relayPort <= 0) Settings.connection.relayPort = 8088;
                    if (Settings.connection.discoveryPort <= 0) Settings.connection.discoveryPort = 8089;
                    if (Settings.connection.p2pUdpPort <= 0) Settings.connection.p2pUdpPort = 8090;
                    if (string.IsNullOrEmpty(Settings.connection.tunnelId)) Settings.connection.tunnelId = "ad79a58a-f017-49a0-a560-7f654565a482";
                    if (string.IsNullOrEmpty(Settings.connection.customDomain) || !MainForm.IsPublicCloudUrl(Settings.connection.customDomain))
                        Settings.connection.customDomain = "https://desk.jdroid-x.com";
                    if (string.IsNullOrEmpty(Settings.connection.relayServer) || !MainForm.IsPublicCloudUrl(Settings.connection.relayServer))
                        Settings.connection.relayServer = Settings.connection.customDomain;
                    if (Settings.connection.bootGraceSeconds <= 0) Settings.connection.bootGraceSeconds = 20;
                    if (Settings.connection.relayCooldownSeconds <= 0) Settings.connection.relayCooldownSeconds = 30;
                    if (Settings.connection.heartbeatIntervalMs <= 0) Settings.connection.heartbeatIntervalMs = 15000;
                    if (Settings.connection.supervisorIntervalMs <= 0) Settings.connection.supervisorIntervalMs = 8000;
                    if (Settings.access == null) Settings.access = new AccessSettings();
                    if (Settings.access.trustedViewerIds == null) Settings.access.trustedViewerIds = new List<string>();
                    if (Settings.access.accessTimeout <= 0) Settings.access.accessTimeout = 30;
                    if (Settings.access.keyDedupMs <= 0) Settings.access.keyDedupMs = 25;
                    if (Settings.access.connectTimeoutSeconds <= 0) Settings.access.connectTimeoutSeconds = 45;
                    if (Settings.display == null) Settings.display = new DisplaySettings();
                    if (Settings.display.targetFps <= 0) Settings.display.targetFps = 60;
                    if (Settings.display.cloudMaxWidthPx <= 0) Settings.display.cloudMaxWidthPx = 1280;
                    if (Settings.display.cloudJpegQuality <= 0) Settings.display.cloudJpegQuality = 45;
                    if (string.IsNullOrEmpty(Settings.display.defaultDeskConnectionType)) Settings.display.defaultDeskConnectionType = "primary";
                    if (Settings.display.deviceDeskProfiles == null) Settings.display.deviceDeskProfiles = new Dictionary<string, DeskConnectionProfile>(StringComparer.OrdinalIgnoreCase);
                    if (Settings.account == null) Settings.account = new AccountSettings();
                    string curBase = AppDomain.CurrentDomain.BaseDirectory;
                    if (Settings.connection.localInstalledFolder != curBase)
                    {
                        Settings.connection.localInstalledFolder = curBase;
                        string relayPy = DependencySupervisor.Instance.ResolveGatewayFile("colab_relay_server.py") ?? Path.Combine(curBase, "colab_relay_server.py");
                        Settings.connection.localRelayScriptPath = relayPy;
                    }

                    if (dict.ContainsKey("serverConfig") && dict["serverConfig"] != null)
                    {
                        try
                        {
                            string scJson = serializer.Serialize(dict["serverConfig"]);
                            ServerConfig = serializer.Deserialize<ServerConfigModel>(scJson);
                        }
                        catch { ServerConfig = null; }
                    }
                    if (ServerConfig == null) ServerConfig = ServerConfigModel.CreateDefault();
                    if (ServerConfig.processingLimits == null) ServerConfig.processingLimits = new ProcessingLimitsModel();
                    if (ServerConfig.engines == null || ServerConfig.engines.Count == 0) ServerConfig.engines = ServerConfigModel.CreateDefault().engines;

                    Devices = DeserializeList<DeviceItem>(dict, "devices");
                    Groups = DeserializeList<GroupItem>(dict, "groups");
                    Sessions = DeserializeList<SessionItem>(dict, "sessions");
                    Guardians = DeserializeList<GuardianItem>(dict, "guardians");
                    SafeZones = DeserializeList<SafeZoneItem>(dict, "safeZones");
                    Contacts = DeserializeList<ContactItem>(dict, "contacts");
                    Notifications = DeserializeList<NotificationItem>(dict, "notifications");
                    Logs = DeserializeList<LogItem>(dict, "logs");

                    // Preserve all Node.js-managed collections so C# Save() never wipes them
                    _preservedExtraKeys = new Dictionary<string, object>();
                    foreach (KeyValuePair<string, object> kvp in dict)
                    {
                        if (!_knownKeys.Contains(kvp.Key))
                        {
                            _preservedExtraKeys[kvp.Key] = kvp.Value;
                        }
                    }

                    // Relational OOPS MVC Resolution: populate device group name dynamically from groups table
                    if (Devices != null && Groups != null)
                    {
                        foreach (DeviceItem d in Devices)
                        {
                            if (string.IsNullOrEmpty(d.group) && !string.IsNullOrEmpty(d.groupId))
                            {
                                GroupItem g = Groups.Find(x => x.id == d.groupId);
                                if (g != null) d.group = g.name;
                            }
                            else if (string.IsNullOrEmpty(d.groupId) && !string.IsNullOrEmpty(d.group))
                            {
                                GroupItem g = Groups.Find(x => x.name == d.group);
                                if (g != null) d.groupId = g.id;
                            }
                        }
                    }

                    // Automatic Log Retention Policy Enforcement
                    if (Logs != null && Logs.Count > 0 && ServerConfig != null && ServerConfig.processingLimits != null)
                    {
                        int retentionDays = ServerConfig.processingLimits.logRetentionDays > 0 ? ServerConfig.processingLimits.logRetentionDays : 7;
                        DateTime cutoff = DateTime.Now.AddDays(-retentionDays);
                        List<LogItem> validLogs = new List<LogItem>();
                        foreach (LogItem item in Logs)
                        {
                            DateTime dt;
                            if (DateTime.TryParse(item.timestamp, out dt))
                            {
                                if (dt >= cutoff) validLogs.Add(item);
                            }
                            else validLogs.Add(item);
                        }
                        if (validLogs.Count < Logs.Count)
                        {
                            Logs = validLogs;
                        }
                    }

                    return;
                }
                catch (Exception ex)
                {
                    Debug.WriteLine("Database Load Exception: " + ex.Message);
                }
            }

            InitDefaults();
        }

        private List<T> DeserializeList<T>(Dictionary<string, object> dict, string key)
        {
            if (dict.ContainsKey(key) && dict[key] != null)
            {
                string s = serializer.Serialize(dict[key]);
                return serializer.Deserialize<List<T>>(s) ?? new List<T>();
            }
            return new List<T>();
        }

        private void InitDefaults()
        {
            Settings = new AppSettings();
            ServerConfig = ServerConfigModel.CreateDefault();
            Devices = new List<DeviceItem>();
            Groups = new List<GroupItem> {
                new GroupItem { id = "grp-1", name = "Workstations", desc = "Saved remote workstations" }
            };
            Sessions = new List<SessionItem>();
            Guardians = new List<GuardianItem>();
            SafeZones = new List<SafeZoneItem>();
            Contacts = new List<ContactItem>();
            Notifications = new List<NotificationItem>();
            Logs = new List<LogItem>();
            Save();
        }

        public void Save()
        {
            string tmpPath = DbPath + ".cs_tmp_" + Process.GetCurrentProcess().Id;
            lock (_saveLock)
            {
                _dirty = false;
                try
                {
                    if (Sessions != null && Sessions.Count > 150)
                    {
                        Sessions = Sessions.GetRange(Sessions.Count - 150, 150);
                    }
                    if (Logs != null && Logs.Count > 150)
                    {
                        Logs = Logs.GetRange(Logs.Count - 150, 150);
                    }
                    Dictionary<string, object> root = new Dictionary<string, object>();
                    root["settings"] = Settings;
                    root["serverConfig"] = ServerConfig;
                    root["devices"] = Devices;
                    root["groups"] = Groups;
                    root["sessions"] = Sessions;
                    root["guardians"] = Guardians;
                    root["safeZones"] = SafeZones;
                    root["contacts"] = Contacts;
                    root["notifications"] = Notifications ?? new List<NotificationItem>();
                    root["logs"] = Logs != null ? new List<LogItem>(Logs) : new List<LogItem>();

                    if (_preservedExtraKeys != null)
                    {
                        foreach (KeyValuePair<string, object> kvp in _preservedExtraKeys)
                        {
                            if (!root.ContainsKey(kvp.Key))
                            {
                                root[kvp.Key] = kvp.Value;
                            }
                        }
                    }

                    string json = serializer.Serialize(root);
                    File.WriteAllText(tmpPath, json);
                    for (int attempt = 0; attempt < 3; attempt++)
                    {
                        try
                        {
                            if (File.Exists(DbPath))
                            {
                                File.Replace(tmpPath, DbPath, null, true);
                            }
                            else
                            {
                                File.Move(tmpPath, DbPath);
                            }
                            break;
                        }
                        catch (IOException)
                        {
                            if (attempt == 2) throw;
                            System.Threading.Thread.Sleep(30);
                        }
                        catch (UnauthorizedAccessException)
                        {
                            if (attempt == 2) throw;
                            System.Threading.Thread.Sleep(30);
                        }
                    }
                    try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
                    SyncYaml();
                }
                catch (Exception ex)
                {
                    try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
                    Debug.WriteLine("Database Save Exception: " + ex.Message);
                }
            }
        }

        public void ScheduleSave()
        {
            lock (_saveLock)
            {
                _dirty = true;
                if (_debounceTimer == null)
                {
                    _debounceTimer = new System.Threading.Timer(delegate { FlushIfDirty(); }, null, SaveDebounceMs, Timeout.Infinite);
                }
                else
                {
                    try { _debounceTimer.Change(SaveDebounceMs, Timeout.Infinite); } catch { }
                }
            }
        }

        public void FlushIfDirty()
        {
            if (!_dirty) return;
            Save();
        }

        public void SyncYaml()
        {
            try
            {
                string yamlPath = "windows_rdp.yaml";
                if (!File.Exists(yamlPath))
                {
                    string alt = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "windows_rdp.yaml");
                    if (File.Exists(alt)) yamlPath = alt;
                }
                if (File.Exists(yamlPath) && Settings != null && Settings.connection != null)
                {
                    string content = File.ReadAllText(yamlPath);
                    if (Settings.connection.relayPort > 0)
                    {
                        content = Regex.Replace(content, @"relay_port:\s*\d+", "relay_port: " + Settings.connection.relayPort);
                    }
                    if (!string.IsNullOrEmpty(Settings.connection.customDomain))
                    {
                        content = Regex.Replace(content, @"custom_domain:\s*[""'].*?[""']", "custom_domain: \"" + Settings.connection.customDomain + "\"");
                    }
                    if (Settings.connection.tunnelToken != null)
                    {
                        if (content.Contains("tunnel_token:"))
                        {
                            content = Regex.Replace(content, @"tunnel_token:\s*[""'].*?[""']", "tunnel_token: \"" + Settings.connection.tunnelToken + "\"");
                        }
                    }
                    File.WriteAllText(yamlPath, content);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine("YAML Sync Exception: " + ex.Message);
            }
        }

        public void AddLog(string type, string action, string details)
        {
            lock (_saveLock)
            {
                if (Logs == null) Logs = new List<LogItem>();
                Logs.Insert(0, new LogItem {
                    timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                    type = type,
                    action = action,
                    details = details
                });
                if (Logs.Count > 200) Logs.RemoveAt(Logs.Count - 1);
            }
            ScheduleSave();
        }

        private static List<string> CollectWorkstationTokens(string key, string remoteId, string ip)
        {
            List<string> tokens = new List<string>();
            Action<string> addTok = (v) => {
                if (string.IsNullOrEmpty(v)) return;
                string tr = v.Trim();
                if (!string.IsNullOrEmpty(tr) && !tokens.Exists(x => string.Equals(x, tr, StringComparison.OrdinalIgnoreCase)))
                    tokens.Add(tr);
                string digits = DeskIdentityService.Instance.NormalizeId(tr);
                if (!string.IsNullOrEmpty(digits) && !tokens.Exists(x => string.Equals(x, digits, StringComparison.OrdinalIgnoreCase)))
                    tokens.Add(digits);
            };
            addTok(key);
            addTok(remoteId);
            addTok(ip);
            return tokens;
        }

        public bool IsWorkstationDeleted(string key, string remoteId, string ip)
        {
            if (Settings == null || Settings.general == null || Settings.general.deletedWorkstations == null || Settings.general.deletedWorkstations.Count == 0)
                return false;
            List<string> tokens = CollectWorkstationTokens(key, remoteId, ip);
            foreach (string tok in tokens)
            {
                if (Settings.general.deletedWorkstations.Exists(x => string.Equals(x, tok, StringComparison.OrdinalIgnoreCase)))
                    return true;
            }
            return false;
        }

        public const int MaxRecentDeskIds = 15;

        /// <summary>
        /// Normalizes and persists a connected/attempted Desk ID into the LRU memory list (SSOT for Web/Mini/Desk).
        /// </summary>
        public void RecordRecentDeskId(string deskId)
        {
            if (string.IsNullOrEmpty(deskId)) return;
            string formatted = DeskIdentityService.Instance.FormatId(deskId.Trim());
            if (string.IsNullOrEmpty(formatted)) return;

            if (Settings == null) Settings = new AppSettings();
            if (Settings.general == null) Settings.general = new GeneralSettings();
            if (Settings.general.recentDeskIds == null) Settings.general.recentDeskIds = new List<string>();

            Settings.general.lastConnectedDeskId = formatted;
            string normNew = Regex.Replace(formatted, @"\D", "");
            Settings.general.recentDeskIds.RemoveAll(x =>
                string.Equals(x, formatted, StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrEmpty(normNew) && (normNew.Length == 9 || normNew.Length == 12) && Regex.Replace(x ?? "", @"\D", "") == normNew));
            Settings.general.recentDeskIds.Insert(0, formatted);
            if (Settings.general.recentDeskIds.Count > MaxRecentDeskIds)
                Settings.general.recentDeskIds.RemoveRange(MaxRecentDeskIds, Settings.general.recentDeskIds.Count - MaxRecentDeskIds);
            ScheduleSave();
        }

        /// <summary>
        /// Returns persisted recent Desk IDs (falling back to unique session history targets if list is empty).
        /// </summary>
        public List<string> GetRecentDeskIds()
        {
            List<string> result = new List<string>();
            HashSet<string> seenDigits = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            Action<string> addNormalized = delegate(string raw) {
                if (string.IsNullOrWhiteSpace(raw)) return;
                if (string.Equals(raw.Trim(), "Unknown", StringComparison.OrdinalIgnoreCase)) return;
                string fmt = DeskIdentityService.Instance.FormatId(raw.Trim());
                if (string.IsNullOrEmpty(fmt)) return;
                string digits = Regex.Replace(fmt, @"\D", "");
                string dedupKey = (digits.Length == 9 || digits.Length == 12) ? digits : fmt.ToUpperInvariant();
                if (seenDigits.Add(dedupKey))
                {
                    result.Add(fmt);
                }
            };

            if (Settings != null && Settings.general != null && Settings.general.recentDeskIds != null)
            {
                foreach (string id in Settings.general.recentDeskIds)
                {
                    addNormalized(id);
                    if (result.Count >= MaxRecentDeskIds) break;
                }
            }
            if (result.Count < MaxRecentDeskIds && Sessions != null)
            {
                for (int i = Sessions.Count - 1; i >= 0 && result.Count < MaxRecentDeskIds; i--)
                {
                    string tid = Sessions[i] != null ? Sessions[i].targetId : "";
                    addNormalized(tid);
                }
            }
            return result;
        }

        public static int MonitorIndexFromDeskType(string deskType)
        {
            if (string.Equals(deskType, "extended", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(deskType, "all", StringComparison.OrdinalIgnoreCase))
                return -1;
            if (string.Equals(deskType, "secondary", StringComparison.OrdinalIgnoreCase))
                return 1;
            return 0;
        }

        public static string DeskTypeFromMonitorIndex(int monitorIndex)
        {
            if (monitorIndex == -1 || monitorIndex == 3) return "extended";
            if (monitorIndex == 1) return "secondary";
            return "primary";
        }

        public static string NormalizePeerProfileKey(string peerIdOrIp)
        {
            if (string.IsNullOrWhiteSpace(peerIdOrIp)) return "";
            string trimmed = peerIdOrIp.Trim();
            string digits = Regex.Replace(trimmed, @"\D", "");
            if (digits.Length == 9 || digits.Length == 12) return digits;
            return trimmed.ToUpperInvariant();
        }

        public DeskConnectionProfile GetDeskConnectionProfile(string peerId, string fallbackIp = null)
        {
            if (Settings == null || Settings.display == null || Settings.display.deviceDeskProfiles == null)
                return null;
            string k1 = NormalizePeerProfileKey(peerId);
            if (!string.IsNullOrEmpty(k1) && Settings.display.deviceDeskProfiles.ContainsKey(k1))
                return Settings.display.deviceDeskProfiles[k1];
            string k2 = NormalizePeerProfileKey(fallbackIp);
            if (!string.IsNullOrEmpty(k2) && Settings.display.deviceDeskProfiles.ContainsKey(k2))
                return Settings.display.deviceDeskProfiles[k2];
            return null;
        }

        public void SaveDeskConnectionProfile(string peerId, string fallbackIp, DeskConnectionProfile profile)
        {
            if (profile == null) return;
            if (Settings == null) Settings = new AppSettings();
            if (Settings.display == null) Settings.display = new DisplaySettings();
            if (Settings.display.deviceDeskProfiles == null)
                Settings.display.deviceDeskProfiles = new Dictionary<string, DeskConnectionProfile>(StringComparer.OrdinalIgnoreCase);

            profile.updatedAt = DateTime.UtcNow.ToString("o");
            string k1 = NormalizePeerProfileKey(peerId);
            if (!string.IsNullOrEmpty(k1))
            {
                profile.deskId = k1;
                Settings.display.deviceDeskProfiles[k1] = profile;
            }
            string k2 = NormalizePeerProfileKey(fallbackIp);
            if (!string.IsNullOrEmpty(k2) && k2 != k1)
            {
                Settings.display.deviceDeskProfiles[k2] = profile;
            }
            Save();
        }

        public void ClearAllDeskConnectionProfiles()
        {
            if (Settings != null && Settings.display != null && Settings.display.deviceDeskProfiles != null)
            {
                Settings.display.deviceDeskProfiles.Clear();
                Save();
            }
        }

        public void RestoreDeletedWorkstationId(string remoteIdOrKey)
        {
            if (string.IsNullOrEmpty(remoteIdOrKey) || Settings == null || Settings.general == null || Settings.general.deletedWorkstations == null)
                return;
            List<string> tokens = CollectWorkstationTokens(remoteIdOrKey, remoteIdOrKey, null);
            Settings.general.deletedWorkstations.RemoveAll(x => tokens.Exists(t => string.Equals(x, t, StringComparison.OrdinalIgnoreCase)));
        }

        public bool DeleteWorkstationRecord(string key, string remoteId, string name, string ip, bool purgeTrail = false)
        {
            bool modified = false;
            List<string> tokens = CollectWorkstationTokens(key, remoteId, ip);

            Func<string, string, bool> matchAny = (valA, valB) => {
                foreach (string tok in tokens)
                {
                    if (!string.IsNullOrEmpty(valA) && string.Equals(valA.Trim(), tok, StringComparison.OrdinalIgnoreCase)) return true;
                    if (!string.IsNullOrEmpty(valB) && string.Equals(valB.Trim(), tok, StringComparison.OrdinalIgnoreCase)) return true;
                    string dA = !string.IsNullOrEmpty(valA) ? DeskIdentityService.Instance.NormalizeId(valA) : "";
                    string dB = !string.IsNullOrEmpty(valB) ? DeskIdentityService.Instance.NormalizeId(valB) : "";
                    if (!string.IsNullOrEmpty(dA) && string.Equals(dA, tok, StringComparison.OrdinalIgnoreCase)) return true;
                    if (!string.IsNullOrEmpty(dB) && string.Equals(dB, tok, StringComparison.OrdinalIgnoreCase)) return true;
                }
                return false;
            };

            if (Devices != null)
            {
                int removed = Devices.RemoveAll(d =>
                    (d != null) && (matchAny(d.id, d.ip) || (!string.IsNullOrEmpty(name) && string.Equals(d.name, name, StringComparison.OrdinalIgnoreCase) && (string.IsNullOrEmpty(ip) || d.ip == ip))));
                if (removed > 0) modified = true;
            }

            if (Contacts != null)
            {
                int removedC = Contacts.RemoveAll(c =>
                    (c != null) && (matchAny(c.id, c.remoteId) || (!string.IsNullOrEmpty(name) && string.Equals(c.name, name, StringComparison.OrdinalIgnoreCase) && (string.IsNullOrEmpty(remoteId) || c.remoteId == remoteId))));
                if (removedC > 0) modified = true;
            }

            // Cascade Session & Trail Integrity (sessions, sessions_active, sessions_history, invites, transfers, chat)
            string nowIso = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ");
            if (Sessions != null)
            {
                if (purgeTrail)
                {
                    int remS = Sessions.RemoveAll(s => s != null && (matchAny(s.targetId, s.sourceIp) || (!string.IsNullOrEmpty(name) && string.Equals(s.targetName, name, StringComparison.OrdinalIgnoreCase))));
                    if (remS > 0) modified = true;
                }
                else
                {
                    foreach (SessionItem s in Sessions)
                    {
                        if (s != null && string.Equals(s.status, "ACTIVE", StringComparison.OrdinalIgnoreCase) && matchAny(s.targetId, s.sourceIp))
                        {
                            s.status = "Closed (Device Removed)";
                            if (string.IsNullOrEmpty(s.endTime)) s.endTime = nowIso;
                            modified = true;
                        }
                    }
                }
            }

            if (_preservedExtraKeys != null)
            {
                Func<Dictionary<string, object>, bool> matchDict = (d) => {
                    if (d == null) return false;
                    string tId = d.ContainsKey("targetId") ? Convert.ToString(d["targetId"]) : "";
                    string rId = d.ContainsKey("remoteId") ? Convert.ToString(d["remoteId"]) : "";
                    string sId = d.ContainsKey("sourceId") ? Convert.ToString(d["sourceId"]) : "";
                    string devId = d.ContainsKey("deviceId") ? Convert.ToString(d["deviceId"]) : "";
                    return matchAny(tId, rId) || matchAny(sId, devId);
                };

                if (_preservedExtraKeys.ContainsKey("sessions_active") && _preservedExtraKeys["sessions_active"] is System.Collections.ArrayList)
                {
                    var saList = (System.Collections.ArrayList)_preservedExtraKeys["sessions_active"];
                    var shList = (_preservedExtraKeys.ContainsKey("sessions_history") && _preservedExtraKeys["sessions_history"] is System.Collections.ArrayList)
                        ? (System.Collections.ArrayList)_preservedExtraKeys["sessions_history"]
                        : new System.Collections.ArrayList();
                    var keepSa = new System.Collections.ArrayList();
                    foreach (object item in saList)
                    {
                        var dictItem = item as Dictionary<string, object>;
                        if (matchDict(dictItem))
                        {
                            modified = true;
                            if (!purgeTrail && dictItem != null)
                            {
                                dictItem["status"] = "Closed (Device Removed)";
                                if (!dictItem.ContainsKey("endedAt") || dictItem["endedAt"] == null) dictItem["endedAt"] = nowIso;
                                shList.Add(dictItem);
                            }
                        }
                        else keepSa.Add(item);
                    }
                    _preservedExtraKeys["sessions_active"] = keepSa;
                    _preservedExtraKeys["sessions_history"] = shList;
                }

                string[] trailKeys = purgeTrail
                    ? new string[] { "sessions_history", "invites", "file_transfers", "chat_messages" }
                    : new string[] { };
                foreach (string tk in trailKeys)
                {
                    if (_preservedExtraKeys.ContainsKey(tk) && _preservedExtraKeys[tk] is System.Collections.ArrayList)
                    {
                        var list = (System.Collections.ArrayList)_preservedExtraKeys[tk];
                        var keep = new System.Collections.ArrayList();
                        foreach (object item in list)
                        {
                            if (matchDict(item as Dictionary<string, object>)) modified = true;
                            else keep.Add(item);
                        }
                        _preservedExtraKeys[tk] = keep;
                    }
                }
            }

            // Cascade Group member count recalculation (Master Group <-> SubMaster Device parity)
            if (Groups != null && Devices != null)
            {
                foreach (GroupItem g in Groups)
                {
                    if (g == null) continue;
                    g.members = Devices.FindAll(d => d != null && string.Equals(d.groupId, g.id, StringComparison.OrdinalIgnoreCase)).Count;
                }
            }

            // Track explicitly deleted IDs so default pipeline manifests (windows_rdp.yaml) do not resurrect them
            if (Settings != null && Settings.general != null)
            {
                if (Settings.general.deletedWorkstations == null) Settings.general.deletedWorkstations = new List<string>();
                foreach (string tok in tokens)
                {
                    if (tok == "Remote Node" || tok == "Cloudflare Tunnel / Relay" || tok == "127.0.0.1") continue;
                    if (!Settings.general.deletedWorkstations.Exists(x => string.Equals(x, tok, StringComparison.OrdinalIgnoreCase)))
                    {
                        Settings.general.deletedWorkstations.Add(tok);
                        modified = true;
                    }
                }
            }

            return modified;
        }
    }

    // ==========================================================================
    // CLOUDFLARE TUNNEL CONTROLLER ENGINE (WINDOWS INGRESS & REVERSE PROXY)
    // ==========================================================================
}
