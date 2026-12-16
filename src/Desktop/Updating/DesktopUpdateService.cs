using System;
using System.Collections.Concurrent;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using FluentUGUI.Reactive;
using GOILauncher.Multiplayer.Localization;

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

    private Func<string> _statusFormatter = () => string.Empty;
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
        L10n.LanguageChanged += OnLanguageChanged;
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

        SetState(UpdatePhase.Checking, () => L10n.Get("updater.status.checking"));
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
                () => L10n.Format("updater.error.missing_patcher", UpdatePendingContract.PatcherDllName));
            return;
        }

        string downloadsDir = Path.Combine(_cacheRoot, UpdatePendingContract.DownloadsFolderName);
        string partPath = Path.Combine(downloadsDir, $"GOILauncher.Multiplayer-v{release.Version}.zip.part");
        string zipPath = Path.Combine(downloadsDir, $"GOILauncher.Multiplayer-v{release.Version}.zip");
        string downloadUrl = GitHubReleaseParser.ApplyMirrorPrefix(release.DownloadUrl, _options.GetMirrorPrefix?.Invoke());

        _downloadProgress.Value = 0f;
        SetState(UpdatePhase.Downloading, () => L10n.Format("updater.status.downloading", release.Version, 0));
        _options.LogInfo?.Invoke($"Downloading update v{release.Version} from {downloadUrl}");

        _http.DownloadFile(
            downloadUrl,
            partPath,
            DownloadTimeoutSeconds,
            progress =>
            {
                _downloadProgress.Value = progress;
                int percent = (int)Math.Round(progress * 100f);
                UpdateStatusFormatter(() => L10n.Format("updater.status.downloading", release.Version, percent));
            },
            () => OnDownloadFinished(release, partPath, zipPath),
            error =>
            {
                _options.LogWarning?.Invoke("Update download failed: " + error);
                TryDeleteFile(partPath);
                SetState(UpdatePhase.Error, () => L10n.Format("updater.error.download_failed", error));
            });
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        L10n.LanguageChanged -= OnLanguageChanged;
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
                    string stagedVerText = manifest.Version;
                    bool canAutoApply = CanAutoApplyOnRestart;
                    SetState(
                        UpdatePhase.StagedRestartRequired,
                        () => L10n.Format(
                            canAutoApply ? "updater.status.staged_ready" : "updater.status.staged_no_patcher",
                            stagedVerText));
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
            string applyMessage = LastApplyResult.Message;
            if (LastApplyResult.Success)
            {
                SetState(UpdatePhase.Idle, () => L10n.Format("updater.status.current_with_result", _currentVersion, applyMessage));
                return;
            }

            SetState(UpdatePhase.Error, () => L10n.Format("updater.status.last_apply_failed", applyMessage));
            return;
        }

        if (!CanAutoApplyOnRestart)
        {
            SetState(UpdatePhase.Idle, () => L10n.Format("updater.status.current_no_patcher", _currentVersion));
            return;
        }

        SetState(UpdatePhase.Idle, () => L10n.Format("updater.status.current", _currentVersion));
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
            {
                string err = ex.Message;
                SetState(UpdatePhase.Error, () => L10n.Format("updater.error.parse_failed", err));
            }
            else
            {
                RestoreIdleStatusAfterSilentFailure();
            }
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
            {
                string err = ex.Message;
                SetState(UpdatePhase.Error, () => L10n.Format("updater.error.parse_failed", err));
            }
            else
            {
                RestoreIdleStatusAfterSilentFailure();
            }
        }
    }

    private void ApplyResolvedRelease(ReleaseUpdateInfo latest)
    {
        if (latest == null || latest.Version <= _currentVersion)
        {
            _availableRelease.Value = null;
            SetState(UpdatePhase.UpToDate, () => L10n.Format("updater.status.up_to_date", _currentVersion));
            return;
        }

        _availableRelease.Value = latest;

        if (!string.IsNullOrEmpty(_stagedVersion.Value)
            && SemVer.TryParse(_stagedVersion.Value, out SemVer stagedVer)
            && stagedVer == latest.Version)
        {
            SetState(UpdatePhase.StagedRestartRequired, () => L10n.Format("updater.status.staged_ready_short", latest.Version));
            return;
        }

        if (latest.AssetSizeBytes > 0)
        {
            string formattedSize = FormatBytes(latest.AssetSizeBytes);
            SetState(UpdatePhase.UpdateAvailable, () => L10n.Format("updater.status.available_with_size", latest.Version, formattedSize));
        }
        else
        {
            SetState(UpdatePhase.UpdateAvailable, () => L10n.Format("updater.status.available", latest.Version));
        }
    }

    private void OnCheckError(string error, bool userInitiated)
    {
        _options.LogWarning?.Invoke("Update check failed: " + error);
        if (userInitiated)
            SetState(UpdatePhase.Error, () => L10n.Format("updater.error.check_failed", error));
        else
            RestoreIdleStatusAfterSilentFailure();
    }

    private void OnDownloadFinished(ReleaseUpdateInfo release, string partPath, string zipPath)
    {
        SetState(UpdatePhase.Extracting, () => L10n.Format("updater.status.extracting", release.Version));

        Task.Run(() =>
        {
            try
            {
                if (!File.Exists(partPath) || new FileInfo(partPath).Length == 0)
                    throw new IOException(L10n.Get("updater.error.empty_download"));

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
                    string stagedVerText = manifest.Version;
                    SetState(
                        UpdatePhase.StagedRestartRequired,
                        () => L10n.Format("updater.status.staged_ready", stagedVerText));
                    _options.LogInfo?.Invoke($"Update v{manifest.Version} staged at {stageDir}.");
                });
            }
            catch (Exception ex)
            {
                TryDeleteFile(partPath);
                EnqueueMainThread(() =>
                {
                    _options.LogWarning?.Invoke("Failed to stage downloaded update: " + ex.Message);
                    string err = ex.Message;
                    SetState(UpdatePhase.Error, () => L10n.Format("updater.error.extract_failed", err));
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
            string stagedVerText = _stagedVersion.Value;
            SetState(UpdatePhase.StagedRestartRequired, () => L10n.Format("updater.status.staged_ready", stagedVerText));
            return;
        }

        SetState(UpdatePhase.Idle, () => L10n.Format("updater.status.current", _currentVersion));
    }

    private void OnLanguageChanged(string _)
    {
        if (_disposed || _statusFormatter == null)
            return;

        _statusText.Value = _statusFormatter();
    }

    private void UpdateStatusFormatter(Func<string> statusFormatter)
    {
        _statusFormatter = statusFormatter ?? (() => string.Empty);
        _statusText.Value = _statusFormatter();
    }

    private void SetState(UpdatePhase phase, Func<string> statusFormatter)
    {
        _phase.Value = phase;
        UpdateStatusFormatter(statusFormatter);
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
