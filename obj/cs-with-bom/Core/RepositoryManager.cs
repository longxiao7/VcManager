using System;
using System.Collections.Generic;
using System.IO;

namespace VcManager.Core
{
    internal static class RepositoryManager
    {
        public static string RepoJsonPath(string repoRoot) { return Path.Combine(repoRoot, ".vcmanager", "repo.json"); }
        public static string VersionsDir(string repoRoot) { return Path.Combine(repoRoot, ".vcmanager", "versions"); }
        public static string VersionPath(string repoRoot, string versionId) { return Path.Combine(VersionsDir(repoRoot), versionId + ".json"); }
        public static string TrashDir(string repoRoot) { return Path.Combine(repoRoot, ".vcmanager", "trash", "versions"); }
        public static string TrashPath(string repoRoot, string versionId) { return Path.Combine(TrashDir(repoRoot), versionId + ".json"); }
        public static string StagingRoot(string repoRoot)
        {
            Repo repo = LoadRepo(repoRoot);
            string configured = repo != null && repo.settings != null ? repo.settings.stagingPath : null;
            if (string.IsNullOrEmpty(configured)) configured = ".vcmanager/staging";
            if (Path.IsPathRooted(configured)) return configured;
            return Path.Combine(repoRoot, configured.Replace('/', Path.DirectorySeparatorChar));
        }

        public static bool IsRepo(string path)
        {
            return File.Exists(PathUtil.Long(RepoJsonPath(path)));
        }

        public static Repo LoadRepo(string repoRoot)
        {
            if (string.IsNullOrEmpty(repoRoot)) return null;
            string path = RepoJsonPath(repoRoot);
            if (!File.Exists(PathUtil.Long(path))) return null;
            Repo repo = JsonUtil.ReadFile<Repo>(path);
            if (repo == null) return null;
            if (repo.schemaVersion == 0) repo.schemaVersion = 1;
            if (repo.ignoreRules == null) repo.ignoreRules = Defaults.NewIgnoreRules();
            if (repo.settings == null) repo.settings = new RepoSettings();
            if (repo.settings.trashPolicy == null) repo.settings.trashPolicy = new TrashPolicy();
            if (repo.versions == null) repo.versions = new List<VersionSummary>();
            foreach (VersionSummary version in repo.versions)
            {
                if (version.tags == null) version.tags = new List<string>();
            }
            return repo;
        }

        public static void SaveRepo(string repoRoot, Repo repo)
        {
            JsonUtil.WriteFile(RepoJsonPath(repoRoot), repo);
        }

        public static VersionManifest LoadManifest(string repoRoot, string versionId)
        {
            string path = VersionPath(repoRoot, versionId);
            if (!File.Exists(PathUtil.Long(path))) return null;
            return JsonUtil.ReadFile<VersionManifest>(path);
        }

        public static void SaveManifest(string repoRoot, VersionManifest manifest)
        {
            FileUtil.EnsureDirectory(VersionsDir(repoRoot));
            JsonUtil.WriteFile(VersionPath(repoRoot, manifest.versionId), manifest);
        }

        public static VersionManifest LoadTrashManifest(string repoRoot, string versionId)
        {
            string path = TrashPath(repoRoot, versionId);
            if (!File.Exists(PathUtil.Long(path))) return null;
            return JsonUtil.ReadFile<VersionManifest>(path);
        }

        public static void SaveTrashManifest(string repoRoot, VersionManifest manifest)
        {
            FileUtil.EnsureDirectory(TrashDir(repoRoot));
            JsonUtil.WriteFile(TrashPath(repoRoot, manifest.versionId), manifest);
        }

        public static string CreateRepo(string parent, string name, out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(name)) { error = "库名不能为空"; return null; }
            string root = Path.Combine(Path.GetFullPath(parent), name);
            if (File.Exists(PathUtil.Long(root))) { error = "同名文件已存在"; return null; }
            if (!Directory.Exists(PathUtil.Long(root))) FileUtil.EnsureDirectory(root);
            if (IsRepo(root)) { error = "该目录已经是版本库"; return null; }

            FileUtil.EnsureDirectory(Path.Combine(root, ".vcmanager", "objects"));
            FileUtil.EnsureDirectory(VersionsDir(root));
            FileUtil.EnsureDirectory(StagingRootFromNew(root));
            FileUtil.EnsureDirectory(TrashDir(root));

