// ==============================================================================
// [Variables]            : _instance, _cachedIdentity, _identityLock, _cachedZone
// [Constants]            : IDENTITY_FILE_NAME, JDX_PREFIX, MIN_9_DIGIT, SPAN_9_DIGIT
// [Dependencies]         : System, System.IO, System.Net.NetworkInformation, System.Security.Cryptography, System.Text, System.Text.RegularExpressions, Microsoft.Win32, System.Web.Script.Serialization, System.Diagnostics
// [Integration Points]   : MainForm.cs, MainForm.ConsoleView.cs, LanDiscoveryEngine.cs, EmbeddedRelayServer.cs
// [Hardcode to Valuebase]: Dynamic hardware fingerprint + 12-digit JDX-###-###-###-### codec + WiFi/Gateway Zone
// [Optimized Performance]: Cached identity object; SHA-256 + weighted mod-10 check digit; O(1) normalization & formatting
// ==============================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace JDroidXDesk.Native
{
    public sealed class NetworkZoneInfo
    {
        public string ZoneId { get; set; }
        public string Ssid { get; set; }
        public string BssidHash { get; set; }
        public string GatewayMacHash { get; set; }
        public string Subnet { get; set; }
        public string LocalIp { get; set; }
        public string ConnectionCode { get; set; }
        public string ConnectionLabel { get; set; }
    }

    public sealed class DeskIdentityInfo
    {
        public string DeskId { get; set; }
        public string CleanDeskId { get; set; }
        public string LegacyDeskId { get; set; }
        public string CleanLegacyDeskId { get; set; }
        public string Passcode { get; set; }
        public string MachineName { get; set; }
        public string DeviceTypeCode { get; set; }
        public string DeviceTypeLabel { get; set; }
        public string LocationTag { get; set; }
        public string TrustGroup { get; set; }
        public NetworkZoneInfo Zone { get; set; }
    }

    /// <summary>
    /// Senior Dynamic OOPS Single Source of Truth (SSOT) for 12-Digit JDX Desk Identity,
    /// Legacy 9-Digit Alias, Hardware Fingerprinting, Device Taxonomy, and WiFi Zone Detection.
    /// </summary>
    public sealed class DeskIdentityService
    {
        private static readonly DeskIdentityService _instance = new DeskIdentityService();
        public static DeskIdentityService Instance { get { return _instance; } }

        private const string IDENTITY_FILE_NAME = "local_desk_identity.json";
        private const string JDX_PREFIX = "JDX-";
        private const long MIN_9_DIGIT = 100000000L;
        private const long SPAN_9_DIGIT = 900000000L;

        private readonly object _identityLock = new object();
        private DeskIdentityInfo _cachedIdentity = null;
        private NetworkZoneInfo _cachedZone = null;
        private DateTime _cachedZoneAt = DateTime.MinValue;

        private DeskIdentityService()
        {
        }

        public string ComputeCheckDigit(string digits11)
        {
            if (string.IsNullOrEmpty(digits11) || digits11.Length != 11) return "0";
            int[] weights = { 3, 1, 7, 3, 1, 7, 3, 1, 7, 3, 1 };
            int sum = 0;
            for (int i = 0; i < 11; i++)
            {
                int d;
                if (!int.TryParse(digits11[i].ToString(), out d)) return "0";
                sum += d * weights[i];
            }
            return ((10 - (sum % 10)) % 10).ToString();
        }

        public string NormalizeId(string rawId)
        {
            if (string.IsNullOrWhiteSpace(rawId)) return "";
            string trimmed = rawId.Trim();
            if (trimmed.Contains(".")) return trimmed; // Direct IP/endpoint
            return Regex.Replace(trimmed, @"[^\d]", "");
        }

        public string FormatId(string rawId)
        {
            if (string.IsNullOrWhiteSpace(rawId)) return "";
            string trimmed = rawId.Trim();
            if (trimmed.Contains(".")) return trimmed;
            string clean = NormalizeId(trimmed);
            if (clean.Length == 12)
            {
                return string.Format("{0}{1}-{2}-{3}-{4}",
                    JDX_PREFIX, clean.Substring(0, 3), clean.Substring(3, 3), clean.Substring(6, 3), clean.Substring(9, 3));
            }
            if (clean.Length == 9)
            {
                return string.Format("{0}{1}-{2}-{3}", JDX_PREFIX, clean.Substring(0, 3), clean.Substring(3, 3), clean.Substring(6, 3));
            }
            return trimmed;
        }

        /// <summary>
        /// Progressive live-typing formatter for Partner Desk ID inputs (supports 12-digit JDX-###-###-###-### and 9-digit legacy).
        /// Auto-prefixes JDX- when digits are entered without prefix; preserves direct IPs/hostnames.
        /// </summary>
        public string FormatInputDeskId(string rawInput)
        {
            if (string.IsNullOrWhiteSpace(rawInput)) return "";
            string trimmed = rawInput.Trim();
            string upper = trimmed.ToUpperInvariant();
            if (trimmed.Contains(".") || trimmed.Contains(":") || trimmed.Contains("/") || upper.StartsWith("HTTP") || upper.Contains("LOCALHOST"))
            {
                return trimmed;
            }
            // Only auto-prefix JDX- when input starts with digits or J/JD/JDX/JX/JXD;
            // preserve hostnames like "localhost" or "pc1" mid-typing.
            if (!Regex.IsMatch(upper, @"^(\d|J(D|DX|X|XD)?([-\s\d]|$))"))
            {
                return trimmed;
            }
            string digits = Regex.Replace(upper, @"[^\d]", "");
            if (digits.Length == 0)
            {
                string compact = upper.Replace("-", "").Replace(" ", "");
                return Regex.IsMatch(compact, @"^J(D|DX|X|XD)?$") ? upper : "";
            }
            if (digits.Length > 12) digits = digits.Substring(0, 12);

            System.Text.StringBuilder sb = new System.Text.StringBuilder(JDX_PREFIX);
            for (int i = 0; i < digits.Length; i++)
            {
                if (i > 0 && i % 3 == 0) sb.Append('-');
                sb.Append(digits[i]);
            }
            return sb.ToString();
        }

        public bool IsValidDeskId(string rawId)
        {
            if (string.IsNullOrWhiteSpace(rawId)) return false;
            string trimmed = rawId.Trim();
            if (trimmed.Contains(".")) return true; // Direct IP/host endpoint
            string clean = NormalizeId(trimmed);
            if (clean.Length == 9) return true;
            if (clean.Length == 12)
            {
                return ComputeCheckDigit(clean.Substring(0, 11)) == clean.Substring(11, 1);
            }
            return false;
        }

        public bool IsSelfId(string targetId, string hostId, string legacyHostId = "")
        {
            string cTarget = NormalizeId(targetId);
            if (string.IsNullOrEmpty(cTarget)) return false;
            string cHost = NormalizeId(hostId);
            string cLegacy = NormalizeId(legacyHostId);
            return (!string.IsNullOrEmpty(cHost) && string.Equals(cTarget, cHost, StringComparison.OrdinalIgnoreCase)) ||
                   (!string.IsNullOrEmpty(cLegacy) && string.Equals(cTarget, cLegacy, StringComparison.OrdinalIgnoreCase));
        }

        public static string GetDeviceTypeLabel(string code)
        {
            switch (code)
            {
                case "01": return "Desktop";
                case "02": return "Laptop";
                case "03": return "Mobile";
                case "04": return "Tablet";
                case "05": return "Smart TV / Display";
                case "06": return "Server / VM";
                case "07": return "SBC / IoT";
                case "08": return "Kiosk / POS";
                case "09": return "Browser / PWA";
                default: return "Other";
            }
        }

        public string DetectDeviceTypeCode()
        {
            string host = Environment.MachineName.ToUpperInvariant();
            if (host.Contains("SRV") || host.Contains("SERVER") || host.Contains("VM")) return "06";
            if (host.Contains("KIOSK") || host.Contains("POS")) return "08";
            try
            {
                var pwr = System.Windows.Forms.SystemInformation.PowerStatus;
                if (pwr != null && pwr.BatteryChargeStatus != System.Windows.Forms.BatteryChargeStatus.NoSystemBattery)
                {
                    return "02"; // Laptop
                }
            }
            catch { }
            return "01"; // Desktop
        }

        public string DetectRegionCode()
        {
            try
            {
                string tz = TimeZoneInfo.Local.Id ?? "";
                if (tz.IndexOf("India", StringComparison.OrdinalIgnoreCase) >= 0) return "1";
                if (tz.IndexOf("Tokyo", StringComparison.OrdinalIgnoreCase) >= 0 || tz.IndexOf("Singapore", StringComparison.OrdinalIgnoreCase) >= 0 || tz.IndexOf("China", StringComparison.OrdinalIgnoreCase) >= 0) return "2";
                if (tz.IndexOf("Europe", StringComparison.OrdinalIgnoreCase) >= 0 || tz.IndexOf("GMT", StringComparison.OrdinalIgnoreCase) >= 0 || tz.IndexOf("W. Europe", StringComparison.OrdinalIgnoreCase) >= 0) return "3";
                if (tz.IndexOf("Eastern", StringComparison.OrdinalIgnoreCase) >= 0 || tz.IndexOf("Pacific", StringComparison.OrdinalIgnoreCase) >= 0 || tz.IndexOf("Central", StringComparison.OrdinalIgnoreCase) >= 0) return "4";
            }
            catch { }
            return "9";
        }

        public NetworkZoneInfo GetNetworkZoneInfo(bool forceRefresh = false)
        {
            if (!forceRefresh && _cachedZone != null && (DateTime.UtcNow - _cachedZoneAt).TotalSeconds < 15)
            {
                return _cachedZone;
            }

            string localIp = LanDiscoveryEngine.GetPrimaryLocalIp();
            string subnet = "127.0.0.0/8";
            if (!string.IsNullOrEmpty(localIp) && localIp.Contains("."))
            {
                string[] parts = localIp.Split('.');
                if (parts.Length == 4) subnet = parts[0] + "." + parts[1] + "." + parts[2] + ".0/24";
            }

            string ssid = "";
            string bssid = "";
            string connCode = "2"; // Ethernet default

            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus == OperationalStatus.Up &&
                        ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
                    {
                        connCode = "1";
                        break;
                    }
                }
            }
            catch { }

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("netsh", "wlan show interfaces")
                {
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using (Process p = Process.Start(psi))
                {
                    string outStr = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(1000);
                    Match sm = Regex.Match(outStr, @"^\s*SSID\s*:\s*(.+)$", RegexOptions.Multiline);
                    Match bm = Regex.Match(outStr, @"^\s*(?:AP\s*)?BSSID\s*:\s*([0-9a-fA-F:.-]+)", RegexOptions.Multiline);
                    if (sm.Success)
                    {
                        ssid = sm.Groups[1].Value.Trim();
                        connCode = "1";
                    }
                    if (bm.Success) bssid = bm.Groups[1].Value.Trim().ToLowerInvariant();
                }
            }
            catch { }

            string gatewayMac = "";
            try
            {
                string gwIp = subnet.EndsWith("0/24") ? subnet.Substring(0, subnet.Length - 4) + "1" : "";
                ProcessStartInfo rPsi = new ProcessStartInfo("route", "print 0.0.0.0")
                {
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using (Process rp = Process.Start(rPsi))
                {
                    string rOut = rp.StandardOutput.ReadToEnd();
                    rp.WaitForExit(1000);
                    Match rm = Regex.Match(rOut, @"0\.0\.0\.0\s+0\.0\.0\.0\s+(\d+\.\d+\.\d+\.\d+)");
                    if (rm.Success) gwIp = rm.Groups[1].Value.Trim();
                }
                if (!string.IsNullOrEmpty(gwIp))
                {
                    ProcessStartInfo aPsi = new ProcessStartInfo("arp", "-a")
                    {
                        RedirectStandardOutput = true,
                        UseShellExecute = false,
                        CreateNoWindow = true
                    };
                    using (Process ap = Process.Start(aPsi))
                    {
                        string aOut = ap.StandardOutput.ReadToEnd();
                        ap.WaitForExit(1000);
                        Match am = Regex.Match(aOut, @"^\s*" + Regex.Escape(gwIp) + @"\s+([0-9a-fA-F-]{17})", RegexOptions.Multiline);
                        if (am.Success) gatewayMac = am.Groups[1].Value.ToLowerInvariant();
                    }
                }
            }
            catch { }

            var zoneParts = new List<string>();
            if (!string.IsNullOrEmpty(ssid)) zoneParts.Add(ssid);
            if (!string.IsNullOrEmpty(bssid)) zoneParts.Add(bssid);
            if (!string.IsNullOrEmpty(gatewayMac)) zoneParts.Add(gatewayMac);
            if (!string.IsNullOrEmpty(subnet)) zoneParts.Add(subnet);
            string zoneSeed = zoneParts.Count > 0 ? string.Join("|", zoneParts.ToArray()) : subnet;
            string zoneId = "ZONE-" + Sha256Hex(zoneSeed).Substring(0, 8).ToUpperInvariant();

            _cachedZone = new NetworkZoneInfo
            {
                ZoneId = zoneId,
                Ssid = string.IsNullOrEmpty(ssid) ? (connCode == "1" ? "WiFi-LAN" : "Wired-LAN") : ssid,
                BssidHash = string.IsNullOrEmpty(bssid) ? "" : Sha256Hex(bssid).Substring(0, 10),
                GatewayMacHash = string.IsNullOrEmpty(gatewayMac) ? "" : Sha256Hex(gatewayMac).Substring(0, 10),
                Subnet = subnet,
                LocalIp = localIp,
                ConnectionCode = connCode,
                ConnectionLabel = connCode == "1" ? "WiFi LAN" : "Ethernet LAN"
            };
            _cachedZoneAt = DateTime.UtcNow;
            return _cachedZone;
        }

        private static string Sha256Hex(string input)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(input ?? ""));
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        public DeskIdentityInfo GetOrCreateIdentity(string baseDirectory = null)
        {
            lock (_identityLock)
            {
                if (_cachedIdentity != null) return _cachedIdentity;

                string dir = string.IsNullOrEmpty(baseDirectory) ? AppDomain.CurrentDomain.BaseDirectory : baseDirectory;
                string idFile = Path.Combine(dir, IDENTITY_FILE_NAME);
                string currentMachine = Environment.MachineName;

                string uniqueId = "";
                string legacyId = "";
                string uniquePass = "";
                string devTypeCode = "";
                string locationTag = "";
                string trustGroup = "Personal";
                bool fileMatchesCurrentMachine = false;

                if (File.Exists(idFile))
                {
                    try
                    {
                        string rawJson = File.ReadAllText(idFile);
                        var dict = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(rawJson);
                        if (dict != null)
                        {
                            string fileMachine = (dict.ContainsKey("machineName") && dict["machineName"] != null)
                                ? dict["machineName"].ToString().Trim()
                                : "";
                            if (string.IsNullOrEmpty(fileMachine) || string.Equals(fileMachine, currentMachine, StringComparison.OrdinalIgnoreCase))
                            {
                                fileMatchesCurrentMachine = true;
                                if (dict.ContainsKey("deskId") && dict["deskId"] != null)
                                {
                                    string f = FormatId(dict["deskId"].ToString());
                                    string n = NormalizeId(f);
                                    if (n.Length == 12 && IsValidDeskId(f)) uniqueId = f;
                                    else if (n.Length == 9) legacyId = f;
                                }
                                if (dict.ContainsKey("legacyDeskId") && dict["legacyDeskId"] != null) legacyId = FormatId(dict["legacyDeskId"].ToString());
                                if (dict.ContainsKey("passcode") && dict["passcode"] != null) uniquePass = dict["passcode"].ToString().Trim();
                                if (dict.ContainsKey("deviceTypeCode") && dict["deviceTypeCode"] != null) devTypeCode = dict["deviceTypeCode"].ToString().Trim();
                                if (dict.ContainsKey("locationTag") && dict["locationTag"] != null) locationTag = dict["locationTag"].ToString().Trim();
                                if (dict.ContainsKey("trustGroup") && dict["trustGroup"] != null) trustGroup = dict["trustGroup"].ToString().Trim();
                            }
                        }
                    }
                    catch { }
                }

                NetworkZoneInfo zone = GetNetworkZoneInfo();
                if (string.IsNullOrEmpty(devTypeCode)) devTypeCode = DetectDeviceTypeCode();
                if (!fileMatchesCurrentMachine || string.IsNullOrEmpty(legacyId)) legacyId = GenerateMachineDeskId();
                if (!fileMatchesCurrentMachine || !IsValidDeskId(uniqueId)) uniqueId = GenerateStructuredJdxId(devTypeCode, zone.ConnectionCode);
                if (!fileMatchesCurrentMachine || string.IsNullOrEmpty(uniquePass)) uniquePass = GenerateMachinePasscode();
                if (string.IsNullOrEmpty(locationTag)) locationTag = zone.Ssid;

                try
                {
                    var payload = new Dictionary<string, object>
                    {
                        { "deskId", uniqueId },
                        { "legacyDeskId", legacyId },
                        { "passcode", uniquePass },
                        { "machineName", currentMachine },
                        { "deviceTypeCode", devTypeCode },
                        { "locationTag", locationTag },
                        { "trustGroup", trustGroup },
                        { "updatedAt", DateTime.UtcNow.ToString("o") }
                    };
                    File.WriteAllText(idFile, new JavaScriptSerializer().Serialize(payload));
                }
                catch { }

                _cachedIdentity = new DeskIdentityInfo
                {
                    DeskId = uniqueId,
                    CleanDeskId = NormalizeId(uniqueId),
                    LegacyDeskId = legacyId,
                    CleanLegacyDeskId = NormalizeId(legacyId),
                    Passcode = uniquePass,
                    MachineName = currentMachine,
                    DeviceTypeCode = devTypeCode,
                    DeviceTypeLabel = GetDeviceTypeLabel(devTypeCode),
                    LocationTag = locationTag,
                    TrustGroup = trustGroup,
                    Zone = zone
                };
                return _cachedIdentity;
            }
        }

        public string GenerateStructuredJdxId(string deviceTypeCode = null, string connectionCode = "1", string tierCode = "3")
        {
            string region = DetectRegionCode();
            string dev = string.IsNullOrEmpty(deviceTypeCode) ? DetectDeviceTypeCode() : deviceTypeCode;
            string conn = string.IsNullOrEmpty(connectionCode) ? "1" : connectionCode;
            string osCode = "1"; // Windows

            string seed = GetHardwareSeed() + "_JDX12";
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(seed));
                uint num = BitConverter.ToUInt32(hash, 0);
                long serial5 = 10000L + (long)(num % 90000L);
                string digits11 = region + dev + conn + osCode + tierCode + serial5.ToString();
                string check = ComputeCheckDigit(digits11);
                return FormatId(digits11 + check);
            }
        }

        private string GetHardwareSeed()
        {
            string machineGuid = "";
            try
            {
                using (RegistryKey rk = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography"))
                {
                    if (rk != null)
                    {
                        object val = rk.GetValue("MachineGuid");
                        if (val != null) machineGuid = val.ToString().Trim();
                    }
                }
            }
            catch { }

            string mac = "";
            try
            {
                foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus == OperationalStatus.Up &&
                        nic.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                        nic.NetworkInterfaceType != NetworkInterfaceType.Tunnel)
                    {
                        mac = nic.GetPhysicalAddress().ToString();
                        if (!string.IsNullOrEmpty(mac)) break;
                    }
                }
            }
            catch { }

            string seed = machineGuid + "_" + mac + "_" + Environment.MachineName.ToUpperInvariant() + "_" + Environment.ProcessorCount;
            if (string.IsNullOrEmpty(machineGuid) && string.IsNullOrEmpty(mac))
            {
                seed = Environment.MachineName.ToUpperInvariant() + "_" + Environment.UserName.ToUpperInvariant();
            }
            return seed;
        }

        public string GenerateMachineDeskId()
        {
            try
            {
                string seed = GetHardwareSeed();
                using (SHA256 sha = SHA256.Create())
                {
                    byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(seed));
                    uint num = BitConverter.ToUInt32(hash, 0);
                    long id9 = MIN_9_DIGIT + (long)(num % SPAN_9_DIGIT);
                    return FormatId(id9.ToString());
                }
            }
            catch
            {
                using (SHA256 sha = SHA256.Create())
                {
                    byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(Environment.MachineName + "_" + Environment.UserName));
                    uint num = BitConverter.ToUInt32(hash, 0);
                    long fallbackId = MIN_9_DIGIT + (long)(num % SPAN_9_DIGIT);
                    return FormatId(fallbackId.ToString());
                }
            }
        }

        public string GenerateMachinePasscode()
        {
            try
            {
                string seed = Environment.MachineName.ToUpperInvariant() + "_JDX_PASS_V2";
                using (SHA256 sha = SHA256.Create())
                {
                    byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(seed));
                    uint num = BitConverter.ToUInt32(hash, 0);
                    long p = 100000L + (long)(num % 900000L);
                    string s = p.ToString();
                    return s.Substring(0, 3) + "-" + s.Substring(3, 3);
                }
            }
            catch
            {
                return "842-195";
            }
        }
    }
}
