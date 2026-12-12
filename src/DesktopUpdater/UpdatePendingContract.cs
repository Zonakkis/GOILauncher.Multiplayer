using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

#if DESKTOP_UPDATER_ASSEMBLY
namespace GOILauncher.Multiplayer.Updater;
#else
namespace GOILauncher.Multiplayer.Updating;
#endif

/// <summary>
/// Preloader Patcher 与 Desktop 插件之间共享的磁盘与 AppDomain 契约（源码级共享，运行时零程序集耦合）。
/// </summary>
internal static class UpdatePendingContract
{
    public const int SchemaVersion = 1;
    public const string CacheFolderName = "GOILauncher.Multiplayer.Update";
    public const string PendingFileName = "pending.txt";
    public const string LastResultFileName = "last-result.txt";
    public const string DownloadsFolderName = "downloads";
    public const string StagingFolderName = "staging";
    public const string BackupFolderName = "backup";
    public const string EntryDllName = "GOILauncher.Multiplayer.dll";
    public const string PatcherDllName = "GOILauncher.Multiplayer.Updater.dll";

    /// <summary>Preloader 启动并成功运行后写入当前 AppDomain 的就绪标记。</summary>
    public const string AppDomainLoadedKey = "GOILauncher.Multiplayer.Updater.Loaded";

    /// <summary>Preloader 版本号（字符串）。</summary>
    public const string AppDomainVersionKey = "GOILauncher.Multiplayer.Updater.Version";

    /// <summary>本次启动是否尝试过应用待安装更新的结果摘要（"ok|0.2.0|" 或 "error|0.2.0|原因"）。</summary>
    public const string AppDomainResultKey = "GOILauncher.Multiplayer.Updater.LastApplyResult";

    public static string GetUpdateCacheRoot(string bepInExCachePath)
    {
        if (string.IsNullOrWhiteSpace(bepInExCachePath))
            throw new ArgumentException("BepInEx cache path cannot be empty.", nameof(bepInExCachePath));

        return Path.Combine(bepInExCachePath, CacheFolderName);
    }

    public static string GetPendingManifestPath(string updateCacheRoot) =>
        Path.Combine(updateCacheRoot, PendingFileName);

    public static string GetLastResultPath(string updateCacheRoot) =>
        Path.Combine(updateCacheRoot, LastResultFileName);

    public static string SerializeManifest(PendingUpdateManifest manifest)
    {
        if (manifest == null)
            throw new ArgumentNullException(nameof(manifest));

        StringBuilder sb = new();
        sb.AppendLine($"schema={SchemaVersion}");
        sb.AppendLine($"version={SanitizeValue(manifest.Version)}");
        sb.AppendLine($"targetDir={SanitizeValue(manifest.TargetDir)}");
        sb.AppendLine($"stageDir={SanitizeValue(manifest.StageDir)}");
        sb.AppendLine($"archivePath={SanitizeValue(manifest.ArchivePath)}");
        sb.AppendLine($"entryDll={SanitizeValue(string.IsNullOrWhiteSpace(manifest.EntryDll) ? EntryDllName : manifest.EntryDll)}");
        sb.AppendLine($"stagedAtUtc={SanitizeValue(manifest.StagedAtUtc)}");
        return sb.ToString();
    }

    public static bool TryParseManifest(string content, out PendingUpdateManifest manifest)
    {
        manifest = null;
        if (string.IsNullOrWhiteSpace(content))
            return false;

        Dictionary<string, string> map = ParseKeyValues(content);
        if (!map.TryGetValue("schema", out string schemaText)
            || !int.TryParse(schemaText, out int schema)
            || schema != SchemaVersion)
        {
            return false;
        }

        if (!map.TryGetValue("version", out string version) || string.IsNullOrWhiteSpace(version))
            return false;
        if (!map.TryGetValue("targetDir", out string targetDir) || string.IsNullOrWhiteSpace(targetDir))
            return false;
        if (!map.TryGetValue("stageDir", out string stageDir) || string.IsNullOrWhiteSpace(stageDir))
            return false;

        map.TryGetValue("archivePath", out string archivePath);
        map.TryGetValue("entryDll", out string entryDll);
        map.TryGetValue("stagedAtUtc", out string stagedAtUtc);

        manifest = new PendingUpdateManifest
        {
            Version = version,
            TargetDir = targetDir,
            StageDir = stageDir,
            ArchivePath = archivePath ?? string.Empty,
            EntryDll = string.IsNullOrWhiteSpace(entryDll) ? EntryDllName : entryDll,
            StagedAtUtc = stagedAtUtc ?? string.Empty,
        };
        return true;
    }

    public static string SerializeResult(UpdateApplyResult result)
    {
        if (result == null)
            throw new ArgumentNullException(nameof(result));

        StringBuilder sb = new();
        sb.AppendLine($"status={(result.Success ? "ok" : "error")}");
        sb.AppendLine($"version={SanitizeValue(result.TargetVersion)}");
        sb.AppendLine($"message={SanitizeValue(result.Message)}");
        sb.AppendLine($"appliedAtUtc={SanitizeValue(result.AppliedAtUtc)}");
        return sb.ToString();
    }

    public static bool TryParseResult(string content, out UpdateApplyResult result)
    {
        result = null;
        if (string.IsNullOrWhiteSpace(content))
            return false;

        Dictionary<string, string> map = ParseKeyValues(content);
        if (!map.TryGetValue("status", out string status))
            return false;

        bool success;
        if (string.Equals(status, "ok", StringComparison.OrdinalIgnoreCase))
            success = true;
        else if (string.Equals(status, "error", StringComparison.OrdinalIgnoreCase))
            success = false;
        else
            return false;

        map.TryGetValue("version", out string version);
        map.TryGetValue("message", out string message);
        map.TryGetValue("appliedAtUtc", out string appliedAtUtc);

        result = new UpdateApplyResult
        {
            Success = success,
            TargetVersion = version ?? string.Empty,
            Message = message ?? string.Empty,
            AppliedAtUtc = appliedAtUtc ?? string.Empty,
        };
        return true;
    }

    public static void WriteAllTextAtomic(string path, string content)
    {
        string dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        string tempPath = path + ".tmp";
        File.WriteAllText(tempPath, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        if (File.Exists(path))
            File.Delete(path);
        File.Move(tempPath, path);
    }

    private static Dictionary<string, string> ParseKeyValues(string content)
    {
        Dictionary<string, string> map = new(StringComparer.OrdinalIgnoreCase);
        using StringReader reader = new(content);
        string line;
        while ((line = reader.ReadLine()) != null)
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;

            int separator = line.IndexOf('=');
            if (separator <= 0)
                continue;

            string key = line.Substring(0, separator).Trim();
            string value = line.Substring(separator + 1).Trim();
            if (key.Length > 0)
                map[key] = value;
        }

        return map;
    }

    private static string SanitizeValue(string value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        return value.Replace('\r', ' ').Replace('\n', ' ').Trim();
    }
}

internal sealed class PendingUpdateManifest
{
    public string Version { get; set; } = string.Empty;
    public string TargetDir { get; set; } = string.Empty;
    public string StageDir { get; set; } = string.Empty;
    public string ArchivePath { get; set; } = string.Empty;
    public string EntryDll { get; set; } = UpdatePendingContract.EntryDllName;
    public string StagedAtUtc { get; set; } = string.Empty;
}

internal sealed class UpdateApplyResult
{
    public bool Success { get; set; }
    public string TargetVersion { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string AppliedAtUtc { get; set; } = string.Empty;
}
