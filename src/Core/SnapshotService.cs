using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace VcManager.Core
{
    internal class SnapshotProgress
    {
        public string stage { get; set; }
        public string currentFile { get; set; }
        public int processed { get; set; }
        public int total { get; set; }
        public long processedBytes { get; set; }
    }

    internal delegate void SnapshotProgressHandler(SnapshotProgress progress);

    internal static class SnapshotService
    {
        private static List<string> EffectiveRules(IEnumerable<string> customRules)
        {
            List<string> rules = new List<string>(Defaults.IgnoreRules);
            if (customRules != null)
            {
                foreach (string rule in customRules)
                {
                    if (string.IsNullOrEmpty(rule)) continue;
                    if (!rules.Contains(rule)) rules.Add(rule);
                }
            }
            return rules;
        }

        public static ScanResult ScanWorkspace(string repoRoot, IEnumerable<string> ignoreRules, CancellationToken token, SnapshotProgressHandler progress)
        {
            ScanResult result = new ScanResult();
            List<string> allDirs = new List<string>();
            Stack<string> pending = new Stack<string>();
            pending.Push(Path.GetFullPath(repoRoot));
            long processedBytes = 0;

            while (pending.Count > 0)
            {
                if (token.IsCancellationRequested) throw new OperationCanceledException();
                string dir = pending.Pop();
                if (FileUtil.IsReparsePoint(dir))
                {
                    result.Skipped.Add(new SkippedEntry { path = PathUtil.RelativeTo(repoRoot, dir), reason = "symlink-not-followed" });
                    continue;
                }

                List<string> childFiles = new List<string>();
                List<string> childDirs = new List<string>();
                try
                {
                    foreach (string file in Directory.GetFiles(PathUtil.Long(dir)))
                    {
                        string rel = PathUtil.RelativeTo(repoRoot, file);
                        if (IgnoreMatcher.IsIgnored(rel, false, ignoreRules)) continue;
                        if (FileUtil.IsReparsePoint(file))
                        {
                            result.Skipped.Add(new SkippedEntry { path = rel, reason = "symlink-not-followed" });
                            continue;
                        }
                        childFiles.Add(file);
                    }
                    foreach (string sub in Directory.GetDirectories(PathUtil.Long(dir)))
                    {
                        string rel = PathUtil.RelativeTo(repoRoot, sub);
                        if (IgnoreMatcher.IsIgnored(rel, true, ignoreRules)) continue;
                        childDirs.Add(sub);
                    }
                }
                catch (UnauthorizedAccessException)
                {
                    result.Skipped.Add(new SkippedEntry { path = PathUtil.RelativeTo(repoRoot, dir), reason = "access-denied" });
                    continue;
                }

                if (childFiles.Count == 0 && childDirs.Count == 0)
                {
                    string relDir = PathUtil.RelativeTo(repoRoot, dir);
                    if (!string.IsNullOrEmpty(relDir)) result.EmptyDirs.Add(relDir);
                }

                foreach (string file in childFiles)
                {
                    if (token.IsCancellationRequested) throw new OperationCanceledException();
                    string rel = PathUtil.RelativeTo(repoRoot, file);
                    FileEntry entry = new FileEntry();
                    entry.path = rel;
                    entry.type = "file";
                    entry.size = new FileInfo(PathUtil.Long(file)).Length;
                    entry.objectHash = FileUtil.ComputeSha256(file, token);
                    entry.mtime = FileUtil.GetMtimeIso(file);
                    entry.attributes = FileUtil.GetAttributes(file);
                    result.Entries.Add(entry);
                    processedBytes += entry.size;
                    if (progress != null)
                    {
                        SnapshotProgress p = new SnapshotProgress();
                        p.stage = "扫描/哈希";
                        p.currentFile = rel;
                        p.processed = result.Entries.Count;
                        p.processedBytes = processedBytes;
                        progress(p);
                    }
                }

                foreach (string sub in childDirs)
                {
                    allDirs.Add(sub);
                    pending.Push(sub);
                }
            }

            result.Entries.Sort(delegate(FileEntry a, FileEntry b) { return string.Compare(a.path, b.path, StringComparison.Ordinal); });
            result.EmptyDirs.Sort(StringComparer.Ordinal);
            return result;
        }

        public static string ComputeContentDigest(List<FileEntry> entries, List<string> emptyDirs)
        {
            List<object> entryData = new List<object>();
            foreach (FileEntry entry in entries)
            {
                Dictionary<string, object> attrs = new Dictionary<string, object>();
                attrs["readOnly"] = entry.attributes != null && entry.attributes.readOnly;
                attrs["hidden"] = entry.attributes != null && entry.attributes.hidden;
                attrs["system"] = entry.attributes != null && entry.attributes.system;
                Dictionary<string, object> item = new Dictionary<string, object>();
                item["path"] = entry.path;
                item["type"] = entry.type;
                item["objectHash"] = entry.objectHash;
                item["size"] = entry.size;
                item["mtime"] = entry.mtime;
                item["attributes"] = attrs;
                entryData.Add(item);
            }
            List<string> dirs = new List<string>(emptyDirs);
            dirs.Sort(StringComparer.Ordinal);
            Dictionary<string, object> data = new Dictionary<string, object>();
            data["entries"] = entryData;
            data["emptyDirs"] = dirs;
            return JsonUtil.Sha256Utf8(JsonUtil.Canonical(data));
        }

        public static VersionSummary Create(string repoRoot, string note, List<string> tags, string sourceType, CancellationToken token, SnapshotProgressHandler progress, out string error)
        {
            error = null;
            Repo repo = RepositoryManager.LoadRepo(repoRoot);
            if (repo == null) { error = "版本库无效"; return null; }
            if (string.Equals(sourceType, "manual", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(note))
            {
                error = "备注不能为空";
                return null;
            }
            string lockError;
            if (!LockManager.Acquire(repoRoot, "snapshot", out lockError)) { error = lockError; return null; }

            List<string> createdObjects = new List<string>();
            string tempManifest = null;
            Dictionary<string, object> details = new Dictionary<string, object>();
            details["note"] = note;
            AppContext.Journal(repoRoot, "snapshot", "start", null, details);
            try
            {
                ScanResult scan = ScanWorkspace(repoRoot, EffectiveRules(repo.ignoreRules), token, progress);
                VersionManifest manifest = new VersionManifest();
                manifest.versionId = IdUtil.NewUlid();
                manifest.repoId = repo.repoId;
                manifest.createdAt = TimeUtil.Now();
                manifest.note = note;
                manifest.tags = tags == null ? new List<string>() : new List<string>(tags);
                manifest.sourceType = sourceType;
                manifest.entries = scan.Entries;
                manifest.emptyDirs = scan.EmptyDirs;
                manifest.skipped = scan.Skipped;
                manifest.fileCount = scan.Entries.Count;
                manifest.contentDigest = ComputeContentDigest(scan.Entries, scan.EmptyDirs);

                long logicalSize = 0;
                long storedSize = 0;
                int processedCount = 0;
                foreach (FileEntry entry in scan.Entries)
                {
                    if (token.IsCancellationRequested) throw new OperationCanceledException();
                    logicalSize += entry.size;
                    if (!ObjectStore.Exists(repoRoot, entry.objectHash))
                    {
                        storedSize += ObjectStore.PutFile(repoRoot, Path.Combine(repoRoot, entry.path.Replace('/', Path.DirectorySeparatorChar)), entry.objectHash, repo.settings.compressionLevel, token, createdObjects);
                    }
                    processedCount++;
                    if (progress != null)
                    {
                        SnapshotProgress p = new SnapshotProgress();
                        p.stage = "写入对象";
                        p.currentFile = entry.path;
                        p.processed = processedCount;
                        p.total = manifest.entries.Count;
                        p.processedBytes = logicalSize;
                        progress(p);
                    }
                }
                manifest.logicalSize = logicalSize;
                manifest.storedSize = storedSize;

                tempManifest = RepositoryManager.VersionPath(repoRoot, manifest.versionId) + ".tmp";
                JsonUtil.WriteFile(tempManifest, manifest);
                File.Move(PathUtil.Long(tempManifest), PathUtil.Long(RepositoryManager.VersionPath(repoRoot, manifest.versionId)));
                tempManifest = null;

                VersionSummary summary = new VersionSummary();
                summary.versionId = manifest.versionId;
                summary.createdAt = manifest.createdAt;
                summary.note = manifest.note;
                summary.tags = manifest.tags;
                summary.sourceType = manifest.sourceType;
                summary.logicalSize = manifest.logicalSize;
                summary.storedSize = manifest.storedSize;
                summary.fileCount = manifest.fileCount;
                summary.contentDigest = manifest.contentDigest;
                repo.versions.Add(summary);
                RepositoryManager.SaveRepo(repoRoot, repo);

                Dictionary<string, object> okDetails = new Dictionary<string, object>();
                okDetails["versionId"] = summary.versionId;
                okDetails["fileCount"] = summary.fileCount;
                AppContext.Journal(repoRoot, "snapshot", "success", null, okDetails);
                AppContext.Log("snapshot", "success", repo.repoId, null, okDetails);
                return summary;
            }
            catch (OperationCanceledException)
            {
                Cleanup(createdObjects, tempManifest);
                AppContext.Journal(repoRoot, "snapshot", "cancel", null, null);
                error = "已取消";
                return null;
            }
            catch (Exception ex)
            {
                Cleanup(createdObjects, tempManifest);
                AppContext.Journal(repoRoot, "snapshot", "fail", null, new Dictionary<string, object> { { "error", ex.Message } });
                AppContext.Log("snapshot", "fail", repo.repoId, null, new Dictionary<string, object> { { "error", ex.Message } });
                error = ex.Message;
                return null;
            }
            finally
            {
                LockManager.Release(repoRoot);
            }
        }

        private static void Cleanup(List<string> createdObjects, string tempManifest)
        {
            foreach (string path in createdObjects)
            {
                try { FileUtil.DeleteFile(path); } catch { }
            }
            if (!string.IsNullOrEmpty(tempManifest))
            {
                try { FileUtil.DeleteFile(tempManifest); } catch { }
            }
        }

        public static void RestoreVersionToWorkspace(string repoRoot, VersionManifest manifest, CancellationToken token)
        {
            FileUtil.DeleteTreeContents(repoRoot);
            foreach (FileEntry entry in manifest.entries)
            {
                if (token.IsCancellationRequested) throw new OperationCanceledException();
                string target = Path.Combine(repoRoot, entry.path.Replace('/', Path.DirectorySeparatorChar));
                ObjectStore.ExtractTo(repoRoot, entry.objectHash, target);
                FileUtil.SetMtime(target, entry.mtime);
                FileUtil.ApplyAttributes(target, entry.attributes);
            }
            foreach (string dir in manifest.emptyDirs)
            {
                FileUtil.EnsureDirectory(Path.Combine(repoRoot, dir.Replace('/', Path.DirectorySeparatorChar)));
            }
        }

        public static string VerifyVersion(string repoRoot, VersionManifest manifest)
        {
            List<string> hashes = new List<string>();
            foreach (FileEntry entry in manifest.entries)
            {
                if (!hashes.Contains(entry.objectHash)) hashes.Add(entry.objectHash);
            }
            foreach (string hash in hashes)
            {
                if (!ObjectStore.Verify(repoRoot, hash)) return hash;
            }
            if (!string.Equals(manifest.contentDigest, ComputeContentDigest(manifest.entries, manifest.emptyDirs), StringComparison.OrdinalIgnoreCase))
                return "manifest-digest";
            return null;
        }
    }
}
