using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.IO.Compression;
using System.Threading;

namespace VcManager.Core
{
    internal class ImportConflict
    {
        public string versionId { get; set; }
        public string createdAt { get; set; }
        public string note { get; set; }
        public int fileCount { get; set; }
        public string choice { get; set; }
    }

    internal static class TransferService
    {
        private static string TempWorkDir()
        {
            string dir = Path.Combine(AppContext.TempDir, Guid.NewGuid().ToString("N"));
            FileUtil.EnsureDirectory(dir);
            return dir;
        }

        private static void CopyAll(string source, string destination, List<string> excludedTopLevel)
        {
            FileUtil.EnsureDirectory(destination);
            foreach (string file in Directory.GetFiles(PathUtil.Long(source), "*", SearchOption.TopDirectoryOnly))
            {
                string name = Path.GetFileName(PathUtil.Short(file));
                if (excludedTopLevel != null && excludedTopLevel.Contains(name, StringComparer.OrdinalIgnoreCase)) continue;
                FileUtil.CopyFile(PathUtil.Short(file), Path.Combine(destination, name), true);
            }
            foreach (string dir in Directory.GetDirectories(PathUtil.Long(source), "*", SearchOption.TopDirectoryOnly))
            {
                string name = Path.GetFileName(PathUtil.Short(dir));
                if (excludedTopLevel != null && excludedTopLevel.Contains(name, StringComparer.OrdinalIgnoreCase)) continue;
                string target = Path.Combine(destination, name);
                FileUtil.CopyTree(PathUtil.Short(dir), target, null);
            }
        }

        private static void ApplyPackageToRepo(string extractDir, string targetRepoRoot, bool includeWorking, bool includeStaging)
        {
            FileUtil.EnsureDirectory(Path.Combine(targetRepoRoot, ".vcmanager"));
            string repoJson = Path.Combine(extractDir, "repo.json");
            if (File.Exists(PathUtil.Long(repoJson)))
                FileUtil.CopyFile(repoJson, Path.Combine(targetRepoRoot, ".vcmanager", "repo.json"), false);

            string versions = Path.Combine(extractDir, "versions");
            if (Directory.Exists(PathUtil.Long(versions)))
                CopyAll(versions, Path.Combine(targetRepoRoot, ".vcmanager", "versions"), null);
            string objects = Path.Combine(extractDir, "objects");
            if (Directory.Exists(PathUtil.Long(objects)))
                CopyAll(objects, Path.Combine(targetRepoRoot, ".vcmanager", "objects"), null);

            if (includeWorking)
            {
                string working = Path.Combine(extractDir, "working");
                if (Directory.Exists(PathUtil.Long(working))) CopyAll(working, targetRepoRoot, null);
            }
            if (includeStaging)
            {
                string staging = Path.Combine(extractDir, "staging");
                if (Directory.Exists(PathUtil.Long(staging)))
                    CopyAll(staging, RepositoryManager.StagingRoot(targetRepoRoot), null);
            }
        }

