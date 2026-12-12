using System;
using System.Collections.Concurrent;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using GOILauncher.Multiplayer.Updating;
using UpdaterApplier = GOILauncher.Multiplayer.Updater.PendingUpdateApplier;
using UpdaterApplyResult = GOILauncher.Multiplayer.Updater.UpdateApplyResult;
using NUnit.Framework;

namespace Desktop.Tests;

[TestFixture]
public sealed class DesktopUpdateEndToEndTests
{
    private string _tempRoot;

    [SetUp]
    public void SetUp()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "GOIMultiplayerUpdaterE2E_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);
    }

    [TearDown]
    public void TearDown()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
                Directory.Delete(_tempRoot, recursive: true);
        }
        catch
        {
            // Ignore cleanup errors.
        }
    }

    [Test]
    public void FullLoop_CheckDownloadStageAndPreloaderApply_OverLocalHttpServer()
    {
        string cachePath = Path.Combine(_tempRoot, "BepInEx", "cache");
        string patchersPath = Path.Combine(_tempRoot, "BepInEx", "patchers");
        string pluginsPath = Path.Combine(_tempRoot, "BepInEx", "plugins");
        string pluginDir = Path.Combine(pluginsPath, "GOILauncher.Multiplayer");
        Directory.CreateDirectory(cachePath);
        Directory.CreateDirectory(patchersPath);
        Directory.CreateDirectory(pluginDir);

        File.WriteAllText(Path.Combine(patchersPath, UpdatePendingContract.PatcherDllName), "patcher-marker");
        File.WriteAllText(Path.Combine(pluginDir, "GOILauncher.Multiplayer.dll"), "v0.1.0-binary");
        File.WriteAllText(Path.Combine(pluginDir, "OldLib.dll"), "v0.1.0-old-lib");

        string serverZipPath = Path.Combine(_tempRoot, "server-v0.2.0.zip");
        using (ZipArchive zip = ZipFile.Open(serverZipPath, ZipArchiveMode.Create))
        {
            WriteZipEntry(zip, "BepInEx/plugins/GOILauncher.Multiplayer/GOILauncher.Multiplayer.dll", "v0.2.0-binary");
            WriteZipEntry(zip, "BepInEx/plugins/GOILauncher.Multiplayer/NewLib.dll", "v0.2.0-new-lib");
            WriteZipEntry(zip, "BepInEx/patchers/GOILauncher.Multiplayer.Updater.dll", "v0.2.0-patcher");
        }

        byte[] zipBytes = File.ReadAllBytes(serverZipPath);
        int port = AllocateFreePort();
        string baseUrl = $"http://127.0.0.1:{port}";
        string feedUrl = $"{baseUrl}/releases.json";
        string downloadUrl = $"{baseUrl}/download/GOILauncher.Multiplayer-v0.2.0-BepInEx5.zip";

        string releaseJson = $$"""
        [
          {
            "tag_name": "v0.2.0",
            "name": "v0.2.0 Test Release",
            "draft": false,
            "prerelease": false,
            "html_url": "{{baseUrl}}/releases/v0.2.0",
            "assets": [
              {
                "name": "GOILauncher.Multiplayer-v0.2.0-BepInEx5.zip",
                "size": {{zipBytes.Length}},
                "browser_download_url": "{{downloadUrl}}"
              }
            ]
          }
        ]
        """;

        using HttpListener listener = new();
        listener.Prefixes.Add(baseUrl + "/");
        listener.Start();

        Task serverLoop = Task.Run(() => ServeOnceLoop(listener, releaseJson, zipBytes));

        try
        {
            using LocalHttpUpdateClient httpClient = new();
            DesktopUpdateOptions options = new()
            {
                CurrentVersion = "0.1.0",
                BepInExCachePath = cachePath,
                BepInExPatcherPath = patchersPath,
                PluginInstallDir = pluginDir,
                GetCustomFeedUrl = () => feedUrl,
                DetectPatcherLoadedInSession = () => true,
                ReadSessionApplyResultRaw = () => null,
            };

            using DesktopUpdateService service = new(options, httpClient);
            service.CanAutoApplyOnRestart.Should().BeTrue();
            service.HasUpdateAttention.Value.Should().BeFalse();

            // Step 1: Check for updates.
            service.CheckForUpdates(userInitiated: true);
            PumpUntil(service, () => service.Phase.Value == UpdatePhase.UpdateAvailable, TimeSpan.FromSeconds(5));

            service.AvailableRelease.Value.Should().NotBeNull();
            service.AvailableRelease.Value.Version.ToString().Should().Be("0.2.0");
            service.HasUpdateAttention.Value.Should().BeTrue();

            // Step 2: Download & stage update.
            service.DownloadAndStageUpdate();
            PumpUntil(service, () => service.Phase.Value == UpdatePhase.StagedRestartRequired, TimeSpan.FromSeconds(10));

            service.StagedVersion.Value.Should().Be("0.2.0");
            File.Exists(UpdatePendingContract.GetPendingManifestPath(UpdatePendingContract.GetUpdateCacheRoot(cachePath)))
                .Should().BeTrue();

            // Step 3: Simulate game restart — Preloader Patcher applies staged update before plugins load.
            UpdaterApplyResult applyResult = UpdaterApplier.ApplyPendingUpdate(cachePath, pluginsPath);

            applyResult.Should().NotBeNull();
            applyResult.Success.Should().BeTrue();
            applyResult.TargetVersion.Should().Be("0.2.0");

            File.ReadAllText(Path.Combine(pluginDir, "GOILauncher.Multiplayer.dll")).Should().Be("v0.2.0-binary");
            File.ReadAllText(Path.Combine(pluginDir, "NewLib.dll")).Should().Be("v0.2.0-new-lib");
            File.Exists(Path.Combine(pluginDir, "OldLib.dll")).Should().BeFalse();
        }
        finally
        {
            listener.Stop();
            try { serverLoop.Wait(TimeSpan.FromSeconds(2)); } catch { }
        }
    }

    [Test]
    public void CheckForUpdates_ReportsUpToDate_WhenCurrentMatchesLatest()
    {
        string cachePath = Path.Combine(_tempRoot, "cache");
        Directory.CreateDirectory(cachePath);

        using StubHttpClient stub = new(redirectUrl: "https://github.com/Zonakkis/GOILauncher.Multiplayer/releases/tag/v0.1.0");
        DesktopUpdateOptions options = new()
        {
            CurrentVersion = "0.1.0",
            BepInExCachePath = cachePath,
            BepInExPatcherPath = Path.Combine(_tempRoot, "patchers"),
            PluginInstallDir = Path.Combine(_tempRoot, "plugins", "GOILauncher.Multiplayer"),
            DetectPatcherLoadedInSession = () => false,
            ReadSessionApplyResultRaw = () => null,
        };

        using DesktopUpdateService service = new(options, stub);
        service.CanAutoApplyOnRestart.Should().BeFalse();

        service.CheckForUpdates(userInitiated: true);
        service.Tick();

        service.Phase.Value.Should().Be(UpdatePhase.UpToDate);
        service.HasUpdateAttention.Value.Should().BeFalse();
    }

    [Test]
    public void CheckForUpdates_DefaultMode_DetectsNewReleaseViaRedirectWithoutGitHubApi()
    {
        string cachePath = Path.Combine(_tempRoot, "cache-redirect");
        Directory.CreateDirectory(cachePath);

        using StubHttpClient stub = new(redirectUrl: "https://github.com/Zonakkis/GOILauncher.Multiplayer/releases/tag/v0.1.1");
        DesktopUpdateOptions options = new()
        {
            CurrentVersion = "0.1.0",
            BepInExCachePath = cachePath,
            BepInExPatcherPath = Path.Combine(_tempRoot, "patchers"),
            PluginInstallDir = Path.Combine(_tempRoot, "plugins", "GOILauncher.Multiplayer"),
            DetectPatcherLoadedInSession = () => true,
            ReadSessionApplyResultRaw = () => null,
        };

        using DesktopUpdateService service = new(options, stub);
        service.CheckForUpdates(userInitiated: true);
        service.Tick();

        service.Phase.Value.Should().Be(UpdatePhase.UpdateAvailable);
        service.AvailableRelease.Value.Should().NotBeNull();
        service.AvailableRelease.Value.Version.ToString().Should().Be("0.1.1");
        service.AvailableRelease.Value.DownloadUrl.Should().Be(
            "https://github.com/Zonakkis/GOILauncher.Multiplayer/releases/download/v0.1.1/GOILauncher.Multiplayer-v0.1.1-BepInEx5.zip");
        stub.LastRedirectUrlRequested.Should().Be(DesktopUpdateOptions.DefaultGitHubLatestReleaseUrl);
    }

    private static void PumpUntil(DesktopUpdateService service, Func<bool> predicate, TimeSpan timeout)
    {
        DateTime deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            service.Tick();
            if (predicate())
                return;
            Thread.Sleep(15);
        }

        Assert.Fail($"Condition not met within {timeout.TotalSeconds:0.0}s. Current phase={service.Phase.Value}, status={service.StatusText.Value}");
    }

    private static void ServeOnceLoop(HttpListener listener, string releaseJson, byte[] zipBytes)
    {
        byte[] jsonBytes = Encoding.UTF8.GetBytes(releaseJson);
        while (listener.IsListening)
        {
            HttpListenerContext ctx;
            try
            {
                ctx = listener.GetContext();
            }
            catch
            {
                break;
            }

            try
            {
                string path = ctx.Request.Url.AbsolutePath;
                if (path == "/releases.json")
                {
                    ctx.Response.StatusCode = 200;
                    ctx.Response.ContentType = "application/json; charset=utf-8";
                    ctx.Response.ContentLength64 = jsonBytes.Length;
                    ctx.Response.OutputStream.Write(jsonBytes, 0, jsonBytes.Length);
                }
                else if (path.StartsWith("/download/", StringComparison.Ordinal))
                {
                    ctx.Response.StatusCode = 200;
                    ctx.Response.ContentType = "application/zip";
                    ctx.Response.ContentLength64 = zipBytes.Length;
                    ctx.Response.OutputStream.Write(zipBytes, 0, zipBytes.Length);
                }
                else
                {
                    ctx.Response.StatusCode = 404;
                }
            }
            finally
            {
                ctx.Response.OutputStream.Close();
            }
        }
    }

    private static void WriteZipEntry(ZipArchive zip, string entryName, string content)
    {
        ZipArchiveEntry entry = zip.CreateEntry(entryName);
        using StreamWriter writer = new(entry.Open(), Encoding.UTF8);
        writer.Write(content);
    }

    private static int AllocateFreePort()
    {
        TcpListener tcp = new(IPAddress.Loopback, 0);
        try
        {
            tcp.Start();
            return ((IPEndPoint)tcp.LocalEndpoint).Port;
        }
        finally
        {
            tcp.Stop();
        }
    }

    private sealed class LocalHttpUpdateClient : IUpdateHttpClient
    {
        private readonly HttpClient _client = new();
        private readonly ConcurrentQueue<Action> _callbacks = new();

        public void ResolveRedirectUrl(string url, int timeoutSeconds, Action<string> onSuccess, Action<string> onError)
        {
            Task.Run(async () =>
            {
                try
                {
                    using HttpRequestMessage req = new(HttpMethod.Head, url);
                    using HttpResponseMessage res = await _client.SendAsync(req).ConfigureAwait(false);
                    res.EnsureSuccessStatusCode();
                    string finalUrl = res.RequestMessage.RequestUri.ToString();
                    _callbacks.Enqueue(() => onSuccess?.Invoke(finalUrl));
                }
                catch (Exception ex)
                {
                    _callbacks.Enqueue(() => onError?.Invoke(ex.Message));
                }
            });
        }

        public void GetString(string url, int timeoutSeconds, Action<string> onSuccess, Action<string> onError)
        {
            Task.Run(async () =>
            {
                try
                {
                    string body = await _client.GetStringAsync(url).ConfigureAwait(false);
                    _callbacks.Enqueue(() => onSuccess?.Invoke(body));
                }
                catch (Exception ex)
                {
                    _callbacks.Enqueue(() => onError?.Invoke(ex.Message));
                }
            });
        }

        public void DownloadFile(
            string url,
            string destinationPath,
            int timeoutSeconds,
            Action<float> onProgress,
            Action onSuccess,
            Action<string> onError)
        {
            Task.Run(async () =>
            {
                try
                {
                    string dir = Path.GetDirectoryName(destinationPath);
                    if (!string.IsNullOrEmpty(dir))
                        Directory.CreateDirectory(dir);

                    byte[] bytes = await _client.GetByteArrayAsync(url).ConfigureAwait(false);
                    File.WriteAllBytes(destinationPath, bytes);
                    _callbacks.Enqueue(() =>
                    {
                        onProgress?.Invoke(1f);
                        onSuccess?.Invoke();
                    });
                }
                catch (Exception ex)
                {
                    _callbacks.Enqueue(() => onError?.Invoke(ex.Message));
                }
            });
        }

        public void Tick()
        {
            while (_callbacks.TryDequeue(out Action cb))
                cb();
        }

        public void CancelAll() { }

        public void Dispose() => _client.Dispose();
    }

    private sealed class StubHttpClient : IUpdateHttpClient
    {
        private readonly string _redirectUrl;
        private readonly string _json;

        public string LastRedirectUrlRequested { get; private set; }

        public StubHttpClient(string redirectUrl = null, string json = null)
        {
            _redirectUrl = redirectUrl;
            _json = json;
        }

        public void ResolveRedirectUrl(string url, int timeoutSeconds, Action<string> onSuccess, Action<string> onError)
        {
            LastRedirectUrlRequested = url;
            onSuccess?.Invoke(_redirectUrl ?? url);
        }

        public void GetString(string url, int timeoutSeconds, Action<string> onSuccess, Action<string> onError) =>
            onSuccess?.Invoke(_json ?? "[]");

        public void DownloadFile(string url, string destinationPath, int timeoutSeconds, Action<float> onProgress, Action onSuccess, Action<string> onError) =>
            onError?.Invoke("Not implemented in stub.");

        public void CancelAll() { }
        public void Tick() { }
        public void Dispose() { }
    }
}
