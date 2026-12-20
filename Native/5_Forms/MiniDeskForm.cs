using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Diagnostics;

namespace JDroidXDesk.Native
{
    public class MiniDeskForm : Form
    {
        private MainForm mainForm;
        private ToolTip toolTip;

        // --- jDroid-X Top Header & Sub-Bar Controls ---
        private Panel topContainerPanel;

        // Row 1: jDroid-X Tab Header
        private Panel headerPanel;
        private Label lblJDroidLogo;
        private Label lblJDroidTitle;
        private Panel tabChip;
        private Label lblTabIcon;
        private Label lblTabTitle;
        private Button btnTabClose;
        private Button btnTabAdd;
        private Button btnHeaderProfile;
        private Button btnHeaderTheme;
        private Button btnHeaderFullScreen;
        private ContextMenuStrip menuHamburger;
        private readonly Dictionary<Button, Color> actionButtonAccents = new Dictionary<Button, Color>();
        private Label lblThisTitle;
        private Label lblThisUacBadge;
        private Label lblMyPassBadge;
        private Label lblRemoteTitle;
        private ModernButton btnOpenWeb;
        private ModernButton btnEditDeskId;
        private ModernButton btnInvitePartner;
        private ModernButton btnDownloadExe;
        private ModernCardPanel pnlWelcomeLeft;
        private Panel pnlCenterThemeRail;
        private Panel pnlPortalRight;
        private Label lblWelcomeTitle;
        private Label lblWelcomeSub;
        private Label lblPartnerPresence;
        private Panel pnlSplitRow;
        private Label lblPassLabel;
        private Label lblPassHint;
        private Panel pnlMarqueeBar;
        private Label lblMarquee;
        private Timer marqueeTimer;
        private FlowLayoutPanel flowPreConnectIcons;
        private int mobileBreakpointPx = 520;
        private int tabletBreakpointPx = 768;

        // Row 2: jDroid-X Sub-Bar / Action Toolbar
        private Panel toolbarPanel;
        private Label lblToolbarStatusDot;
        private Label lblToolbarScreenIcon;
        private Label lblToolbarPipe;
        private Label lblToolbarDeskId;
        private FlowLayoutPanel pnlActionIcons;

        // The 14 jDroid-X Action Buttons
        private Button btnPrivacy;        // 1. ⦸
        private Button btnDiagnostics;    // 2. ⌛
        private Button btnFiles;          // 3. 🗄️
        private Button btnFavorite;       // 4. ★
        private Button btnSwitchSides;    // 5. ⇄
        private Button btnDisplay;        // 6. 🖵 1
        private Button btnViewMode;       // 7. 🖥️
        private Button btnChat;           // 8. 💬
        private Button btnActions;        // 9. ⚡
        private Button btnKeyboard;       // 10. ⌨️
        private Button btnElevation;      // 11. 🛡️
        private Button btnRecord;         // 12. 📹 PRO
        private Button btnWhiteboard;     // 13. ✏️
        private Button btnMenu;           // 14. ☰

        // Pre-Connection View
        private Panel pnlPreConnect;
        private ModernCardPanel cardThisDesk;
        private Label lblMyDeskId;
        private ModernButton btnCopyMyId;
        private Label lblMyDeskStatus;

        private ModernCardPanel cardRemoteDesk;
        private ModernTextBox txtRemoteDeskCode;
        private ModernTextBox txtRemotePass;
        private ModernButton btnConnect;

        private Panel pnlIconToolbar;
        private Button btnIconAdd;
        private Button btnIconStart;
        private Button btnIconStop;
        private Button btnIconDetails;
        private Button btnIconFullScreen;
        private Button btnIconClose;

        // Connected View (Remote Screen Viewport within THIS Screen)
        private Panel pnlConnectedViewport;
        private PictureBox remoteCanvas;

        // Footer & Timers
        private Panel footerStatusBar;
        private Label lblFooterStatus;
        private Timer liveUpdateTimer;

        // Fullscreen state tracking
        private bool isFullScreenMode = false;
        private FormWindowState previousWindowState = FormWindowState.Normal;
        private FormBorderStyle previousBorderStyle = FormBorderStyle.Sizable;
        private Rectangle previousBounds = Rectangle.Empty;

        private bool autoMinimizedMiniForHostSession = false;
        private JDroidXIncomingSessionDialog activeMiniIncomingDialog = null;

