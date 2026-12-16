using System;
using System.IO;
using System.IO.Compression;
using GOILauncher.Multiplayer.Localization;

namespace GOILauncher.Multiplayer.Updating;

/// <summary>
/// 校验并解压 BepInEx5 发布压缩包中的插件目录到暂存区（忽略 patchers 目录，防止 Zip Slip）。
/// </summary>
internal static class UpdateArchiveExtractor
{
    public static void ExtractPluginPayload(string zipPath, string stageDir, string entryDllName = UpdatePendingContract.EntryDllName)
    {
        if (string.IsNullOrWhiteSpace(zipPath) || !File.Exists(zipPath))
            throw new FileNotFoundException(L10n.Get("updater.archive.not_found"), zipPath);
        if (string.IsNullOrWhiteSpace(stageDir))
            throw new ArgumentException(L10n.Get("updater.archive.stage_empty"), nameof(stageDir));

        if (Directory.Exists(stageDir))
            Directory.Delete(stageDir, recursive: true);
        Directory.CreateDirectory(stageDir);

        string normalizedStageRoot = Path.GetFullPath(stageDir)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;

        try
        {
            using ZipArchive archive = ZipFile.OpenRead(zipPath);

            // 定位包含主插件 DLL 的前缀目录（兼容 BepInEx/plugins/GOILauncher.Multiplayer/ 与平铺压缩包）。
            string payloadPrefix = FindPayloadPrefix(archive, entryDllName);
            if (payloadPrefix == null)
                throw new InvalidDataException(L10n.Format("updater.archive.missing_entry", entryDllName));

            int extractedCount = 0;
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                string normalizedFullName = NormalizeZipPath(entry.FullName);
                if (normalizedFullName.EndsWith("/", StringComparison.Ordinal))
                    continue;

                if (!normalizedFullName.StartsWith(payloadPrefix, StringComparison.OrdinalIgnoreCase))
                    continue;

                string relativePath = normalizedFullName.Substring(payloadPrefix.Length);
                if (string.IsNullOrWhiteSpace(relativePath))
                    continue;

                if (ContainsTraversalSegment(relativePath))
                    throw new InvalidDataException(L10n.Format("updater.archive.invalid_path", entry.FullName));

                string destinationPath = Path.GetFullPath(
                    Path.Combine(stageDir, relativePath.Replace('/', Path.DirectorySeparatorChar)));

                if (!destinationPath.StartsWith(normalizedStageRoot, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(L10n.Format("updater.archive.path_escape", entry.FullName));

                string parentDir = Path.GetDirectoryName(destinationPath);
                if (!string.IsNullOrEmpty(parentDir))
                    Directory.CreateDirectory(parentDir);

                using Stream input = entry.Open();
                using FileStream output = new(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None);
                input.CopyTo(output);
                extractedCount++;
            }

            string entryPath = Path.Combine(stageDir, entryDllName);
            if (extractedCount == 0 || !File.Exists(entryPath) || new FileInfo(entryPath).Length == 0)
                throw new InvalidDataException(L10n.Format("updater.archive.staged_entry_missing", entryDllName));
        }
        catch
        {
            try
            {
                if (Directory.Exists(stageDir))
                    Directory.Delete(stageDir, recursive: true);
            }
            catch
            {
                // 保留原始异常。
            }

            throw;
        }
    }

    private static string FindPayloadPrefix(ZipArchive archive, string entryDllName)
    {
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            string normalized = NormalizeZipPath(entry.FullName);
            if (normalized.EndsWith("/", StringComparison.Ordinal))
                continue;

            // 忽略 Preloader patchers 目录。
            if (normalized.StartsWith("BepInEx/patchers/", StringComparison.OrdinalIgnoreCase))
                continue;

            int lastSlash = normalized.LastIndexOf('/');
            string fileName = lastSlash >= 0 ? normalized.Substring(lastSlash + 1) : normalized;
            if (!string.Equals(fileName, entryDllName, StringComparison.OrdinalIgnoreCase))
                continue;

            return lastSlash >= 0 ? normalized.Substring(0, lastSlash + 1) : string.Empty;
        }

        return null;
    }

    private static string NormalizeZipPath(string path) =>
        (path ?? string.Empty).Replace('\\', '/').TrimStart('/');

    private static bool ContainsTraversalSegment(string normalizedRelativePath)
    {
        string[] segments = normalizedRelativePath.Split('/');
        foreach (string segment in segments)
        {
            if (segment == ".." || segment.Contains(":"))
                return true;
        }

        return false;
    }
}
