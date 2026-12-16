using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using FluentUGUI.Reactive;

namespace GOILauncher.Multiplayer.Localization;

/// <summary>
/// 可独立实例化的本地化词典与响应式语言状态管理器。
/// 负责词条查找、回退链（当前语言 → 默认语言 → key 本身）、安全格式化与 <see cref="ISignal{T}"/> 联动。
/// </summary>
public sealed class LocalizationCatalog
{
    private const string EmbeddedResourcePrefix = "GOILauncher.Multiplayer.Localization.Resources.";
    private static readonly string[] EmptyStrings = new string[0];

    private readonly object _sync = new();
    private readonly Dictionary<string, Dictionary<string, string>> _tables;
    private readonly string _fallbackLanguage;
    private readonly Func<string> _systemLanguageDetector;
    private readonly Signal<string> _languageSignal;

    private string _setting;
    private string _currentLanguage;

    public event Action<string> LanguageChanged;

    public LocalizationCatalog(
        IDictionary<string, IDictionary<string, string>> tables,
        string fallbackLanguage = AppLanguage.Default,
        string initialSetting = AppLanguage.Auto,
        Func<string> systemLanguageDetector = null)
    {
        if (tables == null)
            throw new ArgumentNullException(nameof(tables));

        _tables = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, IDictionary<string, string>> entry in tables)
        {
            if (AppLanguage.IsNullOrWhiteSpace(entry.Key) || entry.Value == null)
                continue;

            var copy = new Dictionary<string, string>(entry.Value.Count, StringComparer.Ordinal);
            foreach (KeyValuePair<string, string> pair in entry.Value)
                copy[pair.Key] = pair.Value ?? string.Empty;

            _tables[entry.Key.Trim()] = copy;
        }

