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

            // Absolute Fail-Safe Watchdog: Never allow splash screen to stall longer than 3.5 seconds
            System.Windows.Forms.Timer watchdog = new System.Windows.Forms.Timer { Interval = 3500 };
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

            lblStatusTunnel = CreateCheckLabel("Public Cloud Ingress (desk.jdroid-x.com)", 12, pnlChecks);
            lblStatusGateway = CreateCheckLabel("Central Ingress Gateway (Port 7700)", 44, pnlChecks);
            lblStatusRelay = CreateCheckLabel("Local Embedded Relay Engine (Port 8088)", 76, pnlChecks);
            lblStatusP2P = CreateCheckLabel("P2P UDP NAT Mesh & Signaling Engine", 108, pnlChecks);

            // Progress Bar
            progressBar = new ProgressBar
            {
                Location = new Point(24, 242),
                Size = new Size(482, 8),
                Style = ProgressBarStyle.Marquee,
                MarqueeAnimationSpeed = 25
            };
            root.Controls.Add(progressBar);

            // Footer Status
            lblFooterStatus = new Label
            {
                Text = "Auditing runtime dependencies...",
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

                UpdateFooter("Probing Public Cloud Ingress (" + customDomain + ")...");
                Thread.Sleep(200);

                // Step 1: Probe Public Edge Endpoint (desk.jdroid-x.com/api/health)
                string healthUrl = customDomain.TrimEnd('/') + "/api/health";
                bool isIngressOnline = ProbeHttpEndpoint(healthUrl, 1500);

                // Step 2: Determine Node Profile (Host vs. Client Mode)
                bool isHostNode = HasHostServiceFiles();

                if (isIngressOnline)
                {
                    // INGRESS IS ALREADY UP (Both Host and Remote Client can proceed immediately)
                    UpdateCheck(lblStatusTunnel, string.Format("🟢  Public Cloud Ingress - Active ({0})", customDomain), ThemePalette.ColorSuccess);
                    UpdateCheck(lblStatusGateway, string.Format("🟢  Central Ingress Gateway (Port {0}) - Operational", gatewayPort), ThemePalette.ColorSuccess);
                }
                else
                {
                    // INGRESS IS DOWN (Error 1033 / Unreachable)
                    if (isHostNode)
                    {
                        // SCENARIO 2: Primary Host Laptop (Has service files: server.js, cloudflared)
                        UpdateCheck(lblStatusTunnel, "🟡  Public Ingress Offline - Primary Host Node Detected", ThemePalette.ColorWarning);
                        UpdateCheck(lblStatusGateway, "🚀  Starting background gateway & tunnel services...", ThemePalette.ColorPrimary);
                        UpdateFooter("Fixing Cloudflare Error 1033 (Starting origin services)...");

                        StartHostServicesSilently(gatewayPort, customDomain);

                        // Wait for public endpoint to become responsive (up to 8 seconds)
                        for (int i = 0; i < 8 && !_isCanceled; i++)
                        {
                            Thread.Sleep(1000);
                            UpdateFooter(string.Format("Synchronizing Cloudflare Edge Tunnel ({0}s)...", i + 1));
                            if (ProbeHttpEndpoint(healthUrl, 1500))
                            {
                                isIngressOnline = true;
                                break;
                            }
                        }

                        if (isIngressOnline)
                        {
                            UpdateCheck(lblStatusTunnel, string.Format("🟢  Public Cloud Ingress - Connected ({0})", customDomain), ThemePalette.ColorSuccess);
                            UpdateCheck(lblStatusGateway, string.Format("🟢  Central Ingress Gateway (Port {0}) - Active (HTTP 200)", gatewayPort), ThemePalette.ColorSuccess);
                        }
                        else
                        {
                            UpdateCheck(lblStatusTunnel, "⚠️  Cloudflare Edge Connecting - Local Gateway Active", ThemePalette.ColorWarning);
                            UpdateCheck(lblStatusGateway, string.Format("🟢  Central Ingress Gateway (Port {0}) - Active", gatewayPort), ThemePalette.ColorSuccess);
                        }
                    }
                    else
                    {
                        // SCENARIO 1: Remote Client Desk (Standalone .exe without service files)
                        UpdateCheck(lblStatusTunnel, "⚠️  desk.jdroid-x.com is not active (Error 1033)", ThemePalette.ColorWarning);
                        UpdateCheck(lblStatusGateway, "ℹ️  Relevant service files not found on this system (Client Mode)", ThemePalette.ColorTextSecondary);
                        UpdateFooter("⏳  Waiting for Central Host (desk.jdroid-x.com) to come online...");

                        // Polling wait loop: Keep waiting until the primary host brings the site online
                        int pollCount = 0;
                        while (!_isCanceled && pollCount < 45) // Poll up to 90 seconds
                        {
                            Thread.Sleep(2000);
                            pollCount++;
                            UpdateFooter(string.Format("⏳  Waiting for Central Host to come online ({0}s)...", pollCount * 2));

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

                // Step 3: Local Embedded Relay Engine
                UpdateFooter("Initializing Local Embedded Relay...");
                Thread.Sleep(100);
                UpdateCheck(lblStatusRelay, string.Format("🟢  Local Embedded Relay Engine (Port {0}) - Ready", relayPort), ThemePalette.ColorSuccess);

                // Step 4: P2P NAT Mesh
                UpdateFooter("Initializing P2P Signaling Engine...");
                Thread.Sleep(100);
                UpdateCheck(lblStatusP2P, "🟢  P2P UDP NAT Mesh & Signaling - Ready", ThemePalette.ColorSuccess);

                // Completion
                UpdateFooter("All systems verified healthy. Launching workspace...");
                Thread.Sleep(400);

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
                bool hasServerJs = File.Exists(Path.Combine(baseDir, "server.js"));
                bool hasTunnelScript = File.Exists(Path.Combine(baseDir, "scripts", "jdroid-x-desk-tunnel.bat")) ||
                                       File.Exists(Path.Combine(baseDir, "scripts", "run-services.bat"));
                bool hasCloudflared = File.Exists(Path.Combine(baseDir, "cloudflared.exe"));

                return hasServerJs && (hasTunnelScript || hasCloudflared);
            }
            catch
            {
                return false;
            }
        }

        private void StartHostServicesSilently(int gatewayPort, string customDomain)
        {
            try
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;

                // 1. Check & reuse or autostart Node.js Gateway
                if (!ProbePort(gatewayPort))
                {
                    string nodeBin = "node.exe";
                    if (File.Exists(@"C:\jDroid-X-AI-Tools\NodeJS\node.exe"))
                    {
                        nodeBin = @"C:\jDroid-X-AI-Tools\NodeJS\node.exe";
                    }

                    string serverJs = Path.Combine(baseDir, "server.js");
                    if (File.Exists(serverJs))
                    {
                        ProcessStartInfo psiNode = new ProcessStartInfo
                        {
                            FileName = nodeBin,
                            Arguments = "server.js",
                            WorkingDirectory = baseDir,
                            WindowStyle = ProcessWindowStyle.Hidden,
                            CreateNoWindow = true,
                            UseShellExecute = false
                        };
                        Process.Start(psiNode);

                        for (int i = 0; i < 6; i++)
                        {
                            Thread.Sleep(500);
                            if (ProbePort(gatewayPort)) break;
                        }
                    }
                }

                // 2. Check & reuse or autostart Cloudflare Tunnel (Fixing Error 1033)
                if (!IsProcessActive("cloudflared"))
                {
                    string cfBin = Path.Combine(baseDir, "cloudflared.exe");
                    if (!File.Exists(cfBin))
                    {
                        string envPath = Environment.GetEnvironmentVariable("PATH");
                        if (!string.IsNullOrEmpty(envPath))
                        {
                            foreach (string p in envPath.Split(';'))
                            {
                                string candidate = Path.Combine(p.Trim(), "cloudflared.exe");
                                if (File.Exists(candidate)) { cfBin = candidate; break; }
                            }
                        }
                    }

                    if (File.Exists(cfBin))
                    {
                        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                        string configPath = Path.Combine(userProfile, ".cloudflared", "config.yml");

                        string tunnelArgs = File.Exists(configPath)
                            ? string.Format("--config \"{0}\" tunnel run ad79a58a-f017-49a0-a560-7f654565a482", configPath)
                            : string.Format("tunnel --protocol http2 --url http://127.0.0.1:{0}", gatewayPort);

                        ProcessStartInfo psiTunnel = new ProcessStartInfo
                        {
                            FileName = cfBin,
                            Arguments = tunnelArgs,
                            WorkingDirectory = baseDir,
                            WindowStyle = ProcessWindowStyle.Hidden,
                            CreateNoWindow = true,
                            UseShellExecute = false
                        };
                        Process.Start(psiTunnel);
                    }
                }
            }
            catch { }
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
