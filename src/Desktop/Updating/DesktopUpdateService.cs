using System;
using System.Collections.Concurrent;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using FluentUGUI.Reactive;

namespace GOILauncher.Multiplayer.Updating;

internal enum UpdatePhase
{
    Idle,
    Checking,
    UpToDate,
    UpdateAvailable,
    Downloading,
    Extracting,
    StagedRestartRequired,
    Error
}

internal sealed class DesktopUpdateOptions
{
    public const string DefaultGitHubLatestReleaseUrl =
        GitHubReleaseParser.DefaultRepoWebBaseUrl + "/releases/latest";

    public string CurrentVersion { get; set; } = MyPluginInfo.PLUGIN_VERSION;
    public string BepInExCachePath { get; set; } = string.Empty;
    public string BepInExPatcherPath { get; set; } = string.Empty;
    public string PluginInstallDir { get; set; } = string.Empty;
    public Func<string> GetMirrorPrefix { get; set; } = () => string.Empty;
    public Func<string> GetCustomFeedUrl { get; set; } = () => string.Empty;
    public Func<bool> DetectPatcherLoadedInSession { get; set; } = DefaultDetectPatcherLoaded;
    public Func<string> ReadSessionApplyResultRaw { get; set; } = DefaultReadSessionApplyResultRaw;
    public Action<string> LogInfo { get; set; }
    public Action<string> LogWarning { get; set; }

    private static bool DefaultDetectPatcherLoaded()
    {
        object flag = AppDomain.CurrentDomain.GetData(UpdatePendingContract.AppDomainLoadedKey);
        return flag is bool b && b;
    }

    private static string DefaultReadSessionApplyResultRaw() =>
        AppDomain.CurrentDomain.GetData(UpdatePendingContract.AppDomainResultKey) as string;
}

/// <summary>
/// 桌面端 GitHub Release 自动更新服务：负责检测版本、下载安装包、解压暂存并写入 pending.txt 交由 Preloader Patcher 应用。
/// </summary>
internal sealed class DesktopUpdateService : IDisposable
{
    private const int CheckTimeoutSeconds = 15;
    private const int DownloadTimeoutSeconds = 120;

    private readonly DesktopUpdateOptions _options;
    private readonly IUpdateHttpClient _http;
    private readonly SemVer _currentVersion;
    private readonly string _cacheRoot;
    private readonly ConcurrentQueue<Action> _mainThreadQueue = new();

    private readonly Signal<UpdatePhase> _phase = Signal.Of(UpdatePhase.Idle);
    private readonly Signal<string> _statusText = Signal.Of(string.Empty);
    private readonly Signal<float> _downloadProgress = Signal.Of(0f);
    private readonly Signal<ReleaseUpdateInfo> _availableRelease = Signal.Of<ReleaseUpdateInfo>(null);
    private readonly Signal<string> _stagedVersion = Signal.Of(string.Empty);
    private readonly Signal<bool> _hasUpdateAttention = Signal.Of(false);

    private bool _disposed;

    public ISignal<UpdatePhase> Phase => _phase;
    public ISignal<string> StatusText => _statusText;
    public ISignal<float> DownloadProgress => _downloadProgress;
    public ISignal<ReleaseUpdateInfo> AvailableRelease => _availableRelease;
    public ISignal<string> StagedVersion => _stagedVersion;
    public ISignal<bool> HasUpdateAttention => _hasUpdateAttention;

    public SemVer CurrentVersion => _currentVersion;
    public bool IsPatcherLoadedInSession { get; }
    public bool IsPatcherFilePresent { get; }
    public bool CanAutoApplyOnRestart => IsPatcherLoadedInSession || IsPatcherFilePresent;
    public UpdateApplyResult LastApplyResult { get; }

    public DesktopUpdateService(DesktopUpdateOptions options, IUpdateHttpClient http)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _http = http ?? throw new ArgumentNullException(nameof(http));

        if (!SemVer.TryParse(_options.CurrentVersion, out _currentVersion))
            _currentVersion = new SemVer(0, 0, 0);

