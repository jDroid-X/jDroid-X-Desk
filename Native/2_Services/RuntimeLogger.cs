using System;
using System.IO;
using System.Reflection;

namespace JDroidXDesk.Native
{
    /// <summary>
    /// Thread-safe, size-capped runtime & latency logger writing to logs/runtime_YYYY-MM-DD.log.
    /// Captures connection route selection, registration errors, stream_bin stalls, and periodic FPS/RTT telemetry.
    /// </summary>
    public static class RuntimeLogger
    {
        private static readonly object _syncLock = new object();
        private const long MaxLogFileBytes = 5 * 1024 * 1024;
        private static string _cachedVersion = null;

        public static string GetAppVersion()
        {
            if (_cachedVersion != null) return _cachedVersion;
            try
            {
                Version v = Assembly.GetExecutingAssembly().GetName().Version;
                if (v != null)
                {
                    _cachedVersion = v.ToString();
                    return _cachedVersion;
                }
            }
            catch { }
            _cachedVersion = "2.5.1.7";
            return _cachedVersion;
        }

        public static void LogInfo(string category, string message)
        {
            WriteLine("INFO", category, message);
        }

        public static void LogWarn(string category, string message)
        {
            WriteLine("WARN", category, message);
        }

        public static void LogError(string category, string message)
        {
            WriteLine("ERROR", category, message);
        }

        private static void WriteLine(string level, string category, string message)
        {
            try
            {
                string baseDir = InstallationManager.GetUserDataDirectory();
                string logDir = Path.Combine(baseDir, "logs");
                string dateTag = DateTime.Now.ToString("yyyy-MM-dd");
                string logPath = Path.Combine(logDir, "runtime_" + dateTag + ".log");
                string line = string.Format("[{0}] [{1}] [{2}] {3}\r\n",
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"),
                    level,
                    category,
                    message);

                lock (_syncLock)
                {
                    if (!Directory.Exists(logDir)) Directory.CreateDirectory(logDir);
                    if (File.Exists(logPath))
                    {
                        FileInfo fi = new FileInfo(logPath);
                        if (fi.Length >= MaxLogFileBytes)
                        {
                            string archivePath = Path.Combine(logDir, "runtime_" + dateTag + "_prev.log");
                            if (File.Exists(archivePath)) File.Delete(archivePath);
                            File.Move(logPath, archivePath);
                        }
                    }
                    File.AppendAllText(logPath, line);
                }
            }
            catch { }
        }
    }
}
