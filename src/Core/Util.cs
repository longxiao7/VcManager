using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace VcManager.Core
{
    internal static class PathUtil
    {
        public static string Long(string path)
        {
            if (string.IsNullOrEmpty(path)) return path;
            return Path.GetFullPath(path);
        }

        public static string Short(string path)
        {
            return path;
        }

        public static string NormalizeRelative(string relative)
        {
            if (string.IsNullOrEmpty(relative)) return string.Empty;
            string value = relative.Replace('\\', '/');
            while (value.StartsWith("./", StringComparison.Ordinal)) value = value.Substring(2);
            value = value.TrimStart('/');
            if (value.EndsWith("/", StringComparison.Ordinal)) value = value.TrimEnd('/');
            return value;
        }

        public static string RelativeTo(string root, string fullPath)
        {
            string rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(fullPath);
            if (full.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase))
                return NormalizeRelative(full.Substring(rootFull.Length));
            return NormalizeRelative(full);
        }

        public static string CombineRelative(string root, string relative)
        {
            string rel = NormalizeRelative(relative);
            string rootFull = Path.GetFullPath(root);
            string full = Path.GetFullPath(Path.Combine(rootFull, rel.Replace('/', Path.DirectorySeparatorChar)));
            string prefix = rootFull.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && !full.Equals(rootFull.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("路径超出版本库范围: " + relative);
            return full;
        }

        public static bool IsSameOrChild(string root, string candidate)
        {
            string rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(candidate) + Path.DirectorySeparatorChar;
            return full.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase);
        }
    }

    internal static class TimeUtil
    {
        public static string Now()
        {
            return DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffffffZ", CultureInfo.InvariantCulture);
        }

        public static string Format(DateTime utc)
        {
            return utc.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffffffZ", CultureInfo.InvariantCulture);
        }

        public static DateTime Parse(string value)
        {
            if (string.IsNullOrEmpty(value)) return DateTime.MinValue;
            DateTime parsed;
            if (DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out parsed))
                return parsed.ToUniversalTime();
            return DateTime.MinValue;
        }
    }

    internal static class IdUtil
    {
        private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
        private static readonly object Sync = new object();
        private static long _lastMs;
        private static byte[] _lastRandom = new byte[10];

        public static string NewGuid()
        {
            return Guid.NewGuid().ToString("D");
        }

        public static string NewUlid()
        {
            lock (Sync)
            {
                long ms = DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
                byte[] random = new byte[10];
                using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider()) rng.GetBytes(random);
                if (ms == _lastMs)
                {
                    for (int i = random.Length - 1; i >= 0; i--)
                    {
                        random[i] = (byte)(_lastRandom[i] + 1);
                        if (random[i] != 0) break;
                    }
                }
                _lastMs = ms;
                _lastRandom = random;

                byte[] timeBytes = new byte[6];
                for (int i = 5; i >= 0; i--)
                {
                    timeBytes[i] = (byte)(ms & 0xFF);
                    ms >>= 8;
                }
                return Encode(timeBytes, 10) + Encode(random, 16);
            }
        }

        private static string Encode(byte[] bytes, int length)
        {
            StringBuilder builder = new StringBuilder();
            int buffer = 0;
            int bits = 0;
            for (int i = 0; i < bytes.Length; i++)
            {
                buffer = (buffer << 8) | bytes[i];
                bits += 8;
                while (bits >= 5)
                {
                    bits -= 5;
                    builder.Append(Alphabet[(buffer >> bits) & 31]);
                }
            }
            if (bits > 0) builder.Append(Alphabet[(buffer << (5 - bits)) & 31]);
            while (builder.Length < length) builder.Append('0');
            return builder.ToString();
        }
    }

    internal static class IgnoreMatcher
    {
        public static bool IsIgnored(string relativePath, bool isDirectory, IEnumerable<string> rules)
        {
            if (rules == null) return false;
            string rel = PathUtil.NormalizeRelative(relativePath);
            if (string.IsNullOrEmpty(rel)) return false;
            foreach (string raw in rules)
            {
                if (string.IsNullOrEmpty(raw)) continue;
                string rule = raw.Replace('\\', '/').Trim();
                if (string.IsNullOrEmpty(rule)) continue;
                bool dirOnly = rule.EndsWith("/", StringComparison.Ordinal);
                if (dirOnly) rule = rule.TrimEnd('/');
                bool anchored = rule.StartsWith("/", StringComparison.Ordinal);
                if (anchored) rule = rule.Substring(1);
                if (string.IsNullOrEmpty(rule)) continue;
                if (dirOnly && !isDirectory && rel.IndexOf('/') < 0) continue;

                string body = GlobToRegex(rule);
                string pattern;
                if (rule.IndexOf('/') >= 0 || anchored)
                    pattern = "^" + body + (dirOnly ? "(?:/.*)?$" : "$");
                else
                    pattern = "^(?:.*/)?" + body + (dirOnly ? "(?:/.*)?$" : "$");
                if (Regex.IsMatch(rel, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return true;
            }
            return false;
        }

        private static string GlobToRegex(string glob)
        {
            StringBuilder builder = new StringBuilder();
            for (int i = 0; i < glob.Length; i++)
            {
                char c = glob[i];
                if (c == '*')
                {
                    if (i + 1 < glob.Length && glob[i + 1] == '*')
                    {
                        builder.Append(".*");
                        i++;
                    }
                    else builder.Append("[^/]*");
                }
                else if (c == '?') builder.Append("[^/]");
                else builder.Append(Regex.Escape(c.ToString()));
            }
            return builder.ToString();
        }
    }

    internal static class FileUtil
    {
        public static string Hex(byte[] bytes)
        {
            StringBuilder builder = new StringBuilder(bytes.Length * 2);
            foreach (byte b in bytes) builder.Append(b.ToString("x2", CultureInfo.InvariantCulture));
            return builder.ToString();
        }

        public static string ComputeSha256(string path, System.Threading.CancellationToken token)
        {
            using (FileStream stream = new FileStream(PathUtil.Long(path), FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] buffer = new byte[1024 * 1024];
                int read;
                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (token.IsCancellationRequested) throw new OperationCanceledException();
                    if (read == buffer.Length) sha.TransformBlock(buffer, 0, read, buffer, 0);
                    else sha.TransformFinalBlock(buffer, 0, read);
                }
                if (stream.Length == 0) sha.TransformFinalBlock(buffer, 0, 0);
                return Hex(sha.Hash);
            }
        }

        public static string ComputeSha256(Stream stream)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(stream);
                return Hex(hash);
            }
        }

        public static bool IsReparsePoint(string path)
        {
            if (!File.Exists(PathUtil.Long(path)) && !Directory.Exists(PathUtil.Long(path))) return false;
            FileAttributes attrs = File.GetAttributes(PathUtil.Long(path));
            return (attrs & FileAttributes.ReparsePoint) != 0;
        }

        public static FileAttributesInfo GetAttributes(string path)
        {
            FileAttributes attrs = File.GetAttributes(PathUtil.Long(path));
            return new FileAttributesInfo(
                (attrs & FileAttributes.ReadOnly) != 0,
                (attrs & FileAttributes.Hidden) != 0,
                (attrs & FileAttributes.System) != 0);
        }

        public static void ApplyAttributes(string path, FileAttributesInfo attrs)
        {
            if (attrs == null) return;
            FileAttributes value = FileAttributes.Normal;
            if (attrs.readOnly) value |= FileAttributes.ReadOnly;
            if (attrs.hidden) value |= FileAttributes.Hidden;
            if (attrs.system) value |= FileAttributes.System;
            File.SetAttributes(PathUtil.Long(path), value);
        }

        public static string GetMtimeIso(string path)
        {
            return TimeUtil.Format(File.GetLastWriteTimeUtc(PathUtil.Long(path)));
        }

        public static void SetMtime(string path, string iso)
        {
            DateTime value = TimeUtil.Parse(iso);
            if (value != DateTime.MinValue) File.SetLastWriteTimeUtc(PathUtil.Long(path), value);
        }

        public static void EnsureDirectory(string path)
        {
            Directory.CreateDirectory(PathUtil.Long(path));
        }

        public static void CopyFile(string source, string destination, bool preserveAttributes)
        {
            EnsureDirectory(Path.GetDirectoryName(destination));
            FileAttributesInfo attrs = preserveAttributes ? GetAttributes(source) : null;
            string mtime = GetMtimeIso(source);
            File.Copy(PathUtil.Long(source), PathUtil.Long(destination), true);
            if (attrs != null) ApplyAttributes(destination, attrs);
            SetMtime(destination, mtime);
        }

        public static void DeleteFile(string path)
        {
            if (!File.Exists(PathUtil.Long(path))) return;
            FileAttributesInfo attrs = GetAttributes(path);
            File.SetAttributes(PathUtil.Long(path), FileAttributes.Normal);
            File.Delete(PathUtil.Long(path));
        }

        public static void DeleteTree(string path)
        {
            if (!Directory.Exists(PathUtil.Long(path))) return;
            foreach (string file in Directory.GetFiles(PathUtil.Long(path), "*", SearchOption.AllDirectories))
            {
                try { File.SetAttributes(file, FileAttributes.Normal); } catch { }
            }
            Directory.Delete(PathUtil.Long(path), true);
        }

        public static void DeleteTreeContents(string path)
        {
            if (!Directory.Exists(PathUtil.Long(path))) return;
            string root = PathUtil.Long(path);
            foreach (string file in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
            {
                string rel = PathUtil.RelativeTo(root, file);
                if (rel.StartsWith(".vcmanager/", StringComparison.OrdinalIgnoreCase)) continue;
                try { File.SetAttributes(file, FileAttributes.Normal); File.Delete(file); } catch { }
            }
            string[] dirs = Directory.GetDirectories(root, "*", SearchOption.AllDirectories);
            Array.Sort(dirs, delegate(string a, string b) { return b.Length.CompareTo(a.Length); });
            foreach (string dir in dirs)
            {
                string rel = PathUtil.RelativeTo(root, dir);
                if (rel.Equals(".vcmanager", StringComparison.OrdinalIgnoreCase) || rel.StartsWith(".vcmanager/", StringComparison.OrdinalIgnoreCase)) continue;
                try { Directory.Delete(dir, false); } catch { }
            }
        }

        public static void CopyTree(string sourceRoot, string destinationRoot, IEnumerable<string> ignoreRelativeDirs)
        {
            EnsureDirectory(destinationRoot);
            List<string> excluded = new List<string>();
            if (ignoreRelativeDirs != null) excluded.AddRange(ignoreRelativeDirs);
            foreach (string file in Directory.GetFiles(PathUtil.Long(sourceRoot), "*", SearchOption.AllDirectories))
            {
                string rel = PathUtil.RelativeTo(sourceRoot, PathUtil.Short(file));
                bool skip = false;
                foreach (string prefix in excluded)
                {
                    string p = PathUtil.NormalizeRelative(prefix).TrimEnd('/');
                    if (!string.IsNullOrEmpty(p) && (rel.Equals(p, StringComparison.OrdinalIgnoreCase) || rel.StartsWith(p + "/", StringComparison.OrdinalIgnoreCase))) { skip = true; break; }
                }
                if (!skip) CopyFile(PathUtil.Short(file), Path.Combine(destinationRoot, rel.Replace('/', Path.DirectorySeparatorChar)), true);
            }
            foreach (string dir in Directory.GetDirectories(PathUtil.Long(sourceRoot), "*", SearchOption.AllDirectories))
            {
                string rel = PathUtil.RelativeTo(sourceRoot, PathUtil.Short(dir));
                bool skip = false;
                foreach (string prefix in excluded)
                {
                    string p = PathUtil.NormalizeRelative(prefix).TrimEnd('/');
                    if (!string.IsNullOrEmpty(p) && (rel.Equals(p, StringComparison.OrdinalIgnoreCase) || rel.StartsWith(p + "/", StringComparison.OrdinalIgnoreCase))) { skip = true; break; }
                }
                if (!skip) EnsureDirectory(Path.Combine(destinationRoot, rel.Replace('/', Path.DirectorySeparatorChar)));
            }
        }

        public static string FormatSize(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.0", CultureInfo.InvariantCulture) + " KB";
            if (bytes < 1024 * 1024 * 1024) return (bytes / (1024.0 * 1024.0)).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
            return (bytes / (1024.0 * 1024.0 * 1024.0)).ToString("0.0", CultureInfo.InvariantCulture) + " GB";
        }
    }
}
