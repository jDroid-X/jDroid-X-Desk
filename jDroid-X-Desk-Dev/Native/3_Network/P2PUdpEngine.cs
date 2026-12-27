using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Collections.Generic;

namespace JDroidXDesk.Native
{
    // ==============================================================================
    // [Variables]            : _udpSocket, _localPort, _remoteEndPoint, _isListening, _publicReflexiveEp
    // [Constants]            : DEFAULT_STUN_SERVER ("stun.l.google.com"), DEFAULT_STUN_PORT (19302)
    // [Dependencies]         : System.Net, System.Net.Sockets, System.Threading
    // [Integration Points]   : /api/signaling/*, TileCodecService.cs, MainForm.InputAndHost.cs
    // [Hardcode to Valuebase]: Dynamic STUN resolution, fallback to Cloudflare Tunnel relay
    // [Optimized Performance]: Non-blocking async UDP socket receive; wire-speed P2P frame packets (<16ms)
    // ==============================================================================

    /// <summary>
    /// Senior Dynamic OOPS P2P UDP & STUN Traversal Engine.
    /// Implements jDroid-X wire-speed direct socket streaming with zero middleman latency.
    /// </summary>
    public sealed class P2PUdpEngine : IDisposable
    {
        private static readonly P2PUdpEngine _instance = new P2PUdpEngine();
        public static P2PUdpEngine Instance { get { return _instance; } }

        public event Action<byte[], IPEndPoint> OnPacketReceived;
        public event Action<IPEndPoint> OnPublicEndpointUpdated;
        public event Action<string> OnLog;

        private UdpClient _udpClient;
        private int _bindPort = 0;
        private bool _isRunning = false;
        private IPEndPoint _publicReflexiveEp = null;
        private IPEndPoint _remotePeerEp = null;
        private string _customStunServer = null;
        private Timer _stunRefreshTimer = null;
        private readonly object _txLock = new object();
        // E-08: Cap IPv6/CGNAT P2P race before falling back to Named Cloudflare Tunnel
        public const int HappyEyeballsTimeoutMs = 1500;
        private readonly List<string> _pendingTxIds = new List<string>();
        private readonly Random _rng = new Random();
        private bool _networkWatcherAttached = false;

        private P2PUdpEngine()
        {
            _publicReflexiveEp = new IPEndPoint(IPAddress.Any, 0);
        }

        public bool IsRunning { get { return _isRunning; } }
        public int LocalPort { get { return _bindPort; } }
        public IPEndPoint PublicReflexiveEndPoint { get { return _publicReflexiveEp; } }
        public string CustomStunServer { get { return _customStunServer; } set { _customStunServer = value; } }

        /// <summary>
        /// Binds the P2P UDP socket on an available ephemeral port.
        /// </summary>
        public bool Start(int preferredPort)
        {
            if (_isRunning) return true;

            try
            {
                int port = preferredPort > 0 ? preferredPort : 0;
                _udpClient = new UdpClient(new IPEndPoint(IPAddress.Any, port));
                try
                {
                    const int SIO_UDP_CONNRESET = -1744830452; // 0x9800000C
                    _udpClient.Client.IOControl(SIO_UDP_CONNRESET, new byte[] { 0 }, new byte[] { 0 });
                }
                catch { }
                _bindPort = ((IPEndPoint)_udpClient.Client.LocalEndPoint).Port;
                _isRunning = true;

                Log(string.Format("[P2P-UDP] Socket bound on local port {0}", _bindPort));

                // Start async listener
                BeginListening();

                // UltraViewer Parity: Automatically map router port via Windows Native UPnP
                ThreadPool.QueueUserWorkItem(delegate {
                    TryForwardUpnpPort(_bindPort);
                });

                // AnyDesk Parity: Multi-Candidate STUN Reflexive Probe (Custom Configured -> Google Reflexive)
                ThreadPool.QueueUserWorkItem(delegate { RefreshStunProbe(); });

                // Periodic re-probe (keeps NAT mapping fresh & recovers from cold-boot DNS failures)
                if (_stunRefreshTimer != null)
                {
                    try { _stunRefreshTimer.Dispose(); } catch { }
                }
                _stunRefreshTimer = new Timer(delegate {
                    if (!_isRunning || _udpClient == null) return;
                    if (_publicReflexiveEp == null || _publicReflexiveEp.Port == 0 || IPAddress.Any.Equals(_publicReflexiveEp.Address))
                    {
                        RefreshStunProbe();
                    }
                }, null, 15000, 60000);

                if (!_networkWatcherAttached)
                {
                    _networkWatcherAttached = true;
                    try
                    {
                        System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged += delegate {
                            if (_isRunning && _udpClient != null)
                            {
                                ThreadPool.QueueUserWorkItem(delegate { RefreshStunProbe(); });
                            }
                        };
                    }
                    catch { }
                }

                return true;
            }
            catch (Exception ex)
            {
                Log(string.Format("[P2P-UDP] Bind failed: {0}", ex.Message));
                _isRunning = false;
                return false;
            }
        }