        _fallbackLanguage = AppLanguage.NormalizeLanguageCode(fallbackLanguage);
        _systemLanguageDetector = systemLanguageDetector;
        _setting = AppLanguage.NormalizeSetting(initialSetting);
        _currentLanguage = AppLanguage.ResolveEffective(_setting, _systemLanguageDetector);
        _languageSignal = Signal.Of(_currentLanguage, StringComparer.Ordinal);
    }

    public string FallbackLanguage => _fallbackLanguage;

    /// <summary>用户配置的语言偏好（<c>auto</c> / <c>zh-CN</c> / <c>en-US</c>）。</summary>
    public string Setting
    {
        get
        {
            lock (_sync)
                return _setting;
        }
    }

    /// <summary>当前实际生效的语言代码（<c>zh-CN</c> / <c>en-US</c>）。</summary>
    public string CurrentLanguage
    {
        get
        {
            lock (_sync)
                return _currentLanguage;
        }
    }

    /// <summary>当前生效语言的响应式信号，供 FluentUGUI 控件绑定或 <c>DropdownNode.RefreshOn</c> 订阅。</summary>
    public ISignal<string> Language => _languageSignal;

    /// <summary>
    /// 切换语言设置（支持 <c>auto</c>、<c>zh-CN</c>、<c>en-US</c> 及常见别名）。
    /// 返回实际生效语言是否发生变化。
    /// </summary>
    public bool SetLanguage(string languageOrAuto)
    {
        string normalizedSetting = AppLanguage.NormalizeSetting(languageOrAuto);
        string resolved = AppLanguage.ResolveEffective(normalizedSetting, _systemLanguageDetector);

        bool changed;
        lock (_sync)
        {
            _setting = normalizedSetting;
            changed = !string.Equals(_currentLanguage, resolved, StringComparison.Ordinal);
            if (changed)
                _currentLanguage = resolved;
        }

        if (!changed)
            return false;

        _languageSignal.Value = resolved;
        LanguageChanged?.Invoke(resolved);
        return true;
    }

    /// <summary>
    /// 按回退链获取词条原文：当前语言 → 默认回退语言（<c>zh-CN</c>）→ <paramref name="key"/> 本身。
    /// </summary>
    public string Get(string key)
    {
        if (string.IsNullOrEmpty(key))
            return string.Empty;

        string activeLanguage = CurrentLanguage;
        if (TryGetExact(activeLanguage, key, out string value))
            return value;

        if (!string.Equals(activeLanguage, _fallbackLanguage, StringComparison.OrdinalIgnoreCase)
            && TryGetExact(_fallbackLanguage, key, out string fallbackValue))
            return fallbackValue;

        return key;
    }

    /// <summary>
    /// 获取词条并按 <c>{0}</c>、<c>{1}</c> 占位符格式化。占位符异常时安全回退模板原文，不向外抛异常。
    /// </summary>
    public string Format(string key, params object[] args)
    {
        string template = Get(key);
        if (args == null || args.Length == 0)
            return template;

        try
        {
            return string.Format(CultureInfo.InvariantCulture, template, args);
        }
        catch (FormatException)
        {
            return template;
        }
    }

    /// <summary>返回随语言切换自动刷新的响应式词条，可隐式转为 <see cref="Val{T}"/> 传入 FluentUGUI 控件。</summary>
    public Computed<string> Text(string key)
    {
        return _languageSignal.Select(_ => Get(key));
    }

    /// <summary>返回随语言切换自动刷新的静态参数格式化词条。</summary>
    public Computed<string> Text(string key, params object[] args)
    {
        if (args == null || args.Length == 0)
            return Text(key);

        object[] captured = (object[])args.Clone();
        return _languageSignal.Select(_ => Format(key, captured));
    }

    /// <summary>返回随语言或单路参数信号变化自动刷新的响应式格式化词条。</summary>
    public Computed<string> Text<T1>(string key, ISignal<T1> arg1)
    {
        if (arg1 == null)
            throw new ArgumentNullException(nameof(arg1));

        return Signal.Combine(_languageSignal, arg1, (_, a1) => Format(key, a1));
    }

    /// <summary>返回随语言或两路参数信号变化自动刷新的响应式格式化词条。</summary>
    public Computed<string> Text<T1, T2>(string key, ISignal<T1> arg1, ISignal<T2> arg2)
    {
        if (arg1 == null)
            throw new ArgumentNullException(nameof(arg1));
        if (arg2 == null)
            throw new ArgumentNullException(nameof(arg2));

        return Signal.Combine(_languageSignal, arg1, arg2, (_, a1, a2) => Format(key, a1, a2));
    }

    /// <summary>
    /// 获取设置页语言下拉项的显示名称：<c>auto</c> 跟随当前语言翻译，具体语言始终使用其原生名称。
    /// </summary>
    public string GetSettingDisplayName(string settingValue)
    {
        string normalized = AppLanguage.NormalizeSetting(settingValue);
        if (string.Equals(normalized, AppLanguage.Auto, StringComparison.Ordinal))
            return Get("language.auto");

        return AppLanguage.GetNativeName(normalized);
    }

    internal bool TryGetExact(string languageCode, string key, out string value)
    {
        if (languageCode != null && _tables.TryGetValue(languageCode, out Dictionary<string, string> table)
            && table.TryGetValue(key, out value))
            return true;

        value = null;
        return false;
    }

    internal ReadOnlyCollection<string> GetKeys(string languageCode)
    {
        if (languageCode == null || !_tables.TryGetValue(languageCode, out Dictionary<string, string> table))
            return new ReadOnlyCollection<string>(EmptyStrings);

        var keys = new List<string>(table.Keys);
        keys.Sort(StringComparer.Ordinal);
        return new ReadOnlyCollection<string>(keys);
    }

    public static LocalizationCatalog LoadEmbedded(
        Assembly assembly = null,
        string initialSetting = AppLanguage.Auto,
        Func<string> systemLanguageDetector = null)
    {
        Assembly source = assembly ?? typeof(LocalizationCatalog).Assembly;
        var tables = new Dictionary<string, IDictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < AppLanguage.SupportedLanguages.Count; i++)
        {
            string code = AppLanguage.SupportedLanguages[i].Code;
            string resourceName = EmbeddedResourcePrefix + code + ".json";
            string json = ReadEmbeddedText(source, resourceName);
            tables[code] = LocalizationJsonParser.ParseStringMap(json);
        }

        return new LocalizationCatalog(
            tables,
            fallbackLanguage: AppLanguage.Default,
            initialSetting: initialSetting,
            systemLanguageDetector: systemLanguageDetector);
    }

    private static string ReadEmbeddedText(Assembly assembly, string resourceName)
    {
        using Stream stream = assembly.GetManifestResourceStream(resourceName);
        if (stream == null)
            throw new InvalidOperationException($"Embedded localization resource '{resourceName}' was not found in '{assembly.FullName}'.");

        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }
}
