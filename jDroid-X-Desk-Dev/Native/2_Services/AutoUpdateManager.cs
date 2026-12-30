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

    public static class AutoUpdateManager
    {
        public static volatile bool IsUpdatingRestart = false;
        private const string DEFAULT_SSOT_URL = "https://raw.githubusercontent.com/jDroid-X/jDroid-X-Desk/main/jDroid-X-Desk-Dev";
        private const string DEFAULT_EXE_URL = "https://raw.githubusercontent.com/jDroid-X/jDroid-X-Desk/main/jDroid-X-Desk-Dev/jDroid-X-Desk.exe";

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

                string baseUrl = !string.IsNullOrEmpty(backendUrl) ? backendUrl.TrimEnd('/') : DEFAULT_SSOT_URL;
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
                string versionManifestUrl = baseUrl + "/" + manifestFile + cacheBust;
                string fallbackManifestUrl = baseUrl + "/version.json" + cacheBust;
                string exeDownloadUrl = baseUrl + "/jDroid-X-Desk.exe";
                res.DownloadUrl = exeDownloadUrl;

                long remoteSize = 0;
                string remoteVer = null;
                string notes = null;
                string remoteSha = null;
                string remoteReleaseDate = null;

                // 1. Try reading version manifest (prefer GitHub Contents API for 0s CDN cache, fallback to raw URL / stable version.json)
                string manifestErr = null;
                string json = null;
                try
                {
                    if (baseUrl.Contains("raw.githubusercontent.com/jDroid-X/jDroid-X-Desk"))
                    {
                        using (WebClient apiWc = new WebClient())
                        {
                            apiWc.Headers[HttpRequestHeader.UserAgent] = "jDroid-X-Desk-Client";
                            apiWc.Headers[HttpRequestHeader.Accept] = "application/vnd.github.v3.raw";
                            try
                            {
                                json = apiWc.DownloadString("https://api.github.com/repos/jDroid-X/jDroid-X-Desk/contents/jDroid-X-Desk-Dev/" + manifestFile + cacheBust);
                            }
                            catch
                            {
                                if (manifestFile != "version.json")
                                    json = apiWc.DownloadString("https://api.github.com/repos/jDroid-X/jDroid-X-Desk/contents/jDroid-X-Desk-Dev/version.json" + cacheBust);
                                else throw;
                            }
                        }
                    }
                }
                catch { json = null; }

                try
                {
                    if (string.IsNullOrEmpty(json))
                    {
                        using (WebClient wc = new WebClient())
                        {
                            wc.Headers[HttpRequestHeader.UserAgent] = "jDroid-X-Desk-Client";
                            try { json = wc.DownloadString(versionManifestUrl); }
                            catch
                            {
                                if (manifestFile != "version.json") json = wc.DownloadString(fallbackManifestUrl);
                                else
                                {
                                    // Fallback to live Desk Edge /api/version when GitHub returns 404 or is unreachable
                                    json = wc.DownloadString("https://desk.jdroid-x.com/api/version" + cacheBust);
                                }
                            }
                        }
                    }
                    if (!string.IsNullOrEmpty(json))
                    {
                        JavaScriptSerializer jss = new JavaScriptSerializer();
                        var dict = jss.Deserialize<System.Collections.Generic.Dictionary<string, object>>(json);
                        if (dict.ContainsKey("version")) remoteVer = Convert.ToString(dict["version"]);
                        if (dict.ContainsKey("description")) notes = Convert.ToString(dict["description"]);
                        if (dict.ContainsKey("exeUrl")) res.DownloadUrl = Convert.ToString(dict["exeUrl"]);
                        if (dict.ContainsKey("sha256")) remoteSha = Convert.ToString(dict["sha256"]);
                        if (dict.ContainsKey("releaseDate")) remoteReleaseDate = Convert.ToString(dict["releaseDate"]);
                        if (dict.ContainsKey("exeSize") && dict["exeSize"] != null)
                        {
                            long mSize = 0;
                            if (long.TryParse(Convert.ToString(dict["exeSize"]), out mSize) && mSize > 0)
                                remoteSize = mSize;
                        }
                    }
                }
                catch (Exception exM) { manifestErr = exM.Message; }

                // 2. Query HTTP HEAD on the remote EXE to check Content-Length
                string headErr = null;
                try
                {
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(res.DownloadUrl);
                    req.Method = "HEAD";
                    req.UserAgent = "jDroid-X-Desk-Client";
                    req.Timeout = 5000;
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    {
                        if (remoteSize <= 0 && resp.ContentLength > 0) remoteSize = resp.ContentLength;
                    }
                }
                catch (Exception exH) { headErr = exH.Message; }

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

                // Cryptographic validation: If remoteSha matches local binary hash, NO update needed!
                if (!string.IsNullOrEmpty(remoteSha) && File.Exists(localExePath))
                {
                    try
                    {
                        using (var sha = System.Security.Cryptography.SHA256.Create())
                        using (var fs = File.OpenRead(localExePath))
                        {
                            byte[] h = sha.ComputeHash(fs);
                            string localHex = BitConverter.ToString(h).Replace("-", "").ToLowerInvariant();
                            if (string.Equals(remoteSha.Trim(), localHex, StringComparison.OrdinalIgnoreCase))
                            {
                                res.UpdateAvailable = false;
                                return res;
                            }
                        }
                    }
                    catch { }
                }

                // Anti-Downgrade & Cryptographic Build Verification
                // Guard: Do not prompt if remote and local binaries are the same size and hash!
                bool isVersionNewer = false;
                bool isSameVersionDifferentSize = false;
                try
                {
                    Version locV = new Version(res.LocalVersion);
                    Version remV = new Version(res.RemoteVersion);

                    if (remV > locV)
                    {
                        // If sizes are identical and > 50KB, check if this is actually the same binary image
                        if (remoteSize > 50000 && res.LocalFileSize > 50000 && remoteSize == res.LocalFileSize)
                        {
                            isVersionNewer = false; // Identical byte size indicates same compiled release
                        }
                        else
                        {
                            isVersionNewer = true;
                        }
                    }
                    else if (remV == locV && remoteSize > 50000 && remoteSize != res.LocalFileSize)
                    {
                        // Same version string: only prompt if remote releaseDate is strictly newer than local binary write date
                        // (prevents newer local/dev builds from being asked to "resync/downgrade" to an older manifest)
                        DateTime remDate;
                        bool remoteIsNewer = false;
                        if (!string.IsNullOrEmpty(remoteReleaseDate) && DateTime.TryParse(remoteReleaseDate, out remDate))
                        {
                            DateTime localDate = fi.Exists ? fi.LastWriteTimeUtc.Date : DateTime.MinValue;
                            if (remDate.Date > localDate) remoteIsNewer = true;
                        }
                        if (remoteIsNewer && !string.IsNullOrEmpty(res.RemoteSha256))
                        {
                            isSameVersionDifferentSize = true;
                        }
                    }
                }
                catch
                {
                    if (remoteSize > 50000 && remoteSize > res.LocalFileSize)
                        isVersionNewer = true;
                }

                if (isVersionNewer || isSameVersionDifferentSize)
                {
                    res.UpdateAvailable = true;
                }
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
                                PerformDownloadAndApply(owner, res.DownloadUrl, res.RemoteSha256, res.RemoteFileSize);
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
            PerformDownloadAndApply(owner, downloadUrl, null, 0);
        }

        public static void PerformDownloadAndApply(IWin32Window owner, string downloadUrl, string expectedSha256, long expectedSize)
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

                    // Generate self-updater script and restart
                    LaunchUpdateBatchAndExit(currentExe, tempUpdateFile);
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
                string launchArgs = string.IsNullOrEmpty(launchModeArg) ? "" : (" " + launchModeArg.Trim());

                string batCode = "@echo off\r\n" +
                                 "set PID=" + currentPid + "\r\n" +
                                 "set TARGET=\"" + targetExe + "\"\r\n" +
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
                                 "powershell -NoProfile -ExecutionPolicy Bypass -Command \"Unblock-File -Path %TARGET% -ErrorAction SilentlyContinue\"\r\n" +
                                 "start \"\" %TARGET%" + launchArgs + "\r\n" +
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

        private static void LaunchUpdateBatchAndExit(string targetExe, string updateFile)
        {
            ApplyUpdateAndRestart(targetExe, updateFile, "--desk");
        }
    }
}
