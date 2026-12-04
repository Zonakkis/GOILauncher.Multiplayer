using System;
using System.Collections.Generic;
using FluentUGUI.Core;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using FluentUGUI.Widgets;

namespace FluentUGUI;

/// <summary>
/// 声明式组件静态工厂入口。推荐配合 <c>using static FluentUGUI.UI;</c> 书写紧凑的树状界面代码。
/// </summary>
public static class UI
{
    public static FlexNode Column(
        float spacing = 0f,
        Insets? padding = null,
        MainAxisAlign mainAlign = MainAxisAlign.Start,
        CrossAxisAlign crossAlign = CrossAxisAlign.Stretch,
        params UiNode[] children) =>
        new(LayoutAxis.Vertical, children, spacing, padding, mainAlign, crossAlign);

    public static FlexNode Row(
        float spacing = 0f,
        Insets? padding = null,
        MainAxisAlign mainAlign = MainAxisAlign.Start,
        CrossAxisAlign crossAlign = CrossAxisAlign.Stretch,
        params UiNode[] children) =>
        new(LayoutAxis.Horizontal, children, spacing, padding, mainAlign, crossAlign);

    public static StackNode Stack(Insets? padding = null, params UiNode[] children) =>
        new(children, padding);

    public static CardNode Card(UiNode child = null, Insets? padding = null) =>
        new(child, padding);

    public static CardNode Panel(UiNode child = null, Insets? padding = null) =>
        new CardNode(child, padding).Radius(0f);

    public static SpacerNode Spacer(float flex = 1f) => new(flex);

    public static GapNode Gap(float size) => new(size);

    public static DividerNode Divider(float thickness = 1f, LayoutAxis? axis = null) =>
        new(thickness, axis);

    public static LabelNode Label(Val<string> text) => new(text);

    public static ButtonNode Button(Val<string> label, Action onClick) => new(label, onClick);

    public static ButtonNode Button(UiNode child, Action onClick) => new(child, onClick);

    public static TextInputNode TextInput(Signal<string> value, Val<string> placeholder = default) =>
        new(value, placeholder);

    public static ToggleNode Toggle(Signal<bool> value, Val<string>? label = null) =>
        new(value, label);

    public static ToggleNode Toggle(Val<bool> value, Action<bool> onChanged, Val<string>? label = null) =>
        new(value, onChanged, label);

    public static DropdownNode<T> Dropdown<T>(
        Signal<T> selected,
        IEnumerable<T> options,
        Func<T, string> labelSelector = null,
        IEqualityComparer<T> comparer = null) =>
        new(selected, options, labelSelector, comparer);

    public static DropdownNode<T> Dropdown<T>(
        Val<T> selected,
        IEnumerable<T> options,
        Action<T> onChanged,
        Func<T, string> labelSelector = null,
        IEqualityComparer<T> comparer = null) =>
        new(selected, options, onChanged, labelSelector, comparer);

    public static DropdownNode<int> Dropdown(Signal<int> selectedIndex, IList<string> labels)
    {
        if (labels == null)
            throw new ArgumentNullException(nameof(labels));

        int[] indices = new int[labels.Count];
        for (int i = 0; i < indices.Length; i++)
            indices[i] = i;

        return new DropdownNode<int>(
            selectedIndex,
            indices,
            i => i >= 0 && i < labels.Count ? labels[i] : string.Empty);
    }

    public static ScrollViewNode ScrollView(
        float spacing = 0f,
        Insets? padding = null,
        LayoutAxis axis = LayoutAxis.Vertical,
        params UiNode[] children) =>
        new(children, spacing, padding, axis);

    public static ShowNode Show(ISignal<bool> condition, Func<UiNode> builder, bool keepAlive = true) =>
        new(condition, builder, keepAlive);

    public static ForEachNode<T> ForEach<T>(
        ReactiveList<T> source,
        Func<T, UiNode> itemBuilder,
        LayoutAxis axis = LayoutAxis.Vertical,
        float spacing = 0f,
        Insets? padding = null)
    {
        if (itemBuilder == null)
            throw new ArgumentNullException(nameof(itemBuilder));

        return new ForEachNode<T>(source, (item, _) => itemBuilder(item), axis, spacing, padding);
    }

    public static ForEachNode<T> ForEach<T>(
        ReactiveList<T> source,
        Func<T, int, UiNode> itemBuilder,
        LayoutAxis axis = LayoutAxis.Vertical,
        float spacing = 0f,
        Insets? padding = null) =>
        new(source, itemBuilder, axis, spacing, padding);
}
