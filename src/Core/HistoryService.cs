using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace VcManager.Core
{
    internal class ExternalChange
    {
        public string path { get; set; }
        public string type { get; set; }
        public string detail { get; set; }
    }

    internal enum CutbackChoice { Discard, SaveExternal, Cancel }

    internal static class HistoryService
    {
        public static bool IsHistoryMode(string repoRoot)
        {
            Repo repo = RepositoryManager.LoadRepo(repoRoot);
            return repo != null && repo.currentSession != null;
        }

        private static string SessionDir(string repoRoot, string sessionId)
        {
            return Path.Combine(RepositoryManager.StagingRoot(repoRoot), sessionId);
        }

        public static SessionInfo Enter(string repoRoot, string versionId, out string error)
        {
            error = null;
            Repo repo = RepositoryManager.LoadRepo(repoRoot);
            if (repo == null) { error = "版本库无效"; return null; }
            if (repo.currentSession != null) { error = "已经处于历史查看模式"; return null; }
            VersionManifest manifest = RepositoryManager.LoadManifest(repoRoot, versionId);
            if (manifest == null) { error = "版本不存在"; return null; }
            string lockError;
            if (!LockManager.Acquire(repoRoot, "history-enter", out lockError)) { error = lockError; return null; }

            SessionInfo session = new SessionInfo();
            session.sessionId = IdUtil.NewGuid();
            session.repoId = repo.repoId;
            session.createdAt = TimeUtil.Now();
            session.sourceVersionId = versionId;
            session.mode = "history-view";
            session.status = "active";
            string dir = SessionDir(repoRoot, session.sessionId);
            string filesDir = Path.Combine(dir, "files");
            try
            {
                ScanResult stagingScan = SnapshotService.ScanWorkspace(repoRoot, repo.ignoreRules, CancellationToken.None, null);
                session.stagingManifest.entries = stagingScan.Entries;
                session.stagingManifest.emptyDirs = stagingScan.EmptyDirs;

                FileUtil.EnsureDirectory(filesDir);
                foreach (FileEntry entry in stagingScan.Entries)
                {
                    string source = Path.Combine(repoRoot, entry.path.Replace('/', Path.DirectorySeparatorChar));
                    string target = Path.Combine(filesDir, entry.path.Replace('/', Path.DirectorySeparatorChar));
                    FileUtil.CopyFile(source, target, true);
                }
                foreach (string empty in stagingScan.EmptyDirs)
                {
                    FileUtil.EnsureDirectory(Path.Combine(filesDir, empty.Replace('/', Path.DirectorySeparatorChar)));
                }

                AttrsInfo attrs = new AttrsInfo();
                foreach (FileEntry entry in stagingScan.Entries)
                {
                    attrs.items.Add(new AttrRecord { path = entry.path, attributes = entry.attributes, mtime = entry.mtime });
                }
                JsonUtil.WriteFile(Path.Combine(dir, "attrs.json"), attrs);
                JsonUtil.WriteFile(Path.Combine(dir, "staging.json"), session);

                SnapshotService.RestoreVersionToWorkspace(repoRoot, manifest, CancellationToken.None);
                SetAllReadOnly(repoRoot, manifest, true);

                BaselineInfo baseline = new BaselineInfo();
                foreach (FileEntry entry in manifest.entries)
                {
                    baseline.entries.Add(new BaselineEntry
                    {
                        path = entry.path,
                        size = entry.size,
                        mtime = entry.mtime,
                        objectHash = entry.objectHash
                    });
                }
                JsonUtil.WriteFile(Path.Combine(dir, "baseline.json"), baseline);

                repo.currentSession = session;
                RepositoryManager.SaveRepo(repoRoot, repo);
                Dictionary<string, object> details = new Dictionary<string, object>();
                details["sessionId"] = session.sessionId;
                details["versionId"] = versionId;
                AppContext.Journal(repoRoot, "history-enter", "success", session.sessionId, details);
                return session;
            }
            catch (Exception ex)
            {
                try { FileUtil.DeleteTree(dir); } catch { }
                AppContext.Journal(repoRoot, "history-enter", "fail", session.sessionId, new Dictionary<string, object> { { "error", ex.Message } });
                error = ex.Message;
                return null;
            }
            finally
            {
                LockManager.Release(repoRoot);
            }
        }

        private static void SetAllReadOnly(string repoRoot, VersionManifest manifest, bool readOnly)
        {
            foreach (FileEntry entry in manifest.entries)
            {
                string path = Path.Combine(repoRoot, entry.path.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(PathUtil.Long(path))) continue;
                FileAttributes current = File.GetAttributes(PathUtil.Long(path));
                if (readOnly) current |= FileAttributes.ReadOnly;
                else current &= ~FileAttributes.ReadOnly;
                File.SetAttributes(PathUtil.Long(path), current);
            }
        }

        public static List<ExternalChange> DetectChanges(string repoRoot, SessionInfo session)
        {
            List<ExternalChange> changes = new List<ExternalChange>();
            Repo repo = RepositoryManager.LoadRepo(repoRoot);
            if (repo == null || session == null) return changes;
            string dir = SessionDir(repoRoot, session.sessionId);
            BaselineInfo baseline = JsonUtil.ReadFile<BaselineInfo>(Path.Combine(dir, "baseline.json"));
            if (baseline == null) return changes;

            Dictionary<string, BaselineEntry> baselineMap = new Dictionary<string, BaselineEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (BaselineEntry item in baseline.entries) baselineMap[item.path] = item;
            ScanResult current = SnapshotService.ScanWorkspace(repoRoot, repo.ignoreRules, CancellationToken.None, null);
            Dictionary<string, FileEntry> currentMap = new Dictionary<string, FileEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (FileEntry entry in current.Entries) currentMap[entry.path] = entry;

            foreach (BaselineEntry item in baseline.entries)
            {
                if (!currentMap.ContainsKey(item.path))
                {
                    changes.Add(new ExternalChange { path = item.path, type = "已删除", detail = "历史查看期间文件被删除" });
                }
            }
            foreach (FileEntry entry in current.Entries)
            {
                BaselineEntry baseEntry;
                if (!baselineMap.TryGetValue(entry.path, out baseEntry))
                {
                    changes.Add(new ExternalChange { path = entry.path, type = "新增", detail = "历史查看期间新增文件" });
                    continue;
                }
                string baseMtime = baseEntry.mtime;
                bool sizeChanged = entry.size != baseEntry.size;
                bool mtimeChanged = !string.Equals(entry.mtime, baseMtime, StringComparison.OrdinalIgnoreCase);
                if (!sizeChanged && !mtimeChanged) continue;
                string hash = FileUtil.ComputeSha256(Path.Combine(repoRoot, entry.path.Replace('/', Path.DirectorySeparatorChar)), CancellationToken.None);
                if (!string.Equals(hash, baseEntry.objectHash, StringComparison.OrdinalIgnoreCase))
                {
                    changes.Add(new ExternalChange
                    {
                        path = entry.path,
                        type = "已修改",
                        detail = (sizeChanged ? "大小不同 " : "") + (mtimeChanged ? "时间不同 " : "") + "哈希不同"
                    });
                }
            }
            return changes;
        }

        public static bool Cutback(string repoRoot, CutbackChoice choice, out string error, out List<ExternalChange> changes)
        {
            error = null;
            changes = new List<ExternalChange>();
            Repo repo = RepositoryManager.LoadRepo(repoRoot);
            if (repo == null || repo.currentSession == null) { error = "没有进行中的历史查看"; return false; }
            SessionInfo session = repo.currentSession;
            string lockError;
            if (!LockManager.Acquire(repoRoot, "history-cutback", out lockError)) { error = lockError; return false; }

            try
            {
                changes = DetectChanges(repoRoot, session);
                if (changes.Count > 0 && choice == CutbackChoice.Cancel)
                {
                    return false;
                }

                if (changes.Count > 0 && choice == CutbackChoice.SaveExternal)
                {
                    string recovery = Path.Combine(repoRoot, ".vcmanager", "recovery", "external-" + session.sessionId);
                    FileUtil.EnsureDirectory(recovery);
                    foreach (ExternalChange change in changes)
                    {
                        string source = Path.Combine(repoRoot, change.path.Replace('/', Path.DirectorySeparatorChar));
                        if (!File.Exists(PathUtil.Long(source))) continue;
                        string target = Path.Combine(recovery, change.path.Replace('/', Path.DirectorySeparatorChar));
                        FileUtil.CopyFile(source, target, true);
                    }
                }

                string dir = SessionDir(repoRoot, session.sessionId);
                string filesDir = Path.Combine(dir, "files");
                FileUtil.DeleteTreeContents(repoRoot);
                foreach (FileEntry entry in session.stagingManifest.entries)
                {
                    string source = Path.Combine(filesDir, entry.path.Replace('/', Path.DirectorySeparatorChar));
                    string target = Path.Combine(repoRoot, entry.path.Replace('/', Path.DirectorySeparatorChar));
                    if (!File.Exists(PathUtil.Long(source))) continue;
                    FileUtil.CopyFile(source, target, true);
                }
                foreach (string empty in session.stagingManifest.emptyDirs)
                {
                    FileUtil.EnsureDirectory(Path.Combine(repoRoot, empty.Replace('/', Path.DirectorySeparatorChar)));
                }

                AttrsInfo attrs = JsonUtil.ReadFile<AttrsInfo>(Path.Combine(dir, "attrs.json"));
                if (attrs != null)
                {
                    foreach (AttrRecord record in attrs.items)
                    {
                        string path = Path.Combine(repoRoot, record.path.Replace('/', Path.DirectorySeparatorChar));
                        if (!File.Exists(PathUtil.Long(path))) continue;
                        FileUtil.SetMtime(path, record.mtime);
                        FileUtil.ApplyAttributes(path, record.attributes);
                    }
                }

                FileUtil.DeleteTree(dir);
                repo.currentSession = null;
                RepositoryManager.SaveRepo(repoRoot, repo);
                Dictionary<string, object> details = new Dictionary<string, object>();
                details["sessionId"] = session.sessionId;
                details["choice"] = choice.ToString();
                AppContext.Journal(repoRoot, "history-cutback", "success", session.sessionId, details);
                return true;
            }
            catch (Exception ex)
            {
                AppContext.Journal(repoRoot, "history-cutback", "fail", session.sessionId, new Dictionary<string, object> { { "error", ex.Message } });
                error = ex.Message;
                return false;
            }
            finally
            {
                LockManager.Release(repoRoot);
            }
        }

        public static List<SessionInfo> FindIncompleteSessions()
        {
            List<SessionInfo> result = new List<SessionInfo>();
            RepoRegistry registry = AppContext.LoadRegistry();
            foreach (RepoIndexEntry entry in registry.repos)
            {
                string path = RepositoryManager.ResolvePath(entry);
                if (path == null) continue;
                Repo repo = RepositoryManager.LoadRepo(path);
                if (repo != null && repo.currentSession != null)
                {
                    SessionInfo copy = repo.currentSession;
                    result.Add(copy);
                }
            }
            return result;
        }

        public static string DescribeSession(SessionInfo session, out string repoPath)
        {
            repoPath = null;
            if (session == null) return "未知会话";
            RepoIndexEntry entry = RepositoryManager.FindByRepoId(session.repoId);
            if (entry != null) repoPath = RepositoryManager.ResolvePath(entry);
            Repo repo = repoPath == null ? null : RepositoryManager.LoadRepo(repoPath);
            string name = repo == null ? session.repoId : repo.name;
            return name + " / " + session.sessionId + " / " + session.createdAt;
        }
    }
}