        public MiniDeskForm(MainForm main)
        {
            this.mainForm = main;
            this.toolTip = new ToolTip
            {
                AutoPopDelay = 5000,
                InitialDelay = 300,
                ReshowDelay = 200,
                ShowAlways = true
            };

            // Hydrate theme & responsive breakpoints from DatabaseContext SSOT (C-5 & zero-hardcode)
            try
            {
                var initDb = new DatabaseContext();
                if (initDb.Settings != null)
                {
                    if (!string.IsNullOrEmpty(initDb.Settings.theme))
                    {
                        ThemePalette.SetTheme(initDb.Settings.theme);
                    }
                    if (initDb.Settings.display != null)
                    {
                        if (initDb.Settings.display.mobileBreakpointPx >= 320) mobileBreakpointPx = initDb.Settings.display.mobileBreakpointPx;
                        if (initDb.Settings.display.tabletBreakpointPx >= 520) tabletBreakpointPx = initDb.Settings.display.tabletBreakpointPx;
                    }
                }
            }
            catch { }

            // Master Screen Configuration: Multi-Device Responsive (Mobile -> Desktop), Theme-Aware (Light/Dark via ThemePalette)
            string appVer = AutoUpdateManager.GetCurrentVersionString();
            this.Text = "jDroid-X-Desk Mini v" + appVer + " | Remote Desktop Console";
            this.Size = new Size(1024, 720);
            this.MinimumSize = new Size(360, 520);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.FormBorderStyle = FormBorderStyle.Sizable;
            this.BackColor = ThemePalette.ColorBgWorkspace;
            this.ForeColor = ThemePalette.ColorTextPrimary;
            this.Font = new Font("Segoe UI", 9f);
            this.KeyPreview = true;

            BuildMiniUi();
            ApplyTheme();
            ApplyResponsiveLayout();
            this.Resize += (s, e) => ApplyResponsiveLayout();

            // Wire Incoming Session Accept/Reject Dialog in Mini Mode (once per untrusted desk; honors Auto-Accept)
            EmbeddedRelayServer.OnViewerActivity += () => {
                try
                {
                    if (!this.IsHandleCreated || this.IsDisposed || !this.Visible) return;
                    if (this.mainForm != null && !this.mainForm.IsDisposed && this.mainForm.Visible && this.mainForm.IsHandleCreated) return;
                    string ep = EmbeddedRelayServer.Instance.LastViewerEndpoint;
                    string srcId = EmbeddedRelayServer.Instance.LastViewerSourceId ?? "";
                    if (string.IsNullOrEmpty(ep)) return;
                    string clientIp = EmbeddedRelayServer.ExtractCleanIp(ep);
                    if (EmbeddedRelayServer.Instance.IsViewerAuthorized(clientIp, srcId)) return;

                    DatabaseContext dbCtx = new DatabaseContext();
                    bool autoTrusted = false;
                    bool defaultAutoAccept = true;
                    if (dbCtx.Settings != null && dbCtx.Settings.access != null)
                    {
                        defaultAutoAccept = dbCtx.Settings.access.autoAcceptTrustedPeers;
                        if (dbCtx.Settings.access.trustedViewerIds == null) dbCtx.Settings.access.trustedViewerIds = new List<string>();
                        bool inTrusted = (!string.IsNullOrEmpty(clientIp) && dbCtx.Settings.access.trustedViewerIds.Contains(clientIp)) ||
                                         (!string.IsNullOrEmpty(srcId) && dbCtx.Settings.access.trustedViewerIds.Contains(srcId));
                        autoTrusted = dbCtx.Settings.access.unattendedAccess || (defaultAutoAccept && inTrusted);
                    }
                    if (autoTrusted)
                    {
                        EmbeddedRelayServer.Instance.AuthorizeViewer(clientIp);
                        EmbeddedRelayServer.Instance.AuthorizeViewer(ep);
                        if (!string.IsNullOrEmpty(srcId)) EmbeddedRelayServer.Instance.AuthorizeViewer(srcId);
                        return;
                    }

                    this.BeginInvoke(new Action(() => {
                        if (this.IsDisposed) return;
                        if (activeMiniIncomingDialog != null && !activeMiniIncomingDialog.IsDisposed) return;
                        if (EmbeddedRelayServer.Instance.IsViewerAuthorized(clientIp, srcId)) return;
                        activeMiniIncomingDialog = new JDroidXIncomingSessionDialog(string.IsNullOrEmpty(srcId) ? ep : (srcId + " (" + clientIp + ")"),
                            (allowInput, allowClip, allowFiles, lockHost, autoAcceptNext) => {
                                EmbeddedRelayServer.Instance.AuthorizeViewer(clientIp);
                                EmbeddedRelayServer.Instance.AuthorizeViewer(ep);
                                if (!string.IsNullOrEmpty(srcId)) EmbeddedRelayServer.Instance.AuthorizeViewer(srcId);
                                if (autoAcceptNext && dbCtx.Settings != null && dbCtx.Settings.access != null)
                                {
                                    if (dbCtx.Settings.access.trustedViewerIds == null) dbCtx.Settings.access.trustedViewerIds = new List<string>();
                                    if (!string.IsNullOrEmpty(clientIp) && !dbCtx.Settings.access.trustedViewerIds.Contains(clientIp))
                                        dbCtx.Settings.access.trustedViewerIds.Add(clientIp);
                                    if (!string.IsNullOrEmpty(srcId) && !dbCtx.Settings.access.trustedViewerIds.Contains(srcId))
                                        dbCtx.Settings.access.trustedViewerIds.Add(srcId);
                                    dbCtx.Settings.access.autoAcceptTrustedPeers = true;
                                    dbCtx.Save();
                                }
                                if (this.Visible && this.WindowState != FormWindowState.Minimized)
                                {
                                    autoMinimizedMiniForHostSession = true;
                                    this.WindowState = FormWindowState.Minimized;
                                }
                            },
                            () => {
                                EmbeddedRelayServer.Instance.RejectViewer(clientIp);
                                EmbeddedRelayServer.Instance.RejectViewer(ep);
                                if (!string.IsNullOrEmpty(srcId)) EmbeddedRelayServer.Instance.RejectViewer(srcId);
                                EmbeddedRelayServer.Instance.DisconnectAllViewers();
                            }, defaultAutoAccept);
                        activeMiniIncomingDialog.TopMost = true;
                        activeMiniIncomingDialog.Show(this);
                    }));
                }
                catch { }
            };

            // Refresh state periodically
            liveUpdateTimer = new Timer { Interval = 500 };
            liveUpdateTimer.Tick += (s, e) => UpdateLiveState();
            liveUpdateTimer.Start();

            if (this.mainForm != null)
            {
                this.mainForm.StartSignalingHeartbeatLoop();
            }
            try {
                EmbeddedRelayServer.Instance.OnWindowShowRequested += () => {
                    MainForm.WakeUpOrShowActiveWindow();
                };
            } catch (Exception) {}

            this.FormClosing += (s, e) => {
                if (e.CloseReason == CloseReason.UserClosing)
                {
                    if (mainForm != null && mainForm.IsSessionActive)
                    {
                        DialogResult dr = MessageBox.Show(this, "A remote desktop connection is currently active.\nDo you want to disconnect and exit?", "Active Remote Connection", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                        if (dr != DialogResult.Yes)
                        {
                            e.Cancel = true;
                            return;
                        }
                        mainForm.DisconnectActiveSession();
                    }
                    // Hide to system tray
                    e.Cancel = true;
                    HideToTray("jDroid-X-Desk Mini minimized to system tray. Double-click tray icon to restore.");
                }
            };
        }

        private void StyleColorfulButton(Button btn, Color accentColor)
        {
            if (btn == null || btn.IsDisposed) return;
            bool dark = ThemePalette.IsDarkTheme;
            btn.ForeColor = accentColor;
            btn.BackColor = dark ? Color.FromArgb(30, 41, 59) : Color.FromArgb(248, 250, 252);
            btn.FlatAppearance.BorderColor = Color.FromArgb(dark ? 120 : 80, accentColor);
            btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(dark ? 70 : 38, accentColor);
            btn.FlatAppearance.MouseDownBackColor = Color.FromArgb(dark ? 105 : 65, accentColor);
        }

        private Button CreateToolbarIconBtn(string text, string tooltip, Action onClick, Color accentColor, int width = 32)
        {
            Button btn = new Button
            {
                Text = text,
                Size = new Size(width, 28),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI Emoji", 9.5f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Margin = new Padding(2, 4, 2, 4),
                TextAlign = ContentAlignment.MiddleCenter
            };
            btn.FlatAppearance.BorderSize = 1;
            StyleColorfulButton(btn, accentColor);
            actionButtonAccents[btn] = accentColor;
            toolTip.SetToolTip(btn, tooltip);
            btn.Click += (s, e) => onClick();
            return btn;
        }

        public void ApplyTheme()
        {
            this.SuspendLayout();
            try
            {
                bool dark = ThemePalette.IsDarkTheme;
                this.BackColor = ThemePalette.ColorBgWorkspace;
                this.ForeColor = ThemePalette.ColorTextPrimary;

                if (topContainerPanel != null) topContainerPanel.BackColor = ThemePalette.ColorBgTabBar;
                if (headerPanel != null) headerPanel.BackColor = ThemePalette.ColorBgTabBar;
                if (toolbarPanel != null) toolbarPanel.BackColor = ThemePalette.ColorBgCard;
                if (lblJDroidTitle != null) lblJDroidTitle.ForeColor = ThemePalette.ColorTextPrimary;
                if (lblJDroidLogo != null) lblJDroidLogo.ForeColor = ThemePalette.ColorAccentSky;
                if (tabChip != null) tabChip.BackColor = ThemePalette.ColorBgCard;
                if (lblTabTitle != null) lblTabTitle.ForeColor = ThemePalette.ColorAccentAmber;
                if (btnTabClose != null) btnTabClose.ForeColor = ThemePalette.ColorTextSecondary;
                if (btnTabAdd != null)
                {
                    btnTabAdd.ForeColor = ThemePalette.ColorAccentSky;
                    btnTabAdd.BackColor = dark ? Color.FromArgb(30, 41, 59) : Color.FromArgb(224, 242, 254);
                }
                if (btnHeaderTheme != null)
                {
                    btnHeaderTheme.Text = dark ? "☀️" : "🌙";
                    btnHeaderTheme.ForeColor = dark ? Color.FromArgb(250, 204, 21) : Color.FromArgb(79, 70, 229);
                    btnHeaderTheme.BackColor = dark ? Color.FromArgb(30, 41, 59) : Color.FromArgb(238, 242, 255);
                }
                if (btnHeaderProfile != null)
                {
                    btnHeaderProfile.ForeColor = ThemePalette.ColorTextPrimary;
                    btnHeaderProfile.BackColor = dark ? Color.FromArgb(30, 41, 59) : Color.FromArgb(241, 245, 249);
                }
                if (btnHeaderFullScreen != null)
                {
                    btnHeaderFullScreen.ForeColor = ThemePalette.ColorAccentSky;
                    btnHeaderFullScreen.BackColor = dark ? Color.FromArgb(30, 41, 59) : Color.FromArgb(224, 242, 254);
                }
                if (lblToolbarPipe != null) lblToolbarPipe.ForeColor = ThemePalette.ColorBorderCard;
                if (lblToolbarDeskId != null) lblToolbarDeskId.ForeColor = ThemePalette.ColorAccentSky;

                foreach (var kv in actionButtonAccents)
                {
                    StyleColorfulButton(kv.Key, kv.Value);
                }
                if (btnInvitePartner != null) btnInvitePartner.Invalidate();
                if (btnDownloadExe != null) btnDownloadExe.Invalidate();
                if (btnOpenWeb != null) btnOpenWeb.Invalidate();
                if (btnConnect != null) btnConnect.Invalidate();
                if (txtRemoteDeskCode != null) txtRemoteDeskCode.ApplyTheme();
                if (txtRemotePass != null) txtRemotePass.ApplyTheme();

                if (pnlPreConnect != null) pnlPreConnect.BackColor = ThemePalette.ColorBgWorkspace;
                if (pnlWelcomeLeft != null)
                {
                    pnlWelcomeLeft.BackColor = ThemePalette.ColorBgCard;
                    pnlWelcomeLeft.BorderColor = ThemePalette.ColorBorderCard;
                }
                if (lblWelcomeTitle != null) lblWelcomeTitle.ForeColor = ThemePalette.ColorTextPrimary;
                if (lblWelcomeSub != null) lblWelcomeSub.ForeColor = ThemePalette.ColorAccentRose;
                if (pnlWelcomeLeft != null)
                {
                    foreach (Control c in pnlWelcomeLeft.Controls)
                    {
                        if (c is Label && c != lblWelcomeTitle && c != lblWelcomeSub)
                        {
                            c.ForeColor = ((string)c.Tag == "cross") ? ThemePalette.ColorTextSecondary : ThemePalette.ColorAccentSky;
                        }
                    }
                }
                if (pnlCenterThemeRail != null) pnlCenterThemeRail.BackColor = ThemePalette.ColorBgWorkspace;
                if (cardThisDesk != null)
                {
                    cardThisDesk.BackColor = ThemePalette.ColorBgCard;
                    cardThisDesk.BorderColor = ThemePalette.ColorBorderCard;
                }
                if (cardRemoteDesk != null)
                {
                    cardRemoteDesk.BackColor = ThemePalette.ColorBgCard;
                    cardRemoteDesk.BorderColor = ThemePalette.ColorBorderCard;
                }
                if (lblThisTitle != null) lblThisTitle.ForeColor = ThemePalette.ColorAccentRose;
                if (lblRemoteTitle != null) lblRemoteTitle.ForeColor = ThemePalette.ColorAccentRose;
                if (lblMyDeskId != null) lblMyDeskId.ForeColor = ThemePalette.ColorAccentSky;
                if (lblMyPassBadge != null) lblMyPassBadge.ForeColor = ThemePalette.ColorAccentEmerald;
                if (lblMyDeskStatus != null) lblMyDeskStatus.ForeColor = ThemePalette.ColorAccentEmerald;
                if (lblPartnerPresence != null) lblPartnerPresence.ForeColor = ThemePalette.ColorTextSecondary;
                if (lblPassLabel != null) lblPassLabel.ForeColor = ThemePalette.ColorAccentRose;
                if (lblPassHint != null) lblPassHint.ForeColor = ThemePalette.ColorAccentEmerald;
                if (pnlMarqueeBar != null) { pnlMarqueeBar.BackColor = ThemePalette.ColorBgCardHeader; pnlMarqueeBar.Invalidate(); }
                if (lblMarquee != null) lblMarquee.ForeColor = ThemePalette.ColorAccentAmber;
                if (btnCopyMyId != null)
                {
                    btnCopyMyId.NormalColor = dark ? Color.FromArgb(51, 65, 85) : Color.FromArgb(226, 232, 240);
                    btnCopyMyId.HoverColor = dark ? Color.FromArgb(71, 85, 105) : Color.FromArgb(203, 213, 225);
                    btnCopyMyId.TextColor = ThemePalette.ColorTextPrimary;
                }
                if (btnEditDeskId != null)
                {
                    btnEditDeskId.NormalColor = dark ? Color.FromArgb(51, 65, 85) : Color.FromArgb(226, 232, 240);
                    btnEditDeskId.HoverColor = dark ? Color.FromArgb(71, 85, 105) : Color.FromArgb(203, 213, 225);
                    btnEditDeskId.TextColor = ThemePalette.ColorTextPrimary;
                }
                if (footerStatusBar != null) footerStatusBar.BackColor = ThemePalette.ColorBgTabBar;
                if (lblFooterStatus != null) lblFooterStatus.ForeColor = ThemePalette.ColorTextSecondary;

                this.Invalidate(true);
            }
            finally
            {
                this.ResumeLayout(true);
            }
        }

        private void ApplyResponsiveLayout()
        {
            if (this.IsDisposed) return;
            int w = this.ClientSize.Width;
            bool isMobile = w < mobileBreakpointPx;
            bool isTablet = w >= mobileBreakpointPx && w < tabletBreakpointPx;

            this.SuspendLayout();
            try
            {
                // C-4: Explicit right-header coordinates from ClientSize.Width (DPI-safe)
                if (btnHeaderFullScreen != null) btnHeaderFullScreen.Left = Math.Max(0, w - 38);
                if (btnHeaderProfile != null) btnHeaderProfile.Left = Math.Max(0, w - 84);
                if (btnHeaderTheme != null) btnHeaderTheme.Left = Math.Max(0, w - 122);

                // Header reflow: prevent tabChip / btnTabAdd / right buttons collision
                if (tabChip != null && btnTabAdd != null && btnHeaderTheme != null)
                {
                    int rightControlsLeft = btnHeaderTheme.Left - 8;
                    int chipLeft = isMobile ? 120 : 158;
                    int maxChipW = Math.Max(90, rightControlsLeft - chipLeft - 34);
                    tabChip.Location = new Point(chipLeft, 5);
                    tabChip.Width = Math.Min(185, maxChipW);
                    if (btnTabClose != null) btnTabClose.Location = new Point(tabChip.Width - 22, 4);
                    btnTabAdd.Location = new Point(tabChip.Right + 6, 6);
                }

                // Action toolbar reflow: wrap on Mobile/Tablet so all 14 icons stay visible
                if (pnlActionIcons != null && toolbarPanel != null && topContainerPanel != null && headerPanel != null)
                {
                    bool wrapIcons = isMobile || isTablet;
                    pnlActionIcons.WrapContents = wrapIcons;
                    if (wrapIcons)
                    {
                        pnlActionIcons.Dock = DockStyle.Bottom;
                        pnlActionIcons.MaximumSize = new Size(Math.Max(200, w - 12), 0);
                        pnlActionIcons.Height = isMobile ? 76 : 44;
                        toolbarPanel.Height = 34 + pnlActionIcons.Height;
                    }
                    else
                    {
                        pnlActionIcons.Dock = DockStyle.Right;
                        pnlActionIcons.MaximumSize = Size.Empty;
                        pnlActionIcons.Height = 32;
                        toolbarPanel.Height = 36;
                    }
                    topContainerPanel.Height = headerPanel.Height + toolbarPanel.Height;
                }

                // Pre-connection Sovereign 2-Column Split (Image 2 Parity) + Responsive Collapse
                if (pnlPreConnect != null)
                {
                    int pad = isMobile ? 8 : (isTablet ? 12 : 18);
                    pnlPreConnect.Padding = new Padding(pad, isMobile ? 8 : 14, pad, isMobile ? 8 : 14);
                }

                bool showSplit = !(isMobile || isTablet);
                if (pnlWelcomeLeft != null)
                {
                    pnlWelcomeLeft.Visible = showSplit;
                    if (showSplit)
                    {
                        int avail = Math.Max(680, w - 36);
                        pnlWelcomeLeft.Width = Math.Min(430, (int)(avail * 0.43));
                    }
                }
                if (pnlCenterThemeRail != null) pnlCenterThemeRail.Visible = showSplit;

                if (cardThisDesk != null)
                {
                    int cw = Math.Max(260, cardThisDesk.ClientSize.Width);
                    cardThisDesk.Height = isMobile ? 196 : 162;
                    if (btnCopyMyId != null)
                    {
                        btnCopyMyId.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                        btnCopyMyId.Location = new Point(Math.Max(140, cw - 82), 34);
                    }
                    if (btnEditDeskId != null)
                    {
                        btnEditDeskId.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                        btnEditDeskId.Location = new Point(Math.Max(70, cw - 156), 34);
                    }
                    int rowY = 74;
                    int btnW = Math.Max(84, (cw - 44) / 3);
                    if (btnInvitePartner != null) { btnInvitePartner.Location = new Point(14, rowY); btnInvitePartner.Size = new Size(btnW, 32); }
                    if (btnDownloadExe != null) { btnDownloadExe.Location = new Point(22 + btnW, rowY); btnDownloadExe.Size = new Size(btnW, 32); }
                    if (btnOpenWeb != null) { btnOpenWeb.Anchor = AnchorStyles.Top | AnchorStyles.Left; btnOpenWeb.Location = new Point(30 + btnW * 2, rowY); btnOpenWeb.Size = new Size(Math.Max(84, cw - (30 + btnW * 2) - 14), 32); }
                    if (lblMyPassBadge != null) lblMyPassBadge.Location = new Point(14, isMobile ? 118 : 118);
                    if (lblMyDeskStatus != null)
                    {
                        lblMyDeskStatus.Anchor = AnchorStyles.Top | (isMobile ? AnchorStyles.Left : AnchorStyles.Right);
                        lblMyDeskStatus.Location = isMobile ? new Point(14, 144) : new Point(Math.Max(160, cw - 175), 118);
                    }
                }

                if (cardRemoteDesk != null && txtRemoteDeskCode != null && txtRemotePass != null && btnConnect != null)
                {
                    int cw = Math.Max(240, cardRemoteDesk.ClientSize.Width - 28);
                    cardRemoteDesk.Height = 228;
                    txtRemoteDeskCode.Location = new Point(14, 34);
                    txtRemoteDeskCode.Size = new Size(cw, 38);
                    if (lblPartnerPresence != null) lblPartnerPresence.Location = new Point(14, 76);
                    if (lblPassLabel != null) lblPassLabel.Location = new Point(14, 98);
                    if (lblPassHint != null) lblPassHint.Location = new Point(Math.Max(14, cw - 180), 98);
                    txtRemotePass.Location = new Point(14, 118);
                    txtRemotePass.Size = new Size(cw, 38);
                    btnConnect.Location = new Point(14, 166);
                    btnConnect.Size = new Size(cw, 44);
                }

                if (flowPreConnectIcons != null && pnlIconToolbar != null)
                {
                    flowPreConnectIcons.WrapContents = true;
                    pnlIconToolbar.Height = isMobile ? 148 : (isTablet ? 102 : 56);
                }

                if (pnlSplitRow != null && cardThisDesk != null && cardRemoteDesk != null)
                {
                    pnlSplitRow.Height = cardThisDesk.Height + cardRemoteDesk.Height + 12;
                }
            }
            finally
            {
                this.ResumeLayout(true);
            }
        }

        private void BuildMiniUi()
        {
            this.Controls.Clear();

            // 1. TOP DUAL-BAR CONTAINER (Row 1: jDroid-X Tab Bar, Row 2: Action Toolbar)
            topContainerPanel = new Panel
            {
                Dock = DockStyle.Top,
                Height = 74,
                BackColor = ThemePalette.ColorBgTabBar
            };

            // ROW 1: jDroid-X Tab Header
            headerPanel = new Panel
            {
                Dock = DockStyle.Top,
                Height = 38,
                BackColor = ThemePalette.ColorBgTabBar,
                Padding = new Padding(8, 2, 8, 2)
            };
            headerPanel.Paint += (s, e) => {
                using (Pen p = new Pen(ThemePalette.ColorBorderCard, 1))
                {
                    e.Graphics.DrawLine(p, 0, headerPanel.Height - 1, headerPanel.Width, headerPanel.Height - 1);
                }
            };

            lblJDroidLogo = new Label
            {
                Text = "⚡",
                Font = new Font("Segoe UI Symbol", 12f, FontStyle.Bold),
                ForeColor = Color.FromArgb(14, 165, 233), // jDroid-X Electric Sky
                Location = new Point(8, 7),
                AutoSize = true,
                BackColor = Color.Transparent
            };

            lblJDroidTitle = new Label
            {
                Text = "jDroid-X v" + AutoUpdateManager.GetCurrentVersionString(),
                Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                ForeColor = Color.White,
                Location = new Point(28, 8),
                AutoSize = true,
                BackColor = Color.Transparent
            };

            // Active Tab Chip [ 💻 1 246 039 256  ✕ ]
            tabChip = new Panel
            {
                Size = new Size(185, 28),
                Location = new Point(158, 5),
                BackColor = Color.FromArgb(19, 27, 48)
            };
            tabChip.Paint += (s, e) => {
                using (Pen p = new Pen(Color.FromArgb(203, 213, 225), 1))
                {
                    e.Graphics.DrawRectangle(p, 0, 0, tabChip.Width - 1, tabChip.Height - 1);
                }
            };

            lblTabIcon = new Label
            {
                Text = "💻",
                Font = new Font("Segoe UI Emoji", 8.5f),
                Location = new Point(6, 6),
                AutoSize = true,
                BackColor = Color.Transparent
            };

            lblTabTitle = new Label
            {
                Text = "New Connection",
                Font = new Font("Consolas", 9f, FontStyle.Bold),
                ForeColor = Color.FromArgb(234, 179, 8),
                Location = new Point(26, 6),
                AutoSize = true,
                BackColor = Color.Transparent
            };

            btnTabClose = new Button
            {
                Text = "✕",
                Size = new Size(20, 20),
                Location = new Point(tabChip.Width - 24, 4),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 7.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(148, 163, 184),
                BackColor = Color.Transparent,
                Cursor = Cursors.Hand
            };
            btnTabClose.FlatAppearance.BorderSize = 0;
            toolTip.SetToolTip(btnTabClose, "Close / Disconnect Session");
            btnTabClose.Click += (s, e) => {
                if (mainForm != null && (mainForm.IsSessionActive || mainForm.CurrentConnectionState == MainForm.SessionConnectionState.Connecting))
                {
                    ActionStopSession();
                }
                else
                {
                    txtRemoteDeskCode.Text = "";
                }
            };

            tabChip.Controls.Add(lblTabIcon);
            tabChip.Controls.Add(lblTabTitle);
            tabChip.Controls.Add(btnTabClose);

            btnTabAdd = new Button
            {
                Text = "+",
                Size = new Size(26, 26),
                Location = new Point(296, 6),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 11f, FontStyle.Bold),
                ForeColor = Color.FromArgb(100, 116, 139),
                BackColor = Color.Transparent,
                Cursor = Cursors.Hand
            };
            btnTabAdd.FlatAppearance.BorderSize = 0;
            toolTip.SetToolTip(btnTabAdd, "New Remote Connection");
            btnTabAdd.Click += (s, e) => {
                pnlConnectedViewport.Visible = false;
                pnlPreConnect.Visible = true;
                txtRemoteDeskCode.Focus();
            };

            menuHamburger = new ContextMenuStrip();
            menuHamburger.Items.Add("📋 Connect Detail (Full Console)", null, (s, e) => OpenFullDeskDetails());
            menuHamburger.Items.Add("🗄️ Address Book / Fleet", null, (s, e) => { mainForm.ShowFullConsole(); mainForm.SwitchToTab("Fleet"); });
            menuHamburger.Items.Add("⚙️ Settings Studio", null, (s, e) => { mainForm.ShowFullConsole(); mainForm.SwitchToTab("Settings"); });
            menuHamburger.Items.Add("🔄 Check for Updates...", null, (s, e) => mainForm.CheckForUpdates(false));
            menuHamburger.Items.Add("📦 Install to User Folder...", null, (s, e) => mainForm.InstallToUserFolder());
            menuHamburger.Items.Add("⚖️ License & Disclaimer", null, (s, e) => mainForm.ShowLicenseAndDisclaimerDialog(this));
            menuHamburger.Items.Add(new ToolStripSeparator());
            menuHamburger.Items.Add("❌ Exit Application", null, (s, e) => Application.Exit());

            btnHeaderTheme = new Button
            {
                Text = ThemePalette.IsDarkTheme ? "☀️" : "🌙",
                Size = new Size(32, 28),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new Point(headerPanel.Width - 122, 5),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI Emoji", 9.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(250, 204, 21),
                BackColor = Color.Transparent,
                Cursor = Cursors.Hand
            };
            btnHeaderTheme.FlatAppearance.BorderSize = 0;
            toolTip.SetToolTip(btnHeaderTheme, "Toggle Light / Dark Theme");
            btnHeaderTheme.Click += (s, e) => {
                string nextTheme = ThemePalette.IsDarkTheme ? "light-theme" : "dark-theme";
                if (mainForm != null && !mainForm.IsDisposed)
                {
                    mainForm.SetAndPersistTheme(nextTheme);
                }
                else
                {
                    ThemePalette.SetTheme(nextTheme);
                }
                ApplyTheme();
            };

            btnHeaderProfile = new Button
            {
                Text = "👤▼",
                Size = new Size(42, 28),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new Point(headerPanel.Width - 85, 5),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI Emoji", 8.5f),
                ForeColor = ThemePalette.ColorTextPrimary,
                BackColor = Color.Transparent,
                Cursor = Cursors.Hand
            };
            btnHeaderProfile.FlatAppearance.BorderSize = 0;
            toolTip.SetToolTip(btnHeaderProfile, "Account, Console & Settings");
            btnHeaderProfile.Click += (s, e) => menuHamburger.Show(btnHeaderProfile, new Point(0, btnHeaderProfile.Height));

            btnHeaderFullScreen = new Button
            {
                Text = "⛶",
                Size = new Size(32, 28),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new Point(headerPanel.Width - 38, 5),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                ForeColor = ThemePalette.ColorAccentSky,
                BackColor = Color.Transparent,
                Cursor = Cursors.Hand
            };
            btnHeaderFullScreen.FlatAppearance.BorderSize = 0;
            toolTip.SetToolTip(btnHeaderFullScreen, "Toggle Fullscreen Viewport (F11)");
            btnHeaderFullScreen.Click += (s, e) => ActionToggleFullScreen();

            headerPanel.Controls.Add(lblJDroidLogo);
            headerPanel.Controls.Add(lblJDroidTitle);
            headerPanel.Controls.Add(tabChip);
            headerPanel.Controls.Add(btnTabAdd);
            headerPanel.Controls.Add(btnHeaderTheme);
            headerPanel.Controls.Add(btnHeaderProfile);
            headerPanel.Controls.Add(btnHeaderFullScreen);

            // ROW 2: jDroid-X Action Sub-Bar / Toolbar
            toolbarPanel = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 36,
                BackColor = ThemePalette.ColorBgCard,
                Padding = new Padding(6, 2, 6, 2)
            };
            toolbarPanel.Paint += (s, e) => {
                using (Pen p = new Pen(ThemePalette.ColorBorderCard, 1))
                {
                    e.Graphics.DrawLine(p, 0, toolbarPanel.Height - 1, toolbarPanel.Width, toolbarPanel.Height - 1);
                }
            };

