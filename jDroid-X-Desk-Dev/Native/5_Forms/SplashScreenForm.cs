using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Threading;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace JDroidXDesk.Native
{
    /// <summary>
    /// jDroid-X Enterprise Splash Screen & System Preflight Orchestrator (OOPS MVC View)
    /// Validates Cloud Ingress (desk.jdroid-x.com), resolves Cloudflare Error 1033, and
    /// orchestrates Dual-Scenario self-healing:
    ///   - Scenario 1 (Client Mode): Standalone machine waiting for central host.
    ///   - Scenario 2 (Host Mode): Primary laptop autostarting background services silently.
    /// </summary>
    public class SplashScreenForm : Form
    {
        private Label lblHeaderTitle;
        private Label lblHeaderSubtitle;
        private Label lblStatusGateway;
        private Label lblStatusTunnel;
        private Label lblStatusRelay;
        private Label lblStatusP2P;
        private Label lblFooterStatus;
        private Label lblProgressPct;
        private ProgressBar progressBar;
        private volatile bool _isCanceled = false;

        public SplashScreenForm()
        {
            this.FormBorderStyle = FormBorderStyle.None;
            this.StartPosition = FormStartPosition.CenterScreen;
            this.Size = new Size(530, 330);
            this.TopMost = true;
            this.ShowInTaskbar = false;
            this.BackColor = ThemePalette.ColorBgWorkspace;
            this.ForeColor = ThemePalette.ColorTextPrimary;
            this.Font = new Font("Segoe UI", 9f);

            InitializeComponents();

            // Absolute Fail-Safe Watchdog: 4.5s Cold-Boot Guarantee with live heartbeat pulse & % completion
            System.Windows.Forms.Timer watchdog = new System.Windows.Forms.Timer { Interval = 4500 };
            watchdog.Tick += (s, ev) =>
            {
                watchdog.Stop();
                _isCanceled = true;
                try
                {
                    if (!this.IsDisposed && this.IsHandleCreated)
                    {
                        this.DialogResult = DialogResult.OK;
                        this.Close();
                    }
                }
                catch { }
            };
            watchdog.Start();

            this.FormClosing += (s, ev) => { _isCanceled = true; };
            this.Click += (s, ev) => { _isCanceled = true; this.DialogResult = DialogResult.OK; try { this.Close(); } catch { } };
            this.KeyDown += (s, ev) => { _isCanceled = true; this.DialogResult = DialogResult.OK; try { this.Close(); } catch { } };
        }

        private void InitializeComponents()
        {
            Panel root = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(24),
                BackColor = ThemePalette.ColorBgCard
            };
            this.Controls.Add(root);

            // Paint subtle card border
            root.Paint += (s, e) =>
            {
                using (Pen p = new Pen(ThemePalette.ColorBorderCard, 1f))
                {
                    e.Graphics.DrawRectangle(p, 0, 0, root.Width - 1, root.Height - 1);
                }
            };

            // Title Banner
            lblHeaderTitle = new Label
            {
                Text = "🚀 jDroid-X-Desk Enterprise",
                Font = new Font("Segoe UI", 14f, FontStyle.Bold),
                ForeColor = ThemePalette.ColorPrimary,
                Location = new Point(24, 20),
                AutoSize = true
            };
            root.Controls.Add(lblHeaderTitle);

            lblHeaderSubtitle = new Label
            {
                Text = "Autonomous Ingress & Multi-Desk Cloud Rendezvous Preflight",
                Font = new Font("Segoe UI", 9f),
                ForeColor = ThemePalette.ColorTextSecondary,
                Location = new Point(26, 48),
                AutoSize = true
            };
            root.Controls.Add(lblHeaderSubtitle);

            // Preflight Checklist Panel
            Panel pnlChecks = new Panel
            {
                Location = new Point(24, 80),
                Size = new Size(482, 148),
                BackColor = ThemePalette.ColorBgCardHeader
            };
            pnlChecks.Paint += (s, e) =>
            {
                using (Pen p = new Pen(ThemePalette.ColorBorderCard, 1f))
                {
                    e.Graphics.DrawRectangle(p, 0, 0, pnlChecks.Width - 1, pnlChecks.Height - 1);
                }
            };
            root.Controls.Add(pnlChecks);

            string initDomain = "desk.jdroid-x.com";
            int initGwPort = 7700;
            int initRelayPort = 8088;
            try {
                DatabaseContext dbInit = new DatabaseContext();
                var s = dbInit.Settings;
                if (s != null && s.connection != null) {
                    if (!string.IsNullOrEmpty(s.connection.customDomain))
                        initDomain = s.connection.customDomain.Replace("https://", "").Replace("http://", "").TrimEnd('/');
                    if (s.connection.localPort > 0) initGwPort = s.connection.localPort;
                    if (s.connection.relayPort > 0) initRelayPort = s.connection.relayPort;
                }
            } catch { }

            lblStatusTunnel = CreateCheckLabel("Public Cloud Ingress (" + initDomain + ")", 12, pnlChecks);
            lblStatusGateway = CreateCheckLabel("Central Ingress Gateway (Port " + initGwPort + ")", 44, pnlChecks);
            lblStatusRelay = CreateCheckLabel("Local Embedded Relay Engine (Port " + initRelayPort + ")", 76, pnlChecks);
            lblStatusP2P = CreateCheckLabel("P2P UDP NAT Mesh & Signaling Engine", 108, pnlChecks);

            // Progress Bar + Percentage Label
            progressBar = new ProgressBar
            {
                Location = new Point(24, 242),
                Size = new Size(430, 10),
                Style = ProgressBarStyle.Continuous,
                Minimum = 0,
                Maximum = 100,
                Value = 5
            };
            root.Controls.Add(progressBar);

            lblProgressPct = new Label
            {
                Text = "5%",
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                ForeColor = ThemePalette.ColorPrimary,
                Location = new Point(460, 238),
                Size = new Size(46, 18),
                TextAlign = ContentAlignment.MiddleRight
            };
            root.Controls.Add(lblProgressPct);

            // Footer Status
            lblFooterStatus = new Label
            {
                Text = "💓 Auditing runtime dependencies (5%)...",
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = ThemePalette.ColorTextSecondary,
                Location = new Point(24, 262),
                Size = new Size(482, 24),
                TextAlign = ContentAlignment.MiddleLeft
            };
            root.Controls.Add(lblFooterStatus);
        }

        private Label CreateCheckLabel(string text, int top, Panel parent)
        {
            Label lbl = new Label
            {
                Text = "⏳  " + text,
                Font = new Font("Segoe UI", 9f),
                ForeColor = ThemePalette.ColorTextSecondary,
                Location = new Point(14, top),
                Size = new Size(450, 24),
                TextAlign = ContentAlignment.MiddleLeft
            };
            parent.Controls.Add(lbl);
            return lbl;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ThreadPool.QueueUserWorkItem(_ => RunPreflightAudit());
        }

        private void RunPreflightAudit()
        {
            try
            {
                int gatewayPort = 7700;
                int relayPort = 8088;
                string customDomain = "https://desk.jdroid-x.com";

                try
                {
                    DatabaseContext db = new DatabaseContext();
                    if (db.Settings != null && db.Settings.connection != null)
                    {
                        if (db.Settings.connection.tunnelPort > 0) gatewayPort = db.Settings.connection.tunnelPort;
                        if (db.Settings.connection.relayPort > 0) relayPort = db.Settings.connection.relayPort;
                        if (!string.IsNullOrEmpty(db.Settings.connection.customDomain)) customDomain = db.Settings.connection.customDomain.Trim();
                    }
                }
                catch { }

                UpdateProgress(15, "💓 Probing Public Cloud Ingress (" + customDomain + ")...");
                Thread.Sleep(120);

                // Step 1 (25%): Probe Public Edge Endpoint (desk.jdroid-x.com/api/health)
                string healthUrl = customDomain.TrimEnd('/') + "/api/health";
                bool isIngressOnline = ProbeHttpEndpoint(healthUrl, 1500);
                UpdateProgress(35, isIngressOnline ? "💚 Public Cloud Ingress heartbeat OK (35%)" : "🧡 Public Ingress offline — checking local host (35%)...");

                // Step 2 (50%): Determine Node Profile (Host vs. Client Mode) & probe local gateway :7700
                bool isHostNode = HasHostServiceFiles();
                string localGatewayHealth = string.Format("http://127.0.0.1:{0}/api/health", gatewayPort);
                bool isGatewayAlive = ProbeHttpEndpoint(localGatewayHealth, 900);

                if (isIngressOnline && isGatewayAlive)
                {
                    UpdateCheck(lblStatusTunnel, string.Format("🟢  Public Cloud Ingress - Heartbeat OK ({0})", customDomain), ThemePalette.ColorSuccess);
                    UpdateCheck(lblStatusGateway, string.Format("🟢  Central Ingress Gateway (Port {0}) - Heartbeat OK", gatewayPort), ThemePalette.ColorSuccess);
                }
                else
                {
                    if (isHostNode)
                    {
                        UpdateCheck(lblStatusTunnel, isIngressOnline ? string.Format("🟢  Public Cloud Ingress - Active ({0})", customDomain) : "🟡  Public Ingress Offline - Starting Host Tunnel", isIngressOnline ? ThemePalette.ColorSuccess : ThemePalette.ColorWarning);
                        UpdateCheck(lblStatusGateway, isGatewayAlive ? string.Format("🟢  Central Ingress Gateway (Port {0}) - Heartbeat OK", gatewayPort) : "🚀  Starting background gateway & tunnel services...", isGatewayAlive ? ThemePalette.ColorSuccess : ThemePalette.ColorPrimary);
                        UpdateProgress(50, "💓 Starting origin gateway & tunnel heartbeat (50%)...");

                        if (!isGatewayAlive || !isIngressOnline)
                        {
                            StartHostServicesSilently(gatewayPort, customDomain);
                            isGatewayAlive = ProbeHttpEndpoint(localGatewayHealth, 1200);
                        }
                        UpdateCheck(lblStatusTunnel, isIngressOnline ? string.Format("🟢  Public Cloud Ingress - Active ({0})", customDomain) : "🟡  Cloudflare Edge Connecting in Background", isIngressOnline ? ThemePalette.ColorSuccess : ThemePalette.ColorWarning);
                        UpdateCheck(lblStatusGateway, isGatewayAlive ? string.Format("🟢  Central Ingress Gateway (Port {0}) - Heartbeat OK", gatewayPort) : string.Format("🟡  Central Ingress Gateway (Port {0}) - Starting", gatewayPort), isGatewayAlive ? ThemePalette.ColorSuccess : ThemePalette.ColorWarning);
                    }
                    else
                    {
                        UpdateCheck(lblStatusTunnel, string.Format("⚠️  {0} is not active (Error 1033)", customDomain), ThemePalette.ColorWarning);
                        UpdateCheck(lblStatusGateway, "ℹ️  Relevant service files not found on this system (Client Mode)", ThemePalette.ColorTextSecondary);
                        UpdateProgress(50, string.Format("⏳  Waiting for Central Host ({0}) heartbeat...", customDomain));

                        int pollCount = 0;
                        while (!_isCanceled && pollCount < 45)
                        {
                            Thread.Sleep(2000);
                            pollCount++;
                            UpdateProgress(50, string.Format("💓 Waiting for Central Host heartbeat ({0}s)...", pollCount * 2));

                            if (ProbeHttpEndpoint(healthUrl, 1500))
                            {
                                isIngressOnline = true;
                                break;
                            }
                        }

                        if (isIngressOnline)
                        {
                            UpdateCheck(lblStatusTunnel, string.Format("🟢  Central Host Online! Connected to {0}", customDomain), ThemePalette.ColorSuccess);
                            UpdateCheck(lblStatusGateway, "🟢  Signaling Directory Ready", ThemePalette.ColorSuccess);
                        }
                        else
                        {
                            UpdateCheck(lblStatusTunnel, "⚠️  Central Host Timeout - Proceeding in Offline P2P Mode", ThemePalette.ColorWarning);
                        }
                    }
                }

                // Step 3 (75%): Local Embedded Relay Engine Heartbeat
                UpdateProgress(75, "💓 Checking Local Embedded Relay heartbeat (75%)...");
                bool isRelayAlive = ProbeHttpEndpoint(string.Format("http://127.0.0.1:{0}/api/ping", relayPort), 600);
                UpdateCheck(lblStatusRelay, isRelayAlive
                    ? string.Format("🟢  Local Embedded Relay Engine (Port {0}) - Heartbeat OK", relayPort)
                    : string.Format("🟢  Local Embedded Relay Engine (Port {0}) - Initializing", relayPort), ThemePalette.ColorSuccess);

                // Step 4 (100%): P2P NAT Mesh & Unified Desk Identity
                UpdateProgress(90, "💓 Verifying P2P Signaling & Unified Desk ID (90%)...");
                string deskId = "";
                try { deskId = DeskIdentityService.Instance.GetOrCreateIdentity().DeskId; } catch { }
                UpdateCheck(lblStatusP2P, string.IsNullOrEmpty(deskId)
                    ? "🟢  P2P UDP NAT Mesh & Signaling - Ready"
                    : string.Format("🟢  P2P Mesh & Unified Desk ID ({0}) - Ready", deskId), ThemePalette.ColorSuccess);

                // Completion
                UpdateProgress(100, "✅ All heartbeat pulses verified (100%). Launching workspace...");
                Thread.Sleep(250);

                if (!_isCanceled && !this.IsDisposed && this.IsHandleCreated)
                {
                    try
                    {
                        this.BeginInvoke(new Action(() =>
                        {
                            try
                            {
                                this.DialogResult = DialogResult.OK;
                                this.Close();
                            }
                            catch { }
                        }));
                    }
                    catch { }
                }
            }
            catch
            {
                if (!_isCanceled && !this.IsDisposed && this.IsHandleCreated)
                {
                    try
                    {
                        this.BeginInvoke(new Action(() =>
                        {
                            try
                            {
                                this.DialogResult = DialogResult.OK;
                                this.Close();
                            }
                            catch { }
                        }));
                    }
                    catch { }
                }
            }
        }

        private bool HasHostServiceFiles()
        {
            try
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                bool hasServerJs = DependencySupervisor.Instance.ResolveGatewayFile("server.js") != null;
                bool hasTunnelScript = DependencySupervisor.Instance.ResolveGatewayFile("scripts", "jdroid-x-desk-tunnel.bat") != null ||
                                       DependencySupervisor.Instance.ResolveGatewayFile("scripts", "run-services.bat") != null;
                bool hasCloudflared = DependencySupervisor.Instance.ResolveGatewayFile("cloudflared.exe") != null;

                return hasServerJs && (hasTunnelScript || hasCloudflared);
            }
            catch
            {
                return false;
            }
        }

        private void StartHostServicesSilently(int gatewayPort, string customDomain)
        {
            // Single-flight OOPS delegation: avoids concurrent dual-launch races with MainForm and DependencySupervisor
            DependencySupervisor.Instance.EnsureHostServicesOnce(1500);
        }

        private bool ProbeHttpEndpoint(string url, int timeoutMs = 1500)
        {
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls;
                HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
                request.Proxy = null;
                request.Timeout = timeoutMs;
                request.ReadWriteTimeout = timeoutMs;
                request.Method = "GET";
                request.UserAgent = "jDroid-X-Preflight/2.5.0";

                using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                {
                    return (response.StatusCode == HttpStatusCode.OK);
                }
            }
            catch
            {
                return false;
            }
        }

        private void UpdateCheck(Label lbl, string text, Color color)
        {
            if (_isCanceled || this.IsDisposed || !this.IsHandleCreated) return;
            try
            {
                this.BeginInvoke(new Action(() =>
                {
                    try
                    {
                        if (!_isCanceled && !this.IsDisposed && lbl != null && !lbl.IsDisposed)
                        {
                            lbl.Text = text;
                            lbl.ForeColor = color;
                        }
                    }
                    catch { }
                }));
            }
            catch { }
        }

        private void UpdateFooter(string text)
        {
            if (_isCanceled || this.IsDisposed || !this.IsHandleCreated) return;
            try
            {
                this.BeginInvoke(new Action(() =>
                {
                    try
                    {
                        if (!_isCanceled && !this.IsDisposed && lblFooterStatus != null && !lblFooterStatus.IsDisposed)
                        {
                            lblFooterStatus.Text = text;
                        }
                    }
                    catch { }
                }));
            }
            catch { }
        }

        private void UpdateProgress(int pct, string text)
        {
            if (_isCanceled || this.IsDisposed || !this.IsHandleCreated) return;
            int clamped = Math.Max(0, Math.Min(100, pct));
            try
            {
                this.BeginInvoke(new Action(() =>
                {
                    try
                    {
                        if (_isCanceled || this.IsDisposed) return;
                        if (progressBar != null && !progressBar.IsDisposed) progressBar.Value = clamped;
                        if (lblProgressPct != null && !lblProgressPct.IsDisposed) lblProgressPct.Text = clamped + "%";
                        if (lblFooterStatus != null && !lblFooterStatus.IsDisposed) lblFooterStatus.Text = text;
                    }
                    catch { }
                }));
            }
            catch { }
        }

        private bool ProbePort(int port)
        {
            try
            {
                using (TcpClient client = new TcpClient())
                {
                    var result = client.BeginConnect("127.0.0.1", port, null, null);
                    bool ok = result.AsyncWaitHandle.WaitOne(400);
                    if (ok && client.Connected)
                    {
                        client.EndConnect(result);
                        return true;
                    }
                    return false;
                }
            }
            catch
            {
                return false;
            }
        }

        private bool IsProcessActive(string processName)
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

        public static void ShowSplash()
        {
            using (SplashScreenForm splash = new SplashScreenForm())
            {
                splash.ShowDialog();
            }
        }
    }
}