            Repo repo = new Repo();
            repo.repoId = IdUtil.NewGuid();
            repo.name = name;
            repo.createdAt = TimeUtil.Now();
            AppSettings settings = AppContext.LoadSettings();
            repo.ignoreRules = new List<string>(settings.defaultIgnoreRules);
            repo.settings.compressionLevel = settings.compressionLevel;
            repo.settings.stagingPath = settings.stagingPath;
            repo.settings.trashPolicy.mode = settings.trashMode;
            repo.settings.trashPolicy.days = settings.trashDays;
            SaveRepo(root, repo);
            Register(root, repo);
            AppContext.Journal(root, "create-repo", "success", null, null);
            return root;
        }

        private static string StagingRootFromNew(string root)
        {
            return Path.Combine(root, ".vcmanager", "staging");
        }

        public static string ImportFolder(string folder, out string error, out bool initialized)
        {
            error = null;
            initialized = false;
            if (!Directory.Exists(PathUtil.Long(folder))) { error = "目录不存在"; return null; }
            string root = Path.GetFullPath(folder);
            Repo repo = LoadRepo(root);
            if (repo == null)
            {
                AppSettings settings = AppContext.LoadSettings();
                FileUtil.EnsureDirectory(Path.Combine(root, ".vcmanager", "objects"));
                FileUtil.EnsureDirectory(VersionsDir(root));
                FileUtil.EnsureDirectory(Path.Combine(root, ".vcmanager", "staging"));
                FileUtil.EnsureDirectory(TrashDir(root));
                repo = new Repo();
                repo.repoId = IdUtil.NewGuid();
                repo.name = Path.GetFileName(root.TrimEnd(Path.DirectorySeparatorChar));
                repo.createdAt = TimeUtil.Now();
                repo.ignoreRules = new List<string>(settings.defaultIgnoreRules);
                repo.settings.compressionLevel = settings.compressionLevel;
                repo.settings.stagingPath = settings.stagingPath;
                repo.settings.trashPolicy.mode = settings.trashMode;
                repo.settings.trashPolicy.days = settings.trashDays;
                SaveRepo(root, repo);
                initialized = true;
            }
            Register(root, repo);
            AppContext.Journal(root, "import-folder", "success", null, null);
            return root;
        }

