using System;
using System.Collections.Generic;

namespace VcManager.Core
{
    internal class RepoIndexEntry
    {
        public string name { get; set; }
        public string path { get; set; }
        public string repoId { get; set; }
        public string addedAt { get; set; }
    }

    internal class RepoRegistry
    {
        public int schemaVersion { get; set; }
        public List<RepoIndexEntry> repos { get; set; }
        public RepoRegistry() { repos = new List<RepoIndexEntry>(); }
    }

    internal class AppSettings
    {
        public int schemaVersion { get; set; }
        public string language { get; set; }
        public string logLevel { get; set; }
        public string compressionLevel { get; set; }
        public string stagingPath { get; set; }
        public string trashMode { get; set; }
        public int? trashDays { get; set; }
        public List<string> defaultIgnoreRules { get; set; }
        public bool firstRunCompleted { get; set; }
        public AppSettings()
        {
            schemaVersion = 1;
            language = "zh-CN";
            logLevel = "info";
            compressionLevel = "Optimal";
            stagingPath = ".vcmanager/staging";
            trashMode = "manual";
            trashDays = null;
            defaultIgnoreRules = new List<string>(Defaults.IgnoreRules);
            firstRunCompleted = false;
        }
    }

    internal static class Defaults
    {
        public static readonly string[] IgnoreRules = new string[]
        {
            ".vcmanager/", "Thumbs.db", "desktop.ini", "~$*", "*.tmp", "*.temp", ".DS_Store"
        };

        public static List<string> NewIgnoreRules()
        {
            return new List<string>(IgnoreRules);
        }
    }

    internal class TrashPolicy
    {
        public string mode { get; set; }
        public int? days { get; set; }
        public TrashPolicy() { mode = "manual"; days = null; }
    }

    internal class RepoSettings
    {
        public string compressionLevel { get; set; }
        public string stagingPath { get; set; }
        public TrashPolicy trashPolicy { get; set; }
        public RepoSettings()
        {
            compressionLevel = "Optimal";
            stagingPath = ".vcmanager/staging";
            trashPolicy = new TrashPolicy();
        }
    }

    internal class OriginInfo
    {
        public string repoId { get; set; }
        public string versionId { get; set; }
        public string copiedAt { get; set; }
    }

    internal class VersionSummary
    {
        public string versionId { get; set; }
        public string createdAt { get; set; }
        public string note { get; set; }
        public List<string> tags { get; set; }
        public string sourceType { get; set; }
        public long logicalSize { get; set; }
        public long storedSize { get; set; }
        public int fileCount { get; set; }
        public string contentDigest { get; set; }
        public bool deleted { get; set; }
        public string deletedAt { get; set; }
        public VersionSummary()
        {
            tags = new List<string>();
            sourceType = "manual";
        }
    }

    internal class Repo
    {
        public int schemaVersion { get; set; }
        public string repoId { get; set; }
        public string name { get; set; }
        public string createdAt { get; set; }
        public OriginInfo origin { get; set; }
        public List<string> ignoreRules { get; set; }
        public RepoSettings settings { get; set; }
        public List<VersionSummary> versions { get; set; }
        public SessionInfo currentSession { get; set; }
        public Repo()
        {
            schemaVersion = 1;
            ignoreRules = Defaults.NewIgnoreRules();
            settings = new RepoSettings();
            versions = new List<VersionSummary>();
        }
    }

    internal class FileAttributesInfo
    {
        public bool readOnly { get; set; }
        public bool hidden { get; set; }
        public bool system { get; set; }
        public FileAttributesInfo() { }
        public FileAttributesInfo(bool readOnly, bool hidden, bool system)
        {
            this.readOnly = readOnly;
            this.hidden = hidden;
            this.system = system;
        }
    }

    internal class FileEntry
    {
        public string path { get; set; }
        public string type { get; set; }
        public string objectHash { get; set; }
        public long size { get; set; }
        public string mtime { get; set; }
        public FileAttributesInfo attributes { get; set; }
        public FileEntry() { type = "file"; attributes = new FileAttributesInfo(); }
    }