        public static string ExportPack(string repoRoot, string outputPath, bool includeWorking, bool includeStaging, out string error)
        {
            error = null;
            Repo repo = RepositoryManager.LoadRepo(repoRoot);
            if (repo == null) { error = "版本库无效"; return null; }
            string work = TempWorkDir();
            try
            {
                FileUtil.CopyFile(RepositoryManager.RepoJsonPath(repoRoot), Path.Combine(work, "repo.json"), false);
                CopyAll(RepositoryManager.VersionsDir(repoRoot), Path.Combine(work, "versions"), null);
                CopyAll(Path.Combine(repoRoot, ".vcmanager", "objects"), Path.Combine(work, "objects"), null);
                if (includeWorking) CopyAll(repoRoot, Path.Combine(work, "working"), new List<string> { ".vcmanager" });
                if (includeStaging && Directory.Exists(PathUtil.Long(RepositoryManager.StagingRoot(repoRoot))))
                    CopyAll(RepositoryManager.StagingRoot(repoRoot), Path.Combine(work, "staging"), null);

                PackageManifest manifest = new PackageManifest();
                manifest.packageType = "repo";
                manifest.appVersion = AppContext.AppVersion;
                manifest.exportedAt = TimeUtil.Now();
                manifest.repoId = repo.repoId;
                manifest.repoName = repo.name;
                manifest.includeWorking = includeWorking;
                manifest.includeStaging = includeStaging;
                manifest.versionsCount = Directory.GetFiles(PathUtil.Long(Path.Combine(work, "versions")), "*.json", SearchOption.TopDirectoryOnly).Length;
                manifest.objectsCount = Directory.GetFiles(PathUtil.Long(Path.Combine(work, "objects")), "*.zip", SearchOption.AllDirectories).Length;

                List<string> files = new List<string>();
                foreach (string file in Directory.GetFiles(PathUtil.Long(work), "*", SearchOption.AllDirectories))
                {
                    string rel = PathUtil.RelativeTo(work, PathUtil.Short(file));
                    if (rel.Equals("manifest.json", StringComparison.OrdinalIgnoreCase)) continue;
                    files.Add(rel);
                }
                files.Sort(StringComparer.Ordinal);
                foreach (string rel in files)
                {
                    string path = Path.Combine(work, rel.Replace('/', Path.DirectorySeparatorChar));
                    PackageFile info = new PackageFile();
                    info.path = rel;
                    info.sha256 = FileUtil.ComputeSha256(path, CancellationToken.None);
                    info.size = new FileInfo(PathUtil.Long(path)).Length;
                    manifest.files.Add(info);
                }
                JsonUtil.WriteFile(Path.Combine(work, "manifest.json"), manifest);

                string fullOutput = Path.GetFullPath(outputPath);
                FileUtil.EnsureDirectory(Path.GetDirectoryName(fullOutput));
                if (File.Exists(PathUtil.Long(fullOutput))) FileUtil.DeleteFile(fullOutput);
                ZipFile.CreateFromDirectory(PathUtil.Long(work), PathUtil.Long(fullOutput), CompressionLevel.Optimal, false);

                Dictionary<string, object> details = new Dictionary<string, object>();
                details["versions"] = manifest.versionsCount;
                details["objects"] = manifest.objectsCount;
                details["size"] = new FileInfo(PathUtil.Long(fullOutput)).Length;
                AppContext.Journal(repoRoot, "export", "success", null, details);
                return fullOutput;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                AppContext.Journal(repoRoot, "export", "fail", null, new Dictionary<string, object> { { "error", ex.Message } });
                return null;
            }
            finally
            {
                try { FileUtil.DeleteTree(work); } catch { }
            }
        }

        public static string ExportVersionPack(string repoRoot, string versionId, string outputPath, out string error)
        {
            error = null;
            Repo repo = RepositoryManager.LoadRepo(repoRoot);
            VersionManifest manifest = RepositoryManager.LoadManifest(repoRoot, versionId);
            if (repo == null || manifest == null) { error = "版本库或版本无效"; return null; }
            string work = TempWorkDir();
            try
            {
                FileUtil.EnsureDirectory(Path.Combine(work, "versions"));
                FileUtil.CopyFile(RepositoryManager.VersionPath(repoRoot, versionId), Path.Combine(work, "versions", versionId + ".json"), false);
                HashSet<string> hashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (FileEntry entry in manifest.entries) hashes.Add(entry.objectHash);
                foreach (string hash in hashes)
                {
                    string source = ObjectStore.GetPath(repoRoot, hash);
                    string destination = Path.Combine(work, "objects", hash.Substring(0, 2), hash + ".zip");
                    FileUtil.EnsureDirectory(Path.GetDirectoryName(destination));
                    File.Copy(PathUtil.Long(source), PathUtil.Long(destination), true);
                }

                PackageManifest package = new PackageManifest();
                package.packageType = "version";
                package.appVersion = AppContext.AppVersion;
                package.exportedAt = TimeUtil.Now();
                package.repoId = repo.repoId;
                package.repoName = repo.name;
                package.versionsCount = 1;
                package.objectsCount = hashes.Count;
                List<string> files = new List<string>();
                foreach (string file in Directory.GetFiles(PathUtil.Long(work), "*", SearchOption.AllDirectories))
                {
                    files.Add(PathUtil.RelativeTo(work, PathUtil.Short(file)));
                }
                files.Sort(StringComparer.Ordinal);
                foreach (string rel in files)
                {
                    string path = Path.Combine(work, rel.Replace('/', Path.DirectorySeparatorChar));
                    package.files.Add(new PackageFile
                    {
                        path = rel,
                        sha256 = FileUtil.ComputeSha256(path, CancellationToken.None),
                        size = new FileInfo(PathUtil.Long(path)).Length
                    });
                }
                JsonUtil.WriteFile(Path.Combine(work, "manifest.json"), package);

                string fullOutput = Path.GetFullPath(outputPath);
                FileUtil.EnsureDirectory(Path.GetDirectoryName(fullOutput));
                if (File.Exists(PathUtil.Long(fullOutput))) FileUtil.DeleteFile(fullOutput);
                ZipFile.CreateFromDirectory(PathUtil.Long(work), PathUtil.Long(fullOutput), CompressionLevel.Optimal, false);
                return fullOutput;
            }
            catch (Exception ex) { error = ex.Message; return null; }
            finally { try { FileUtil.DeleteTree(work); } catch { } }
        }