        /// <summary>
        /// Sets the active remote peer endpoint after STUN/signaling exchange.
        /// </summary>
        public void SetRemotePeer(string ip, int port)
        {
            try
            {
                IPAddress parsedIp = IPAddress.Parse(ip);
                _remotePeerEp = new IPEndPoint(parsedIp, port);
                Log(string.Format("[P2P-UDP] Remote peer mapped to {0}:{1}", ip, port));
            }
            catch (Exception ex)
            {
                Log(string.Format("[P2P-UDP] Failed to map peer {0}:{1} - {2}", ip, port, ex.Message));
            }
        }

        /// <summary>
        /// Sends a framed packet directly to the remote peer.
        /// </summary>
        public bool SendPacket(byte[] payload)
        {
            if (!_isRunning || _udpClient == null || _remotePeerEp == null || payload == null || payload.Length == 0)
            {
                return false;
            }

            try
            {
                _udpClient.Send(payload, payload.Length, _remotePeerEp);
                return true;
            }
            catch (Exception ex)
            {
                Log(string.Format("[P2P-UDP] Send failed: {0}", ex.Message));
                return false;
            }
        }

        private void BeginListening()
        {
            if (!_isRunning || _udpClient == null) return;

            try
            {
                _udpClient.BeginReceive(OnReceiveCallback, null);
            }
            catch (Exception ex)
            {
                Log(string.Format("[P2P-UDP] Listen error: {0}", ex.Message));
            }
        }

        private void OnReceiveCallback(IAsyncResult ar)
        {
            if (!_isRunning || _udpClient == null) return;

            bool shouldContinue = true;
            try
            {
                IPEndPoint remoteEp = new IPEndPoint(IPAddress.Any, 0);
                byte[] data = _udpClient.EndReceive(ar, ref remoteEp);

                if (data != null && data.Length > 0)
                {
                    // Check if packet is RFC 5389 STUN Binding Success Response (0x0101)
                    if (data.Length >= 20 && data[0] == 0x01 && data[1] == 0x01)
                    {
                        ParseStunResponse(data);
                        return;
                    }

                    if (OnPacketReceived != null)
                    {
                        OnPacketReceived(data, remoteEp);
                    }
                }
            }
            catch (ObjectDisposedException)
            {
                shouldContinue = false;
                return;
            }
            catch (SocketException sex)
            {
                if (sex.ErrorCode == 10054) // WSAECONNRESET from unreachable STUN server
                {
                    // Suppress error loop
                }
                else
                {
                    Log(string.Format("[P2P-UDP] Socket error {0}: {1}", sex.ErrorCode, sex.Message));
                }
            }
            catch (Exception ex)
            {
                Log(string.Format("[P2P-UDP] Receive error: {0}", ex.Message));
            }
            finally
            {
                if (shouldContinue && _isRunning && _udpClient != null)
                {
                    BeginListening();
                }
            }
        }

        public void RefreshStunProbe()
        {
            if (!_isRunning || _udpClient == null) return;
            if (!string.IsNullOrEmpty(_customStunServer))
            {
                try
                {
                    string sHost = _customStunServer;
                    int sPort = 19302;
                    if (sHost.Contains(":"))
                    {
                        string[] parts = sHost.Split(':');
                        sHost = parts[0];
                        int.TryParse(parts[1], out sPort);
                    }
                    ProbeStunAddress(sHost, sPort > 0 ? sPort : 19302);
                    Thread.Sleep(150);
                }
                catch { }
            }
            ProbeStunAddress("stun.l.google.com", 19302);
            Thread.Sleep(200);
            ProbeStunAddress("stun1.l.google.com", 19302);
        }

