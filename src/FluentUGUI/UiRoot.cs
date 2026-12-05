using System;
using System.Collections.Generic;
using FluentUGUI.Core;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FluentUGUI;

/// <summary>
/// <see cref="UiRoot"/> 创建选项。
/// </summary>
public sealed class UiRootOptions
{
    public string Name { get; set; } = "FluentUGUI_Canvas";
    public int SortingOrder { get; set; } = 30000;
    public Vector2 ReferenceResolution { get; set; } = new(1920f, 1080f);
    public float MatchWidthOrHeight { get; set; } = 0.5f;
    public ISignal<UiTheme> Theme { get; set; }
    public Font Font { get; set; }
    public bool DontDestroyOnLoad { get; set; } = true;
    public bool EnsureEventSystem { get; set; } = true;
    public bool AddGraphicRaycaster { get; set; } = true;
}

/// <summary>
/// 独立 Canvas 宿主：负责创建 Overlay Canvas、安全补全 EventSystem、托管根 <see cref="UiScope"/> 与焦点查询。
/// </summary>
public sealed class UiRoot : IDisposable
{
    public GameObject CanvasObject { get; }
    public Canvas Canvas { get; }
    public UiContext Context { get; }
    public UiScope Scope { get; }
    public GameObject ContentRoot { get; }

    private bool _disposed;

    private UiRoot(GameObject canvasObject, Canvas canvas, UiContext context, UiScope scope, GameObject contentRoot)
    {
        CanvasObject = canvasObject;
        Canvas = canvas;
        Context = context;
        Scope = scope;
        ContentRoot = contentRoot;
    }

    public bool IsVisible => CanvasObject != null && CanvasObject.activeSelf;

    /// <summary>
    /// 查询当前 UGUI 是否存在正处于输入聚焦状态的 <see cref="InputField"/>，便于宿主屏蔽游戏快捷键。
    /// </summary>
    public static bool IsTextInputFocused
    {
        get
        {
            EventSystem es = EventSystem.current;
            if (es == null)
                return false;

            GameObject selected = es.currentSelectedGameObject;
            if (selected == null)
                return false;

            InputField input = selected.GetComponent<InputField>();
            return input != null && input.isFocused;
        }
    }

    public static UiRoot Create(UiNode content, UiRootOptions options = null)
    {
        if (content == null)
            throw new ArgumentNullException(nameof(content));

        options ??= new UiRootOptions();

        if (options.EnsureEventSystem)
            EnsureEventSystemExists();

        var canvasGo = new GameObject(options.Name);
        if (options.DontDestroyOnLoad)
            UnityEngine.Object.DontDestroyOnLoad(canvasGo);

        Canvas canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = options.SortingOrder;
        canvas.pixelPerfect = true;

        CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = options.ReferenceResolution;
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = options.MatchWidthOrHeight;

        if (options.AddGraphicRaycaster)
            canvasGo.AddComponent<GraphicRaycaster>();

        var scope = new UiScope();
        UiScope.AttachTo(canvasGo, scope);

        ISignal<UiTheme> themeSignal = options.Theme ?? Signal.Of(UiTheme.DarkFrosted);
        Font font = options.Font != null ? options.Font : UiFontProvider.DefaultFont;
        var context = new UiContext(themeSignal, font, scope, parentAxis: null);

        GameObject mountedContent = content.Mount(canvasGo.transform, context);
        if (!content.ExplicitAnchor.HasValue && !content.AnchorFillEnabled)
            RectTransformHelper.Stretch(mountedContent);

        return new UiRoot(canvasGo, canvas, context, scope, mountedContent);
    }

    public void SetVisible(bool visible)
    {
        if (CanvasObject == null)
            return;

        if (visible)
            EnsureEventSystemExists();

        if (CanvasObject.activeSelf != visible)
            CanvasObject.SetActive(visible);
    }

    private static readonly List<Action> OpenPopups = new();
    private static EventSystem _fallbackEventSystem;

    /// <summary>是否存在已展开的弹出层（如下拉菜单）。</summary>
    public static bool HasOpenPopup => OpenPopups.Count > 0;

    /// <summary>关闭最顶层的弹出层，便于宿主在 Esc 键处理中优先收起下拉菜单而非整张面板。</summary>
    public static bool TryCloseActivePopup()
    {
        if (OpenPopups.Count == 0)
            return false;

        Action close = OpenPopups[OpenPopups.Count - 1];
        OpenPopups.RemoveAt(OpenPopups.Count - 1);
        close?.Invoke();
        return true;
    }

    internal static void RegisterOpenPopup(Action closeAction)
    {
        if (closeAction == null)
            return;

        OpenPopups.Remove(closeAction);
        OpenPopups.Add(closeAction);
    }

    internal static void UnregisterOpenPopup(Action closeAction)
    {
        if (closeAction != null)
            OpenPopups.Remove(closeAction);
    }

    /// <summary>
    /// 确保存在且仅存在一个活跃的 <see cref="EventSystem"/>：
    /// 场景已有游戏自身的 EventSystem 时静默让位，避免“2 event systems”警告；没有时启用兜底实例。
    /// </summary>
    public static void EnsureEventSystemExists()
    {
        EventSystem[] all = UnityEngine.Object.FindObjectsOfType<EventSystem>();
        EventSystem externalActive = null;

        for (int i = 0; i < all.Length; i++)
        {
            EventSystem es = all[i];
            if (es == null || es == _fallbackEventSystem)
                continue;

            if (es.isActiveAndEnabled)
            {
                externalActive = es;
                break;
            }
        }

        if (externalActive != null)
        {
            if (_fallbackEventSystem != null && _fallbackEventSystem.gameObject.activeSelf)
                _fallbackEventSystem.gameObject.SetActive(false);
            return;
        }

        if (_fallbackEventSystem != null)
        {
            if (!_fallbackEventSystem.gameObject.activeSelf)
                _fallbackEventSystem.gameObject.SetActive(true);
            if (!_fallbackEventSystem.enabled)
                _fallbackEventSystem.enabled = true;
            return;
        }

        var esGo = new GameObject("FluentUGUI_EventSystem");
        UnityEngine.Object.DontDestroyOnLoad(esGo);
        _fallbackEventSystem = esGo.AddComponent<EventSystem>();
        esGo.AddComponent<StandaloneInputModule>();
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        Scope.Dispose();
        if (CanvasObject != null)
            UnityEngine.Object.Destroy(CanvasObject);
    }
}
