using System;
using System.IO;
using System.Diagnostics;
using System.Reflection;
using System.Collections.Generic;
using Microsoft.Win32;

namespace JDroidXDesk.Native
{
    public static class InstallationManager
    {
        public static string GetStandardInstallDirectory()
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(localAppData, "Programs", "jDroid-X-Desk");
        }

        public static bool IsRunningFromStandardDirectory()
        {
            try
            {
                string currentExe = Assembly.GetExecutingAssembly().Location;
                string standardDir = GetStandardInstallDirectory();
                return currentExe.StartsWith(standardDir, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        public static bool IsDevWorkspaceDirectory()
        {
            try
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                return File.Exists(Path.Combine(baseDir, "compile_native.bat")) ||
                       File.Exists(Path.Combine(baseDir, "Native", "5_Forms", "MainForm.cs"));
            }
            catch
            {
                return false;
            }
        }

        public static bool ExtractEmbeddedResource(string resourceIdentifier, string targetFilePath, bool overwrite = true)
        {
            try
            {
                if (File.Exists(targetFilePath) && !overwrite) return true;

                string dir = Path.GetDirectoryName(targetFilePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                Assembly asm = Assembly.GetExecutingAssembly();
                string[] allNames = asm.GetManifestResourceNames();
                string match = null;

                foreach (string n in allNames)
                {
                    if (n.Equals(resourceIdentifier, StringComparison.OrdinalIgnoreCase) ||
                        n.EndsWith(resourceIdentifier, StringComparison.OrdinalIgnoreCase))
                    {
                        match = n;
                        break;
                    }
                }

                if (string.IsNullOrEmpty(match)) return false;

                using (Stream s = asm.GetManifestResourceStream(match))
                {
                    if (s == null) return false;
                    using (FileStream fs = new FileStream(targetFilePath, FileMode.Create, FileAccess.Write))
                    {
                        s.CopyTo(fs);
                    }
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static void EnsureEssentialFiles(string targetDir)
        {
            try
            {
                if (!Directory.Exists(targetDir)) Directory.CreateDirectory(targetDir);
                string targetAssets = Path.Combine(targetDir, "assets");
                string targetScripts = Path.Combine(targetDir, "scripts");
                string targetConfig = Path.Combine(targetDir, "config");
                if (!Directory.Exists(targetAssets)) Directory.CreateDirectory(targetAssets);
                if (!Directory.Exists(targetScripts)) Directory.CreateDirectory(targetScripts);
                if (!Directory.Exists(targetConfig)) Directory.CreateDirectory(targetConfig);

                Dictionary<string, string> map = new Dictionary<string, string>
                {
                    { Path.Combine(targetDir, "database.json"), "database.json" },
                    { Path.Combine(targetDir, "version.json"), "version.json" },
                    { Path.Combine(targetConfig, "tier-features-registry.json"), "config.tier-features-registry.json" },
                    { Path.Combine(targetDir, "colab_relay_server.py"), "colab_relay_server.py" },
                    { Path.Combine(targetDir, "jDroid-X-Enterprise.cer"), "jDroid_X_Enterprise.cer" },
                    { Path.Combine(targetDir, "jDroid-X-Desk.exe.config"), "jDroid_X_Desk.exe.config" },
                    { Path.Combine(targetDir, "app.manifest"), "app.manifest" },
                    { Path.Combine(targetAssets, "app.ico"), "assets.app.ico" },
                    { Path.Combine(targetAssets, "jdroidxlogo_trans.png"), "assets.jdroidxlogo_trans.png" },
                    { Path.Combine(targetAssets, "jdroid-x-desk-presentation.png"), "assets.jdroid_x_desk_presentation.png" },
                    { Path.Combine(targetScripts, "configure-smart-app-control.bat"), "configure_smart_app_control.bat" },
                    { Path.Combine(targetScripts, "trust-root-cert.bat"), "trust_root_cert.bat" },
                    { Path.Combine(targetDir, "TRUST_ENTERPRISE_CERT_AS_ADMIN.bat"), "TRUST_ENTERPRISE_CERT_AS_ADMIN.bat" }
                };

                foreach (KeyValuePair<string, string> kvp in map)
                {
                    if (!File.Exists(kvp.Key))
                    {
                        ExtractEmbeddedResource(kvp.Value, kvp.Key, false);
                    }
                }
                EnsureDesktopShortcut();
            }
            catch { }
        }

        public static void EnsureDesktopShortcut()
        {
            try
            {
                string installDir = GetStandardInstallDirectory();
                string installExe = Path.Combine(installDir, "jDroid-X-Desk.exe");
                string currentExe = Assembly.GetExecutingAssembly().Location;
                // Keep desktop shortcut bound to the active dev workspace binary when running from workspace,
                // eliminating dual-binary mismatches against older AppData copies.
                string targetExe = (IsDevWorkspaceDirectory() || !File.Exists(installExe)) ? currentExe : installExe;
                string workDir = Path.GetDirectoryName(targetExe);
                if (string.IsNullOrEmpty(targetExe) || !File.Exists(targetExe)) return;

                string[] desktopDirs = new string[] {
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
                };
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string d in desktopDirs)
                {
                    if (string.IsNullOrEmpty(d) || !Directory.Exists(d) || !seen.Add(d)) continue;
                    string lnkPath = Path.Combine(d, "jDroid-X-Desk.lnk");
                    if (!File.Exists(lnkPath) || IsDevWorkspaceDirectory())
                    {
                        CreateWindowsShortcut(lnkPath, targetExe, workDir, "jDroid-X-Desk Enterprise Remote Desktop Console");
                    }
                }
            }
            catch { }
        }

        public static bool InstallToStandardDirectory(out string error)
        {
            error = null;
            try
            {
                string targetDir = GetStandardInstallDirectory();
                string sourceDir = AppDomain.CurrentDomain.BaseDirectory;
                string currentExe = Assembly.GetExecutingAssembly().Location;

                if (!Directory.Exists(targetDir))
                {
                    Directory.CreateDirectory(targetDir);
                }

                string targetAssets = Path.Combine(targetDir, "assets");
                if (!Directory.Exists(targetAssets)) Directory.CreateDirectory(targetAssets);
                string targetScripts = Path.Combine(targetDir, "scripts");
                if (!Directory.Exists(targetScripts)) Directory.CreateDirectory(targetScripts);

                // Terminate any old running instances in target directory to prevent file locking
                try
                {
                    Process[] existing = Process.GetProcessesByName("jDroid-X-Desk");
                    int myPid = Process.GetCurrentProcess().Id;
                    foreach (Process p in existing)
                    {
                        if (p.Id != myPid)
                        {
                            try
                            {
                                string pPath = p.MainModule != null ? p.MainModule.FileName : null;
                                if (!string.IsNullOrEmpty(pPath) && pPath.StartsWith(targetDir, StringComparison.OrdinalIgnoreCase))
                                {
                                    p.Kill();
                                    p.WaitForExit(2000);
                                }
                            }
                            catch { }
                        }
                    }
                }
                catch { }

                // 1. Copy Primary Executable
                string targetExe = Path.Combine(targetDir, "jDroid-X-Desk.exe");
                if (!string.Equals(currentExe, targetExe, StringComparison.OrdinalIgnoreCase))
                {
                    File.Copy(currentExe, targetExe, true);
                }

                // 2. Deploy all core files from source if present, else extract from embedded resources
                Dictionary<string, string> filesToDeploy = new Dictionary<string, string>
                {
                    { "database.json", "database.json" },
                    { "version.json", "version.json" },
                    { Path.Combine("config", "tier-features-registry.json"), "config.tier-features-registry.json" },
                    { "colab_relay_server.py", "colab_relay_server.py" },
                    { "jDroid-X-Enterprise.cer", "jDroid_X_Enterprise.cer" },
                    { "jDroid-X-Desk.exe.config", "jDroid_X_Desk.exe.config" },
                    { "app.manifest", "app.manifest" },
                    { Path.Combine("assets", "app.ico"), "assets.app.ico" },
                    { Path.Combine("assets", "jdroidxlogo_trans.png"), "assets.jdroidxlogo_trans.png" },
                    { Path.Combine("assets", "jdroid-x-desk-presentation.png"), "assets.jdroid_x_desk_presentation.png" },
                    { Path.Combine("scripts", "configure-smart-app-control.bat"), "configure_smart_app_control.bat" },
                    { Path.Combine("scripts", "trust-root-cert.bat"), "trust_root_cert.bat" },
                    { "TRUST_ENTERPRISE_CERT_AS_ADMIN.bat", "TRUST_ENTERPRISE_CERT_AS_ADMIN.bat" }
                };

                foreach (KeyValuePair<string, string> item in filesToDeploy)
                {
                    string srcPath = Path.Combine(sourceDir, item.Key);
                    string dstPath = Path.Combine(targetDir, item.Key);

                    // Preserve existing database.json if already populated with user data
                    if (item.Key == "database.json" && File.Exists(dstPath))
                    {
                        continue;
                    }

                    if (File.Exists(srcPath) && !string.Equals(srcPath, dstPath, StringComparison.OrdinalIgnoreCase))
                    {
                        string pDir = Path.GetDirectoryName(dstPath);
                        if (!Directory.Exists(pDir)) Directory.CreateDirectory(pDir);
                        File.Copy(srcPath, dstPath, true);
                    }
                    else if (!File.Exists(dstPath))
                    {
                        ExtractEmbeddedResource(item.Value, dstPath, true);
                    }
                }

                // Create Desktop Shortcut
                CreateWindowsShortcut(
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "jDroid-X-Desk.lnk"),
                    targetExe,
                    targetDir,
                    "jDroid-X-Desk Enterprise Remote Desktop Console"
                );

                // Create Start Menu Shortcut
                string startMenuPrograms = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs");
                if (Directory.Exists(startMenuPrograms))
                {
                    CreateWindowsShortcut(
                        Path.Combine(startMenuPrograms, "jDroid-X-Desk.lnk"),
                        targetExe,
                        targetDir,
                        "jDroid-X-Desk Enterprise Remote Desktop Console"
                    );
                }

                // Register in Windows Control Panel (Add/Remove Programs)
                RegisterInWindowsUninstall(targetDir, targetExe);

                // Create clean Uninstaller script
                CreateUninstallerScript(targetDir);

                // Unblock Mark-of-the-Web (MOTW) on installed folder
                UnblockDirectory(targetDir);

                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static void CreateWindowsShortcut(string shortcutPath, string targetPath, string workingDir, string description)
        {
            try
            {
                string vbsScript = Path.Combine(Path.GetTempPath(), "MakeShortcut_" + Guid.NewGuid().ToString("N") + ".vbs");
                string iconLocation = Path.Combine(workingDir, "assets", "app.ico");
                bool hasIcon = File.Exists(iconLocation);

                string vbsCode = "Set oWS = WScript.CreateObject(\"WScript.Shell\")\r\n" +
                                 "sLinkFile = \"" + shortcutPath.Replace("\"", "\"\"") + "\"\r\n" +
                                 "Set oLink = oWS.CreateShortcut(sLinkFile)\r\n" +
                                 "oLink.TargetPath = \"" + targetPath.Replace("\"", "\"\"") + "\"\r\n" +
                                 "oLink.WorkingDirectory = \"" + workingDir.Replace("\"", "\"\"") + "\"\r\n" +
                                 "oLink.Description = \"" + description.Replace("\"", "\"\"") + "\"\r\n" +
                                 (hasIcon ? "oLink.IconLocation = \"" + iconLocation.Replace("\"", "\"\"") + ",0\"\r\n" : "") +
                                 "oLink.Save\r\n";

                File.WriteAllText(vbsScript, vbsCode);
                ProcessStartInfo psi = new ProcessStartInfo("cscript.exe", "//nologo \"" + vbsScript + "\"");
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                Process p = Process.Start(psi);
                p.WaitForExit(3000);
                try { File.Delete(vbsScript); } catch { }
            }
            catch { }
        }

        private static void RegisterInWindowsUninstall(string installDir, string exePath)
        {
            try
            {
                string keyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\jDroid-X-Desk";
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(keyPath))
                {
                    if (key != null)
                    {
                        key.SetValue("DisplayName", "jDroid-X-Desk Remote Workstation");
                        key.SetValue("DisplayVersion", "2.5.0");
                        key.SetValue("Publisher", "jDroid-X Studio");
                        key.SetValue("DisplayIcon", exePath + ",0");
                        key.SetValue("InstallLocation", installDir);
                        key.SetValue("UninstallString", "\"" + Path.Combine(installDir, "uninstall.bat") + "\"");
                        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                    }
                }
            }
            catch { }
        }

        private static void CreateUninstallerScript(string installDir)
        {
            try
            {
                string uninstallerPath = Path.Combine(installDir, "uninstall.bat");
                string script = "@echo off\r\n" +
                                "title Uninstalling jDroid-X-Desk...\r\n" +
                                "taskkill /f /im jDroid-X-Desk.exe >nul 2>&1\r\n" +
                                "timeout /t 1 /nobreak >nul\r\n" +
                                "del /f /q \"%USERPROFILE%\\Desktop\\jDroid-X-Desk.lnk\" >nul 2>&1\r\n" +
                                "del /f /q \"%APPDATA%\\Microsoft\\Windows\\Start Menu\\Programs\\jDroid-X-Desk.lnk\" >nul 2>&1\r\n" +
                                "reg delete \"HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\jDroid-X-Desk\" /f >nul 2>&1\r\n" +
                                "echo jDroid-X-Desk has been removed.\r\n" +
                                "pause\r\n" +
                                "(goto) 2>nul & rmdir /s /q \"" + installDir + "\"\r\n";
                File.WriteAllText(uninstallerPath, script);
            }
            catch { }
        }

        private static void UnblockDirectory(string dir)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("powershell.exe",
                    "-NoProfile -ExecutionPolicy Bypass -Command \"Get-ChildItem -Path '" + dir + "' -Recurse | Unblock-File -ErrorAction SilentlyContinue\"");
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                Process p = Process.Start(psi);
                p.WaitForExit(3000);
            }
            catch { }
        }

        private const string AutoStartRegKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AutoStartValueName = "jDroid-X Desk";
        private static bool _userDataInitialized = false;

        /// <summary>
        /// Returns the user-writable application data directory (%LocalAppData%\jDroid-X-Desk on end-user systems,
        /// or BaseDirectory in dev workspaces) and provisions logs, transfers, and essential config files.
        /// </summary>
        public static string GetUserDataDirectory()
        {
            string dir = IsDevWorkspaceDirectory()
                ? AppDomain.CurrentDomain.BaseDirectory
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "jDroid-X-Desk");

            if (!_userDataInitialized)
            {
                _userDataInitialized = true;
                try
                {
                    if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                    string logsDir = Path.Combine(dir, "logs");
                    string transfersDir = Path.Combine(dir, "transfers");
                    if (!Directory.Exists(logsDir)) Directory.CreateDirectory(logsDir);
                    if (!Directory.Exists(transfersDir)) Directory.CreateDirectory(transfersDir);
                    if (!IsDevWorkspaceDirectory())
                    {
                        EnsureEssentialFiles(dir);
                    }
                }
                catch { }
            }
            return dir;
        }

        private const string StartupApprovedRegKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        private const string NotifyIconSettingsRegKey = @"Control Panel\NotifyIconSettings";

        /// <summary>
        /// Ensures Windows 11 places the jDroid-X-Desk tray icon in the system hidden tray ('^' overflow)
        /// rather than pinning it directly on the main taskbar.
        /// </summary>
        public static bool EnsureTrayIconPromoted()
        {
            bool changed = false;
            try
            {
                using (RegistryKey baseKey = Registry.CurrentUser.OpenSubKey(NotifyIconSettingsRegKey, false))
                {
                    if (baseKey == null) return false;
                    foreach (string subName in baseKey.GetSubKeyNames())
                    {
                        try
                        {
                            using (RegistryKey sub = Registry.CurrentUser.OpenSubKey(NotifyIconSettingsRegKey + "\\" + subName, true))
                            {
                                if (sub == null) continue;
                                string exePath = sub.GetValue("ExecutablePath") as string;
                                if (!string.IsNullOrEmpty(exePath) &&
                                    exePath.IndexOf("jDroid-X-Desk.exe", StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    object cur = sub.GetValue("IsPromoted");
                                    if (cur != null && Convert.ToInt32(cur) != 0)
                                    {
                                        sub.SetValue("IsPromoted", 0, RegistryValueKind.DWord);
                                        changed = true;
                                    }
                                }
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return changed;
        }

        public static bool IsAutoStartEnabled()
        {
            try
            {
                using (RegistryKey rk = Registry.CurrentUser.OpenSubKey(AutoStartRegKey, false))
                {
                    if (rk == null || rk.GetValue(AutoStartValueName) == null) return false;
                }
                using (RegistryKey sk = Registry.CurrentUser.OpenSubKey(StartupApprovedRegKey, false))
                {
                    if (sk != null)
                    {
                        byte[] data = sk.GetValue(AutoStartValueName) as byte[];
                        if (data != null && data.Length > 0 && (data[0] & 0x01) != 0)
                        {
                            return false;
                        }
                    }
                }
                return true;
            }
            catch { return false; }
        }

        public static bool SetAutoStartEnabled(bool enabled)
        {
            try
            {
                bool regVerified = false;
                using (RegistryKey rk = Registry.CurrentUser.OpenSubKey(AutoStartRegKey, true) ?? Registry.CurrentUser.CreateSubKey(AutoStartRegKey))
                {
                    if (rk == null) return false;
                    if (enabled)
                    {
                        string exePath = Assembly.GetExecutingAssembly().Location;
                        string expected = "\"" + exePath + "\" --tray";
                        rk.SetValue(AutoStartValueName, expected);
                        object readBack = rk.GetValue(AutoStartValueName);
                        regVerified = (readBack != null && string.Equals(readBack.ToString(), expected, StringComparison.OrdinalIgnoreCase));
                    }
                    else
                    {
                        rk.DeleteValue(AutoStartValueName, false);
                        regVerified = (rk.GetValue(AutoStartValueName) == null);
                    }
                }

                if (!regVerified)
                {
                    try { RuntimeLogger.LogWarn("AUTOSTART", "Registry verification failed for HKCU\\" + AutoStartRegKey + "\\" + AutoStartValueName); } catch { }
                    return false;
                }

                try
                {
                    using (RegistryKey sk = Registry.CurrentUser.OpenSubKey(StartupApprovedRegKey, true) ?? Registry.CurrentUser.CreateSubKey(StartupApprovedRegKey))
                    {
                        if (sk != null)
                        {
                            if (enabled)
                            {
                                byte[] approvedBytes = new byte[] { 0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 };
                                sk.SetValue(AutoStartValueName, approvedBytes, RegistryValueKind.Binary);
                            }
                            else
                            {
                                sk.DeleteValue(AutoStartValueName, false);
                            }
                        }
                    }
                }
                catch { }

                string stateFile = Path.Combine(GetUserDataDirectory(), "autostart.state");
                File.WriteAllText(stateFile, enabled ? "enabled" : "disabled");
                return true;
            }
            catch (Exception ex)
            {
                try { RuntimeLogger.LogWarn("AUTOSTART", "SetAutoStartEnabled error: " + ex.Message); } catch { }
                return false;
            }
        }

        /// <summary>
        /// Ensures Windows boot auto-start (--tray silent service) is enabled by default on first run,
        /// while respecting explicit user opt-out via the tray menu checkmark.
        /// </summary>
        public static void EnsureDefaultAutoStart()
        {
            try
            {
                string stateFile = Path.Combine(GetUserDataDirectory(), "autostart.state");
                if (File.Exists(stateFile))
                {
                    string state = File.ReadAllText(stateFile).Trim().ToLowerInvariant();
                    if (state == "disabled") return;
                }
                SetAutoStartEnabled(true);
            }
            catch { }
        }

        public static string GetLicenseAndDisclaimerText()
        {
            return "jDroid-X-Desk Enterprise Remote Desktop (v" + AutoUpdateManager.GetCurrentVersionString() + ")\r\n" +
                   "============================================================\r\n\r\n" +
                   "LICENSE AGREEMENT (MIT LICENSE)\r\n" +
                   "Copyright (c) 2026 JEET / jDroid-X Studio\r\n\r\n" +
                   "Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the \"Software\"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:\r\n\r\n" +
                   "The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.\r\n\r\n" +
                   "THE SOFTWARE IS PROVIDED \"AS IS\", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.\r\n\r\n" +
                   "DISCLAIMER & ACCEPTABLE USE\r\n" +
                   "------------------------------------------------------------\r\n" +
                   "1. Authorized Access Only: This remote desktop software must only be used on workstations and networks where you have explicit authorization from the device owner or administrator.\r\n" +
                   "2. No Warranty: Provided \"AS IS\" without warranty of any kind. The authors are not liable for data loss, service interruption, network latency, or unauthorized access resulting from misconfiguration or shared passcodes.\r\n" +
                   "3. Telemetry & Local Storage: Session logs, device directory entries, and settings are stored locally in your user application folder (%LocalAppData%\\jDroid-X-Desk) for diagnostics and smooth operation.";
        }
    }
}