    internal class SkippedEntry
    {
        public string path { get; set; }
        public string reason { get; set; }
    }

    internal class VersionManifest
    {
        public int schemaVersion { get; set; }
        public string versionId { get; set; }
        public string repoId { get; set; }
        public string createdAt { get; set; }
        public string note { get; set; }
        public List<string> tags { get; set; }
        public string sourceType { get; set; }
        public long logicalSize { get; set; }
        public long storedSize { get; set; }
        public int fileCount { get; set; }
        public string contentDigest { get; set; }
        public List<FileEntry> entries { get; set; }
        public List<string> emptyDirs { get; set; }
        public List<SkippedEntry> skipped { get; set; }
        public VersionManifest()
        {
            schemaVersion = 1;
            tags = new List<string>();
            sourceType = "manual";
            entries = new List<FileEntry>();
            emptyDirs = new List<string>();
            skipped = new List<SkippedEntry>();
        }
    }

    internal class StagingManifest
    {
        public List<FileEntry> entries { get; set; }
        public List<string> emptyDirs { get; set; }
        public StagingManifest() { entries = new List<FileEntry>(); emptyDirs = new List<string>(); }
    }

    internal class SessionInfo
    {
        public int schemaVersion { get; set; }
        public string sessionId { get; set; }
        public string repoId { get; set; }
        public string createdAt { get; set; }
        public string sourceVersionId { get; set; }
        public string mode { get; set; }
        public StagingManifest stagingManifest { get; set; }
        public string status { get; set; }
        public SessionInfo()
        {
            schemaVersion = 1;
            mode = "history-view";
            stagingManifest = new StagingManifest();
            status = "active";
        }
    }

    internal class BaselineEntry
    {
        public string path { get; set; }
        public long size { get; set; }
        public string mtime { get; set; }
        public string objectHash { get; set; }
    }

    internal class BaselineInfo
    {
        public List<BaselineEntry> entries { get; set; }
        public BaselineInfo() { entries = new List<BaselineEntry>(); }
    }

    internal class AttrRecord
    {
        public string path { get; set; }
        public FileAttributesInfo attributes { get; set; }
        public string mtime { get; set; }
    }

    internal class AttrsInfo
    {
        public List<AttrRecord> items { get; set; }
        public AttrsInfo() { items = new List<AttrRecord>(); }
    }

    internal class PackageFile
    {
        public string path { get; set; }
        public string sha256 { get; set; }
        public long size { get; set; }
    }

    internal class PackageManifest
    {
        public int schemaVersion { get; set; }
        public string packageType { get; set; }
        public string appVersion { get; set; }
        public string exportedAt { get; set; }
        public string repoId { get; set; }
        public string repoName { get; set; }
        public bool includeWorking { get; set; }
        public bool includeStaging { get; set; }
        public int versionsCount { get; set; }
        public int objectsCount { get; set; }
        public List<PackageFile> files { get; set; }
        public PackageManifest() { schemaVersion = 1; files = new List<PackageFile>(); }
    }

    internal class LockInfo
    {
        public int pid { get; set; }
        public string startedAt { get; set; }
        public string operation { get; set; }
        public string machine { get; set; }
    }

    internal class JournalEntry
    {
        public string ts { get; set; }
        public string op { get; set; }
        public string repoId { get; set; }
        public string sessionId { get; set; }
        public string status { get; set; }
        public Dictionary<string, object> details { get; set; }
        public JournalEntry()
        {
            sessionId = null;
            details = new Dictionary<string, object>();
        }
    }

    internal class ScanResult
    {
        public List<FileEntry> Entries { get; set; }
        public List<string> EmptyDirs { get; set; }
        public List<SkippedEntry> Skipped { get; set; }
        public ScanResult()
        {
            Entries = new List<FileEntry>();
            EmptyDirs = new List<string>();
            Skipped = new List<SkippedEntry>();
        }
    }
}
