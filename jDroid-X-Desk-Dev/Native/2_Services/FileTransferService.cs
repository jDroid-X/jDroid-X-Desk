using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;

namespace JDroidXDesk.Native
{
    /// <summary>
    /// Shared OOPS/MVC File Transfer Service (C# 4.0/5.0 compatible).
    /// Provides path sanitization, batch-paged directory listing, chunked binary I/O,
    /// and SHA-256 verification for Local UI, Host FS Handler, and EmbeddedRelayServer.
    /// </summary>
    public static class FileTransferService
    {
        public const int DefaultPageSize = 100;
        public const int DefaultChunkSizeBytes = 262144; // 256 KB

        public class FsEntryDto
        {
            public string name;
            public bool isDirectory;
            public long size;
            public long sizeKb;
            public string modified;
        }

        public class FsListResult
        {
            public bool success;
            public string error;
            public string directory;
            public string parentDirectory;
            public int offset;
            public int limit;
            public int totalCount;
            public bool hasMore;
            public long freeBytes;
            public List<FsEntryDto> files;
        }

        public static List<string> GetReadyDriveLines()
        {
            List<string> lines = new List<string>();
            try
            {
                foreach (DriveInfo d in DriveInfo.GetDrives())
                {
                    if (d.IsReady)
                    {
                        long freeGb = d.AvailableFreeSpace / (1024L * 1024L * 1024L);
                        lines.Add(string.Format("💾 Drive {0} ({1} GB Free)", d.Name, freeGb));
                    }
                }
            }
            catch
            {
                lines.Add("💾 Drive C:\\ (System)");
            }
            return lines;
        }

        public static string ExtractDriveRootFromLabel(string label)
        {
            if (string.IsNullOrEmpty(label)) return null;
            int idx = label.IndexOf("Drive ", StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return null;
            string rest = label.Substring(idx + 6).Trim();
            int sp = rest.IndexOf(' ');
            string root = sp > 0 ? rest.Substring(0, sp).Trim() : rest;
            if (root.Length >= 2 && root[1] == ':')
            {
                if (!root.EndsWith("\\")) root += "\\";
                return root;
            }
            return null;
        }

        public static string ResolveSafeDirectory(string requestedPath, string fallbackPath)
        {
            string candidate = string.IsNullOrEmpty(requestedPath) ? fallbackPath : requestedPath.Trim();
            if (string.IsNullOrEmpty(candidate))
            {
                candidate = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            }
            if (candidate.Length == 2 && candidate[1] == ':' && char.IsLetter(candidate[0]))
            {
                candidate += "\\";
            }
            try
            {
                return Path.GetFullPath(candidate);
            }
            catch
            {
                return Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            }
        }

        public static string SanitizeFileName(string filename)
        {
            if (string.IsNullOrEmpty(filename)) return "unnamed.bin";
            string nameOnly = Path.GetFileName(filename.Trim());
            foreach (char c in Path.GetInvalidFileNameChars())
            {
                nameOnly = nameOnly.Replace(c, '_');
            }
            if (string.IsNullOrEmpty(nameOnly) || nameOnly == "." || nameOnly == "..")
            {
                return "unnamed.bin";
            }
            return nameOnly;
        }

        public static FsListResult ListDirectoryBatch(string requestedPath, int offset, int limit)
        {
            FsListResult res = new FsListResult();
            res.offset = offset < 0 ? 0 : offset;
            res.limit = (limit <= 0 || limit > 500) ? DefaultPageSize : limit;
            res.files = new List<FsEntryDto>();

            try
            {
                string dir = ResolveSafeDirectory(requestedPath, AppDomain.CurrentDomain.BaseDirectory);
                if (!Directory.Exists(dir))
                {
                    res.success = false;
                    res.error = "Directory not found: " + dir;
                    res.directory = dir;
                    return res;
                }

                DirectoryInfo di = new DirectoryInfo(dir);
                res.directory = di.FullName;
                res.parentDirectory = di.Parent != null ? di.Parent.FullName : "";
                try
                {
                    DriveInfo drv = new DriveInfo(Path.GetPathRoot(di.FullName));
                    if (drv.IsReady) res.freeBytes = drv.AvailableFreeSpace;
                }
                catch { res.freeBytes = 0; }

                List<FsEntryDto> all = new List<FsEntryDto>();
                string[] dirs = Directory.GetDirectories(di.FullName);
                Array.Sort(dirs, StringComparer.OrdinalIgnoreCase);
                foreach (string d in dirs)
                {
                    try
                    {
                        DirectoryInfo sub = new DirectoryInfo(d);
                        FsEntryDto dto = new FsEntryDto();
                        dto.name = sub.Name;
                        dto.isDirectory = true;
                        dto.size = 0;
                        dto.sizeKb = 0;
                        dto.modified = sub.LastWriteTimeUtc.ToString("yyyy-MM-ddTHH:mm:ssZ");
                        all.Add(dto);
                    }
                    catch { }
                }

                string[] files = Directory.GetFiles(di.FullName);
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                foreach (string f in files)
                {
                    try
                    {
                        FileInfo fi = new FileInfo(f);
                        FsEntryDto dto = new FsEntryDto();
                        dto.name = fi.Name;
                        dto.isDirectory = false;
                        dto.size = fi.Length;
                        dto.sizeKb = Math.Max(0, fi.Length / 1024);
                        dto.modified = fi.LastWriteTimeUtc.ToString("yyyy-MM-ddTHH:mm:ssZ");
                        all.Add(dto);
                    }
                    catch { }
                }

                res.totalCount = all.Count;
                int end = Math.Min(all.Count, res.offset + res.limit);
                for (int i = res.offset; i < end; i++)
                {
                    res.files.Add(all[i]);
                }
                res.hasMore = end < all.Count;
                res.success = true;
                return res;
            }
            catch (Exception ex)
            {
                res.success = false;
                res.error = ex.Message;
                return res;
            }
        }

        public static string ComputeFileSha256(string filePath)
        {
            using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(fs);
                return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
            }
        }