        public static string ExtractPackage(string packagePath, out PackageManifest manifest, out List<string> issues, out string error)
        {
            error = null;
            issues = new List<string>();
            manifest = null;
            string work = TempWorkDir();
            try
            {
                ZipFile.ExtractToDirectory(PathUtil.Long(packagePath), PathUtil.Long(work));
                manifest = JsonUtil.ReadFile<PackageManifest>(Path.Combine(work, "manifest.json"));
                if (manifest == null) throw new InvalidDataException("包内缺少 manifest.json");
                if (!File.Exists(PathUtil.Long(Path.Combine(work, "repo.json"))) && string.Equals(manifest.packageType, "repo", StringComparison.OrdinalIgnoreCase))
                    issues.Add("包内缺少 repo.json");
                foreach (PackageFile file in manifest.files)
                {
                    string path = Path.Combine(work, file.path.Replace('/', Path.DirectorySeparatorChar));
                    if (!File.Exists(PathUtil.Long(path)))
                    {
                        issues.Add("缺失: " + file.path);
                        continue;
                    }
                    if (new FileInfo(PathUtil.Long(path)).Length != file.size)
                    {
                        issues.Add("大小不符: " + file.path);
                        continue;
                    }
                    string hash = FileUtil.ComputeSha256(path, CancellationToken.None);
                    if (!string.Equals(hash, file.sha256, StringComparison.OrdinalIgnoreCase)) issues.Add("哈希不符: " + file.path);
                }
                return work;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                try { FileUtil.DeleteTree(work); } catch { }
                return null;
            }
        }

        public static List<ImportConflict> GetConflicts(string extractDir, string targetRepoRoot)
        {
            List<ImportConflict> result = new List<ImportConflict>();
            Repo target = RepositoryManager.LoadRepo(targetRepoRoot);
            if (target == null) return result;
            string versionsDir = Path.Combine(extractDir, "versions");
            if (!Directory.Exists(PathUtil.Long(versionsDir))) return result;
            foreach (string file in Directory.GetFiles(PathUtil.Long(versionsDir), "*.json"))
            {
                VersionManifest incoming = JsonUtil.ReadFile<VersionManifest>(PathUtil.Short(file));
                if (incoming == null) continue;
                foreach (VersionSummary existing in target.versions)
                {
                    if (string.Equals(existing.versionId, incoming.versionId, StringComparison.OrdinalIgnoreCase))
                    {
                        result.Add(new ImportConflict
                        {
                            versionId = incoming.versionId,
                            createdAt = incoming.createdAt,
                            note = incoming.note,
                            fileCount = incoming.entries.Count,
                            choice = "skip"
                        });
                        break;
                    }
                }
            }
            return result;
        }

