using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using VcManager.Core;

namespace VcManager
{
    internal static class SelfTest
    {
        private static readonly List<string> Lines = new List<string>();

        private static void Check(string name, bool ok, string detail)
        {
            Lines.Add((ok ? "PASS " : "FAIL ") + name + (string.IsNullOrEmpty(detail) ? "" : " - " + detail));
        }

        public static void Run()
        {
            string output = Path.Combine(Path.GetTempPath(), "vcmanager-selftest.txt");
            Lines.Clear();
            string root = Path.Combine(Core.AppContext.TempDir, "selftest-" + Guid.NewGuid().ToString("N"));
            FileUtil.EnsureDirectory(root);
            string repoPath = null;
            string branchPath = null;
            string importedPath = null;
            try
            {
                string error;
                repoPath = RepositoryManager.CreateRepo(root, "TestRepo", out error);
                Check("创建版本库", repoPath != null && RepositoryManager.IsRepo(repoPath), error);

                File.WriteAllText(Path.Combine(repoPath, "a.txt"), "hello", Encoding.UTF8);
                File.WriteAllText(Path.Combine(repoPath, "copy.txt"), "hello", Encoding.UTF8);
                FileUtil.EnsureDirectory(Path.Combine(repoPath, "sub"));
                File.WriteAllText(Path.Combine(repoPath, "sub", "b.txt"), "world", Encoding.UTF8);
                FileUtil.EnsureDirectory(Path.Combine(repoPath, "empty"));
                File.WriteAllText(Path.Combine(repoPath, "temp.tmp"), "ignored", Encoding.UTF8);

                VersionSummary first = SnapshotService.Create(repoPath, "初版", new List<string> { "test" }, "manual", System.Threading.CancellationToken.None, null, out error);
                Check("手动快照", first != null && first.fileCount == 3, error ?? (first == null ? "无版本" : "文件数=" + first.fileCount));
                int objectsAfterFirst = ObjectStore.ListAllObjects(repoPath).Count;
                Check("文件级去重", objectsAfterFirst == 2, "对象数=" + objectsAfterFirst);
                VersionManifest manifest = RepositoryManager.LoadManifest(repoPath, first.versionId);
                Check("忽略规则生效", manifest != null && manifest.entries.FindIndex(delegate(FileEntry e) { return e.path == "temp.tmp"; }) < 0, null);
                Check("空目录记录", manifest != null && manifest.emptyDirs.Contains("empty"), null);

                File.WriteAllText(Path.Combine(repoPath, "a.txt"), "hello changed", Encoding.UTF8);
                VersionSummary second = SnapshotService.Create(repoPath, "改动", null, "manual", System.Threading.CancellationToken.None, null, out error);
                Check("第二次快照", second != null && second.storedSize > 0, error);
                int objectsAfterSecond = ObjectStore.ListAllObjects(repoPath).Count;
                Check("增量存储", objectsAfterSecond == 3, "对象数=" + objectsAfterSecond);

                Repo repo = RepositoryManager.LoadRepo(repoPath);
                Check("版本索引", repo != null && repo.versions.Count == 2, null);

                branchPath = RepositoryManager.BranchCopy(repoPath, root, "Branch", out error);
                Repo branch = RepositoryManager.LoadRepo(branchPath);
                Check("分支复制", branch != null && branch.versions.Count == 2 && branch.repoId != repo.repoId && branch.origin != null, error);

                string pack = Path.Combine(root, "repo.vcpack");
                string exported = TransferService.ExportPack(repoPath, pack, true, true, out error);
                Check("导出 vcpack", exported != null && File.Exists(PathUtil.Long(pack)), error);
                string extractDir;
                PackageManifest packageManifest;
                List<string> issues;
                extractDir = TransferService.ExtractPackage(pack, out packageManifest, out issues, out error);
                Check("包校验", extractDir != null && issues.Count == 0, error ?? string.Join(";", issues.ToArray()));
                if (extractDir != null)
                {
                    List<string> warnings;
                    bool ok = TransferService.Import(extractDir, root, "new", null, out error, out warnings);
                    foreach (RepoIndexEntry entry in Core.AppContext.LoadRegistry().repos)
                    {
                        if (PathUtil.IsSameOrChild(root, entry.path) &&
                            !string.Equals(entry.path, repoPath, StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(entry.path, branchPath, StringComparison.OrdinalIgnoreCase))
                        {
                            importedPath = entry.path;
                            break;
                        }
                    }
                    Repo imported = importedPath == null ? null : RepositoryManager.LoadRepo(importedPath);
                    Check("导入为新库", ok && imported != null && imported.versions.Count == 2, error);
                }

                SessionInfo session = HistoryService.Enter(repoPath, first.versionId, out error);
                string content = File.ReadAllText(Path.Combine(repoPath, "a.txt"));
                FileAttributes attrs = File.GetAttributes(PathUtil.Long(Path.Combine(repoPath, "a.txt")));
                Check("历史查看进入", session != null && content == "hello" && (attrs & FileAttributes.ReadOnly) != 0, error ?? content);

                string externalPath = Path.Combine(repoPath, "a.txt");
                File.SetAttributes(PathUtil.Long(externalPath), FileAttributes.Normal);
                File.WriteAllText(externalPath, "external edit", Encoding.UTF8);
                List<ExternalChange> changes = HistoryService.DetectChanges(repoPath, session);
                Check("外部修改检测", changes.Count > 0 && changes[0].type == "已修改", "变更数=" + changes.Count);

                List<ExternalChange> outChanges;
                bool cutback = HistoryService.Cutback(repoPath, CutbackChoice.SaveExternal, out error, out outChanges);
                string restored = File.ReadAllText(Path.Combine(repoPath, "a.txt"));
                string recovery = Path.Combine(repoPath, ".vcmanager", "recovery", "external-" + session.sessionId, "a.txt");
                Check("切回与外部修改另存", cutback && restored == "hello changed" && File.Exists(PathUtil.Long(recovery)), error ?? restored);

                bool deleted = TrashService.SoftDelete(repoPath, second.versionId, out error);
                Check("软删除到回收站", deleted && TrashService.List(repoPath).Count == 1, error);
                bool restoredVersion = TrashService.Restore(repoPath, second.versionId, out error);
                Check("回收站恢复", restoredVersion && TrashService.List(repoPath).Count == 0, error);

                string verify = SnapshotService.VerifyVersion(repoPath, RepositoryManager.LoadManifest(repoPath, first.versionId));
                Check("对象完整性校验", verify == null, verify);
            }
            catch (Exception ex)
            {
                Lines.Add("FAIL 异常 - " + ex.ToString());
            }
            finally
            {
                if (repoPath != null) RepositoryManager.Unregister(RepositoryManager.LoadRepo(repoPath) == null ? "" : RepositoryManager.LoadRepo(repoPath).repoId);
                if (branchPath != null) RepositoryManager.Unregister(RepositoryManager.LoadRepo(branchPath) == null ? "" : RepositoryManager.LoadRepo(branchPath).repoId);
                if (importedPath != null) RepositoryManager.Unregister(RepositoryManager.LoadRepo(importedPath) == null ? "" : RepositoryManager.LoadRepo(importedPath).repoId);
                try { FileUtil.DeleteTree(root); } catch { }
                File.WriteAllLines(output, Lines.ToArray(), Encoding.UTF8);
            }
        }
    }
}
