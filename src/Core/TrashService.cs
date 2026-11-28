using System;
using System.Collections.Generic;
using System.IO;

namespace VcManager.Core
{
    internal static class TrashService
    {
        public static List<VersionSummary> List(string repoRoot)
        {
            List<VersionSummary> result = new List<VersionSummary>();
            Repo repo = RepositoryManager.LoadRepo(repoRoot);
            if (repo == null) return result;
            foreach (VersionSummary version in repo.versions)
            {
                if (version.deleted) result.Add(version);
            }
            return result;
        }

        public static bool SoftDelete(string repoRoot, string versionId, out string error)
        {
            error = null;
            Repo repo = RepositoryManager.LoadRepo(repoRoot);
            if (repo == null) { error = "版本库无效"; return false; }
            VersionManifest manifest = RepositoryManager.LoadManifest(repoRoot, versionId);
            if (manifest == null) { error = "版本不存在"; return false; }
            foreach (VersionSummary version in repo.versions)
            {
                if (string.Equals(version.versionId, versionId, StringComparison.OrdinalIgnoreCase))
                {
                    version.deleted = true;
                    version.deletedAt = TimeUtil.Now();
                    break;
                }
            }
            RepositoryManager.SaveTrashManifest(repoRoot, manifest);
            RepositoryManager.SaveRepo(repoRoot, repo);
            AppContext.Journal(repoRoot, "trash", "success", null, new Dictionary<string, object> { { "versionId", versionId } });
            return true;
        }

        public static bool Restore(string repoRoot, string versionId, out string error)
        {
            error = null;
            Repo repo = RepositoryManager.LoadRepo(repoRoot);
            if (repo == null) { error = "版本库无效"; return false; }
            foreach (VersionSummary version in repo.versions)
            {
                if (string.Equals(version.versionId, versionId, StringComparison.OrdinalIgnoreCase))
                {
                    version.deleted = false;
                    version.deletedAt = null;
                    break;
                }
            }
            RepositoryManager.SaveRepo(repoRoot, repo);
            string trashPath = RepositoryManager.TrashPath(repoRoot, versionId);
            if (File.Exists(PathUtil.Long(trashPath))) FileUtil.DeleteFile(trashPath);
            AppContext.Journal(repoRoot, "trash-restore", "success", null, new Dictionary<string, object> { { "versionId", versionId } });
            return true;
        }

        public static bool Purge(string repoRoot, string versionId, out string error)
        {
            error = null;
            Repo repo = RepositoryManager.LoadRepo(repoRoot);
            if (repo == null) { error = "版本库无效"; return false; }
            for (int i = repo.versions.Count - 1; i >= 0; i--)
            {
                if (string.Equals(repo.versions[i].versionId, versionId, StringComparison.OrdinalIgnoreCase)) repo.versions.RemoveAt(i);
            }
            RepositoryManager.SaveRepo(repoRoot, repo);
            FileUtil.DeleteFile(RepositoryManager.VersionPath(repoRoot, versionId));
            FileUtil.DeleteFile(RepositoryManager.TrashPath(repoRoot, versionId));
            GC(repoRoot);
            AppContext.Journal(repoRoot, "trash-purge", "success", null, new Dictionary<string, object> { { "versionId", versionId } });
            return true;
        }

        public static void Clear(string repoRoot)
        {
            Repo repo = RepositoryManager.LoadRepo(repoRoot);
            if (repo == null) return;
            List<string> ids = new List<string>();
            foreach (VersionSummary version in repo.versions) if (version.deleted) ids.Add(version.versionId);
            string dummy;
            foreach (string id in ids) Purge(repoRoot, id, out dummy);
        }

        public static int AutoCleanup(string repoRoot)
        {
            Repo repo = RepositoryManager.LoadRepo(repoRoot);
            if (repo == null || repo.settings.trashPolicy == null) return 0;
            if (!string.Equals(repo.settings.trashPolicy.mode, "days", StringComparison.OrdinalIgnoreCase)) return 0;
            int days = repo.settings.trashPolicy.days.HasValue ? repo.settings.trashPolicy.days.Value : 0;
            if (days <= 0) return 0;
            DateTime cutoff = DateTime.UtcNow.AddDays(-days);
            List<string> expired = new List<string>();
            foreach (VersionSummary version in repo.versions)
            {
                if (!version.deleted || string.IsNullOrEmpty(version.deletedAt)) continue;
                DateTime deleted = TimeUtil.Parse(version.deletedAt);
                if (deleted != DateTime.MinValue && deleted < cutoff) expired.Add(version.versionId);
            }
            string dummy;
            foreach (string id in expired) Purge(repoRoot, id, out dummy);
            return expired.Count;
        }

        public static int GC(string repoRoot)
        {
            HashSet<string> referenced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            CollectReferences(RepositoryManager.VersionsDir(repoRoot), referenced);
            CollectReferences(RepositoryManager.TrashDir(repoRoot), referenced);

            int removed = 0;
            foreach (string hash in ObjectStore.ListAllObjects(repoRoot))
            {
                if (referenced.Contains(hash)) continue;
                FileUtil.DeleteFile(ObjectStore.GetPath(repoRoot, hash));
                removed++;
            }
            return removed;
        }

        private static void CollectReferences(string dir, HashSet<string> hashes)
        {
            if (!Directory.Exists(PathUtil.Long(dir))) return;
            foreach (string file in Directory.GetFiles(PathUtil.Long(dir), "*.json", SearchOption.TopDirectoryOnly))
            {
                try
                {
                    VersionManifest manifest = JsonUtil.ReadFile<VersionManifest>(PathUtil.Short(file));
                    if (manifest == null || manifest.entries == null) continue;
                    foreach (FileEntry entry in manifest.entries)
                    {
                        if (!string.IsNullOrEmpty(entry.objectHash)) hashes.Add(entry.objectHash);
                    }
                }
                catch { }
            }
        }
    }
}
