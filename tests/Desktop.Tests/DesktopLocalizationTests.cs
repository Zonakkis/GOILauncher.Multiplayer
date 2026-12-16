using System;
using System.Collections.Generic;
using System.IO;
using FluentAssertions;
using GOILauncher.Multiplayer.Core.Data.Constants;
using GOILauncher.Multiplayer.Core.Data.Models;
using GOILauncher.Multiplayer.Localization;
using GOILauncher.Multiplayer.UI;
using GOILauncher.Multiplayer.UI.Config;
using GOILauncher.Multiplayer.Updating;
using NUnit.Framework;

namespace Desktop.Tests;

[TestFixture]
public sealed class DesktopLocalizationTests
{
    private string _originalSetting;
    private string _tempRoot;

    [SetUp]
    public void SetUp()
    {
        _originalSetting = L10n.Setting;
        _tempRoot = Path.Combine(Path.GetTempPath(), "GOIMultiplayerDesktopL10n_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);
    }

    [TearDown]
    public void TearDown()
    {
        L10n.SetLanguage(_originalSetting);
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
    public void MultiplayerSettings_DefaultLanguage_IsAuto()
    {
        MultiplayerSettings.DefaultLanguage.Should().Be(AppLanguage.Auto);
    }

    [Test]
    public void RoomUiText_AllRoomErrors_AreLocalizedInBothLanguages()
    {
        var nonNoneErrors = new List<RoomError>();
        foreach (RoomError error in Enum.GetValues(typeof(RoomError)))
        {
            if (error != RoomError.None)
                nonNoneErrors.Add(error);
        }

        nonNoneErrors.Should().NotBeEmpty();

        var zhMessages = new HashSet<string>(StringComparer.Ordinal);
        var enMessages = new HashSet<string>(StringComparer.Ordinal);

        foreach (RoomError error in nonNoneErrors)
        {
            L10n.SetLanguage(AppLanguage.ZhCn);
            string zh = RoomUiText.Error(error);
            zh.Should().NotBeNullOrWhiteSpace();
            zh.Should().NotStartWith("room.error.");
            zhMessages.Add(zh);

            L10n.SetLanguage(AppLanguage.EnUs);
            string en = RoomUiText.Error(error);
            en.Should().NotBeNullOrWhiteSpace();
            en.Should().NotStartWith("room.error.");
            en.Should().NotBe(zh);
            enMessages.Add(en);
        }

        zhMessages.Should().HaveCount(nonNoneErrors.Count);
        enMessages.Should().HaveCount(nonNoneErrors.Count);
    }

    [Test]
    public void RoomUiText_AndPortInputHelper_SwitchBetweenZhCnAndEnUs()
    {
        var lobby = new RoomInfo(RoomConstants.LobbyId, RoomConstants.LobbyName, false, 0, 1, null);
        var custom = new RoomInfo(2, "Speedrun", false, 4, 1, 1);

        L10n.SetLanguage(AppLanguage.ZhCn);
        RoomUiText.RoomName(lobby).Should().Be("大厅");
        RoomUiText.RoomName(custom).Should().Be("Speedrun");
        RoomUiText.Error(RoomError.RoomFull).Should().Be("房间人数已满。");
        PortInputHelper.InvalidPortMessage.Should().Contain("1-65535");

        L10n.SetLanguage(AppLanguage.EnUs);
        RoomUiText.RoomName(lobby).Should().Be("Lobby");
        RoomUiText.RoomName(custom).Should().Be("Speedrun");
        RoomUiText.Error(RoomError.RoomFull).Should().Be("Room is full.");
        PortInputHelper.InvalidPortMessage.Should().Contain("1 and 65535");
    }

    [Test]
    public void DesktopUpdateService_StatusText_RefreshesLiveWhenLanguageChanges()
    {
        string cachePath = Path.Combine(_tempRoot, "cache");
        Directory.CreateDirectory(cachePath);

        L10n.SetLanguage(AppLanguage.ZhCn);
        using var http = new StaticRedirectHttpClient("https://github.com/Zonakkis/GOILauncher.Multiplayer/releases/tag/v0.2.0");
        var options = new DesktopUpdateOptions
        {
            CurrentVersion = "0.1.0",
            BepInExCachePath = cachePath,
            BepInExPatcherPath = Path.Combine(_tempRoot, "patchers"),
            PluginInstallDir = Path.Combine(_tempRoot, "plugins"),
            DetectPatcherLoadedInSession = () => true,
            ReadSessionApplyResultRaw = () => null,
        };

        using var service = new DesktopUpdateService(options, http);
        service.StatusText.Value.Should().Be("当前版本 v0.1.0");

        L10n.SetLanguage(AppLanguage.EnUs);
        service.StatusText.Value.Should().Be("Current version v0.1.0");

        service.CheckForUpdates(userInitiated: true);
        service.Tick();
        service.Phase.Value.Should().Be(UpdatePhase.UpdateAvailable);
        service.StatusText.Value.Should().Be("Update available: v0.2.0");

        L10n.SetLanguage(AppLanguage.ZhCn);
        service.StatusText.Value.Should().Be("发现新版本 v0.2.0");
    }

    private sealed class StaticRedirectHttpClient : IUpdateHttpClient
    {
        private readonly string _redirectUrl;

        public StaticRedirectHttpClient(string redirectUrl) => _redirectUrl = redirectUrl;

        public void ResolveRedirectUrl(string url, int timeoutSeconds, Action<string> onSuccess, Action<string> onError) =>
            onSuccess?.Invoke(_redirectUrl);

        public void GetString(string url, int timeoutSeconds, Action<string> onSuccess, Action<string> onError) =>
            onSuccess?.Invoke("[]");

        public void DownloadFile(string url, string destinationPath, int timeoutSeconds, Action<float> onProgress, Action onSuccess, Action<string> onError) =>
            onError?.Invoke("stub");

        public void CancelAll() { }
        public void Tick() { }
        public void Dispose() { }
    }
}
