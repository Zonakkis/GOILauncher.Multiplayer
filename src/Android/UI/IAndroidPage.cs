using GOILauncher.Multiplayer.Unity;
using UnityEngine;

namespace GOILauncher.Multiplayer.Android.UI;

/// <summary>
/// 联机浮窗右侧页面契约，支持主题热切换。
/// </summary>
internal interface IAndroidPage
{
    string Title { get; }
    GameObject Root { get; }
    void CreateContent(Transform parent);
    void Bind(IMultiplayerClient client);
    void Unbind();
    void SetActive(bool active);
    void Refresh();
    void ApplyTheme(MgcPalette theme);
}