        /// <summary>
        /// Performs RFC 5389 STUN Binding Request to discover NAT reflexive endpoint (IPv4 filtered).
        /// </summary>
        private void ProbeStunAddress(string stunHost, int stunPort)
        {
            try
            {
                if (_udpClient == null) return;
                IPAddress[] ips = Dns.GetHostAddresses(stunHost);
                if (ips == null || ips.Length == 0) return;

                IPAddress ipv4 = null;
                foreach (IPAddress addr in ips)
                {
                    if (addr != null && addr.AddressFamily == AddressFamily.InterNetwork)
                    {
                        ipv4 = addr;
                        break;
                    }
                }
                if (ipv4 == null)
                {
                    Log(string.Format("[P2P-UDP] STUN host {0} returned no IPv4 address", stunHost));
                    return;
                }

                IPEndPoint stunEp = new IPEndPoint(ipv4, stunPort);

                // RFC 5389 Binding Request: 20 bytes header
                // Type: 0x0001, Length: 0x0000, Magic Cookie: 0x2112A442, Transaction ID: 12 bytes
                byte[] request = new byte[20];
                request[0] = 0x00;
                request[1] = 0x01; // Binding Request
                request[2] = 0x00;
                request[3] = 0x00; // Message Length: 0
                request[4] = 0x21;
                request[5] = 0x12;
                request[6] = 0xA4;
                request[7] = 0x42; // Magic Cookie

                // Random 12-byte transaction ID
                lock (_txLock)
                {
                    for (int i = 8; i < 20; i++) request[i] = (byte)_rng.Next(256);
                    string txHex = BitConverter.ToString(request, 8, 12);
                    if (_pendingTxIds.Count >= 16) _pendingTxIds.RemoveAt(0);
                    _pendingTxIds.Add(txHex);
                }

                _udpClient.Send(request, request.Length, stunEp);
                Log(string.Format("[P2P-UDP] STUN Binding probe dispatched to {0}:{1} ({2})", stunHost, stunPort, ipv4));
            }
            catch (Exception ex)
            {
                Log(string.Format("[P2P-UDP] STUN probe failed: {0}", ex.Message));
            }
        }

        /// <summary>
        /// Parses RFC 5389 STUN Binding Success Response to extract reflexive public IP and port.
        /// </summary>
        private void ParseStunResponse(byte[] data)
        {
            try
            {
                if (data == null || data.Length < 20) return;
                // Validate RFC 5389 Magic Cookie (0x2112A442) and Transaction ID
                if (data[4] != 0x21 || data[5] != 0x12 || data[6] != 0xA4 || data[7] != 0x42) return;
                string txHex = BitConverter.ToString(data, 8, 12);
                lock (_txLock)
                {
                    if (_pendingTxIds.Count > 0 && !_pendingTxIds.Contains(txHex)) return;
                    _pendingTxIds.Remove(txHex);
                }

                IPEndPoint discoveredEp = null;
                int offset = 20; // Skip 20-byte STUN header
                while (offset + 4 <= data.Length)
                {
                    int attrType = (data[offset] << 8) | data[offset + 1];
                    int attrLen = (data[offset + 2] << 8) | data[offset + 3];
                    offset += 4;

                    if (offset + attrLen > data.Length) break;

                    // XOR-MAPPED-ADDRESS (0x0020) or MAPPED-ADDRESS (0x0001)
                    if (attrType == 0x0020 && attrLen >= 8)
                    {
                        int family = data[offset + 1];
                        if (family == 0x01) // IPv4
                        {
                            int xorPort = ((data[offset + 2] << 8) | data[offset + 3]) ^ 0x2112;
                            byte[] ipBytes = new byte[4];
                            ipBytes[0] = (byte)(data[offset + 4] ^ 0x21);
                            ipBytes[1] = (byte)(data[offset + 5] ^ 0x12);
                            ipBytes[2] = (byte)(data[offset + 6] ^ 0xA4);
                            ipBytes[3] = (byte)(data[offset + 7] ^ 0x42);

                            discoveredEp = new IPEndPoint(new IPAddress(ipBytes), xorPort);
                            Log(string.Format("[P2P-UDP] STUN Reflexive Public Endpoint discovered: {0}:{1}", discoveredEp.Address, discoveredEp.Port));
                            break;
                        }
                    }
                    else if (attrType == 0x0001 && attrLen >= 8)
                    {
                        int family = data[offset + 1];
                        if (family == 0x01) // IPv4
                        {
                            int port = (data[offset + 2] << 8) | data[offset + 3];
                            byte[] ipBytes = new byte[4];
                            Array.Copy(data, offset + 4, ipBytes, 0, 4);

                            discoveredEp = new IPEndPoint(new IPAddress(ipBytes), port);
                            Log(string.Format("[P2P-UDP] STUN Public Endpoint discovered: {0}:{1}", discoveredEp.Address, discoveredEp.Port));
                            break;
                        }
                    }

                    // Attribute lengths in STUN are padded to 4-byte boundaries
                    offset += (attrLen + 3) & ~3;
                }

                if (discoveredEp != null)
                {
                    bool changed = _publicReflexiveEp == null || !_publicReflexiveEp.Equals(discoveredEp);
                    _publicReflexiveEp = discoveredEp;
                    if (changed && OnPublicEndpointUpdated != null)
                    {
                        OnPublicEndpointUpdated(discoveredEp);
                    }
                }
            }
            catch (Exception ex)
            {
                Log(string.Format("[P2P-UDP] STUN parse warning: {0}", ex.Message));
            }
        }

