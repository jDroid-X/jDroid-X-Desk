using System;
using System.IO;
using System.Net;
using System.Reflection;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;
using System.Web.Script.Serialization;

namespace JDroidXDesk.Native
{
    public class UpdateCheckResult
    {
        public bool UpdateAvailable { get; set; }
        public string RemoteVersion { get; set; }
        public string LocalVersion { get; set; }
        public long RemoteFileSize { get; set; }
        public long LocalFileSize { get; set; }
        public string RemoteSha256 { get; set; }
        public string DownloadUrl { get; set; }
        public string ReleaseNotes { get; set; }
        public string ErrorMessage { get; set; }
    }

    // OOPS MVC Model: Parsed remote manifest metadata
    public class UpdateManifestModel
    {
        public string Version { get; set; }
        public string ReleaseDate { get; set; }
        public long ExeSize { get; set; }
        public string Sha256 { get; set; }
        public string ExeUrl { get; set; }
        public string Description { get; set; }
    }

    // OOPS MVC Controller Helper: Resolves manifest & binary URLs across Prd, Dev, Root, and Edge
    internal static class UpdateSourceResolver
    {
        public const string GITHUB_RAW_ROOT = "https://raw.githubusercontent.com/jDroid-X/jDroid-X-Desk/main";
        public const string GITHUB_RAW_DEV = "https://raw.githubusercontent.com/jDroid-X/jDroid-X-Desk/main/jDroid-X-Desk-Dev";
        public const string GITHUB_RAW_PRD = "https://raw.githubusercontent.com/jDroid-X/jDroid-X-Desk/main/jDroid-X-Desk-Prd";
        public const string GITHUB_API_CONTENTS = "https://api.github.com/repos/jDroid-X/jDroid-X-Desk/contents";
        public const string EDGE_BASE_URL = "https://desk.jdroid-x.com";

        public static string NormalizeBaseUrl(string backendUrl)
        {
            if (string.IsNullOrEmpty(backendUrl)) return GITHUB_RAW_DEV;
            string trimmed = backendUrl.Trim().TrimEnd('/');
            if (string.Equals(trimmed, GITHUB_RAW_ROOT, StringComparison.OrdinalIgnoreCase))
                return GITHUB_RAW_DEV;
            return trimmed;
        }