            lblToolbarStatusDot = new Label
            {
                Text = "🟢",
                Font = new Font("Segoe UI Emoji", 9.5f),
                Location = new Point(8, 9),
                AutoSize = true,
                BackColor = Color.Transparent
            };

            lblToolbarScreenIcon = new Label
            {
                Text = "🖥️",
                Font = new Font("Segoe UI Emoji", 9.5f),
                Location = new Point(28, 9),
                AutoSize = true,
                BackColor = Color.Transparent
            };

            lblToolbarPipe = new Label
            {
                Text = "|",
                Font = new Font("Segoe UI", 10f),
                ForeColor = Color.FromArgb(203, 213, 225),
                Location = new Point(48, 8),
                AutoSize = true,
                BackColor = Color.Transparent
            };

            lblToolbarDeskId = new Label
            {
                Text = "New Connection",
                Font = new Font("Consolas", 10.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(2, 132, 199),
                Location = new Point(58, 8),
                AutoSize = true,
                BackColor = Color.Transparent,
                Cursor = Cursors.Hand
            };
            toolTip.SetToolTip(lblToolbarDeskId, "Session target / connection status");
            lblToolbarDeskId.Click += (s, e) => CopyDeskIdToClipboard();

            pnlActionIcons = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                AutoSize = true,
                Height = 32,
                BackColor = Color.Transparent,
                Margin = new Padding(0)
            };

