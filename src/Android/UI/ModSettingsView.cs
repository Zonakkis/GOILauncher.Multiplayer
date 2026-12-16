using System;
using GOILauncher.Multiplayer.Localization;
using MGC.Managers;
using MGC.UI;
using MGC.UI.Controls;
using UnityEngine;

namespace GOILauncher.Multiplayer.Android.UI;

/// <summary>
/// MGC 模组设置页中的简洁入口：展示当前联机状态并提供「打开联机面板」按钮；
/// 详细的连接与房间管理都在独立浮窗 <see cref="MultiplayerPanel"/> 中完成。
/// </summary>
public sealed class ModSettingsView : IDisposable
{
    private readonly Func<bool> _isLoaded;
    private readonly Func<string> _getStatusSummary;
    private readonly Action _openPanel;

    private GameObject _entryGroup;
    private string _initErrorSummary;
    private string _initErrorFull;
    private bool _languageSubscribed;
    private bool _disposed;

    public ModSettingsView(Func<bool> isLoaded, Func<string> getStatusSummary, Action openPanel)
    {
        _isLoaded = isLoaded ?? throw new ArgumentNullException(nameof(isLoaded));
        _getStatusSummary = getStatusSummary ?? throw new ArgumentNullException(nameof(getStatusSummary));
        _openPanel = openPanel ?? throw new ArgumentNullException(nameof(openPanel));
    }

    public void Build(Transform parent)
    {
        if (parent == null || _disposed)
            return;

        UIControls.CreateCategoryTitle(parent, L10n.Get("android.mod.title"), 40);
        _entryGroup = UIControls.CreateValueContentVertical(parent);

        if (!_languageSubscribed)
        {
            L10n.LanguageChanged += OnLanguageChanged;
            _languageSubscribed = true;
        }

        Refresh();
    }

    public void SetInitializeError(string summary, string fullDetail)
    {
        _initErrorSummary = summary;
        _initErrorFull = fullDetail;
        Refresh();
    }

    public void ClearInitializeError()
    {
        if (_initErrorSummary == null && _initErrorFull == null)
            return;

        _initErrorSummary = null;
        _initErrorFull = null;
        Refresh();
    }

    public void Refresh()
    {
        if (_disposed || _entryGroup == null)
            return;

        Transform container = _entryGroup.transform;
        ClearChildren(container);

        Color secondary = ThemeManager.ThemedTextSecondary(Color.gray);

        if (!_isLoaded())
        {
            if (!string.IsNullOrEmpty(_initErrorSummary))
            {
                UIControls.CreateContentText(container, L10n.Get("android.mod_settings.status_init_failed"), 30, AndroidTheme.TextDanger);
                UIControls.CreateContentText(container, _initErrorSummary, 22, AndroidTheme.TextDanger);
                UIControls.CreateButton(container, L10n.Get("android.mod_settings.copy_error"), OnCopyInitErrorClicked);
                return;
            }

            UIControls.CreateContentText(container, L10n.Get("android.mod_settings.status_disabled"), 28, secondary);
            return;
        }

        string summary = _getStatusSummary();
        UIControls.CreateContentText(container, L10n.Format("android.mod_settings.status_line", summary), 30);
        UIControls.CreateButton(container, L10n.Get("android.mod_settings.open_panel"), () => _openPanel());
        UIControls.CreateContentText(
            container,
            L10n.Get("android.mod_settings.shortcut_hint"),
            24,
            secondary);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        if (_languageSubscribed)
        {
            L10n.LanguageChanged -= OnLanguageChanged;
            _languageSubscribed = false;
        }

        _entryGroup = null;
    }

    private void OnLanguageChanged(string _)
    {
        Refresh();
    }

    private void OnCopyInitErrorClicked()
    {
        if (string.IsNullOrEmpty(_initErrorFull))
            return;

        GUIUtility.systemCopyBuffer = _initErrorFull;
        ToastStack.Show(L10n.Get("android.mod_settings.error_copied"));
    }

    private static void ClearChildren(Transform parent)
    {
        if (parent == null)
            return;

        for (int i = parent.childCount - 1; i >= 0; i--)
        {
            Transform child = parent.GetChild(i);
            if (child == null)
                continue;

            child.gameObject.SetActive(false);
            child.SetParent(null, false);
            UnityEngine.Object.Destroy(child.gameObject);
        }
    }
}
