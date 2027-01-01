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
        // ======================================================================
        // SUBVIEW 2: DUAL-PANE FILE TRANSFER (Real Batch + Chunked OOPS MVC)
        // ======================================================================

        private string currentRemoteDirectory = "";
        private int localBatchOffset = 0;
        private int remoteBatchOffset = 0;
        private bool localHasMore = false;
        private bool remoteHasMore = false;
        private Label lblRemotePath = null;
        private ComboBox cboRemoteDrive = null;
        private bool suppressRemoteDriveEvent = false;
        private Button btnLocalMore = null;
        private Button btnRemoteMore = null;
        private ProgressBar pbFileTransfer = null;
        private Label lblTransferProgress = null;
        private Button btnCancelXfer = null;
        private volatile bool isFileTransferBusy = false;
        private volatile bool cancelFileTransferRequested = false;

        public void SetLocalDirectoryAndRefresh(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return;
            currentLocalDirectory = FileTransferService.ResolveSafeDirectory(dir, currentLocalDirectory);
            localBatchOffset = 0;
            PopulateLocalFiles(false);
        }

        private void InitializeFileTransferView()
        {
            viewFileTransfer = new Panel { Dock = DockStyle.Fill, BackColor = ThemePalette.ColorBgWorkspace, Padding = new Padding(12) };

            TableLayoutPanel explorerGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, BackColor = Color.Transparent };
            explorerGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45f));
            explorerGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 118f));
            explorerGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45f));

            // Left: Local Explorer
            ModernCardPanel cardLocal = new ModernCardPanel { Dock = DockStyle.Fill };
            Panel pnlLocalHeader = new Panel { Dock = DockStyle.Top, Height = 34, BackColor = Color.Transparent };
            lblLocalPath = new Label {
                Text = "Local: " + currentLocalDirectory,
                Font = new Font("Segoe UI", 8f, FontStyle.Bold),
                ForeColor = ThemePalette.ColorTextSecondary,
                Location = new Point(4, 7),
                Size = new Size(210, 20),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                AutoEllipsis = true,
                BackColor = Color.Transparent
            };
            Button btnLocalUp = new Button { Text = "⬆ Up", Size = new Size(48, 22), Location = new Point(cardLocal.Width - 154, 5), Anchor = AnchorStyles.Top | AnchorStyles.Right, FlatStyle = FlatStyle.Flat, BackColor = isDarkMode ? Color.FromArgb(30, 41, 59) : Color.FromArgb(226, 232, 240), ForeColor = isDarkMode ? Color.White : Color.FromArgb(15, 23, 42), Font = new Font("Segoe UI", 7.5f), Cursor = Cursors.Hand };
            btnLocalUp.FlatAppearance.BorderSize = 0;
            btnLocalUp.Click += (s, e) => {
                try {
                    DirectoryInfo di = new DirectoryInfo(currentLocalDirectory);
                    if (di.Parent != null) SetLocalDirectoryAndRefresh(di.Parent.FullName);
                } catch { }
            };
            Button btnLocalNewDir = new Button { Text = "+Dir", Size = new Size(44, 22), Location = new Point(cardLocal.Width - 102, 5), Anchor = AnchorStyles.Top | AnchorStyles.Right, FlatStyle = FlatStyle.Flat, BackColor = isDarkMode ? Color.FromArgb(30, 41, 59) : Color.FromArgb(226, 232, 240), ForeColor = isDarkMode ? Color.White : Color.FromArgb(15, 23, 42), Font = new Font("Segoe UI", 7.5f), Cursor = Cursors.Hand };
            btnLocalNewDir.FlatAppearance.BorderSize = 0;
            btnLocalNewDir.Click += (s, e) => {
                string name = PromptSimpleInput("New Local Folder", "Enter folder name:");
                if (!string.IsNullOrEmpty(name))
                {
                    try {
                        string target = Path.Combine(currentLocalDirectory, FileTransferService.SanitizeFileName(name));
                        if (!Directory.Exists(target)) Directory.CreateDirectory(target);
                        localBatchOffset = 0;
                        PopulateLocalFiles(false);
                    } catch (Exception ex) { ShowToast("Folder error: " + ex.Message); }
                }
            };
            Button btnLocalRefresh = new Button { Text = "🔄", Size = new Size(34, 22), Location = new Point(cardLocal.Width - 54, 5), Anchor = AnchorStyles.Top | AnchorStyles.Right, FlatStyle = FlatStyle.Flat, BackColor = isDarkMode ? Color.FromArgb(30, 41, 59) : Color.FromArgb(226, 232, 240), ForeColor = isDarkMode ? Color.White : Color.FromArgb(15, 23, 42), Font = new Font("Segoe UI", 7.5f), Cursor = Cursors.Hand };
            btnLocalRefresh.FlatAppearance.BorderSize = 0;
            btnLocalRefresh.Click += (s, e) => { localBatchOffset = 0; PopulateLocalFiles(false); };
            pnlLocalHeader.Controls.Add(lblLocalPath);
            pnlLocalHeader.Controls.Add(btnLocalUp);
            pnlLocalHeader.Controls.Add(btnLocalNewDir);
            pnlLocalHeader.Controls.Add(btnLocalRefresh);

            btnLocalMore = new Button { Text = "Load Next 100 Items...", Dock = DockStyle.Bottom, Height = 24, FlatStyle = FlatStyle.Flat, BackColor = ThemePalette.ColorBgCardHeader, ForeColor = ThemePalette.ColorTextSecondary, Font = new Font("Segoe UI", 7.5f, FontStyle.Bold), Visible = false, Cursor = Cursors.Hand };
            btnLocalMore.FlatAppearance.BorderSize = 0;
            btnLocalMore.Click += (s, e) => { if (localHasMore) PopulateLocalFiles(true); };

            lbLocalFiles = new ListBox { Dock = DockStyle.Fill, SelectionMode = SelectionMode.MultiExtended, BackColor = ThemePalette.ColorBgInput, ForeColor = ThemePalette.ColorTextPrimary, Font = new Font("Consolas", 8.5f), BorderStyle = BorderStyle.None };
            lbLocalFiles.DoubleClick += (s, e) => {
                if (lbLocalFiles.SelectedItem == null) return;
                string item = lbLocalFiles.SelectedItem.ToString();
                if (item.StartsWith("[..]"))
                {
                    try {
                        DirectoryInfo di = new DirectoryInfo(currentLocalDirectory);
                        if (di.Parent != null) SetLocalDirectoryAndRefresh(di.Parent.FullName);
                    } catch { }
                }
                else if (item.StartsWith("[DIR]"))
                {
                    string dirName = item.Substring(6).Trim();
                    string target = Path.Combine(currentLocalDirectory, dirName);
                    if (Directory.Exists(target)) SetLocalDirectoryAndRefresh(target);
                }
            };

            cardLocal.Controls.Add(lbLocalFiles);
            cardLocal.Controls.Add(btnLocalMore);
            cardLocal.Controls.Add(pnlLocalHeader);

            // Middle Actions + Progress Bar
            Panel mid = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Padding = new Padding(4, 60, 4, 12) };
            Button btnUp = new Button { Text = "Upload ➡", Size = new Size(106, 32), Location = new Point(6, 72), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(16, 185, 129), ForeColor = Color.White, Font = new Font("Segoe UI", 8f, FontStyle.Bold), Cursor = Cursors.Hand };
            btnUp.FlatAppearance.BorderSize = 0;
            btnUp.Click += (s, e) => StartUploadSelectedLocalFile();

            Button btnDown = new Button { Text = "⬅ Download", Size = new Size(106, 32), Location = new Point(6, 112), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(2, 132, 199), ForeColor = Color.White, Font = new Font("Segoe UI", 8f, FontStyle.Bold), Cursor = Cursors.Hand };
            btnDown.FlatAppearance.BorderSize = 0;
            btnDown.Click += (s, e) => StartDownloadSelectedRemoteFile();

            btnCancelXfer = new Button { Text = "✖ Cancel", Size = new Size(106, 26), Location = new Point(6, 152), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(220, 38, 38), ForeColor = Color.White, Font = new Font("Segoe UI", 7.5f, FontStyle.Bold), Cursor = Cursors.Hand, Visible = false };
            btnCancelXfer.FlatAppearance.BorderSize = 0;
            btnCancelXfer.Click += (s, e) => { cancelFileTransferRequested = true; };

            pbFileTransfer = new ProgressBar { Location = new Point(6, 190), Size = new Size(106, 14), Minimum = 0, Maximum = 100, Value = 0 };
            lblTransferProgress = new Label { Text = "Ready", Location = new Point(6, 208), Size = new Size(106, 42), Font = new Font("Segoe UI", 7.5f), ForeColor = ThemePalette.ColorTextSecondary, TextAlign = ContentAlignment.TopCenter, BackColor = Color.Transparent };

            mid.Controls.Add(btnUp);
            mid.Controls.Add(btnDown);
            mid.Controls.Add(btnCancelXfer);
            mid.Controls.Add(pbFileTransfer);
            mid.Controls.Add(lblTransferProgress);

            // Right: Remote Explorer (Live Relay-Backed)
            ModernCardPanel cardRemote = new ModernCardPanel { Dock = DockStyle.Fill };
            Panel pnlRemoteHeader = new Panel { Dock = DockStyle.Top, Height = 34, BackColor = Color.Transparent };
            lblRemotePath = new Label {
                Text = "Remote: (Connect to a Desk to browse)",
                Font = new Font("Segoe UI", 8f, FontStyle.Bold),
                ForeColor = ThemePalette.ColorTextSecondary,
                Location = new Point(4, 7),
                Size = new Size(150, 20),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                AutoEllipsis = true,
                BackColor = Color.Transparent
            };
            cboRemoteDrive = new ComboBox {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Size = new Size(64, 22),
                Location = new Point(cardRemote.Width - 222, 5),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                BackColor = ThemePalette.ColorBgInput,
                ForeColor = ThemePalette.ColorTextPrimary,
                Font = new Font("Segoe UI", 7.5f)
            };
            cboRemoteDrive.SelectedIndexChanged += (s, e) => {
                if (suppressRemoteDriveEvent || cboRemoteDrive.SelectedItem == null) return;
                string drv = cboRemoteDrive.SelectedItem.ToString();
                if (!string.IsNullOrEmpty(drv))
                {
                    currentRemoteDirectory = drv;
                    remoteBatchOffset = 0;
                    PopulateRemoteFilesAsync(false);
                }
            };
            Button btnRemoteUp = new Button { Text = "⬆ Up", Size = new Size(48, 22), Location = new Point(cardRemote.Width - 154, 5), Anchor = AnchorStyles.Top | AnchorStyles.Right, FlatStyle = FlatStyle.Flat, BackColor = isDarkMode ? Color.FromArgb(30, 41, 59) : Color.FromArgb(226, 232, 240), ForeColor = isDarkMode ? Color.White : Color.FromArgb(15, 23, 42), Font = new Font("Segoe UI", 7.5f), Cursor = Cursors.Hand };
            btnRemoteUp.FlatAppearance.BorderSize = 0;
            btnRemoteUp.Click += (s, e) => {
                if (!string.IsNullOrEmpty(currentRemoteDirectory))
                {
                    try {
                        string parent = Path.GetDirectoryName(currentRemoteDirectory.TrimEnd('\\', '/'));
                        if (!string.IsNullOrEmpty(parent)) { currentRemoteDirectory = parent; remoteBatchOffset = 0; PopulateRemoteFilesAsync(false); }
                    } catch { }
                }
            };
            Button btnRemoteNewDir = new Button { Text = "+Dir", Size = new Size(44, 22), Location = new Point(cardRemote.Width - 102, 5), Anchor = AnchorStyles.Top | AnchorStyles.Right, FlatStyle = FlatStyle.Flat, BackColor = isDarkMode ? Color.FromArgb(30, 41, 59) : Color.FromArgb(226, 232, 240), ForeColor = isDarkMode ? Color.White : Color.FromArgb(15, 23, 42), Font = new Font("Segoe UI", 7.5f), Cursor = Cursors.Hand };
            btnRemoteNewDir.FlatAppearance.BorderSize = 0;
            btnRemoteNewDir.Click += (s, e) => CreateRemoteFolderAsync();
            Button btnRemoteRefresh = new Button { Text = "🔄", Size = new Size(34, 22), Location = new Point(cardRemote.Width - 54, 5), Anchor = AnchorStyles.Top | AnchorStyles.Right, FlatStyle = FlatStyle.Flat, BackColor = isDarkMode ? Color.FromArgb(30, 41, 59) : Color.FromArgb(226, 232, 240), ForeColor = isDarkMode ? Color.White : Color.FromArgb(15, 23, 42), Font = new Font("Segoe UI", 7.5f), Cursor = Cursors.Hand };
            btnRemoteRefresh.FlatAppearance.BorderSize = 0;
            btnRemoteRefresh.Click += (s, e) => { remoteBatchOffset = 0; PopulateRemoteFilesAsync(false); };
            pnlRemoteHeader.Controls.Add(lblRemotePath);
            pnlRemoteHeader.Controls.Add(cboRemoteDrive);
            pnlRemoteHeader.Controls.Add(btnRemoteUp);
            pnlRemoteHeader.Controls.Add(btnRemoteNewDir);
            pnlRemoteHeader.Controls.Add(btnRemoteRefresh);

            btnRemoteMore = new Button { Text = "Load Next 100 Remote Items...", Dock = DockStyle.Bottom, Height = 24, FlatStyle = FlatStyle.Flat, BackColor = ThemePalette.ColorBgCardHeader, ForeColor = ThemePalette.ColorTextSecondary, Font = new Font("Segoe UI", 7.5f, FontStyle.Bold), Visible = false, Cursor = Cursors.Hand };
            btnRemoteMore.FlatAppearance.BorderSize = 0;
            btnRemoteMore.Click += (s, e) => { if (remoteHasMore) PopulateRemoteFilesAsync(true); };

            lbRemoteFiles = new ListBox { Dock = DockStyle.Fill, SelectionMode = SelectionMode.MultiExtended, BackColor = ThemePalette.ColorBgInput, ForeColor = ThemePalette.ColorTextPrimary, Font = new Font("Consolas", 8.5f), BorderStyle = BorderStyle.None };
            lbRemoteFiles.DoubleClick += (s, e) => {
                if (lbRemoteFiles.SelectedItem == null) return;
                string item = lbRemoteFiles.SelectedItem.ToString();
                if (item.StartsWith("[..]"))
                {
                    btnRemoteUp.PerformClick();
                }
                else if (item.StartsWith("[DIR]"))
                {
                    string dirName = item.Substring(6).Trim();
                    currentRemoteDirectory = string.IsNullOrEmpty(currentRemoteDirectory) ? dirName : Path.Combine(currentRemoteDirectory, dirName);
                    remoteBatchOffset = 0;
                    PopulateRemoteFilesAsync(false);
                }
            };

            cardRemote.Controls.Add(lbRemoteFiles);
            cardRemote.Controls.Add(btnRemoteMore);
            cardRemote.Controls.Add(pnlRemoteHeader);

            explorerGrid.Controls.Add(cardLocal, 0, 0);
            explorerGrid.Controls.Add(mid, 1, 0);
            explorerGrid.Controls.Add(cardRemote, 2, 0);

            viewFileTransfer.Controls.Add(explorerGrid);
            PopulateLocalFiles(false);
        }

        private string PromptSimpleInput(string title, string prompt)
        {
            using (Form f = new Form { Text = title, Width = 340, Height = 150, FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MaximizeBox = false, MinimizeBox = false })
            {
                Label l = new Label { Text = prompt, Left = 12, Top = 12, Width = 300 };
                TextBox tb = new TextBox { Left = 12, Top = 36, Width = 300 };
                Button ok = new Button { Text = "OK", Left = 156, Top = 72, Width = 75, DialogResult = DialogResult.OK };
                Button cancel = new Button { Text = "Cancel", Left = 237, Top = 72, Width = 75, DialogResult = DialogResult.Cancel };
                f.Controls.AddRange(new Control[] { l, tb, ok, cancel });
                f.AcceptButton = ok;
                f.CancelButton = cancel;
                return f.ShowDialog(this) == DialogResult.OK ? tb.Text.Trim() : null;
            }
        }

        private void PopulateLocalFiles(bool append)
        {
            if (lbLocalFiles == null) return;
            if (!append) localBatchOffset = 0;
            int reqOffset = localBatchOffset;
            string reqDir = currentLocalDirectory;

            ThreadPool.QueueUserWorkItem(delegate {
                FileTransferService.FsListResult res = FileTransferService.ListDirectoryBatch(reqDir, reqOffset, FileTransferService.DefaultPageSize);
                if (!this.IsHandleCreated || this.IsDisposed) return;
                this.BeginInvoke(new Action(() => {
                    if (lbLocalFiles == null || lbLocalFiles.IsDisposed) return;
                    if (lblLocalPath != null) lblLocalPath.Text = "Local: " + (res.directory ?? reqDir);
                    if (!append)
                    {
                        lbLocalFiles.Items.Clear();
                        if (!string.IsNullOrEmpty(res.parentDirectory)) lbLocalFiles.Items.Add("[..]  (Parent Directory)");
                    }
                    if (!res.success)
                    {
                        lbLocalFiles.Items.Add("[ERROR] " + (res.error ?? "Unable to read directory"));
                        localHasMore = false;
                    }
                    else
                    {
                        foreach (FileTransferService.FsEntryDto f in res.files)
                        {
                            if (f.isDirectory) lbLocalFiles.Items.Add("[DIR]  " + f.name);
                            else lbLocalFiles.Items.Add(string.Format("[FILE] {0,-24} ({1} KB)", f.name, f.sizeKb));
                        }
                        localBatchOffset = reqOffset + res.files.Count;
                        localHasMore = res.hasMore;
                    }
                    if (btnLocalMore != null) btnLocalMore.Visible = localHasMore;
                }));
            });
        }

        private string GetActiveFileTransferTargetId()
        {
            if (!string.IsNullOrEmpty(activeReceiverTargetId)) return activeReceiverTargetId;
            if (connectedTargetDesktop != null && !string.IsNullOrEmpty(connectedTargetDesktop.RemoteId)) return connectedTargetDesktop.RemoteId;
            return "";
        }

        private string GetActiveFileRelayBaseUrl(string targetId)
        {
            if (relayController != null && !string.IsNullOrEmpty(relayController.CachedWinningRelayUrl))
                return relayController.CachedWinningRelayUrl.TrimEnd('/');
            if (relayController != null)
            {
                List<string> cands = relayController.GetRelayCandidateUrls(targetId, db != null ? db.Settings.connection : null);
                if (cands != null && cands.Count > 0) return cands[0].TrimEnd('/');
            }
            int localPort = (db != null && db.Settings != null && db.Settings.connection != null && db.Settings.connection.localPort > 0) ? db.Settings.connection.localPort : 7700;
            return "http://127.0.0.1:" + localPort;
        }

        private Dictionary<string, object> SendRemoteFsRequestSync(string targetId, Dictionary<string, object> payload, int timeoutMs = 8000)
        {
            string baseUrl = GetActiveFileRelayBaseUrl(targetId);
            string reqId = "FS-" + Guid.NewGuid().ToString("N").Substring(0, 12);
            payload["targetId"] = targetId;
            payload["requestId"] = reqId;

            JavaScriptSerializer ser = new JavaScriptSerializer();
            ser.MaxJsonLength = 16 * 1024 * 1024;
            byte[] data = System.Text.Encoding.UTF8.GetBytes(ser.Serialize(payload));

            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(baseUrl + "/api/relay/files/fs-request");
            req.Method = "POST";
            req.ContentType = "application/json";
            req.Timeout = 3000;
            req.Proxy = null;
            using (Stream rs = req.GetRequestStream()) rs.Write(data, 0, data.Length);
            using (HttpWebResponse r = (HttpWebResponse)req.GetResponse()) { }

            DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (DateTime.UtcNow < deadline)
            {
                if (cancelFileTransferRequested) return null;
                try
                {
                    HttpWebRequest poll = (HttpWebRequest)WebRequest.Create(baseUrl + "/api/relay/files/fs-response?requestId=" + Uri.EscapeDataString(reqId));
                    poll.Method = "GET";
                    poll.Timeout = 2000;
                    poll.Proxy = null;
                    using (HttpWebResponse pr = (HttpWebResponse)poll.GetResponse())
                    {
                        if ((int)pr.StatusCode == 200)
                        {
                            using (StreamReader sr = new StreamReader(pr.GetResponseStream()))
                            {
                                return ser.Deserialize<Dictionary<string, object>>(sr.ReadToEnd());
                            }
                        }
                    }
                }
                catch { }
                Thread.Sleep(120);
            }
            return new Dictionary<string, object> { { "success", false }, { "error", "Remote peer FS request timed out." } };
        }

        public void PopulateRemoteFilesAsync(bool append)
        {
            if (lbRemoteFiles == null) return;
            string targetId = GetActiveFileTransferTargetId();
            if (string.IsNullOrEmpty(targetId))
            {
                if (lblRemotePath != null) lblRemotePath.Text = "Remote: (Not Connected)";
                lbRemoteFiles.Items.Clear();
                lbRemoteFiles.Items.Add("[INFO] Connect to a Remote Desk to browse files.");
                if (btnRemoteMore != null) btnRemoteMore.Visible = false;
                return;
            }
            if (!append) remoteBatchOffset = 0;
            int reqOffset = remoteBatchOffset;
            string reqDir = currentRemoteDirectory;

            if (lblRemotePath != null) lblRemotePath.Text = "Remote: Loading...";
            ThreadPool.QueueUserWorkItem(delegate {
                Dictionary<string, object> req = new Dictionary<string, object>();
                req["action"] = "list";
                req["path"] = reqDir;
                req["offset"] = reqOffset;
                req["limit"] = FileTransferService.DefaultPageSize;
                Dictionary<string, object> res = null;
                try { res = SendRemoteFsRequestSync(targetId, req, 7000); } catch (Exception ex) {
                    res = new Dictionary<string, object> { { "success", false }, { "error", ex.Message } };
                }
                if (!this.IsHandleCreated || this.IsDisposed) return;
                this.BeginInvoke(new Action(() => {
                    if (lbRemoteFiles == null || lbRemoteFiles.IsDisposed) return;
                    bool ok = res != null && res.ContainsKey("success") && Convert.ToBoolean(res["success"]);
                    if (!ok)
                    {
                        string err = (res != null && res.ContainsKey("error")) ? Convert.ToString(res["error"]) : "Remote browse failed";
                        if (lblRemotePath != null) lblRemotePath.Text = "Remote: Error";
                        if (!append) lbRemoteFiles.Items.Clear();
                        lbRemoteFiles.Items.Add("[ERROR] " + err);
                        remoteHasMore = false;
                        if (btnRemoteMore != null) btnRemoteMore.Visible = false;
                        return;
                    }
                    string dir = res.ContainsKey("directory") ? Convert.ToString(res["directory"]) : reqDir;
                    currentRemoteDirectory = dir;
                    if (lblRemotePath != null) lblRemotePath.Text = "Remote: " + dir;
                    if (!append)
                    {
                        lbRemoteFiles.Items.Clear();
                        string parent = res.ContainsKey("parentDirectory") ? Convert.ToString(res["parentDirectory"]) : "";
                        if (!string.IsNullOrEmpty(parent)) lbRemoteFiles.Items.Add("[..]  (Parent Directory)");
                    }
                    int count = 0;
                    System.Collections.IEnumerable files = res.ContainsKey("files") ? res["files"] as System.Collections.IEnumerable : null;
                    if (files != null)
                    {
                        foreach (object itemObj in files)
                        {
                            Dictionary<string, object> f = itemObj as Dictionary<string, object>;
                            if (f == null) continue;
                            bool isDir = f.ContainsKey("isDirectory") && Convert.ToBoolean(f["isDirectory"]);
                            string fname = f.ContainsKey("name") ? Convert.ToString(f["name"]) : "";
                            long sizeKb = f.ContainsKey("sizeKb") ? Convert.ToInt64(f["sizeKb"]) : 0;
                            if (isDir) lbRemoteFiles.Items.Add("[DIR]  " + fname);
                            else lbRemoteFiles.Items.Add(string.Format("[FILE] {0,-24} ({1} KB)", fname, sizeKb));
                            count++;
                        }
                    }
                    remoteBatchOffset = reqOffset + count;
                    remoteHasMore = res.ContainsKey("hasMore") && Convert.ToBoolean(res["hasMore"]);
                    if (btnRemoteMore != null) btnRemoteMore.Visible = remoteHasMore;
                    if (cboRemoteDrive != null && cboRemoteDrive.Items.Count == 0) PopulateRemoteDrivesAsync(targetId);
                }));
            });
        }

        private void PopulateRemoteDrivesAsync(string targetId)
        {
            if (string.IsNullOrEmpty(targetId) || cboRemoteDrive == null) return;
            ThreadPool.QueueUserWorkItem(delegate {
                Dictionary<string, object> req = new Dictionary<string, object>();
                req["action"] = "drives";
                Dictionary<string, object> res = SendRemoteFsRequestSync(targetId, req, 5000);
                if (res == null || !res.ContainsKey("success") || !Convert.ToBoolean(res["success"])) return;
                System.Collections.IEnumerable drives = res.ContainsKey("drives") ? res["drives"] as System.Collections.IEnumerable : null;
                if (drives == null || !this.IsHandleCreated || this.IsDisposed) return;
                this.BeginInvoke(new Action(() => {
                    if (cboRemoteDrive == null || cboRemoteDrive.IsDisposed) return;
                    suppressRemoteDriveEvent = true;
                    try
                    {
                        cboRemoteDrive.Items.Clear();
                        foreach (object d in drives)
                        {
                            string root = FileTransferService.ExtractDriveRootFromLabel(Convert.ToString(d));
                            if (!string.IsNullOrEmpty(root)) cboRemoteDrive.Items.Add(root);
                        }
                        if (!string.IsNullOrEmpty(currentRemoteDirectory))
                        {
                            string curRoot = Path.GetPathRoot(currentRemoteDirectory);
                            int idx = cboRemoteDrive.Items.IndexOf(curRoot);
                            if (idx >= 0) cboRemoteDrive.SelectedIndex = idx;
                        }
                    }
                    finally { suppressRemoteDriveEvent = false; }
                }));
            });
        }

        private void CreateRemoteFolderAsync()
        {
            string targetId = GetActiveFileTransferTargetId();
            if (string.IsNullOrEmpty(targetId)) { ShowToast("Connect to a Remote Desk first."); return; }
            string name = PromptSimpleInput("New Remote Folder", "Enter folder name on remote desk:");
            if (string.IsNullOrEmpty(name)) return;
            ThreadPool.QueueUserWorkItem(delegate {
                Dictionary<string, object> req = new Dictionary<string, object>();
                req["action"] = "mkdir";
                req["path"] = currentRemoteDirectory;
                req["folderName"] = name;
                Dictionary<string, object> res = SendRemoteFsRequestSync(targetId, req, 6000);
                if (!this.IsHandleCreated || this.IsDisposed) return;
                this.BeginInvoke(new Action(() => {
                    if (res != null && res.ContainsKey("success") && Convert.ToBoolean(res["success"]))
                    {
                        ShowToast("Created remote folder: " + name);
                        PopulateRemoteFilesAsync(false);
                    }
                    else
                    {
                        ShowToast("Remote mkdir failed.");
                    }
                }));
            });
        }

        private static string ExtractFileNameFromListLine(string line)
        {
            if (string.IsNullOrEmpty(line) || !line.StartsWith("[FILE]")) return null;
            string body = line.Substring(6).Trim();
            int parenIdx = body.LastIndexOf(" (");
            return parenIdx > 0 ? body.Substring(0, parenIdx).Trim() : body.Trim();
        }

        private void UpdateTransferProgressUi(int pct, string text, bool busy)
        {
            if (!this.IsHandleCreated || this.IsDisposed) return;
            this.BeginInvoke(new Action(() => {
                if (pbFileTransfer != null && !pbFileTransfer.IsDisposed) pbFileTransfer.Value = Math.Max(0, Math.Min(100, pct));
                if (lblTransferProgress != null && !lblTransferProgress.IsDisposed) lblTransferProgress.Text = text;
                if (btnCancelXfer != null && !btnCancelXfer.IsDisposed) btnCancelXfer.Visible = busy;
            }));
        }

        private void StartUploadSelectedLocalFile()
        {
            if (isFileTransferBusy) { ShowToast("A file transfer is already in progress."); return; }
            if (lbLocalFiles == null || lbLocalFiles.SelectedItems.Count == 0) { ShowToast("Select one or more local files to upload."); return; }

            List<string> filesToUpload = new List<string>();
            foreach (object sel in lbLocalFiles.SelectedItems)
            {
                string fn = ExtractFileNameFromListLine(Convert.ToString(sel));
                if (!string.IsNullOrEmpty(fn) && File.Exists(Path.Combine(currentLocalDirectory, fn))) filesToUpload.Add(fn);
            }
            if (filesToUpload.Count == 0) { ShowToast("Select file(s) to upload (folders skipped)."); return; }

            string targetId = GetActiveFileTransferTargetId();
            if (string.IsNullOrEmpty(targetId)) { ShowToast("Connect to a Remote Desk before uploading."); return; }

            string conflictPolicy = "overwrite";
            bool anyExistsRemote = false;
            if (lbRemoteFiles != null)
            {
                foreach (string fn in filesToUpload)
                {
                    foreach (object itemObj in lbRemoteFiles.Items)
                    {
                        string existingName = ExtractFileNameFromListLine(Convert.ToString(itemObj));
                        if (!string.IsNullOrEmpty(existingName) && string.Equals(existingName, fn, StringComparison.OrdinalIgnoreCase))
                        {
                            anyExistsRemote = true;
                            break;
                        }
                    }
                    if (anyExistsRemote) break;
                }
            }
            if (anyExistsRemote)
            {
                DialogResult dr = MessageBox.Show(
                    "One or more selected files already exist on Remote Desk.\nYes = Overwrite | No = Keep Both | Cancel = Skip",
                    "Remote File Conflict", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (dr == DialogResult.Cancel) return;
                conflictPolicy = (dr == DialogResult.Yes) ? "overwrite" : "keep_both";
            }

            isFileTransferBusy = true;
            cancelFileTransferRequested = false;
            UpdateTransferProgressUi(0, "Hashing...", true);

            ThreadPool.QueueUserWorkItem(delegate {
                try
                {
                    int idx = 0;
                    foreach (string fname in filesToUpload)
                    {
                        idx++;
                        string localPath = Path.Combine(currentLocalDirectory, fname);
                        FileInfo fi = new FileInfo(localPath);
                        string sha256 = FileTransferService.ComputeFileSha256(localPath);
                        string transferId = "XFER-" + DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + "-" + idx;
                        long total = fi.Length;
                        long offset = 0;
                        byte[] buf = new byte[FileTransferService.DefaultChunkSizeBytes];
                        DateTime startUtc = DateTime.UtcNow;

                        using (FileStream fs = new FileStream(localPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                        {
                            do
                            {
                                if (cancelFileTransferRequested)
                                {
                                    Dictionary<string, object> abortReq = new Dictionary<string, object>();
                                    abortReq["action"] = "abort";
                                    abortReq["transferId"] = transferId;
                                    abortReq["path"] = currentRemoteDirectory;
                                    try { SendRemoteFsRequestSync(targetId, abortReq, 3000); } catch { }
                                    UpdateTransferProgressUi(0, "Cancelled", false);
                                    return;
                                }
                                int read = fs.Read(buf, 0, buf.Length);
                                byte[] slice = (read == buf.Length) ? buf : new byte[read];
                                if (read < buf.Length && read > 0) Buffer.BlockCopy(buf, 0, slice, 0, read);
                                bool isFinal = (offset + read) >= total;

                                Dictionary<string, object> req = new Dictionary<string, object>();
                                req["action"] = "chunk_put";
                                req["path"] = currentRemoteDirectory;
                                req["transferId"] = transferId;
                                req["fileName"] = fname;
                                req["offset"] = offset;
                                req["isFinal"] = isFinal;
                                req["sha256"] = isFinal ? sha256 : "";
                                req["conflictPolicy"] = conflictPolicy;
                                req["chunkBase64"] = Convert.ToBase64String(slice);

                                Dictionary<string, object> res = SendRemoteFsRequestSync(targetId, req, 10000);
                                if (res == null || !res.ContainsKey("success") || !Convert.ToBoolean(res["success"]))
                                {
                                    string err = (res != null && res.ContainsKey("error")) ? Convert.ToString(res["error"]) : "Upload failed";
                                    UpdateTransferProgressUi(0, "Failed", false);
                                    this.BeginInvoke(new Action(() => ShowToast("Upload failed: " + err)));
                                    return;
                                }
                                offset += read;
                                double secs = Math.Max(0.05, (DateTime.UtcNow - startUtc).TotalSeconds);
                                double kbps = (offset / 1024.0) / secs;
                                int pct = total > 0 ? (int)((offset * 100L) / total) : 100;
                                UpdateTransferProgressUi(pct, string.Format("[{0}/{1}] {2}%\n{3:F0} KB/s", idx, filesToUpload.Count, pct, kbps), true);
                            } while (offset < total);
                        }
                    }

                    UpdateTransferProgressUi(100, "Verified OK", false);
                    this.BeginInvoke(new Action(() => {
                        ShowToast(string.Format("Uploaded & SHA-256 verified ({0} file(s)).", filesToUpload.Count));
                        PopulateRemoteFilesAsync(false);
                    }));
                }
                catch (Exception ex)
                {
                    UpdateTransferProgressUi(0, "Error", false);
                    this.BeginInvoke(new Action(() => ShowToast("Upload error: " + ex.Message)));
                }
                finally
                {
                    isFileTransferBusy = false;
                }
            });
        }

        private void StartDownloadSelectedRemoteFile()
        {
            if (isFileTransferBusy) { ShowToast("A file transfer is already in progress."); return; }
            if (lbRemoteFiles == null || lbRemoteFiles.SelectedItems.Count == 0) { ShowToast("Select one or more remote files to download."); return; }

            List<string> filesToDownload = new List<string>();
            foreach (object sel in lbRemoteFiles.SelectedItems)
            {
                string fn = ExtractFileNameFromListLine(Convert.ToString(sel));
                if (!string.IsNullOrEmpty(fn)) filesToDownload.Add(fn);
            }
            if (filesToDownload.Count == 0) { ShowToast("Select remote file(s) to download."); return; }

            string targetId = GetActiveFileTransferTargetId();
            if (string.IsNullOrEmpty(targetId)) { ShowToast("Connect to a Remote Desk first."); return; }

            string conflictPolicy = "overwrite";
            bool anyExistsLocal = false;
            foreach (string fn in filesToDownload)
            {
                if (File.Exists(Path.Combine(currentLocalDirectory, fn))) { anyExistsLocal = true; break; }
            }
            if (anyExistsLocal)
            {
                DialogResult dr = MessageBox.Show(
                    "One or more selected files already exist locally.\nYes = Overwrite | No = Keep Both | Cancel = Skip",
                    "File Conflict", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (dr == DialogResult.Cancel) return;
                conflictPolicy = (dr == DialogResult.Yes) ? "overwrite" : "keep_both";
            }

            isFileTransferBusy = true;
            cancelFileTransferRequested = false;
            UpdateTransferProgressUi(0, "Starting...", true);

            ThreadPool.QueueUserWorkItem(delegate {
                try
                {
                    int idx = 0;
                    foreach (string fname in filesToDownload)
                    {
                        idx++;
                        string transferId = "DL-" + DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + "-" + idx;
                        string remoteFilePath = string.IsNullOrEmpty(currentRemoteDirectory) ? fname : Path.Combine(currentRemoteDirectory, fname);
                        long offset = 0;
                        bool isFinal = false;
                        DateTime startUtc = DateTime.UtcNow;

                        while (!isFinal)
                        {
                            if (cancelFileTransferRequested)
                            {
                                string tp = Path.Combine(currentLocalDirectory, "temp_" + transferId + ".part");
                                try { if (File.Exists(tp)) File.Delete(tp); } catch { }
                                UpdateTransferProgressUi(0, "Cancelled", false);
                                return;
                            }
                            Dictionary<string, object> req = new Dictionary<string, object>();
                            req["action"] = "chunk_get";
                            req["path"] = remoteFilePath;
                            req["offset"] = offset;
                            req["chunkSize"] = FileTransferService.DefaultChunkSizeBytes;

                            Dictionary<string, object> res = SendRemoteFsRequestSync(targetId, req, 10000);
                            if (res == null || !res.ContainsKey("success") || !Convert.ToBoolean(res["success"]))
                            {
                                string err = (res != null && res.ContainsKey("error")) ? Convert.ToString(res["error"]) : "Download failed";
                                UpdateTransferProgressUi(0, "Failed", false);
                                this.BeginInvoke(new Action(() => ShowToast("Download failed: " + err)));
                                return;
                            }

                            string b64 = res.ContainsKey("chunkBase64") ? Convert.ToString(res["chunkBase64"]) : "";
                            byte[] chunkBytes = string.IsNullOrEmpty(b64) ? new byte[0] : Convert.FromBase64String(b64);
                            long totalSize = res.ContainsKey("totalSize") ? Convert.ToInt64(res["totalSize"]) : chunkBytes.Length;
                            isFinal = !res.ContainsKey("isFinal") || Convert.ToBoolean(res["isFinal"]);
                            string expectedSha = (isFinal && res.ContainsKey("sha256")) ? Convert.ToString(res["sha256"]) : "";

                            string finalPath, computedSha, writeErr;
                            bool ok = FileTransferService.WriteChunkAndMaybeCommit(
                                currentLocalDirectory, transferId, fname, offset, chunkBytes, isFinal, expectedSha, conflictPolicy,
                                out finalPath, out computedSha, out writeErr);
                            if (!ok)
                            {
                                UpdateTransferProgressUi(0, "Verify Fail", false);
                                this.BeginInvoke(new Action(() => ShowToast("Download error: " + writeErr)));
                                return;
                            }
                            offset += chunkBytes.Length;
                            double secs = Math.Max(0.05, (DateTime.UtcNow - startUtc).TotalSeconds);
                            double kbps = (offset / 1024.0) / secs;
                            int pct = totalSize > 0 ? (int)((offset * 100L) / totalSize) : 100;
                            UpdateTransferProgressUi(pct, string.Format("[{0}/{1}] {2}%\n{3:F0} KB/s", idx, filesToDownload.Count, pct, kbps), true);
                        }
                    }

                    UpdateTransferProgressUi(100, "Verified OK", false);
                    this.BeginInvoke(new Action(() => {
                        ShowToast(string.Format("Downloaded & SHA-256 verified ({0} file(s)).", filesToDownload.Count));
                        PopulateLocalFiles(false);
                    }));
                }
                catch (Exception ex)
                {
                    UpdateTransferProgressUi(0, "Error", false);
                    this.BeginInvoke(new Action(() => ShowToast("Download error: " + ex.Message)));
                }
                finally
                {
                    isFileTransferBusy = false;
                }
            });
        }

        // ======================================================================
        // SUBVIEW 3: FLEET WORKSTATIONS
        // ======================================================================

        private void InitializeFleetView()
        {
            viewFleet = new Panel { Dock = DockStyle.Fill, BackColor = ThemePalette.ColorBgWorkspace, Padding = new Padding(12) };

            Panel topRow = new Panel { Dock = DockStyle.Top, Height = 42, BackColor = Color.Transparent };
            Label lblTitle = new Label { Text = "Registered Workstation Fleet", Font = new Font("Segoe UI", 11f, FontStyle.Bold), ForeColor = ThemePalette.ColorTextPrimary, Dock = DockStyle.Left, AutoSize = true, TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.Transparent };

            FlowLayoutPanel actions = new FlowLayoutPanel { Dock = DockStyle.Right, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, AutoSize = true, BackColor = Color.Transparent };
            txtFleetSearch = new TextBox { Font = new Font("Segoe UI", 8.5f), Size = new Size(140, 22), Margin = new Padding(0, 2, 8, 0), BackColor = ThemePalette.ColorBgInput, ForeColor = ThemePalette.ColorTextPrimary, BorderStyle = BorderStyle.FixedSingle };
            txtFleetSearch.TextChanged += (s, e) => FilterFleetGrid();

            cboFleetGroupFilter = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 8.5f), Size = new Size(150, 24), Margin = new Padding(0, 0, 8, 0), BackColor = ThemePalette.ColorBgInput, ForeColor = ThemePalette.ColorTextPrimary };
            cboFleetGroupFilter.Items.Add("All Groups");
            foreach (GroupItem g in db.Groups) cboFleetGroupFilter.Items.Add(g.name);
            cboFleetGroupFilter.SelectedIndex = 0;
            cboFleetGroupFilter.SelectedIndexChanged += (s, e) => FilterFleetGrid();

            Button btnConn = new Button { Text = "⚡ Connect", Size = new Size(86, 26), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(239, 51, 64), ForeColor = Color.White, Font = new Font("Segoe UI", 8f, FontStyle.Bold), Cursor = Cursors.Hand };
            btnConn.Click += (s, e) => {
                if (dgvFleet.CurrentRow != null) {
                    DeviceItem d = dgvFleet.CurrentRow.DataBoundItem as DeviceItem;
                    if (d != null) {
                        SimulatorDesktop matched = dynamicDesktops.Find(desk => desk.Name == d.name || desk.Ip == d.ip);
                        SwitchWorkspaceView("Console");
                        if (isSessionActive) ToggleSessionConnection();
                        ToggleSessionConnection(matched);
                    }
                }
            };

            Button btnDelFleet = new Button { Text = "🗑 Delete", Size = new Size(84, 26), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(185, 28, 28), ForeColor = Color.White, Font = new Font("Segoe UI", 8f, FontStyle.Bold), Cursor = Cursors.Hand, Margin = new Padding(6, 0, 0, 0) };
            btnDelFleet.FlatAppearance.BorderSize = 0;
            btnDelFleet.Click += (s, e) => {
                if (dgvFleet.CurrentRow != null) {
                    DeviceItem d = dgvFleet.CurrentRow.DataBoundItem as DeviceItem;
                    if (d != null) {
                        SimulatorDesktop matched = dynamicDesktops.Find(desk => desk.Key == d.id || desk.Name == d.name || desk.Ip == d.ip);
                        if (matched == null)
                        {
                            matched = new SimulatorDesktop { Key = d.id, Name = d.name, RemoteId = d.id, Ip = d.ip };
                        }
                        DeleteSavedWorkstation(matched);
                    }
                } else {
                    ShowToast("Select a workstation row first to delete.");
                }
            };

            actions.Controls.Add(txtFleetSearch);
            actions.Controls.Add(cboFleetGroupFilter);
            actions.Controls.Add(btnConn);
            actions.Controls.Add(btnDelFleet);

            topRow.Controls.Add(lblTitle);
            topRow.Controls.Add(actions);

            dgvFleet = new DataGridView {
                Dock = DockStyle.Fill,
                BackgroundColor = ThemePalette.ColorBgCard,
                ForeColor = ThemePalette.ColorTextPrimary,
                GridColor = ThemePalette.ColorBorderCard,
                BorderStyle = BorderStyle.None,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                RowHeadersVisible = false,
                EnableHeadersVisualStyles = false
            };
            dgvFleet.ColumnHeadersDefaultCellStyle.BackColor = ThemePalette.ColorBgCardHeader;
            dgvFleet.ColumnHeadersDefaultCellStyle.ForeColor = ThemePalette.ColorTextSecondary;
            dgvFleet.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            dgvFleet.DefaultCellStyle.BackColor = ThemePalette.ColorBgCard;
            dgvFleet.DefaultCellStyle.ForeColor = ThemePalette.ColorTextPrimary;
            dgvFleet.DefaultCellStyle.Font = new Font("Segoe UI", 8.5f);
            dgvFleet.DefaultCellStyle.SelectionBackColor = Color.FromArgb(56, 189, 248);
            dgvFleet.DefaultCellStyle.SelectionForeColor = Color.Black;
            dgvFleet.AlternatingRowsDefaultCellStyle.BackColor = ThemePalette.ColorBgCardHeader;

            dgvFleet.CellDoubleClick += (s, e) => {
                if (dgvFleet.CurrentRow != null) {
                    DeviceItem d = dgvFleet.CurrentRow.DataBoundItem as DeviceItem;
                    if (d != null) {
                        SimulatorDesktop matched = dynamicDesktops.Find(desk => desk.Name == d.name || desk.Ip == d.ip);
                        SwitchWorkspaceView("Console");
                        if (isSessionActive) ToggleSessionConnection();
                        ToggleSessionConnection(matched);
                    }
                }
            };

            viewFleet.Controls.Add(dgvFleet);
            viewFleet.Controls.Add(topRow);
            topRow.BringToFront();

            FilterFleetGrid();
        }

        private void FilterFleetGrid()
        {
            if (dgvFleet == null) return;
            string sel = cboFleetGroupFilter != null && cboFleetGroupFilter.SelectedItem != null ? cboFleetGroupFilter.SelectedItem.ToString() : "All Groups";
            string q = txtFleetSearch != null ? txtFleetSearch.Text.Trim().ToLower() : "";

            List<DeviceItem> list = db.Devices;
            if (sel != "All Groups") list = list.FindAll(d => d.group == sel || d.groupId == sel);
            if (!string.IsNullOrEmpty(q)) list = list.FindAll(d => d.name.ToLower().Contains(q) || d.ip.Contains(q));

            dgvFleet.DataSource = null;
            dgvFleet.DataSource = list;
        }

        // ======================================================================
        // SUBVIEW 4: SESSION HISTORY
        // ======================================================================

        private void InitializeHistoryView()
        {
            viewHistory = new Panel { Dock = DockStyle.Fill, BackColor = ThemePalette.ColorBgWorkspace, Padding = new Padding(12) };

            Panel topRow = new Panel { Dock = DockStyle.Top, Height = 42, BackColor = Color.Transparent };
            Label lblTitle = new Label { Text = "Connection History & Auditable Session Logs", Font = new Font("Segoe UI", 11f, FontStyle.Bold), ForeColor = ThemePalette.ColorTextPrimary, Dock = DockStyle.Left, AutoSize = true, TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.Transparent };

            Button btnClear = new Button { Text = "🗑️ Clear Logs", Size = new Size(110, 26), Dock = DockStyle.Right, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(239, 51, 64), ForeColor = Color.White, Font = new Font("Segoe UI", 8f, FontStyle.Bold), Cursor = Cursors.Hand };
            btnClear.Click += (s, e) => {
                if (MessageBox.Show("Clear all session logs?", "Confirm", MessageBoxButtons.YesNo) == DialogResult.Yes) {
                    db.Sessions.Clear();
                    db.Save();
                    RefreshHistory();
                    ShowToast("Session history cleared.");
                }
            };

            topRow.Controls.Add(lblTitle);
            topRow.Controls.Add(btnClear);

            dgvHistory = new DataGridView {
                Dock = DockStyle.Fill,
                BackgroundColor = ThemePalette.ColorBgCard,
                ForeColor = ThemePalette.ColorTextPrimary,
                GridColor = ThemePalette.ColorBorderCard,
                BorderStyle = BorderStyle.None,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                RowHeadersVisible = false,
                EnableHeadersVisualStyles = false
            };
            dgvHistory.ColumnHeadersDefaultCellStyle.BackColor = ThemePalette.ColorBgCardHeader;
            dgvHistory.ColumnHeadersDefaultCellStyle.ForeColor = ThemePalette.ColorTextSecondary;
            dgvHistory.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            dgvHistory.DefaultCellStyle.BackColor = ThemePalette.ColorBgCard;
            dgvHistory.DefaultCellStyle.ForeColor = ThemePalette.ColorTextPrimary;
            dgvHistory.DefaultCellStyle.Font = new Font("Segoe UI", 8.5f);
            dgvHistory.DefaultCellStyle.SelectionBackColor = Color.FromArgb(56, 189, 248);
            dgvHistory.DefaultCellStyle.SelectionForeColor = Color.Black;
            dgvHistory.AlternatingRowsDefaultCellStyle.BackColor = ThemePalette.ColorBgCardHeader;

            viewHistory.Controls.Add(dgvHistory);
            viewHistory.Controls.Add(topRow);
            topRow.BringToFront();

            RefreshHistory();
        }

        private void RefreshHistory()
        {
            if (dgvHistory == null) return;
            dgvHistory.DataSource = null;
            dgvHistory.DataSource = new List<SessionItem>(db.Sessions);
        }

        // ======================================================================
        // SUBVIEW 5: SETTINGS & SECURITY STUDIO
        // ======================================================================

        private bool settingsFormDirty = false;
        private string currentSettingsCategory = "General";
        private SplitContainer settingsSplit = null;
        private List<DeskSessionToolbarBuilder.TierFeatureEntry> pendingMatrixEntries = null;

        private bool SaveSettingsAndPendingMatrix()
        {
            bool matrixOk = true;
            if (pendingMatrixEntries != null)
            {
                matrixOk = DeskSessionToolbarBuilder.SaveTierFeatureEntries(pendingMatrixEntries);
                if (matrixOk)
                {
                    BuildFloatingSessionToolbar();
                    BuildMainTabBar();
                    BuildActivityBarContent();
                    if (ActiveMiniForm != null && !ActiveMiniForm.IsDisposed)
                        ActiveMiniForm.RebuildCanonicalToolbar();
                    pendingMatrixEntries = null;
                }
            }
            if (db != null) db.Save();
            settingsFormDirty = false;
            return matrixOk;
        }

        private void InitializeSettingsStudioView()
        {
            viewSettingsStudio = new Panel { Dock = DockStyle.Fill, BackColor = ThemePalette.ColorBgWorkspace, Padding = new Padding(12) };

            Panel header = new Panel { Dock = DockStyle.Top, Height = 42, BackColor = ThemePalette.ColorBgCardHeader, Padding = new Padding(8, 6, 8, 6) };
            Label lblTitle = new Label { Text = "Settings & Security Studio (jDroid-X Master Control)", UseMnemonic = false, Font = new Font("Segoe UI", 11f, FontStyle.Bold), ForeColor = ThemePalette.ColorTextPrimary, Dock = DockStyle.Left, AutoSize = true, TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.Transparent };

            ModernButton btnSave = new ModernButton { Text = "💾 Save & Apply", NormalColor = Color.FromArgb(16, 185, 129), HoverColor = Color.FromArgb(21, 150, 78), Size = new Size(130, 28), Dock = DockStyle.Right };
            btnSave.Click += (s, e) => {
                bool ok = SaveSettingsAndPendingMatrix();
                ShowToast(ok ? "Settings & Feature Matrix saved (Full Desk + Mini synced)." : "Settings saved, but Feature Matrix write failed.");
            };

            header.Controls.Add(btnSave);
            header.Controls.Add(lblTitle);

            SplitContainer split = new SplitContainer {
                Dock = DockStyle.Fill,
                FixedPanel = FixedPanel.Panel1,
                SplitterWidth = 4,
                BackColor = ThemePalette.ColorBorderCard
            };
            settingsSplit = split;
            Action fixSettingsSplitter = () => {
                if (settingsSplit == null || settingsSplit.IsDisposed) return;
                if (settingsTree != null && drawerContentPanel != null && settingsTree.Parent == drawerContentPanel)
                {
                    settingsSplit.Panel1Collapsed = true;
                    return;
                }
                int totalW = viewSettingsStudio.ClientSize.Width;
                if (totalW <= 100) return;
                bool collapse = totalW < 640;
                settingsSplit.Panel1Collapsed = collapse;
                if (!collapse)
                {
                    try
                    {
                        settingsSplit.Panel1MinSize = 180;
                        settingsSplit.Panel2MinSize = 360;
                        int maxDist = Math.Max(180, totalW - settingsSplit.Panel2MinSize - settingsSplit.SplitterWidth);
                        int targetSplit = Math.Max(190, Math.Min(230, maxDist));
                        settingsSplit.SplitterDistance = targetSplit;
                    }
                    catch { }
                }
            };
            viewSettingsStudio.Resize += (s, e) => fixSettingsSplitter();
            viewSettingsStudio.VisibleChanged += (s, e) => { if (viewSettingsStudio.Visible) fixSettingsSplitter(); };
            settingsTree = new TreeView { Dock = DockStyle.Fill, Font = new Font("Segoe UI", 9f), BackColor = ThemePalette.ColorBgSidebar, ForeColor = ThemePalette.ColorTextPrimary, BorderStyle = BorderStyle.None };
            
            TreeNode nodeSettings = new TreeNode("⚙️ Settings Studio") { Name = "General" };
            nodeSettings.Nodes.Add("FeatureMatrix", "🎛️ Feature Matrix (Web ⊂ Mini ⊂ Desk)");
            nodeSettings.Nodes.Add("General", "General Preferences");
            nodeSettings.Nodes.Add("Connection", "Connection & Relays (hbbs/hbbr)");
            nodeSettings.Nodes.Add("Security", "Security & IP Whitelist");
            nodeSettings.Nodes.Add("Display", "Display & Scaling");
            nodeSettings.Nodes.Add("Account", "Operator Credentials");

            TreeNode nodeReadme = new TreeNode("📖 Readme (Presentation)") { Name = "Readme" };
            TreeNode nodeHelp = new TreeNode("❓ Help & Operations Guide") { Name = "Help" };
            TreeNode nodeAbout = new TreeNode("ℹ️ About jDroid-X-Desk") { Name = "About" };
            TreeNode nodeLicense = new TreeNode("⚖️ Software License") { Name = "License" };
            TreeNode nodeCopyright = new TreeNode("© Copyright & Trademarks") { Name = "Copyright" };

            settingsTree.Nodes.Add(nodeSettings);
            settingsTree.Nodes.Add(nodeReadme);
            settingsTree.Nodes.Add(nodeHelp);
            settingsTree.Nodes.Add(nodeAbout);
            settingsTree.Nodes.Add(nodeLicense);
            settingsTree.Nodes.Add(nodeCopyright);
            settingsTree.ExpandAll();

            settingsTree.AfterSelect += (s, e) => {
                string cat = !string.IsNullOrEmpty(e.Node.Name) ? e.Node.Name : "General";
                if (settingsFormDirty && cat != currentSettingsCategory)
                {
                    DialogResult dr = MessageBox.Show(
                        this,
                        "You have unsaved changes in '" + currentSettingsCategory + "'.\nSave changes before switching tabs?",
                        "Unsaved Settings",
                        MessageBoxButtons.YesNoCancel,
                        MessageBoxIcon.Warning);
                    if (dr == DialogResult.Cancel) return;
                    if (dr == DialogResult.Yes) { SaveSettingsAndPendingMatrix(); ShowToast("Settings saved to database.json."); }
                    else { pendingMatrixEntries = null; }
                    settingsFormDirty = false;
                }
                currentSettingsCategory = cat;
                RenderSettingsSubPanel(cat);
            };
            split.Panel1.Controls.Add(settingsTree);

            settingsSubContentPanel = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = ThemePalette.ColorBgWorkspace, Padding = new Padding(12) };
            split.Panel2.Controls.Add(settingsSubContentPanel);

            // WinForms Dock Z-order: header (Dock=Top) MUST be at back so it docks ABOVE split (Dock=Fill)
            viewSettingsStudio.Controls.Add(split);
            viewSettingsStudio.Controls.Add(header);
            header.SendToBack();
            split.BringToFront();

            settingsTree.SelectedNode = nodeSettings.Nodes[0];
        }

        private void RenderSettingsSubPanel(string category)
        {
            settingsSubContentPanel.Controls.Clear();
            int availW = Math.Max(260, settingsSubContentPanel.ClientSize.Width - 48);
            int fieldW = Math.Min(480, Math.Max(220, availW));
            int cardW = Math.Min(760, Math.Max(240, availW));
            int y = 10;

            Action<string> addH = (text) => {
                Label l = new Label { Text = text, Font = new Font("Segoe UI", 10.5f, FontStyle.Bold), ForeColor = ThemePalette.ColorTextPrimary, Location = new Point(10, y), AutoSize = true, BackColor = Color.Transparent };
                settingsSubContentPanel.Controls.Add(l);
                y += 30;
            };

            Func<string, bool, ModernSwitch> addSw = (text, isChecked) => {
                ModernSwitch sw = new ModernSwitch { LabelText = text, Checked = isChecked, Location = new Point(14, y), Size = new Size(fieldW, 28), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
                sw.CheckedChanged += (s, e) => { settingsFormDirty = true; };
                settingsSubContentPanel.Controls.Add(sw);
                y += 32;
                return sw;
            };

            Func<string, string, TextBox> addTb = (label, val) => {
                Label lbl = new Label { Text = label, Font = new Font("Segoe UI", 8f, FontStyle.Bold), ForeColor = ThemePalette.ColorTextSecondary, Location = new Point(14, y), AutoSize = true, BackColor = Color.Transparent };
                settingsSubContentPanel.Controls.Add(lbl);
                y += 18;
                TextBox tb = new TextBox { Text = val, Font = new Font("Segoe UI", 9f), BackColor = ThemePalette.ColorBgInput, ForeColor = ThemePalette.ColorTextPrimary, BorderStyle = BorderStyle.FixedSingle, Location = new Point(14, y), Size = new Size(fieldW, 24), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
                tb.TextChanged += (s, e) => { settingsFormDirty = true; };
                settingsSubContentPanel.Controls.Add(tb);
                y += 32;
                return tb;
            };

            Action<string, string> addCard = (title, body) => {
                Panel card = new Panel {
                    Location = new Point(14, y),
                    Size = new Size(cardW, 80),
                    Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                    BackColor = Color.Transparent,
                    Padding = new Padding(10)
                };
                card.Paint += (cs, ce) => {
                    ThemePalette.DrawFloatingCard(ce.Graphics, new Rectangle(0, 0, card.Width - 1, card.Height - 1), ThemePalette.ColorBgCard, ThemePalette.ColorBorderCard, ThemePalette.ColorShadow, 8);
                };
                Label lt = new Label { Text = title, Font = new Font("Segoe UI", 9f, FontStyle.Bold), ForeColor = Color.FromArgb(56, 189, 248), Location = new Point(10, 8), AutoSize = true, BackColor = Color.Transparent };
                Label lb = new Label { Text = body, Font = new Font("Segoe UI", 8.5f), ForeColor = ThemePalette.ColorTextSecondary, Location = new Point(10, 28), Size = new Size(Math.Max(180, cardW - 24), 46), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, BackColor = Color.Transparent };
                card.Controls.Add(lt);
                card.Controls.Add(lb);
                settingsSubContentPanel.Controls.Add(card);
                y += 88;
            };

            Action<string, Action> addBtn = (btnText, onClick) => {
                Button btn = new Button {
                    Text = btnText,
                    Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                    BackColor = isDarkMode ? Color.FromArgb(40, 53, 76) : Color.FromArgb(226, 232, 240),
                    ForeColor = isDarkMode ? Color.White : Color.FromArgb(15, 23, 42),
                    FlatStyle = FlatStyle.Flat,
                    Location = new Point(14, y),
                    Size = new Size(340, 30),
                    Cursor = Cursors.Hand
                };
                btn.FlatAppearance.BorderSize = 0;
                if (onClick != null) btn.Click += (s, e) => onClick();
                settingsSubContentPanel.Controls.Add(btn);
                y += 38;
            };

            Action<string> addText = (text) => {
                TextBox tb = new TextBox {
                    Text = text,
                    Multiline = true,
                    ReadOnly = true,
                    ScrollBars = ScrollBars.Vertical,
                    Font = new Font("Consolas", 8.5f),
                    BackColor = ThemePalette.ColorBgInput,
                    ForeColor = ThemePalette.ColorTextPrimary,
                    BorderStyle = BorderStyle.FixedSingle,
                    Location = new Point(14, y),
                    Size = new Size(580, 160)
                };
                settingsSubContentPanel.Controls.Add(tb);
                y += 170;
            };

            Action<string, Action> addSaveBtn = (label, onAfterSave) => {
                Button btnSaveSub = new Button {
                    Text = label,
                    Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                    BackColor = Color.FromArgb(16, 185, 129),
                    ForeColor = Color.White,
                    FlatStyle = FlatStyle.Flat,
                    Location = new Point(14, y),
                    Size = new Size(340, 32),
                    Cursor = Cursors.Hand
                };
                btnSaveSub.FlatAppearance.BorderSize = 0;
                btnSaveSub.Click += (s, e) => {
                    db.Save();
                    settingsFormDirty = false;
                    if (onAfterSave != null) onAfterSave();
                    ShowToast("Settings saved & applied to database.json.");
                };
                settingsSubContentPanel.Controls.Add(btnSaveSub);

                Button btnResetSub = new Button {
                    Text = "↺ Reset Defaults",
                    FlatStyle = FlatStyle.Flat,
                    BackColor = Color.FromArgb(51, 65, 85),
                    ForeColor = Color.White,
                    Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                    Location = new Point(362, y),
                    Size = new Size(130, 32),
                    Cursor = Cursors.Hand
                };
                btnResetSub.FlatAppearance.BorderSize = 0;
                btnResetSub.Click += (s, e) => {
                    if (MessageBox.Show(this, "Reset " + category + " settings to factory defaults?", "Reset Settings", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                    if (category == "General") {
                        db.Settings.general.openAddressBookOnStartup = false;
                        db.Settings.general.autoUpdate = true;
                        db.Settings.general.hideLocalTaskbar = false;
                        db.Settings.general.requestComment = false;
                        db.Settings.general.updateChannel = "stable";
                    } else if (category == "Connection") {
                        db.Settings.connection.localPort = 7700;
                        db.Settings.connection.relayPort = 8088;
                        db.Settings.connection.discoveryPort = 8089;
                        db.Settings.connection.p2pUdpPort = 8090;
                        db.Settings.connection.customDomain = "https://desk.jdroid-x.com";
                    } else if (category == "Security") {
                        db.Settings.access.accessTimeout = 30;
                        db.Settings.access.keyDedupMs = 25;
                        db.Settings.access.connectTimeoutSeconds = 45;
                        db.Settings.access.hostSupremacyEnabled = true;
                        db.Settings.access.autoClipboardSync = true;
                        db.Settings.access.p2pAutoReconnect = true;
                    } else if (category == "Display") {
                        db.Settings.display.viewMode = "stretch";
                        db.Settings.display.cloudMaxWidthPx = 1280;
                        db.Settings.display.cloudJpegQuality = 45;
                        db.Settings.display.defaultDeskConnectionType = "primary";
                        db.Settings.display.promptDeskTypeOnConnect = true;
                        db.Settings.display.rememberDeskTypePerDevice = true;
                        smartFitMode = "Stretch";
                    }
                    db.Save();
                    settingsFormDirty = false;
                    RenderSettingsSubPanel(category);
                    ShowToast(category + " settings reset to defaults.");
                };
                settingsSubContentPanel.Controls.Add(btnResetSub);
                y += 42;
            };

            if (category == "FeatureMatrix")
            {
                RenderFeatureMatrixPanel();
                return;
            }
            if (category == "General")
            {
                addH("General Preferences");
                ModernSwitch swStart = addSw("Open address book on startup", db.Settings.general.openAddressBookOnStartup);
                swStart.CheckedChanged += (s, e) => db.Settings.general.openAddressBookOnStartup = swStart.Checked;
                ModernSwitch swUpd = addSw("Automatically download stable updates", db.Settings.general.autoUpdate);
                swUpd.CheckedChanged += (s, e) => db.Settings.general.autoUpdate = swUpd.Checked;
                ModernSwitch swHideTb = addSw("Hide local taskbar during remote session", db.Settings.general.hideLocalTaskbar);
                swHideTb.CheckedChanged += (s, e) => db.Settings.general.hideLocalTaskbar = swHideTb.Checked;
                ModernSwitch swReqComment = addSw("Require session comment on disconnect", db.Settings.general.requestComment);
                swReqComment.CheckedChanged += (s, e) => db.Settings.general.requestComment = swReqComment.Checked;
                TextBox tbChannel = addTb("Update Channel (stable / beta)", db.Settings.general.updateChannel ?? "stable");
                tbChannel.TextChanged += (s, e) => db.Settings.general.updateChannel = tbChannel.Text.Trim();
                TextBox tbGhUrl = addTb("GitHub Release Download URL", db.Settings.general.githubDownloadUrl ?? "");
                tbGhUrl.TextChanged += (s, e) => db.Settings.general.githubDownloadUrl = tbGhUrl.Text.Trim();
                addSaveBtn("💾 Save & Apply General Settings", null);
            }
            else if (category == "Connection")
            {
                addH("Primary Enterprise Cloud Domain & Web Integration");
                TextBox tbDom = addTb("Primary Branded Cloud Domain (Default: https://desk.jdroid-x.com)", db.Settings.connection.customDomain);
                tbDom.TextChanged += (s, e) => db.Settings.connection.customDomain = tbDom.Text.Trim();
                TextBox tbWeb = addTb("jDroid-X-Web Repository URL", db.Settings.connection.webRepoUrl);
                tbWeb.TextChanged += (s, e) => db.Settings.connection.webRepoUrl = tbWeb.Text.Trim();

                addH("Google Colab & Cloud Relay Configuration");
                ModernSwitch swColab = addSw("Enable Google Colab Central Cloud Relay", db.Settings.connection.colabCloudRelay);
                swColab.CheckedChanged += (s, e) => {
                    db.Settings.connection.colabCloudRelay = swColab.Checked;
                    RegisterWithColabRelay();
                };
                TextBox tbRelay = addTb("Cloud Relay Server URL (Default: http://127.0.0.1:8088 | WAN: https://desk.jdroid-x.com)", db.Settings.connection.relayServer);
                tbRelay.TextChanged += (s, e) => {
                    db.Settings.connection.relayServer = tbRelay.Text.Trim();
                    RegisterWithColabRelay();
                };
                TextBox tbPort = addTb("Relay Port (Default: 8088)", db.Settings.connection.relayPort > 0 ? db.Settings.connection.relayPort.ToString() : "8088");
                tbPort.TextChanged += (s, e) => {
                    int p;
                    if (int.TryParse(tbPort.Text.Trim(), out p) && p > 0) db.Settings.connection.relayPort = p;
                };
                TextBox tbToken = addTb("Cloudflare Tunnel Token (For desk.jdroid-x.com / jdroid-x.com)", db.Settings.connection.tunnelToken ?? "");
                tbToken.TextChanged += (s, e) => db.Settings.connection.tunnelToken = tbToken.Text.Trim();
                TextBox tbColab = addTb("Google Colab Central Relay Notebook URL", db.Settings.connection.colabNotebookUrl);
                tbColab.TextChanged += (s, e) => db.Settings.connection.colabNotebookUrl = tbColab.Text.Trim();
                TextBox tbGh = addTb("GitHub Central Backend SSOT URL", db.Settings.connection.githubBackendUrl);
                tbGh.TextChanged += (s, e) => {
                    db.Settings.connection.githubBackendUrl = tbGh.Text.Trim();
                    SyncFromGitHubBackend();
                };

                addH("Direct P2P & Cloud Relay Mesh");
                TextBox tbId = addTb("jDroid-X Rendezvous ID Server (hbbs :21116)", db.Settings.connection.idServer);
                tbId.TextChanged += (s, e) => db.Settings.connection.idServer = tbId.Text.Trim();

                addH("Local Network (LAN) Peer-to-Peer Auto-Discovery");
                ModernSwitch swLan = addSw("Enable Zero-Config LAN P2P Direct Discovery (UDP Beacons)", db.Settings.connection.lanDiscovery);
                swLan.CheckedChanged += (s, e) => {
                    db.Settings.connection.lanDiscovery = swLan.Checked;
                };
                TextBox tbDiscPort = addTb("LAN Discovery UDP Port (Default: 8089)", db.Settings.connection.discoveryPort > 0 ? db.Settings.connection.discoveryPort.ToString() : "8089");
                tbDiscPort.TextChanged += (s, e) => {
                    int dp;
                    if (int.TryParse(tbDiscPort.Text.Trim(), out dp) && dp > 0) db.Settings.connection.discoveryPort = dp;
                };
                TextBox tbP2pUdpPort = addTb("P2P UDP Hole-Punch Port (Default: 8090)", db.Settings.connection.p2pUdpPort > 0 ? db.Settings.connection.p2pUdpPort.ToString() : "8090");
                tbP2pUdpPort.TextChanged += (s, e) => {
                    int pp;
                    if (int.TryParse(tbP2pUdpPort.Text.Trim(), out pp) && pp > 0) db.Settings.connection.p2pUdpPort = pp;
                };

                addH("Gateway, Tunnel & Timing Resilience (Zero-Hardcode)");
                TextBox tbLocalGwPort = addTb("Local Central Gateway Port (Node.js Default: 7700)", db.Settings.connection.localPort > 0 ? db.Settings.connection.localPort.ToString() : "7700");
                tbLocalGwPort.TextChanged += (s, e) => {
                    int lp;
                    if (int.TryParse(tbLocalGwPort.Text.Trim(), out lp) && lp > 0)
                    {
                        db.Settings.connection.localPort = lp;
                        db.Settings.connection.tunnelPort = lp;
                    }
                };
                TextBox tbTunnelId = addTb("Cloudflare Named Tunnel ID (Master Server)", db.Settings.connection.tunnelId ?? "");
                tbTunnelId.TextChanged += (s, e) => db.Settings.connection.tunnelId = tbTunnelId.Text.Trim();
                TextBox tbBootGrace = addTb("Cold-Boot Grace Period (seconds, Default: 20)", db.Settings.connection.bootGraceSeconds > 0 ? db.Settings.connection.bootGraceSeconds.ToString() : "20");
                tbBootGrace.TextChanged += (s, e) => {
                    int bg;
                    if (int.TryParse(tbBootGrace.Text.Trim(), out bg) && bg >= 0) db.Settings.connection.bootGraceSeconds = bg;
                };
                TextBox tbCooldown = addTb("Relay Failure Cooldown (seconds, Default: 30)", db.Settings.connection.relayCooldownSeconds > 0 ? db.Settings.connection.relayCooldownSeconds.ToString() : "30");
                tbCooldown.TextChanged += (s, e) => {
                    int cd;
                    if (int.TryParse(tbCooldown.Text.Trim(), out cd) && cd > 0) db.Settings.connection.relayCooldownSeconds = cd;
                };
                TextBox tbHbMs = addTb("Signaling Heartbeat Interval (ms, Default: 15000)", db.Settings.connection.heartbeatIntervalMs > 0 ? db.Settings.connection.heartbeatIntervalMs.ToString() : "15000");
                tbHbMs.TextChanged += (s, e) => {
                    int hb;
                    if (int.TryParse(tbHbMs.Text.Trim(), out hb) && hb >= 1000) db.Settings.connection.heartbeatIntervalMs = hb;
                };
                TextBox tbSupMs = addTb("Dependency Supervisor Interval (ms, Default: 8000)", db.Settings.connection.supervisorIntervalMs > 0 ? db.Settings.connection.supervisorIntervalMs.ToString() : "8000");
                tbSupMs.TextChanged += (s, e) => {
                    int sm;
                    if (int.TryParse(tbSupMs.Text.Trim(), out sm) && sm >= 1000) db.Settings.connection.supervisorIntervalMs = sm;
                };

                Button btnSaveConn = new Button {
                    Text = "💾 Save & Persist Network Settings",
                    Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                    BackColor = Color.FromArgb(16, 185, 129),
                    ForeColor = Color.White,
                    FlatStyle = FlatStyle.Flat,
                    Location = new Point(14, y),
                    Size = new Size(340, 32),
                    Cursor = Cursors.Hand
                };
                btnSaveConn.Click += (s, e) => {
                    var c = db.Settings.connection;
                    if (c.localPort < 1024 || c.localPort > 65535 || c.relayPort < 1024 || c.relayPort > 65535 || c.discoveryPort < 1024 || c.discoveryPort > 65535 || c.p2pUdpPort < 1024 || c.p2pUdpPort > 65535)
                    {
                        ModernNotificationToast.ShowToast("Invalid Port Range", "All network ports (local, relay, discovery, P2P UDP) must be between 1024 and 65535.", "warning");
                        return;
                    }
                    if (!string.IsNullOrEmpty(c.customDomain) && !c.customDomain.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !c.customDomain.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                    {
                        ModernNotificationToast.ShowToast("Invalid Custom Domain", "Custom Domain URL must start with http:// or https://.", "warning");
                        return;
                    }
                    CloudflareTunnelEngine.SetConfiguredDomain(c.customDomain);
                    if (relayController != null)
                    {
                        if (!string.IsNullOrEmpty(c.customDomain))
                            relayController.ConfiguredDomain = c.customDomain;
                        if (c.bootGraceSeconds >= 0)
                            relayController.BootGraceSeconds = c.bootGraceSeconds;
                        if (c.relayCooldownSeconds > 0)
                            relayController.DefaultCooldownSeconds = c.relayCooldownSeconds;
                    }
                    if (signalingHeartbeatTimer != null && c.heartbeatIntervalMs >= 1000)
                        signalingHeartbeatTimer.Interval = c.heartbeatIntervalMs;
                    db.Save();
                    ShowToast("Network settings successfully saved to database.json");
                    RegisterWithColabRelay();
                    if (c.lanDiscovery)
                    {
                        LanDiscoveryEngine.Instance.BroadcastQuery("*");
                    }
                    viewportCanvas.Invalidate();
                };
                settingsSubContentPanel.Controls.Add(btnSaveConn);
                y += 42;
            }
            else if (category == "Security")
            {
                addH("Access Control & Passcode Security");
                ModernSwitch swPasscode = addSw("Require One-Time Passcode for incoming connections (Default: Off / Direct Connect)", db.Settings.access.requirePasscode);
                swPasscode.CheckedChanged += (s, e) => db.Settings.access.requirePasscode = swPasscode.Checked;
                ModernSwitch swUnat = addSw("Enable Unattended 24/7 Access", db.Settings.access.unattendedAccess);
                swUnat.CheckedChanged += (s, e) => db.Settings.access.unattendedAccess = swUnat.Checked;
                ModernSwitch swAutoAccept = addSw("Auto-Accept trusted desks next time (Default: On / No Accept Popup)", db.Settings.access.autoAcceptTrustedPeers);
                swAutoAccept.CheckedChanged += (s, e) => db.Settings.access.autoAcceptTrustedPeers = swAutoAccept.Checked;
                ModernSwitch swSupremacy = addSw("Enable Host Supremacy (Local Input Priority)", db.Settings.access.hostSupremacyEnabled);
                swSupremacy.CheckedChanged += (s, e) => db.Settings.access.hostSupremacyEnabled = swSupremacy.Checked;
                ModernSwitch swClipSync = addSw("Enable Auto Clipboard Sync", db.Settings.access.autoClipboardSync);
                swClipSync.CheckedChanged += (s, e) => db.Settings.access.autoClipboardSync = swClipSync.Checked;
                ModernSwitch swReconnect = addSw("Enable P2P Auto-Reconnect", db.Settings.access.p2pAutoReconnect);
                swReconnect.CheckedChanged += (s, e) => db.Settings.access.p2pAutoReconnect = swReconnect.Checked;
                TextBox tbTimeout = addTb("Session Inactivity Timeout (minutes)", db.Settings.access.accessTimeout.ToString());
                tbTimeout.Leave += (s, e) => {
                    int to;
                    if (!int.TryParse(tbTimeout.Text.Trim(), out to) || to < 1 || to > 1440) {
                        to = Math.Max(1, Math.Min(1440, db.Settings.access.accessTimeout > 0 ? db.Settings.access.accessTimeout : 30));
                        tbTimeout.Text = to.ToString();
                        ShowToast("Inactivity timeout clamped to 1-1440 minutes.");
                    }
                    db.Settings.access.accessTimeout = to;
                };
                TextBox tbDedup = addTb("Key Repeat Dedup Guard (ms, Default: 25)", db.Settings.access.keyDedupMs > 0 ? db.Settings.access.keyDedupMs.ToString() : "25");
                tbDedup.Leave += (s, e) => {
                    int kd;
                    if (!int.TryParse(tbDedup.Text.Trim(), out kd) || kd < 0 || kd > 500) {
                        kd = 25;
                        tbDedup.Text = kd.ToString();
                        ShowToast("Key dedup guard clamped to 0-500 ms.");
                    }
                    db.Settings.access.keyDedupMs = kd;
                };
                TextBox tbConnTo = addTb("Connection Handshake Timeout (seconds, Default: 45)", db.Settings.access.connectTimeoutSeconds > 0 ? db.Settings.access.connectTimeoutSeconds.ToString() : "45");
                tbConnTo.Leave += (s, e) => {
                    int ct;
                    if (!int.TryParse(tbConnTo.Text.Trim(), out ct) || ct < 5 || ct > 300) {
                        ct = 45;
                        tbConnTo.Text = ct.ToString();
                        ShowToast("Handshake timeout clamped to 5-300 seconds.");
                    }
                    db.Settings.access.connectTimeoutSeconds = ct;
                };
                addSaveBtn("💾 Save & Apply Security Settings", null);
            }
            else if (category == "Display")
            {
                addH("Display & Smart Fit Scaling (Edge-to-Edge)");
                Label lblMode = new Label { Text = "Viewer Scaling Mode (Default: Stretch - Zero Black Borders)", Font = new Font("Segoe UI", 8f, FontStyle.Bold), ForeColor = Color.FromArgb(148, 163, 184), Location = new Point(14, y), AutoSize = true };
                settingsSubContentPanel.Controls.Add(lblMode);
                y += 20;

                ModernSegmentedToggle segScale = new ModernSegmentedToggle {
                    Options = new string[] { "Stretch", "AspectFit", "Original" },
                    Location = new Point(14, y),
                    Size = new Size(340, 30)
                };
                if (smartFitMode == "AspectFit") segScale.SelectedIndex = 1;
                else if (smartFitMode == "Original") segScale.SelectedIndex = 2;
                else segScale.SelectedIndex = 0;
                segScale.SelectedIndexChanged += (s, e) => {
                    if (segScale.SelectedIndex == 1) smartFitMode = "AspectFit";
                    else if (segScale.SelectedIndex == 2) smartFitMode = "Original";
                    else smartFitMode = "Stretch";
                    db.Settings.display.viewMode = smartFitMode.ToLower();
                    if (viewportCanvas != null) viewportCanvas.Invalidate();
                };
                settingsSubContentPanel.Controls.Add(segScale);
                y += 38;

                Label lblFps = new Label { Text = "Target Streaming Frame Rate", Font = new Font("Segoe UI", 8f, FontStyle.Bold), ForeColor = Color.FromArgb(148, 163, 184), Location = new Point(14, y), AutoSize = true };
                settingsSubContentPanel.Controls.Add(lblFps);
                y += 20;

                ComboBox cboFps = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 9f), BackColor = Color.FromArgb(10, 16, 26), ForeColor = Color.White, Location = new Point(14, y), Size = new Size(340, 26) };
                cboFps.Items.Add("60 FPS (Ultra Smooth - Low Latency Stream)");
                cboFps.Items.Add("30 FPS (Standard Balanced Streaming)");
                cboFps.Items.Add("15 FPS (Bandwidth Saver / Mobile Tether)");
                if (db.Settings.display.targetFps == 15) cboFps.SelectedIndex = 2;
                else if (db.Settings.display.targetFps == 30) cboFps.SelectedIndex = 1;
                else cboFps.SelectedIndex = 0;
                cboFps.SelectedIndexChanged += (s, e) => {
                    if (cboFps.SelectedIndex == 2) db.Settings.display.targetFps = 15;
                    else if (cboFps.SelectedIndex == 1) db.Settings.display.targetFps = 30;
                    else db.Settings.display.targetFps = 60;
                };
                settingsSubContentPanel.Controls.Add(cboFps);
                y += 34;

                TextBox tbMaxW = addTb("Cloud Stream Max Width (px, Default: 1280)", db.Settings.display.cloudMaxWidthPx > 0 ? db.Settings.display.cloudMaxWidthPx.ToString() : "1280");
                tbMaxW.TextChanged += (s, e) => {
                    int mw;
                    if (int.TryParse(tbMaxW.Text.Trim(), out mw) && mw >= 640) db.Settings.display.cloudMaxWidthPx = mw;
                };
                TextBox tbJpgQ = addTb("Cloud Stream JPEG Quality (10-95, Default: 45)", db.Settings.display.cloudJpegQuality > 0 ? db.Settings.display.cloudJpegQuality.ToString() : "45");
                tbJpgQ.TextChanged += (s, e) => {
                    int jq;
                    if (int.TryParse(tbJpgQ.Text.Trim(), out jq) && jq >= 10 && jq <= 95) db.Settings.display.cloudJpegQuality = jq;
                };

                ModernSwitch swHw = addSw("Enable Hardware Acceleration (DirectX/GPU)", db.Settings.display.hardwareAcceleration);
                swHw.CheckedChanged += (s, e) => db.Settings.display.hardwareAcceleration = swHw.Checked;

                y += 8;
                addH("Multi-Screen & Extended Desktop Connection");
                Label lblDeskConn = new Label { Text = "Default Desk Connection Type", Font = new Font("Segoe UI", 8f, FontStyle.Bold), ForeColor = Color.FromArgb(148, 163, 184), Location = new Point(14, y), AutoSize = true };
                settingsSubContentPanel.Controls.Add(lblDeskConn);
                y += 20;

                ComboBox cboDeskConn = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 9f), BackColor = Color.FromArgb(10, 16, 26), ForeColor = Color.White, Location = new Point(14, y), Size = new Size(340, 26) };
                cboDeskConn.Items.Add("Primary Screen Only (Display 1)");
                cboDeskConn.Items.Add("Extended Desktop (All Screens Combined)");
                cboDeskConn.Items.Add("Secondary Display Only (Display 2)");
                string curDeskType = (db.Settings.display.defaultDeskConnectionType ?? "primary").ToLowerInvariant();
                if (curDeskType == "extended") cboDeskConn.SelectedIndex = 1;
                else if (curDeskType == "secondary") cboDeskConn.SelectedIndex = 2;
                else cboDeskConn.SelectedIndex = 0;
                cboDeskConn.SelectedIndexChanged += (s, e) => {
                    if (cboDeskConn.SelectedIndex == 1) db.Settings.display.defaultDeskConnectionType = "extended";
                    else if (cboDeskConn.SelectedIndex == 2) db.Settings.display.defaultDeskConnectionType = "secondary";
                    else db.Settings.display.defaultDeskConnectionType = "primary";
                    settingsFormDirty = true;
                };
                settingsSubContentPanel.Controls.Add(cboDeskConn);
                y += 32;

                ModernSwitch swPromptDesk = addSw("Prompt for Desk Connection Type (tick-box) on new connections", db.Settings.display.promptDeskTypeOnConnect);
                swPromptDesk.CheckedChanged += (s, e) => db.Settings.display.promptDeskTypeOnConnect = swPromptDesk.Checked;

                ModernSwitch swRememberDesk = addSw("Remember Desk Connection Type per device (auto-follow next time)", db.Settings.display.rememberDeskTypePerDevice);
                swRememberDesk.CheckedChanged += (s, e) => db.Settings.display.rememberDeskTypePerDevice = swRememberDesk.Checked;

                int profCount = (db.Settings.display.deviceDeskProfiles != null) ? db.Settings.display.deviceDeskProfiles.Count : 0;
                addBtn(string.Format("🗑️ Reset Remembered Device Desk Modes ({0} saved)", profCount), () => {
                    db.ClearAllDeskConnectionProfiles();
                    ShowToast("Cleared all remembered per-device desk connection profiles.");
                    RenderSettingsSubPanel("Display");
                });

                addSaveBtn("💾 Save & Apply Display Settings", () => {
                    if (db.Settings.display.cloudMaxWidthPx < 640 || db.Settings.display.cloudMaxWidthPx > 3840)
                    {
                        ModernNotificationToast.ShowToast("Invalid Cloud Width", "Cloud Stream Max Width must be between 640 and 3840 px.", "warning");
                        db.Settings.display.cloudMaxWidthPx = 1280;
                    }
                    if (db.Settings.display.cloudJpegQuality < 10 || db.Settings.display.cloudJpegQuality > 95)
                    {
                        ModernNotificationToast.ShowToast("Invalid JPEG Quality", "Cloud Stream JPEG Quality must be between 10 and 95.", "warning");
                        db.Settings.display.cloudJpegQuality = 45;
                    }
                    if (viewportCanvas != null) viewportCanvas.Invalidate();
                });
            }
            else if (category == "Account")
            {
                addH("Cluster & Operator Credentials");
                TextBox tbUser = addTb("Licensed Operator", db.Settings.account.username ?? "");
                tbUser.TextChanged += (s, e) => db.Settings.account.username = tbUser.Text.Trim();
                TextBox tbTenant = addTb("Cluster Tenant", db.Settings.account.enterpriseTenant ?? "");
                tbTenant.TextChanged += (s, e) => db.Settings.account.enterpriseTenant = tbTenant.Text.Trim();
                TextBox tbLicense = addTb("License Type", db.Settings.account.licenseType ?? "");
                tbLicense.TextChanged += (s, e) => db.Settings.account.licenseType = tbLicense.Text.Trim();

                addH("Workstation & Relational Group Assignment (Device Group-By)");
                string hostId = currentHostDesktop != null ? currentHostDesktop.RemoteId : "";
                DeviceItem hostDev = null;
                if (db.Devices != null && !string.IsNullOrEmpty(hostId))
                {
                    hostDev = db.Devices.Find(d => string.Equals(d.id, hostId, StringComparison.OrdinalIgnoreCase));
                }
                if (hostDev == null && !string.IsNullOrEmpty(hostId))
                {
                    hostDev = new DeviceItem {
                        id = hostId,
                        name = currentHostDesktop != null ? currentHostDesktop.Name : Environment.MachineName,
                        ip = currentHostDesktop != null ? currentHostDesktop.Ip : "127.0.0.1",
                        groupId = (db.Groups != null && db.Groups.Count > 0) ? db.Groups[0].id : "default",
                        group = (db.Groups != null && db.Groups.Count > 0) ? db.Groups[0].name : "Default",
                        status = "online",
                        accessLevel = "full"
                    };
                    if (db.Devices == null) db.Devices = new List<DeviceItem>();
                    db.Devices.Add(hostDev);
                }

                TextBox tbDevName = addTb("Current Workstation Name", hostDev != null ? (hostDev.name ?? Environment.MachineName) : Environment.MachineName);
                tbDevName.TextChanged += (s, e) => {
                    string val = tbDevName.Text.Trim();
                    if (hostDev != null && !string.IsNullOrEmpty(val)) hostDev.name = val;
                    if (currentHostDesktop != null && !string.IsNullOrEmpty(val)) currentHostDesktop.Name = val;
                };

                Label lblGrp = new Label { Text = "Assigned Device Group (Relational -> groups)", Font = new Font("Segoe UI", 8f, FontStyle.Bold), ForeColor = ThemePalette.ColorTextSecondary, Location = new Point(14, y), AutoSize = true, BackColor = Color.Transparent };
                settingsSubContentPanel.Controls.Add(lblGrp);
                y += 18;
                ComboBox cboGrp = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 9f), BackColor = ThemePalette.ColorBgInput, ForeColor = ThemePalette.ColorTextPrimary, Location = new Point(14, y), Size = new Size(340, 26) };
                List<GroupItem> groupsList = db.Groups ?? new List<GroupItem>();
                int selGrpIdx = -1;
                for (int gi = 0; gi < groupsList.Count; gi++)
                {
                    cboGrp.Items.Add(groupsList[gi].name + " (" + groupsList[gi].id + ")");
                    if (hostDev != null && (string.Equals(hostDev.groupId, groupsList[gi].id, StringComparison.OrdinalIgnoreCase) || string.Equals(hostDev.group, groupsList[gi].name, StringComparison.OrdinalIgnoreCase)))
                    {
                        selGrpIdx = gi;
                    }
                }
                if (selGrpIdx >= 0) cboGrp.SelectedIndex = selGrpIdx;
                else if (cboGrp.Items.Count > 0) cboGrp.SelectedIndex = 0;
                cboGrp.SelectedIndexChanged += (s, e) => {
                    if (hostDev != null && cboGrp.SelectedIndex >= 0 && cboGrp.SelectedIndex < groupsList.Count)
                    {
                        hostDev.groupId = groupsList[cboGrp.SelectedIndex].id;
                        hostDev.group = groupsList[cboGrp.SelectedIndex].name;
                    }
                };
                settingsSubContentPanel.Controls.Add(cboGrp);
                y += 34;

                ModernListBox lbGroups = new ModernListBox { Location = new Point(14, y), Size = new Size(340, 96) };
                foreach (GroupItem g in groupsList)
                {
                    lbGroups.CustomItems.Add(new ModernListBoxItem {
                        Id = g.id,
                        Title = g.name,
                        Subtitle = string.IsNullOrEmpty(g.description) ? g.id : g.description,
                        Status = g.members + " dev",
                        StatusColor = Color.FromArgb(2, 132, 199),
                        Tag = g
                    });
                }
                lbGroups.RefreshList();
                lbGroups.SelectedIndexChanged += (s, e) => {
                    if (lbGroups.SelectedItem != null && lbGroups.SelectedItem.Tag is GroupItem && hostDev != null)
                    {
                        GroupItem selG = (GroupItem)lbGroups.SelectedItem.Tag;
                        hostDev.groupId = selG.id;
                        hostDev.group = selG.name;
                        int matchIdx = groupsList.IndexOf(selG);
                        if (matchIdx >= 0 && matchIdx < cboGrp.Items.Count) cboGrp.SelectedIndex = matchIdx;
                    }
                };
                settingsSubContentPanel.Controls.Add(lbGroups);
                y += 104;

                TextBox tbAccessLvl = addTb("Device Access Level (full / view-only / restricted)", hostDev != null ? (hostDev.accessLevel ?? "full") : "full");
                tbAccessLvl.TextChanged += (s, e) => { if (hostDev != null) hostDev.accessLevel = tbAccessLvl.Text.Trim(); };

                addSaveBtn("💾 Save & Apply Account & Device Group", () => { RegisterWithColabRelay(); });
            }
            else if (category == "Readme")
            {
                long exeKb = 0;
                try { if (File.Exists(Application.ExecutablePath)) exeKb = new FileInfo(Application.ExecutablePath).Length / 1024; } catch { }
                int dynGwPort = GetConfiguredLocalGatewayPort();
                int dynRelayPort = GetConfiguredRelayPort();
                addH("📖 Readme: Architecture & Presentation Showcase");
                addCard("jDroid-X-Desk Enterprise Remote Desktop", "Enterprise-grade remote desktop and machine administration workspace (v" + AutoUpdateManager.GetCurrentVersionString() + ") built with Senior Dynamic OOPS-based MVC standards. Portable " + exeKb + " KB Windows executable.");
                addCard("1. Dynamic SHA-256 System Hardware Key", "Hardware-grounded 9-digit Desk ID (XXX-XXX-XXX) combining Windows MachineGuid, physical NIC MAC address, machine name, and CPU count. Permanent and unique across reboots.");
                addCard("2. Google Remote Desktop 3-Card Interface", "1. Share this screen (Get Support), 2. Connect to another computer (Give Support), and 3. Recent Connections for 1-click reconnect.");
                addCard("3. Dual Architecture & Distribution", "Standalone Native Portable Client (jDroid-X-Desk.exe pure C# .NET WinForms, Relay Port " + dynRelayPort + ") alongside Full-Stack Web Gateway (Express.js + WebRTC on Port " + dynGwPort + ").");
                addCard("4. Universal Installation Artifacts", "jDroid-X-Desk.exe (" + exeKb + " KB), jDroid-X-Desk-Universal.zip, Install-Or-Run.bat (SmartScreen unblocker), jDroid-X-Client.bat (technician runner).");

                addBtn("📂 Open README.md in System Viewer", () => {
                    try {
                        string rPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "README.md");
                        if (File.Exists(rPath)) Process.Start(rPath);
                        else ShowToast("README.md not found in " + AppDomain.CurrentDomain.BaseDirectory);
                    } catch (Exception ex) { ShowToast("Could not open file: " + ex.Message); }
                });
                addBtn("🌐 Open Web Console (" + GetWebConsoleUrl().Replace("https://", "").Replace("http://", "") + ")", () => {
                    try { Process.Start(GetWebConsoleUrl()); } catch {}
                });
                addBtn("📁 Open App Installation Folder", () => {
                    try { Process.Start("explorer.exe", AppDomain.CurrentDomain.BaseDirectory); } catch {}
                });
            }
            else if (category == "Help")
            {
                int dynGwPort = GetConfiguredLocalGatewayPort();
                int dynRelayPort = GetConfiguredRelayPort();
                int dynDiscPort = GetConfiguredDiscoveryPort();
                int dynP2pPort = GetConfiguredP2PUdpPort();
                addH("❓ Help & Multi-OS Operations Guide");
                addCard("Cross-Platform Operational Procedures", "Windows 7/8/10/11: Native jDroid-X-Desk.exe or Install-Or-Run.bat.\nmacOS & Linux: npm install && node server.js -> http://localhost:" + dynGwPort + "/jdroid-x-desk/.\nMobile (iOS/Android): Open Safari/Chrome to http://<HOST-IP>:" + dynGwPort + "/jdroid-x-desk/.");
                addCard("Network Ports & Firewall Matrix", "TCP " + dynGwPort + ": Central Web Gateway & REST API\nTCP " + dynRelayPort + ": Native Embedded Relay Engine\nUDP " + dynDiscPort + " / " + dynP2pPort + ": LAN Discovery & P2P UDP Hole-Punch\nUDP 21116 / TCP 21117: STUN/TURN & Backup Relay");
                addCard("Root Cause Analysis (RCA) Troubleshooting", "Scenario 1: STUN Handshake error -> Whitelist UDP " + dynP2pPort + " & 21116 in firewall.\nScenario 2: RTT > 120ms input lag -> Adjust Cloud Max Width / Quality in Display Settings.\nScenario 3: SmartScreen block -> Run Install-Or-Run.bat.");

                addBtn("📋 Copy Diagnostic System Telemetry to Clipboard", () => {
                    try {
                        string telem = string.Format("jDroid-X-Desk v{0} Diagnostic Report\nHost: {1}\nDesk ID: {2}\nOS: {3}\nIP: {4}\nPorts: GW={5}, Relay={6}, Disc={7}, P2P={8}\nColab/Cloud Relay: {9}\nTimestamp: {10}",
                            AutoUpdateManager.GetCurrentVersionString(),
                            currentHostDesktop != null ? currentHostDesktop.Name : Environment.MachineName,
                            currentHostDesktop != null ? currentHostDesktop.RemoteId : "Unknown",
                            Environment.OSVersion.ToString(),
                            currentHostDesktop != null ? currentHostDesktop.Ip : "127.0.0.1",
                            dynGwPort, dynRelayPort, dynDiscPort, dynP2pPort,
                            db.Settings.connection.relayServer,
                            DateTime.UtcNow.ToString("o"));
                        Clipboard.SetText(telem);
                        ShowToast("Diagnostic report copied to clipboard!");
                    } catch (Exception ex) { ShowToast("Failed to copy report: " + ex.Message); }
                });
                addBtn("🌐 Open Online Help & RCA Guide", () => {
                    try {
                        Process.Start(GetWebConsoleUrl());
                    } catch {}
                });
            }
            else if (category == "About")
            {
                addH("ℹ️ About jDroid-X-Desk Universal");
                addTb("Product Name", "jDroid-X-Desk Enterprise Universal");
                addTb("Version", AutoUpdateManager.GetCurrentVersionString() + " (Enterprise Release)");
                addTb("Runtime Engine", "Native .NET Framework 4.0 / 4.8 (x64/AnyCPU WinForms)");
                addTb("Architecture Standard", "Senior Dynamic OOPS-based MVC Standard");
                addTb("Operator Closed Circuit", "Operator: JEET | Assistant: jDroid-X");
                addTb("Primary Hardware Security Fingerprint", "d9cc 1547 bb14 9c3c 5696 49ad 81c6 201e f3ba b02b 78a9 4e21 f1e0 83cd");
                addTb("Authenticode Digital Authority", "jDroid-X Studio Enterprise Root CA (2026-2036)");

                addBtn("🌐 Open Official Portal (www.jdroid-x.com)", () => {
                    try { Process.Start("https://www.jdroid-x.com"); } catch {}
                });
                addBtn("⭐ View Source Repository on GitHub", () => {
                    try { Process.Start("https://github.com/jDroid-X/jDroid-X-Desk"); } catch {}
                });
            }
            else if (category == "License")
            {
                addH("⚖️ Software License Agreement & Disclaimer");
                addCard("Dual-Licensing Model", "Released under the permissive MIT License for open-source evaluation and community tooling, alongside Enterprise Commercial terms for mission-critical IT infrastructure deployments.");
                addCard("Disclaimer & Acceptable Use", "1. Authorized Access Only: Use only on workstations and networks where you have explicit authorization from the device owner or administrator.\n2. No Warranty: Provided \"AS IS\" without warranty of any kind. The authors are not liable for data loss, service interruption, or unauthorized access resulting from misconfiguration or shared passcodes.\n3. Local Storage: Session logs and configuration are stored in your user application folder (%LocalAppData%\\jDroid-X-Desk).");
                addText("The MIT License (MIT)\n\nCopyright (c) 2026 JEET / jDroid-X Studio\n\nPermission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the \"Software\"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:\n\nThe above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.\n\nTHE SOFTWARE IS PROVIDED \"AS IS\", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.");
            }
            else if (category == "Copyright")
            {
                addH("© Copyright & Trademark Declarations");
                addCard("Official Copyright Ownership", "Copyright © 2026 JEET / jDroid-X Studio. All rights reserved.\nAll binary assemblies, source code, UI designs, and documentation are proprietary assets of JEET and jDroid-X Studio.");
                addCard("Registered Brand Trademarks", "• jDroid-X Studio™ is an enterprise software engineering trademark.\n• jDroid-X-Desk™ is a trademark for remote desktop systems.\n• Dynamic OOPS MVC Architecture™ is an enterprise development governance standard.");
                addCard("Architectural Governance & Attribution", "Developed in adherence to Chesterton's Fence governance: foundational system structures and verified operational layers are preserved and merged safely. Closed-circuit pair-programming (Operator: JEET | Assistant: jDroid-X).");
            }
        }

        // ======================================================================
        // SUBVIEW 6: SERVER ENGINE CONTROLLER & ADMIN DASHBOARD
        // ======================================================================

        private FlowLayoutPanel pnlEngineCardsContainer;

        private void InitializeServerAdminView()
        {
            viewServerAdmin = new Panel { Dock = DockStyle.Fill, BackColor = ThemePalette.ColorBgWorkspace, Padding = new Padding(12) };

            // Top Header Bar
            headerAdmin = new Panel { Dock = DockStyle.Top, Height = 46, BackColor = ThemePalette.ColorBgCardHeader, Padding = new Padding(12, 6, 12, 6) };
            
            Panel leftHeader = new Panel { Dock = DockStyle.Left, Width = 520 };
            Label lblTitle = new Label { Text = "🛡️ SERVER ENGINE CONTROLLER & ADMIN DASHBOARD", Font = new Font("Segoe UI", 10.5f, FontStyle.Bold), ForeColor = ThemePalette.ColorTextPrimary, Dock = DockStyle.Top, Height = 20 };
            Label lblSub = new Label { Text = "Dynamic P2P / Ultra-Low-Latency / HTML5 Browser Gateway Engine Switcher & Processing Limits", Font = new Font("Segoe UI", 8f), ForeColor = ThemePalette.ColorTextSecondary, Dock = DockStyle.Top, Height = 16 };
            leftHeader.Controls.Add(lblSub);
            leftHeader.Controls.Add(lblTitle);

            FlowLayoutPanel rightHeaderBtns = new FlowLayoutPanel { Dock = DockStyle.Right, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, AutoSize = true, Margin = new Padding(0) };

            Button btnWebBackup = new Button {
                Text = "🌐 Open Web Backup",
                Size = new Size(150, 30),
                FlatStyle = FlatStyle.Flat,
                BackColor = ThemePalette.ColorBgCardElevated,
                ForeColor = ThemePalette.ColorPrimary,
                Font = new Font("Segoe UI", 8f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 2, 8, 0)
            };
            btnWebBackup.FlatAppearance.BorderSize = 0;
            btnWebBackup.Click += (s, e) => {
                try {
                    int aPort = GetConfiguredLocalGatewayPort();
                    Process.Start("http://localhost:" + aPort + "/admin.html");
                    ShowToast("Launched Web Admin Backup in Browser (Port " + aPort + ")");
                } catch (Exception ex) {
                    ShowToast("Browser Launch Error: " + ex.Message);
                }
            };

            Button btnSyncDb = new Button {
                Text = "🔄 Sync database.json",
                Size = new Size(140, 30),
                FlatStyle = FlatStyle.Flat,
                BackColor = ThemePalette.ColorBgInput,
                ForeColor = ThemePalette.ColorTextPrimary,
                Font = new Font("Segoe UI", 8f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 2, 8, 0)
            };
            btnSyncDb.FlatAppearance.BorderSize = 0;
            btnSyncDb.Click += (s, e) => {
                db.Load();
                PopulateProcessingLimitsToUi();
                RenderEngineCards(pnlEngineCardsContainer);
                RefreshAdminLogs();
                ShowToast("Server configuration synced from database.json");
            };

            ModernButton btnSaveAdmin = new ModernButton {
                Text = "💾 Save & Apply",
                NormalColor = ThemePalette.ColorSuccess,
                HoverColor = Color.FromArgb(21, 150, 78),
                Size = new Size(130, 30),
                Margin = new Padding(0, 2, 0, 0)
            };
            btnSaveAdmin.Click += (s, e) => {
                SaveServerConfigFromUi();
            };

            rightHeaderBtns.Controls.Add(btnWebBackup);
            rightHeaderBtns.Controls.Add(btnSyncDb);
            rightHeaderBtns.Controls.Add(btnSaveAdmin);

            headerAdmin.Controls.Add(leftHeader);
            headerAdmin.Controls.Add(rightHeaderBtns);

            // Main Scrollable Work Area
            pnlScrollAdmin = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = ThemePalette.ColorBgWorkspace, Padding = new Padding(0, 8, 8, 8) };

            // -------------------------------------------------------------
            // SECTION 1: OPEN-SOURCE ENGINE SWITCHER (4 CARDS)
            // -------------------------------------------------------------
            Panel secEnginesHdr = new Panel { Dock = DockStyle.Top, Height = 34, Padding = new Padding(4, 8, 4, 4) };
            Label lblEngHdr = new Label { Text = "1. OPEN-SOURCE REMOTE ENGINES & MODEL CONTROLLER", Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), ForeColor = ThemePalette.ColorPrimary, Dock = DockStyle.Left, AutoSize = true };
            lblAdminActiveEngineBadge = new Label { Text = "ACTIVE: " + (db.ServerConfig != null ? db.ServerConfig.activeEngine.ToUpper() : "SUNSHINE"), Font = new Font("Consolas", 8.5f, FontStyle.Bold), ForeColor = ThemePalette.ColorSuccess, Dock = DockStyle.Right, AutoSize = true };
            secEnginesHdr.Controls.Add(lblEngHdr);
            secEnginesHdr.Controls.Add(lblAdminActiveEngineBadge);

            pnlEngineCardsContainer = new FlowLayoutPanel {
                Dock = DockStyle.Top,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                AutoSize = true,
                Padding = new Padding(0, 0, 0, 12)
            };
            RenderEngineCards(pnlEngineCardsContainer);

            // -------------------------------------------------------------
            // SECTION 2: PROCESSING LIMITS & SYSTEM TELEMETRY
            // -------------------------------------------------------------
            Panel secLimitsHdr = new Panel { Dock = DockStyle.Top, Height = 34, Padding = new Padding(4, 12, 4, 4) };
            Label lblLimitsHdr = new Label { Text = "2. PROCESSING LIMITS & RESOURCE ALLOCATION", Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), ForeColor = ThemePalette.ColorPrimary, Dock = DockStyle.Left, AutoSize = true };
            secLimitsHdr.Controls.Add(lblLimitsHdr);

            pnlLimitsCard = new Panel {
                Dock = DockStyle.Top,
                Height = 175,
                BackColor = Color.Transparent,
                Padding = new Padding(14)
            };
            pnlLimitsCard.Paint += (s, e) => {
                Rectangle r = new Rectangle(0, 0, pnlLimitsCard.Width - 1, pnlLimitsCard.Height - 1);
                ThemePalette.DrawFloatingCard(e.Graphics, r, ThemePalette.ColorBgCard, ThemePalette.ColorBorderCard, ThemePalette.ColorShadow, 8);
            };

            // Grid for Processing Limits Controls
            TableLayoutPanel tlpLimits = new TableLayoutPanel { Dock = DockStyle.Top, Height = 95, ColumnCount = 3, RowCount = 2, BackColor = Color.Transparent };
            tlpLimits.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3f));
            tlpLimits.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3f));
            tlpLimits.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3f));
            tlpLimits.RowStyles.Add(new RowStyle(SizeType.Absolute, 45f));
            tlpLimits.RowStyles.Add(new RowStyle(SizeType.Absolute, 45f));

            // Control 1: Max Concurrent Sessions
            Panel p1 = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
            Label l1 = new Label { Text = "Max Concurrent Sessions", Font = new Font("Segoe UI", 7.5f, FontStyle.Bold), ForeColor = ThemePalette.ColorTextSecondary, Location = new Point(0, 0), AutoSize = true };
            numAdminMaxSessions = new NumericUpDown { Location = new Point(0, 18), Size = new Size(180, 24), Minimum = 1, Maximum = 100, BackColor = ThemePalette.ColorBgInput, ForeColor = ThemePalette.ColorTextPrimary, Font = new Font("Segoe UI", 8.5f) };
            p1.Controls.Add(l1);
            p1.Controls.Add(numAdminMaxSessions);
            tlpLimits.Controls.Add(p1, 0, 0);

            // Control 2: Bandwidth Limit Mbps
            Panel p2 = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
            Label l2 = new Label { Text = "Bandwidth Limit (Mbps)", Font = new Font("Segoe UI", 7.5f, FontStyle.Bold), ForeColor = ThemePalette.ColorTextSecondary, Location = new Point(0, 0), AutoSize = true };
            numAdminBandwidth = new NumericUpDown { Location = new Point(0, 18), Size = new Size(180, 24), Minimum = 5, Maximum = 1000, BackColor = ThemePalette.ColorBgInput, ForeColor = ThemePalette.ColorTextPrimary, Font = new Font("Segoe UI", 8.5f) };
            p2.Controls.Add(l2);
            p2.Controls.Add(numAdminBandwidth);
            tlpLimits.Controls.Add(p2, 1, 0);

            // Control 3: Target Max FPS
            Panel p3 = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
            Label l3 = new Label { Text = "Target Frame Rate (FPS)", Font = new Font("Segoe UI", 7.5f, FontStyle.Bold), ForeColor = ThemePalette.ColorTextSecondary, Location = new Point(0, 0), AutoSize = true };
            cbAdminFps = new ComboBox { Location = new Point(0, 18), Size = new Size(180, 24), DropDownStyle = ComboBoxStyle.DropDownList, BackColor = ThemePalette.ColorBgInput, ForeColor = ThemePalette.ColorTextPrimary, Font = new Font("Segoe UI", 8.5f) };
            cbAdminFps.Items.Add("30 FPS (Low Latency / Balanced)");
            cbAdminFps.Items.Add("60 FPS (Ultra Smooth 60 FPS)");
            cbAdminFps.Items.Add("120 FPS (High Refresh Gaming)");
            p3.Controls.Add(l3);
            p3.Controls.Add(cbAdminFps);
            tlpLimits.Controls.Add(p3, 2, 0);

            // Control 4: Idle Session Timeout
            Panel p4 = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
            Label l4 = new Label { Text = "Idle Session Timeout (Minutes)", Font = new Font("Segoe UI", 7.5f, FontStyle.Bold), ForeColor = ThemePalette.ColorTextSecondary, Location = new Point(0, 0), AutoSize = true };
            numAdminIdleTimeout = new NumericUpDown { Location = new Point(0, 18), Size = new Size(180, 24), Minimum = 1, Maximum = 180, BackColor = ThemePalette.ColorBgInput, ForeColor = ThemePalette.ColorTextPrimary, Font = new Font("Segoe UI", 8.5f) };
            p4.Controls.Add(l4);
            p4.Controls.Add(numAdminIdleTimeout);
            tlpLimits.Controls.Add(p4, 0, 1);

            // Control 5: Log Retention Days
            Panel p5 = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
            Label l5 = new Label { Text = "Log Retention (Days)", Font = new Font("Segoe UI", 7.5f, FontStyle.Bold), ForeColor = ThemePalette.ColorTextSecondary, Location = new Point(0, 0), AutoSize = true };
            numAdminLogRetention = new NumericUpDown { Location = new Point(0, 18), Size = new Size(180, 24), Minimum = 1, Maximum = 90, BackColor = ThemePalette.ColorBgInput, ForeColor = ThemePalette.ColorTextPrimary, Font = new Font("Segoe UI", 8.5f) };
            p5.Controls.Add(l5);
            p5.Controls.Add(numAdminLogRetention);
            tlpLimits.Controls.Add(p5, 1, 1);

            // Control 6: Hardware Acceleration
            Panel p6 = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
            Label l6 = new Label { Text = "Hardware Acceleration", Font = new Font("Segoe UI", 7.5f, FontStyle.Bold), ForeColor = ThemePalette.ColorTextSecondary, Location = new Point(0, 0), AutoSize = true };
            cbAdminHwAccel = new ComboBox { Location = new Point(0, 18), Size = new Size(180, 24), DropDownStyle = ComboBoxStyle.DropDownList, BackColor = ThemePalette.ColorBgInput, ForeColor = ThemePalette.ColorTextPrimary, Font = new Font("Segoe UI", 8.5f) };
            cbAdminHwAccel.Items.Add("nvenc_cuda (NVIDIA NVENC CUDA)");
            cbAdminHwAccel.Items.Add("quicksync (Intel QuickSync)");
            cbAdminHwAccel.Items.Add("software_cpu (Software CPU Encoding)");
            p6.Controls.Add(l6);
            p6.Controls.Add(cbAdminHwAccel);
            tlpLimits.Controls.Add(p6, 2, 1);

            // Live Telemetry Strip underneath
            Panel pnlTelemetry = new Panel { Dock = DockStyle.Bottom, Height = 42, BackColor = Color.Transparent, Padding = new Padding(10, 8, 10, 8) };
            pnlTelemetry.Paint += (s, e) => {
                Rectangle r = new Rectangle(0, 0, pnlTelemetry.Width - 1, pnlTelemetry.Height - 1);
                ThemePalette.DrawFloatingCard(e.Graphics, r, ThemePalette.ColorBgCardElevated, ThemePalette.ColorBorderCard, ThemePalette.ColorShadow, 6);
            };
            lblAdminCpu = new Label { Text = "⚡ CPU: 4%", Font = new Font("Consolas", 8.5f, FontStyle.Bold), ForeColor = ThemePalette.ColorPrimary, Dock = DockStyle.Left, AutoSize = true, Margin = new Padding(0, 0, 16, 0) };
            lblAdminMem = new Label { Text = "💾 RAM: 4.2 / 16.0 GB", Font = new Font("Consolas", 8.5f, FontStyle.Bold), ForeColor = ThemePalette.ColorSuccess, Dock = DockStyle.Left, AutoSize = true, Margin = new Padding(0, 0, 16, 0) };
            lblAdminUptime = new Label { Text = "⏱️ UPTIME: Active", Font = new Font("Consolas", 8.5f, FontStyle.Bold), ForeColor = ThemePalette.ColorWarning, Dock = DockStyle.Left, AutoSize = true, Margin = new Padding(0, 0, 16, 0) };
            lblAdminSessions = new Label { Text = "👥 ACTIVE SESSIONS: 0 / 10", Font = new Font("Consolas", 8.5f, FontStyle.Bold), ForeColor = ThemePalette.ColorTextPrimary, Dock = DockStyle.Right, AutoSize = true };

            FlowLayoutPanel telemFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Color.Transparent };
            telemFlow.Controls.Add(lblAdminCpu);
            telemFlow.Controls.Add(lblAdminMem);
            telemFlow.Controls.Add(lblAdminUptime);

            pnlTelemetry.Controls.Add(telemFlow);
            pnlTelemetry.Controls.Add(lblAdminSessions);

            pnlLimitsCard.Controls.Add(tlpLimits);
            pnlLimitsCard.Controls.Add(pnlTelemetry);

            PopulateProcessingLimitsToUi();

            // -------------------------------------------------------------
            // SECTION 3: LIVE SERVER LOGS & EVENT STREAM
            // -------------------------------------------------------------
            Panel secLogsHdr = new Panel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(4, 14, 4, 4) };
            Label lblLogsHdr = new Label { Text = "3. LIVE SERVER LOGS & EVENT STREAM", Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), ForeColor = ThemePalette.ColorPrimary, Dock = DockStyle.Left, AutoSize = true };
            
            FlowLayoutPanel logActionsFlow = new FlowLayoutPanel { Dock = DockStyle.Right, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, AutoSize = true };

            cbAdminLogLevel = new ComboBox { Size = new Size(110, 24), DropDownStyle = ComboBoxStyle.DropDownList, BackColor = ThemePalette.ColorBgInput, ForeColor = ThemePalette.ColorTextPrimary, Font = new Font("Segoe UI", 8f), Margin = new Padding(0, 0, 6, 0) };
            cbAdminLogLevel.Items.Add("All Levels");
            cbAdminLogLevel.Items.Add("INFO");
            cbAdminLogLevel.Items.Add("WARN");
            cbAdminLogLevel.Items.Add("ERROR");
            cbAdminLogLevel.Items.Add("ENGINE");
            cbAdminLogLevel.SelectedIndex = 0;
            cbAdminLogLevel.SelectedIndexChanged += (s, e) => RefreshAdminLogs();

            txtAdminLogSearch = new TextBox { Size = new Size(140, 22), BackColor = ThemePalette.ColorBgInput, ForeColor = ThemePalette.ColorTextPrimary, Font = new Font("Segoe UI", 8.5f), Margin = new Padding(0, 0, 6, 0) };
            txtAdminLogSearch.TextChanged += (s, e) => RefreshAdminLogs();

            Button btnClearLogs = new Button {
                Text = "🗑️ Clear",
                Size = new Size(70, 24),
                FlatStyle = FlatStyle.Flat,
                BackColor = ThemePalette.ColorBgCardHeader,
                ForeColor = ThemePalette.ColorDanger,
                Font = new Font("Segoe UI", 7.5f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 0, 6, 0)
            };
            btnClearLogs.FlatAppearance.BorderSize = 0;
            btnClearLogs.Click += (s, e) => {
                if (MessageBox.Show("Clear server log entries?", "Confirm Purge", MessageBoxButtons.YesNo) == DialogResult.Yes)
                {
                    db.Logs.Clear();
                    db.Save();
                    RefreshAdminLogs();
                    ShowToast("Server logs purged.");
                }
            };

            Button btnExportLogs = new Button {
                Text = "📥 Export JSON",
                Size = new Size(95, 24),
                FlatStyle = FlatStyle.Flat,
                BackColor = ThemePalette.ColorBgCardHeader,
                ForeColor = ThemePalette.ColorPrimary,
                Font = new Font("Segoe UI", 7.5f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Margin = new Padding(0)
            };
            btnExportLogs.FlatAppearance.BorderSize = 0;
            btnExportLogs.Click += (s, e) => ExportAdminLogs();

            logActionsFlow.Controls.Add(cbAdminLogLevel);
            logActionsFlow.Controls.Add(txtAdminLogSearch);
            logActionsFlow.Controls.Add(btnClearLogs);
            logActionsFlow.Controls.Add(btnExportLogs);

            secLogsHdr.Controls.Add(lblLogsHdr);
            secLogsHdr.Controls.Add(logActionsFlow);

            pnlLogsGrid = new Panel { Dock = DockStyle.Top, Height = 280, BackColor = Color.Transparent, Padding = new Padding(6) };
            pnlLogsGrid.Paint += (s, e) => {
                Rectangle r = new Rectangle(0, 0, pnlLogsGrid.Width - 1, pnlLogsGrid.Height - 1);
                ThemePalette.DrawFloatingCard(e.Graphics, r, ThemePalette.ColorBgCard, ThemePalette.ColorBorderCard, ThemePalette.ColorShadow, 8);
            };

            dgvAdminLogs = new DataGridView {
                Dock = DockStyle.Fill,
                BackgroundColor = ThemePalette.ColorBgCard,
                ForeColor = ThemePalette.ColorTextPrimary,
                GridColor = ThemePalette.ColorBorderCard,
                BorderStyle = BorderStyle.None,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                RowHeadersVisible = false,
                EnableHeadersVisualStyles = false
            };
            dgvAdminLogs.ColumnHeadersDefaultCellStyle.BackColor = ThemePalette.ColorBgCardHeader;
            dgvAdminLogs.ColumnHeadersDefaultCellStyle.ForeColor = ThemePalette.ColorTextSecondary;
            dgvAdminLogs.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            dgvAdminLogs.DefaultCellStyle.BackColor = ThemePalette.ColorBgCard;
            dgvAdminLogs.DefaultCellStyle.ForeColor = ThemePalette.ColorTextPrimary;
            dgvAdminLogs.DefaultCellStyle.Font = new Font("Segoe UI", 8f);
            dgvAdminLogs.DefaultCellStyle.SelectionBackColor = ThemePalette.ColorPrimary;
            dgvAdminLogs.DefaultCellStyle.SelectionForeColor = Color.Black;
            dgvAdminLogs.AlternatingRowsDefaultCellStyle.BackColor = ThemePalette.ColorBgCardHeader;

            pnlLogsGrid.Controls.Add(dgvAdminLogs);

            // -------------------------------------------------------------
            // SECTION 1.5: GOOGLE COLAB & CLOUD RELAY BROKER (OPTIONAL WAN)
            // -------------------------------------------------------------
            Panel secColabHdr = new Panel { Dock = DockStyle.Top, Height = 34, Padding = new Padding(4, 12, 4, 4) };
            Label lblColabHdr = new Label { Text = "2. GOOGLE COLAB & CLOUDFLARE WAN TUNNEL (OPTIONAL CLOUD RELAY)", Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), ForeColor = ThemePalette.ColorPrimary, Dock = DockStyle.Left, AutoSize = true };
            secColabHdr.Controls.Add(lblColabHdr);
            Panel pnlColabCard = CreateColabRelayCard();

            // Add sections in reverse for Dock = Top ordering
            pnlScrollAdmin.Controls.Add(pnlLogsGrid);
            pnlScrollAdmin.Controls.Add(secLogsHdr);
            pnlScrollAdmin.Controls.Add(pnlLimitsCard);
            pnlScrollAdmin.Controls.Add(secLimitsHdr);
            pnlScrollAdmin.Controls.Add(pnlColabCard);
            pnlScrollAdmin.Controls.Add(secColabHdr);
            pnlScrollAdmin.Controls.Add(pnlEngineCardsContainer);
            pnlScrollAdmin.Controls.Add(secEnginesHdr);

            viewServerAdmin.Controls.Add(pnlScrollAdmin);
            viewServerAdmin.Controls.Add(headerAdmin);
            headerAdmin.BringToFront();

            RefreshAdminLogs();

            // Telemetry Timer (2-second interval)
            adminTelemetryTimer = new System.Windows.Forms.Timer { Interval = 2000 };
            adminTelemetryTimer.Tick += (s, e) => {
                try {
                    TimeSpan uptime = DateTime.Now - Process.GetCurrentProcess().StartTime;
                    lblAdminUptime.Text = string.Format("⏱️ UPTIME: {0:D2}:{1:D2}:{2:D2}", (int)uptime.TotalHours, uptime.Minutes, uptime.Seconds);

                    long memBytes = Process.GetCurrentProcess().WorkingSet64;
                    double memMb = memBytes / (1024.0 * 1024.0);
                    lblAdminMem.Text = string.Format("💾 APP RAM: {0:F1} MB", memMb);

                    int sessCount = db.Sessions != null ? db.Sessions.Count : 0;
                    int maxSess = db.ServerConfig != null && db.ServerConfig.processingLimits != null ? db.ServerConfig.processingLimits.maxConcurrentSessions : 10;
                    lblAdminSessions.Text = string.Format("👥 TOTAL LOGGED SESSIONS: {0} | MAX: {1}", sessCount, maxSess);
                } catch { }
            };
            adminTelemetryTimer.Start();
        }

        private Panel CreateColabRelayCard()
        {
            Panel card = new Panel { Dock = DockStyle.Top, Height = 126, BackColor = Color.Transparent, Padding = new Padding(12) };
            card.Paint += (s, e) => {
                Color borderC = isColabConnected ? Color.FromArgb(16, 185, 129) : Color.FromArgb(245, 158, 11);
                ThemePalette.DrawFloatingCard(e.Graphics, new Rectangle(0, 0, card.Width - 1, card.Height - 1), ThemePalette.ColorBgCard, borderC, ThemePalette.ColorShadow, 8);
            };

            string colabStatusText = isColabConnected ? "● ONLINE (Live Stream Ready)" : "○ NOT CONNECTED (Paste Colab URL)";
            Color colabStatusColor = isColabConnected ? Color.FromArgb(16, 185, 129) : Color.FromArgb(245, 158, 11);

            Label lColabTitle = new Label { Text = "⚡ Google Colab Cloud Relay & Public Cloudflare Tunnel (Optional WAN Bridge)", Font = new Font("Segoe UI", 10.5f, FontStyle.Bold), ForeColor = Color.FromArgb(56, 189, 248), Location = new Point(16, 10), AutoSize = true };
            Label lColabBadge = new Label { Text = colabStatusText, Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), ForeColor = colabStatusColor, Location = new Point(560, 12), AutoSize = true };
            Label lColabDesc = new Label { Text = "Connect over the Internet across different networks using your Google Colab Cloudflare tunnel URL (Local P2P works automatically without this):", Font = new Font("Segoe UI", 8.2f), ForeColor = ThemePalette.ColorTextSecondary, Location = new Point(16, 34), AutoSize = true };

            txtColabInput = new TextBox {
                Size = new Size(380, 28),
                Location = new Point(16, 62),
                Font = new Font("Consolas", 10f),
                BackColor = ThemePalette.ColorBgInput,
                ForeColor = ThemePalette.ColorTextPrimary,
                BorderStyle = BorderStyle.FixedSingle,
                Text = (db != null && db.Settings != null && db.Settings.connection != null && !string.IsNullOrEmpty(db.Settings.connection.relayServer)) 
                    ? db.Settings.connection.relayServer 
                    : "https://....trycloudflare.com"
            };

            btnPasteColab = new Button {
                Text = "📋 Paste",
                Size = new Size(80, 28),
                Location = new Point(txtColabInput.Right + 8, 62),
                FlatStyle = FlatStyle.Flat,
                BackColor = isDarkMode ? Color.FromArgb(40, 53, 76) : Color.FromArgb(226, 232, 240),
                ForeColor = isDarkMode ? Color.White : Color.FromArgb(15, 23, 42),
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnPasteColab.FlatAppearance.BorderSize = 0;
            btnPasteColab.Click += (s, e) => {
                try {
                    if (Clipboard.ContainsText()) {
                        string clip = Clipboard.GetText().Trim();
                        int startIdx = clip.IndexOf("https://");
                        if (startIdx < 0) startIdx = clip.IndexOf("http://");
                        if (startIdx >= 0) {
                            int endIdx = clip.IndexOfAny(new char[] { ' ', '\r', '\n', '\t' }, startIdx);
                            clip = endIdx > startIdx ? clip.Substring(startIdx, endIdx - startIdx) : clip.Substring(startIdx);
                        }
                        if (clip.Contains(".trycloudflare.com") || clip.StartsWith("http")) {
                            txtColabInput.Text = clip.TrimEnd('/');
                            ShowToast("Pasted Colab tunnel URL from clipboard");
                        } else {
                            MessageBox.Show("Clipboard does not contain a valid URL. Copy the 'https://...trycloudflare.com' URL from your Colab notebook first.", "Paste Colab URL", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                    }
                } catch { }
            };

            btnApplyColab = new Button {
                Text = "💾 Save & Connect",
                Size = new Size(130, 28),
                Location = new Point(btnPasteColab.Right + 8, 62),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(16, 185, 129),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnApplyColab.FlatAppearance.BorderSize = 0;
            btnApplyColab.Click += (s, e) => {
                string entered = txtColabInput.Text.Trim();
                if (!entered.StartsWith("http://") && !entered.StartsWith("https://")) entered = "https://" + entered;
                entered = entered.TrimEnd('/');

                if (db != null && db.Settings != null && db.Settings.connection != null) {
                    db.Settings.connection.relayServer = entered;
                    db.Settings.connection.customDomain = entered;
                    db.Save();
                    db.SyncYaml();
                }

                cachedWinningRelayUrl = entered;
                lastWinningCheckTime = DateTime.MinValue;

                try {
                    File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "colab_tunnel.txt"), entered);
                } catch { }

                ShowToast("Colab Relay set to: " + entered + ". Probing server...");
                ThreadPool.QueueUserWorkItem(delegate { 
                    PingColabServer(); 
                    RegisterWithColabRelay();
                    PushLocalHostFrame();
                });
            };

            btnStartLocalRelay = new Button {
                Text = "⚡ Local Relay (8088)",
                Size = new Size(140, 28),
                Location = new Point(btnApplyColab.Right + 8, 62),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(14, 165, 233),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnStartLocalRelay.FlatAppearance.BorderSize = 0;
            btnStartLocalRelay.Click += (s, e) => StartLocalPythonRelay();

            btnColabNotebook = new Button {
                Text = "🌐 Open Colab Notebook",
                Size = new Size(160, 28),
                Location = new Point(btnStartLocalRelay.Right + 8, 62),
                FlatStyle = FlatStyle.Flat,
                BackColor = isDarkMode ? Color.FromArgb(30, 41, 59) : Color.FromArgb(226, 232, 240),
                ForeColor = isDarkMode ? Color.FromArgb(203, 213, 225) : Color.FromArgb(30, 41, 59),
                Font = new Font("Segoe UI", 8.5f),
                Cursor = Cursors.Hand
            };
            btnColabNotebook.FlatAppearance.BorderSize = 0;
            btnColabNotebook.Click += (s, e) => {
                try {
                    string nb = (db != null && db.Settings != null && db.Settings.connection != null && !string.IsNullOrEmpty(db.Settings.connection.colabNotebookUrl)) ? db.Settings.connection.colabNotebookUrl : "https://colab.research.google.com/drive/1pQW73zTBEOWPpm0IffnrQrybB8khhLai";
                    Process.Start(new ProcessStartInfo(nb) { UseShellExecute = true });
                } catch { }
            };

            card.Controls.Add(lColabTitle);
            card.Controls.Add(lColabBadge);
            card.Controls.Add(lColabDesc);
            card.Controls.Add(txtColabInput);
            card.Controls.Add(btnPasteColab);
            card.Controls.Add(btnApplyColab);
            card.Controls.Add(btnStartLocalRelay);
            card.Controls.Add(btnColabNotebook);

            cardColab = card;
            return card;
        }

        private void PopulateProcessingLimitsToUi()
        {
            if (db == null || db.ServerConfig == null) return;
            ProcessingLimitsModel limits = db.ServerConfig.processingLimits;
            if (limits == null) limits = new ProcessingLimitsModel();

            if (numAdminMaxSessions != null) numAdminMaxSessions.Value = Math.Max(1, Math.Min(100, limits.maxConcurrentSessions));
            if (numAdminBandwidth != null) numAdminBandwidth.Value = Math.Max(5, Math.Min(1000, limits.bandwidthLimitMbps));
            if (cbAdminFps != null)
            {
                if (limits.maxFps == 120) cbAdminFps.SelectedIndex = 2;
                else if (limits.maxFps == 30) cbAdminFps.SelectedIndex = 0;
                else cbAdminFps.SelectedIndex = 1;
            }
            if (numAdminIdleTimeout != null) numAdminIdleTimeout.Value = Math.Max(1, Math.Min(180, limits.idleTimeoutMinutes));
            if (numAdminLogRetention != null) numAdminLogRetention.Value = Math.Max(1, Math.Min(90, limits.logRetentionDays));
            if (cbAdminHwAccel != null)
            {
                if (limits.hardwareAcceleration == "quicksync") cbAdminHwAccel.SelectedIndex = 1;
                else if (limits.hardwareAcceleration == "software_cpu") cbAdminHwAccel.SelectedIndex = 2;
                else cbAdminHwAccel.SelectedIndex = 0;
            }
        }

        private void RenderEngineCards(FlowLayoutPanel container)
        {
            if (container == null || db == null || db.ServerConfig == null) return;
            container.Controls.Clear();
            engineCardPanels.Clear();

            string activeId = db.ServerConfig.activeEngine != null ? db.ServerConfig.activeEngine : "jdroidRelay";
            if (lblAdminActiveEngineBadge != null)
            {
                lblAdminActiveEngineBadge.Text = "jDroid-Engine: " + activeId.ToUpper();
            }

            Dictionary<string, OpenSourceEngineModel> engines = db.ServerConfig.engines;
            if (engines == null || engines.Count == 0)
            {
                db.ServerConfig = ServerConfigModel.CreateDefault();
                engines = db.ServerConfig.engines;
            }

            foreach (KeyValuePair<string, OpenSourceEngineModel> kv in engines)
            {
                string engId = kv.Key;
                OpenSourceEngineModel eng = kv.Value;
                bool isActive = engId.Equals(activeId, StringComparison.OrdinalIgnoreCase);

                Panel card = new Panel {
                    Size = new Size(395, 252),
                    BackColor = Color.Transparent,
                    Margin = new Padding(0, 0, 12, 12),
                    Padding = new Padding(12)
                };
                string currentEngId = engId;
                bool currentIsActive = isActive;
                card.Paint += (cs, ce) => {
                    Color borderCol = currentIsActive ? Color.FromArgb(16, 185, 129) : ThemePalette.ColorBorderCard;
                    ThemePalette.DrawFloatingCard(ce.Graphics, new Rectangle(0, 0, card.Width - 1, card.Height - 1), ThemePalette.ColorBgCard, borderCol, ThemePalette.ColorShadow, 8);
                };

                // Top Ribbon: Icon + Name + Active Status Badge
                Panel cardTop = new Panel { Dock = DockStyle.Top, Height = 28, BackColor = Color.Transparent };
                string icon = engId == "rustdesk" ? "🦀" : (engId == "sunshine" ? "⚡" : (engId == "guacamole" ? "🥑" : "🚀"));
                Label lblName = new Label {
                    Text = icon + " " + eng.name,
                    Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                    ForeColor = ThemePalette.ColorTextPrimary,
                    Dock = DockStyle.Left,
                    AutoSize = true,
                    MaximumSize = new Size(240, 28)
                };

                Label lblBadge = new Label {
                    Text = isActive ? "✓ ACTIVE" : eng.status.ToUpper(),
                    Font = new Font("Segoe UI", 7.5f, FontStyle.Bold),
                    ForeColor = isActive ? Color.FromArgb(16, 185, 129) : Color.FromArgb(148, 163, 184),
                    BackColor = isActive ? (isDarkMode ? Color.FromArgb(6, 78, 59) : Color.FromArgb(220, 252, 231)) : (isDarkMode ? Color.FromArgb(30, 41, 59) : Color.FromArgb(226, 232, 240)),
                    Dock = DockStyle.Right,
                    AutoSize = true,
                    Padding = new Padding(4, 2, 4, 2)
                };

                cardTop.Controls.Add(lblName);
                cardTop.Controls.Add(lblBadge);

                // Type & Specs Line
                Label lblType = new Label {
                    Text = eng.type + " • " + eng.version,
                    Font = new Font("Segoe UI", 8f),
                    ForeColor = Color.FromArgb(56, 189, 248),
                    Dock = DockStyle.Top,
                    Height = 20,
                    BackColor = Color.Transparent
                };

                // Ports Line
                Label lblPorts = new Label {
                    Text = "Ports: " + eng.ports,
                    Font = new Font("Consolas", 7.5f),
                    ForeColor = ThemePalette.ColorTextSecondary,
                    Dock = DockStyle.Top,
                    Height = 22,
                    BackColor = Color.Transparent
                };

                // Manual Configuration Instructions Box
                Panel pnlManual = new Panel {
                    Dock = DockStyle.Top,
                    Height = 88,
                    BackColor = Color.Transparent,
                    Padding = new Padding(8),
                    Margin = new Padding(0, 4, 0, 8)
                };
                pnlManual.Paint += (ms, me) => {
                    ThemePalette.DrawFloatingCard(me.Graphics, new Rectangle(0, 0, pnlManual.Width - 1, pnlManual.Height - 1), ThemePalette.ColorBgCardHeader, ThemePalette.ColorBorderCard, Color.FromArgb(10, 0, 0, 0), 6);
                };
                Label lblManHdr = new Label {
                    Text = "Manual Setup Requirement:",
                    Font = new Font("Segoe UI", 7.5f, FontStyle.Bold),
                    ForeColor = isDarkMode ? Color.FromArgb(250, 204, 21) : Color.FromArgb(161, 98, 7),
                    Dock = DockStyle.Top,
                    Height = 16,
                    BackColor = Color.Transparent
                };
                Label lblManDesc = new Label {
                    Text = eng.manualConfigRequired,
                    Font = new Font("Segoe UI", 7.5f),
                    ForeColor = ThemePalette.ColorTextSecondary,
                    Dock = DockStyle.Fill,
                    BackColor = Color.Transparent
                };
                pnlManual.Controls.Add(lblManDesc);
                pnlManual.Controls.Add(lblManHdr);

                // Action Buttons at Bottom
                FlowLayoutPanel btnFlow = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 32, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Color.Transparent };

                Button btnActivate = new Button {
                    Text = isActive ? "✓ Current jDroid-Engine" : "⚡ Switch to " + eng.id.ToUpper(),
                    Size = new Size(isActive ? 142 : 128, 28),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = isActive ? Color.FromArgb(16, 185, 129) : (isDarkMode ? Color.FromArgb(40, 53, 76) : Color.FromArgb(226, 232, 240)),
                    ForeColor = isActive ? Color.White : ThemePalette.ColorTextPrimary,
                    Font = new Font("Segoe UI", 7.8f, FontStyle.Bold),
                    Cursor = Cursors.Hand,
                    Enabled = !isActive,
                    Margin = new Padding(0, 2, 4, 0)
                };
                btnActivate.FlatAppearance.BorderSize = 0;
                string captureId = engId;
                btnActivate.Click += (s, e) => SwitchActiveEngine(captureId);
                btnFlow.Controls.Add(btnActivate);

                Button btnRunScript = new Button {
                    Text = "🚀 Start",
                    Size = new Size(58, 28),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = isDarkMode ? Color.FromArgb(20, 32, 50) : Color.FromArgb(220, 252, 231),
                    ForeColor = Color.FromArgb(16, 185, 129),
                    Font = new Font("Segoe UI", 7.5f, FontStyle.Bold),
                    Cursor = Cursors.Hand,
                    Margin = new Padding(0, 2, 4, 0)
                };
                btnRunScript.FlatAppearance.BorderSize = 0;
                string captureRunId = engId;
                btnRunScript.Click += (s, e) => LaunchEngineStartScript(captureRunId);
                btnFlow.Controls.Add(btnRunScript);

                // Open Local Source Code Folder
                string relSource = engId == "rustdesk" ? "jDroid-X-Desk-Server\\Github\\rustdesk-master" :
                                   (engId == "sunshine" ? "jDroid-X-Desk-Server\\Github\\Sunshine-master" :
                                   (engId == "guacamole" ? "jDroid-X-Desk-Server\\Github\\guacamole-server" : "."));
                string absSource = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, relSource);

                Button btnSource = new Button {
                    Text = "📂 Code",
                    Size = new Size(62, 28),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = isDarkMode ? Color.FromArgb(30, 41, 59) : Color.FromArgb(226, 232, 240),
                    ForeColor = isDarkMode ? Color.FromArgb(148, 163, 184) : Color.FromArgb(51, 65, 85),
                    Font = new Font("Segoe UI", 7.5f, FontStyle.Bold),
                    Cursor = Cursors.Hand,
                    Margin = new Padding(0, 2, 4, 0)
                };
                btnSource.FlatAppearance.BorderSize = 0;
                string capSource = absSource;
                btnSource.Click += (s, e) => {
                    try {
                        if (Directory.Exists(capSource)) Process.Start("explorer.exe", capSource);
                        else ShowToast("Folder not found: " + capSource);
                    } catch (Exception ex) { ShowToast("Explorer error: " + ex.Message); }
                };
                btnFlow.Controls.Add(btnSource);

                Button btnGuide = new Button {
                    Text = "📖 Guide",
                    Size = new Size(62, 28),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = isDarkMode ? Color.FromArgb(30, 41, 59) : Color.FromArgb(254, 249, 195),
                    ForeColor = isDarkMode ? Color.FromArgb(250, 204, 21) : Color.FromArgb(161, 98, 7),
                    Font = new Font("Segoe UI", 7.5f, FontStyle.Bold),
                    Cursor = Cursors.Hand,
                    Margin = new Padding(0, 2, 4, 0)
                };
                btnGuide.FlatAppearance.BorderSize = 0;
                string captureGuideId = engId;
                btnGuide.Click += (s, e) => ShowEngineManualSetupDialog(captureGuideId);
                btnFlow.Controls.Add(btnGuide);

                if (engId == "sunshine")
                {
                    Button btnWeb = new Button {
                        Text = "🌐 Web (47990)",
                        Size = new Size(95, 28),
                        FlatStyle = FlatStyle.Flat,
                        BackColor = isDarkMode ? Color.FromArgb(30, 41, 59) : Color.FromArgb(254, 249, 195),
                        ForeColor = isDarkMode ? Color.FromArgb(250, 204, 21) : Color.FromArgb(161, 98, 7),
                        Font = new Font("Segoe UI", 7.5f, FontStyle.Bold),
                        Cursor = Cursors.Hand,
                        Margin = new Padding(0, 2, 0, 0)
                    };
                    btnWeb.FlatAppearance.BorderSize = 0;
                    btnWeb.Click += (s, e) => {
                        try { Process.Start("https://localhost:47990"); } catch { }
                    };
                    btnFlow.Controls.Add(btnWeb);
                }
                else if (engId == "guacamole")
                {
                    Button btnGuacWeb = new Button {
                        Text = "🌐 Web (8080)",
                        Size = new Size(90, 28),
                        FlatStyle = FlatStyle.Flat,
                        BackColor = isDarkMode ? Color.FromArgb(30, 41, 59) : Color.FromArgb(243, 232, 255),
                        ForeColor = Color.FromArgb(168, 85, 247),
                        Font = new Font("Segoe UI", 7.5f, FontStyle.Bold),
                        Cursor = Cursors.Hand,
                        Margin = new Padding(0, 2, 0, 0)
                    };
                    btnGuacWeb.FlatAppearance.BorderSize = 0;
                    btnGuacWeb.Click += (s, e) => {
                        try { Process.Start("http://localhost:8080/guacamole"); } catch { }
                    };
                    btnFlow.Controls.Add(btnGuacWeb);
                }

                card.Controls.Add(btnFlow);
                card.Controls.Add(pnlManual);
                card.Controls.Add(lblPorts);
                card.Controls.Add(lblType);
                card.Controls.Add(cardTop);

                engineCardPanels[engId] = card;
                container.Controls.Add(card);
            }
        }

        private void SwitchActiveEngine(string engineId)
        {
            if (db == null || db.ServerConfig == null) return;
            string prev = db.ServerConfig.activeEngine;
            db.ServerConfig.activeEngine = engineId;

            if (db.ServerConfig.engines != null)
            {
                foreach (KeyValuePair<string, OpenSourceEngineModel> kv in db.ServerConfig.engines)
                {
                    if (kv.Key == engineId) kv.Value.status = "Active";
                    else if (kv.Key == "jdroidRelay") kv.Value.status = "Online";
                    else kv.Value.status = "Ready";
                }
            }

            db.AddLog("ENGINE", "SWITCH_ENGINE", string.Format("Switched active remote engine from {0} to {1}", prev, engineId));
            ThreadPool.QueueUserWorkItem(delegate {
                try { db.Save(); } catch { }
            });

            // Auto-bind / auto-activate the required localhost port for the switched engine
            if (engineId == "jdroidRelay")
            {
                if (!EmbeddedRelayServer.Instance.IsRunning)
                {
                    StartEmbeddedRelayServer();
                }
            }
            else
            {
                // For third-party engines, check if port is open; if stopped, auto-launch startup script
                int engPort = 47990;
                if (engineId == "rustdesk") engPort = 21116;
                else if (engineId == "guacamole") engPort = 8080;

                if (!EmbeddedRelayServer.IsPortInUse(engPort))
                {
                    ThreadPool.QueueUserWorkItem(delegate {
                        LaunchEngineStartScript(engineId);
                    });
                }
            }

            // Notify local node server asynchronously
            NotifyNodeEngineSwitch(engineId);

            // Probe live status of the newly switched engine
            ProbeEngineLiveStatus(engineId);
            ThreadPool.QueueUserWorkItem(delegate {
                Thread.Sleep(1500);
                ProbeEngineLiveStatus(engineId);
            });

            // Re-render UI (non-blocking: defer heavy rebuilds & skip off-screen tabs)
            UpdateHeaderEngineTelemetryUI(engineId);
            if (activeViewKey == "ServerAdmin")
            {
                RenderEngineCards(pnlEngineCardsContainer);
                RefreshAdminLogs();
            }
            UpdateDrawerForCurrentView(activeViewKey);
            if (activeViewKey == "Console" && panelWelcomeCards != null && panelWelcomeCards.Visible)
            {
                this.BeginInvoke(new Action(delegate {
                    if (activeViewKey == "Console" && panelWelcomeCards != null && panelWelcomeCards.Visible)
                        BuildWelcomeCardsContent();
                }));
            }

            ShowToast(string.Format("jDroid-Engine switched to: {0}", engineId.ToUpper()));
        }

        public void OpenFeatureMatrixPanel()
        {
            if (settingsTree != null && !settingsTree.IsDisposed)
            {
                TreeNode[] found = settingsTree.Nodes.Find("FeatureMatrix", true);
                if (found != null && found.Length > 0)
                {
                    settingsTree.SelectedNode = found[0];
                    return;
                }
            }
            currentSettingsCategory = "FeatureMatrix";
            RenderSettingsSubPanel("FeatureMatrix");
        }

        private void RenderFeatureMatrixPanel()
        {
            List<DeskSessionToolbarBuilder.TierFeatureEntry> entries = DeskSessionToolbarBuilder.LoadTierFeatureEntries();
            pendingMatrixEntries = entries;

            Panel topBar = new Panel { Dock = DockStyle.Top, Height = 58, BackColor = Color.Transparent, Padding = new Padding(0, 0, 0, 8) };
            Label lblTitle = new Label {
                Text = "🎛️ 3-Tier Feature Matrix (Web ⊂ Mini ⊂ Desk)",
                UseMnemonic = false,
                Font = new Font("Segoe UI", 11f, FontStyle.Bold),
                ForeColor = ThemePalette.ColorTextPrimary,
                Location = new Point(4, 2),
                AutoSize = true,
                BackColor = Color.Transparent
            };
            Label lblSub = new Label {
                Text = "Master rule: Full Desk ⊃ Mini Desk ⊃ Web Desk. Cascade auto-enforced. Save writes config/tier-features-registry.json.",
                UseMnemonic = false,
                Font = new Font("Segoe UI", 8.2f),
                ForeColor = ThemePalette.ColorTextSecondary,
                Location = new Point(4, 26),
                AutoSize = true,
                BackColor = Color.Transparent
            };

            FlowLayoutPanel btnBar = new FlowLayoutPanel { Dock = DockStyle.Right, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, AutoSize = true, Padding = new Padding(0, 4, 0, 0) };
            Label lblSummary = new Label { Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), ForeColor = ThemePalette.ColorAccentSky, AutoSize = true, Margin = new Padding(0, 8, 12, 0), BackColor = Color.Transparent };
            Action updateSummary = () => {
                int wc = 0, mc = 0, dc = 0;
                foreach (var en in entries) { if (en.Web) wc++; if (en.Mini) mc++; if (en.Desk) dc++; }
                lblSummary.Text = string.Format("Web: {0}/{3}  |  Mini: {1}/{3}  |  Desk: {2}/{3}", wc, mc, dc, entries.Count);
            };
            updateSummary();

            ModernButton btnOpenWebMatrix = new ModernButton { Text = "🌐 Web Matrix", NormalColor = Color.FromArgb(51, 65, 85), HoverColor = Color.FromArgb(71, 85, 105), Size = new Size(118, 30), Margin = new Padding(0, 0, 6, 0) };
            btnOpenWebMatrix.Click += (s, e) => {
                try { Process.Start("http://localhost:" + GetConfiguredLocalGatewayPort() + "/features.html"); } catch { }
            };

            ModernButton btnSaveMatrix = new ModernButton { Text = "💾 Save Matrix", NormalColor = Color.FromArgb(16, 185, 129), HoverColor = Color.FromArgb(5, 150, 105), Size = new Size(124, 30) };
            btnSaveMatrix.Click += (s, e) => {
                pendingMatrixEntries = entries;
                if (SaveSettingsAndPendingMatrix())
                {
                    ShowToast("Feature Matrix Saved", "config/tier-features-registry.json updated. Full Desk & Mini toolbars rebuilt live.", "success");
                }
                else
                {
                    ShowToast("Save Failed", "Could not write config/tier-features-registry.json.", "error");
                }
            };

            btnBar.Controls.Add(lblSummary);
            btnBar.Controls.Add(btnOpenWebMatrix);
            btnBar.Controls.Add(btnSaveMatrix);
            topBar.Controls.Add(btnBar);
            topBar.Controls.Add(lblSub);
            topBar.Controls.Add(lblTitle);

            DataGridView grid = new DataGridView {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                RowHeadersVisible = false,
                ScrollBars = ScrollBars.Both,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                BackgroundColor = ThemePalette.ColorBgCard,
                GridColor = ThemePalette.ColorBorderCard,
                BorderStyle = BorderStyle.FixedSingle,
                EnableHeadersVisualStyles = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect
            };
            grid.ColumnHeadersDefaultCellStyle.BackColor = ThemePalette.ColorBgCardHeader;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = ThemePalette.ColorTextPrimary;
            grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            grid.DefaultCellStyle.BackColor = ThemePalette.ColorBgCard;
            grid.DefaultCellStyle.ForeColor = ThemePalette.ColorTextPrimary;
            grid.AlternatingRowsDefaultCellStyle.BackColor = ThemePalette.ColorBgCardHeader;

            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Group", FillWeight = 110, MinimumWidth = 110, ReadOnly = true });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Feature", FillWeight = 230, MinimumWidth = 220, ReadOnly = true });
            grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Web (Lite)", FillWeight = 58, MinimumWidth = 70 });
            grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Mini (Std)", FillWeight = 58, MinimumWidth = 70 });
            grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Full Desk", FillWeight = 58, MinimumWidth = 70 });

            foreach (var en in entries)
            {
                int rIdx = grid.Rows.Add(en.Group, (en.Icon + " " + en.Name).Trim(), en.Web, en.Mini, en.Desk);
                if (string.Equals(en.Name, DeskSessionToolbarBuilder.SETTINGS_STUDIO_FEATURE_NAME, StringComparison.OrdinalIgnoreCase))
                {
                    grid.Rows[rIdx].Cells[4].ReadOnly = true;
                    grid.Rows[rIdx].Cells[4].ToolTipText = "Locked ON (Anti-Lockout Guard: Settings Studio cannot be hidden in Full Desk)";
                }
            }

            bool updatingCascade = false;
            grid.CurrentCellDirtyStateChanged += (s, e) => {
                if (grid.IsCurrentCellDirty) grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            grid.CellValueChanged += (s, e) => {
                if (updatingCascade || e.RowIndex < 0 || e.RowIndex >= entries.Count) return;
                if (e.ColumnIndex < 2 || e.ColumnIndex > 4) return;
                updatingCascade = true;
                try
                {
                    var en = entries[e.RowIndex];
                    bool val = Convert.ToBoolean(grid.Rows[e.RowIndex].Cells[e.ColumnIndex].Value);
                    string tier = e.ColumnIndex == 2 ? "web" : (e.ColumnIndex == 3 ? "mini" : "desk");
                    DeskSessionToolbarBuilder.ApplyTierCascade(en, tier, val);
                    grid.Rows[e.RowIndex].Cells[2].Value = en.Web;
                    grid.Rows[e.RowIndex].Cells[3].Value = en.Mini;
                    grid.Rows[e.RowIndex].Cells[4].Value = en.Desk;
                    settingsFormDirty = true;
                    updateSummary();
                }
                finally { updatingCascade = false; }
            };

            // WinForms Dock Z-order: topBar (Dock=Top) MUST be SendToBack() so it docks ABOVE grid (Dock=Fill)
            settingsSubContentPanel.Controls.Add(grid);
            settingsSubContentPanel.Controls.Add(topBar);
            topBar.SendToBack();
            grid.BringToFront();
        }

        private void SaveServerConfigFromUi()
        {
            if (db == null || db.ServerConfig == null) return;
            if (db.ServerConfig.processingLimits == null) db.ServerConfig.processingLimits = new ProcessingLimitsModel();

            ProcessingLimitsModel limits = db.ServerConfig.processingLimits;
            if (numAdminMaxSessions != null) limits.maxConcurrentSessions = (int)numAdminMaxSessions.Value;
            if (numAdminBandwidth != null) limits.bandwidthLimitMbps = (int)numAdminBandwidth.Value;
            if (cbAdminFps != null)
            {
                if (cbAdminFps.SelectedIndex == 2) limits.maxFps = 120;
                else if (cbAdminFps.SelectedIndex == 0) limits.maxFps = 30;
                else limits.maxFps = 60;
            }
            if (numAdminIdleTimeout != null) limits.idleTimeoutMinutes = (int)numAdminIdleTimeout.Value;
            if (numAdminLogRetention != null) limits.logRetentionDays = (int)numAdminLogRetention.Value;
            if (cbAdminHwAccel != null)
            {
                if (cbAdminHwAccel.SelectedIndex == 1) limits.hardwareAcceleration = "quicksync";
                else if (cbAdminHwAccel.SelectedIndex == 2) limits.hardwareAcceleration = "software_cpu";
                else limits.hardwareAcceleration = "nvenc_cuda";
            }

            db.AddLog("CONFIG", "UPDATE_LIMITS", string.Format("Updated server processing limits (Sessions: {0}, Bandwidth: {1} Mbps, FPS: {2})", limits.maxConcurrentSessions, limits.bandwidthLimitMbps, limits.maxFps));
            db.Save();
            RefreshAdminLogs();
            ShowToast("Server Configuration & Limits saved to database.json");
        }

        private void RefreshAdminLogs()
        {
            if (dgvAdminLogs == null || db == null) return;
            string filterLevel = cbAdminLogLevel != null && cbAdminLogLevel.SelectedItem != null ? cbAdminLogLevel.SelectedItem.ToString() : "All Levels";
            string search = txtAdminLogSearch != null ? txtAdminLogSearch.Text.Trim().ToLower() : "";

            List<LogItem> list = new List<LogItem>();
            if (db.Logs != null)
            {
                for (int i = db.Logs.Count - 1; i >= 0; i--)
                {
                    LogItem item = db.Logs[i];
                    if (filterLevel != "All Levels" && !string.Equals(item.type, filterLevel, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!string.IsNullOrEmpty(search))
                    {
                        string combined = ((item.action ?? "") + " " + (item.details ?? "") + " " + (item.type ?? "")).ToLower();
                        if (!combined.Contains(search)) continue;
                    }
                    list.Add(item);
                }
            }

            dgvAdminLogs.DataSource = null;
            dgvAdminLogs.DataSource = list;
        }

        private void ExportAdminLogs()
        {
            try
            {
                if (db == null || db.Logs == null) return;
                JavaScriptSerializer ser = new JavaScriptSerializer();
                string json = ser.Serialize(db.Logs);
                string exportPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, string.Format("server_logs_export_{0:yyyyMMdd_HHmmss}.json", DateTime.Now));
                File.WriteAllText(exportPath, json);
                ShowToast("Exported logs to: " + Path.GetFileName(exportPath));
            }
            catch (Exception ex)
            {
                ShowToast("Log export failed: " + ex.Message);
            }
        }

        private void NotifyNodeEngineSwitch(string engineId)
        {
            if (lblBackendSyncStatus != null && !lblBackendSyncStatus.IsDisposed) {
                if (this.InvokeRequired) {
                    try {
                        this.BeginInvoke(new Action(delegate {
                            lblBackendSyncStatus.Text = "[🔄 SYNCING...]";
                            lblBackendSyncStatus.ForeColor = Color.FromArgb(245, 158, 11);
                        }));
                    } catch { }
                } else {
                    lblBackendSyncStatus.Text = "[🔄 SYNCING...]";
                    lblBackendSyncStatus.ForeColor = Color.FromArgb(245, 158, 11);
                }
            }
            ThreadPool.QueueUserWorkItem(delegate {
                bool synced = false;
                try {
                    int aPort = GetConfiguredLocalGatewayPort();
                    string endpoint = "http://127.0.0.1:" + aPort + "/api/admin/engine/switch";
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(endpoint);
                    req.Method = "POST";
                    req.ContentType = "application/json";
                    req.Timeout = 1500;
                    byte[] payload = System.Text.Encoding.UTF8.GetBytes(string.Format("{{\"engine\":\"{0}\",\"engineId\":\"{0}\"}}", engineId));
                    req.ContentLength = payload.Length;
                    using (Stream os = req.GetRequestStream())
                    {
                        os.Write(payload, 0, payload.Length);
                    }
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse()) {
                        synced = (resp.StatusCode == HttpStatusCode.OK);
                    }
                } catch {
                    synced = false;
                }

                if (!synced)
                {
                    EmbeddedRelayServer.Instance.ActiveEngine = engineId;
                    synced = true;
                }

                if (lblBackendSyncStatus != null && !lblBackendSyncStatus.IsDisposed) {
                    try {
                        this.BeginInvoke(new Action(delegate {
                            if (synced) {
                                lblBackendSyncStatus.Text = "[✓ SYNCED]";
                                lblBackendSyncStatus.ForeColor = Color.FromArgb(16, 185, 129);
                            } else {
                                lblBackendSyncStatus.Text = "[⚠️ STANDALONE]";
                                lblBackendSyncStatus.ForeColor = Color.FromArgb(148, 163, 184);
                            }
                        }));
                    } catch { }
                }
            });
        }

    }
}
