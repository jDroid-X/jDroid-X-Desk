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
    public class DeskConnectionSelection
    {
        public bool AllowInput { get; set; }
        public bool AllowClipboard { get; set; }
        public bool AllowFiles { get; set; }
        public bool LockLocalInput { get; set; }
        public bool AutoAcceptNextTime { get; set; }
        public string DeskConnectionType { get; set; }
        public int MonitorIndex { get; set; }
        public bool RememberDeskTypeForDevice { get; set; }
    }

    /// <summary>
    /// Shared OOPS MVC UI helper for Multi-Screen / Extended Desktop tick-boxes.
    /// Eliminates duplication between JDroidXIncomingSessionDialog and DeskConnectionTypeDialog.
    /// </summary>
    internal sealed class DeskModeTickBoxGroup
    {
        public CheckBox ChkPrimary { get; private set; }
        public CheckBox ChkExtended { get; private set; }
        public CheckBox ChkSecondary { get; private set; }
        public CheckBox ChkRemember { get; private set; }

        public string SelectedDeskType
        {
            get { return ChkExtended.Checked ? "extended" : (ChkSecondary.Checked ? "secondary" : "primary"); }
        }

        public int SelectedMonitorIndex
        {
            get { return DatabaseContext.MonitorIndexFromDeskType(SelectedDeskType); }
        }

        public bool RememberForDevice
        {
            get { return ChkRemember.Checked; }
        }

        public DeskModeTickBoxGroup(Panel parent, int startY, string defaultDeskType, bool defaultRemember, Color textPrimary, Color rememberColor, Color accentColor, bool showHeaderLabel)
        {
            int screenCount = Screen.AllScreens != null ? Screen.AllScreens.Length : 1;
            string normDef = (defaultDeskType ?? "primary").Trim().ToLowerInvariant();
            int y = startY;

            if (showHeaderLabel)
            {
                Label lblDeskType = new Label {
                    Text = string.Format("Multi-Screen / Desk Connection Type ({0} screen{1} detected):", screenCount, screenCount == 1 ? "" : "s"),
                    Font = new Font("Segoe UI", 8.2f, FontStyle.Bold),
                    ForeColor = accentColor,
                    Location = new Point(14, y),
                    AutoSize = true
                };
                parent.Controls.Add(lblDeskType);
                y += 22;
            }

            ChkPrimary = new CheckBox {
                Text = "Primary Screen Only (Display 1)",
                Checked = (normDef != "extended" && normDef != "secondary"),
                Location = new Point(16, y),
                AutoSize = true,
                ForeColor = textPrimary,
                Font = new Font("Segoe UI", 8.2f)
            };
            y += 22;

            ChkExtended = new CheckBox {
                Text = "Extended Desktop (All Screens Combined)",
                Checked = (normDef == "extended"),
                Location = new Point(16, y),
                AutoSize = true,
                ForeColor = textPrimary,
                Font = new Font("Segoe UI", 8.2f, FontStyle.Bold)
            };
            y += 22;

            ChkSecondary = new CheckBox {
                Text = screenCount > 1 ? "Secondary Display Only (Display 2)" : "Secondary Display Only (Display 2 / Extended)",
                Checked = (normDef == "secondary"),
                Location = new Point(16, y),
                AutoSize = true,
                ForeColor = textPrimary,
                Font = new Font("Segoe UI", 8.2f)
            };
            y += 26;

            ChkRemember = new CheckBox {
                Text = "Remember desk connection type for this device next time",
                Checked = defaultRemember,
                Location = new Point(16, y),
                AutoSize = true,
                ForeColor = rememberColor,
                Font = new Font("Segoe UI", 8f, FontStyle.Bold)
            };

            bool syncing = false;
            Action<CheckBox> selectSingle = (active) => {
                if (syncing) return;
                syncing = true;
                ChkPrimary.Checked = (active == ChkPrimary);
                ChkExtended.Checked = (active == ChkExtended);
                ChkSecondary.Checked = (active == ChkSecondary);
                syncing = false;
            };
            ChkPrimary.CheckedChanged += (s, e) => { if (ChkPrimary.Checked) selectSingle(ChkPrimary); else if (!ChkExtended.Checked && !ChkSecondary.Checked) ChkPrimary.Checked = true; };
            ChkExtended.CheckedChanged += (s, e) => { if (ChkExtended.Checked) selectSingle(ChkExtended); else if (!ChkPrimary.Checked && !ChkSecondary.Checked) ChkExtended.Checked = true; };
            ChkSecondary.CheckedChanged += (s, e) => { if (ChkSecondary.Checked) selectSingle(ChkSecondary); else if (!ChkPrimary.Checked && !ChkExtended.Checked) ChkSecondary.Checked = true; };

            parent.Controls.Add(ChkPrimary);
            parent.Controls.Add(ChkExtended);
            parent.Controls.Add(ChkSecondary);
            parent.Controls.Add(ChkRemember);
        }
    }

    public class JDroidXIncomingSessionDialog : Form
    {
        private Action<bool, bool, bool, bool> onAccept;
        private Action<bool, bool, bool, bool, bool> onAcceptWithAuto;
        private Action<DeskConnectionSelection> onAcceptWithSelection;
        private Action onDismiss;

        public JDroidXIncomingSessionDialog(string endpoint, Action<bool, bool, bool, bool> acceptCallback, Action dismissCallback)
            : this(endpoint, acceptCallback != null ? new Action<bool, bool, bool, bool, bool>((i, c, f, l, a) => acceptCallback(i, c, f, l)) : null, dismissCallback, true)
        {
        }

        public JDroidXIncomingSessionDialog(string endpoint, Action<bool, bool, bool, bool, bool> acceptCallback, Action dismissCallback, bool defaultAutoAcceptNextTime)
            : this(endpoint, acceptCallback != null ? new Action<DeskConnectionSelection>(sel => acceptCallback(sel.AllowInput, sel.AllowClipboard, sel.AllowFiles, sel.LockLocalInput, sel.AutoAcceptNextTime)) : null, dismissCallback, defaultAutoAcceptNextTime, "primary", true)
        {
        }

        public JDroidXIncomingSessionDialog(string endpoint, Action<DeskConnectionSelection> acceptSelectionCallback, Action dismissCallback, bool defaultAutoAcceptNextTime, string defaultDeskType, bool defaultRememberDeskType)
        {
            this.onAccept = null;
            this.onAcceptWithAuto = null;
            this.onAcceptWithSelection = acceptSelectionCallback;
            this.onDismiss = dismissCallback;

            this.Width = 420;
            this.Height = 398;
            this.FormBorderStyle = FormBorderStyle.None;
            this.StartPosition = FormStartPosition.Manual;
            this.TopMost = true;
            this.ShowInTaskbar = false;

            bool isDark = ThemePalette.IsDarkTheme;
            Color bgCard = isDark ? Color.FromArgb(15, 23, 42) : Color.FromArgb(255, 255, 255);
            Color topBarBg = isDark ? Color.FromArgb(30, 58, 138) : Color.FromArgb(37, 99, 235);
            Color textPrimary = isDark ? Color.White : Color.FromArgb(15, 23, 42);
            Color textSecondary = isDark ? Color.FromArgb(148, 163, 184) : Color.FromArgb(71, 85, 105);
            Color accentColor = isDark ? Color.FromArgb(56, 189, 248) : Color.FromArgb(37, 99, 235);
            Color borderColor = isDark ? Color.FromArgb(59, 130, 246) : Color.FromArgb(37, 99, 235);

            this.BackColor = bgCard;

            Rectangle workArea = Screen.PrimaryScreen.WorkingArea;
            this.Location = new Point(workArea.Right - this.Width - 24, workArea.Bottom - this.Height - 24);

            // Draggable Title Bar
            Panel topBar = new Panel { Dock = DockStyle.Top, Height = 40, BackColor = topBarBg, Padding = new Padding(12, 6, 8, 6), Cursor = Cursors.SizeAll };
            Label lblTitle = new Label { Text = "⚡ jDroid-X SESSION REQUEST", Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), ForeColor = Color.White, Dock = DockStyle.Left, AutoSize = true, Cursor = Cursors.SizeAll };

            // Drag Support so notification can be moved anywhere on screen
            Point dragOffset = Point.Empty;
            bool dragging = false;
            topBar.MouseDown += (s, e) => {
                if (e.Button == MouseButtons.Left) {
                    dragging = true;
                    dragOffset = new Point(e.X, e.Y);
                }
            };
            topBar.MouseMove += (s, e) => {
                if (dragging) {
                    Point currentScreenPos = PointToScreen(e.Location);
                    this.Location = new Point(currentScreenPos.X - dragOffset.X, currentScreenPos.Y - dragOffset.Y);
                }
            };
            topBar.MouseUp += (s, e) => { dragging = false; };

            lblTitle.MouseDown += (s, e) => {
                if (e.Button == MouseButtons.Left) {
                    dragging = true;
                    dragOffset = new Point(e.X + lblTitle.Left, e.Y + lblTitle.Top);
                }
            };
            lblTitle.MouseMove += (s, e) => {
                if (dragging) {
                    Point currentScreenPos = PointToScreen(new Point(e.X + lblTitle.Left, e.Y + lblTitle.Top));
                    this.Location = new Point(currentScreenPos.X - dragOffset.X, currentScreenPos.Y - dragOffset.Y);
                }
            };
            lblTitle.MouseUp += (s, e) => { dragging = false; };

            // Quick Dismiss Button (✕)
            Label btnClose = new Label {
                Text = "✕",
                Font = new Font("Segoe UI", 11f, FontStyle.Bold),
                ForeColor = Color.White,
                Dock = DockStyle.Right,
                Width = 28,
                TextAlign = ContentAlignment.MiddleCenter,
                Cursor = Cursors.Hand
            };
            btnClose.MouseEnter += (s, e) => { btnClose.ForeColor = Color.FromArgb(254, 202, 202); };
            btnClose.MouseLeave += (s, e) => { btnClose.ForeColor = Color.White; };
            btnClose.Click += (s, e) => {
                if (onDismiss != null) onDismiss();
                this.Close();
            };

            topBar.Controls.Add(lblTitle);
            topBar.Controls.Add(btnClose);

            // Content Panel
            Panel pnlContent = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 10, 16, 10), BackColor = bgCard };
            Label lblEndpoint = new Label { Text = "Remote Device: " + (string.IsNullOrEmpty(endpoint) ? "Remote Operator" : endpoint), Font = new Font("Segoe UI", 9f, FontStyle.Bold), ForeColor = accentColor, Location = new Point(14, 8), AutoSize = true };

            CheckBox chkInput = new CheckBox { Text = "Allow Mouse & Keyboard Control", Checked = true, Location = new Point(16, 36), AutoSize = true, ForeColor = textPrimary, Font = new Font("Segoe UI", 8.2f) };
            CheckBox chkClip = new CheckBox { Text = "Allow Clipboard Synchronization", Checked = true, Location = new Point(16, 60), AutoSize = true, ForeColor = textPrimary, Font = new Font("Segoe UI", 8.2f) };
            CheckBox chkFiles = new CheckBox { Text = "Allow File Transfer", Checked = true, Location = new Point(16, 84), AutoSize = true, ForeColor = textPrimary, Font = new Font("Segoe UI", 8.2f) };
            CheckBox chkLock = new CheckBox { Text = "Lock Local Physical Input", Checked = false, Location = new Point(16, 108), AutoSize = true, ForeColor = Color.FromArgb(220, 38, 38), Font = new Font("Segoe UI", 8.2f) };
            CheckBox chkAutoAcceptNext = new CheckBox { Text = "Auto-Accept next time (no popup for trusted desk)", Checked = defaultAutoAcceptNextTime, Location = new Point(16, 134), AutoSize = true, ForeColor = Color.FromArgb(16, 185, 129), Font = new Font("Segoe UI", 8.2f, FontStyle.Bold) };

            pnlContent.Controls.Add(lblEndpoint);
            pnlContent.Controls.Add(chkInput);
            pnlContent.Controls.Add(chkClip);
            pnlContent.Controls.Add(chkFiles);
            pnlContent.Controls.Add(chkLock);
            pnlContent.Controls.Add(chkAutoAcceptNext);

            DeskModeTickBoxGroup deskGroup = new DeskModeTickBoxGroup(pnlContent, 162, defaultDeskType, defaultRememberDeskType, textPrimary, textSecondary, accentColor, true);

            FlowLayoutPanel btnBox = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 46, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 6, 12, 0), BackColor = bgCard };
            ModernButton btnAccept = new ModernButton { Text = "✅ Accept", Size = new Size(110, 32), NormalColor = Color.FromArgb(16, 185, 129), HoverColor = Color.FromArgb(5, 150, 105), Margin = new Padding(8, 0, 0, 0) };
            ModernButton btnDismiss = new ModernButton { Text = "❌ Dismiss", Size = new Size(110, 32), NormalColor = Color.FromArgb(220, 38, 38), HoverColor = Color.FromArgb(185, 28, 28) };

            btnAccept.Click += (s, e) => {
                if (onAcceptWithSelection != null)
                {
                    onAcceptWithSelection(new DeskConnectionSelection {
                        AllowInput = chkInput.Checked,
                        AllowClipboard = chkClip.Checked,
                        AllowFiles = chkFiles.Checked,
                        LockLocalInput = chkLock.Checked,
                        AutoAcceptNextTime = chkAutoAcceptNext.Checked,
                        DeskConnectionType = deskGroup.SelectedDeskType,
                        MonitorIndex = deskGroup.SelectedMonitorIndex,
                        RememberDeskTypeForDevice = deskGroup.RememberForDevice
                    });
                }
                else if (onAcceptWithAuto != null) onAcceptWithAuto(chkInput.Checked, chkClip.Checked, chkFiles.Checked, chkLock.Checked, chkAutoAcceptNext.Checked);
                else if (onAccept != null) onAccept(chkInput.Checked, chkClip.Checked, chkFiles.Checked, chkLock.Checked);
                this.Close();
            };
            btnDismiss.Click += (s, e) => {
                if (onDismiss != null) onDismiss();
                this.Close();
            };

            btnBox.Controls.Add(btnAccept);
            btnBox.Controls.Add(btnDismiss);

            this.Controls.Add(pnlContent);
            this.Controls.Add(btnBox);
            this.Controls.Add(topBar);

            this.Paint += (s, e) => {
                using (Pen borderPen = new Pen(borderColor, 2))
                {
                    e.Graphics.DrawRectangle(borderPen, 0, 0, this.Width - 1, this.Height - 1);
                }
            };
        }
    }

    // Chesterton's Fence: Backward-compatible alias for existing callers
    public class AnyDeskIncomingSessionDialog : JDroidXIncomingSessionDialog
    {
        public AnyDeskIncomingSessionDialog(string endpoint, Action<bool, bool, bool, bool> acceptCallback, Action dismissCallback)
            : base(endpoint, acceptCallback, dismissCallback)
        {
        }
    }

    /// <summary>
    /// Outgoing Multi-Screen / Extended Desktop Connection Type Selector.
    /// Prompts user with tick-boxes when connecting to a device without a remembered desk profile.
    /// </summary>
    public class DeskConnectionTypeDialog : Form
    {
        public string SelectedDeskType { get; private set; }
        public int SelectedMonitorIndex { get; private set; }
        public bool RememberForDevice { get; private set; }

        public DeskConnectionTypeDialog(string targetDeskId, string defaultDeskType, bool defaultRemember)
        {
            SelectedDeskType = string.IsNullOrEmpty(defaultDeskType) ? "primary" : defaultDeskType.ToLowerInvariant();
            SelectedMonitorIndex = DatabaseContext.MonitorIndexFromDeskType(SelectedDeskType);
            RememberForDevice = defaultRemember;

            this.Width = 400;
            this.Height = 258;
            this.FormBorderStyle = FormBorderStyle.None;
            this.StartPosition = FormStartPosition.CenterParent;
            this.TopMost = true;
            this.ShowInTaskbar = false;

            bool isDark = ThemePalette.IsDarkTheme;
            Color bgCard = isDark ? Color.FromArgb(15, 23, 42) : Color.FromArgb(255, 255, 255);
            Color topBarBg = isDark ? Color.FromArgb(30, 58, 138) : Color.FromArgb(37, 99, 235);
            Color textPrimary = isDark ? Color.White : Color.FromArgb(15, 23, 42);
            Color accentColor = isDark ? Color.FromArgb(56, 189, 248) : Color.FromArgb(37, 99, 235);
            Color borderColor = accentColor;

            this.BackColor = bgCard;

            Panel topBar = new Panel { Dock = DockStyle.Top, Height = 36, BackColor = topBarBg, Padding = new Padding(12, 6, 8, 6) };
            Label lblTitle = new Label { Text = "🖥️ SELECT DESK CONNECTION TYPE", Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), ForeColor = Color.White, Dock = DockStyle.Left, AutoSize = true };
            topBar.Controls.Add(lblTitle);

            Panel pnl = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 10, 16, 10), BackColor = bgCard };
            Label lblTarget = new Label { Text = "Target Desk: " + (string.IsNullOrEmpty(targetDeskId) ? "Remote Desk" : targetDeskId), Font = new Font("Segoe UI", 9f, FontStyle.Bold), ForeColor = accentColor, Location = new Point(14, 8), AutoSize = true };
            pnl.Controls.Add(lblTarget);

            DeskModeTickBoxGroup deskGroup = new DeskModeTickBoxGroup(pnl, 38, SelectedDeskType, defaultRemember, textPrimary, Color.FromArgb(16, 185, 129), accentColor, false);

            FlowLayoutPanel btnBox = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 6, 12, 0), BackColor = bgCard };
            ModernButton btnOk = new ModernButton { Text = "⚡ Connect", Size = new Size(110, 30), NormalColor = Color.FromArgb(16, 185, 129), HoverColor = Color.FromArgb(5, 150, 105), Margin = new Padding(8, 0, 0, 0) };
            ModernButton btnCancel = new ModernButton { Text = "Cancel", Size = new Size(90, 30), NormalColor = Color.FromArgb(100, 116, 139), HoverColor = Color.FromArgb(71, 85, 105) };

            btnOk.Click += (s, e) => {
                SelectedDeskType = deskGroup.SelectedDeskType;
                SelectedMonitorIndex = deskGroup.SelectedMonitorIndex;
                RememberForDevice = deskGroup.RememberForDevice;
                this.DialogResult = DialogResult.OK;
                this.Close();
            };
            btnCancel.Click += (s, e) => {
                this.DialogResult = DialogResult.Cancel;
                this.Close();
            };

            btnBox.Controls.Add(btnOk);
            btnBox.Controls.Add(btnCancel);

            this.Controls.Add(pnl);
            this.Controls.Add(btnBox);
            this.Controls.Add(topBar);
            this.Paint += (s, e) => {
                using (Pen borderPen = new Pen(borderColor, 2))
                {
                    e.Graphics.DrawRectangle(borderPen, 0, 0, this.Width - 1, this.Height - 1);
                }
            };
        }
    }
}