        public static bool Import(string extractDir, string targetParent, string strategy, Dictionary<string, string> conflictChoices, out string error, out List<string> warnings)
        {
            error = null;
            warnings = new List<string>();
            PackageManifest package = JsonUtil.ReadFile<PackageManifest>(Path.Combine(extractDir, "manifest.json"));
            if (package == null) { error = "包清单无效"; return false; }
            Repo incomingRepo = JsonUtil.ReadFile<Repo>(Path.Combine(extractDir, "repo.json"));
            if (incomingRepo == null) { error = "包内 repo.json 无效"; return false; }

            RepoIndexEntry existingEntry = RepositoryManager.FindByRepoId(package.repoId);
            string targetRepoRoot = null;
            Repo target = null;
            if (existingEntry != null) targetRepoRoot = RepositoryManager.ResolvePath(existingEntry);
            if (targetRepoRoot != null) target = RepositoryManager.LoadRepo(targetRepoRoot);

            try
            {
                if (string.Equals(strategy, "new", StringComparison.OrdinalIgnoreCase) || target == null)
                {
                    string baseName = string.IsNullOrEmpty(incomingRepo.name) ? package.repoName : incomingRepo.name;
                    if (string.IsNullOrEmpty(baseName)) baseName = "导入的版本库";
                    targetRepoRoot = Path.Combine(Path.GetFullPath(targetParent), baseName);
                    int suffix = 1;
                    while (Directory.Exists(PathUtil.Long(targetRepoRoot)))
                    {
                        targetRepoRoot = Path.Combine(Path.GetFullPath(targetParent), baseName + "(" + suffix + ")");
                        suffix++;
                    }
                    ApplyPackageToRepo(extractDir, targetRepoRoot, package.includeWorking, package.includeStaging);
                    target = RepositoryManager.LoadRepo(targetRepoRoot);
                    if (target == null) throw new InvalidOperationException("导入后版本库元数据损坏: " + targetRepoRoot);
                    target.repoId = IdUtil.NewGuid();
                    RepositoryManager.SaveRepo(targetRepoRoot, target);
                    RepositoryManager.Register(targetRepoRoot, target);
                    WarnStaging(targetRepoRoot, target, warnings);
                    AppContext.Journal(targetRepoRoot, "import", "success", null, null);
                    return true;
                }

                if (string.Equals(strategy, "overwrite", StringComparison.OrdinalIgnoreCase))
                {
                    string backup = Path.Combine(AppContext.AppDataDir, "backups", target.repoId + "-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture));
                    FileUtil.EnsureDirectory(Path.GetDirectoryName(backup));
                    FileUtil.CopyTree(targetRepoRoot, backup, null);
                    FileUtil.DeleteTree(targetRepoRoot);
                    FileUtil.EnsureDirectory(targetRepoRoot);
                    ApplyPackageToRepo(extractDir, targetRepoRoot, package.includeWorking, package.includeStaging);
                    target = RepositoryManager.LoadRepo(targetRepoRoot);
                    if (target == null) throw new InvalidOperationException("覆盖后版本库元数据损坏: " + targetRepoRoot);
                    RepositoryManager.Register(targetRepoRoot, target);
                    WarnStaging(targetRepoRoot, target, warnings);
                    AppContext.Journal(targetRepoRoot, "import", "success", null, new Dictionary<string, object> { { "backup", backup } });
                    return true;
                }

                if (string.Equals(strategy, "merge", StringComparison.OrdinalIgnoreCase))
                {
                    if (target.currentSession != null) throw new InvalidOperationException("目标库处于历史查看模式，不能合并导入");
                    string versionsDir = Path.Combine(extractDir, "versions");
                    if (!Directory.Exists(PathUtil.Long(versionsDir))) throw new InvalidOperationException("包内缺少 versions 目录");
                    foreach (string file in Directory.GetFiles(PathUtil.Long(versionsDir), "*.json"))
                    {
                        VersionManifest incoming = JsonUtil.ReadFile<VersionManifest>(PathUtil.Short(file));
                        if (incoming == null) continue;
                        string choice = null;
                        if (conflictChoices != null) conflictChoices.TryGetValue(incoming.versionId, out choice);
                        bool exists = false;
                        foreach (VersionSummary s in target.versions)
                        {
                            if (string.Equals(s.versionId, incoming.versionId, StringComparison.OrdinalIgnoreCase)) { exists = true; break; }
                        }
                        if (exists)
                        {
                            if (string.IsNullOrEmpty(choice) || string.Equals(choice, "skip", StringComparison.OrdinalIgnoreCase)) continue;
                            if (string.Equals(choice, "overwrite", StringComparison.OrdinalIgnoreCase))
                            {
                                incoming.repoId = target.repoId;
                                RepositoryManager.SaveManifest(targetRepoRoot, incoming);
                                VersionSummary summary = ToSummary(incoming);
                                for (int i = 0; i < target.versions.Count; i++)
                                {
                                    if (string.Equals(target.versions[i].versionId, incoming.versionId, StringComparison.OrdinalIgnoreCase))
                                    {
                                        target.versions[i] = summary;
                                        break;
                                    }
                                }
                                CopyObjects(extractDir, targetRepoRoot, incoming);
                                continue;
                            }
                            if (string.Equals(choice, "newId", StringComparison.OrdinalIgnoreCase))
                            {
                                string oldId = incoming.versionId;
                                incoming.versionId = IdUtil.NewUlid();
                                incoming.repoId = target.repoId;
                                incoming.createdAt = TimeUtil.Now();
                                incoming.note = string.IsNullOrEmpty(incoming.note) ? incoming.note : incoming.note + "（导入）";
                                RepositoryManager.SaveManifest(targetRepoRoot, incoming);
                                target.versions.Add(ToSummary(incoming));
                                CopyObjects(extractDir, targetRepoRoot, incoming);
                                FileUtil.DeleteFile(RepositoryManager.VersionPath(targetRepoRoot, oldId));
                                continue;
                            }
                            continue;
                        }
                        incoming.repoId = target.repoId;
                        RepositoryManager.SaveManifest(targetRepoRoot, incoming);
                        target.versions.Add(ToSummary(incoming));
                        CopyObjects(extractDir, targetRepoRoot, incoming);
                    }
                    if (package.includeStaging)
                    {
                        string staging = Path.Combine(extractDir, "staging");
                        if (Directory.Exists(PathUtil.Long(staging))) CopyAll(staging, RepositoryManager.StagingRoot(targetRepoRoot), null);
                    }
                    RepositoryManager.SaveRepo(targetRepoRoot, target);
                    WarnStaging(targetRepoRoot, target, warnings);
                    AppContext.Journal(targetRepoRoot, "import", "success", null, new Dictionary<string, object> { { "strategy", "merge" } });
                    return true;
                }

                error = "未知的导入策略";
                return false;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                AppContext.Log("import", "fail", incomingRepo.repoId, null, new Dictionary<string, object> { { "error", ex.Message } });
                return false;
            }
        }

        private static VersionSummary ToSummary(VersionManifest manifest)
        {
            VersionSummary summary = new VersionSummary();
            summary.versionId = manifest.versionId;
            summary.createdAt = manifest.createdAt;
            summary.note = manifest.note;
            summary.tags = new List<string>(manifest.tags);
            summary.sourceType = manifest.sourceType;
            summary.logicalSize = manifest.logicalSize;
            summary.storedSize = manifest.storedSize;
            summary.fileCount = manifest.fileCount;
            summary.contentDigest = manifest.contentDigest;
            return summary;
        }

        private static void CopyObjects(string extractDir, string targetRepoRoot, VersionManifest manifest)
        {
            HashSet<string> hashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (FileEntry entry in manifest.entries) hashes.Add(entry.objectHash);
            foreach (string hash in hashes)
            {
                string source = Path.Combine(extractDir, "objects", hash.Substring(0, 2), hash + ".zip");
                if (!File.Exists(PathUtil.Long(source))) continue;
                string target = ObjectStore.GetPath(targetRepoRoot, hash);
                if (File.Exists(PathUtil.Long(target))) continue;
                FileUtil.EnsureDirectory(Path.GetDirectoryName(target));
                File.Copy(PathUtil.Long(source), PathUtil.Long(target));
            }
        }

        private static void WarnStaging(string targetRepoRoot, Repo target, List<string> warnings)
        {
            string targetStaging = RepositoryManager.StagingRoot(targetRepoRoot);
            if (!Directory.Exists(PathUtil.Long(targetStaging))) return;
            foreach (string dir in Directory.GetDirectories(PathUtil.Long(targetStaging)))
            {
                string file = Path.Combine(PathUtil.Short(dir), "staging.json");
                if (!File.Exists(PathUtil.Long(file))) continue;
                SessionInfo session = JsonUtil.ReadFile<SessionInfo>(file);
                if (session != null && !string.Equals(session.status, "completed", StringComparison.OrdinalIgnoreCase))
                {
                    target.currentSession = session;
                    target.repoId = target.repoId;
                    RepositoryManager.SaveRepo(targetRepoRoot, target);
                    warnings.Add("包中包含未完成暂存，已恢复到 staging，请在错误与恢复中心处理");
                    break;
                }
            }
        }
    }
}
