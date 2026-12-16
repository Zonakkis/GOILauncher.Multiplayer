using System;
using System.Collections.Generic;
using FluentAssertions;
using FluentUGUI.Reactive;
using GOILauncher.Multiplayer.Localization;
using NUnit.Framework;
using UnityEngine;

namespace Localization.Tests;

[TestFixture]
public class LocalizationCatalogTests
{
    private static LocalizationCatalog CreateSampleCatalog(
        string initialSetting = AppLanguage.ZhCn,
        Func<string> systemLanguageDetector = null)
    {
        var tables = new Dictionary<string, IDictionary<string, string>>
        {
            [AppLanguage.ZhCn] = new Dictionary<string, string>
            {
                ["language.auto"] = "自动",
                ["greeting"] = "你好",
                ["only_zh"] = "仅中文存在",
                ["welcome"] = "欢迎 {0}",
                ["pair"] = "{0} 加入了 {1}",
                ["bad_fmt"] = "格式错误 {0",
            },
            [AppLanguage.EnUs] = new Dictionary<string, string>
            {
                ["language.auto"] = "Auto",
                ["greeting"] = "Hello",
                ["welcome"] = "Welcome {0}",
                ["pair"] = "{0} joined {1}",
                ["bad_fmt"] = "Broken {0",
            },
        };

        return new LocalizationCatalog(
            tables,
            fallbackLanguage: AppLanguage.ZhCn,
            initialSetting: initialSetting,
            systemLanguageDetector: systemLanguageDetector);
    }

    [TestCase(null, AppLanguage.Auto)]
    [TestCase("", AppLanguage.Auto)]
    [TestCase("auto", AppLanguage.Auto)]
    [TestCase("AUTO", AppLanguage.Auto)]
    [TestCase("zh", AppLanguage.ZhCn)]
    [TestCase("zh-CN", AppLanguage.ZhCn)]
    [TestCase("zh-Hans", AppLanguage.ZhCn)]
    [TestCase("zh-TW", AppLanguage.ZhCn)]
    [TestCase("zh_HK", AppLanguage.ZhCn)]
    [TestCase("en", AppLanguage.EnUs)]
    [TestCase("en-US", AppLanguage.EnUs)]
    [TestCase("en-GB", AppLanguage.EnUs)]
    [TestCase("fr-FR", AppLanguage.Auto)]
    public void AppLanguage_NormalizeSetting_MapsExpectedValues(string input, string expected)
    {
        AppLanguage.NormalizeSetting(input).Should().Be(expected);
    }

    [TestCase("zh-CN", AppLanguage.ZhCn)]
    [TestCase("zh-TW", AppLanguage.ZhCn)]
    [TestCase("zh-HK", AppLanguage.ZhCn)]
    [TestCase("zh-Hans-CN", AppLanguage.ZhCn)]
    [TestCase("en-US", AppLanguage.EnUs)]
    [TestCase("ja-JP", AppLanguage.EnUs)]
    [TestCase("de-DE", AppLanguage.EnUs)]
    [TestCase("", AppLanguage.ZhCn)]
    public void AppLanguage_ResolveFromCultureName_MapsChineseIncludingTraditionalToZhCn(string culture, string expected)
    {
        AppLanguage.ResolveFromCultureName(culture).Should().Be(expected);
    }

    [Test]
    public void AppLanguage_ResolveFromUnitySystemLanguage_MapsExpectedValues()
    {
        AppLanguage.ResolveFromUnitySystemLanguage(SystemLanguage.Chinese).Should().Be(AppLanguage.ZhCn);
        AppLanguage.ResolveFromUnitySystemLanguage(SystemLanguage.ChineseSimplified).Should().Be(AppLanguage.ZhCn);
        AppLanguage.ResolveFromUnitySystemLanguage(SystemLanguage.ChineseTraditional).Should().Be(AppLanguage.ZhCn);
        AppLanguage.ResolveFromUnitySystemLanguage(SystemLanguage.English).Should().Be(AppLanguage.EnUs);
        AppLanguage.ResolveFromUnitySystemLanguage(SystemLanguage.Japanese).Should().Be(AppLanguage.EnUs);
        AppLanguage.ResolveFromUnitySystemLanguage(SystemLanguage.Unknown).Should().BeNull();
    }

    [Test]
    public void AppLanguage_DetectSystemLanguage_InNonUnityHost_FallsBackSafelyWithoutThrowing()
    {
        string detected = AppLanguage.DetectSystemLanguage();
        detected.Should().BeOneOf(AppLanguage.ZhCn, AppLanguage.EnUs);
    }

