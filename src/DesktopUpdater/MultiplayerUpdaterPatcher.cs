using System;
using System.Collections.Generic;
using System.Threading;
using BepInEx;
using BepInEx.Logging;
using Mono.Cecil;

namespace GOILauncher.Multiplayer.Updater;

/// <summary>
/// BepInEx 5 Preloader Patcher：在 Chainloader 加载 plugins 前将已下载的更新替换进插件目录。
/// 不修改任何游戏程序集（<see cref="TargetDLLs"/> 为空），仅借助 Preloader 时机完成无锁文件替换。
/// </summary>
public static class MultiplayerUpdaterPatcher
{
    private static int _executed;

    public static IEnumerable<string> TargetDLLs { get; } = Array.Empty<string>();

    public static void Initialize()
    {
        EnsureApplied();
    }

    public static void Patch(AssemblyDefinition assembly)
    {
        // 不修改任何目标程序集。
    }

    public static void Finish()
    {
        EnsureApplied();
    }

    private static void EnsureApplied()
    {
        if (Interlocked.Exchange(ref _executed, 1) != 0)
            return;

        ManualLogSource logger = Logger.CreateLogSource("GOILauncher.Multiplayer.Updater");
        try
        {
            string version = typeof(MultiplayerUpdaterPatcher).Assembly.GetName().Version?.ToString() ?? "1.0.0";
            AppDomain.CurrentDomain.SetData(UpdatePendingContract.AppDomainLoadedKey, true);
            AppDomain.CurrentDomain.SetData(UpdatePendingContract.AppDomainVersionKey, version);

            UpdateApplyResult result = PendingUpdateApplier.ApplyPendingUpdate(
                Paths.CachePath,
                Paths.PluginPath,
                msg => logger.LogInfo(msg),
                msg => logger.LogError(msg));

            if (result != null)
            {
                AppDomain.CurrentDomain.SetData(
                    UpdatePendingContract.AppDomainResultKey,
                    UpdatePendingContract.SerializeResult(result));
            }
        }
        catch (Exception ex)
        {
            logger.LogError("Preloader 更新器运行异常: " + ex);
        }
    }
}