            // The 14 Bright & Colorful Semantic jDroid-X Action Icons
            btnPrivacy = CreateToolbarIconBtn("⦸", "Privacy Mode - Blank remote physical monitor", () => {
                if (mainForm != null) mainForm.TogglePrivacyMode();
            }, Color.FromArgb(244, 63, 94), 32);

            btnDiagnostics = CreateToolbarIconBtn("⌛", "Session Telemetry HUD (RTT, FPS, Relay Status)", () => {
                if (mainForm != null) MessageBox.Show(this, mainForm.GetSessionDiagnostics(), "Session Telemetry & HUD", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }, Color.FromArgb(14, 165, 233), 32);

            btnFiles = CreateToolbarIconBtn("🗄️", "File Transfer - Remote File Manager", () => {
                if (mainForm != null) mainForm.OpenRemoteFileManager();
            }, Color.FromArgb(245, 158, 11), 32);

            btnFavorite = CreateToolbarIconBtn("★", "Add to Favorites / Fleet Address Book", () => {
                if (mainForm != null) mainForm.AddCurrentTargetToFavorites();
            }, Color.FromArgb(234, 179, 8), 32);

            btnSwitchSides = CreateToolbarIconBtn("⇔", "Swap Sides (⇔): Desk1 Host <-> Desk2 Client", () => {
                if (mainForm != null) mainForm.RequestSwitchSides();
            }, Color.FromArgb(16, 185, 129), 36);

            btnDisplay = CreateToolbarIconBtn("🖵 1", "Switch Active Display / Monitor", () => {
                if (mainForm != null) {
                    mainForm.SwitchActiveDisplay();
                    btnDisplay.Text = "🖵 " + (mainForm.CurrentClientMonitorIdx == 3 ? "All" : (mainForm.CurrentClientMonitorIdx + 1).ToString());
                }
            }, Color.FromArgb(6, 182, 212), 40);

            btnViewMode = CreateToolbarIconBtn("🖥️", "Display Scaling (SmartFit / 1:1 / Stretch)", () => {
                if (mainForm != null) mainForm.ToggleSmartFitMode();
            }, Color.FromArgb(59, 130, 246), 32);

            btnChat = CreateToolbarIconBtn("💬", "In-Session Chat", () => {
                if (mainForm != null) mainForm.OpenInSessionChat();
            }, Color.FromArgb(168, 85, 247), 32);

            btnActions = CreateToolbarIconBtn("⚡", "Actions (Ctrl+Alt+Del, Lock, TaskMgr, Restart)", () => {
                if (mainForm != null) mainForm.ShowActionsMenu(btnActions, new Point(0, btnActions.Height));
            }, Color.FromArgb(249, 115, 22), 32);

            btnKeyboard = CreateToolbarIconBtn("⌨️", "Keyboard (Send Win key, Alt+Tab, 1:1 Scancodes)", () => {
                if (mainForm != null) mainForm.ShowKeyboardMenu(btnKeyboard, new Point(0, btnKeyboard.Height));
            }, Color.FromArgb(20, 184, 166), 32);

            btnElevation = CreateToolbarIconBtn("🛡️", "Security (Request UAC Elevation - Full Desk Tier 3)", () => {
                if (mainForm != null) mainForm.ShowElevationMenu(btnElevation, new Point(0, btnElevation.Height));
            }, Color.FromArgb(239, 68, 68), 32);
            btnElevation.Visible = false; // Tier 2 Mini: Admin/UAC elevation reserved for Tier 3 Full Desk

            btnRecord = CreateToolbarIconBtn("📹 PRO", "Session Recording", () => {
                if (mainForm != null) mainForm.ToggleSessionRecording();
            }, Color.FromArgb(236, 72, 153), 56);

            btnWhiteboard = CreateToolbarIconBtn("✏️", "Whiteboard Annotation Tool", () => {
                if (mainForm != null) mainForm.ToggleWhiteboard();
            }, Color.FromArgb(139, 92, 246), 32);

            btnMenu = CreateToolbarIconBtn("☰", "Session Options & Disconnect", () => {
                if (mainForm != null) mainForm.ShowSessionOptionsMenu(btnMenu, new Point(0, btnMenu.Height));
            }, Color.FromArgb(100, 116, 139), 32);

            pnlActionIcons.Controls.Add(btnPrivacy);
            pnlActionIcons.Controls.Add(btnDiagnostics);
            pnlActionIcons.Controls.Add(btnFiles);
            pnlActionIcons.Controls.Add(btnFavorite);
            pnlActionIcons.Controls.Add(btnSwitchSides);
            pnlActionIcons.Controls.Add(btnDisplay);
            pnlActionIcons.Controls.Add(btnViewMode);
            pnlActionIcons.Controls.Add(btnChat);
            pnlActionIcons.Controls.Add(btnActions);
            pnlActionIcons.Controls.Add(btnKeyboard);
            pnlActionIcons.Controls.Add(btnElevation);
            pnlActionIcons.Controls.Add(btnRecord);
            pnlActionIcons.Controls.Add(btnWhiteboard);
            pnlActionIcons.Controls.Add(btnMenu);

            toolbarPanel.Controls.Add(lblToolbarStatusDot);
            toolbarPanel.Controls.Add(lblToolbarScreenIcon);
            toolbarPanel.Controls.Add(lblToolbarPipe);
            toolbarPanel.Controls.Add(lblToolbarDeskId);
            toolbarPanel.Controls.Add(pnlActionIcons);

            topContainerPanel.Controls.Add(toolbarPanel);
            topContainerPanel.Controls.Add(headerPanel);

            // 2. PRE-CONNECTION VIEW (Image 2 Sovereign 2-Column Split + Center Theme Rail + Action Toolbar)
            pnlPreConnect = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = ThemePalette.ColorBgWorkspace,
                Padding = new Padding(18, 14, 18, 14),
                AutoScroll = true
            };

            pnlSplitRow = new Panel
            {
                Dock = DockStyle.Top,
                Height = 402,
                BackColor = Color.Transparent
            };