        public static void Register(string root, Repo repo)
        {
            RepoRegistry registry = AppContext.LoadRegistry();
            string full = Path.GetFullPath(root);
            RepoIndexEntry found = null;
            foreach (RepoIndexEntry item in registry.repos)
            {
                if (string.Equals(item.path, full, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(item.repoId, repo.repoId, StringComparison.OrdinalIgnoreCase)) { found = item; break; }
            }
            if (found == null)
            {
                found = new RepoIndexEntry();
                registry.repos.Add(found);
            }
            found.path = full;
            found.repoId = repo.repoId;
            found.name = repo.name;
            if (string.IsNullOrEmpty(found.addedAt)) found.addedAt = TimeUtil.Now();
            AppContext.SaveRegistry(registry);
        }

        public static void Unregister(string repoId)
        {
            RepoRegistry registry = AppContext.LoadRegistry();
            for (int i = registry.repos.Count - 1; i >= 0; i--)
            {
                if (string.Equals(registry.repos[i].repoId, repoId, StringComparison.OrdinalIgnoreCase)) registry.repos.RemoveAt(i);
            }
            AppContext.SaveRegistry(registry);
        }

        public static RepoIndexEntry FindByRepoId(string repoId)
        {
            RepoRegistry registry = AppContext.LoadRegistry();
            foreach (RepoIndexEntry item in registry.repos)
            {
                if (string.Equals(item.repoId, repoId, StringComparison.OrdinalIgnoreCase)) return item;
            }
            return null;
        }

        public static string ResolvePath(RepoIndexEntry entry)
        {
            if (entry == null) return null;
            if (Directory.Exists(PathUtil.Long(entry.path)) && IsValidRepoAt(entry.path, entry.repoId)) return entry.path;
            return null;
        }

        public static bool IsValidRepoAt(string path, string repoId)
        {
            Repo repo = LoadRepo(path);
            return repo != null && string.Equals(repo.repoId, repoId, StringComparison.OrdinalIgnoreCase);
        }

        public static bool Relocate(string repoId, string newPath, out string error)
        {
            error = null;
            if (!IsValidRepoAt(newPath, repoId)) { error = "目标目录的 repoId 与注册信息不一致"; return false; }
            RepoRegistry registry = AppContext.LoadRegistry();
            foreach (RepoIndexEntry item in registry.repos)
            {
                if (string.Equals(item.repoId, repoId, StringComparison.OrdinalIgnoreCase))
                {
                    item.path = Path.GetFullPath(newPath);
                    AppContext.SaveRegistry(registry);
                    return true;
                }
            }
            error = "未找到注册记录";
            return false;
        }

        public static void DeleteRepo(string repoRoot, bool createBackup, out string error)
        {
            error = null;
            Repo repo = LoadRepo(repoRoot);
            if (repo == null) { error = "不是有效版本库"; return; }
            if (createBackup)
            {
                string backupRoot = Path.Combine(AppContext.AppDataDir, "backups", repo.repoId + "-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture));
                FileUtil.EnsureDirectory(Path.GetDirectoryName(backupRoot));
                FileUtil.CopyTree(repoRoot, backupRoot, null);
            }
            FileUtil.DeleteTree(repoRoot);
            Unregister(repo.repoId);
            AppContext.Log("delete-repo", "success", repo.repoId, null, null);
        }

        public static string BranchCopy(string sourceRoot, string targetParent, string newName, out string error)
        {
            error = null;
            Repo source = LoadRepo(sourceRoot);
            if (source == null) { error = "源库无效"; return null; }
            if (string.IsNullOrWhiteSpace(newName)) { error = "新库名不能为空"; return null; }
            string target = Path.Combine(Path.GetFullPath(targetParent), newName);
            if (Directory.Exists(PathUtil.Long(target))) { error = "目标目录已存在"; return null; }
            FileUtil.EnsureDirectory(target);
            FileUtil.CopyTree(sourceRoot, target, null);

            Repo copy = LoadRepo(target);
            if (copy == null) { error = "复制后元数据损坏"; return null; }
            string oldId = copy.repoId;
            copy.repoId = IdUtil.NewGuid();
            copy.name = newName;
            copy.createdAt = TimeUtil.Now();
            copy.origin = new OriginInfo();
            copy.origin.repoId = oldId;
            copy.origin.versionId = source.versions.Count > 0 ? source.versions[0].versionId : null;
            copy.origin.copiedAt = TimeUtil.Now();
            copy.currentSession = null;
            SaveRepo(target, copy);
            Register(target, copy);
            AppContext.Journal(target, "branch-copy", "success", null, null);
            return target;
        }

        public static List<RepoIndexEntry> Search(string query)
        {
            RepoRegistry registry = AppContext.LoadRegistry();
            List<RepoIndexEntry> result = new List<RepoIndexEntry>();
            if (string.IsNullOrWhiteSpace(query)) { result.AddRange(registry.repos); return result; }
            string q = query.ToLowerInvariant();
            foreach (RepoIndexEntry entry in registry.repos)
            {
                bool hit = (entry.name != null && entry.name.ToLowerInvariant().Contains(q)) ||
                           (entry.path != null && entry.path.ToLowerInvariant().Contains(q));
                if (!hit)
                {
                    string path = ResolvePath(entry);
                    if (path != null)
                    {
                        Repo repo = LoadRepo(path);
                        if (repo != null)
                        {
                            foreach (VersionSummary version in repo.versions)
                            {
                                if ((version.note != null && version.note.ToLowerInvariant().Contains(q))) { hit = true; break; }
                                foreach (string tag in version.tags)
                                {
                                    if (tag != null && tag.ToLowerInvariant().Contains(q)) { hit = true; break; }
                                }
                                if (hit) break;
                            }
                        }
                    }
                }
                if (hit) result.Add(entry);
            }
            return result;
        }

        public static List<VersionSummary> Versions(string repoRoot, bool includeDeleted)
        {
            Repo repo = LoadRepo(repoRoot);
            List<VersionSummary> result = new List<VersionSummary>();
            if (repo == null) return result;
            foreach (VersionSummary version in repo.versions)
            {
                if (includeDeleted || !version.deleted) result.Add(version);
            }
            result.Sort(delegate(VersionSummary a, VersionSummary b)
            {
                return string.Compare(b.createdAt, a.createdAt, StringComparison.Ordinal);
            });
            return result;
        }
    }
}
