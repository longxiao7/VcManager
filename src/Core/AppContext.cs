using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace VcManager.Core
{
    internal static class AppContext
    {
        public const string AppVersion = "1.0.0";

        private static readonly object SaveLock = new object();

        public static string AppDataDir
        {
            get
            {
                string value = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VcManager");
                FileUtil.EnsureDirectory(value);
                return value;
            }
        }

        public static string RegistryPath { get { return Path.Combine(AppDataDir, "repos.json"); } }
        public static string SettingsPath { get { return Path.Combine(AppDataDir, "settings.json"); } }
        public static string LogsDir { get { return Path.Combine(AppDataDir, "logs"); } }
        public static string TempDir { get { return Path.Combine(AppDataDir, "tmp"); } }

        public static string LogPath
        {
            get
            {
                FileUtil.EnsureDirectory(LogsDir);
                return Path.Combine(LogsDir, "journal-" + DateTime.UtcNow.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture) + ".jsonl");
            }
        }

        public static RepoRegistry LoadRegistry()
        {
            RepoRegistry registry = JsonUtil.ReadFile<RepoRegistry>(RegistryPath);
            if (registry == null) registry = new RepoRegistry();
            if (registry.schemaVersion == 0) registry.schemaVersion = 1;
            if (registry.repos == null) registry.repos = new List<RepoIndexEntry>();
            return registry;
        }

        public static void SaveRegistry(RepoRegistry registry)
        {
            lock (SaveLock) JsonUtil.WriteFile(RegistryPath, registry);
        }

        public static AppSettings LoadSettings()
        {
            AppSettings settings = JsonUtil.ReadFile<AppSettings>(SettingsPath);
            if (settings == null) settings = new AppSettings();
            if (settings.defaultIgnoreRules == null || settings.defaultIgnoreRules.Count == 0) settings.defaultIgnoreRules = Defaults.NewIgnoreRules();
            if (string.IsNullOrEmpty(settings.compressionLevel)) settings.compressionLevel = "Optimal";
            if (string.IsNullOrEmpty(settings.stagingPath)) settings.stagingPath = ".vcmanager/staging";
            if (string.IsNullOrEmpty(settings.trashMode)) settings.trashMode = "manual";
            if (string.IsNullOrEmpty(settings.logLevel)) settings.logLevel = "info";
            return settings;
        }

        public static void SaveSettings(AppSettings settings)
        {
            lock (SaveLock) JsonUtil.WriteFile(SettingsPath, settings);
        }

        public static void Log(string op, string status, string repoId, string sessionId, Dictionary<string, object> details)
        {
            try
            {
                AppSettings settings = LoadSettings();
                if (string.Equals(settings.logLevel, "off", StringComparison.OrdinalIgnoreCase)) return;
                JournalEntry entry = new JournalEntry();
                entry.ts = TimeUtil.Now();
                entry.op = op;
                entry.repoId = repoId;
                entry.sessionId = sessionId;
                entry.status = status;
                if (details != null) entry.details = details;
                lock (SaveLock) JsonUtil.AppendLine(LogPath, entry);
            }
            catch { }
        }

        public static void Journal(string repoRoot, string op, string status, string sessionId, Dictionary<string, object> details)
        {
            try
            {
                Repo repo = RepositoryManager.LoadRepo(repoRoot);
                JournalEntry entry = new JournalEntry();
                entry.ts = TimeUtil.Now();
                entry.op = op;
                entry.repoId = repo == null ? null : repo.repoId;
                entry.sessionId = sessionId;
                entry.status = status;
                if (details != null) entry.details = details;
                string path = Path.Combine(repoRoot, ".vcmanager", "journal.log");
                lock (SaveLock) JsonUtil.AppendLine(path, entry);
            }
            catch { }
        }

        public static List<JournalEntry> ReadJournal(string repoRoot)
        {
            List<JournalEntry> result = new List<JournalEntry>();
            string path = Path.Combine(repoRoot, ".vcmanager", "journal.log");
            string text = JsonUtil.ReadFile(path);
            if (string.IsNullOrEmpty(text)) return result;
            string[] lines = text.Split(new string[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string line in lines)
            {
                try
                {
                    JournalEntry entry = JsonUtil.FromJson<JournalEntry>(line);
                    if (entry != null) result.Add(entry);
                }
                catch { }
            }
            return result;
        }
    }

    internal static class LockManager
    {
        private static string LockPath(string repoRoot) { return Path.Combine(repoRoot, ".vcmanager", "lock"); }

        public static LockInfo Get(string repoRoot)
        {
            string path = LockPath(repoRoot);
            if (!File.Exists(PathUtil.Long(path))) return null;
            return JsonUtil.ReadFile<LockInfo>(path);
        }

        public static bool IsStale(LockInfo info)
        {
            if (info == null) return true;
            try
            {
                Process process = Process.GetProcessById(info.pid);
                return process == null || process.HasExited;
            }
            catch { return true; }
        }

        public static bool Acquire(string repoRoot, string operation, out string error)
        {
            error = null;
            LockInfo existing = Get(repoRoot);
            if (existing != null && !IsStale(existing))
            {
                error = "版本库正被操作占用: " + existing.operation;
                return false;
            }
            if (existing != null) Release(repoRoot);
            LockInfo info = new LockInfo();
            info.pid = Process.GetCurrentProcess().Id;
            info.startedAt = TimeUtil.Now();
            info.operation = operation;
            info.machine = Environment.MachineName;
            JsonUtil.WriteFile(LockPath(repoRoot), info);
            return true;
        }

        public static void Release(string repoRoot)
        {
            string path = LockPath(repoRoot);
            if (File.Exists(PathUtil.Long(path))) FileUtil.DeleteFile(path);
        }

        public static void ClearStale(string repoRoot)
        {
            LockInfo info = Get(repoRoot);
            if (info != null && IsStale(info)) Release(repoRoot);
        }
    }
}
