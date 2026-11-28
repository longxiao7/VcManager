using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading;

namespace VcManager.Core
{
    internal static class ObjectStore
    {
        public static string GetPath(string repoRoot, string hash)
        {
            if (string.IsNullOrEmpty(hash) || hash.Length < 2) throw new ArgumentException("无效对象哈希");
            return Path.Combine(repoRoot, ".vcmanager", "objects", hash.Substring(0, 2), hash + ".zip");
        }

        public static bool Exists(string repoRoot, string hash)
        {
            return File.Exists(PathUtil.Long(GetPath(repoRoot, hash)));
        }

        public static long GetStoredSize(string repoRoot, string hash)
        {
            string path = GetPath(repoRoot, hash);
            if (!File.Exists(PathUtil.Long(path))) return 0;
            return new FileInfo(PathUtil.Long(path)).Length;
        }

        public static CompressionLevel ToCompressionLevel(string value)
        {
            if (string.Equals(value, "Fastest", StringComparison.OrdinalIgnoreCase)) return CompressionLevel.Fastest;
            if (string.Equals(value, "NoCompression", StringComparison.OrdinalIgnoreCase)) return CompressionLevel.NoCompression;
            if (string.Equals(value, "SmallestSize", StringComparison.OrdinalIgnoreCase)) return CompressionLevel.Optimal;
            return CompressionLevel.Optimal;
        }

        public static long PutFile(string repoRoot, string sourcePath, string hash, string compressionLevel, CancellationToken token, List<string> createdPaths)
        {
            string target = GetPath(repoRoot, hash);
            if (File.Exists(PathUtil.Long(target))) return new FileInfo(PathUtil.Long(target)).Length;
            FileUtil.EnsureDirectory(Path.GetDirectoryName(target));
            string temp = target + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                using (FileStream output = new FileStream(PathUtil.Long(temp), FileMode.CreateNew, FileAccess.Write))
                {
                    using (ZipArchive archive = new ZipArchive(output, ZipArchiveMode.Create, true))
                    {
                        ZipArchiveEntry entry = archive.CreateEntry("content", ToCompressionLevel(compressionLevel));
                        using (Stream entryStream = entry.Open())
                        using (FileStream input = new FileStream(PathUtil.Long(sourcePath), FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                        {
                            byte[] buffer = new byte[1024 * 1024];
                            int read;
                            while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                            {
                                if (token.IsCancellationRequested) throw new OperationCanceledException();
                                entryStream.Write(buffer, 0, read);
                            }
                        }
                    }
                }
                File.Move(PathUtil.Long(temp), PathUtil.Long(target));
                if (createdPaths != null) createdPaths.Add(target);
                return new FileInfo(PathUtil.Long(target)).Length;
            }
            finally
            {
                if (File.Exists(PathUtil.Long(temp))) FileUtil.DeleteFile(temp);
            }
        }

        public static void ExtractTo(string repoRoot, string hash, string destinationPath)
        {
            string source = GetPath(repoRoot, hash);
            if (!File.Exists(PathUtil.Long(source))) throw new FileNotFoundException("对象缺失: " + hash, source);
            FileUtil.EnsureDirectory(Path.GetDirectoryName(destinationPath));
            using (FileStream input = new FileStream(PathUtil.Long(source), FileMode.Open, FileAccess.Read))
            using (ZipArchive archive = new ZipArchive(input, ZipArchiveMode.Read))
            {
                ZipArchiveEntry entry = archive.GetEntry("content");
                if (entry == null) throw new InvalidDataException("对象缺少 content 条目: " + hash);
                using (Stream entryStream = entry.Open())
                using (FileStream output = new FileStream(PathUtil.Long(destinationPath), FileMode.Create, FileAccess.Write))
                {
                    byte[] buffer = new byte[1024 * 1024];
                    int read;
                    while ((read = entryStream.Read(buffer, 0, buffer.Length)) > 0) output.Write(buffer, 0, read);
                }
            }
        }

        public static bool Verify(string repoRoot, string hash)
        {
            try
            {
                string path = GetPath(repoRoot, hash);
                if (!File.Exists(PathUtil.Long(path))) return false;
                using (FileStream input = new FileStream(PathUtil.Long(path), FileMode.Open, FileAccess.Read))
                using (ZipArchive archive = new ZipArchive(input, ZipArchiveMode.Read))
                {
                    ZipArchiveEntry entry = archive.GetEntry("content");
                    if (entry == null) return false;
                    using (Stream stream = entry.Open())
                    {
                        if (string.Equals(FileUtil.ComputeSha256(stream), hash, StringComparison.OrdinalIgnoreCase)) return true;
                    }
                }
                return false;
            }
            catch { return false; }
        }

        public static List<string> ListAllObjects(string repoRoot)
        {
            List<string> result = new List<string>();
            string root = Path.Combine(repoRoot, ".vcmanager", "objects");
            if (!Directory.Exists(PathUtil.Long(root))) return result;
            foreach (string file in Directory.GetFiles(PathUtil.Long(root), "*.zip", SearchOption.AllDirectories))
            {
                string name = Path.GetFileNameWithoutExtension(PathUtil.Short(file));
                if (name.Length > 2) result.Add(name);
            }
            return result;
        }

        public static void CopyObjectTo(string sourceRepo, string destinationRepo, string hash)
        {
            string source = GetPath(sourceRepo, hash);
            string destination = GetPath(destinationRepo, hash);
            if (!File.Exists(PathUtil.Long(source))) throw new FileNotFoundException("对象缺失: " + hash, source);
            if (File.Exists(PathUtil.Long(destination))) return;
            FileUtil.EnsureDirectory(Path.GetDirectoryName(destination));
            File.Copy(PathUtil.Long(source), PathUtil.Long(destination));
        }
    }
}