    [Test]
    public void Catalog_Get_FollowsFallbackChain_ActiveToDefaultToKey()
    {
        LocalizationCatalog catalog = CreateSampleCatalog(AppLanguage.EnUs);

        catalog.Get("greeting").Should().Be("Hello");
        catalog.Get("only_zh").Should().Be("仅中文存在");
        catalog.Get("missing.key").Should().Be("missing.key");
        catalog.Get("").Should().BeEmpty();
        catalog.Get(null).Should().BeEmpty();
    }

    [Test]
    public void Catalog_Format_FormatsArgumentsAndSafelyHandlesMalformedTemplate()
    {
        LocalizationCatalog catalog = CreateSampleCatalog(AppLanguage.EnUs);

        catalog.Format("welcome", "Alice").Should().Be("Welcome Alice");
        catalog.Format("pair", "Alice", "Lobby").Should().Be("Alice joined Lobby");
        catalog.Format("bad_fmt", "Alice").Should().Be("Broken {0");
    }

    [Test]
    public void Catalog_SetLanguage_ResolvesAutoAndEmitsEventsOnlyOnEffectiveChange()
    {
        string detectedSystem = AppLanguage.EnUs;
        LocalizationCatalog catalog = CreateSampleCatalog(
            initialSetting: AppLanguage.Auto,
            systemLanguageDetector: () => detectedSystem);

        catalog.Setting.Should().Be(AppLanguage.Auto);
        catalog.CurrentLanguage.Should().Be(AppLanguage.EnUs);

        var events = new List<string>();
        catalog.LanguageChanged += lang => events.Add(lang);

        // 显式切到当前已生效的 en-US：Setting 改变，但生效语言不变，不广播事件
        catalog.SetLanguage(AppLanguage.EnUs).Should().BeFalse();
        catalog.Setting.Should().Be(AppLanguage.EnUs);
        events.Should().BeEmpty();

        // 切到 zh-CN：生效语言变化，广播事件
        catalog.SetLanguage(AppLanguage.ZhCn).Should().BeTrue();
        catalog.CurrentLanguage.Should().Be(AppLanguage.ZhCn);
        events.Should().Equal(AppLanguage.ZhCn);

        // 切回 auto：重新按系统语言解析回 en-US
        catalog.SetLanguage(AppLanguage.Auto).Should().BeTrue();
        catalog.Setting.Should().Be(AppLanguage.Auto);
        catalog.CurrentLanguage.Should().Be(AppLanguage.EnUs);
        events.Should().Equal(AppLanguage.ZhCn, AppLanguage.EnUs);
    }

    [Test]
    public void Catalog_ReactiveText_UpdatesOnLanguageAndArgSignals_AndCleansUpScope()
    {
        LocalizationCatalog catalog = CreateSampleCatalog(AppLanguage.ZhCn);
        var player = Signal.Of("Alice");
        var room = Signal.Of("Lobby");

        Computed<string> staticText = catalog.Text("greeting");
        Computed<string> oneArgText = catalog.Text("welcome", player);
        Computed<string> twoArgText = catalog.Text("pair", player, room);

        var staticSeen = new List<string>();
        var oneArgSeen = new List<string>();
        var twoArgSeen = new List<string>();

        var scope = new UiScope();
        staticText.Bind(scope, v => staticSeen.Add(v));
        oneArgText.Bind(scope, v => oneArgSeen.Add(v));
        twoArgText.Bind(scope, v => twoArgSeen.Add(v));

        catalog.SetLanguage(AppLanguage.EnUs);
        player.Value = "Bob";
        room.Value = "Room 1";

        staticSeen.Should().Equal("你好", "Hello");
        oneArgSeen.Should().Equal("欢迎 Alice", "Welcome Alice", "Welcome Bob");
        twoArgSeen.Should().Equal("Alice 加入了 Lobby", "Alice joined Lobby", "Bob joined Lobby", "Bob joined Room 1");

        scope.Dispose();
        player.SubscriberCount.Should().Be(0);
        room.SubscriberCount.Should().Be(0);

        catalog.SetLanguage(AppLanguage.ZhCn);
        staticSeen.Should().HaveCount(2);
    }

    [Test]
    public void Catalog_GetSettingDisplayName_KeepsLanguageNativeNamesStable()
    {
        LocalizationCatalog catalog = CreateSampleCatalog(AppLanguage.ZhCn);

        catalog.GetSettingDisplayName(AppLanguage.Auto).Should().Be("自动");
        catalog.GetSettingDisplayName(AppLanguage.ZhCn).Should().Be("简体中文");
        catalog.GetSettingDisplayName(AppLanguage.EnUs).Should().Be("English");

        catalog.SetLanguage(AppLanguage.EnUs);

        catalog.GetSettingDisplayName(AppLanguage.Auto).Should().Be("Auto");
        catalog.GetSettingDisplayName(AppLanguage.ZhCn).Should().Be("简体中文");
        catalog.GetSettingDisplayName(AppLanguage.EnUs).Should().Be("English");
    }
}
