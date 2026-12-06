// ==============================================================================
// [Variables]            : _instance, _cachedIdentity, _identityLock
// [Constants]            : IDENTITY_FILE_NAME ("local_desk_identity.json"), MIN_9_DIGIT (100000000L), SPAN_9_DIGIT (900000000L)
// [Dependencies]         : System, System.IO, System.Net.NetworkInformation, System.Security.Cryptography, System.Text, System.Text.RegularExpressions, Microsoft.Win32, System.Web.Script.Serialization
// [Integration Points]   : MainForm.cs, MainForm.ConsoleView.cs, LanDiscoveryEngine.cs, EmbeddedRelayServer.cs
// [Hardcode to Valuebase]: Dynamic hardware fingerprint (MachineGuid + MAC + MachineName + ProcessorCount); zero hardcoded Desk IDs
// [Optimized Performance]: Cached identity object; SHA-256 deterministic hashing; O(1) normalization & formatting
// ==============================================================================

using System;
using System.Collections.Generic;
using System.IO;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace JDroidXDesk.Native
{
    public sealed class DeskIdentityInfo
    {
        public string DeskId { get; set; }
        public string CleanDeskId { get; set; }
        public string Passcode { get; set; }
        public string MachineName { get; set; }
    }

    /// <summary>
    /// Senior Dynamic OOPS Single Source of Truth (SSOT) for Desk Identity,
    /// Hardware Fingerprinting, Normalization, Formatting, and Validation.
    /// </summary>
    public sealed class DeskIdentityService
    {
        private static readonly DeskIdentityService _instance = new DeskIdentityService();
        public static DeskIdentityService Instance { get { return _instance; } }

        private const string IDENTITY_FILE_NAME = "local_desk_identity.json";
        private const long MIN_9_DIGIT = 100000000L;
        private const long SPAN_9_DIGIT = 900000000L;

        private readonly object _identityLock = new object();
        private DeskIdentityInfo _cachedIdentity = null;

        private DeskIdentityService()
        {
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
            string clean = NormalizeId(rawId);
            if (clean.Length == 9 && !clean.Contains("."))
            {
                return string.Format("{0}-{1}-{2}", clean.Substring(0, 3), clean.Substring(3, 3), clean.Substring(6, 3));
            }
            return string.IsNullOrWhiteSpace(rawId) ? "" : rawId.Trim();
        }

        public bool IsValidDeskId(string rawId)
        {
            if (string.IsNullOrWhiteSpace(rawId)) return false;
            string trimmed = rawId.Trim();
            if (trimmed.Contains(".")) return true; // Direct IP/host endpoint
            string clean = NormalizeId(trimmed);
            return clean.Length == 9;
        }

        public bool IsSelfId(string targetId, string hostId)
        {
            string cTarget = NormalizeId(targetId);
            string cHost = NormalizeId(hostId);
            return !string.IsNullOrEmpty(cTarget) && string.Equals(cTarget, cHost, StringComparison.OrdinalIgnoreCase);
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
                string uniquePass = "";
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
                                if (dict.ContainsKey("deskId") && dict["deskId"] != null) uniqueId = FormatId(dict["deskId"].ToString());
                                if (dict.ContainsKey("passcode") && dict["passcode"] != null) uniquePass = dict["passcode"].ToString().Trim();
                            }
                        }
                    }
                    catch { }
                }

                if (!fileMatchesCurrentMachine || !IsValidDeskId(uniqueId))
                {
                    uniqueId = GenerateMachineDeskId();
                }
                if (!fileMatchesCurrentMachine || string.IsNullOrEmpty(uniquePass))
                {
                    uniquePass = GenerateMachinePasscode();
                }

                try
                {
                    string idJson = string.Format(
                        "{{\"deskId\":\"{0}\",\"passcode\":\"{1}\",\"machineName\":\"{2}\",\"updatedAt\":\"{3}\"}}",
                        uniqueId, uniquePass, currentMachine, DateTime.UtcNow.ToString("o"));
                    File.WriteAllText(idFile, idJson);
                }
                catch { }

                _cachedIdentity = new DeskIdentityInfo
                {
                    DeskId = uniqueId,
                    CleanDeskId = NormalizeId(uniqueId),
                    Passcode = uniquePass,
                    MachineName = currentMachine
                };
                return _cachedIdentity;
            }
        }

        public string GenerateMachineDeskId()
        {
            try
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