        /// <summary>
        /// UltraViewer Parity: Attempts automatic UPnP router port mapping via Windows Native COM (zero external DLLs).
        /// </summary>
        public bool TryForwardUpnpPort(int port)
        {
            try
            {
                int p = port > 0 ? port : _bindPort;
                if (p <= 0) return false;

                Type upnpType = Type.GetTypeFromProgID("HNetCfg.NATUPnP");
                if (upnpType == null) return false;

                object upnp = Activator.CreateInstance(upnpType);
                if (upnp == null) return false;

                object staticMappings = upnpType.InvokeMember(
                    "StaticPortMappingCollection",
                    System.Reflection.BindingFlags.GetProperty,
                    null, upnp, null);

                if (staticMappings == null) return false;

                string localIp = "127.0.0.1";
                foreach (IPAddress ip in Dns.GetHostEntry(Dns.GetHostName()).AddressList)
                {
                    if (ip.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ip))
                    {
                        localIp = ip.ToString();
                        break;
                    }
                }

                staticMappings.GetType().InvokeMember(
                    "Add",
                    System.Reflection.BindingFlags.InvokeMethod,
                    null, staticMappings,
                    new object[] { p, "UDP", p, localIp, true, "jDroid-X P2P Streaming" });

                Log(string.Format("[P2P-UPNP] Router port {0} mapped automatically via UPnP to {1}", p, localIp));
                return true;
            }
            catch (Exception ex)
            {
                Log(string.Format("[P2P-UPNP] Router UPnP skipped (standard for strict routers): {0}", ex.Message));
                return false;
            }
        }

        public bool TryReconnect(int maxRetries = 5, int intervalMs = 6000)
        {
            for (int attempt = 1; attempt <= maxRetries; attempt++)
            {
                try
                {
                    Log(string.Format("[P2P-RECONNECT] Attempt {0}/{1}...", attempt, maxRetries));
                    Dispose();
                    if (Start(_bindPort))
                    {
                        Log("[P2P-RECONNECT] Socket recovered.");
                        return true;
                    }
                }
                catch { }
                Thread.Sleep(intervalMs);
            }
            Log("[P2P-RECONNECT] Exhausted retries; falling back to relay.");
            return false;
        }

        private void Log(string msg)
        {
            if (OnLog != null) OnLog(msg);
        }

        public void Dispose()
        {
            _isRunning = false;
            if (_stunRefreshTimer != null)
            {
                try { _stunRefreshTimer.Dispose(); } catch { }
                _stunRefreshTimer = null;
            }
            if (_udpClient != null)
            {
                try { _udpClient.Close(); } catch { }
                _udpClient = null;
            }
        }
    }
}
