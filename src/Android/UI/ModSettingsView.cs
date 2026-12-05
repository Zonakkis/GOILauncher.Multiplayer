using System;
using MGC.Managers;
using MGC.UI;
using MGC.UI.Controls;
using UnityEngine;

namespace GOILauncher.Multiplayer.Android.UI;

/// <summary>
/// MGC 模组设置页中的简洁入口：展示当前联机状态并提供「打开联机面板」按钮；
/// 详细的连接与房间管理都在独立浮窗 <see cref="MultiplayerPanel"/> 中完成。
/// </summary>
public sealed class ModSettingsView
{
    private readonly Func<bool> _isLoaded;
    private readonly Func<string> _getStatusSummary;
    private readonly Action _openPanel;

    private GameObject _entryGroup;
    private string _initErrorSummary;
    private string _initErrorFull;

    public ModSettingsView(Func<bool> isLoaded, Func<string> getStatusSummary, Action openPanel)
    {
        _isLoaded = isLoaded ?? throw new ArgumentNullException(nameof(isLoaded));
        _getStatusSummary = getStatusSummary ?? throw new ArgumentNullException(nameof(getStatusSummary));
        _openPanel = openPanel ?? throw new ArgumentNullException(nameof(openPanel));
    }

    public void Build(Transform parent)
    {
        if (parent == null)
            return;

        UIControls.CreateCategoryTitle(parent, "多人联机", 40);
        _entryGroup = UIControls.CreateValueContentVertical(parent);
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
        if (_entryGroup == null)
            return;

        Transform container = _entryGroup.transform;
        ClearChildren(container);

        Color secondary = ThemeManager.ThemedTextSecondary(Color.gray);

        if (!_isLoaded())
        {
            if (!string.IsNullOrEmpty(_initErrorSummary))
            {
                UIControls.CreateContentText(container, "状态：MultiplayerCore 初始化失败", 30, AndroidTheme.TextDanger);
                UIControls.CreateContentText(container, _initErrorSummary, 22, AndroidTheme.TextDanger);
                UIControls.CreateButton(container, "复制完整错误日志", OnCopyInitErrorClicked);
                return;
            }

            UIControls.CreateContentText(container, "状态：联机模块未启用，请先点击上方开关开启。", 28, secondary);
            return;
        }

        string summary = _getStatusSummary();
        UIControls.CreateContentText(container, "状态：" + summary, 30);
        UIControls.CreateButton(container, "打开联机面板", () => _openPanel());
        UIControls.CreateContentText(
            container,
            "提示：可在 MGC 设置 → 快捷键 中绑定「联机面板」，游戏内一键唤出。",
            24,
            secondary);
    }

    private void OnCopyInitErrorClicked()
    {
        if (string.IsNullOrEmpty(_initErrorFull))
            return;

        GUIUtility.systemCopyBuffer = _initErrorFull;
        ToastStack.Show("已复制完整错误日志到剪贴板");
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