            // LEFT COLUMN: Sovereign Welcome & Capabilities Card (Image 2 Left)
            pnlWelcomeLeft = new ModernCardPanel
            {
                Dock = DockStyle.Left,
                Width = 400,
                BorderColor = ThemePalette.ColorBorderCard,
                BackColor = ThemePalette.ColorBgCard,
                Padding = new Padding(18, 16, 18, 16)
            };
            lblWelcomeTitle = new Label
            {
                Text = "⚡ jDroid-X v" + AutoUpdateManager.GetCurrentVersionString() + "\r\nWelcome 👍",
                Font = new Font("Segoe UI", 14f, FontStyle.Bold),
                ForeColor = ThemePalette.ColorTextPrimary,
                Location = new Point(18, 16),
                AutoSize = true,
                UseMnemonic = false,
                BackColor = Color.Transparent
            };
            lblWelcomeSub = new Label
            {
                Text = "Next-Gen Sovereign Remote Desktop & Ultra-Low Latency P2P Workspace.",
                Font = new Font("Segoe UI", 9f),
                ForeColor = ThemePalette.ColorAccentRose,
                Location = new Point(18, 74),
                Size = new Size(360, 38),
                UseMnemonic = false,
                BackColor = Color.Transparent
            };
            string[] capPills = new string[] {
                "⚡ 1-Click Ultra-Low Latency (60 FPS D3D11/DXGI)",
                "🔒 100% Secure P2P & Scoped 60s Session Leases",
                "🛡️ Built-in UAC Admin Elevation & Privacy Curtain",
                "🟢 Zero-Install Web & Native LAN/Cloud Mesh",
                "🎧 24x7 Instant Remote Support & Audio Bridge"
            };
            int pillY = 122;
            foreach (string cap in capPills)
            {
                Label lblCap = new Label
                {
                    Text = cap,
                    Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                    ForeColor = ThemePalette.ColorAccentSky,
                    Location = new Point(18, pillY),
                    Size = new Size(360, 28),
                    UseMnemonic = false,
                    BackColor = Color.Transparent
                };
                pnlWelcomeLeft.Controls.Add(lblCap);
                pillY += 34;
            }
            Label lblCrossPlat = new Label
            {
                Text = "Cross-platform: Windows 11/10, Linux, macOS, iOS & Android.",
                Font = new Font("Segoe UI", 8.2f),
                ForeColor = ThemePalette.ColorTextSecondary,
                Location = new Point(18, 306),
                Size = new Size(360, 34),
                Tag = "cross",
                UseMnemonic = false,
                BackColor = Color.Transparent
            };
            pnlWelcomeLeft.Controls.Add(lblWelcomeTitle);
            pnlWelcomeLeft.Controls.Add(lblWelcomeSub);
            pnlWelcomeLeft.Controls.Add(lblCrossPlat);

            // CENTER THEME & ACCENT RAIL (Image 2 Center Strip)
            pnlCenterThemeRail = new Panel
            {
                Dock = DockStyle.Left,
                Width = 38,
                BackColor = ThemePalette.ColorBgWorkspace,
                Padding = new Padding(6, 12, 6, 12)
            };
            string[] themeKeys = new string[] { "light-theme", "dark-theme", "theme-nord", "theme-solarized-dark", "theme-monokai", "theme-solarized-light" };
            Color[] swatchColors = new Color[] {
                Color.FromArgb(248, 250, 252),
                Color.FromArgb(15, 23, 42),
                Color.FromArgb(56, 189, 248),
                Color.FromArgb(20, 184, 166),
                Color.FromArgb(245, 158, 11),
                Color.FromArgb(244, 63, 94)
            };
            int swY = 58;
            for (int ti = 0; ti < themeKeys.Length; ti++)
            {
                string tk = themeKeys[ti];
                Button sw = new Button
                {
                    Text = "",
                    Size = new Size(22, 22),
                    Location = new Point(8, swY),
                    BackColor = swatchColors[ti],
                    FlatStyle = FlatStyle.Flat,
                    Cursor = Cursors.Hand
                };
                sw.FlatAppearance.BorderSize = 1;
                sw.FlatAppearance.BorderColor = Color.FromArgb(148, 163, 184);
                toolTip.SetToolTip(sw, "Switch Theme: " + tk);
                sw.Click += (s, e) => {
                    if (mainForm != null && !mainForm.IsDisposed) mainForm.SetAndPersistTheme(tk);
                    else ThemePalette.SetTheme(tk);
                    ApplyTheme();
                };
                pnlCenterThemeRail.Controls.Add(sw);
                swY += 32;
            }

            // RIGHT COLUMN: Sovereign Connection Portal (Image 2 Right)
            pnlPortalRight = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent
            };

            // CARD 1: THIS DESK CODE (Get Support)
            cardThisDesk = new ModernCardPanel
            {
                Dock = DockStyle.Top,
                Height = 162,
                BorderColor = ThemePalette.ColorBorderCard,
                BackColor = ThemePalette.ColorBgCard,
                Padding = new Padding(14, 10, 14, 10),
                Margin = new Padding(0, 0, 0, 12)
            };
            lblThisTitle = new Label
            {
                Text = "🖥️ YOUR DESK ID (GET SUPPORT)",
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                ForeColor = ThemePalette.ColorAccentRose,
                Location = new Point(14, 10),
                AutoSize = true,
                BackColor = Color.Transparent
            };
            lblThisUacBadge = new Label
            {
                Text = "🛡 UAC Ready",
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(74, 222, 128),
                AutoSize = true,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new Point(320, 10),
                BackColor = Color.Transparent
            };

            string myId = (mainForm != null && mainForm.CurrentHostDesktop != null) ? mainForm.CurrentHostDesktop.RemoteId : "--- --- ---";
            string myPass = (mainForm != null && mainForm.CurrentHostDesktop != null) ? mainForm.CurrentHostDesktop.Passcode : "859-542";

            lblMyDeskId = new Label
            {
                Text = myId,
                Font = new Font("Consolas", 17f, FontStyle.Bold),
                ForeColor = ThemePalette.ColorAccentSky,
                Location = new Point(14, 34),
                AutoSize = true,
                BackColor = Color.Transparent,
                Cursor = Cursors.Hand
            };
            toolTip.SetToolTip(lblMyDeskId, "Click to copy your Desk ID");
            lblMyDeskId.Click += (s, e) => CopyDeskIdToClipboard();

            btnEditDeskId = new ModernButton
            {
                Text = "✏️ Edit",
                Size = new Size(68, 28),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new Point(280, 34),
                NormalColor = Color.FromArgb(51, 65, 85),
                HoverColor = Color.FromArgb(71, 85, 105),
                TextColor = ThemePalette.ColorTextPrimary,
                Font = new Font("Segoe UI", 8f, FontStyle.Bold)
            };
            toolTip.SetToolTip(btnEditDeskId, "Open Identity / Alias Settings");
            btnEditDeskId.Click += (s, e) => {
                if (mainForm != null) { mainForm.ShowFullConsole(); mainForm.SwitchToTab("Settings"); }
            };

            btnCopyMyId = new ModernButton
            {
                Text = "📋 Copy",
                Size = new Size(68, 28),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new Point(354, 34),
                NormalColor = Color.FromArgb(51, 65, 85),
                HoverColor = Color.FromArgb(71, 85, 105),
                TextColor = ThemePalette.ColorTextPrimary,
                Font = new Font("Segoe UI", 8f, FontStyle.Bold)
            };
            toolTip.SetToolTip(btnCopyMyId, "Copy your Desk ID to clipboard");
            btnCopyMyId.Click += (s, e) => CopyDeskIdToClipboard();

            btnInvitePartner = new ModernButton
            {
                Text = "📨 Invite Partner",
                Size = new Size(135, 32),
                Location = new Point(14, 74),
                NormalColor = Color.FromArgb(244, 63, 94),
                HoverColor = Color.FromArgb(225, 29, 72),
                TextColor = Color.White,
                Font = new Font("Segoe UI", 8.2f, FontStyle.Bold)
            };
            toolTip.SetToolTip(btnInvitePartner, "Copy direct session invite link to clipboard");
            btnInvitePartner.Click += (s, e) => {
                try
                {
                    string link = (mainForm != null) ? mainForm.BuildPartnerInviteLink() : "https://desk.jdroid-x.com";
                    Clipboard.SetText(link);
                    if (lblFooterStatus != null) lblFooterStatus.Text = "📨 Partner invite link copied: " + link;
                }
                catch { }
            };

            btnDownloadExe = new ModernButton
            {
                Text = "⬇ Download .EXE",
                Size = new Size(135, 32),
                Location = new Point(155, 74),
                NormalColor = Color.FromArgb(16, 185, 129),
                HoverColor = Color.FromArgb(5, 150, 105),
                TextColor = Color.White,
                Font = new Font("Segoe UI", 8.2f, FontStyle.Bold)
            };
            toolTip.SetToolTip(btnDownloadExe, "Download portable jDroid-X-Desk.exe");
            btnDownloadExe.Click += (s, e) => {
                try { Process.Start(mainForm != null ? mainForm.GetDownloadExeUrl() : "https://desk.jdroid-x.com/download"); } catch { }
            };

            btnOpenWeb = new ModernButton
            {
                Text = "🌐 Web Console",
                Size = new Size(135, 32),
                Location = new Point(296, 74),
                NormalColor = Color.FromArgb(14, 165, 233),
                HoverColor = Color.FromArgb(2, 132, 199),
                TextColor = Color.White,
                Font = new Font("Segoe UI", 8.2f, FontStyle.Bold)
            };
            toolTip.SetToolTip(btnOpenWeb, "Open Local Web Connection Portal");
            btnOpenWeb.Click += (s, e) => {
                try { Process.Start(mainForm != null ? mainForm.GetWebConsoleUrl() : "http://localhost:7700/jdroid-x-desk/index.html#remote-console"); } catch { }
            };

            lblMyPassBadge = new Label
            {
                Text = "One-Time Password: " + myPass,
                Font = new Font("Consolas", 9.5f, FontStyle.Bold),
                ForeColor = ThemePalette.ColorAccentEmerald,
                Location = new Point(14, 118),
                AutoSize = true,
                BackColor = Color.Transparent,
                Cursor = Cursors.Hand
            };
            toolTip.SetToolTip(lblMyPassBadge, "Click to copy your One-Time Passcode");
            lblMyPassBadge.Click += (s, e) => {
                try {
                    Clipboard.SetText(myPass);
                    if (lblFooterStatus != null) lblFooterStatus.Text = "📋 Passcode copied to clipboard (" + myPass + ")";
                } catch { }
            };

            lblMyDeskStatus = new Label
            {
                Text = "🔒 Auto-Generated • Ready",
                Font = new Font("Segoe UI", 8.2f),
                ForeColor = ThemePalette.ColorAccentEmerald,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new Point(250, 118),
                AutoSize = true,
                BackColor = Color.Transparent
            };

            cardThisDesk.Controls.Add(lblThisTitle);
            cardThisDesk.Controls.Add(lblThisUacBadge);
            cardThisDesk.Controls.Add(lblMyDeskId);
            cardThisDesk.Controls.Add(btnEditDeskId);
            cardThisDesk.Controls.Add(btnCopyMyId);
            cardThisDesk.Controls.Add(btnInvitePartner);
            cardThisDesk.Controls.Add(btnDownloadExe);
            cardThisDesk.Controls.Add(btnOpenWeb);
            cardThisDesk.Controls.Add(lblMyPassBadge);
            cardThisDesk.Controls.Add(lblMyDeskStatus);

