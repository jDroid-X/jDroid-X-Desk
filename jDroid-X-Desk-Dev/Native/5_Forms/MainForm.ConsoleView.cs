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
    public partial class MainForm
    {
        private Panel pnlOxaamPortal;
        private int lastRelayoutWidth = -1;

        // ======================================================================
        // SUBVIEW 1: REMOTE DESKTOP CONSOLE
        // ======================================================================

        private void InitializeConsoleView()
        {
            viewConsole = new Panel { Dock = DockStyle.Fill, BackColor = ThemePalette.ColorBgWorkspace, Padding = new Padding(0) };

            // Top Floating Session Bar
            sessionFloatingToolbar = new Panel { Dock = DockStyle.Top, Height = 36, BackColor = Color.FromArgb(20, 28, 45), Padding = new Padding(6, 4, 6, 4), Visible = false };
            BuildFloatingSessionToolbar();

            // jDroid-X Host Session Security Ribbon (Interactive Permission Controls & Approval)
            bool isDarkRibbon = ThemePalette.IsDarkTheme;
            pnlHostViewerAlert = new Panel {
                Dock = DockStyle.Top,
                Height = 38,
                BackColor = isDarkRibbon ? Color.FromArgb(15, 23, 42) : Color.FromArgb(241, 245, 249),
                Padding = new Padding(10, 5, 10, 5),
                Visible = false
            };
            lblHostViewerAlert = new Label {
                Text = "⚠️ jDroid-X SESSION: Remote Desk",
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                ForeColor = isDarkRibbon ? Color.FromArgb(248, 113, 113) : Color.FromArgb(220, 38, 38),
                Dock = DockStyle.Left,
                AutoSize = true,
                Margin = new Padding(0, 6, 8, 0)
            };

            FlowLayoutPanel pnlPerms = new FlowLayoutPanel {
                Dock = DockStyle.Left,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                AutoSize = true,
                Margin = new Padding(12, 2, 0, 0)
            };

            chkPermInput = new CheckBox { Text = "🎮 Input", Checked = true, AutoSize = true, ForeColor = ThemePalette.ColorTextPrimary, Font = new Font("Segoe UI", 7.8f, FontStyle.Bold), Cursor = Cursors.Hand, Margin = new Padding(4, 4, 6, 0) };
            chkPermInput.CheckedChanged += (s, e) => { hostPermissionAllowInput = chkPermInput.Checked; ShowToast(hostPermissionAllowInput ? "Allowed remote control" : "Blocked remote control"); };

            chkPermClip = new CheckBox { Text = "📋 Clipboard", Checked = true, AutoSize = true, ForeColor = ThemePalette.ColorTextPrimary, Font = new Font("Segoe UI", 7.8f, FontStyle.Bold), Cursor = Cursors.Hand, Margin = new Padding(4, 4, 6, 0) };
            chkPermClip.CheckedChanged += (s, e) => { hostPermissionAllowClipboard = chkPermClip.Checked; ShowToast(hostPermissionAllowClipboard ? "Allowed clipboard sync" : "Blocked clipboard sync"); };

            chkPermFiles = new CheckBox { Text = "📁 Files", Checked = true, AutoSize = true, ForeColor = ThemePalette.ColorTextPrimary, Font = new Font("Segoe UI", 7.8f, FontStyle.Bold), Cursor = Cursors.Hand, Margin = new Padding(4, 4, 6, 0) };
            chkPermFiles.CheckedChanged += (s, e) => { hostPermissionAllowFiles = chkPermFiles.Checked; ShowToast(hostPermissionAllowFiles ? "Allowed file transfer" : "Blocked file transfer"); };

            chkPermBlockLocal = new CheckBox { Text = "🚫 Lock Host", Checked = false, AutoSize = true, ForeColor = Color.FromArgb(220, 38, 38), Font = new Font("Segoe UI", 7.8f, FontStyle.Bold), Cursor = Cursors.Hand, Margin = new Padding(4, 4, 6, 0) };
            chkPermBlockLocal.CheckedChanged += (s, e) => {
                isLocalInputBlockedByRemote = chkPermBlockLocal.Checked;
                try { BlockInput(isLocalInputBlockedByRemote); } catch { }
                ShowToast(isLocalInputBlockedByRemote ? "Local host input locked" : "Local host input unlocked");
            };

            CheckBox chkPermHostSupremacy = new CheckBox { Text = "🛡️ Host Priority", Checked = InputInjectionService.Instance.HostSupremacyEnabled, AutoSize = true, ForeColor = ThemePalette.ColorTextPrimary, Font = new Font("Segoe UI", 7.8f, FontStyle.Bold), Cursor = Cursors.Hand, Margin = new Padding(4, 4, 6, 0) };
            chkPermHostSupremacy.CheckedChanged += (s, e) => {
                InputInjectionService.Instance.HostSupremacyEnabled = chkPermHostSupremacy.Checked;
                if (db != null && db.Settings != null && db.Settings.access != null)
                {
                    db.Settings.access.hostSupremacyEnabled = chkPermHostSupremacy.Checked;
                    db.Save();
                }
                ShowToast(chkPermHostSupremacy.Checked ? "Host Input Priority enabled (1.5s local override)" : "Host Input Priority disabled");
            };

            pnlPerms.Controls.Add(chkPermInput);
            pnlPerms.Controls.Add(chkPermClip);
            pnlPerms.Controls.Add(chkPermFiles);
            pnlPerms.Controls.Add(chkPermBlockLocal);
            pnlPerms.Controls.Add(chkPermHostSupremacy);

            FlowLayoutPanel pnlAlertActions = new FlowLayoutPanel {
                Dock = DockStyle.Right,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                AutoSize = true
            };

            btnHostAcceptViewer = new ModernButton {
                Text = "✅ Accept",
                Size = new Size(82, 26),
                NormalColor = Color.FromArgb(16, 185, 129),
                HoverColor = Color.FromArgb(5, 150, 105),
                Margin = new Padding(0, 0, 6, 0)
            };
            btnHostAcceptViewer.Click += (s, e) => {
                btnHostAcceptViewer.Visible = false;
                string ep = EmbeddedRelayServer.Instance.LastViewerEndpoint ?? "Remote Desk";
                string clientIp = ExtractClientIp(ep);
                if (!string.IsNullOrEmpty(clientIp)) {
                    approvedViewerIps.Add(clientIp);
                    rejectedViewerIps.Remove(clientIp);
                    EmbeddedRelayServer.Instance.AuthorizeViewer(clientIp);
                    EmbeddedRelayServer.Instance.AuthorizeViewer(ep);
                }
                hostPermissionAllowInput = true;
                lastApprovedViewerEndpoint = ep;
                lastRejectedViewerEndpoint = "";
                ShowToast("Incoming jDroid-X session accepted. Remote control granted.");
            };

            btnHostDisconnectViewer = new ModernButton {
                Text = "🛑 Disconnect",
                Size = new Size(96, 26),
                Dock = DockStyle.None,
                NormalColor = Color.FromArgb(220, 38, 38),
                HoverColor = Color.FromArgb(185, 28, 28)
            };
            btnHostDisconnectViewer.Click += (s, e) => {
                string ep = EmbeddedRelayServer.Instance.LastViewerEndpoint ?? "Remote Desk";
                string clientIp = ExtractClientIp(ep);
                if (!string.IsNullOrEmpty(clientIp)) {
                    rejectedViewerIps.Add(clientIp);
                    approvedViewerIps.Remove(clientIp);
                    EmbeddedRelayServer.Instance.RejectViewer(clientIp);
                    EmbeddedRelayServer.Instance.RejectViewer(ep);
                }
                lastRejectedViewerEndpoint = ep;
                lastRejectedViewerTime = DateTime.UtcNow;
                lastApprovedViewerEndpoint = "";
                EmbeddedRelayServer.Instance.DisconnectAllViewers();
                pnlHostViewerAlert.Visible = false;
                if (isLocalInputBlockedByRemote) {
                    isLocalInputBlockedByRemote = false;
                    try { BlockInput(false); } catch { }
                    if (chkPermBlockLocal != null) chkPermBlockLocal.Checked = false;
                }
                ShowToast("jDroid-X session disconnected. Access revoked.");
            };

            pnlAlertActions.Controls.Add(btnHostAcceptViewer);
            pnlAlertActions.Controls.Add(btnHostDisconnectViewer);

            pnlHostViewerAlert.Controls.Add(pnlAlertActions);
            pnlHostViewerAlert.Controls.Add(pnlPerms);
            pnlHostViewerAlert.Controls.Add(lblHostViewerAlert);

            // Local Node Info Ribbon (Non-overlapping, Clean Layout)
            localBar = new Panel { Dock = DockStyle.Top, Height = 42, BackColor = ThemePalette.ColorBgCardHeader, Padding = new Padding(14, 8, 14, 8) };

            FlowLayoutPanel localLeftBox = new FlowLayoutPanel { Dock = DockStyle.Left, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, AutoSize = true, Margin = new Padding(0) };
            Label lblDeskPrefix = new Label { Text = "THIS DESK:", Font = new Font("Segoe UI", 9f, FontStyle.Bold), ForeColor = ThemePalette.ColorTextSecondary, Margin = new Padding(0, 4, 8, 0), AutoSize = true };
            lblLocalId = new Label { Text = currentHostDesktop != null ? currentHostDesktop.RemoteId : GenerateMachineDeskId(), Font = new Font("Consolas", 12f, FontStyle.Bold), ForeColor = ThemePalette.ColorAccentSky, Margin = new Padding(0, 2, 10, 0), AutoSize = true };
            
            Button btnCopy = new Button { Text = "📋 Copy", Size = new Size(68, 24), FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI", 8f, FontStyle.Bold), ForeColor = ThemePalette.ColorTextPrimary, BackColor = ThemePalette.ColorBgInput, Cursor = Cursors.Hand, Margin = new Padding(0, 1, 12, 0) };
            btnCopy.FlatAppearance.BorderSize = 0;
            btnCopy.Click += (s, e) => {
                if (currentHostDesktop != null) {
                    Clipboard.SetText(currentHostDesktop.RemoteId);
                    ShowToast("Copied Desk ID: " + currentHostDesktop.RemoteId);
                }
            };

            lblLocalStatus = new Label { Text = "● Ready", Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), ForeColor = Color.FromArgb(16, 185, 129), Margin = new Padding(0, 4, 0, 0), AutoSize = true };

            localLeftBox.Controls.Add(lblDeskPrefix);
            localLeftBox.Controls.Add(lblLocalId);
            localLeftBox.Controls.Add(btnCopy);
            localLeftBox.Controls.Add(lblLocalStatus);

            // Target Connect on right (Symmetric format matching left side)
            FlowLayoutPanel targetBox = new FlowLayoutPanel { Dock = DockStyle.Right, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, AutoSize = true, Margin = new Padding(0) };
            Label lTargetPrompt = new Label { Text = "REMOTE DESK:", Font = new Font("Segoe UI", 9f, FontStyle.Bold), ForeColor = ThemePalette.ColorTextSecondary, Margin = new Padding(0, 4, 8, 0), AutoSize = true };
            txtTargetId = new TextBox { Font = new Font("Consolas", 11f, FontStyle.Bold), Size = new Size(130, 24), BackColor = ThemePalette.ColorBgInput, ForeColor = ThemePalette.ColorTextPrimary, BorderStyle = BorderStyle.FixedSingle, Text = GetLastConnectedDeskId() };
            Button btnRecentDeskIds = new Button { Text = "▾", Size = new Size(22, 24), FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), ForeColor = ThemePalette.ColorTextPrimary, BackColor = ThemePalette.ColorBgInput, Cursor = Cursors.Hand, Margin = new Padding(2, 0, 0, 0) };
            btnRecentDeskIds.FlatAppearance.BorderSize = 0;
            btnRecentDeskIds.Click += (s, e) => DeskSessionToolbarBuilder.ShowRecentDeskIdsMenu(btnRecentDeskIds, db, (selectedId) => {
                txtTargetId.Text = selectedId;
                txtTargetId.Focus();
            });
            bool isFormattingTxtTarget = false;
            txtTargetId.TextChanged += (s, e) => {
                if (isFormattingTxtTarget) return;
                string raw = txtTargetId.Text.Trim();
                string formatted = DeskIdentityService.Instance.FormatInputDeskId(raw);
                if (!string.IsNullOrEmpty(formatted) && formatted != txtTargetId.Text)
                {
                    try
                    {
                        isFormattingTxtTarget = true;
                        txtTargetId.Text = formatted;
                        txtTargetId.SelectionStart = txtTargetId.Text.Length;
                    }
                    finally { isFormattingTxtTarget = false; }
                }

                if (modernCardTargetBox != null && modernCardTargetBox.Text != txtTargetId.Text)
                    modernCardTargetBox.Text = txtTargetId.Text;
                if (txtCardTargetId != null && txtCardTargetId.Text != txtTargetId.Text)
                    txtCardTargetId.Text = txtTargetId.Text;
            };

            // Connect button (Green)
            btnConnect = new ModernButton { Text = "⚡ Connect", NormalColor = Color.FromArgb(16, 185, 129), HoverColor = Color.FromArgb(5, 150, 105), Size = new Size(88, 24), Margin = new Padding(6, 0, 0, 0), Cursor = Cursors.Hand };
            btnConnect.Click += (s, e) => {
                if (isSessionActive) {
                    ShowToast("Session already active with " + (connectedTargetDesktop != null ? connectedTargetDesktop.RemoteId : "remote workstation"));
                    return;
                }
                if (string.IsNullOrEmpty(txtTargetId.Text.Trim())) {
                    ShowToast("Please enter a Remote Desk ID (e.g. JDX-102-113-908-157) to connect.");
                    txtTargetId.Focus();
                    return;
                }
                ToggleSessionConnection();
            };

            // Disconnect button (Red - Visible only when session is active)
            btnDisconnect = new ModernButton { Text = "✕ Disconnect", NormalColor = Color.FromArgb(239, 68, 68), HoverColor = Color.FromArgb(220, 38, 38), Size = new Size(96, 24), Margin = new Padding(6, 0, 0, 0), Cursor = Cursors.Hand, Visible = false, Enabled = false };
            btnDisconnect.Click += (s, e) => {
                if (!isSessionActive) {
                    ShowToast("No active session to disconnect.");
                    return;
                }
                ToggleSessionConnection();
            };

            // Status indicator matching left side
            lblRemoteStatus = new Label { Text = "● Ready", Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), ForeColor = Color.FromArgb(148, 163, 184), Margin = new Padding(8, 4, 0, 0), AutoSize = true };

            targetBox.Controls.Add(lTargetPrompt);
            targetBox.Controls.Add(txtTargetId);
            targetBox.Controls.Add(btnRecentDeskIds);
            targetBox.Controls.Add(btnConnect);
            targetBox.Controls.Add(btnDisconnect);
            targetBox.Controls.Add(lblRemoteStatus);

            localBar.Controls.Add(localLeftBox);
            localBar.Controls.Add(targetBox);

            // Google Chrome Remote Desktop Style Page (Standby / Fresh Install)
            panelWelcomeCards = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = ThemePalette.ColorBgWorkspace };
            BuildWelcomeCardsContent();

            // GDI+ Canvas for Remote Stream
            viewportCanvas = new PictureBox { Dock = DockStyle.Fill, BackColor = Color.FromArgb(10, 16, 26), Visible = false };
            viewportCanvas.Paint += ViewportCanvas_Paint;
            viewportCanvas.MouseClick += ViewportCanvas_MouseClick;
            viewportCanvas.MouseDown += ViewportCanvas_MouseDown;
            viewportCanvas.MouseUp += ViewportCanvas_MouseUp;
            viewportCanvas.MouseMove += ViewportCanvas_MouseMove;
            viewportCanvas.MouseDoubleClick += ViewportCanvas_MouseDoubleClick;
            viewportCanvas.MouseWheel += ViewportCanvas_MouseWheel;

            viewConsole.Controls.Add(sessionFloatingToolbar);
            viewConsole.Controls.Add(pnlHostViewerAlert);
            viewConsole.Controls.Add(localBar);
            viewConsole.Controls.Add(panelWelcomeCards);
            viewConsole.Controls.Add(viewportCanvas);
            viewConsole.Controls.SetChildIndex(pnlHostViewerAlert, 4);
            viewConsole.Controls.SetChildIndex(sessionFloatingToolbar, 3);
            viewConsole.Controls.SetChildIndex(localBar, 2);
            viewConsole.Controls.SetChildIndex(panelWelcomeCards, 1);
            viewConsole.Controls.SetChildIndex(viewportCanvas, 0);
        }

        private bool isRelayingOutCards = false;

        private void PanelWelcomeCards_Resize(object sender, EventArgs e)
        {
            RelayoutWelcomeCards();
        }

        private void RelayoutWelcomeCards()
        {
            if (isRelayingOutCards || panelWelcomeCards == null || cardContainer == null) return;
            int curW = Math.Max(360, panelWelcomeCards.ClientSize.Width);
            if (lastRelayoutWidth == curW) return;
            lastRelayoutWidth = curW;
            try
            {
                isRelayingOutCards = true;
                cardContainer.SuspendLayout();
                if (pnlOxaamPortal != null) pnlOxaamPortal.SuspendLayout();
                int dynW = Math.Max(340, Math.Min(1400, curW - 32));
                cardContainer.Width = dynW;
                cardContainer.Location = new Point(Math.Max(16, (curW - dynW) / 2), 16);

                // Re-arrange Engine Pill
                if (pnlEnginePill != null) pnlEnginePill.Width = dynW;

                // Calculate responsive columns inside pnlOxaamPortal (zero overlap, clean breathing room)
                bool isTwoCol = dynW >= 760;
                int colW = isTwoCol ? (dynW - 36) / 2 : (dynW - 24);
                int colH = 206;

                int step2Y = (pnlEnginePill != null ? pnlEnginePill.Bottom : 0) + 14;
                int portalH = isTwoCol ? (colH + 86) : ((colH * 2) + 102);

                if (pnlOxaamPortal != null)
                {
                    pnlOxaamPortal.Location = new Point(0, step2Y);
                    pnlOxaamPortal.Size = new Size(dynW, portalH);
                    pnlOxaamPortal.Invalidate();
                }

                if (cardShare != null)
                {
                    cardShare.Location = new Point(12, 42);
                    cardShare.Size = new Size(colW, colH);
                    if (codeBox != null) codeBox.Width = Math.Max(180, colW - 28);
                    if (shareBtns != null) shareBtns.Width = Math.Max(180, colW - 28);
                }

                if (flipperConnect != null)
                {
                    int step3Y = isTwoCol ? 42 : (42 + colH + 14);
                    int step3X = isTwoCol ? (colW + 24) : 12;
                    flipperConnect.Location = new Point(step3X, step3Y);
                    flipperConnect.Size = new Size(colW, colH);

                    if (modernCardTargetBox != null)
                    {
                        int btnW = 96;
                        int targetInputW = Math.Max(120, colW - 28 - btnW - 8);
                        modernCardTargetBox.Location = new Point(14, 66);
                        modernCardTargetBox.Size = new Size(targetInputW, 38);
                        if (btnCardConnect != null)
                        {
                            btnCardConnect.Size = new Size(btnW, 38);
                            btnCardConnect.Location = new Point(modernCardTargetBox.Right + 8, 66);
                        }
                    }
                    if (cboSavedFleet != null)
                    {
                        cboSavedFleet.Location = new Point(14, 144);
                        cboSavedFleet.Width = Math.Max(160, colW - 28);
                    }
                }

                // Re-arrange Card Discovered below pnlOxaamPortal
                int afterStep2Y = (pnlOxaamPortal != null ? pnlOxaamPortal.Bottom : step2Y + portalH) + 14;
                if (cardDiscovered != null)
                {
                    cardDiscovered.Location = new Point(0, afterStep2Y);
                    cardDiscovered.Width = dynW;
                    if (flowDiscoveredDesks != null) flowDiscoveredDesks.Width = dynW - 28;
                }

                // Re-arrange Card Recent
                if (cardRecent != null)
                {
                    int recentY = (cardDiscovered != null ? cardDiscovered.Bottom : afterStep2Y) + 14;
                    cardRecent.Location = new Point(0, recentY);
                    cardRecent.Width = dynW;
                }
            }
            finally
            {
                if (pnlOxaamPortal != null) pnlOxaamPortal.ResumeLayout(false);
                if (cardContainer != null) cardContainer.ResumeLayout(false);
                isRelayingOutCards = false;
            }
        }

        private void BuildWelcomeCardsContent()
        {
            if (panelWelcomeCards == null) return;
            panelWelcomeCards.Controls.Clear();
            panelWelcomeCards.BackColor = ThemePalette.ColorBgWorkspace;

            int clientW = Math.Max(360, panelWelcomeCards.ClientSize.Width);
            int containerW = Math.Max(340, Math.Min(1400, clientW - 32));
            bool isTwoCol = containerW >= 760;
            int colW = isTwoCol ? (containerW - 16) / 2 : containerW;

            cardContainer = new Panel { Width = containerW, AutoSize = true, BackColor = ThemePalette.ColorBgWorkspace };
            panelWelcomeCards.Resize -= PanelWelcomeCards_Resize;
            panelWelcomeCards.Resize += PanelWelcomeCards_Resize;

            int y = 0;

            // Page Header
            Label lblMainTitle = new Label { Text = "Remote Access & Support", Font = new Font("Segoe UI", 15f, FontStyle.Bold), ForeColor = ThemePalette.ColorTextPrimary, Location = new Point(0, y), AutoSize = true };
            y += 30;
            Label lblMainSub = new Label { Text = "Professional peer-to-peer screen sharing and remote administration across jDroid-X Mesh.", Font = new Font("Segoe UI", 9f), ForeColor = ThemePalette.ColorTextSecondary, Location = new Point(0, y), AutoSize = true };
            y += 32;

            cardContainer.Controls.Add(lblMainTitle);
            cardContainer.Controls.Add(lblMainSub);

            // Active jDroid-Engine Quick Switch Banner (Floating Pill)
            string curEngKey = (db != null && db.ServerConfig != null && !string.IsNullOrEmpty(db.ServerConfig.activeEngine)) ? db.ServerConfig.activeEngine : "sunshine";
            string curEngName = (db != null && db.ServerConfig != null && db.ServerConfig.engines != null && db.ServerConfig.engines.ContainsKey(curEngKey))
                ? db.ServerConfig.engines[curEngKey].name
                : "jDroid-X Sunshine Ultra-Low Latency";

            pnlEnginePill = new Panel {
                Size = new Size(containerW, 38),
                Location = new Point(0, y),
                BackColor = Color.Transparent
            };
            pnlEnginePill.Paint += (s, e) => {
                ThemePalette.DrawFloatingCard(e.Graphics, new Rectangle(0, 0, pnlEnginePill.Width - 1, pnlEnginePill.Height - 1), ThemePalette.ColorBgCardHeader, Color.FromArgb(56, 189, 248), ThemePalette.ColorShadow, 8);
            };

            Label lEngPillText = new Label {
                Text = string.Format("⚡ jDroid-Engine: {0} [{1}]", curEngName, engineIsLiveActive ? "● RUNNING" : "⚠️ STANDBY"),
                Font = new Font("Segoe UI", 8.2f, FontStyle.Bold),
                ForeColor = Color.FromArgb(56, 189, 248),
                Location = new Point(12, 10),
                AutoSize = true
            };

            FlowLayoutPanel pillBtns = new FlowLayoutPanel {
                Dock = DockStyle.Right,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                AutoSize = true,
                Padding = new Padding(0, 5, 8, 0)
            };

            Button btnPillRun = new Button {
                Text = "🚀 Run Script",
                Size = new Size(95, 26),
                FlatStyle = FlatStyle.Flat,
                BackColor = isDarkMode ? Color.FromArgb(20, 32, 50) : Color.FromArgb(220, 252, 231),
                ForeColor = Color.FromArgb(16, 185, 129),
                Font = new Font("Segoe UI", 7.6f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 0, 6, 0)
            };
            btnPillRun.FlatAppearance.BorderSize = 0;
            string runEngKey = curEngKey;
            btnPillRun.Click += (s, e) => LaunchEngineStartScript(runEngKey);

            Button btnPillAdmin = new Button {
                Text = "🛡️ Engines",
                Size = new Size(85, 26),
                FlatStyle = FlatStyle.Flat,
                BackColor = isDarkMode ? Color.FromArgb(40, 53, 76) : Color.FromArgb(226, 232, 240),
                ForeColor = isDarkMode ? Color.White : Color.FromArgb(15, 23, 42),
                Font = new Font("Segoe UI", 7.6f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 0, 6, 0)
            };
            btnPillAdmin.FlatAppearance.BorderSize = 0;
            btnPillAdmin.Click += (s, e) => SwitchWorkspaceView("ServerAdmin");

            Button btnPillGuide = new Button {
                Text = "📖 Guide",
                Size = new Size(75, 26),
                FlatStyle = FlatStyle.Flat,
                BackColor = isDarkMode ? Color.FromArgb(30, 41, 59) : Color.FromArgb(254, 249, 195),
                ForeColor = isDarkMode ? Color.FromArgb(250, 204, 21) : Color.FromArgb(161, 98, 7),
                Font = new Font("Segoe UI", 7.6f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 0, 0, 0)
            };
            btnPillGuide.FlatAppearance.BorderSize = 0;
            string pillEngKey = curEngKey;
            btnPillGuide.Click += (s, e) => ShowEngineManualSetupDialog(pillEngKey);

            pillBtns.Controls.Add(btnPillRun);
            pillBtns.Controls.Add(btnPillAdmin);
            pillBtns.Controls.Add(btnPillGuide);

            pnlEnginePill.Controls.Add(lEngPillText);
            pnlEnginePill.Controls.Add(pillBtns);
            cardContainer.Controls.Add(pnlEnginePill);
            y += 46;

            // ==================================================================
            // OXAAM-STYLE HERO PORTAL (VIBGYOR PALETTE + GOLD BORDER + MARQUEE)
            // ==================================================================
            int colH = 206;
            int portalH = isTwoCol ? (colH + 86) : ((colH * 2) + 102);
            pnlOxaamPortal = new Panel {
                Size = new Size(containerW, portalH),
                Location = new Point(0, y),
                BackColor = Color.Transparent
            };

            // Paint Gold Border (2px) and subtle glass background
            pnlOxaamPortal.Paint += (s, e) => {
                ThemePalette.DrawFloatingCard(e.Graphics, new Rectangle(0, 0, pnlOxaamPortal.Width - 1, pnlOxaamPortal.Height - 1),
                    ThemePalette.ColorBgCard, Color.FromArgb(255, 215, 0), ThemePalette.ColorShadow, 14);
            };

            // Top Bar: VIBGYOR Palette (7 small color boxes with Gold hover/accent)
            Panel pnlVibgyorTop = new Panel {
                Dock = DockStyle.Top,
                Height = 34,
                BackColor = Color.Transparent,
                Padding = new Padding(14, 5, 14, 0)
            };
            Label lVibgyorTitle = new Label {
                Text = "🎨  WORKSPACE PALETTE (VIBGYOR)",
                Font = new Font("Segoe UI", 7.8f, FontStyle.Bold),
                ForeColor = Color.FromArgb(255, 215, 0),
                Location = new Point(14, 8),
                AutoSize = true
            };
            pnlVibgyorTop.Controls.Add(lVibgyorTitle);

            FlowLayoutPanel flowVibgyor = new FlowLayoutPanel {
                Dock = DockStyle.Right,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                AutoSize = true,
                Padding = new Padding(0, 3, 10, 0)
            };

            Color[] vibgyorColors = new Color[] {
                Color.FromArgb(139, 92, 246), // Violet
                Color.FromArgb(79, 70, 229),  // Indigo
                Color.FromArgb(2, 132, 199),   // Blue
                Color.FromArgb(5, 150, 105),   // Green
                Color.FromArgb(234, 179, 8),   // Yellow
                Color.FromArgb(234, 88, 12),   // Orange
                Color.FromArgb(220, 38, 38)    // Red
            };
            string[] vibgyorNames = new string[] { "Violet", "Indigo", "Blue", "Green", "Yellow", "Orange", "Red" };
            string[] vibgyorThemes = new string[] { "theme-dracula", "theme-tokyo-night", "theme-ocean", "theme-emerald", "theme-solarized-light", "theme-sunset", "theme-cyberpunk" };

            for (int vi = 0; vi < vibgyorColors.Length; vi++)
            {
                int capturedIdx = vi;
                Color vCol = vibgyorColors[capturedIdx];
                string vName = vibgyorNames[capturedIdx];
                string vTheme = vibgyorThemes[capturedIdx];

                Panel vBox = new Panel {
                    Size = new Size(18, 18),
                    Margin = new Padding(2, 0, 3, 0),
                    BackColor = vCol,
                    Cursor = Cursors.Hand
                };
                vBox.Paint += (s, e) => {
                    using (Pen pBox = new Pen(Color.FromArgb(200, 255, 215, 0), 1f)) {
                        e.Graphics.DrawRectangle(pBox, 0, 0, vBox.Width - 1, vBox.Height - 1);
                    }
                };
                vBox.MouseEnter += (s, e) => {
                    ThemePalette.ColorAccentSky = vCol;
                    ThemePalette.SetTheme(vTheme);
                    pnlOxaamPortal.Invalidate();
                };
                vBox.Click += (s, e) => {
                    ThemePalette.ColorAccentSky = vCol;
                    ThemePalette.SetTheme(vTheme);
                    ShowToast("VIBGYOR Theme: " + vName + " Applied");
                    pnlOxaamPortal.Invalidate();
                };
                flowVibgyor.Controls.Add(vBox);
            }
            pnlVibgyorTop.Controls.Add(flowVibgyor);
            pnlOxaamPortal.Controls.Add(pnlVibgyorTop);

            // Bottom Bar: Marquee Support Email & Slogan
            Panel pnlMarqueeBottom = new Panel {
                Dock = DockStyle.Bottom,
                Height = 26,
                BackColor = Color.FromArgb(12, 0, 0, 0),
                Padding = new Padding(12, 4, 12, 0)
            };
            Label lMarquee = new Label {
                Text = "📧 Support: support@jdroid-x.com | admin@jdroid-x.com   •   🛡️ © 2026 All Rights Reserved by jDroid-X Studio Enterprise • Next-Gen Autonomous Remote Desktop   •   ⚡ 100% P2P Encrypted Mesh",
                Font = new Font("Segoe UI", 7.4f),
                ForeColor = isDarkMode ? Color.FromArgb(148, 163, 184) : Color.FromArgb(71, 85, 105),
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter
            };
            pnlMarqueeBottom.Controls.Add(lMarquee);
            pnlOxaamPortal.Controls.Add(pnlMarqueeBottom);

            int portalInnerW = isTwoCol ? ((containerW - 36) / 2) : (containerW - 24);

            // COLUMN 1: SHARE SCREEN (THIS DESK) - Clean Aligned Layout (zero overlap)
            cardShare = new Panel {
                Size = new Size(portalInnerW, colH),
                Location = new Point(12, 42),
                BackColor = Color.Transparent
            };
            cardShare.Paint += (s, e) => {
                ThemePalette.DrawFloatingCard(e.Graphics, new Rectangle(0, 0, cardShare.Width - 1, cardShare.Height - 1), ThemePalette.ColorBgInput, ThemePalette.ColorBorderCard, ThemePalette.ColorShadow, 8);
            };

            Label lShareTitle = new Label { Text = "📥  This Desk (Get Support)", Font = new Font("Segoe UI", 10.5f, FontStyle.Bold), ForeColor = ThemePalette.ColorTextPrimary, Location = new Point(14, 14), AutoSize = true, UseMnemonic = false };
            Label lShareDesc = new Label { Text = "Share this Desk ID (JDX-###-###-###-###) with your remote partner:", Font = new Font("Segoe UI", 8.2f), ForeColor = ThemePalette.ColorTextSecondary, Location = new Point(14, 38), AutoSize = true, UseMnemonic = false };

            codeBox = new Panel { Size = new Size(Math.Max(180, portalInnerW - 28), 38), Location = new Point(14, 66), BackColor = Color.Transparent };
            codeBox.Paint += (s, e) => {
                ThemePalette.DrawFloatingCard(e.Graphics, new Rectangle(0, 0, codeBox.Width - 1, codeBox.Height - 1), ThemePalette.ColorBgCard, ThemePalette.ColorBorderCard, Color.FromArgb(12, 0, 0, 0), 6);
            };
            lblCardLocalId = new Label { Text = currentHostDesktop != null ? currentHostDesktop.RemoteId : GenerateMachineDeskId(), Font = new Font("Consolas", 14f, FontStyle.Bold), ForeColor = Color.FromArgb(56, 189, 248), Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, BackColor = Color.Transparent };
            codeBox.Controls.Add(lblCardLocalId);

            shareBtns = new FlowLayoutPanel {
                Location = new Point(14, 114),
                Size = new Size(Math.Max(180, portalInnerW - 28), 36),
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                BackColor = Color.Transparent
            };

            Button btnCardCopy = new Button { Text = "📋 Copy ID", Size = new Size(88, 28), FlatStyle = FlatStyle.Flat, BackColor = isDarkMode ? Color.FromArgb(40, 53, 76) : Color.FromArgb(226, 232, 240), ForeColor = isDarkMode ? Color.White : Color.FromArgb(15, 23, 42), Font = new Font("Segoe UI", 8f, FontStyle.Bold), Cursor = Cursors.Hand, Margin = new Padding(0, 0, 6, 0) };
            btnCardCopy.FlatAppearance.BorderSize = 0;
            btnCardCopy.Click += (s, e) => {
                if (currentHostDesktop != null) {
                    Clipboard.SetText(currentHostDesktop.RemoteId);
                    ShowToast("Desk ID copied to clipboard: " + currentHostDesktop.RemoteId);
                }
            };

            Button btnCardInvite = new Button { Text = "✉️ Invite", Size = new Size(74, 26), FlatStyle = FlatStyle.Flat, BackColor = isDarkMode ? Color.FromArgb(30, 41, 59) : Color.FromArgb(226, 232, 240), ForeColor = isDarkMode ? Color.White : Color.FromArgb(15, 23, 42), Font = new Font("Segoe UI", 7.6f, FontStyle.Bold), Cursor = Cursors.Hand, Margin = new Padding(0, 0, 6, 0) };
            btnCardInvite.FlatAppearance.BorderSize = 0;
            btnCardInvite.Click += (s, e) => {
                if (currentHostDesktop != null) {
                    string invite = string.Format("Join my jDroid-X Remote Desktop session.\nDesk ID: {0}\nDownload client: https://github.com/jDroid-X/jDroid-X-Desk/raw/main/jDroid-X-Desk-Universal.zip", currentHostDesktop.RemoteId);
                    Clipboard.SetText(invite);
                    ShowToast("Complete invite message copied to clipboard!");
                }
            };

            Label lShareStatus = new Label { Text = "● Ready", Font = new Font("Segoe UI", 7.4f, FontStyle.Bold), ForeColor = Color.FromArgb(16, 185, 129), AutoSize = true, Margin = new Padding(4, 5, 0, 0) };

            ModernButton btnCardDownload = new ModernButton { Text = "⬇ .EXE", Size = new Size(64, 24), NormalColor = Color.FromArgb(16, 185, 129), HoverColor = Color.FromArgb(5, 150, 105), TextColor = Color.White, Font = new Font("Segoe UI", 7.5f, FontStyle.Bold), Margin = new Padding(0, 0, 6, 0) };
            btnCardDownload.Click += (s, e) => { try { Process.Start(GetDownloadExeUrl()); } catch { } };
            shareBtns.Controls.Add(btnCardCopy);
            shareBtns.Controls.Add(btnCardInvite);
            shareBtns.Controls.Add(btnCardDownload);
            shareBtns.Controls.Add(lShareStatus);

            Button btnShowDeviceMeta = new Button { Text = "ℹ️ Device Metadata", Size = new Size(134, 26), FlatStyle = FlatStyle.Flat, BackColor = isDarkMode ? Color.FromArgb(30, 41, 59) : Color.FromArgb(226, 232, 240), ForeColor = ThemePalette.ColorAccentSky, Font = new Font("Segoe UI", 7.8f, FontStyle.Bold), Cursor = Cursors.Hand, Location = new Point(14, 162) };
            btnShowDeviceMeta.FlatAppearance.BorderSize = 0;
            btnShowDeviceMeta.Click += (s, e) => {
                if (collapsibleRightInspector != null)
                {
                    collapsibleRightInspector.Visible = !collapsibleRightInspector.Visible;
                    if (btnToggleRightInspector != null) HighlightLayoutBtn(btnToggleRightInspector, collapsibleRightInspector.Visible);
                }
            };
            cardShare.Controls.Add(lShareTitle);
            cardShare.Controls.Add(lShareDesc);
            cardShare.Controls.Add(codeBox);
            cardShare.Controls.Add(shareBtns);
            cardShare.Controls.Add(btnShowDeviceMeta);
            pnlOxaamPortal.Controls.Add(cardShare);

            // COLUMN 2: CONNECT (REMOTE DESK) - Clean Aligned Layout (zero overlap)
            flipperConnect = new ModernCardFlipper {
                Size = new Size(portalInnerW, colH),
                Location = isTwoCol ? new Point(portalInnerW + 24, 42) : new Point(12, 42 + colH + 14)
            };

            // FRONT VIEW: Connection Actions
            Label lConnTitle = new Label { Text = "📤  Connect to Remote Desk", Font = new Font("Segoe UI", 10.5f, FontStyle.Bold), ForeColor = ThemePalette.ColorTextPrimary, Location = new Point(14, 14), AutoSize = true, UseMnemonic = false };
            Label lConnDesc = new Label { Text = "Enter partner Desk ID (JDX-###-###-###-###, password optional):", Font = new Font("Segoe UI", 8.2f), ForeColor = ThemePalette.ColorTextSecondary, Location = new Point(14, 38), AutoSize = true, UseMnemonic = false };
            Label lDeskPresence = new Label { Text = "⏳ Waiting for partner workstation online presence...", Font = new Font("Segoe UI", 7.8f), ForeColor = ThemePalette.ColorTextSecondary, Location = new Point(14, 114), AutoSize = true, UseMnemonic = false };

            int connectBtnW = 96;
            int targetInputW = Math.Max(120, portalInnerW - 28 - connectBtnW - 8);
            modernCardTargetBox = new ModernTextBox { Location = new Point(14, 66), Size = new Size(targetInputW, 38), AutoFormatDeskId = true };
            if (txtCardTargetId == null) txtCardTargetId = new TextBox();
            modernCardTargetBox.TextChangedCustom += (s, e) => {
                txtCardTargetId.Text = modernCardTargetBox.Text;
                if (txtTargetId != null && txtTargetId.Text != modernCardTargetBox.Text)
                    txtTargetId.Text = modernCardTargetBox.Text;
                bool online = IsPartnerOnlineOnLan(modernCardTargetBox.Text);
                lDeskPresence.Text = online ? "🟢 Partner workstation online on LAN" : "⏳ Waiting for partner workstation online presence...";
                lDeskPresence.ForeColor = online ? ThemePalette.ColorAccentEmerald : ThemePalette.ColorTextSecondary;
            };

            btnCardConnect = new ModernButton { Text = "⚡ Connect", Size = new Size(connectBtnW, 38), Location = new Point(modernCardTargetBox.Right + 8, 66), NormalColor = Color.FromArgb(239, 51, 64), HoverColor = Color.FromArgb(220, 38, 38) };
            btnCardConnect.Click += (s, e) => {
                if (txtTargetId != null) txtTargetId.Text = modernCardTargetBox.Text.Trim();
                ToggleSessionConnection();
            };

            cboSavedFleet = new ComboBox { Location = new Point(14, 144), Size = new Size(Math.Max(160, portalInnerW - 28), 28), DropDownStyle = ComboBoxStyle.DropDownList, BackColor = ThemePalette.ColorBgInput, ForeColor = ThemePalette.ColorTextPrimary, Font = new Font("Segoe UI", 8.5f) };
            cboSavedFleet.Items.Add("-- Quick Select Fleet Workstation --");
            if (db != null && db.Devices != null)
            {
                foreach (var d in db.Devices)
                {
                    string fmtId = DeskIdentityService.Instance.FormatId(d.id);
                    cboSavedFleet.Items.Add(string.Format("{0} ({1}) [{2}]", d.name, fmtId, d.group ?? "Default"));
                }
            }
            cboSavedFleet.SelectedIndex = 0;
            cboSavedFleet.SelectedIndexChanged += (s, e) => {
                if (cboSavedFleet.SelectedIndex > 0 && db != null && db.Devices != null)
                {
                    int devIdx = cboSavedFleet.SelectedIndex - 1;
                    if (devIdx >= 0 && devIdx < db.Devices.Count)
                    {
                        modernCardTargetBox.Text = DeskIdentityService.Instance.FormatId(db.Devices[devIdx].id);
                    }
                }
            };

            flipperConnect.FrontView.Controls.Add(lConnTitle);
            flipperConnect.FrontView.Controls.Add(lConnDesc);
            flipperConnect.FrontView.Controls.Add(lDeskPresence);
            flipperConnect.FrontView.Controls.Add(modernCardTargetBox);
            flipperConnect.FrontView.Controls.Add(btnCardConnect);
            flipperConnect.FrontView.Controls.Add(cboSavedFleet);

            // BACK VIEW: Telemetry & Cipher
            Label lBackTitle = new Label { Text = "🛡️ Telemetry & Security Cipher", Font = new Font("Segoe UI", 10.5f, FontStyle.Bold), ForeColor = Color.FromArgb(56, 189, 248), Location = new Point(14, 12), AutoSize = true };
            ModernSwitch swHwAccel = new ModernSwitch { LabelText = "GDI+ Blit", Checked = true, Location = new Point(14, 42), Size = new Size(110, 22) };
            ModernSwitch swDirectLan = new ModernSwitch { LabelText = "LAN Fallback", Checked = db.Settings.connection.directConnections, Location = new Point(130, 42), Size = new Size(120, 22) };
            swDirectLan.CheckedChanged += (s, e) => {
                db.Settings.connection.directConnections = swDirectLan.Checked;
                db.Save();
                ShowToast("LAN fallback: " + (swDirectLan.Checked ? "ON" : "OFF"));
            };

            FlowLayoutPanel flowCipher = new FlowLayoutPanel { Location = new Point(14, 72), Size = new Size(portalInnerW - 28, 54), FlowDirection = FlowDirection.LeftToRight, WrapContents = true };
            Action<string, string> addTelemTag = (k, v) => {
                Panel tp = new Panel { Size = new Size(82, 42), Margin = new Padding(0, 0, 4, 0), BackColor = ThemePalette.ColorBgInput, BorderStyle = BorderStyle.FixedSingle };
                Label tk = new Label { Text = k, Font = new Font("Segoe UI", 6.5f), ForeColor = ThemePalette.ColorTextSecondary, Location = new Point(3, 1), AutoSize = true };
                Label tv = new Label { Text = v, Font = new Font("Segoe UI", 7.2f, FontStyle.Bold), ForeColor = Color.FromArgb(56, 189, 248), Location = new Point(3, 16), AutoSize = true };
                tp.Controls.Add(tk);
                tp.Controls.Add(tv);
                flowCipher.Controls.Add(tp);
            };

            addTelemTag("Cipher", "AES-256");
            addTelemTag("Relay Port", db.Settings.connection.relayPort > 0 ? db.Settings.connection.relayPort.ToString() : "8088");
            addTelemTag("LAN IP", GetLocalLanIp());
            addTelemTag("FPS", "60 FPS");

            flipperConnect.BackView.Controls.Add(lBackTitle);
            flipperConnect.BackView.Controls.Add(swHwAccel);
            flipperConnect.BackView.Controls.Add(swDirectLan);
            flipperConnect.BackView.Controls.Add(flowCipher);

            pnlOxaamPortal.Controls.Add(flipperConnect);
            cardContainer.Controls.Add(pnlOxaamPortal);

            y += portalH + 16;

            // CARD 2.5: DISCOVERED ON LOCAL NETWORK (Nearby Desks) - 3D Floating Card
            cardDiscovered = new Panel {
                Size = new Size(containerW, 134),
                Location = new Point(0, y),
                BackColor = Color.Transparent
            };
            cardDiscovered.Paint += (s, e) => {
                ThemePalette.DrawFloatingCard(e.Graphics, new Rectangle(0, 0, cardDiscovered.Width - 1, cardDiscovered.Height - 1), ThemePalette.ColorBgCard, Color.FromArgb(16, 185, 129), ThemePalette.ColorShadow, 10);
            };

            Label lDiscTitle = new Label { Text = "📡  Discovered on Local Network (Nearby Desks)", Font = new Font("Segoe UI", 11f, FontStyle.Bold), ForeColor = ThemePalette.ColorTextPrimary, Location = new Point(14, 10), AutoSize = true };
            cardDiscovered.Controls.Add(lDiscTitle);

            ModernButton btnDiscScan = new ModernButton {
                Text = "🔄 Scan LAN",
                Size = new Size(88, 22),
                Location = new Point(containerW - 106, 10),
                NormalColor = Color.FromArgb(40, 53, 76),
                HoverColor = Color.FromArgb(16, 185, 129)
            };
            btnDiscScan.Click += (s, e) => {
                LanDiscoveryEngine.Instance.BroadcastQuery("*");
                ShowToast("Probing local network (UDP 8089)...");
                UpdateDiscoveredDesksContent();
            };
            cardDiscovered.Controls.Add(btnDiscScan);

            flowDiscoveredDesks = new FlowLayoutPanel {
                Location = new Point(14, 38),
                Size = new Size(containerW - 28, 86),
                FlowDirection = FlowDirection.LeftToRight,
                AutoScroll = true,
                BackColor = Color.Transparent
            };
            cardDiscovered.Controls.Add(flowDiscoveredDesks);
            UpdateDiscoveredDesksContent();

            cardContainer.Controls.Add(cardDiscovered);
            y += 144;

            // CARD 3: RECENT CONNECTIONS (3D Floating Card)
            cardRecent = new Panel { Size = new Size(containerW, 124), Location = new Point(0, y), BackColor = Color.Transparent };
            cardRecent.Paint += (s, e) => {
                ThemePalette.DrawFloatingCard(e.Graphics, new Rectangle(0, 0, cardRecent.Width - 1, cardRecent.Height - 1), ThemePalette.ColorBgCard, ThemePalette.ColorBorderCard, ThemePalette.ColorShadow, 10);
            };

            Label lRecTitle = new Label { Text = "🕒  Recent Workstations", Font = new Font("Segoe UI", 11f, FontStyle.Bold), ForeColor = ThemePalette.ColorTextPrimary, Location = new Point(14, 10), AutoSize = true };
            cardRecent.Controls.Add(lRecTitle);

            if (dynamicDesktops.Count == 0)
            {
                Label lRecEmpty = new Label { Text = "No remote workstations saved yet.", Font = new Font("Segoe UI", 8.8f, FontStyle.Bold), ForeColor = ThemePalette.ColorTextSecondary, Location = new Point(14, 38), AutoSize = true };
                Label lRecSub = new Label { Text = "When you connect to remote computers, they will appear here for fast 1-click reconnect.", Font = new Font("Segoe UI", 8f), ForeColor = ThemePalette.ColorTextSecondary, Location = new Point(14, 62), AutoSize = true };
                cardRecent.Controls.Add(lRecEmpty);
                cardRecent.Controls.Add(lRecSub);
            }
            else
            {
                FlowLayoutPanel flowRecents = new FlowLayoutPanel { Location = new Point(14, 36), Size = new Size(containerW - 28, 76), FlowDirection = FlowDirection.LeftToRight, AutoScroll = true, BackColor = Color.Transparent };
                foreach (SimulatorDesktop target in dynamicDesktops)
                {
                    Panel p = new Panel { Size = new Size(210, 58), BackColor = Color.Transparent, Margin = new Padding(0, 0, 10, 0), Padding = new Padding(6) };
                    SimulatorDesktop t = target;
                    p.Paint += (ps, pe) => {
                        ThemePalette.DrawFloatingCard(pe.Graphics, new Rectangle(0, 0, p.Width - 1, p.Height - 1), ThemePalette.ColorBgCardHeader, t.AccentColor, ThemePalette.ColorShadow, 6);
                    };
                    Label ln = new Label { Text = "💻 " + target.Name, Font = new Font("Segoe UI", 8f, FontStyle.Bold), ForeColor = ThemePalette.ColorTextPrimary, Location = new Point(6, 6), Size = new Size(172, 16), AutoSize = false, AutoEllipsis = true, BackColor = Color.Transparent };
                    Label lid = new Label { Text = target.RemoteId, Font = new Font("Consolas", 7.5f), ForeColor = target.AccentColor, Location = new Point(6, 26), Size = new Size(130, 15), AutoSize = false, AutoEllipsis = true, BackColor = Color.Transparent };
                    Button bDel = CreateStationDeleteButton(t, 182, 4, 22, 20);
                    ModernButton bc = new ModernButton { Text = "Connect", Size = new Size(62, 22), Location = new Point(140, 29), NormalColor = target.AccentColor, HoverColor = Color.FromArgb(2, 132, 199) };
                    bc.Click += (s, e) => ToggleSessionConnection(t);
                    p.Controls.Add(ln);
                    p.Controls.Add(lid);
                    p.Controls.Add(bDel);
                    p.Controls.Add(bc);
                    flowRecents.Controls.Add(p);
                }
                cardRecent.Controls.Add(flowRecents);
            }

            cardContainer.Controls.Add(cardRecent);
            panelWelcomeCards.Controls.Add(cardContainer);
            lastRelayoutWidth = -1;
            RelayoutWelcomeCards();
        }

        private void UpdateDiscoveredDesksContent()
        {
            if (flowDiscoveredDesks == null || flowDiscoveredDesks.IsDisposed) return;
            try
            {
                flowDiscoveredDesks.SuspendLayout();
                flowDiscoveredDesks.Controls.Clear();

                List<DiscoveredDeskInfo> desks = LanDiscoveryEngine.Instance.GetDiscoveredDesks();
                if (desks == null || desks.Count == 0)
                {
                    Label lDiscEmpty = new Label {
                        Text = "📡 Scanning local Wi-Fi / LAN (UDP 8089)... Other jDroid-X Desks will appear automatically here.",
                        Font = new Font("Segoe UI", 8.5f, FontStyle.Italic),
                        ForeColor = ThemePalette.ColorTextSecondary,
                        Location = new Point(4, 12),
                        AutoSize = true
                    };
                    flowDiscoveredDesks.Controls.Add(lDiscEmpty);
                }
                else
                {
                    foreach (DiscoveredDeskInfo d in desks)
                    {
                        DiscoveredDeskInfo deskItem = d;
                        Panel p = new Panel {
                            Size = new Size(230, 72),
                            BackColor = Color.Transparent,
                            Margin = new Padding(0, 0, 10, 0),
                            Padding = new Padding(6)
                        };
                        p.Paint += (ps, pe) => {
                            ThemePalette.DrawFloatingCard(pe.Graphics, new Rectangle(0, 0, p.Width - 1, p.Height - 1), ThemePalette.ColorBgCardHeader, Color.FromArgb(16, 185, 129), ThemePalette.ColorShadow, 6);
                        };
                        string devTag = string.IsNullOrEmpty(deskItem.deviceTypeLabel) ? "Desk" : deskItem.deviceTypeLabel;
                        string locTag = string.IsNullOrEmpty(deskItem.locationTag) ? "LAN" : deskItem.locationTag;
                        Label ln = new Label {
                            Text = "[" + devTag + "] " + (string.IsNullOrEmpty(deskItem.machineName) ? "Remote Desk" : deskItem.machineName),
                            Font = new Font("Segoe UI", 8.2f, FontStyle.Bold),
                            ForeColor = ThemePalette.ColorTextPrimary,
                            Location = new Point(6, 6),
                            AutoSize = true,
                            BackColor = Color.Transparent
                        };
                        Label lid = new Label {
                            Text = deskItem.formattedDeskId,
                            Font = new Font("Consolas", 7.8f, FontStyle.Bold),
                            ForeColor = Color.FromArgb(56, 189, 248),
                            Location = new Point(6, 26),
                            AutoSize = true,
                            BackColor = Color.Transparent
                        };
                        Label lep = new Label {
                            Text = (deskItem.ip ?? "") + ":" + deskItem.port + " ● " + locTag,
                            Font = new Font("Segoe UI", 6.8f),
                            ForeColor = Color.FromArgb(16, 185, 129),
                            Location = new Point(6, 46),
                            AutoSize = true,
                            BackColor = Color.Transparent
                        };
                        ModernButton bc = new ModernButton {
                            Text = "⚡ Connect",
                            Size = new Size(72, 26),
                            Location = new Point(148, 36),
                            NormalColor = Color.FromArgb(16, 185, 129),
                            HoverColor = Color.FromArgb(5, 150, 105)
                        };
                        bc.Click += (s, e) => {
                            if (txtTargetId != null) txtTargetId.Text = deskItem.deskId;
                            if (modernCardTargetBox != null) modernCardTargetBox.Text = deskItem.deskId;
                            ToggleSessionConnection();
                        };

                        p.Controls.Add(ln);
                        p.Controls.Add(lid);
                        p.Controls.Add(lep);
                        p.Controls.Add(bc);
                        flowDiscoveredDesks.Controls.Add(p);
                    }
                }
            }
            finally
            {
                flowDiscoveredDesks.ResumeLayout(true);
            }
        }

        private ToolTip fullDeskToolTip = new ToolTip { AutoPopDelay = 5000, InitialDelay = 300, ReshowDelay = 200, ShowAlways = true };
        private Dictionary<string, Button> fullDeskCanonicalBtns = new Dictionary<string, Button>();

        private void BuildFloatingSessionToolbar()
        {
            sessionFloatingToolbar.Controls.Clear();

            FlowLayoutPanel leftTools = new FlowLayoutPanel { Dock = DockStyle.Left, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, AutoSize = true };

            Button btnSmartFit = CreateToolbarBtn("📐 " + smartFitMode, (s, e) => {
                if (smartFitMode == "SmartFit") smartFitMode = "Original 1:1";
                else if (smartFitMode == "Original 1:1") smartFitMode = "Stretch";
                else smartFitMode = "SmartFit";
                ((Button)s).Text = "📐 " + smartFitMode;
                viewportCanvas.Invalidate();
                ShowToast("Scaling Mode: " + smartFitMode);
            });

            Button btnMirror = CreateToolbarBtn("🛡️ " + (isLiveScreenMirror ? "Loopback Shield (ON)" : "Anti-Recursion Shield"), (s, e) => {
                isLiveScreenMirror = !isLiveScreenMirror;
                ((Button)s).Text = "🛡️ " + (isLiveScreenMirror ? "Loopback Shield (ON)" : "Anti-Recursion Shield");
                viewportCanvas.Invalidate();
                ShowToast(isLiveScreenMirror ? "Loopback Shield Active: Infinite mirror recursion prevented." : "Direct Remote Stream Mode Active.");
            });

            Button btnCad = CreateToolbarBtn("⌨️ SAS", (s, e) => {
                SendRemoteAdminCommand("cad");
                ShowToast("Injected Remote SAS (Ctrl+Alt+Del).");
            });
            Button btnTaskMgr = CreateToolbarBtn("⚙️ TaskMgr", (s, e) => {
                SendRemoteAdminCommand("taskmgr");
                ShowToast("Launched Remote Task Manager (Admin).");
            });
            Button btnCmd = CreateToolbarBtn("💻 Cmd", (s, e) => {
                SendRemoteAdminCommand("cmd");
                ShowToast("Launched Remote Admin Command Prompt.");
            });
            Button btnExplorer = CreateToolbarBtn("📁 Explorer", (s, e) => {
                SendRemoteAdminCommand("explorer");
                ShowToast("Opened Remote Windows Explorer.");
            });
            Button btnLock = CreateToolbarBtn("🔒 Lock", (s, e) => {
                SendRemoteAdminCommand("lock");
                ShowToast("Locked Remote Workstation.");
            });
            Button btnImmersive = CreateToolbarBtn("⛶ Immersive (F11)", (s, e) => ToggleImmersiveZenMode());

            // Tier-Encapsulated Canonical Actions (Desk > Mini > Web) via DeskSessionToolbarBuilder SSOT (zero duplication)
            fullDeskCanonicalBtns = DeskSessionToolbarBuilder.BuildToolbarButtonsForTier(
                this, this, TierCapability.Desk, leftTools, fullDeskToolTip, compactIcons: false);
            leftTools.Controls.Add(btnSmartFit);
            leftTools.Controls.Add(btnImmersive);
            leftTools.Controls.Add(btnMirror);
            leftTools.Controls.Add(btnCad);
            leftTools.Controls.Add(btnTaskMgr);
            leftTools.Controls.Add(btnCmd);
            leftTools.Controls.Add(btnExplorer);
            leftTools.Controls.Add(btnLock);
            if (fullDeskCanonicalBtns.ContainsKey("elevation")) fullDeskCanonicalBtns["elevation"].BringToFront();

            FlowLayoutPanel rightHUD = new FlowLayoutPanel { Dock = DockStyle.Right, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, AutoSize = true };
            lblSessionTelemetryHUD = new Label { Text = "⏳ Awaiting Stream...", Font = new Font("Segoe UI", 8f, FontStyle.Bold), ForeColor = Color.FromArgb(148, 163, 184), AutoSize = true, Margin = new Padding(0, 6, 8, 0) };

            ModernButton btnDisconnect = new ModernButton { Text = "❌ Close", NormalColor = Color.FromArgb(239, 51, 64), HoverColor = Color.FromArgb(220, 38, 38), Size = new Size(74, 24) };
            btnDisconnect.Click += (s, e) => {
                if (isSessionActive) ToggleSessionConnection();
                else ShowToast("No active session.");
            };

            rightHUD.Controls.Add(lblSessionTelemetryHUD);
            rightHUD.Controls.Add(btnDisconnect);

            sessionFloatingToolbar.Controls.Add(rightHUD);
            sessionFloatingToolbar.Controls.Add(leftTools);
            DeskSessionToolbarBuilder.UpdateCanonicalButtonStates(this, fullDeskCanonicalBtns, compactIcons: false);
        }

        private Button CreateToolbarBtn(string text, EventHandler onClick)
        {
            Button btn = new Button
            {
                Text = text,
                AutoSize = true,
                Height = 24,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(30, 41, 59),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 7.5f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 2, 6, 0)
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.Click += onClick;
            return btn;
        }

        // ======================================================================
        // JDROID-X COMPONENT HELPERS (SCREENSHOT, CLIPBOARD, INPUT LOCK, SWITCH SIDES)
        // ======================================================================

        private void CaptureRemoteScreenshot()
        {
            try
            {
                Bitmap snap = null;
                lock (frameLock)
                {
                    if (latestRemoteFrame != null)
                    {
                        snap = new Bitmap(latestRemoteFrame);
                    }
                }

                if (snap == null && viewportCanvas != null && viewportCanvas.Width > 0 && viewportCanvas.Height > 0)
                {
                    snap = new Bitmap(viewportCanvas.Width, viewportCanvas.Height);
                    viewportCanvas.DrawToBitmap(snap, new Rectangle(0, 0, snap.Width, snap.Height));
                }

                if (snap != null)
                {
                    string picDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "jDroid-X-Desk", "Screenshots");
                    if (!Directory.Exists(picDir)) Directory.CreateDirectory(picDir);

                    string targetTag = !string.IsNullOrEmpty(activeReceiverTargetId) ? activeReceiverTargetId : (connectedTargetDesktop != null ? connectedTargetDesktop.RemoteId : "Remote");
                    string fileName = string.Format("Desk_{0}_{1:yyyyMMdd_HHmmss}.png", targetTag, DateTime.Now);
                    string fullPath = Path.Combine(picDir, fileName);

                    snap.Save(fullPath, ImageFormat.Png);

                    // Copy snapshot to Windows clipboard
                    Thread t = new Thread(() => {
                        try { Clipboard.SetImage(snap); } catch { }
                    });
                    t.SetApartmentState(ApartmentState.STA);
                    t.IsBackground = true;
                    t.Start();

                    ShowToast("📸 Screenshot saved: " + fileName + " & copied to clipboard!");
                }
                else
                {
                    ShowToast("⚠️ No active remote frame to capture.");
                }
            }
            catch (Exception ex)
            {
                ShowToast("Screenshot error: " + ex.Message);
            }
        }

        private void SyncLocalClipboardToRemote()
        {
            SynchronizeClipboardNow(false);
        }

        private void ToggleBlockRemoteUserInput(Button btn)
        {
            isRemoteInputBlockedByViewer = !isRemoteInputBlockedByViewer;
            SendRemoteAdminCommand(isRemoteInputBlockedByViewer ? "block_input_on" : "block_input_off");
            if (btn != null && !btn.IsDisposed)
            {
                bool compact = btn.Width <= 44;
                btn.Text = compact
                    ? (isRemoteInputBlockedByViewer ? "🔓" : "🚫")
                    : (isRemoteInputBlockedByViewer ? "🔓 Unblock Input" : "🚫 Block Input");
                DeskSessionToolbarBuilder.StyleColorfulActionButton(btn, isRemoteInputBlockedByViewer ? Color.FromArgb(220, 38, 38) : Color.FromArgb(239, 68, 68), isRemoteInputBlockedByViewer);
            }
            ShowToast(isRemoteInputBlockedByViewer ? "🚫 Remote user input disabled." : "🔓 Remote user input restored.");
        }

        public void OpenRemoteFileManager()
        {
            string targetId = !string.IsNullOrEmpty(activeReceiverTargetId) ? activeReceiverTargetId : (connectedTargetDesktop != null ? connectedTargetDesktop.RemoteId : "");
            if (ActiveMiniForm != null && !ActiveMiniForm.IsDisposed && ActiveMiniForm.Visible)
            {
                try { ActiveMiniForm.Hide(); } catch { }
            }
            if (!this.Visible || this.WindowState == FormWindowState.Minimized)
            {
                ShowFullConsole();
            }
            SwitchWorkspaceView("FileTransfer");
            ShowToast("📁 File Transfer Workspace activated for Desk: " + targetId);
        }

        public void RequestSwitchSides()
        {
            string localDeskId = currentHostDesktop != null ? currentHostDesktop.RemoteId : "";
            bool wasViewer = isSessionActive && !string.IsNullOrEmpty(activeReceiverTargetId);
            string peerId = wasViewer ? activeReceiverTargetId : lastHostViewerId;

            if (string.IsNullOrEmpty(peerId))
            {
                ShowToast("No active peer connected to swap sides with.");
                return;
            }

            Dictionary<string, object> ev = new Dictionary<string, object>();
            ev["cmd"] = "switch_sides";
            ev["viewerDeskId"] = localDeskId;
            SendDirectAdminCommand(peerId, ev);

            if (wasViewer)
            {
                // Desk1 (Viewer) -> becomes Host: release viewer stream & authorize peer
                try { AbortSessionConnection("Swapped roles: This desk is now Host for " + peerId); } catch { }
                EmbeddedRelayServer.Instance.AuthorizeViewer(peerId);
                isHostServingRemoteClient = true;
                lastHostViewerId = peerId;
                ShowToast("⇔ Swapped Sides: This desk is now HOST. Awaiting " + peerId + "...");
            }
            else
            {
                // Desk2 (Host) -> becomes Viewer: connect back to peerId
                ShowToast("⇔ Swapping Sides: Connecting as Client to " + peerId + "...");
                ThreadPool.QueueUserWorkItem(delegate {
                    Thread.Sleep(450);
                    if (this.IsHandleCreated && !this.IsDisposed)
                    {
                        this.BeginInvoke(new Action(() => ConnectAsSwappedViewer(peerId)));
                    }
                });
            }
        }

        private void ConnectAsSwappedViewer(string targetDeskId)
        {
            if (string.IsNullOrEmpty(targetDeskId)) return;
            isHostServingRemoteClient = false;
            if (ActiveMiniForm != null && !ActiveMiniForm.IsDisposed)
            {
                ActiveMiniForm.ConnectToDesk(targetDeskId);
                return;
            }
            if (!this.Visible)
            {
                this.ShowInTaskbar = true;
                this.Visible = true;
                if (this.WindowState == FormWindowState.Minimized) this.WindowState = FormWindowState.Normal;
                this.BringToFront();
            }
            if (txtTargetId != null) txtTargetId.Text = targetDeskId;
            if (modernCardTargetBox != null) modernCardTargetBox.Text = targetDeskId;
            if (!isSessionActive) ToggleSessionConnection();
        }

        private void HandleSwitchSidesRequested(string viewerDeskId)
        {
            if (string.IsNullOrEmpty(viewerDeskId)) return;
            if (this.IsHandleCreated && !this.IsDisposed && this.InvokeRequired)
            {
                this.BeginInvoke(new Action(() => HandleSwitchSidesRequested(viewerDeskId)));
                return;
            }
            if (isSessionActive)
            {
                // Currently Viewer -> become Host for peer
                ShowToast("⇔ Remote desk initiated swap. This desk is now HOST for " + viewerDeskId + ".");
                try { AbortSessionConnection("Swapped roles: This desk is now Host."); } catch { }
                EmbeddedRelayServer.Instance.AuthorizeViewer(viewerDeskId);
                isHostServingRemoteClient = true;
                lastHostViewerId = viewerDeskId;
                return;
            }

            // Currently Host -> become Viewer and connect to peer
            ShowToast("⇔ Remote desk initiated swap. Connecting back to " + viewerDeskId + "...");
            ThreadPool.QueueUserWorkItem(delegate {
                Thread.Sleep(450);
                if (this.IsHandleCreated && !this.IsDisposed)
                {
                    this.BeginInvoke(new Action(() => ConnectAsSwappedViewer(viewerDeskId)));
                }
            });
        }

        private string PromptSingleLineInput(IWin32Window owner, string title, string labelText, string confirmText)
        {
            using (Form prompt = new Form())
            {
                prompt.Width = 440;
                prompt.Height = 165;
                prompt.Text = title;
                prompt.StartPosition = FormStartPosition.CenterParent;
                bool isDarkDlg = ThemePalette.IsDarkTheme;
                prompt.BackColor = isDarkDlg ? Color.FromArgb(15, 23, 42) : Color.FromArgb(255, 255, 255);
                prompt.ForeColor = isDarkDlg ? Color.White : Color.FromArgb(15, 23, 42);

                Label textLabel = new Label() { Left = 16, Top = 14, Text = labelText, AutoSize = true, ForeColor = prompt.ForeColor, Font = new Font("Segoe UI", 9f, FontStyle.Bold) };
                TextBox textBox = new TextBox() { Left = 16, Top = 40, Width = 390, BackColor = isDarkDlg ? Color.FromArgb(30, 41, 59) : ThemePalette.ColorBgInput, ForeColor = prompt.ForeColor, Font = new Font("Segoe UI", 9.5f) };
                Button confirmation = new Button() { Text = confirmText, Left = 246, Width = 76, Top = 80, DialogResult = DialogResult.OK, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(16, 185, 129), ForeColor = Color.White, Font = new Font("Segoe UI", 8.5f, FontStyle.Bold) };
                confirmation.FlatAppearance.BorderSize = 0;
                Button cancel = new Button() { Text = "Cancel", Left = 330, Width = 76, Top = 80, DialogResult = DialogResult.Cancel, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(51, 65, 85), ForeColor = Color.White, Font = new Font("Segoe UI", 8.5f) };
                cancel.FlatAppearance.BorderSize = 0;

                confirmation.Click += (sender, e) => { prompt.Close(); };
                prompt.Controls.Add(textLabel);
                prompt.Controls.Add(textBox);
                prompt.Controls.Add(confirmation);
                prompt.Controls.Add(cancel);
                prompt.AcceptButton = confirmation;
                prompt.CancelButton = cancel;

                if (prompt.ShowDialog(owner ?? this) == DialogResult.OK && !string.IsNullOrEmpty(textBox.Text))
                {
                    return textBox.Text.Trim();
                }
            }
            return null;
        }

        public void OpenInSessionChat()
        {
            IWin32Window dlgOwner = (miniDeskForm != null && !miniDeskForm.IsDisposed && miniDeskForm.Visible) ? (IWin32Window)miniDeskForm : this;
            string msg = PromptSingleLineInput(dlgOwner, "💬 jDroid-X In-Session Chat", "Message to Remote Operator:", "Send");
            if (!string.IsNullOrEmpty(msg))
            {
                string myId = currentHostDesktop != null ? currentHostDesktop.RemoteId : "Operator";
                Dictionary<string, object> chatEv = new Dictionary<string, object>();
                chatEv["sender"] = myId;
                chatEv["text"] = msg;
                SendRemoteInput("chat", chatEv);
                ShowToast("💬 Sent: " + msg);
            }
        }

        private void ReleaseAllModifierKeys()
        {
            try {
                // INP-05: Release stuck Ctrl, Alt, Shift, and Windows keys on focus loss or disconnect via InputInjectionService
                var inj = InputInjectionService.Instance;
                inj.InjectKey(0x11, true); // VK_CONTROL
                inj.InjectKey(0x12, true); // VK_MENU (Alt)
                inj.InjectKey(0x10, true); // VK_SHIFT
                inj.InjectKey(0x5B, true); // VK_LWIN
                inj.InjectKey(0x5C, true); // VK_RWIN
            } catch { }
        }

        private void ToggleImmersiveZenMode()
        {
            isImmersiveZenMode = !isImmersiveZenMode;
            if (topHeaderBar != null) topHeaderBar.Visible = !isImmersiveZenMode;
            if (activityBar != null) activityBar.Visible = !isImmersiveZenMode;
            if (mainTabBar != null) mainTabBar.Visible = !isImmersiveZenMode;
            if (localBar != null) localBar.Visible = !isImmersiveZenMode;
            if (sessionFloatingToolbar != null) sessionFloatingToolbar.Visible = !isImmersiveZenMode;
            if (collapsibleLeftDrawer != null) collapsibleLeftDrawer.Visible = !isImmersiveZenMode;
            if (collapsibleRightInspector != null) collapsibleRightInspector.Visible = !isImmersiveZenMode;
            if (collapsibleBottomDock != null) collapsibleBottomDock.Visible = !isImmersiveZenMode;

            if (isImmersiveZenMode)
            {
                smartFitMode = "Stretch"; // Edge-to-edge canvas with zero wasted pillarbox borders
                if (pnlRdpPinBar == null) BuildRdpFloatingPinBar();
                if (pnlRdpPinBar != null)
                {
                    pnlRdpPinBar.Visible = true;
                    pnlRdpPinBar.BringToFront();
                    UpdateRdpPinBarStatus();
                }
                ShowToast("Entered Immersive Fullscreen Mode (Press F11 or Esc to exit)");
            }
            else
            {
                if (pnlRdpPinBar != null) pnlRdpPinBar.Visible = false;
                if (currentConnectionState == SessionConnectionState.Connected)
                {
                    if (sessionFloatingToolbar != null) sessionFloatingToolbar.Visible = true;
                    if (localBar != null) localBar.Visible = true;
                }
                ShowToast("Exited Immersive Mode");
            }
            this.PerformLayout();
            if (viewportCanvas != null && !viewportCanvas.IsDisposed) viewportCanvas.Invalidate();
        }

        private void BuildRdpFloatingPinBar()
        {
            if (pnlRdpPinBar != null) return;
            pnlRdpPinBar = new Panel
            {
                Size = new Size(580, 36),
                BackColor = Color.Transparent,
                Padding = new Padding(6, 4, 6, 4),
                Visible = false
            };
            pnlRdpPinBar.Location = new Point(Math.Max(10, (this.ClientSize.Width - pnlRdpPinBar.Width) / 2), 0);
            this.Resize += (s, e) => {
                if (pnlRdpPinBar != null)
                    pnlRdpPinBar.Location = new Point(Math.Max(10, (this.ClientSize.Width - pnlRdpPinBar.Width) / 2), 0);
            };

            pnlRdpPinBar.Paint += (s, e) => {
                Rectangle r = new Rectangle(0, 0, pnlRdpPinBar.Width - 1, pnlRdpPinBar.Height - 1);
                ThemePalette.DrawFloatingCard(e.Graphics, r, ThemePalette.ColorBgCardElevated, ThemePalette.ColorBorderCard, ThemePalette.ColorShadow, 8);
            };

            FlowLayoutPanel pinFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Color.Transparent };

            btnRdpPinToggle = CreateToolbarBtn(isRdpPinBarPinned ? "📌 Pinned" : "📍 Auto-Hide", (s, e) => {
                isRdpPinBarPinned = !isRdpPinBarPinned;
                btnRdpPinToggle.Text = isRdpPinBarPinned ? "📌 Pinned" : "📍 Auto-Hide";
                ShowToast(isRdpPinBarPinned ? "Pin Bar Locked at Top" : "Pin Bar will auto-hide");
            });

            lblRdpPinStatus = new Label
            {
                Text = "🟢 Live Remote Desktop",
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(56, 189, 248),
                AutoSize = true,
                Margin = new Padding(8, 6, 8, 0)
            };

            Button btnToggleFit = CreateToolbarBtn("📐 " + smartFitMode, (s, e) => {
                if (smartFitMode == "Stretch") smartFitMode = "SmartFit";
                else if (smartFitMode == "SmartFit") smartFitMode = "Original 1:1";
                else smartFitMode = "Stretch";
                ((Button)s).Text = "📐 " + smartFitMode;
                if (viewportCanvas != null) viewportCanvas.Invalidate();
                ShowToast("Scaling Mode: " + smartFitMode);
            });

            Button btnExitImmersive = CreateToolbarBtn("⛶ Exit Zen", (s, e) => ToggleImmersiveZenMode());

            Button btnPinDisconnect = CreateToolbarBtn("✕ Disconnect", (s, e) => {
                if (isImmersiveZenMode) ToggleImmersiveZenMode();
                if (isSessionActive) ToggleSessionConnection();
            });
            btnPinDisconnect.BackColor = Color.FromArgb(239, 68, 68);

            pinFlow.Controls.Add(btnRdpPinToggle);
            pinFlow.Controls.Add(lblRdpPinStatus);
            pinFlow.Controls.Add(btnToggleFit);
            pinFlow.Controls.Add(btnExitImmersive);
            pinFlow.Controls.Add(btnPinDisconnect);

            pnlRdpPinBar.Controls.Add(pinFlow);
            this.Controls.Add(pnlRdpPinBar);
            this.Controls.SetChildIndex(pnlRdpPinBar, 0);
        }

        private void UpdateRdpPinBarStatus()
        {
            if (lblRdpPinStatus != null && !lblRdpPinStatus.IsDisposed)
            {
                string rId = connectedTargetDesktop != null ? connectedTargetDesktop.RemoteId : activeReceiverTargetId;
                lblRdpPinStatus.Text = string.Format("🟢 {0} | {1:0.0} FPS | {2}ms", rId, currentMeasuredFps, lastMeasuredRttMs);
            }
        }


        private void SwitchHostDesktop(SimulatorDesktop newHost)
        {
            if (isSessionActive)
            {
                MessageBox.Show("Please disconnect active session before switching local node identity.", "Notice", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            currentHostDesktop = newHost;
            if (lblLocalId != null) lblLocalId.Text = currentHostDesktop.RemoteId;
            if (lblCardLocalId != null) lblCardLocalId.Text = currentHostDesktop.RemoteId;
            UpdateDrawerForCurrentView("Console");
            BuildWelcomeCardsContent();
            RegisterWithColabRelay();
            ShowToast("Local Host switched to " + newHost.Name);
        }

        private string FindFuzzyMatch(string enteredDigits)
        {
            if (string.IsNullOrEmpty(enteredDigits) || enteredDigits.Length < 6) return null;

            List<string> candidateIds = new List<string>();
            if (dynamicDesktops != null)
            {
                foreach (var d in dynamicDesktops)
                {
                    if (!string.IsNullOrEmpty(d.RemoteId))
                        candidateIds.Add(Regex.Replace(d.RemoteId, @"[^\d]", ""));
                }
            }
            if (db != null && db.Contacts != null)
            {
                foreach (var c in db.Contacts)
                {
                    if (!string.IsNullOrEmpty(c.id))
                        candidateIds.Add(Regex.Replace(c.id, @"[^\d]", ""));
                }
            }
            if (db != null && db.Devices != null)
            {
                foreach (var dev in db.Devices)
                {
                    if (!string.IsNullOrEmpty(dev.id))
                        candidateIds.Add(Regex.Replace(dev.id, @"[^\d]", ""));
                }
            }

            foreach (var cand in candidateIds)
            {
                if (cand == enteredDigits) continue;
                if (cand.Length == enteredDigits.Length)
                {
                    int diff = 0;
                    for (int i = 0; i < cand.Length; i++)
                    {
                        if (cand[i] != enteredDigits[i]) diff++;
                    }
                    if (diff <= 3)
                    {
                        return DeskIdentityService.Instance.FormatId(cand);
                    }
                }
            }
            return null;
        }

        private void ToggleSessionConnection(SimulatorDesktop directTarget = null, string overridePasscode = null)
        {
            if (currentConnectionState == SessionConnectionState.Disconnected || currentConnectionState == SessionConnectionState.Failed)
            {
                string targetId = "";
                if (directTarget != null)
                {
                    string selfIdDirect = (currentHostDesktop != null) ? currentHostDesktop.RemoteId : "";
                    string validDirect, errDirect;
                    if (!DeskSessionToolbarBuilder.ValidateAndNormalizeTargetDeskId(directTarget.RemoteId, selfIdDirect, out validDirect, out errDirect))
                    {
                        ShowToast("Connection Blocked", errDirect, "warning");
                        return;
                    }
                    connectedTargetDesktop = directTarget;
                    targetId = validDirect;
                    txtTargetId.Text = targetId;
                    if (txtCardTargetId != null) txtCardTargetId.Text = targetId;
                    if (modernCardTargetBox != null) modernCardTargetBox.Text = targetId;
                }
                else
                {
                    targetId = txtTargetId.Text.Trim();
                    if (string.IsNullOrEmpty(targetId) && txtCardTargetId != null)
                    {
                        targetId = txtCardTargetId.Text.Trim();
                        txtTargetId.Text = targetId;
                    }

                    // Canonical validation, formatting & anti-mirror + loopback guard (DeskSessionToolbarBuilder SSOT)
                    string selfDeskId = (currentHostDesktop != null) ? currentHostDesktop.RemoteId : "";
                    string validatedTarget;
                    string validationError;
                    if (!DeskSessionToolbarBuilder.ValidateAndNormalizeTargetDeskId(targetId, selfDeskId, out validatedTarget, out validationError))
                    {
                        ShowToast("Connection Blocked", validationError, "warning");
                        if (modernCardTargetBox != null) modernCardTargetBox.Focus();
                        else if (txtCardTargetId != null) txtCardTargetId.Focus();
                        else if (txtTargetId != null) txtTargetId.Focus();
                        return;
                    }
                    if (validatedTarget != targetId)
                    {
                        targetId = validatedTarget;
                        txtTargetId.Text = targetId;
                        if (txtCardTargetId != null) txtCardTargetId.Text = targetId;
                        if (modernCardTargetBox != null) modernCardTargetBox.Text = targetId;
                    }
                    // Soft-warn on 12-digit JDX check-digit mismatch with near-match hint
                    string cleanTargetDigits = DeskIdentityService.Instance.NormalizeId(targetId);
                    if (cleanTargetDigits.Length == 12 && !DeskIdentityService.Instance.IsValidDeskId(targetId))
                    {
                        DiscoveredDeskInfo nearMatch = FindNearMatchOnlineDesk(targetId);
                        string hint = nearMatch != null
                            ? string.Format("\n\nDid you mean online desk {0} ({1})?", nearMatch.formattedDeskId ?? nearMatch.deskId, nearMatch.machineName ?? "LAN Peer")
                            : "";
                        DialogResult dr = MessageBox.Show(
                            this,
                            string.Format("Check-digit mismatch on {0}. This may be a typo.{1}\n\nContinue connecting anyway?", targetId, hint),
                            "Desk ID Typo Check",
                            MessageBoxButtons.YesNo,
                            MessageBoxIcon.Warning);
                        if (dr != DialogResult.Yes) return;
                    }

                    SimulatorDesktop matched = dynamicDesktops.Find(d => d.RemoteId == targetId || d.Name.ToUpper() == targetId.ToUpper());
                    if (matched != null) connectedTargetDesktop = matched;
                    else
                    {
                        // Non-blocking human-in-the-loop typo & check-digit check
                        string cleanEntered = DeskIdentityService.Instance.NormalizeId(targetId);
                        if (cleanEntered.Length == 12 && !DeskIdentityService.Instance.IsValidDeskId(targetId))
                        {
                            ModernNotificationToast.ShowToast("Possible JDX Check-Digit Mismatch", string.Format("'{0}' failed the 12-digit check digit. Please verify the Desk ID.", targetId), "warning");
                        }
                        if (cleanEntered.Length == 9 || cleanEntered.Length == 12)
                        {
                            foreach (var kd in dynamicDesktops)
                            {
                                if (kd == null || string.IsNullOrEmpty(kd.RemoteId)) continue;
                                string cleanKd = DeskIdentityService.Instance.NormalizeId(kd.RemoteId);
                                if (cleanKd.Length == cleanEntered.Length && cleanKd != cleanEntered)
                                {
                                    int diff = 0;
                                    for (int ci = 0; ci < cleanEntered.Length; ci++) if (cleanKd[ci] != cleanEntered[ci]) diff++;
                                    if (diff <= 2)
                                    {
                                        ModernNotificationToast.ShowToast("Possible Desk ID Typo", string.Format("Connecting to {0}. Did you mean {1} ({2})?", targetId, kd.RemoteId, kd.Name), "warning");
                                        break;
                                    }
                                }
                            }
                        }
                        connectedTargetDesktop = new SimulatorDesktop {
                            Key = "CUSTOM",
                            Name = "Workstation (" + targetId + ")",
                            RemoteId = targetId,
                            Passcode = "",
                            Ip = "Remote Node",
                            Role = "Remote Workstation",
                            OsVersion = "Remote Workstation",
                            AccentColor = Color.FromArgb(2, 132, 199),
                            ActiveApps = new[] { "Desktop Session" }
                        };
                    }
                }
                if (!string.IsNullOrWhiteSpace(overridePasscode) && connectedTargetDesktop != null)
                {
                    connectedTargetDesktop.Passcode = overridePasscode.Trim();
                }

                // Multi-Screen / Extended Desktop Connection Type Check (Per-Device Memory)
                pendingOutgoingMonitorIndex = null;
                if (db != null && db.Settings != null && db.Settings.display != null)
                {
                    bool rememberPerDev = db.Settings.display.rememberDeskTypePerDevice;
                    DeskConnectionProfile remembered = rememberPerDev ? db.GetDeskConnectionProfile(targetId) : null;
                    if (remembered != null && remembered.autoFollowNextTime)
                    {
                        pendingOutgoingMonitorIndex = remembered.monitorIndex;
                        currentClientMonitorIdx = (remembered.monitorIndex == -1) ? 3 : remembered.monitorIndex;
                        ShowToast("🖥️ Following remembered desk mode: " + (remembered.deskConnectionType ?? "primary").ToUpperInvariant());
                    }
                    else if (db.Settings.display.promptDeskTypeOnConnect)
                    {
                        IWin32Window dlgOwner = (miniDeskForm != null && !miniDeskForm.IsDisposed && miniDeskForm.Visible) ? (IWin32Window)miniDeskForm : this;
                        using (DeskConnectionTypeDialog modeDlg = new DeskConnectionTypeDialog(targetId, db.Settings.display.defaultDeskConnectionType, rememberPerDev))
                        {
                            if (modeDlg.ShowDialog(dlgOwner) != DialogResult.OK)
                            {
                                return;
                            }
                            pendingOutgoingMonitorIndex = modeDlg.SelectedMonitorIndex;
                            currentClientMonitorIdx = (modeDlg.SelectedMonitorIndex == -1) ? 3 : modeDlg.SelectedMonitorIndex;
                            if (modeDlg.RememberForDevice)
                            {
                                db.SaveDeskConnectionProfile(targetId, null, new DeskConnectionProfile {
                                    deskConnectionType = modeDlg.SelectedDeskType,
                                    monitorIndex = modeDlg.SelectedMonitorIndex,
                                    autoFollowNextTime = true
                                });
                            }
                        }
                    }
                    else
                    {
                        int defIdx = DatabaseContext.MonitorIndexFromDeskType(db.Settings.display.defaultDeskConnectionType);
                        pendingOutgoingMonitorIndex = defIdx;
                        currentClientMonitorIdx = (defIdx == -1) ? 3 : defIdx;
                    }
                }

                // Transition to CONNECTING state with Animated Heartbeat Progress Bar
                currentConnectionState = SessionConnectionState.Connecting;
                isSessionActive = true;
                connectionAttemptStartTime = DateTime.Now;
                connectingPulseFrame = 0;
                connectingProgressPct = 12;
                connectionStageMessage = "Testing Colab Relay / Cloudflare Tunnel...";
                bytesTransferred = 0;
                framesReceivedCount = 0;
                lastFramesCount = 0;
                currentMeasuredFps = 0.0f;

                if (sessionFloatingToolbar != null) sessionFloatingToolbar.Visible = true;
                if (panelWelcomeCards != null) panelWelcomeCards.Visible = false;
                if (viewportCanvas != null) viewportCanvas.Visible = true;
                if (db != null && db.Settings != null && db.Settings.general != null && db.Settings.general.hideLocalTaskbar)
                {
                    if (this.Visible) this.ShowInTaskbar = false;
                    if (miniDeskForm != null && !miniDeskForm.IsDisposed && miniDeskForm.Visible) miniDeskForm.ShowInTaskbar = false;
                }

                // Symmetric ribbon bar buttons in connecting mode
                btnConnect.Visible = false;
                btnConnect.Enabled = false;
                if (btnDisconnect != null)
                {
                    btnDisconnect.Visible = true;
                    btnDisconnect.Text = "✕ Cancel";
                    btnDisconnect.NormalColor = Color.FromArgb(217, 119, 6); // Amber
                    btnDisconnect.HoverColor = Color.FromArgb(180, 83, 9);
                    btnDisconnect.Enabled = true;
                }
                if (lblRemoteStatus != null)
                {
                    lblRemoteStatus.Text = "● Connecting (Heartbeat)...";
                    lblRemoteStatus.ForeColor = Color.FromArgb(245, 158, 11); // Amber
                }
                if (btnCardConnect != null)
                {
                    btnCardConnect.Text = "✕ Cancel";
                    btnCardConnect.NormalColor = Color.FromArgb(217, 119, 6);
                }

                if (connectingAnimationTimer != null) connectingAnimationTimer.Start();

                // Start pulling live remote screen frames via Relay
                StartFrameReceiver(connectedTargetDesktop.RemoteId);

                // Background Automatic Version & Executable Size Synchronization
                CheckAndSyncAppVersion(connectedTargetDesktop.RemoteId);

                db.AddLog("SESSION_ATTEMPT", "P2P_CONNECT", "Initiated connection to " + connectedTargetDesktop.Name + " [" + connectedTargetDesktop.RemoteId + "]");
                viewportCanvas.Invalidate();
            }
            else
            {
                // Disconnect or Cancel active connection
                AbortSessionConnection("User Disconnected");
            }
        }

        public DiscoveredDeskInfo FindNearMatchOnlineDesk(string targetId)
        {
            if (string.IsNullOrEmpty(targetId)) return null;
            string cleanTarget = Regex.Replace(targetId, @"\D", "");
            if (cleanTarget.Length != 9 && cleanTarget.Length != 12) return null;

            List<DiscoveredDeskInfo> desks = LanDiscoveryEngine.Instance.GetDiscoveredDesks();
            if (desks == null || desks.Count == 0) return null;

            DiscoveredDeskInfo best = null;
            int bestDist = 3; // threshold: <= 2 differing digits
            foreach (DiscoveredDeskInfo d in desks)
            {
                if (d == null || !d.isOnline) continue;
                string cand = Regex.Replace(d.deskId ?? d.formattedDeskId ?? "", @"\D", "");
                if (cand.Length != cleanTarget.Length) continue;
                if (cand == cleanTarget) return null; // exact match exists

                int diff = 0;
                for (int i = 0; i < cleanTarget.Length; i++)
                {
                    if (cand[i] != cleanTarget[i]) diff++;
                }
                if (diff > 0 && diff < bestDist)
                {
                    bestDist = diff;
                    best = d;
                }
            }
            return best;
        }

        private void AbortSessionConnection(string reason = null)
        {
            bool wasConnected = (currentConnectionState == SessionConnectionState.Connected);
            string prevTarget = activeReceiverTargetId ?? (connectedTargetDesktop != null ? connectedTargetDesktop.RemoteId : null);
            if (!string.IsNullOrEmpty(prevTarget))
            {
                SendRemoteDisconnectSignal(prevTarget, reason ?? "User Disconnected");
            }

            currentConnectionState = SessionConnectionState.Disconnected;
            isSessionActive = false;
            cachedWinningRelayUrl = null;
            ReleaseAllModifierKeys();
            try { SetHostPrivacyCurtain(false); } catch { }
            isPrivacyModeActive = false;
            if (connectingAnimationTimer != null) connectingAnimationTimer.Stop();
            if (sessionTelemetryTimer != null) sessionTelemetryTimer.Stop();
            StopFrameReceiver();
            if (!isHostServingRemoteClient && !EmbeddedRelayServer.Instance.HasApprovedViewers())
            {
                StopScreenStreamer();
            }

            lock (frameLock)
            {
                if (latestRemoteFrame != null)
                {
                    try { latestRemoteFrame.Dispose(); } catch { }
                    latestRemoteFrame = null;
                }
            }

            StopRecordingIfActive();
            ClearWhiteboardState();
            SetActiveHostMonitorIndex(0);
            if (sessionFloatingToolbar != null) sessionFloatingToolbar.Visible = false;
            if (viewportCanvas != null) viewportCanvas.Visible = false;
            if (panelWelcomeCards != null) panelWelcomeCards.Visible = true;
            if (this.Visible) this.ShowInTaskbar = true;
            if (miniDeskForm != null && !miniDeskForm.IsDisposed && miniDeskForm.Visible) miniDeskForm.ShowInTaskbar = true;

            if (sessionStartTime == DateTime.MinValue) sessionStartTime = DateTime.Now;
            TimeSpan duration = DateTime.Now - sessionStartTime;

            if (wasConnected)
            {
                string sessionNotes = "";
                if (db != null && db.Settings != null && db.Settings.general != null && db.Settings.general.requestComment)
                {
                    try
                    {
                        IWin32Window dlgOwner = (miniDeskForm != null && !miniDeskForm.IsDisposed && miniDeskForm.Visible) ? (IWin32Window)miniDeskForm : this;
                        sessionNotes = PromptSingleLineInput(dlgOwner, "Session Closure Note", "Enter brief comment for this remote session:", "Save Note") ?? "";
                    }
                    catch { }
                }

                db.Sessions.Add(new SessionItem {
                    id = "ses-" + (db.Sessions.Count + 1),
                    targetId = connectedTargetDesktop != null ? connectedTargetDesktop.RemoteId : "Unknown",
                    targetName = connectedTargetDesktop != null ? connectedTargetDesktop.Name : "Remote",
                    type = "Direct P2P",
                    startTime = sessionStartTime.ToString("yyyy-MM-dd HH:mm:ss"),
                    endTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                    durationSeconds = (int)duration.TotalSeconds,
                    status = "Completed",
                    sourceIp = currentHostDesktop != null ? currentHostDesktop.Ip : "127.0.0.1",
                    notes = sessionNotes
                });
                db.AddLog("SESSION_END", "DISCONNECT", "Session closed (" + (int)duration.TotalSeconds + "s)" + (!string.IsNullOrEmpty(sessionNotes) ? " | Note: " + sessionNotes : ""));
                db.Save();
            }

            // Reset symmetric ribbon bar buttons
            btnConnect.Visible = true;
            btnConnect.NormalColor = Color.FromArgb(16, 185, 129);
            btnConnect.Enabled = true;
            if (btnDisconnect != null)
            {
                btnDisconnect.Visible = false;
                btnDisconnect.Text = "✕ Disconnect";
                btnDisconnect.NormalColor = Color.FromArgb(239, 68, 68);
                btnDisconnect.Enabled = false;
            }
            if (lblRemoteStatus != null)
            {
                lblRemoteStatus.Text = "● Ready";
                lblRemoteStatus.ForeColor = Color.FromArgb(148, 163, 184);
            }
            if (btnCardConnect != null)
            {
                btnCardConnect.Text = "⚡ Connect";
                btnCardConnect.NormalColor = Color.FromArgb(16, 185, 129);
            }

            if (!string.IsNullOrEmpty(reason) && reason != "User Disconnected")
            {
                ShowToast(reason);
            }
            else if (wasConnected)
            {
                ShowToast(string.Format("Session closed. Duration: {0}s", (int)duration.TotalSeconds));
            }

            TryApplyDeferredUpdateIfIdle();
        }

        public bool DeleteSavedWorkstation(SimulatorDesktop target)
        {
            if (target == null) return false;
            if (currentHostDesktop != null && !string.IsNullOrEmpty(target.RemoteId) &&
                DeskIdentityService.Instance.IsSelfId(target.RemoteId, currentHostDesktop.RemoteId))
            {
                ShowToast("Local host workstation cannot be deleted.");
                return false;
            }

            bool isTargetActive = isSessionActive && (
                (connectedTargetDesktop != null && ReferenceEquals(connectedTargetDesktop, target)) ||
                (connectedTargetDesktop != null && !string.IsNullOrEmpty(target.RemoteId) && DeskIdentityService.Instance.IsSelfId(connectedTargetDesktop.RemoteId, target.RemoteId)) ||
                (!string.IsNullOrEmpty(activeReceiverTargetId) && !string.IsNullOrEmpty(target.RemoteId) && DeskIdentityService.Instance.IsSelfId(activeReceiverTargetId, target.RemoteId))
            );

            string idDisplay = !string.IsNullOrEmpty(target.RemoteId) ? target.RemoteId : (target.Ip ?? target.Key ?? "Unknown");
            string promptMsg = isTargetActive
                ? string.Format("Workstation \"{0}\" ({1}) has an active remote session. Choose how to handle its relational trail:", target.Name, idDisplay)
                : string.Format("Remove \"{0}\" ({1}) from Saved Remote Workstations. Choose how to handle its relational trail:", target.Name, idDisplay);

            int choice = ModernMultiOptionDialog.Show(
                this,
                "Remove Saved Workstation",
                promptMsg,
                new string[] { "Remove & Archive Trail", "Purge Workstation & Full Trail", "Cancel" });
            if (choice != 0 && choice != 1) return false;
            bool purgeTrail = (choice == 1);

            if (isTargetActive)
            {
                AbortSessionConnection("Session closed during workstation deletion.");
            }

            if (db != null)
            {
                db.DeleteWorkstationRecord(target.Key, target.RemoteId, target.Name, target.Ip, purgeTrail);
                db.AddLog("WORKSTATION_DELETE", purgeTrail ? "PURGE_PROTOCOL" : "ARCHIVE_PROTOCOL", string.Format("Removed saved workstation '{0}' (ID={1}, IP={2}, purgeTrail={3})", target.Name, target.RemoteId, target.Ip, purgeTrail));
                db.Save();
            }

            SyncDynamicDesktopsFromDatabase();
            UpdateDrawerForCurrentView(string.IsNullOrEmpty(activeViewKey) ? "Console" : activeViewKey);
            BuildWelcomeCardsContent();
            FilterFleetGrid();
            ShowToast("Removed '" + target.Name + "' from Saved Remote Workstations.");
            return true;
        }

    }
}