        public static string[] BuildManifestCandidates(string baseUrl, string manifestFile, string cacheBust)
        {
            var list = new System.Collections.Generic.List<string>();
            bool isGithub = baseUrl.IndexOf("githubusercontent.com/jDroid-X/jDroid-X-Desk", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            baseUrl.IndexOf("github.com/jDroid-X/jDroid-X-Desk", StringComparison.OrdinalIgnoreCase) >= 0;

            if (isGithub)
            {
                bool preferDev = baseUrl.IndexOf("/jDroid-X-Desk-Dev", StringComparison.OrdinalIgnoreCase) >= 0;
                string primaryBranch = preferDev ? "jDroid-X-Desk-Dev" : "jDroid-X-Desk-Prd";
                string secondaryBranch = preferDev ? "jDroid-X-Desk-Prd" : "jDroid-X-Desk-Dev";
                string primaryRaw = preferDev ? GITHUB_RAW_DEV : GITHUB_RAW_PRD;
                string secondaryRaw = preferDev ? GITHUB_RAW_PRD : GITHUB_RAW_DEV;

                list.Add(GITHUB_API_CONTENTS + "/" + primaryBranch + "/" + manifestFile + cacheBust);
                list.Add(GITHUB_API_CONTENTS + "/" + secondaryBranch + "/" + manifestFile + cacheBust);
                if (manifestFile != "version.json")
                {
                    list.Add(GITHUB_API_CONTENTS + "/" + primaryBranch + "/version.json" + cacheBust);
                    list.Add(GITHUB_API_CONTENTS + "/" + secondaryBranch + "/version.json" + cacheBust);
                }
                list.Add(primaryRaw + "/" + manifestFile + cacheBust);
                list.Add(secondaryRaw + "/" + manifestFile + cacheBust);
                if (manifestFile != "version.json")
                {
                    list.Add(primaryRaw + "/version.json" + cacheBust);
                    list.Add(secondaryRaw + "/version.json" + cacheBust);
                }
                list.Add(GITHUB_RAW_ROOT + "/version.json" + cacheBust);
            }
            else
            {
                list.Add(baseUrl + "/" + manifestFile + cacheBust);
                if (manifestFile != "version.json") list.Add(baseUrl + "/version.json" + cacheBust);
            }

            list.Add(EDGE_BASE_URL + "/api/version" + cacheBust);
            return list.ToArray();
        }

        public static string[] BuildExeCandidates(string primaryUrl, string baseUrl)
        {
            var list = new System.Collections.Generic.List<string>();
            bool preferDev = !string.IsNullOrEmpty(baseUrl) && baseUrl.IndexOf("/jDroid-X-Desk-Dev", StringComparison.OrdinalIgnoreCase) >= 0;
            string primaryRaw = preferDev ? GITHUB_RAW_DEV : GITHUB_RAW_PRD;
            string secondaryRaw = preferDev ? GITHUB_RAW_PRD : GITHUB_RAW_DEV;

            AddUniqueCandidate(list, primaryUrl);
            if (!string.IsNullOrEmpty(baseUrl)) AddUniqueCandidate(list, baseUrl.TrimEnd('/') + "/jDroid-X-Desk.exe");
            AddUniqueCandidate(list, primaryRaw + "/jDroid-X-Desk.exe");
            AddUniqueCandidate(list, secondaryRaw + "/jDroid-X-Desk.exe");
            AddUniqueCandidate(list, EDGE_BASE_URL + "/api/download-exe");
            return list.ToArray();
        }

        private static void AddUniqueCandidate(System.Collections.Generic.List<string> list, string url)
        {
            if (string.IsNullOrEmpty(url)) return;
            string trimmed = url.Trim();
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i], trimmed, StringComparison.OrdinalIgnoreCase)) return;
            }
            list.Add(trimmed);
        }

        public static UpdateManifestModel ParseManifestJson(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            JavaScriptSerializer jss = new JavaScriptSerializer();
            var dict = jss.Deserialize<System.Collections.Generic.Dictionary<string, object>>(json);
            if (dict == null) return null;

            UpdateManifestModel m = new UpdateManifestModel();
            if (dict.ContainsKey("version") && dict["version"] != null) m.Version = Convert.ToString(dict["version"]);
            if (dict.ContainsKey("description") && dict["description"] != null) m.Description = Convert.ToString(dict["description"]);
            if (dict.ContainsKey("sha256") && dict["sha256"] != null) m.Sha256 = Convert.ToString(dict["sha256"]);
            if (dict.ContainsKey("releaseDate") && dict["releaseDate"] != null) m.ReleaseDate = Convert.ToString(dict["releaseDate"]);
            if (dict.ContainsKey("exeUrl") && dict["exeUrl"] != null) m.ExeUrl = Convert.ToString(dict["exeUrl"]);
            else if (dict.ContainsKey("downloadUrl") && dict["downloadUrl"] != null)
            {
                string dl = Convert.ToString(dict["downloadUrl"]);
                if (!string.IsNullOrEmpty(dl) && dl.StartsWith("/")) m.ExeUrl = EDGE_BASE_URL + dl;
                else m.ExeUrl = dl;
            }
            if (dict.ContainsKey("exeSize") && dict["exeSize"] != null)
            {
                long mSize = 0;
                if (long.TryParse(Convert.ToString(dict["exeSize"]), out mSize) && mSize > 0)
                    m.ExeSize = mSize;
            }
            return m;
        }
    }

    public static class AutoUpdateManager
    {
        public static volatile bool IsUpdatingRestart = false;
        private static readonly object UpdateDownloadLock = new object();
        private const string DEFAULT_SSOT_URL = UpdateSourceResolver.GITHUB_RAW_DEV;

        public static string GetCurrentVersionString()
        {
            try
            {
                return Assembly.GetExecutingAssembly().GetName().Version.ToString();
            }
            catch
            {
                return "2.5.1.7";
            }
        }

        public static UpdateCheckResult CheckForUpdate(string backendUrl = null)
        {
            UpdateCheckResult res = new UpdateCheckResult();
            try
            {
                try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }
                string localExePath = Assembly.GetExecutingAssembly().Location;
                FileInfo fi = new FileInfo(localExePath);
                res.LocalFileSize = fi.Exists ? fi.Length : 0;
                res.LocalVersion = Assembly.GetExecutingAssembly().GetName().Version.ToString();

                string baseUrl = UpdateSourceResolver.NormalizeBaseUrl(backendUrl);
                string cacheBust = "?t=" + DateTime.UtcNow.Ticks.ToString();
                string updateChannel = "stable";
                try
                {
                    var cfgDb = new DatabaseContext();
                    if (cfgDb.Settings != null && cfgDb.Settings.general != null && !string.IsNullOrEmpty(cfgDb.Settings.general.updateChannel))
                        updateChannel = cfgDb.Settings.general.updateChannel.Trim().ToLowerInvariant();
                }
                catch { }
                string manifestFile = (updateChannel == "beta") ? "version-beta.json" : "version.json";
                res.DownloadUrl = baseUrl + "/jDroid-X-Desk.exe";

                long remoteSize = 0;
                string remoteVer = null;
                string notes = null;
                string remoteSha = null;
                string remoteReleaseDate = null;

                // 1. Resolve version manifest across GitHub Contents API (Prd/Dev), Raw (Prd/Dev/Root), and Edge /api/version
                string manifestErr = null;
                string[] manifestCandidates = UpdateSourceResolver.BuildManifestCandidates(baseUrl, manifestFile, cacheBust);
                foreach (string candidateUrl in manifestCandidates)
                {
                    try
                    {
                        using (WebClient wc = new WebClient())
                        {
                            wc.Headers[HttpRequestHeader.UserAgent] = "jDroid-X-Desk-Client";
                            if (candidateUrl.IndexOf("api.github.com/", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                wc.Headers[HttpRequestHeader.Accept] = "application/vnd.github.v3.raw";
                            }
                            string json = wc.DownloadString(candidateUrl);
                            UpdateManifestModel manifest = UpdateSourceResolver.ParseManifestJson(json);
                            if (manifest != null && (!string.IsNullOrEmpty(manifest.Version) || manifest.ExeSize > 0))
                            {
                                remoteVer = manifest.Version;
                                notes = manifest.Description;
                                remoteSha = manifest.Sha256;
                                remoteReleaseDate = manifest.ReleaseDate;
                                if (!string.IsNullOrEmpty(manifest.ExeUrl)) res.DownloadUrl = manifest.ExeUrl;
                                if (manifest.ExeSize > 0) remoteSize = manifest.ExeSize;
                                manifestErr = null;
                                break;
                            }
                        }
                    }
                    catch (Exception exM)
                    {
                        manifestErr = exM.Message;
                    }
                }

                // 2. Verify reachable EXE download URL with fallback across Prd -> Dev -> Edge /api/download-exe
                string headErr = null;
                string[] exeCandidates = UpdateSourceResolver.BuildExeCandidates(res.DownloadUrl, baseUrl);
                foreach (string exeUrl in exeCandidates)
                {
                    try
                    {
                        HttpWebRequest req = (HttpWebRequest)WebRequest.Create(exeUrl);
                        req.Method = "HEAD";
                        req.UserAgent = "jDroid-X-Desk-Client";
                        req.Timeout = 5000;
                        using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                        {
                            res.DownloadUrl = exeUrl;
                            if (remoteSize <= 0 && resp.ContentLength > 0) remoteSize = resp.ContentLength;
                            headErr = null;
                            break;
                        }
                    }
                    catch (Exception exH)
                    {
                        headErr = exH.Message;
                    }
                }

                if (string.IsNullOrEmpty(remoteVer) && remoteSize <= 0)
                {
                    res.ErrorMessage = !string.IsNullOrEmpty(headErr) ? headErr : (!string.IsNullOrEmpty(manifestErr) ? manifestErr : "Unable to reach update server.");
                    res.UpdateAvailable = false;
                    return res;
                }

                res.RemoteFileSize = remoteSize;
                res.RemoteVersion = !string.IsNullOrEmpty(remoteVer) ? remoteVer : "2.5.0.0";
                res.RemoteSha256 = !string.IsNullOrEmpty(remoteSha) ? remoteSha.Trim().ToLowerInvariant() : null;
                res.ReleaseNotes = notes;

                // Cryptographic & version comparison via shared SSOT helper
                res.UpdateAvailable = IsRemoteBuildNewer(
                    res.LocalVersion, res.LocalFileSize, fi.Exists ? fi.LastWriteTimeUtc : DateTime.MinValue, localExePath,
                    res.RemoteVersion, remoteSize, remoteReleaseDate, res.RemoteSha256,
                    true, false);
            }
            catch (Exception ex)
            {
                res.ErrorMessage = ex.Message;
                res.UpdateAvailable = false;
            }

            return res;
        }

        public static void CheckForUpdatesInteractive(IWin32Window owner, string backendUrl, bool silentIfNoUpdate)
        {
            ThreadPool.QueueUserWorkItem(delegate {
                UpdateCheckResult res = CheckForUpdate(backendUrl);
                Control parent = owner as Control;
                if (parent == null || !parent.IsHandleCreated || parent.IsDisposed)
                {
                    if (Application.OpenForms.Count > 0)
                    {
                        parent = Application.OpenForms[0];
                        owner = parent;
                    }
                }

                Action showUi = new Action(delegate {
                        if (res.UpdateAvailable)
                        {
                            string msg = string.Format(
                                "An updated version of jDroid-X-Desk is available!\n\n" +
                                "• Current Local Size: {0:N0} bytes (v{1})\n" +
                                "• Remote Latest Size: {2:N0} bytes (v{3})\n" +
                                "{4}\n" +
                                "Would you like to download and install this update now?",
                                res.LocalFileSize, res.LocalVersion,
                                res.RemoteFileSize, res.RemoteVersion,
                                !string.IsNullOrEmpty(res.ReleaseNotes) ? "• Details: " + res.ReleaseNotes + "\n" : ""
                            );

                            DialogResult dr = (parent != null && parent.IsHandleCreated && !parent.IsDisposed)
                                ? MessageBox.Show(owner, msg, "jDroid-X-Desk Auto-Updater", MessageBoxButtons.YesNo, MessageBoxIcon.Information)
                                : MessageBox.Show(msg, "jDroid-X-Desk Auto-Updater", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                            if (dr == DialogResult.Yes)
                            {
                                string modeArg = "--desk";
                                if (parent is MiniDeskForm || (MainForm.ActiveMiniForm != null && !MainForm.ActiveMiniForm.IsDisposed && MainForm.ActiveMiniForm.Visible))
                                    modeArg = "--mini";
                                else if (MainForm.IsHeadlessMode || (parent != null && !parent.Visible))
                                    modeArg = "--tray";
                                PerformDownloadAndApply(owner, res.DownloadUrl, res.RemoteSha256, res.RemoteFileSize, modeArg);
                            }
                        }
                        else
                        {
                            if (!silentIfNoUpdate)
                            {
                                if (!string.IsNullOrEmpty(res.ErrorMessage))
                                {
                                    string errText = string.Format("Could not verify updates at this time:\n{0}\n\nPlease verify internet connectivity.", res.ErrorMessage);
                                    if (parent != null && parent.IsHandleCreated && !parent.IsDisposed)
                                        MessageBox.Show(owner, errText, "Update Check Notice", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                                    else
                                        MessageBox.Show(errText, "Update Check Notice", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                                }
                                else
                                {
                                    string okText = string.Format("Your jDroid-X-Desk is up-to-date!\n\nLocal Version: {0}\nExecutable Size: {1:N0} bytes\nRemote Status: Verified matching SSOT release.", res.LocalVersion, res.LocalFileSize);
                                    if (parent != null && parent.IsHandleCreated && !parent.IsDisposed)
                                        MessageBox.Show(owner, okText, "jDroid-X-Desk Up to Date", MessageBoxButtons.OK, MessageBoxIcon.Information);
                                    else
                                        MessageBox.Show(okText, "jDroid-X-Desk Up to Date", MessageBoxButtons.OK, MessageBoxIcon.Information);
                                }
                            }
                        }
                });

                if (parent != null && parent.IsHandleCreated && !parent.IsDisposed)
                {
                    parent.BeginInvoke(showUi);
                }
                else
                {
                    showUi();
                }
            });
        }

        public static void PerformDownloadAndApply(IWin32Window owner, string downloadUrl)
        {
            PerformDownloadAndApply(owner, downloadUrl, null, 0, "--desk");
        }

        public static void PerformDownloadAndApply(IWin32Window owner, string downloadUrl, string expectedSha256, long expectedSize, string launchModeArg = "--desk")
        {
            try
            {
                string currentExe = Assembly.GetExecutingAssembly().Location;
                string tempUpdateFile = currentExe + ".update";

                Form progressForm = new Form();
                progressForm.Text = "Downloading jDroid-X-Desk Update...";
                progressForm.Size = new System.Drawing.Size(420, 150);
                progressForm.StartPosition = FormStartPosition.CenterParent;
                progressForm.FormBorderStyle = FormBorderStyle.FixedDialog;
                progressForm.MaximizeBox = false;
                progressForm.MinimizeBox = false;

                ProgressBar pBar = new ProgressBar { Location = new System.Drawing.Point(24, 30), Size = new System.Drawing.Size(356, 24), Minimum = 0, Maximum = 100 };
                Label lblStatus = new Label { Text = "Connecting to SSOT repository...", Location = new System.Drawing.Point(24, 62), AutoSize = true };
                progressForm.Controls.Add(pBar);
                progressForm.Controls.Add(lblStatus);

                WebClient client = new WebClient();
                client.Headers[HttpRequestHeader.UserAgent] = "jDroid-X-Desk-Client";

                client.DownloadProgressChanged += (s, e) => {
                    pBar.Value = e.ProgressPercentage;
                    lblStatus.Text = string.Format("Downloaded {0:N0} KB / {1:N0} KB ({2}%)", e.BytesReceived / 1024, e.TotalBytesToReceive / 1024, e.ProgressPercentage);
                };

                client.DownloadFileCompleted += (s, e) => {
                    if (e.Error != null)
                    {
                        progressForm.Close();
                        MessageBox.Show(owner, "Update download failed: " + e.Error.Message, "Update Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }

                    string verifyErr;
                    if (!VerifyDownloadedUpdate(tempUpdateFile, expectedSize, expectedSha256, out verifyErr))
                    {
                        try { if (File.Exists(tempUpdateFile)) File.Delete(tempUpdateFile); } catch { }
                        progressForm.Close();
                        MessageBox.Show(owner, (verifyErr ?? "Downloaded binary verification failed.") + " Update aborted.", "Update Verification Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }

                    progressForm.Close();

                    // Generate self-updater script and restart preserving active mode
                    ApplyUpdateAndRestart(currentExe, tempUpdateFile, launchModeArg);
                };

                progressForm.Shown += (s, e) => {
                    try { client.DownloadFileAsync(new Uri(downloadUrl), tempUpdateFile); }
                    catch (Exception ex)
                    {
                        progressForm.Close();
                        MessageBox.Show(owner, "Failed to start download: " + ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                };

                progressForm.ShowDialog(owner);
            }
            catch (Exception ex)
            {
                MessageBox.Show(owner, "Update error: " + ex.Message, "Auto-Update Failure", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        public static void CleanupUpdateArtifacts(string targetExePath = null)
        {
            try
            {
                string exe = !string.IsNullOrEmpty(targetExePath) ? targetExePath : Assembly.GetExecutingAssembly().Location;
                if (string.IsNullOrEmpty(exe)) return;
                string bakFile = exe + ".bak";
                string updFile = exe + ".update";
                if (File.Exists(bakFile)) { try { File.Delete(bakFile); } catch { } }
                if (File.Exists(updFile)) { try { File.Delete(updFile); } catch { } }
            }
            catch { }
        }

        public static string GetCurrentLaunchModeArg(bool isHeadless, bool isTrayOnly, bool isMiniVisible)
        {
            if (isHeadless || isTrayOnly) return "--tray";
            if (isMiniVisible) return "--mini";
            return "--desk";
        }

        public static bool VerifyDownloadedUpdate(string filePath, long expectedSize, string expectedSha256, out string errorMsg)
        {
            errorMsg = null;
            try
            {
                if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
                {
                    errorMsg = "Downloaded update file not found.";
                    return false;
                }

                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    if (fs.Length < 50000 || fs.ReadByte() != 'M' || fs.ReadByte() != 'Z')
                    {
                        errorMsg = "Downloaded binary verification failed (invalid PE/MZ header).";
                        return false;
                    }
                    if (expectedSize > 50000 && fs.Length != expectedSize)
                    {
                        errorMsg = string.Format("Downloaded binary size mismatch (got {0:N0}, expected {1:N0}).", fs.Length, expectedSize);
                        return false;
                    }
                    if (!string.IsNullOrEmpty(expectedSha256))
                    {
                        fs.Position = 0;
                        using (var sha = System.Security.Cryptography.SHA256.Create())
                        {
                            byte[] hash = sha.ComputeHash(fs);
                            string actualHex = BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
                            if (!string.Equals(actualHex, expectedSha256.Trim(), StringComparison.OrdinalIgnoreCase))
                            {
                                errorMsg = "Downloaded binary SHA-256 checksum mismatch.";
                                return false;
                            }
                        }
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                errorMsg = "Verification error: " + ex.Message;
                return false;
            }
        }

        public static bool DownloadUpdatePackage(string downloadUrl, string targetUpdateFile, long expectedSize, string expectedSha256, out string errorMsg)
        {
            errorMsg = null;
            lock (UpdateDownloadLock)
            {
                try
                {
                    try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }
                    string dir = Path.GetDirectoryName(targetUpdateFile);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                    if (File.Exists(targetUpdateFile)) { try { File.Delete(targetUpdateFile); } catch { } }

                    using (WebClient wc = new WebClient())
                    {
                        wc.Headers[HttpRequestHeader.UserAgent] = "jDroid-X-Desk-Client";
                        wc.DownloadFile(downloadUrl, targetUpdateFile);
                    }

                    if (!VerifyDownloadedUpdate(targetUpdateFile, expectedSize, expectedSha256, out errorMsg))
                    {
                        try { if (File.Exists(targetUpdateFile)) File.Delete(targetUpdateFile); } catch { }
                        return false;
                    }
                    return true;
                }
                catch (Exception ex)
                {
                    errorMsg = ex.Message;
                    try { if (File.Exists(targetUpdateFile)) File.Delete(targetUpdateFile); } catch { }
                    return false;
                }
            }
        }

        public static void ApplyUpdateAndRestart(string targetExe, string updateFile, bool preserveTray = false)
        {
            ApplyUpdateAndRestart(targetExe, updateFile, preserveTray ? "--tray" : "--desk");
        }

        public static void ApplyUpdateAndRestart(string targetExe, string updateFile, string launchModeArg)
        {
            try
            {
                IsUpdatingRestart = true;
                int currentPid = Process.GetCurrentProcess().Id;
                string scriptPath = Path.Combine(Path.GetTempPath(), "jdroid_update_" + Guid.NewGuid().ToString("N") + ".bat");
                string bakFile = targetExe + ".bak";
                string targetDir = Path.GetDirectoryName(targetExe) ?? AppDomain.CurrentDomain.BaseDirectory;
                string escapedTargetForPs = targetExe.Replace("'", "''");
                string launchArgs = string.IsNullOrEmpty(launchModeArg) ? "" : (" " + launchModeArg.Trim());

                string batCode = "@echo off\r\n" +
                                 "set PID=" + currentPid + "\r\n" +
                                 "set TARGET=\"" + targetExe + "\"\r\n" +
                                 "set TARGET_DIR=\"" + targetDir.TrimEnd('\\') + "\"\r\n" +
                                 "set UPDATE=\"" + updateFile + "\"\r\n" +
                                 "set BAK=\"" + bakFile + "\"\r\n" +
                                 "set /a TRIES=0\r\n" +
                                 ":wait_loop\r\n" +
                                 "set /a TRIES+=1\r\n" +
                                 "tasklist /fi \"IMAGENAME eq jDroid-X-Desk.exe\" 2>nul | find /i \"jDroid-X-Desk.exe\" >nul\r\n" +
                                 "if %ERRORLEVEL% equ 0 (\r\n" +
                                 "    if %TRIES% lss 15 (\r\n" +
                                 "        timeout /t 1 /nobreak >nul\r\n" +
                                 "        goto wait_loop\r\n" +
                                 "    )\r\n" +
                                 "    taskkill /F /IM jDroid-X-Desk.exe >nul 2>&1\r\n" +
                                 "    timeout /t 1 /nobreak >nul\r\n" +
                                 ")\r\n" +
                                 "if exist %BAK% del /f /q %BAK% >nul 2>&1\r\n" +
                                 "move /y %TARGET% %BAK% >nul 2>&1\r\n" +
                                 "move /y %UPDATE% %TARGET% >nul 2>&1\r\n" +
                                 "if errorlevel 1 (\r\n" +
                                 "    copy /y %UPDATE% %TARGET% >nul 2>&1\r\n" +
                                 "    if errorlevel 1 (\r\n" +
                                 "        if not exist %TARGET% if exist %BAK% move /y %BAK% %TARGET% >nul 2>&1\r\n" +
                                 "        goto restart_only\r\n" +
                                 "    )\r\n" +
                                 "    del /f /q %UPDATE% >nul 2>&1\r\n" +
                                 ")\r\n" +
                                 "if exist %BAK% del /f /q %BAK% >nul 2>&1\r\n" +
                                 ":restart_only\r\n" +
                                 "powershell -NoProfile -ExecutionPolicy Bypass -Command \"Unblock-File -LiteralPath '" + escapedTargetForPs + "' -ErrorAction SilentlyContinue\"\r\n" +
                                 "start \"\" /D %TARGET_DIR% %TARGET%" + launchArgs + "\r\n" +
                                 "del \"%~f0\" 2>nul\r\n" +
                                 "exit\r\n";

                File.WriteAllText(scriptPath, batCode);

                ProcessStartInfo psi = new ProcessStartInfo(scriptPath);
                psi.CreateNoWindow = true;
                psi.UseShellExecute = true;
                Process.Start(psi);

                Application.Exit();
            }
            catch { }
        }

        public static string ComputeFileSha256(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return null;
            try
            {
                using (var sha = System.Security.Cryptography.SHA256.Create())
                using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    byte[] h = sha.ComputeHash(fs);
                    return BitConverter.ToString(h).Replace("-", "").ToLowerInvariant();
                }
            }
            catch { return null; }
        }

        public static bool IsRemoteBuildNewer(
            string localVersionStr, long localExeSize, DateTime localBuildUtc, string localExePath,
            string remoteVersionStr, long remoteExeSize, string remoteTimestampOrDateStr, string remoteSha256,
            bool requireShaForSameVersion, bool requireUtcSecondPrecision)
        {
            if (!string.IsNullOrEmpty(remoteSha256) && !string.IsNullOrEmpty(localExePath))
            {
                string localHex = ComputeFileSha256(localExePath);
                if (!string.IsNullOrEmpty(localHex) &&
                    string.Equals(remoteSha256.Trim(), localHex, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            try
            {
                Version locV = !string.IsNullOrEmpty(localVersionStr) ? new Version(localVersionStr.Trim()) : null;
                Version remV = !string.IsNullOrEmpty(remoteVersionStr) ? new Version(remoteVersionStr.Trim()) : null;

                if (remV != null && locV != null)
                {
                    if (remV > locV)
                    {
                        if (remoteExeSize > 50000 && localExeSize > 50000 && remoteExeSize == localExeSize)
                            return false;
                        return true;
                    }

                    if (remV == locV && remoteExeSize > 50000 && Math.Abs(remoteExeSize - localExeSize) >= (requireUtcSecondPrecision ? 1024 : 1))
                    {
                        if (requireShaForSameVersion && string.IsNullOrEmpty(remoteSha256)) return false;
                        DateTime remDt;
                        if (!string.IsNullOrEmpty(remoteTimestampOrDateStr) &&
                            DateTime.TryParse(remoteTimestampOrDateStr, null, System.Globalization.DateTimeStyles.RoundtripKind, out remDt))
                        {
                            if (requireUtcSecondPrecision)
                                return remDt.ToUniversalTime() > localBuildUtc.AddSeconds(60);
                            return remDt.Date > localBuildUtc.Date;
                        }
                        return false;
                    }
                    return false;
                }
            }
            catch { }

            return !requireUtcSecondPrecision && remoteExeSize > 50000 && remoteExeSize > localExeSize;
        }
    }
}