            // CARD 2: REMOTE DESK (Give Support - Image 2 Right Bottom)
            cardRemoteDesk = new ModernCardPanel
            {
                Dock = DockStyle.Top,
                Height = 228,
                BorderColor = ThemePalette.ColorBorderCard,
                BackColor = ThemePalette.ColorBgCard,
                Margin = new Padding(0, 12, 0, 12)
            };
            lblRemoteTitle = new Label
            {
                Text = "🖥️ PARTNER DESK ID (GIVE SUPPORT)",
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                ForeColor = ThemePalette.ColorAccentRose,
                Location = new Point(14, 10),
                AutoSize = true,
                BackColor = Color.Transparent
            };

            txtRemoteDeskCode = new ModernTextBox
            {
                Location = new Point(14, 34),
                Size = new Size(360, 38),
                PlaceholderText = "e.g. 582-109-431 or LAN IP",
                AutoFormatDeskId = true
            };
            txtRemoteDeskCode.KeyDown += (s, e) => {
                if (e.KeyCode == Keys.Enter) TriggerConnect();
            };
            txtRemoteDeskCode.TextChanged += (s, e) => {
                if (lblPartnerPresence == null || mainForm == null) return;
                bool online = mainForm.IsPartnerOnlineOnLan(txtRemoteDeskCode.Text);
                if (online)
                {
                    lblPartnerPresence.Text = "🟢 Partner workstation online on LAN";
                    lblPartnerPresence.ForeColor = ThemePalette.ColorAccentEmerald;
                }
                else
                {
                    var nearMatch = mainForm.FindNearMatchOnlineDesk(txtRemoteDeskCode.Text);
                    if (nearMatch != null)
                    {
                        string sugId = !string.IsNullOrEmpty(nearMatch.formattedDeskId) ? nearMatch.formattedDeskId : nearMatch.deskId;
                        string mName = !string.IsNullOrEmpty(nearMatch.machineName) ? nearMatch.machineName : nearMatch.ip;
                        lblPartnerPresence.Text = string.Format("⚠️ Not found — did you mean {0} ({1})?", sugId, mName);
                        lblPartnerPresence.ForeColor = Color.FromArgb(245, 158, 11);
                    }
                    else
                    {
                        lblPartnerPresence.Text = "⏳ Waiting for partner workstation online presence...";
                        lblPartnerPresence.ForeColor = ThemePalette.ColorTextSecondary;
                    }
                }
            };

            lblPartnerPresence = new Label
            {
                Text = "⏳ Waiting for partner workstation online presence...",
                Font = new Font("Segoe UI", 8f),
                ForeColor = ThemePalette.ColorTextSecondary,
                Location = new Point(14, 76),
                AutoSize = true,
                BackColor = Color.Transparent
            };

            lblPassLabel = new Label
            {
                Text = "SECURITY PASSWORD:",
                Font = new Font("Segoe UI", 8f, FontStyle.Bold),
                ForeColor = ThemePalette.ColorAccentRose,
                Location = new Point(14, 98),
                AutoSize = true,
                BackColor = Color.Transparent
            };

            lblPassHint = new Label
            {
                Text = "✓ (Password is not mandatory)",
                Font = new Font("Segoe UI", 8f),
                ForeColor = ThemePalette.ColorAccentEmerald,
                Location = new Point(220, 98),
                AutoSize = true,
                BackColor = Color.Transparent
            };

            txtRemotePass = new ModernTextBox
            {
                Location = new Point(14, 118),
                Size = new Size(360, 38),
                PlaceholderText = "Enter partner password (optional)"
            };
            txtRemotePass.KeyDown += (s, e) => {
                if (e.KeyCode == Keys.Enter) TriggerConnect();
            };

            btnConnect = new ModernButton
            {
                Text = "🔗 Connect & Control Screen →",
                Size = new Size(360, 44),
                Location = new Point(14, 166),
                NormalColor = Color.FromArgb(245, 158, 11),
                HoverColor = Color.FromArgb(217, 119, 6),
                TextColor = Color.Black,
                Font = new Font("Segoe UI", 10.5f, FontStyle.Bold)
            };
            toolTip.SetToolTip(btnConnect, "Initiate Remote Connection within this screen");
            btnConnect.Click += (s, e) => TriggerConnect();

            cardRemoteDesk.Controls.Add(lblRemoteTitle);
            cardRemoteDesk.Controls.Add(txtRemoteDeskCode);
            cardRemoteDesk.Controls.Add(lblPartnerPresence);
            cardRemoteDesk.Controls.Add(lblPassLabel);
            cardRemoteDesk.Controls.Add(lblPassHint);
            cardRemoteDesk.Controls.Add(txtRemotePass);
            cardRemoteDesk.Controls.Add(btnConnect);

            pnlPortalRight.Controls.Add(cardRemoteDesk);
            pnlPortalRight.Controls.Add(cardThisDesk);

            pnlSplitRow.Controls.Add(pnlPortalRight);
            pnlSplitRow.Controls.Add(pnlCenterThemeRail);
            pnlSplitRow.Controls.Add(pnlWelcomeLeft);

