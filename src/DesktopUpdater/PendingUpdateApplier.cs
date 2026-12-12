using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace GOILauncher.Multiplayer.Updater;

/// <summary>
/// 在 BepInEx 加载任何 plugins 之前执行暂存更新的原子替换与失败回滚。
/// </summary>
internal static class PendingUpdateApplier
{
    private static readonly HashSet<string> ManagedPayloadExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".dll",
        ".pdb",
        ".xml",
    };

    /// <summary>
    /// 若存在待安装更新清单则尝试应用并返回本次结果；若无待安装更新则清理历史备份并返回 null。
    /// </summary>
    public static UpdateApplyResult ApplyPendingUpdate(
        string bepInExCachePath,
        string bepInExPluginPath,
        Action<string> logInfo = null,
        Action<string> logError = null)
    {
        string cacheRoot = UpdatePendingContract.GetUpdateCacheRoot(bepInExCachePath);
        string pendingPath = UpdatePendingContract.GetPendingManifestPath(cacheRoot);

        if (!File.Exists(pendingPath))
        {
            TryCleanupDirectory(Path.Combine(cacheRoot, UpdatePendingContract.BackupFolderName));
            return null;
        }

        PendingUpdateManifest manifest;
        try
        {
            string raw = File.ReadAllText(pendingPath, Encoding.UTF8);
            if (!UpdatePendingContract.TryParseManifest(raw, out manifest))
            {
                return RecordFailure(cacheRoot, pendingPath, string.Empty, "待更新清单格式无效，已放弃本次更新。", logError);
            }
        }
        catch (Exception ex)
        {
            return RecordFailure(cacheRoot, pendingPath, string.Empty, "读取待更新清单失败: " + ex.Message, logError);
        }

        string version = manifest.Version;
        logInfo?.Invoke($"检测到待安装更新 v{version}，开始替换插件目录...");

        // 安全边界校验：只允许写入 BepInEx/plugins 内部子目录，且禁止直接指向 plugins 根目录本身。
        if (!IsStrictSubdirectoryOf(manifest.TargetDir, bepInExPluginPath))
        {
            return RecordFailure(
                cacheRoot,
                pendingPath,
                version,
                $"目标目录 '{manifest.TargetDir}' 不在 BepInEx plugins 子目录范围内，已拒绝替换。",
                logError);
        }

        if (!Directory.Exists(manifest.StageDir))
        {
            return RecordFailure(
                cacheRoot,
                pendingPath,
                version,
                $"暂存目录不存在: {manifest.StageDir}",
                logError);
        }

        string stagedEntryDll = Path.Combine(manifest.StageDir, manifest.EntryDll);
        if (!File.Exists(stagedEntryDll))
        {
            return RecordFailure(
                cacheRoot,
                pendingPath,
                version,
                $"暂存目录缺少主程序集 {manifest.EntryDll}，已放弃替换。",
                logError);
        }

        string backupRoot = Path.Combine(cacheRoot, UpdatePendingContract.BackupFolderName);
        string backupDir = Path.Combine(backupRoot, DateTime.UtcNow.ToString("yyyyMMddHHmmssfff"));

        try
        {
            Directory.CreateDirectory(manifest.TargetDir);
            Directory.CreateDirectory(backupDir);

            // 1. 备份旧的受管插件文件（*.dll / *.pdb / *.xml），保留用户在同目录可能放的自定义文件。
            List<string> backedUpRelativePaths = new();
            BackupManagedFiles(manifest.TargetDir, backupDir, backedUpRelativePaths);

            try
            {
                // 2. 删除旧受管文件，避免旧版本已移除的依赖残留。
                DeleteManagedFiles(manifest.TargetDir);

                // 3. 拷贝新版本全部暂存文件到目标目录。
                CopyDirectoryContents(manifest.StageDir, manifest.TargetDir);

                string installedEntryDll = Path.Combine(manifest.TargetDir, manifest.EntryDll);
                if (!File.Exists(installedEntryDll))
                    throw new IOException($"替换完成后未找到主程序集 {manifest.EntryDll}。");
            }
            catch (Exception swapEx)
            {
                logError?.Invoke($"更新替换失败，正在从备份回滚: {swapEx.Message}");
                TryRollback(manifest.TargetDir, backupDir, logError);
                return RecordFailure(cacheRoot, pendingPath, version, "替换插件文件失败（已回滚旧版本）: " + swapEx.Message, logError);
            }

            // 4. 更新成功：移除待更新清单、暂存目录与安装包；备份留到下次正常启动时清理。
            TryDeleteFile(pendingPath);
            TryCleanupDirectory(manifest.StageDir);
            if (!string.IsNullOrWhiteSpace(manifest.ArchivePath))
                TryDeleteFile(manifest.ArchivePath);

            UpdateApplyResult successResult = new()
            {
                Success = true,
                TargetVersion = version,
                Message = $"已成功更新至 v{version}",
                AppliedAtUtc = DateTime.UtcNow.ToString("O"),
            };

            TryWriteLastResult(cacheRoot, successResult);
            logInfo?.Invoke(successResult.Message);
            return successResult;
        }
        catch (Exception ex)
        {
            return RecordFailure(cacheRoot, pendingPath, version, "准备更新环境失败: " + ex.Message, logError);
        }
    }

    internal static bool IsStrictSubdirectoryOf(string candidateDir, string parentDir)
    {
        if (string.IsNullOrWhiteSpace(candidateDir) || string.IsNullOrWhiteSpace(parentDir))
            return false;

        try
        {
            string fullCandidate = Path.GetFullPath(candidateDir)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string fullParent = Path.GetFullPath(parentDir)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            if (string.Equals(fullCandidate, fullParent, StringComparison.OrdinalIgnoreCase))
                return false;

            string parentPrefix = fullParent + Path.DirectorySeparatorChar;
            return fullCandidate.StartsWith(parentPrefix, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static void BackupManagedFiles(string targetDir, string backupDir, List<string> backedUpRelativePaths)
    {
        foreach (string file in Directory.GetFiles(targetDir, "*", SearchOption.AllDirectories))
        {
            if (!IsManagedPayloadFile(file))
                continue;

            string relative = GetRelativePath(targetDir, file);
            string dest = Path.Combine(backupDir, relative);
            string destParent = Path.GetDirectoryName(dest);
            if (!string.IsNullOrEmpty(destParent))
                Directory.CreateDirectory(destParent);

            File.Copy(file, dest, overwrite: true);
            backedUpRelativePaths.Add(relative);
        }
    }

    private static void DeleteManagedFiles(string targetDir)
    {
        foreach (string file in Directory.GetFiles(targetDir, "*", SearchOption.AllDirectories))
        {
            if (!IsManagedPayloadFile(file))
                continue;

            File.Delete(file);
        }
    }

    private static void CopyDirectoryContents(string sourceDir, string destinationDir)
    {
        foreach (string file in Directory.GetFiles(sourceDir, "*", SearchOption.AllDirectories))
        {
            string relative = GetRelativePath(sourceDir, file);
            string dest = Path.Combine(destinationDir, relative);
            string destParent = Path.GetDirectoryName(dest);
            if (!string.IsNullOrEmpty(destParent))
                Directory.CreateDirectory(destParent);

            File.Copy(file, dest, overwrite: true);
        }
    }

    private static void TryRollback(string targetDir, string backupDir, Action<string> logError)
    {
        try
        {
            if (!Directory.Exists(backupDir))
                return;

            DeleteManagedFiles(targetDir);
            CopyDirectoryContents(backupDir, targetDir);
        }
        catch (Exception ex)
        {
            logError?.Invoke("回滚旧版本失败: " + ex.Message);
        }
    }

    private static UpdateApplyResult RecordFailure(
        string cacheRoot,
        string pendingPath,
        string version,
        string message,
        Action<string> logError)
    {
        logError?.Invoke(message);
        TryDeleteFile(pendingPath);

        UpdateApplyResult result = new()
        {
            Success = false,
            TargetVersion = version ?? string.Empty,
            Message = message,
            AppliedAtUtc = DateTime.UtcNow.ToString("O"),
        };

        TryWriteLastResult(cacheRoot, result);
        return result;
    }

    private static void TryWriteLastResult(string cacheRoot, UpdateApplyResult result)
    {
        try
        {
            string resultPath = UpdatePendingContract.GetLastResultPath(cacheRoot);
            UpdatePendingContract.WriteAllTextAtomic(resultPath, UpdatePendingContract.SerializeResult(result));
        }
        catch
        {
            // 不阻断游戏启动。
        }
    }

    private static bool IsManagedPayloadFile(string filePath)
    {
        string ext = Path.GetExtension(filePath);
        return !string.IsNullOrEmpty(ext) && ManagedPayloadExtensions.Contains(ext);
    }

    private static string GetRelativePath(string baseDir, string fullPath)
    {
        string normalizedBase = Path.GetFullPath(baseDir)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string normalizedFull = Path.GetFullPath(fullPath);

        if (normalizedFull.StartsWith(normalizedBase, StringComparison.OrdinalIgnoreCase))
            return normalizedFull.Substring(normalizedBase.Length);

        return Path.GetFileName(normalizedFull);
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // 清理失败不影响游戏启动。
        }
    }

    private static void TryCleanupDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch
        {
            // 清理失败不影响游戏启动。
        }
    }
}