        public static string ComputeBytesSha256(byte[] data)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(data ?? new byte[0]);
                return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
            }
        }

        public static string ResolveConflictPath(string targetDir, string fileName, string conflictPolicy)
        {
            string cleanName = SanitizeFileName(fileName);
            string fullPath = Path.Combine(targetDir, cleanName);
            if (!File.Exists(fullPath)) return fullPath;
            if (string.Equals(conflictPolicy, "skip", StringComparison.OrdinalIgnoreCase)) return null;
            if (string.Equals(conflictPolicy, "overwrite", StringComparison.OrdinalIgnoreCase)) return fullPath;

            // Default: keep_both -> append (1), (2), etc.
            string baseName = Path.GetFileNameWithoutExtension(cleanName);
            string ext = Path.GetExtension(cleanName);
            int idx = 1;
            string candidate = fullPath;
            while (File.Exists(candidate) && idx < 9999)
            {
                candidate = Path.Combine(targetDir, string.Format("{0} ({1}){2}", baseName, idx, ext));
                idx++;
            }
            return candidate;
        }

        public static bool WriteChunkAndMaybeCommit(
            string targetDir,
            string transferId,
            string fileName,
            long offset,
            byte[] chunkBytes,
            bool isFinal,
            string expectedSha256,
            string conflictPolicy,
            out string finalPath,
            out string computedSha256,
            out string error)
        {
            finalPath = null;
            computedSha256 = null;
            error = null;

            try
            {
                if (!Directory.Exists(targetDir)) Directory.CreateDirectory(targetDir);
                string safeTid = SanitizeFileName(string.IsNullOrEmpty(transferId) ? Guid.NewGuid().ToString("N") : transferId);
                string tempPath = Path.Combine(targetDir, "temp_" + safeTid + ".part");

                FileMode mode = (offset <= 0) ? FileMode.Create : FileMode.OpenOrCreate;
                using (FileStream fs = new FileStream(tempPath, mode, FileAccess.Write, FileShare.None))
                {
                    if (offset > 0) fs.Seek(offset, SeekOrigin.Begin);
                    if (chunkBytes != null && chunkBytes.Length > 0)
                    {
                        fs.Write(chunkBytes, 0, chunkBytes.Length);
                    }
                }

                if (!isFinal)
                {
                    return true;
                }

                computedSha256 = ComputeFileSha256(tempPath);
                if (!string.IsNullOrEmpty(expectedSha256) &&
                    !string.Equals(expectedSha256.Trim(), computedSha256, StringComparison.OrdinalIgnoreCase))
                {
                    try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
                    error = "SHA-256 integrity mismatch.";
                    return false;
                }

                string resolved = ResolveConflictPath(targetDir, fileName, string.IsNullOrEmpty(conflictPolicy) ? "overwrite" : conflictPolicy);
                if (resolved == null)
                {
                    try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
                    error = "Skipped due to existing file.";
                    return false;
                }

                if (File.Exists(resolved)) File.Delete(resolved);
                File.Move(tempPath, resolved);
                finalPath = resolved;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }
    }
}
