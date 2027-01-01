using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace JDroidXDesk.Native
{
    /// <summary>
    /// Descriptor for a single canonical session action shared across Web, Mini Desk, and Full Desk.
    /// Single Source of Truth (OOPS/MVC): no duplicated icons, tooltips, or handlers across forms.
    /// </summary>
    public class DeskActionDescriptor
    {
        public string Id { get; set; }
        public string Category { get; set; }
        public string Icon { get; set; }
        public string Label { get; set; }
        public string Tooltip { get; set; }
        public Color AccentColor { get; set; }
        public TierCapability MinTier { get; set; }
        public int MiniWidth { get; set; }
        public Action<Button, Control> OnClick { get; set; }
    }

    /// <summary>
    /// Shared OOPS/MVC Controller &amp; Toolbar Builder ensuring strict tier encapsulation:
    ///   Tier 3 (Desk) &sup; Tier 2 (Mini) &sup; Tier 1 (Web)
    /// Also centralizes 9-digit Desk ID formatting, validation, anti-mirror guard, and LRU history dropdown.
    /// </summary>
    public static class DeskSessionToolbarBuilder
    {
        public static string FormatDeskIdIfNineDigits(string raw)
        {
            return DeskIdentityService.Instance.FormatId(raw);
        }

        /// <summary>
        /// Single canonical target Desk ID validator + anti-mirror self-connection &amp; loopback/local-IP guard.
        /// Used by both MiniDeskForm and MainForm (zero duplicated validation).
        /// </summary>
        public static bool ValidateAndNormalizeTargetDeskId(string rawInput, string selfDeskId, out string formatted, out string errorMessage)
        {
            formatted = "";
            errorMessage = "";
            string target = (rawInput ?? "").Trim();
            if (string.IsNullOrEmpty(target))
            {
                errorMessage = "Please enter a valid 9-digit remote Desk ID or LAN IP address to connect.";
                return false;
            }

            string cleanTarget = Regex.Replace(target, @"\D", "");
            bool isUrl = target.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || target.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

            string hostCandidate = target;
            if (isUrl)
            {
                Uri parsedUri;
                if (!Uri.TryCreate(target, UriKind.Absolute, out parsedUri) || string.IsNullOrEmpty(parsedUri.Host))
                {
                    errorMessage = "Invalid endpoint URL. Enter a valid 9-digit Desk ID, IP address, or http(s):// URL.";
                    return false;
                }
                hostCandidate = parsedUri.Host;
            }
            else if (target.Contains(".") || target.Contains(":"))
            {
                if (target.StartsWith("[") && target.Contains("]"))
                {
                    int endBracket = target.IndexOf(']');
                    hostCandidate = target.Substring(1, endBracket - 1);
                }
                else if (target.Contains(":") && target.IndexOf(':') == target.LastIndexOf(':'))
                {
                    string[] parts = target.Split(':');
                    int portNum;
                    if (parts.Length != 2 || !int.TryParse(parts[1], out portNum) || portNum < 1 || portNum > 65535)
                    {
                        errorMessage = "Invalid host:port format. Enter a valid 9-digit Desk ID or IPv4[:port].";
                        return false;
                    }
                    hostCandidate = parts[0];
                }
                System.Net.IPAddress parsedIp;
                bool isValidIp = System.Net.IPAddress.TryParse(hostCandidate, out parsedIp);
                bool isValidHostname = Uri.CheckHostName(hostCandidate) == UriHostNameType.Dns && hostCandidate.Contains(".");
                if (!isValidIp && !isValidHostname && !hostCandidate.Equals("localhost", StringComparison.OrdinalIgnoreCase))
                {
                    errorMessage = "Invalid IP or hostname. Enter a valid 9-digit Desk ID (e.g., 370-328-437) or LAN IP.";
                    return false;
                }
            }

            bool isIpOrUrl = isUrl || target.Contains(".") || target.Contains(":");
            if (isIpOrUrl)
            {
                string hLower = (hostCandidate ?? "").Trim('[', ']').ToLowerInvariant();
                bool isLoopback = hLower == "localhost" || hLower == "127.0.0.1" || hLower == "::1" || hLower == "0.0.0.0" || hLower == "::";
                if (!isLoopback)
                {
                    System.Net.IPAddress ipCheck;
                    if (System.Net.IPAddress.TryParse(hLower, out ipCheck))
                    {
                        if (System.Net.IPAddress.IsLoopback(ipCheck)) isLoopback = true;
                        else
                        {
                            try
                            {
                                var localAddrs = System.Net.Dns.GetHostAddresses(System.Net.Dns.GetHostName());
                                foreach (var la in localAddrs)
                                {
                                    if (la.Equals(ipCheck)) { isLoopback = true; break; }
                                }
                            }
                            catch { }
                        }
                    }
                }
                if (isLoopback)
                {
                    errorMessage = "Self-connection blocked (Anti-Mirror Guard): Loopback or local host address is not allowed.";
                    return false;
                }
            }

            if (!isIpOrUrl && cleanTarget.Length != 9 && cleanTarget.Length != 12)
            {
                errorMessage = "Desk ID must be 12 digits (JDX-###-###-###-###), 9 digits, or a valid LAN IP.";
                return false;
            }

            string myCleanId = Regex.Replace(selfDeskId ?? "", @"\D", "");
            if (!isIpOrUrl && !string.IsNullOrEmpty(myCleanId) && cleanTarget == myCleanId)
            {
                errorMessage = "Self-connection blocked (Anti-Mirror Guard): You entered your own Desk ID.";
                return false;
            }

            formatted = isIpOrUrl ? target : FormatDeskIdIfNineDigits(target);
            return true;
        }

        /// <summary>
        /// Single SSOT helper updating active-state visual styling on canonical toolbar buttons (both Mini and Full Desk).
        /// </summary>
        public static void UpdateCanonicalButtonStates(MainForm mainForm, IDictionary<string, Button> btnMap, bool compactIcons)
        {
            if (mainForm == null || btnMap == null) return;
            Button b;
            if (btnMap.TryGetValue("display", out b) && b != null && !b.IsDisposed)
            {
                string disp = mainForm.CurrentClientMonitorIdx == 3 ? "All" : (mainForm.CurrentClientMonitorIdx + 1).ToString();
                string want = (compactIcons ? "🖵 " : "🖵 Display ") + disp;
                if (b.Text != want) b.Text = want;
            }
            if (btnMap.TryGetValue("record", out b) && b != null && !b.IsDisposed)
            {
                bool rec = mainForm.IsRecordingSession;
                string want = rec ? "🔴 REC" : (compactIcons ? "📹 PRO" : "📹 REC");
                if (b.Text != want) b.Text = want;
                StyleColorfulActionButton(b, rec ? Color.FromArgb(220, 38, 38) : Color.FromArgb(236, 72, 153), rec);
            }
            if (btnMap.TryGetValue("whiteboard", out b) && b != null && !b.IsDisposed)
            {
                StyleColorfulActionButton(b, Color.FromArgb(139, 92, 246), mainForm.IsWhiteboardActive);
            }
            if (btnMap.TryGetValue("privacy", out b) && b != null && !b.IsDisposed)
            {
                StyleColorfulActionButton(b, Color.FromArgb(244, 63, 94), mainForm.IsPrivacyModeActive);
            }
            if (btnMap.TryGetValue("loopback_shield", out b) && b != null && !b.IsDisposed)
            {
                StyleColorfulActionButton(b, Color.FromArgb(56, 189, 248), mainForm.ShouldShowLoopbackShield());
            }
        }

        public static void StyleColorfulActionButton(Button btn, Color accentColor, bool isActive = false)
        {
            if (btn == null || btn.IsDisposed) return;
            bool dark = ThemePalette.IsDarkTheme;
            btn.ForeColor = isActive && accentColor == Color.FromArgb(220, 38, 38) ? Color.White : accentColor;
            btn.BackColor = isActive
                ? (accentColor == Color.FromArgb(220, 38, 38) ? Color.FromArgb(220, 38, 38) : Color.FromArgb(dark ? 65 : 42, accentColor))
                : (dark ? Color.FromArgb(30, 41, 59) : Color.FromArgb(248, 250, 252));
            btn.FlatAppearance.BorderColor = Color.FromArgb(dark ? 120 : 80, accentColor);
            btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(dark ? 70 : 38, accentColor);
            btn.FlatAppearance.MouseDownBackColor = Color.FromArgb(dark ? 105 : 65, accentColor);
        }

        /// <summary>
        /// Displays a dropdown menu of previously connected &amp; discovered Partner Desk IDs
        /// normalized to the latest JDX-###-###-###-### / JDX-###-###-### format with device metadata.
        /// </summary>
        public static void ShowRecentDeskIdsMenu(Control anchor, DatabaseContext db, Action<string> onSelect)
        {
            if (anchor == null || db == null) return;
            List<string> recent = db.GetRecentDeskIds();
            List<DiscoveredDeskInfo> lanDesks = null;
            try { lanDesks = LanDiscoveryEngine.Instance != null ? LanDiscoveryEngine.Instance.GetDiscoveredDesks() : null; } catch { }

            // Merge any live LAN-discovered desks not yet in recent list
            if (lanDesks != null)
            {
                foreach (DiscoveredDeskInfo ld in lanDesks)
                {
                    if (ld == null || string.IsNullOrEmpty(ld.deskId)) continue;
                    string ldFmt = FormatDeskIdIfNineDigits(ld.deskId);
                    string ldDigits = Regex.Replace(ldFmt, @"\D", "");
                    bool exists = recent.Exists(x =>
                    {
                        string xDigits = Regex.Replace(x ?? "", @"\D", "");
                        return (!string.IsNullOrEmpty(ldDigits) && xDigits == ldDigits) ||
                               string.Equals(x, ldFmt, StringComparison.OrdinalIgnoreCase);
                    });
                    if (!exists) recent.Add(ldFmt);
                }
            }

            ContextMenuStrip menu = new ContextMenuStrip();
            if (recent.Count == 0)
            {
                ToolStripMenuItem empty = new ToolStripMenuItem("(No previous Desk IDs saved yet)") { Enabled = false };
                menu.Items.Add(empty);
            }
            else
            {
                ToolStripMenuItem hdr = new ToolStripMenuItem("Partner Desk IDs (Latest Format)") { Enabled = false, Font = new Font("Segoe UI", 8.2f, FontStyle.Bold) };
                menu.Items.Add(hdr);
                menu.Items.Add(new ToolStripSeparator());
                foreach (string id in recent)
                {
                    string captured = FormatDeskIdIfNineDigits(id);
                    string capDigits = Regex.Replace(captured, @"\D", "");
                    string meta = "";

                    if (lanDesks != null)
                    {
                        DiscoveredDeskInfo lanMatch = lanDesks.Find(ld =>
                            ld != null && !string.IsNullOrEmpty(ld.deskId) &&
                            (Regex.Replace(ld.deskId, @"\D", "") == capDigits || string.Equals(ld.deskId, captured, StringComparison.OrdinalIgnoreCase)));
                        if (lanMatch != null)
                        {
                            string devName = !string.IsNullOrEmpty(lanMatch.machineName) ? lanMatch.machineName : lanMatch.deviceTypeLabel;
                            string loc = !string.IsNullOrEmpty(lanMatch.locationTag) ? (" • " + lanMatch.locationTag) : "";
                            meta = "  [" + devName + loc + "] ● Online";
                            if (!string.IsNullOrEmpty(lanMatch.formattedDeskId)) captured = lanMatch.formattedDeskId;
                        }
                    }

                    if (string.IsNullOrEmpty(meta) && db.Devices != null)
                    {
                        var devMatch = db.Devices.Find(d =>
                            d != null && !string.IsNullOrEmpty(d.id) &&
                            (Regex.Replace(d.id, @"\D", "") == capDigits || string.Equals(d.id, captured, StringComparison.OrdinalIgnoreCase)));
                        if (devMatch != null)
                        {
                            meta = "  [" + (devMatch.name ?? "Saved Desk") + " • " + (devMatch.group ?? "Default") + "]";
                        }
                    }

                    string finalId = captured;
                    menu.Items.Add("🖥️  " + finalId + meta, null, (s, e) => {
                        if (onSelect != null) onSelect(finalId);
                    });
                }
            }
            menu.Show(anchor, new Point(0, anchor.Height));
        }

        /// <summary>
        /// Canonical ordered catalog of all session actions (Web &lt; Mini &lt; Desk).
        /// Sequence avoids conflict: view/display controls first, then session comms, then privileged host controls.
        /// </summary>
        public static List<DeskActionDescriptor> GetCanonicalActions(MainForm mainForm, Control ownerForm)
        {
            List<DeskActionDescriptor> list = new List<DeskActionDescriptor>();

            // --- TIER 1: WEB-COMPATIBLE BASELINE (included in Web, Mini, Desk) ---
            list.Add(new DeskActionDescriptor
            {
                Id = "diagnostics", Category = "Telemetry", Icon = "⌛", Label = "Stats",
                Tooltip = "Session Telemetry HUD (RTT, FPS, Relay Status)",
                AccentColor = Color.FromArgb(14, 165, 233), MinTier = TierCapability.Web, MiniWidth = 32,
                OnClick = (btn, owner) => {
                    if (mainForm != null)
                        MessageBox.Show(owner ?? mainForm, mainForm.GetSessionDiagnostics(), "Session Telemetry & HUD", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            });
            list.Add(new DeskActionDescriptor
            {
                Id = "favorite", Category = "Session", Icon = "★", Label = "Favorite",
                Tooltip = "Add to Favorites / Fleet Address Book",
                AccentColor = Color.FromArgb(234, 179, 8), MinTier = TierCapability.Web, MiniWidth = 32,
                OnClick = (btn, owner) => { if (mainForm != null) mainForm.AddCurrentTargetToFavorites(); }
            });
            list.Add(new DeskActionDescriptor
            {
                Id = "refresh_keyframe", Category = "Display", Icon = "🔄", Label = "Refresh",
                Tooltip = "Refresh Stream / Request Instant Keyframe",
                AccentColor = Color.FromArgb(14, 165, 233), MinTier = TierCapability.Web, MiniWidth = 32,
                OnClick = (btn, owner) => { if (mainForm != null) mainForm.RequestStreamRefresh(); }
            });
            list.Add(new DeskActionDescriptor
            {
                Id = "display", Category = "Display", Icon = "🖵 1", Label = "Display",
                Tooltip = "Switch Active Display / Monitor",
                AccentColor = Color.FromArgb(6, 182, 212), MinTier = TierCapability.Web, MiniWidth = 40,
                OnClick = (btn, owner) => {
                    if (mainForm != null)
                    {
                        mainForm.SwitchActiveDisplay();
                        if (btn != null)
                        {
                            string disp = mainForm.CurrentClientMonitorIdx == 3 ? "All" : (mainForm.CurrentClientMonitorIdx + 1).ToString();
                            btn.Text = (btn.Width <= 44 ? "🖵 " : "🖵 Display ") + disp;
                        }
                    }
                }
            });
            list.Add(new DeskActionDescriptor
            {
                Id = "view_mode", Category = "Display", Icon = "🖥️", Label = "Scale",
                Tooltip = "Display Scaling (SmartFit / 1:1 / Stretch)",
                AccentColor = Color.FromArgb(59, 130, 246), MinTier = TierCapability.Web, MiniWidth = 32,
                OnClick = (btn, owner) => { if (mainForm != null) mainForm.ToggleSmartFitMode(); }
            });
            list.Add(new DeskActionDescriptor
            {
                Id = "clipboard", Category = "Session", Icon = "📋", Label = "Clip",
                Tooltip = "Bi-Directional Clipboard Sync",
                AccentColor = Color.FromArgb(14, 165, 233), MinTier = TierCapability.Web, MiniWidth = 32,
                OnClick = (btn, owner) => { if (mainForm != null) mainForm.SynchronizeClipboardNow(); }
            });
            list.Add(new DeskActionDescriptor
            {
                Id = "chat", Category = "Session", Icon = "💬", Label = "Chat",
                Tooltip = "In-Session Chat",
                AccentColor = Color.FromArgb(168, 85, 247), MinTier = TierCapability.Web, MiniWidth = 32,
                OnClick = (btn, owner) => { if (mainForm != null) mainForm.OpenInSessionChat(); }
            });
            list.Add(new DeskActionDescriptor
            {
                Id = "whiteboard", Category = "Session", Icon = "✏️", Label = "Draw",
                Tooltip = "Whiteboard Annotation Tool",
                AccentColor = Color.FromArgb(139, 92, 246), MinTier = TierCapability.Web, MiniWidth = 32,
                OnClick = (btn, owner) => { if (mainForm != null) mainForm.ToggleWhiteboard(); }
            });

            // --- TIER 2: MINI DESK (adds native P2P, host privacy, input control, recording) ---
            list.Add(new DeskActionDescriptor
            {
                Id = "privacy", Category = "Control", Icon = "⦸", Label = "Privacy",
                Tooltip = "Privacy Mode - Blank remote physical monitor",
                AccentColor = Color.FromArgb(244, 63, 94), MinTier = TierCapability.Mini, MiniWidth = 32,
                OnClick = (btn, owner) => { if (mainForm != null) mainForm.TogglePrivacyMode(); }
            });
            list.Add(new DeskActionDescriptor
            {
                Id = "files", Category = "Files", Icon = "🗄️", Label = "Files",
                Tooltip = "File Transfer - Remote File Manager",
                AccentColor = Color.FromArgb(245, 158, 11), MinTier = TierCapability.Mini, MiniWidth = 32,
                OnClick = (btn, owner) => { if (mainForm != null) mainForm.OpenRemoteFileManager(); }
            });
            list.Add(new DeskActionDescriptor
            {
                Id = "switch_sides", Category = "Control", Icon = "⇔", Label = "Swap",
                Tooltip = "Swap Sides (⇔): Desk1 Host <-> Desk2 Client",
                AccentColor = Color.FromArgb(16, 185, 129), MinTier = TierCapability.Mini, MiniWidth = 36,
                OnClick = (btn, owner) => { if (mainForm != null) mainForm.RequestSwitchSides(); }
            });
            list.Add(new DeskActionDescriptor
            {
                Id = "screenshot", Category = "Capture", Icon = "📸", Label = "Snap",
                Tooltip = "Take Remote Screenshot (Save & Copy to Clipboard)",
                AccentColor = Color.FromArgb(16, 185, 129), MinTier = TierCapability.Mini, MiniWidth = 32,
                OnClick = (btn, owner) => { if (mainForm != null) mainForm.CaptureRemoteScreenshotPublic(); }
            });
            list.Add(new DeskActionDescriptor
            {
                Id = "block_input", Category = "Control", Icon = "🚫", Label = "Lock Input",
                Tooltip = "Block / Unblock Remote User Input",
                AccentColor = Color.FromArgb(239, 68, 68), MinTier = TierCapability.Mini, MiniWidth = 32,
                OnClick = (btn, owner) => { if (mainForm != null) mainForm.ToggleBlockRemoteInputPublic(btn); }
            });
            list.Add(new DeskActionDescriptor
            {
                Id = "loopback_shield", Category = "Display", Icon = "🛡️", Label = "Shield",
                Tooltip = "Loopback / Anti-Recursion Mirror Shield",
                AccentColor = Color.FromArgb(56, 189, 248), MinTier = TierCapability.Mini, MiniWidth = 32,
                OnClick = (btn, owner) => { if (mainForm != null) mainForm.ToggleLoopbackShieldPublic(btn); }
            });
            list.Add(new DeskActionDescriptor
            {
                Id = "actions", Category = "Control", Icon = "⚡", Label = "Actions",
                Tooltip = "Actions (Ctrl+Alt+Del, Lock, TaskMgr, Cmd, Restart)",
                AccentColor = Color.FromArgb(249, 115, 22), MinTier = TierCapability.Mini, MiniWidth = 32,
                OnClick = (btn, owner) => { if (mainForm != null && btn != null) mainForm.ShowActionsMenu(btn, new Point(0, btn.Height)); }
            });
            list.Add(new DeskActionDescriptor
            {
                Id = "keyboard", Category = "Control", Icon = "⌨️", Label = "Keys",
                Tooltip = "Keyboard (Win key, Alt+Tab, Alt+F4, Paste Keys, 1:1 Scancodes)",
                AccentColor = Color.FromArgb(20, 184, 166), MinTier = TierCapability.Mini, MiniWidth = 32,
                OnClick = (btn, owner) => { if (mainForm != null && btn != null) mainForm.ShowKeyboardMenu(btn, new Point(0, btn.Height)); }
            });
            list.Add(new DeskActionDescriptor
            {
                Id = "record", Category = "Capture", Icon = "📹 PRO", Label = "REC",
                Tooltip = "Session Video Recording",
                AccentColor = Color.FromArgb(236, 72, 153), MinTier = TierCapability.Mini, MiniWidth = 56,
                OnClick = (btn, owner) => { if (mainForm != null) mainForm.ToggleSessionRecording(); }
            });
            list.Add(new DeskActionDescriptor
            {
                Id = "menu", Category = "Session", Icon = "☰", Label = "More",
                Tooltip = "Session Options & Disconnect",
                AccentColor = Color.FromArgb(100, 116, 139), MinTier = TierCapability.Mini, MiniWidth = 32,
                OnClick = (btn, owner) => { if (mainForm != null && btn != null) mainForm.ShowSessionOptionsMenu(btn, new Point(0, btn.Height)); }
            });

            // --- TIER 3: FULL DESK (privileged admin/elevation controls) ---
            list.Add(new DeskActionDescriptor
            {
                Id = "elevation", Category = "Admin", Icon = "🔐", Label = "UAC Elevate",
                Tooltip = "Security (Request UAC Elevation - Full Desk Tier 3)",
                AccentColor = Color.FromArgb(239, 68, 68), MinTier = TierCapability.Desk, MiniWidth = 32,
                OnClick = (btn, owner) => { if (mainForm != null && btn != null) mainForm.ShowElevationMenu(btn, new Point(0, btn.Height)); }
            });

            return list;
        }

        private static DateTime _registryLastWriteUtc = DateTime.MinValue;
        private static Dictionary<string, bool[]> _registryCache = new Dictionary<string, bool[]>(StringComparer.OrdinalIgnoreCase);

        public class TierFeatureEntry
        {
            public string Group { get; set; }
            public string Icon { get; set; }
            public string Name { get; set; }
            public bool Web { get; set; }
            public bool Mini { get; set; }
            public bool Desk { get; set; }
            public string Mitigation { get; set; }
        }

        public static string GetRegistryPath()
        {
            string dataDir = InstallationManager.GetUserDataDirectory();
            string dataPath = System.IO.Path.Combine(dataDir, "config", "tier-features-registry.json");
            if (System.IO.File.Exists(dataPath)) return dataPath;
            string basePath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config", "tier-features-registry.json");
            if (System.IO.File.Exists(basePath)) return basePath;
            try
            {
                string cfgDir = System.IO.Path.GetDirectoryName(dataPath);
                if (!System.IO.Directory.Exists(cfgDir)) System.IO.Directory.CreateDirectory(cfgDir);
            }
            catch { }
            return dataPath;
        }

        public const string SETTINGS_STUDIO_FEATURE_NAME = "Settings & Relay Studio (Ports, Tokens, Cooldowns, Heartbeat)";

        /// <summary>
        /// Enforces strict subset cascade invariant: Web ⊂ Mini ⊂ Desk
        /// plus anti-lockout guard: Settings &amp; Relay Studio stays ON for Full Desk.
        /// </summary>
        public static void ApplyTierCascade(TierFeatureEntry entry, string changedTier, bool newValue)
        {
            if (entry == null) return;
            string t = (changedTier ?? "").ToLowerInvariant();
            bool isAntiLockout = string.Equals(entry.Name, SETTINGS_STUDIO_FEATURE_NAME, StringComparison.OrdinalIgnoreCase);
            if (t == "web")
            {
                entry.Web = newValue;
                if (newValue) { entry.Mini = true; entry.Desk = true; }
            }
            else if (t == "mini")
            {
                entry.Mini = newValue;
                if (newValue) entry.Desk = true;
                else entry.Web = false;
            }
            else if (t == "desk")
            {
                entry.Desk = isAntiLockout ? true : newValue;
                if (!entry.Desk) { entry.Mini = false; entry.Web = false; }
            }
            if (isAntiLockout) entry.Desk = true;
        }

        public static List<TierFeatureEntry> LoadTierFeatureEntries()
        {
            List<TierFeatureEntry> entries = new List<TierFeatureEntry>();
            try
            {
                string regPath = GetRegistryPath();
                if (!System.IO.File.Exists(regPath)) return entries;
                string raw = System.IO.File.ReadAllText(regPath);
                var ser = new System.Web.Script.Serialization.JavaScriptSerializer();
                var root = ser.Deserialize<Dictionary<string, object>>(raw);
                if (root == null || !root.ContainsKey("features")) return entries;
                var list = root["features"] as System.Collections.ArrayList;
                if (list == null) return entries;
                foreach (object itemObj in list)
                {
                    var item = itemObj as Dictionary<string, object>;
                    if (item == null || !item.ContainsKey("name")) continue;
                    entries.Add(new TierFeatureEntry
                    {
                        Group = item.ContainsKey("group") ? Convert.ToString(item["group"]) : "General",
                        Icon = item.ContainsKey("icon") ? Convert.ToString(item["icon"]) : "•",
                        Name = Convert.ToString(item["name"]),
                        Web = item.ContainsKey("web") && Convert.ToBoolean(item["web"]),
                        Mini = item.ContainsKey("mini") && Convert.ToBoolean(item["mini"]),
                        Desk = item.ContainsKey("desk") && Convert.ToBoolean(item["desk"]),
                        Mitigation = item.ContainsKey("mitigation") ? Convert.ToString(item["mitigation"]) : ""
                    });
                }
            }
            catch { }
            return entries;
        }

        public static bool SaveTierFeatureEntries(List<TierFeatureEntry> updatedEntries)
        {
            try
            {
                string regPath = GetRegistryPath();
                if (!System.IO.File.Exists(regPath) || updatedEntries == null) return false;
                var ser = new System.Web.Script.Serialization.JavaScriptSerializer();
                var root = ser.Deserialize<Dictionary<string, object>>(System.IO.File.ReadAllText(regPath));
                if (root == null || !root.ContainsKey("features")) return false;
                var list = root["features"] as System.Collections.ArrayList;
                if (list == null) return false;
                var byName = new Dictionary<string, TierFeatureEntry>(StringComparer.OrdinalIgnoreCase);
                foreach (var e in updatedEntries) if (e != null && !string.IsNullOrEmpty(e.Name)) byName[e.Name] = e;
                foreach (object itemObj in list)
                {
                    var item = itemObj as Dictionary<string, object>;
                    if (item == null || !item.ContainsKey("name")) continue;
                    TierFeatureEntry patch;
                    if (byName.TryGetValue(Convert.ToString(item["name"]), out patch))
                    {
                        bool w = patch.Web, m = patch.Mini, d = patch.Desk;
                        if (string.Equals(patch.Name, SETTINGS_STUDIO_FEATURE_NAME, StringComparison.OrdinalIgnoreCase)) d = true;
                        if (w) { m = true; d = true; }
                        else if (m) { d = true; }
                        item["web"] = w;
                        item["mini"] = m;
                        item["desk"] = d;
                    }
                }
                string dir = System.IO.Path.GetDirectoryName(regPath);
                if (!string.IsNullOrEmpty(dir) && !System.IO.Directory.Exists(dir)) System.IO.Directory.CreateDirectory(dir);
                string tmpPath = regPath + ".tmp";
                System.IO.File.WriteAllText(tmpPath, ser.Serialize(root));
                if (System.IO.File.Exists(regPath)) System.IO.File.Replace(tmpPath, regPath, null);
                else System.IO.File.Move(tmpPath, regPath);
                _registryLastWriteUtc = DateTime.MinValue;
                _registryCache.Clear();
                EnsureRegistryLoaded();
                return true;
            }
            catch { return false; }
        }

        private static string MapActionIdToRegistryName(string actionId)
        {
            switch ((actionId ?? "").ToLowerInvariant())
            {
                case "diagnostics": return "Session Telemetry HUD (RTT, FPS, Relay)";
                case "favorite": return "Add to Favorites / Address Book";
                case "refresh_keyframe": return "Refresh Stream / Request Keyframe";
                case "display": return "Monitor Switch (1 / 2 / 3 / All)";
                case "view_mode": return "Live Viewport & Scaling (SmartFit / 1:1 / Stretch)";
                case "clipboard": return "Bi-Directional Clipboard Sync";
                case "chat": return "In-Session Chat";
                case "whiteboard": return "Whiteboard Annotation Pen";
                case "privacy": return "Privacy Mode (Blank Host Physical Screen)";
                case "files": return "File Transfer (Quick Trigger in Mini / Dual-Pane in Desk)";
                case "switch_sides": return "Swap Sides (Desk1 Host ⇄ Desk2 Client)";
                case "screenshot": return "Screenshot to Disk & Clipboard";
                case "block_input": return "Block / Unblock Remote Physical Input";
                case "loopback_shield": return "Loopback / Anti-Recursion Mirror Shield";
                case "actions": return "Actions Menu (Ctrl+Alt+Del, Lock, TaskMgr, Cmd, Restart)";
                case "keyboard": return "Keyboard Menu (Win, Alt+Tab, Alt+F4, Paste Keys, Scancodes)";
                case "record": return "Record Session Video (PRO)";
                case "menu": return "Session Options & Clean Disconnect";
                case "elevation": return "Remote UAC / Process Elevation";
                default: return null;
            }
        }

        private static void EnsureRegistryLoaded()
        {
            try
            {
                string regPath = GetRegistryPath();
                if (!System.IO.File.Exists(regPath)) return;
                DateTime mtime = System.IO.File.GetLastWriteTimeUtc(regPath);
                if (mtime == _registryLastWriteUtc && _registryCache.Count > 0) return;
                string raw = System.IO.File.ReadAllText(regPath);
                var ser = new System.Web.Script.Serialization.JavaScriptSerializer();
                var root = ser.Deserialize<Dictionary<string, object>>(raw);
                if (root == null || !root.ContainsKey("features")) return;
                var list = root["features"] as System.Collections.ArrayList;
                if (list == null) return;
                var map = new Dictionary<string, bool[]>(StringComparer.OrdinalIgnoreCase);
                foreach (object itemObj in list)
                {
                    var item = itemObj as Dictionary<string, object>;
                    if (item == null || !item.ContainsKey("name")) continue;
                    string name = Convert.ToString(item["name"]);
                    bool w = item.ContainsKey("web") && Convert.ToBoolean(item["web"]);
                    bool m = item.ContainsKey("mini") && Convert.ToBoolean(item["mini"]);
                    bool d = item.ContainsKey("desk") && Convert.ToBoolean(item["desk"]);
                    map[name] = new bool[] { w, m, d };
                }
                _registryCache = map;
                _registryLastWriteUtc = mtime;
            }
            catch { }
        }

        /// <summary>
        /// Checks live config/tier-features-registry.json ticks for any feature by registry name.
        /// Enforces anti-lockout guard on Settings &amp; Relay Studio for Full Desk.
        /// </summary>
        public static bool IsFeatureEnabledForTier(string registryName, TierCapability targetTier, bool defaultEnabled = true)
        {
            if (targetTier == TierCapability.Desk &&
                string.Equals(registryName, SETTINGS_STUDIO_FEATURE_NAME, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            EnsureRegistryLoaded();
            bool[] flags;
            if (!string.IsNullOrEmpty(registryName) && _registryCache.TryGetValue(registryName, out flags) && flags.Length == 3)
            {
                if (targetTier == TierCapability.Web) return flags[0];
                if (targetTier == TierCapability.Mini) return flags[1];
                return flags[2];
            }
            return defaultEnabled;
        }

        /// <summary>
        /// Checks live config/tier-features-registry.json ticks; falls back to MinTier default if missing.
        /// </summary>
        public static bool IsActionEnabledForTier(string actionId, TierCapability targetTier, TierCapability defaultMinTier)
        {
            string regName = MapActionIdToRegistryName(actionId);
            return IsFeatureEnabledForTier(regName, targetTier, defaultMinTier <= targetTier);
        }

        /// <summary>
        /// Single canonical builder producing tier-filtered toolbar buttons from GetCanonicalActions().
        /// Honors live Admin Features Matrix ticks (config/tier-features-registry.json) with MinTier fallback.
        /// </summary>
        public static Dictionary<string, Button> BuildToolbarButtonsForTier(
            MainForm mainForm,
            Control ownerForm,
            TierCapability maxTier,
            FlowLayoutPanel targetPanel,
            ToolTip toolTip,
            bool compactIcons,
            Dictionary<Button, Color> accentRegistry = null)
        {
            Dictionary<string, Button> created = new Dictionary<string, Button>();
            if (targetPanel == null) return created;
            foreach (DeskActionDescriptor desc in GetCanonicalActions(mainForm, ownerForm))
            {
                if (!IsActionEnabledForTier(desc.Id, maxTier, desc.MinTier)) continue;
                DeskActionDescriptor captured = desc;
                string btnText = compactIcons ? desc.Icon : (string.IsNullOrEmpty(desc.Label) ? desc.Icon : (desc.Icon.Contains(" ") ? desc.Icon : (desc.Icon + " " + desc.Label)));
                Button btn = new Button
                {
                    Text = btnText,
                    AutoSize = !compactIcons,
                    Height = compactIcons ? 28 : 26,
                    FlatStyle = FlatStyle.Flat,
                    Font = new Font(compactIcons ? "Segoe UI Emoji" : "Segoe UI", compactIcons ? 9.5f : 8f, FontStyle.Bold),
                    Cursor = Cursors.Hand,
                    Margin = compactIcons ? new Padding(2, 4, 2, 4) : new Padding(0, 2, 4, 2),
                    TextAlign = ContentAlignment.MiddleCenter,
                    Tag = captured.Id
                };
                if (compactIcons) btn.Size = new Size(desc.MiniWidth > 0 ? desc.MiniWidth : 32, 28);
                btn.FlatAppearance.BorderSize = 1;
                StyleColorfulActionButton(btn, desc.AccentColor);
                if (toolTip != null && !string.IsNullOrEmpty(desc.Tooltip)) toolTip.SetToolTip(btn, desc.Tooltip);
                btn.Click += (s, e) => { if (captured.OnClick != null) captured.OnClick(btn, ownerForm); };
                if (accentRegistry != null) accentRegistry[btn] = desc.AccentColor;
                targetPanel.Controls.Add(btn);
                created[desc.Id] = btn;
            }
            return created;
        }

        /// <summary>
        /// Single canonical Profile / Account dropdown menu shared by Full Desk and Mini Desk (OOPS/MVC SSOT).
        /// Honors Feature Matrix gating on Address Book / Fleet and escapes '&amp;' mnemonics properly.
        /// </summary>
        public static ContextMenuStrip BuildProfileMenu(MainForm mainForm, IWin32Window owner, bool isMini, Action onOpenFullConsole = null)
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            if (mainForm == null) return menu;
            if (isMini)
            {
                menu.Items.Add("📋 Connect Detail (Full Console)", null, (s, e) => {
                    if (onOpenFullConsole != null) onOpenFullConsole();
                    else mainForm.ShowFullConsole();
                });
            }
            else
            {
                menu.Items.Add("📱 Switch to Mini Desk", null, (s, e) => mainForm.ShowMiniDesk());
            }
            if (IsFeatureEnabledForTier("Fleet / Address Book Manager", TierCapability.Desk))
            {
                menu.Items.Add("🗄️ Address Book / Fleet", null, (s, e) => { mainForm.ShowFullConsole(); mainForm.SwitchToTab("Fleet"); });
            }
            menu.Items.Add("⚙️ Settings Studio", null, (s, e) => { mainForm.ShowFullConsole(); mainForm.SwitchToTab("Settings"); });
            if (!isMini)
            {
                menu.Items.Add("🎛️ Feature Matrix (Web ⊂ Mini ⊂ Desk)", null, (s, e) => {
                    mainForm.ShowFullConsole();
                    mainForm.SwitchToTab("Settings");
                    mainForm.OpenFeatureMatrixPanel();
                });
            }
            menu.Items.Add("🔄 Check for Updates...", null, (s, e) => mainForm.CheckForUpdates(false));
            menu.Items.Add("📦 Install to User Folder...", null, (s, e) => mainForm.InstallToUserFolder());
            menu.Items.Add("⚖️ License && Disclaimer", null, (s, e) => mainForm.ShowLicenseAndDisclaimerDialog(owner));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("❌ Exit Application", null, (s, e) => Application.Exit());
            return menu;
        }
    }
}
