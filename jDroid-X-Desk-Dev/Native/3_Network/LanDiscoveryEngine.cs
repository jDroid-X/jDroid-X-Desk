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
    public class DiscoveredDeskInfo
    {
        public string deskId { get; set; }
        public string formattedDeskId { get; set; }
        public string legacyDeskId { get; set; }
        public string endpoint { get; set; }
        public string ip { get; set; }
        public int port { get; set; }
        public string machineName { get; set; }
        public string tunnelUrl { get; set; }
        public string deviceTypeCode { get; set; }
        public string deviceTypeLabel { get; set; }
        public string connectionCode { get; set; }
        public string zoneId { get; set; }
        public string locationTag { get; set; }
        public string trustGroup { get; set; }
        public DateTime lastSeen { get; set; }
        public bool isOnline { get { return (DateTime.UtcNow - lastSeen).TotalSeconds < 15; } }
    }

    public class LanDiscoveryEngine
    {
        private static readonly LanDiscoveryEngine _instance = new LanDiscoveryEngine();
        public static LanDiscoveryEngine Instance { get { return _instance; } }

        private UdpClient _udpListener;
        private UdpClient _udpBroadcastSender;
        private Thread _broadcastThread;
        private Thread _listenThread;
        private volatile bool _isRunning = false;
        private int _discoveryPort = 8089;
        private string _localDeskId = "";
        private int _localHttpPort = 8088;

        private readonly Dictionary<string, DiscoveredDeskInfo> _discoveredDesks = new Dictionary<string, DiscoveredDeskInfo>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _discoveredEndpoints = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly object _lock = new object();

        public bool IsRunning { get { return _isRunning; } }
        public event Action<string> OnConnectSignalReceived;

        public void Start(string localDeskId, int localHttpPort = 8088, int discoveryPort = 8089)
        {
            if (!string.IsNullOrEmpty(localDeskId)) _localDeskId = localDeskId;
            if (localHttpPort > 0) _localHttpPort = localHttpPort;
            if (discoveryPort > 0) _discoveryPort = discoveryPort;
            if (_isRunning)
            {
                if (_listenThread == null || !_listenThread.IsAlive)
                {
                    try
                    {
                        _listenThread = new Thread(new ThreadStart(ListenLoop)) { IsBackground = true, Name = "jDroid-X-LanDiscovery-Listen" };
                        _listenThread.Start();
                    } catch { }
                }
                if (_broadcastThread == null || !_broadcastThread.IsAlive)
                {
                    try
                    {
                        _broadcastThread = new Thread(new ThreadStart(BroadcastLoop)) { IsBackground = true, Name = "jDroid-X-LanDiscovery-Broadcast" };
                        _broadcastThread.Start();
                    } catch { }
                }
                return;
            }
            _localDeskId = localDeskId ?? "";
            _localHttpPort = localHttpPort > 0 ? localHttpPort : 8088;
            _discoveryPort = discoveryPort > 0 ? discoveryPort : 8089;
            _isRunning = true;

            try
            {
                _udpListener = new UdpClient();
                _udpListener.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                _udpListener.Client.Bind(new IPEndPoint(IPAddress.Any, _discoveryPort));
                _udpListener.EnableBroadcast = true;

                _listenThread = new Thread(new ThreadStart(ListenLoop))
                {
                    IsBackground = true,
                    Name = "jDroid-X-LanDiscovery-Listen"
                };
                _listenThread.Start();
            }
            catch { }

            try
            {
                _udpBroadcastSender = new UdpClient();
                _udpBroadcastSender.EnableBroadcast = true;

                _broadcastThread = new Thread(new ThreadStart(BroadcastLoop))
                {
                    IsBackground = true,
                    Name = "jDroid-X-LanDiscovery-Broadcast"
                };
                _broadcastThread.Start();
            }
            catch { }
        }

        public void Stop()
        {
            _isRunning = false;
            try { if (_udpListener != null) _udpListener.Close(); } catch { }
            try { if (_udpBroadcastSender != null) _udpBroadcastSender.Close(); } catch { }
        }

        public void RegisterDiscoveredDesk(
            string deskId,
            string endpoint,
            string machineName = "",
            string tunnelUrl = "",
            string legacyDeskId = "",
            string deviceTypeCode = "01",
            string connectionCode = "1",
            string zoneId = "",
            string locationTag = "",
            string trustGroup = "Personal")
        {
            if (string.IsNullOrEmpty(deskId) || string.IsNullOrEmpty(endpoint)) return;
            bool isTunnelOnly = deskId.EndsWith("_tunnel", StringComparison.OrdinalIgnoreCase);
            string baseRawId = isTunnelOnly ? deskId.Substring(0, deskId.Length - "_tunnel".Length) : deskId;
            string cleanId = DeskIdentityService.Instance.NormalizeId(baseRawId);
            if (string.IsNullOrEmpty(cleanId)) return;
            string formattedId = DeskIdentityService.Instance.FormatId(baseRawId);
            string cleanLegacy = string.IsNullOrEmpty(legacyDeskId) ? "" : DeskIdentityService.Instance.NormalizeId(legacyDeskId);

            if (isTunnelOnly)
            {
                lock (_lock)
                {
                    _discoveredEndpoints[cleanId + "_tunnel"] = endpoint;
                    _discoveredEndpoints[formattedId + "_tunnel"] = endpoint;
                    if (!string.IsNullOrEmpty(cleanLegacy)) _discoveredEndpoints[cleanLegacy + "_tunnel"] = endpoint;
                    DiscoveredDeskInfo existing;
                    if (_discoveredDesks.TryGetValue(cleanId, out existing))
                    {
                        existing.tunnelUrl = endpoint;
                        existing.lastSeen = DateTime.UtcNow;
                    }
                }
                return;
            }

            string ip = "";
            int port = 8088;
            try
            {
                Uri u = new Uri(endpoint);
                ip = u.Host;
                port = u.Port;
            }
            catch { }

            lock (_lock)
            {
                _discoveredEndpoints[deskId] = endpoint;
                _discoveredEndpoints[cleanId] = endpoint;
                _discoveredEndpoints[formattedId] = endpoint;
                if (!string.IsNullOrEmpty(cleanLegacy))
                {
                    _discoveredEndpoints[cleanLegacy] = endpoint;
                    _discoveredEndpoints[DeskIdentityService.Instance.FormatId(cleanLegacy)] = endpoint;
                }

                DiscoveredDeskInfo info;
                if (!_discoveredDesks.TryGetValue(cleanId, out info))
                {
                    info = new DiscoveredDeskInfo();
                    _discoveredDesks[cleanId] = info;
                }
                info.deskId = cleanId;
                info.formattedDeskId = formattedId;
                info.legacyDeskId = string.IsNullOrEmpty(cleanLegacy) ? info.legacyDeskId : DeskIdentityService.Instance.FormatId(cleanLegacy);
                info.endpoint = endpoint;
                info.ip = ip;
                info.port = port;
                info.deviceTypeCode = string.IsNullOrEmpty(deviceTypeCode) ? "01" : deviceTypeCode;
                info.deviceTypeLabel = DeskIdentityService.GetDeviceTypeLabel(info.deviceTypeCode);
                info.connectionCode = string.IsNullOrEmpty(connectionCode) ? "1" : connectionCode;
                info.zoneId = zoneId ?? "";
                info.locationTag = string.IsNullOrEmpty(locationTag) ? "WiFi LAN" : locationTag;
                info.trustGroup = string.IsNullOrEmpty(trustGroup) ? "Personal" : trustGroup;
                if (!string.IsNullOrEmpty(machineName)) info.machineName = machineName;
                else if (string.IsNullOrEmpty(info.machineName)) info.machineName = "Remote Desk " + formattedId;
                if (!string.IsNullOrEmpty(tunnelUrl))
                {
                    info.tunnelUrl = tunnelUrl;
                    _discoveredEndpoints[cleanId + "_tunnel"] = tunnelUrl;
                    _discoveredEndpoints[formattedId + "_tunnel"] = tunnelUrl;
                }
                info.lastSeen = DateTime.UtcNow;
            }
        }

        public List<DiscoveredDeskInfo> GetDiscoveredDesks(bool includeHidden = false)
        {
            List<DiscoveredDeskInfo> list = new List<DiscoveredDeskInfo>();
            DateTime cutoff = DateTime.UtcNow.AddSeconds(-45);
            lock (_lock)
            {
                List<string> expiredKeys = new List<string>();
                foreach (var kvp in _discoveredDesks)
                {
                    if (kvp.Value.lastSeen < cutoff)
                    {
                        expiredKeys.Add(kvp.Key);
                    }
                    else if (includeHidden || !string.Equals(kvp.Value.trustGroup, "Public-Hidden", StringComparison.OrdinalIgnoreCase))
                    {
                        list.Add(new DiscoveredDeskInfo
                        {
                            deskId = kvp.Value.deskId,
                            formattedDeskId = kvp.Value.formattedDeskId,
                            legacyDeskId = kvp.Value.legacyDeskId,
                            endpoint = kvp.Value.endpoint,
                            ip = kvp.Value.ip,
                            port = kvp.Value.port,
                            machineName = kvp.Value.machineName,
                            tunnelUrl = kvp.Value.tunnelUrl,
                            deviceTypeCode = kvp.Value.deviceTypeCode,
                            deviceTypeLabel = kvp.Value.deviceTypeLabel,
                            connectionCode = kvp.Value.connectionCode,
                            zoneId = kvp.Value.zoneId,
                            locationTag = kvp.Value.locationTag,
                            trustGroup = kvp.Value.trustGroup,
                            lastSeen = kvp.Value.lastSeen
                        });
                    }
                }
                foreach (string k in expiredKeys)
                {
                    _discoveredDesks.Remove(k);
                }
            }
            return list;
        }

        public bool TryGetDeskEndpoint(string deskId, out string endpoint)
        {
            endpoint = null;
            if (string.IsNullOrEmpty(deskId)) return false;
            bool wantTunnel = deskId.EndsWith("_tunnel", StringComparison.OrdinalIgnoreCase);
            string baseRawId = wantTunnel ? deskId.Substring(0, deskId.Length - "_tunnel".Length) : deskId;
            string cleanId = DeskIdentityService.Instance.NormalizeId(baseRawId);
            if (string.IsNullOrEmpty(cleanId)) return false;

            lock (_lock)
            {
                if (wantTunnel)
                {
                    if (_discoveredEndpoints.TryGetValue(cleanId + "_tunnel", out endpoint))
                        return !string.IsNullOrEmpty(endpoint);
                    DiscoveredDeskInfo tunInfo;
                    if (_discoveredDesks.TryGetValue(cleanId, out tunInfo) && !string.IsNullOrEmpty(tunInfo.tunnelUrl))
                    {
                        endpoint = tunInfo.tunnelUrl;
                        return true;
                    }
                    return false;
                }

                if (_discoveredEndpoints.TryGetValue(deskId, out endpoint) ||
                    _discoveredEndpoints.TryGetValue(cleanId, out endpoint))
                {
                    return !string.IsNullOrEmpty(endpoint);
                }
                DiscoveredDeskInfo info;
                if (_discoveredDesks.TryGetValue(cleanId, out info))
                {
                    endpoint = !string.IsNullOrEmpty(info.endpoint) ? info.endpoint : info.tunnelUrl;
                    return !string.IsNullOrEmpty(endpoint);
                }
            }
            return false;
        }

        private void SendUdpBroadcast(byte[] data)
        {
            if (_udpBroadcastSender == null || data == null || data.Length == 0) return;
            try
            {
                _udpBroadcastSender.Send(data, data.Length, new IPEndPoint(IPAddress.Broadcast, _discoveryPort));
            }
            catch { }

            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    IPInterfaceProperties props = ni.GetIPProperties();
                    if (props == null) continue;
                    foreach (UnicastIPAddressInformation ua in props.UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        byte[] ipBytes = ua.Address.GetAddressBytes();
                        if (ipBytes[0] == 127 || (ipBytes[0] == 169 && ipBytes[1] == 254)) continue;
                        if (ua.IPv4Mask == null) continue;
                        byte[] maskBytes = ua.IPv4Mask.GetAddressBytes();
                        byte[] bcastBytes = new byte[4];
                        for (int i = 0; i < 4; i++) bcastBytes[i] = (byte)(ipBytes[i] | (maskBytes[i] ^ 255));
                        try
                        {
                            _udpBroadcastSender.Send(data, data.Length, new IPEndPoint(new IPAddress(bcastBytes), _discoveryPort));
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        public void BroadcastQuery(string targetDeskId = "*")
        {
            try
            {
                if (_udpBroadcastSender != null && !string.IsNullOrEmpty(targetDeskId))
                {
                    string msg = "JDX_QUERY|" + targetDeskId;
                    byte[] data = System.Text.Encoding.UTF8.GetBytes(msg);
                    SendUdpBroadcast(data);
                }
            }
            catch { }
        }

        public void SendConnectSignal(string targetDeskId, string viewerRelayUrl)
        {
            try
            {
                if (_udpBroadcastSender != null && !string.IsNullOrEmpty(targetDeskId) && !string.IsNullOrEmpty(viewerRelayUrl))
                {
                    string msg = "JDX_CONNECT|" + targetDeskId + "|" + viewerRelayUrl;
                    byte[] data = System.Text.Encoding.UTF8.GetBytes(msg);
                    SendUdpBroadcast(data);
                }
            }
            catch { }
        }

        private void BroadcastLoop()
        {
            while (_isRunning)
            {
                try
                {
                    if (_udpBroadcastSender == null)
                    {
                        try { _udpBroadcastSender = new UdpClient(); _udpBroadcastSender.EnableBroadcast = true; } catch { }
                    }
                    if (!string.IsNullOrEmpty(_localDeskId) && _udpBroadcastSender != null)
                    {
                        string localIp = GetPrimaryLocalIp();
                        string activeTun = (CloudflareTunnelEngine.IsRunning && !string.IsNullOrEmpty(CloudflareTunnelEngine.ActiveTunnelUrl)) ? CloudflareTunnelEngine.ActiveTunnelUrl : "";
                        DeskIdentityInfo ident = DeskIdentityService.Instance.GetOrCreateIdentity();
                        string zoneId = ident.Zone != null ? ident.Zone.ZoneId : "";
                        string connCode = ident.Zone != null ? ident.Zone.ConnectionCode : "1";
                        string beaconMsg = string.Format("JDX_BEACON|{0}|{1}|{2}|{3}|{4}|{5}|{6}|{7}|{8}|{9}|{10}",
                            _localDeskId, localIp, _localHttpPort, Environment.MachineName, activeTun,
                            ident.LegacyDeskId ?? "", ident.DeviceTypeCode ?? "01", connCode, zoneId,
                            (ident.LocationTag ?? "").Replace("|", " "), (ident.TrustGroup ?? "Personal").Replace("|", " "));
                        byte[] data = System.Text.Encoding.UTF8.GetBytes(beaconMsg);
                        SendUdpBroadcast(data);
                    }
                }
                catch { }

                Thread.Sleep(2000);
            }
        }

        private void ListenLoop()
        {
            IPEndPoint remoteEp = new IPEndPoint(IPAddress.Any, 0);
            while (_isRunning)
            {
                try
                {
                    if (_udpListener == null)
                    {
                        try {
                            _udpListener = new UdpClient();
                            _udpListener.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                            _udpListener.Client.Bind(new IPEndPoint(IPAddress.Any, _discoveryPort));
                            _udpListener.EnableBroadcast = true;
                        } catch { Thread.Sleep(1000); continue; }
                    }
                    byte[] bytes = _udpListener.Receive(ref remoteEp);
                    if (bytes != null && bytes.Length > 0)
                    {
                        string msg = System.Text.Encoding.UTF8.GetString(bytes);
                        if (msg.StartsWith("JDX_BEACON|") || msg.StartsWith("JDX_REPLY|"))
                        {
                            string[] parts = msg.Split('|');
                            if (parts.Length >= 4)
                            {
                                string senderDeskId = parts[1];
                                string senderIp = parts[2];
                                string senderPort = parts[3];
                                string machineName = (parts.Length >= 5) ? parts[4] : "";
                                string senderTun = (parts.Length >= 6) ? parts[5] : "";
                                string legacyId = (parts.Length >= 7) ? parts[6] : "";
                                string devTypeCode = (parts.Length >= 8) ? parts[7] : "01";
                                string connCode = (parts.Length >= 9) ? parts[8] : "1";
                                string zoneId = (parts.Length >= 10) ? parts[9] : "";
                                string locationTag = (parts.Length >= 11) ? parts[10] : "";
                                string trustGroup = (parts.Length >= 12) ? parts[11] : "Personal";

                                if (!string.IsNullOrEmpty(_localDeskId) && senderDeskId.Replace("-", "") == _localDeskId.Replace("-", ""))
                                    continue;

                                if (senderIp == "127.0.0.1" || senderIp == "localhost" || string.IsNullOrEmpty(senderIp))
                                {
                                    if (remoteEp.Address != null) senderIp = remoteEp.Address.ToString();
                                }

                                string endpoint = string.Format("http://{0}:{1}", senderIp, senderPort);
                                RegisterDiscoveredDesk(senderDeskId, endpoint, machineName, senderTun, legacyId, devTypeCode, connCode, zoneId, locationTag, trustGroup);
                                if (!string.IsNullOrEmpty(senderTun))
                                {
                                    RegisterDiscoveredDesk(senderDeskId + "_tunnel", senderTun, machineName, senderTun);
                                }
                            }
                        }
                        else if (msg.StartsWith("JDX_CONNECT|"))
                        {
                            string[] parts = msg.Split('|');
                            if (parts.Length >= 3)
                            {
                                string targetClean = parts[1].Trim().Replace("-", "");
                                string myCleanId = _localDeskId.Trim().Replace("-", "");
                                if (!string.IsNullOrEmpty(myCleanId) && targetClean == myCleanId)
                                {
                                    var handler = OnConnectSignalReceived;
                                    if (handler != null) handler(parts[2].Trim());
                                }
                            }
                        }
                        else if (msg.StartsWith("JDX_QUERY|"))
                        {
                            string[] parts = msg.Split('|');
                            if (parts.Length >= 2)
                            {
                                string queryDeskId = parts[1].Trim().Replace("-", "");
                                string myCleanId = _localDeskId.Trim().Replace("-", "");
                                if (!string.IsNullOrEmpty(myCleanId) && (queryDeskId == myCleanId || queryDeskId == "*"))
                                {
                                    string localIp = GetPrimaryLocalIp();
                                    string activeTun = (CloudflareTunnelEngine.IsRunning && !string.IsNullOrEmpty(CloudflareTunnelEngine.ActiveTunnelUrl)) ? CloudflareTunnelEngine.ActiveTunnelUrl : "";
                                    string replyMsg = string.Format("JDX_REPLY|{0}|{1}|{2}|{3}|{4}",
                                        _localDeskId, localIp, _localHttpPort, Environment.MachineName, activeTun);
                                    byte[] replyData = System.Text.Encoding.UTF8.GetBytes(replyMsg);
                                    if (_udpBroadcastSender != null)
                                    {
                                        _udpBroadcastSender.Send(replyData, replyData.Length, new IPEndPoint(remoteEp.Address, _discoveryPort));
                                    }
                                }
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    if (!_isRunning) break;
                    try { RuntimeLogger.LogWarn("LAN_DISC", "ListenLoop error on UDP " + _discoveryPort + ": " + ex.Message); } catch { }
                    try { if (_udpListener != null) _udpListener.Close(); } catch { }
                    _udpListener = null;
                    Thread.Sleep(500);
                }
            }
        }

        public static string GetPrimaryLocalIp()
        {
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus == OperationalStatus.Up &&
                        ni.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                        ni.NetworkInterfaceType != NetworkInterfaceType.Tunnel)
                    {
                        string desc = (ni.Description + " " + ni.Name).ToLowerInvariant();
                        if (desc.Contains("virtual") || desc.Contains("vmware") || desc.Contains("vbox") || desc.Contains("hyper-v") || desc.Contains("wsl") || desc.Contains("tailscale"))
                            continue;

                        foreach (UnicastIPAddressInformation ip in ni.GetIPProperties().UnicastAddresses)
                        {
                            if (ip.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ip.Address))
                            {
                                string sIp = ip.Address.ToString();
                                if (!sIp.StartsWith("169.254."))
                                    return sIp;
                            }
                        }
                    }
                }
                using (Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, 0))
                {
                    socket.Connect("8.8.8.8", 65530);
                    IPEndPoint endPoint = socket.LocalEndPoint as IPEndPoint;
                    if (endPoint != null) return endPoint.Address.ToString();
                }
            }
            catch { }
            try
            {
                IPHostEntry host = Dns.GetHostEntry(Dns.GetHostName());
                foreach (IPAddress ip in host.AddressList)
                {
                    if (ip.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ip))
                    {
                        string sIp = ip.ToString();
                        if (!sIp.StartsWith("169.254."))
                            return sIp;
                    }
                }
            }
            catch { }
            return "127.0.0.1";
        }

        /// <summary>
        /// Transmits a Wake-on-LAN (WOL) magic packet (6x 0xFF followed by 16x MAC address)
        /// across the subnet to wake a sleeping remote host (UltraViewer VWakeUp parity).
        /// </summary>
        public bool SendWakeOnLan(string macAddress, int port = 9)
        {
            if (string.IsNullOrEmpty(macAddress)) return false;
            try
            {
                string cleanMac = Regex.Replace(macAddress, @"[:\.-]", "");
                if (cleanMac.Length != 12) return false;

                byte[] macBytes = new byte[6];
                for (int i = 0; i < 6; i++)
                {
                    macBytes[i] = Convert.ToByte(cleanMac.Substring(i * 2, 2), 16);
                }

                byte[] packet = new byte[102];
                for (int i = 0; i < 6; i++) packet[i] = 0xFF;
                for (int i = 1; i <= 16; i++)
                {
                    Buffer.BlockCopy(macBytes, 0, packet, i * 6, 6);
                }

                using (UdpClient client = new UdpClient())
                {
                    client.EnableBroadcast = true;
                    client.Send(packet, packet.Length, new IPEndPoint(IPAddress.Broadcast, port > 0 ? port : 9));
                }
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    // ==========================================================================
    // 3. MAIN FORM & ANTIGRAVITY WORKSPACE LAYOUT (OOPS CONTROLLER LAYER)
    // ==========================================================================

}
