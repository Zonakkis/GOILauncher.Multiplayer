using System;
using FluentUGUI.Reactive;

namespace GOILauncher.Multiplayer.Localization;

/// <summary>
/// 客户端本地化统一静态入口（独立于 <c>MultiplayerCore</c> 生命周期，在联机模块未加载时同样可用）。
/// 同时向非 FluentUGUI 场景提供 <see cref="Get"/> / <see cref="Format"/>，
/// 向 FluentUGUI 页面提供返回 <see cref="Computed{T}"/> 的 <see cref="Text(string)"/> 重载。
/// </summary>
public static class L10n
{
    private static readonly object InitLock = new();
    private static LocalizationCatalog _catalog;

    public static LocalizationCatalog Catalog
    {
        get
        {
            if (_catalog != null)
                return _catalog;

            lock (InitLock)
            {
                _catalog ??= LocalizationCatalog.LoadEmbedded();
                return _catalog;
            }
        }
    }

    public static string Setting => Catalog.Setting;

    public static string CurrentLanguage => Catalog.CurrentLanguage;

    public static ISignal<string> Language => Catalog.Language;

    public static event Action<string> LanguageChanged
    {
        add => Catalog.LanguageChanged += value;
        remove => Catalog.LanguageChanged -= value;
    }

    public static bool SetLanguage(string languageOrAuto) => Catalog.SetLanguage(languageOrAuto);

    public static string Get(string key) => Catalog.Get(key);

    public static string Format(string key, params object[] args) => Catalog.Format(key, args);

    public static Computed<string> Text(string key) => Catalog.Text(key);

    public static Computed<string> Text(string key, params object[] args) => Catalog.Text(key, args);

    public static Computed<string> Text<T1>(string key, ISignal<T1> arg1) => Catalog.Text(key, arg1);

    public static Computed<string> Text<T1, T2>(string key, ISignal<T1> arg1, ISignal<T2> arg2) =>
        Catalog.Text(key, arg1, arg2);

    public static string GetSettingDisplayName(string settingValue) => Catalog.GetSettingDisplayName(settingValue);
}