        _cacheRoot = UpdatePendingContract.GetUpdateCacheRoot(_options.BepInExCachePath);

        IsPatcherLoadedInSession = _options.DetectPatcherLoadedInSession?.Invoke() ?? false;
        IsPatcherFilePresent = !string.IsNullOrWhiteSpace(_options.BepInExPatcherPath)
            && File.Exists(Path.Combine(_options.BepInExPatcherPath, UpdatePendingContract.PatcherDllName));

        LastApplyResult = LoadLastApplyResult();

        InitializeInitialState();
    }

    public void Tick()
    {
        if (_disposed)
            return;

        _http.Tick();

        while (_mainThreadQueue.TryDequeue(out Action action))
            action();
    }

    public void CheckForUpdates(bool userInitiated)
    {
        if (_disposed)
            return;

        if (_phase.Value is UpdatePhase.Checking or UpdatePhase.Downloading or UpdatePhase.Extracting)
            return;

        string customFeedUrl = _options.GetCustomFeedUrl?.Invoke();
        bool useCustomJsonFeed = !string.IsNullOrWhiteSpace(customFeedUrl);

        SetState(UpdatePhase.Checking, "正在检查更新...");
        _downloadProgress.Value = 0f;

        if (useCustomJsonFeed)
        {
            string trimmedFeedUrl = customFeedUrl.Trim();
            _options.LogInfo?.Invoke($"Checking for updates from custom feed {trimmedFeedUrl}");

            _http.GetString(
                trimmedFeedUrl,
                CheckTimeoutSeconds,
                json => OnJsonCheckResponse(json, userInitiated),
                error => OnCheckError(error, userInitiated));
        }
        else
        {
            const string latestUrl = DesktopUpdateOptions.DefaultGitHubLatestReleaseUrl;
            _options.LogInfo?.Invoke($"Checking for updates via redirect {latestUrl}");

            _http.ResolveRedirectUrl(
                latestUrl,
                CheckTimeoutSeconds,
                finalUrl => OnRedirectCheckResponse(finalUrl, userInitiated),
                error => OnCheckError(error, userInitiated));
        }
    }

    public void DownloadAndStageUpdate()
    {
        if (_disposed)
            return;

        ReleaseUpdateInfo release = _availableRelease.Value;
        if (release == null)
            return;

        if (_phase.Value is UpdatePhase.Downloading or UpdatePhase.Extracting)
            return;

        if (!CanAutoApplyOnRestart)
        {
            SetState(
                UpdatePhase.Error,
                $"未检测到 Preloader 更新器（BepInEx/patchers/{UpdatePendingContract.PatcherDllName}），请手动下载完整压缩包覆盖安装。");
            return;
        }

        string downloadsDir = Path.Combine(_cacheRoot, UpdatePendingContract.DownloadsFolderName);
        string partPath = Path.Combine(downloadsDir, $"GOILauncher.Multiplayer-v{release.Version}.zip.part");
        string zipPath = Path.Combine(downloadsDir, $"GOILauncher.Multiplayer-v{release.Version}.zip");
        string downloadUrl = GitHubReleaseParser.ApplyMirrorPrefix(release.DownloadUrl, _options.GetMirrorPrefix?.Invoke());

        _downloadProgress.Value = 0f;
        SetState(UpdatePhase.Downloading, $"正在下载 v{release.Version}（0%）...");
        _options.LogInfo?.Invoke($"Downloading update v{release.Version} from {downloadUrl}");

        _http.DownloadFile(
            downloadUrl,
            partPath,
            DownloadTimeoutSeconds,
            progress =>
            {
                _downloadProgress.Value = progress;
                int percent = (int)Math.Round(progress * 100f);
                _statusText.Value = $"正在下载 v{release.Version}（{percent}%）...";
            },
            () => OnDownloadFinished(release, partPath, zipPath),
            error =>
            {
                _options.LogWarning?.Invoke("Update download failed: " + error);
                TryDeleteFile(partPath);
                SetState(UpdatePhase.Error, "下载更新失败：" + error);
            });
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _http.CancelAll();
        _http.Dispose();
    }

    private void InitializeInitialState()
    {
        // 如果磁盘上已经有针对更新版本的 pending.txt，直接展示待重启状态。
        string pendingPath = UpdatePendingContract.GetPendingManifestPath(_cacheRoot);
        if (File.Exists(pendingPath))
        {
            try
            {
                string raw = File.ReadAllText(pendingPath, Encoding.UTF8);
                if (UpdatePendingContract.TryParseManifest(raw, out PendingUpdateManifest manifest)
                    && SemVer.TryParse(manifest.Version, out SemVer pendingVer)
                    && pendingVer > _currentVersion
                    && Directory.Exists(manifest.StageDir))
                {
                    _stagedVersion.Value = manifest.Version;
                    string hint = CanAutoApplyOnRestart
                        ? $"v{manifest.Version} 已下载就绪，重启游戏后自动安装"
                        : $"v{manifest.Version} 已下载，但缺少 Preloader 更新器，无法在下次启动自动替换";
                    SetState(UpdatePhase.StagedRestartRequired, hint);
                    return;
                }
            }
            catch (Exception ex)
            {
                _options.LogWarning?.Invoke("Failed to inspect existing pending manifest: " + ex.Message);
            }
        }

        if (LastApplyResult != null)
        {
            if (LastApplyResult.Success)
            {
                SetState(UpdatePhase.Idle, $"当前版本 v{_currentVersion} · {LastApplyResult.Message}");
                return;
            }

            SetState(UpdatePhase.Error, $"上次自动更新未完成：{LastApplyResult.Message}");
            return;
        }

        if (!CanAutoApplyOnRestart)
        {
            SetState(UpdatePhase.Idle, $"当前版本 v{_currentVersion} · 未检测到 Preloader 更新器（仅支持检查与手动下载）");
            return;
        }

        SetState(UpdatePhase.Idle, $"当前版本 v{_currentVersion}");
    }

    private void OnRedirectCheckResponse(string finalUrl, bool userInitiated)
    {
        try
        {
            ReleaseUpdateInfo latest = GitHubReleaseParser.TryParseLatestRedirectUrl(finalUrl);
            ApplyResolvedRelease(latest);
        }
        catch (Exception ex)
        {
            _options.LogWarning?.Invoke("Failed to parse redirect release URL: " + ex.Message);
            if (userInitiated)
                SetState(UpdatePhase.Error, "解析版本信息失败：" + ex.Message);
            else
                RestoreIdleStatusAfterSilentFailure();
        }
    }

    private void OnJsonCheckResponse(string json, bool userInitiated)
    {
        try
        {
            ReleaseUpdateInfo latest = GitHubReleaseParser.SelectLatestApplicableRelease(json);
            ApplyResolvedRelease(latest);
        }
        catch (Exception ex)
        {
            _options.LogWarning?.Invoke("Failed to parse release feed: " + ex.Message);
            if (userInitiated)
                SetState(UpdatePhase.Error, "解析版本信息失败：" + ex.Message);
            else
                RestoreIdleStatusAfterSilentFailure();
        }
    }

    private void ApplyResolvedRelease(ReleaseUpdateInfo latest)
    {
        if (latest == null || latest.Version <= _currentVersion)
        {
            _availableRelease.Value = null;
            SetState(UpdatePhase.UpToDate, $"当前已是最新版本（v{_currentVersion}）");
            return;
        }

        _availableRelease.Value = latest;

        if (!string.IsNullOrEmpty(_stagedVersion.Value)
            && SemVer.TryParse(_stagedVersion.Value, out SemVer stagedVer)
            && stagedVer == latest.Version)
        {
            SetState(UpdatePhase.StagedRestartRequired, $"v{latest.Version} 已下载完成，重启游戏后生效");
            return;
        }

        string sizeLabel = latest.AssetSizeBytes > 0
            ? $"（{FormatBytes(latest.AssetSizeBytes)}）"
            : string.Empty;
        SetState(UpdatePhase.UpdateAvailable, $"发现新版本 v{latest.Version}{sizeLabel}");
    }

    private void OnCheckError(string error, bool userInitiated)
    {
        _options.LogWarning?.Invoke("Update check failed: " + error);
        if (userInitiated)
            SetState(UpdatePhase.Error, "检查更新失败：" + error);
        else
            RestoreIdleStatusAfterSilentFailure();
    }

    private void OnDownloadFinished(ReleaseUpdateInfo release, string partPath, string zipPath)
    {
        SetState(UpdatePhase.Extracting, $"正在校验并解压 v{release.Version}...");

        Task.Run(() =>
        {
            try
            {
                if (!File.Exists(partPath) || new FileInfo(partPath).Length == 0)
                    throw new IOException("下载的安装包为空或丢失。");

                if (File.Exists(zipPath))
                    File.Delete(zipPath);
                File.Move(partPath, zipPath);

                string stageDir = Path.Combine(
                    _cacheRoot,
                    UpdatePendingContract.StagingFolderName,
                    release.Version.ToString());

                UpdateArchiveExtractor.ExtractPluginPayload(zipPath, stageDir);

                PendingUpdateManifest manifest = new()
                {
                    Version = release.Version.ToString(),
                    TargetDir = _options.PluginInstallDir,
                    StageDir = stageDir,
                    ArchivePath = zipPath,
                    EntryDll = UpdatePendingContract.EntryDllName,
                    StagedAtUtc = DateTime.UtcNow.ToString("O"),
                };

                string pendingPath = UpdatePendingContract.GetPendingManifestPath(_cacheRoot);
                UpdatePendingContract.WriteAllTextAtomic(
                    pendingPath,
                    UpdatePendingContract.SerializeManifest(manifest));

                EnqueueMainThread(() =>
                {
                    _stagedVersion.Value = manifest.Version;
                    _downloadProgress.Value = 1f;
                    SetState(
                        UpdatePhase.StagedRestartRequired,
                        $"v{manifest.Version} 已下载就绪，重启游戏后自动安装");
                    _options.LogInfo?.Invoke($"Update v{manifest.Version} staged at {stageDir}.");
                });
            }
            catch (Exception ex)
            {
                TryDeleteFile(partPath);
                EnqueueMainThread(() =>
                {
                    _options.LogWarning?.Invoke("Failed to stage downloaded update: " + ex.Message);
                    SetState(UpdatePhase.Error, "解压更新包失败：" + ex.Message);
                });
            }
        });
    }

    private UpdateApplyResult LoadLastApplyResult()
    {
        string sessionRaw = _options.ReadSessionApplyResultRaw?.Invoke();
        if (!string.IsNullOrWhiteSpace(sessionRaw)
            && UpdatePendingContract.TryParseResult(sessionRaw, out UpdateApplyResult sessionResult))
        {
            return sessionResult;
        }

        return null;
    }

    private void RestoreIdleStatusAfterSilentFailure()
    {
        if (!string.IsNullOrEmpty(_stagedVersion.Value))
        {
            SetState(UpdatePhase.StagedRestartRequired, $"v{_stagedVersion.Value} 已下载就绪，重启游戏后自动安装");
            return;
        }

        SetState(UpdatePhase.Idle, $"当前版本 v{_currentVersion}");
    }

    private void SetState(UpdatePhase phase, string statusText)
    {
        _phase.Value = phase;
        _statusText.Value = statusText;
        _hasUpdateAttention.Value = phase is UpdatePhase.UpdateAvailable or UpdatePhase.StagedRestartRequired;
    }

    private void EnqueueMainThread(Action action)
    {
        if (!_disposed)
            _mainThreadQueue.Enqueue(action);
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes >= 1024L * 1024L)
            return $"{bytes / (1024d * 1024d):0.0} MB";
        if (bytes >= 1024L)
            return $"{bytes / 1024d:0.0} KB";
        return $"{bytes} B";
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
            // 忽略临时文件清理失败。
        }
    }
}