            // 2.5 SOVEREIGN MARQUEE BAR (Above Pre-Connect Action Buttons, HTML Parity)
            pnlMarqueeBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 26,
                BackColor = ThemePalette.ColorBgCardHeader,
                Margin = new Padding(0, 8, 0, 4)
            };
            pnlMarqueeBar.Paint += (s, e) => {
                using (Pen p = new Pen(ThemePalette.ColorBorderCard, 1))
                {
                    e.Graphics.DrawLine(p, 0, 0, pnlMarqueeBar.Width, 0);
                    e.Graphics.DrawLine(p, 0, pnlMarqueeBar.Height - 1, pnlMarqueeBar.Width, pnlMarqueeBar.Height - 1);
                }
            };
            lblMarquee = new Label
            {
                Text = "★ jDroid-X Sovereign Remote Gateway   •   Sub-15ms Direct UDP P2P Relay   •   22 Autonomous AI Cognitive Agents   •   Zero-Trust Military Grade AES-256 GCM   •   Scoped 60s Session Leases ★",
                Font = new Font("Segoe UI", 8.2f, FontStyle.Bold),
                ForeColor = ThemePalette.ColorAccentAmber,
                AutoSize = true,
                UseMnemonic = false,
                Location = new Point(20, 5),
                BackColor = Color.Transparent
            };
            pnlMarqueeBar.Controls.Add(lblMarquee);
            marqueeTimer = new Timer { Interval = 45 };
            marqueeTimer.Tick += (s, e) => {
                if (this.IsDisposed || !this.Visible || pnlPreConnect == null || !pnlPreConnect.Visible || lblMarquee == null || pnlMarqueeBar == null) return;
                lblMarquee.Left -= 2;
                if (lblMarquee.Right < 0) lblMarquee.Left = pnlMarqueeBar.Width;
            };
            marqueeTimer.Start();

            // 3. MANDATORY ICON TOOLBAR
            pnlIconToolbar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 56,
                BackColor = Color.Transparent,
                Padding = new Padding(0, 8, 0, 8)
            };

            flowPreConnectIcons = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                BackColor = Color.Transparent
            };

            Func<string, string, Color, Action, Button> makeIconButton = (iconText, tip, accentColor, action) => {
                Button btn = new Button
                {
                    Text = iconText,
                    Size = new Size(92, 42),
                    FlatStyle = FlatStyle.Flat,
                    Font = new Font("Segoe UI Emoji", 9.5f, FontStyle.Bold),
                    Cursor = Cursors.Hand,
                    Margin = new Padding(0, 0, 10, 6)
                };
                btn.FlatAppearance.BorderSize = 1;
                StyleColorfulButton(btn, accentColor);
                actionButtonAccents[btn] = accentColor;
                toolTip.SetToolTip(btn, tip);
                btn.Click += (s, e) => action();
                return btn;
            };

            btnIconAdd = makeIconButton("➕ Add", "Add remote Desk ID to Contacts / Address Book", Color.FromArgb(14, 165, 233), () => ActionAddContact());
            btnIconStart = makeIconButton("▶️ Start", "Start / Resume Host Screen Broadcasting", Color.FromArgb(16, 185, 129), () => ActionStartHosting());
            btnIconStop = makeIconButton("⏹️ Stop", "Stop Active Session or Disconnect Remote Link", Color.FromArgb(244, 63, 94), () => ActionStopSession());
            btnIconDetails = makeIconButton("ℹ️ Details", "Connect Detail: Open Full Detailed Workspace", Color.FromArgb(139, 92, 246), () => OpenFullDeskDetails());
            btnIconFullScreen = makeIconButton("⛶ Full", "Toggle Full Screen Remote Viewport", Color.FromArgb(245, 158, 11), () => ActionToggleFullScreen());
            btnIconClose = makeIconButton("✕ Close", "Close or Minimize to System Tray", Color.FromArgb(100, 116, 139), () => this.Close());

            flowPreConnectIcons.Controls.Add(btnIconAdd);
            flowPreConnectIcons.Controls.Add(btnIconStart);
            flowPreConnectIcons.Controls.Add(btnIconStop);
            flowPreConnectIcons.Controls.Add(btnIconDetails);
            flowPreConnectIcons.Controls.Add(btnIconFullScreen);
            flowPreConnectIcons.Controls.Add(btnIconClose);

            if (!MainForm.IsRunningElevated())
            {
                Button btnIconElevate = makeIconButton("🛡️ Admin", "Elevate to Administrator (Enables UAC & Secure Desktop control)", Color.FromArgb(249, 115, 22), () => MainForm.RequestProcessElevation());
                flowPreConnectIcons.Controls.Add(btnIconElevate);
            }

            pnlIconToolbar.Controls.Add(flowPreConnectIcons);

            pnlPreConnect.Controls.Add(pnlIconToolbar);
            pnlPreConnect.Controls.Add(pnlMarqueeBar);
            pnlPreConnect.Controls.Add(pnlSplitRow);

            // 4. CONNECTED VIEWPORT (Remote Screen displayed right within THIS screen!)
            pnlConnectedViewport = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(10, 15, 26),
                Visible = false
            };

            // Double-Buffered Remote Viewport Canvas
            remoteCanvas = new DoubleBufferedCanvas
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(10, 15, 26),
                TabStop = true
            };
            remoteCanvas.Paint += RemoteCanvas_Paint;
            remoteCanvas.MouseDown += RemoteCanvas_MouseDown;
            remoteCanvas.MouseUp += RemoteCanvas_MouseUp;
            remoteCanvas.MouseMove += RemoteCanvas_MouseMove;
            remoteCanvas.MouseDoubleClick += RemoteCanvas_MouseDoubleClick;
            remoteCanvas.MouseWheel += RemoteCanvas_MouseWheel;

            pnlConnectedViewport.Controls.Add(remoteCanvas);

            // 5. FOOTER STATUS BAR
            footerStatusBar = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 28,
                BackColor = Color.FromArgb(15, 23, 42),
                Padding = new Padding(12, 4, 12, 4)
            };
            footerStatusBar.Paint += (s, e) => {
                using (Pen p = new Pen(Color.FromArgb(226, 232, 240), 1))
                {
                    e.Graphics.DrawLine(p, 0, 0, footerStatusBar.Width, 0);
                }
            };

            lblFooterStatus = new Label
            {
                Text = "🟢 Ready | Cloud Middle Bridge Connected | Zero Loopback",
                Font = new Font("Segoe UI", 8.2f),
                ForeColor = Color.FromArgb(100, 116, 139),
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft
            };
            footerStatusBar.Controls.Add(lblFooterStatus);

            // Assemble into Form
            this.Controls.Add(pnlConnectedViewport);
            this.Controls.Add(pnlPreConnect);
            this.Controls.Add(footerStatusBar);
            this.Controls.Add(topContainerPanel);
        }

        // --- Frame Arrival Notification from MainForm ---
        public void OnRemoteFrameReceived(int frameBytes)
        {
            if (this.IsDisposed || !this.IsHandleCreated) return;
            try
            {
                this.BeginInvoke(new Action(() => {
                    if (remoteCanvas != null && !remoteCanvas.IsDisposed)
                    {
                        remoteCanvas.Invalidate();
                    }
                }));
            }
            catch { }
        }

        public void NotifyFrameUpdated()
        {
            try
            {
                if (this.IsHandleCreated && !this.IsDisposed)
                {
                    this.BeginInvoke(new Action(() => {
                        if (remoteCanvas != null && !remoteCanvas.IsDisposed)
                        {
                            remoteCanvas.Invalidate();
                        }
                    }));
                }
            }
            catch { }
        }

        // --- Remote Canvas Rendering ---
        private void RemoteCanvas_Paint(object sender, PaintEventArgs e)
        {
            if (mainForm == null) return;
            Image frame = mainForm.GetLatestRemoteFrameClone();
            if (frame == null)
            {
                string targetName = (mainForm.ActiveReceiverTargetId ?? (txtRemoteDeskCode != null ? txtRemoteDeskCode.Text.Trim() : ""));
                mainForm.RenderMiniConnectingSplash(e.Graphics, remoteCanvas.Width, remoteCanvas.Height, targetName);
                return;
            }

            try
            {
                int cw = remoteCanvas.Width;
                int ch = remoteCanvas.Height;
                int imgW = frame.Width;
                int imgH = frame.Height;

                string fitMode = (mainForm != null && !string.IsNullOrEmpty(mainForm.SmartFitMode)) ? mainForm.SmartFitMode : "SmartFit";
                int targetX = 0, targetY = 0, targetW = cw, targetH = ch;
                if (fitMode == "SmartFit")
                {
                    float ratio = Math.Min((float)cw / imgW, (float)ch / imgH);
                    targetW = (int)(imgW * ratio);
                    targetH = (int)(imgH * ratio);
                    targetX = (cw - targetW) / 2;
                    targetY = (ch - targetH) / 2;
                }
                else if (fitMode == "Original 1:1")
                {
                    targetW = imgW;
                    targetH = imgH;
                }

                e.Graphics.CompositingMode = CompositingMode.SourceCopy;
                e.Graphics.CompositingQuality = CompositingQuality.HighSpeed;
                e.Graphics.InterpolationMode = InterpolationMode.Low;
                e.Graphics.PixelOffsetMode = PixelOffsetMode.HighSpeed;
                e.Graphics.DrawImage(frame, targetX, targetY, targetW, targetH);
            }
            catch { }
            finally
            {
                frame.Dispose();
            }
        }

        // --- Input Translation & Forwarding (OOPS MVC Call-by-Reference to MainForm Background Logic) ---
        private bool MapClientToRemote(int clientX, int clientY, out int remoteX, out int remoteY)
        {
            if (mainForm != null && remoteCanvas != null)
            {
                return mainForm.MapCanvasToRemote(clientX, clientY, remoteCanvas.Width, remoteCanvas.Height, out remoteX, out remoteY);
            }
            remoteX = 0;
            remoteY = 0;
            return false;
        }

        private void RemoteCanvas_MouseDown(object sender, MouseEventArgs e)
        {
            if (remoteCanvas != null) remoteCanvas.Focus();
            if (mainForm != null && remoteCanvas != null)
                mainForm.DispatchRemoteMouseDown(e.X, e.Y, e.Button, remoteCanvas.Width, remoteCanvas.Height);
        }

        private void RemoteCanvas_MouseUp(object sender, MouseEventArgs e)
        {
            if (mainForm != null && remoteCanvas != null)
                mainForm.DispatchRemoteMouseUp(e.X, e.Y, e.Button, remoteCanvas.Width, remoteCanvas.Height);
        }

        private void RemoteCanvas_MouseMove(object sender, MouseEventArgs e)
        {
            if (mainForm != null && remoteCanvas != null)
                mainForm.DispatchRemoteMouseMove(e.X, e.Y, remoteCanvas.Width, remoteCanvas.Height);
        }

        private void RemoteCanvas_MouseClick(object sender, MouseEventArgs e)
        {
            if (mainForm != null && remoteCanvas != null)
                mainForm.DispatchRemoteMouseClick(e.X, e.Y, e.Button, remoteCanvas.Width, remoteCanvas.Height);
        }

        private void RemoteCanvas_MouseDoubleClick(object sender, MouseEventArgs e)
        {
            if (mainForm != null && remoteCanvas != null)
                mainForm.DispatchRemoteMouseDoubleClick(e.X, e.Y, e.Button, remoteCanvas.Width, remoteCanvas.Height);
        }

        private void RemoteCanvas_MouseWheel(object sender, MouseEventArgs e)
        {
            if (mainForm != null && remoteCanvas != null)
                mainForm.DispatchRemoteMouseWheel(e.Delta, e.X, e.Y, remoteCanvas.Width, remoteCanvas.Height);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (mainForm != null && mainForm.IsSessionActive && pnlConnectedViewport.Visible &&
                (txtRemoteDeskCode == null || !txtRemoteDeskCode.Focused) &&
                (txtRemotePass == null || !txtRemotePass.Focused))
            {
                if (mainForm.DispatchRemoteKey(keyData))
                    return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // --- Connection Triggers & Actions ---
        public void SetRemoteDeskCode(string code)
        {
            if (txtRemoteDeskCode != null && !txtRemoteDeskCode.IsDisposed)
            {
                txtRemoteDeskCode.Text = code ?? "";
            }
        }

        public void ConnectToDesk(string targetId)
        {
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action(() => ConnectToDesk(targetId)));
                return;
            }
            if (string.IsNullOrEmpty(targetId)) return;
            RestoreFromTray();
            if (txtRemoteDeskCode != null) txtRemoteDeskCode.Text = targetId;
            if (mainForm != null)
            {
                lblFooterStatus.Text = "🟡 Swapping Sides -> Connecting to " + targetId + "...";
                mainForm.InitiateRemoteConnection(targetId, keepMiniActive: true);
            }
        }

        private void TriggerConnect()
        {
            string target = txtRemoteDeskCode.Text.Trim();
            if (string.IsNullOrEmpty(target))
            {
                MessageBox.Show(this, "Please enter a valid remote Desk ID or IP address to connect.", "Enter Remote Desk Code", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                txtRemoteDeskCode.Focus();
                return;
            }

            string cleanTarget = System.Text.RegularExpressions.Regex.Replace(target, @"\D", "");
            bool isIpOrUrl = target.Contains(".") || target.StartsWith("http", StringComparison.OrdinalIgnoreCase);
            if (!isIpOrUrl && cleanTarget.Length != 9)
            {
                MessageBox.Show(this, "Desk ID must be 9 digits (e.g., 370-328-437) or a valid LAN IP.", "Invalid Desk ID Format", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                txtRemoteDeskCode.Focus();
                return;
            }

            string myCleanId = (mainForm != null && mainForm.CurrentHostDesktop != null)
                ? System.Text.RegularExpressions.Regex.Replace(mainForm.CurrentHostDesktop.RemoteId ?? "", @"\D", "")
                : System.Text.RegularExpressions.Regex.Replace(lblMyDeskId.Text ?? "", @"\D", "");
            if (!isIpOrUrl && !string.IsNullOrEmpty(myCleanId) && cleanTarget == myCleanId)
            {
                MessageBox.Show(this, "Self-connection blocked (Anti-Mirror Guard): You entered your own Desk ID.", "Self-Connection Blocked", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                txtRemoteDeskCode.Focus();
                return;
            }

            if (mainForm != null)
            {
                lblFooterStatus.Text = "🟡 Connecting to " + target + " via Cloud Middle Bridge...";
                if (lblToolbarDeskId != null) lblToolbarDeskId.Text = target;
                if (lblTabTitle != null) lblTabTitle.Text = "Connecting: " + target;
                btnConnect.Text = "Connecting...";
                btnConnect.NormalColor = Color.FromArgb(245, 158, 11);
                btnConnect.Invalidate();

                // Show Connecting Splash Screen immediately in Mini (matching Desk screen)
                if (pnlPreConnect != null) pnlPreConnect.Visible = false;
                if (pnlConnectedViewport != null) pnlConnectedViewport.Visible = true;
                if (remoteCanvas != null) remoteCanvas.Invalidate();

                // Initiate connection while KEEPING MiniDeskForm active as the primary viewport (passcode wired)
                string pass = (txtRemotePass != null) ? txtRemotePass.Text.Trim() : "";
                mainForm.InitiateRemoteConnection(target, keepMiniActive: true, passcode: pass);
            }
        }

        private void CopyDeskIdToClipboard()
        {
            try
            {
                string id = lblMyDeskId.Text.Replace(" ", "").Trim();
                if (!string.IsNullOrEmpty(id) && id != "---")
                {
                    Clipboard.SetText(id);
                    if (lblFooterStatus != null) lblFooterStatus.Text = "📋 Desk ID copied to clipboard (" + id + ")";
                }
            }
            catch { }
        }

        private void ActionAddContact()
        {
            string target = txtRemoteDeskCode.Text.Trim();
            if (string.IsNullOrEmpty(target))
            {
                MessageBox.Show(this, "Please enter a Desk ID above to add to contacts.", "Add Contact", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (mainForm != null)
            {
                mainForm.QuickAddContact(target);
                MessageBox.Show(this, "Desk ID " + target + " has been added to your Address Book / Contacts.", "Contact Saved", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void ActionStartHosting()
        {
            if (mainForm != null)
            {
                mainForm.StartHostDaemon();
                lblMyDeskStatus.Text = "🟢 Host Broadcast Active & Streaming via Cloud Relay";
                lblMyDeskStatus.ForeColor = Color.FromArgb(16, 185, 129);
                MessageBox.Show(this, "Host screening daemon is active and listening for authorized connections.", "Host Streaming Active", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void ActionStopSession()
        {
            if (mainForm != null)
            {
                if (mainForm.IsSessionActive || mainForm.CurrentConnectionState == MainForm.SessionConnectionState.Connecting)
                {
                    mainForm.DisconnectActiveSession();
                    if (pnlConnectedViewport != null) pnlConnectedViewport.Visible = false;
                    if (pnlPreConnect != null) pnlPreConnect.Visible = true;
                    lblFooterStatus.Text = "🟢 Session Disconnected | Ready";
                    btnConnect.Text = "🔗 Connect & Control Screen →";
                    btnConnect.NormalColor = Color.FromArgb(245, 158, 11);
                    btnConnect.Invalidate();
                }
                else
                {
                    lblFooterStatus.Text = "ℹ️ No active session is currently connected.";
                }
            }
        }

        private void ActionToggleFullScreen()
        {
            if (!isFullScreenMode)
            {
                previousWindowState = this.WindowState;
                previousBorderStyle = this.FormBorderStyle;
                previousBounds = this.Bounds;

                this.FormBorderStyle = FormBorderStyle.None;
                this.WindowState = FormWindowState.Normal;
                this.Bounds = Screen.FromControl(this).Bounds;
                if (topContainerPanel != null) topContainerPanel.Visible = false;
                if (footerStatusBar != null) footerStatusBar.Visible = false;
                isFullScreenMode = true;
                if (btnHeaderFullScreen != null) btnHeaderFullScreen.Text = "🗗";
            }
            else
            {
                this.FormBorderStyle = previousBorderStyle;
                this.WindowState = previousWindowState;
                if (previousWindowState == FormWindowState.Normal && !previousBounds.IsEmpty)
                {
                    this.Bounds = previousBounds;
                }
                if (topContainerPanel != null) topContainerPanel.Visible = true;
                if (footerStatusBar != null) footerStatusBar.Visible = true;
                isFullScreenMode = false;
                if (btnHeaderFullScreen != null) btnHeaderFullScreen.Text = "⛶";
            }
        }

        public void HideToTray(string reason = null)
        {
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action(() => HideToTray(reason)));
                return;
            }
            this.Hide();
            if (!string.IsNullOrEmpty(reason) && mainForm != null)
            {
                mainForm.ShowTrayNotification("jDroid-X-Desk Mini", reason, ToolTipIcon.Info);
            }
        }

        public void InvalidateRemoteCanvas()
        {
            if (remoteCanvas != null && !remoteCanvas.IsDisposed)
            {
                remoteCanvas.Invalidate();
            }
        }

        public void RestoreFromTray()
        {
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action(RestoreFromTray));
                return;
            }
            this.ShowInTaskbar = true;
            this.Visible = true;
            this.Show();
            this.WindowState = FormWindowState.Normal;
            this.BringToFront();
            this.Activate();
        }

        public void NotifyHostSessionActive(string sourceId)
        {
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action(() => NotifyHostSessionActive(sourceId)));
                return;
            }
            // Auto-hide popup window into system tray so remote user can see and control Desk 2's entire desktop!
            HideToTray("Remote connection active with " + sourceId + ".\nWorkstation minimized to system tray for remote desktop control.");
        }

        public void NotifyHostSessionClosed()
        {
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action(NotifyHostSessionClosed));
                return;
            }
            if (mainForm != null)
            {
                mainForm.ShowTrayNotification("jDroid-X-Desk Mini", "Remote session ended. Workstation released.", ToolTipIcon.Info);
            }
            RestoreFromTray();
        }

        public void OpenFullDeskDetails()
        {
            if (mainForm != null)
            {
                this.Hide();
                mainForm.ShowFullConsole();
            }
        }

        public void UpdateLiveState()
        {
            try
            {
                if (mainForm == null) return;

                string activeDeskId = (mainForm.CurrentHostDesktop != null) ? mainForm.CurrentHostDesktop.RemoteId : "---";
                if (lblMyDeskId != null && lblMyDeskId.Text != activeDeskId)
                {
                    lblMyDeskId.Text = activeDeskId;
                }

                // If remote host session is active, update status and auto-minimize once per session (won't fight manual restore)
                if (mainForm.IsHostServingRemoteClient && !mainForm.IsSessionActive)
                {
                    if (lblMyDeskStatus != null) lblMyDeskStatus.Text = "🟢 Active (Serving Remote Client)";
                    if (!autoMinimizedMiniForHostSession && this.Visible && this.WindowState != FormWindowState.Minimized)
                    {
                        autoMinimizedMiniForHostSession = true;
                        try { this.WindowState = FormWindowState.Minimized; } catch { }
                    }
                }
                else
                {
                    autoMinimizedMiniForHostSession = false;
                }

                if (mainForm.IsSessionActive)
                {
                    // Seamless Switch: Display Remote Viewport within THIS Screen
                    if (!pnlConnectedViewport.Visible)
                    {
                        pnlPreConnect.Visible = false;
                        pnlConnectedViewport.Visible = true;
                    }

                    string tid = mainForm.ActiveReceiverTargetId ?? "Remote Desk";
                    string hostId = (mainForm.CurrentHostDesktop != null && !string.IsNullOrEmpty(mainForm.CurrentHostDesktop.RemoteId)) ? mainForm.CurrentHostDesktop.RemoteId : "This Desk";
                    bool isConnectingState = (mainForm.CurrentConnectionState == MainForm.SessionConnectionState.Connecting);
                    if (lblToolbarStatusDot != null) lblToolbarStatusDot.Text = isConnectingState ? "🟡" : "🟢";
                    if (lblToolbarDeskId != null) lblToolbarDeskId.Text = hostId + " → " + tid;
                    if (lblTabTitle != null) lblTabTitle.Text = "Remote: " + tid;
                    double mbXfer = mainForm.BytesTransferred / 1048576.0;
                    if (lblFooterStatus != null)
                    {
                        lblFooterStatus.Text = isConnectingState
                            ? string.Format("🟡 Connecting to {0}... | {1} | {2}", tid, mainForm.ConnectionStageMessage ?? "Establishing P2P...", GpuAccelerationService.Instance.ShortLabel)
                            : string.Format("🟢 Connected {0} | ⚡ {1:F1} FPS | {2} ms RTT | {3:F1} MB | {4}", tid, mainForm.CurrentMeasuredFps, mainForm.LastMeasuredRttMs, mbXfer, GpuAccelerationService.Instance.ShortLabel);
                    }

                    // Dynamic State Updates for the 14 jDroid-X action buttons
                    if (btnDisplay != null)
                        btnDisplay.Text = "🖵 " + (mainForm.CurrentClientMonitorIdx == 3 ? "All" : (mainForm.CurrentClientMonitorIdx + 1).ToString());

                    if (btnRecord != null)
                    {
                        btnRecord.Text = mainForm.IsRecordingSession ? "🔴 REC" : "📹 PRO";
                        Color recAcc = mainForm.IsRecordingSession ? Color.FromArgb(220, 38, 38) : actionButtonAccents[btnRecord];
                        btnRecord.ForeColor = recAcc;
                        btnRecord.BackColor = mainForm.IsRecordingSession ? Color.FromArgb(55, 220, 38, 38) : (ThemePalette.IsDarkTheme ? Color.FromArgb(30, 41, 59) : Color.FromArgb(248, 250, 252));
                    }

                    if (btnWhiteboard != null)
                    {
                        Color wbAcc = actionButtonAccents[btnWhiteboard];
                        btnWhiteboard.ForeColor = wbAcc;
                        btnWhiteboard.BackColor = mainForm.IsWhiteboardActive ? Color.FromArgb(55, wbAcc) : (ThemePalette.IsDarkTheme ? Color.FromArgb(30, 41, 59) : Color.FromArgb(248, 250, 252));
                    }

                    if (btnPrivacy != null)
                    {
                        Color prAcc = actionButtonAccents[btnPrivacy];
                        btnPrivacy.ForeColor = prAcc;
                        btnPrivacy.BackColor = mainForm.IsPrivacyModeActive ? Color.FromArgb(55, prAcc) : (ThemePalette.IsDarkTheme ? Color.FromArgb(30, 41, 59) : Color.FromArgb(248, 250, 252));
                    }
                }
                else
                {
                    bool isConnecting = (mainForm.CurrentConnectionState == MainForm.SessionConnectionState.Connecting);
                    // Return to Pre-Connection Cards View only when NOT actively connecting (C-7)
                    if (isConnecting && remoteCanvas != null && remoteCanvas.Visible && !remoteCanvas.IsDisposed)
                    {
                        remoteCanvas.Invalidate();
                    }
                    if (!isConnecting && !pnlPreConnect.Visible)
                    {
                        pnlConnectedViewport.Visible = false;
                        pnlPreConnect.Visible = true;
                    }
                    if (!isConnecting && btnConnect != null && btnConnect.Text == "Connecting...")
                    {
                        btnConnect.Text = "🔗 Connect & Control Screen →";
                        btnConnect.NormalColor = Color.FromArgb(245, 158, 11);
                        btnConnect.Invalidate();
                    }
                    string targetId = !string.IsNullOrEmpty(mainForm.ActiveReceiverTargetId) ? mainForm.ActiveReceiverTargetId : txtRemoteDeskCode.Text.Trim();

                    if (isConnecting)
                    {
                        if (lblToolbarStatusDot != null) lblToolbarStatusDot.Text = "🟡";
                        string displayTarget = !string.IsNullOrEmpty(targetId) ? targetId : "Connecting...";
                        if (lblToolbarDeskId != null) lblToolbarDeskId.Text = displayTarget;
                        if (lblTabTitle != null) lblTabTitle.Text = displayTarget;
                        if (btnConnect.Text != "Connecting...")
                        {
                            btnConnect.Text = "Connecting...";
                            btnConnect.NormalColor = Color.FromArgb(245, 158, 11);
                        }
                        if (lblFooterStatus != null) lblFooterStatus.Text = "🟡 Connecting to " + displayTarget + " via Cloud Middle Bridge...";
                    }
                    else
                    {
                        if (lblToolbarStatusDot != null) lblToolbarStatusDot.Text = "🟢";
                        if (lblToolbarDeskId != null) lblToolbarDeskId.Text = "New Connection";
                        if (lblTabTitle != null) lblTabTitle.Text = "New Connection";

                        if (btnConnect.Text != "⚡ Connect")
                        {
                            btnConnect.Text = "⚡ Connect";
                            btnConnect.NormalColor = Color.FromArgb(16, 185, 129);
                            if (lblFooterStatus != null) lblFooterStatus.Text = "🟢 Ready | Cloud Middle Bridge Connected";
                        }
                    }
                }
            }
            catch { }
        }
    }

    // Helper Double-Buffered PictureBox to eliminate rendering flicker and support keyboard focus
    public class DoubleBufferedCanvas : PictureBox
    {
        public DoubleBufferedCanvas()
        {
            this.DoubleBuffered = true;
            this.TabStop = true;
            this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
            this.UpdateStyles();
        }
    }
}
