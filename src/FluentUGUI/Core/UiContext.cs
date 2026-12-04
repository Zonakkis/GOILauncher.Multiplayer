using System;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using UnityEngine;

namespace FluentUGUI.Core;

/// <summary>
/// 挂载阶段自顶向下传递的构建上下文（主题信号、默认字体、当前作用域、父容器主轴方向）。
/// </summary>
public sealed class UiContext
{
    public ISignal<UiTheme> Theme { get; }
    public Font Font { get; }
    public UiScope Scope { get; }
    public LayoutAxis? ParentAxis { get; }

    public UiContext(ISignal<UiTheme> theme, Font font, UiScope scope, LayoutAxis? parentAxis = null)
    {
        Theme = theme ?? throw new ArgumentNullException(nameof(theme));
        Font = font;
        Scope = scope ?? throw new ArgumentNullException(nameof(scope));
        ParentAxis = parentAxis;
    }

    public UiContext WithScope(UiScope scope) => new(Theme, Font, scope, ParentAxis);

    public UiContext WithParentAxis(LayoutAxis? axis) => new(Theme, Font, Scope, axis);

    public UiContext WithTheme(ISignal<UiTheme> theme) => new(theme, Font, Scope, ParentAxis);

    public UiContext WithFont(Font font) => new(Theme, font, Scope, ParentAxis);
}
