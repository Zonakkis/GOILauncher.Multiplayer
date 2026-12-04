using System;
using System.Collections.Generic;
using FluentUGUI.Core;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using UnityEngine;
using UnityEngine.UI;

namespace FluentUGUI.Widgets;

/// <summary>
/// 条件渲染节点。
/// <c>keepAlive = true</c> 时一次性挂载并通过 <c>SetActive</c> 切换（保状态、零重建开销）；
/// <c>keepAlive = false</c> 时按需挂载与销毁子作用域。
/// </summary>
public sealed class ShowNode : UiNode
{
    private readonly ISignal<bool> _condition;
    private readonly Func<UiNode> _builder;
    private readonly bool _keepAlive;

    public ShowNode(ISignal<bool> condition, Func<UiNode> builder, bool keepAlive = true)
    {
        _condition = condition ?? throw new ArgumentNullException(nameof(condition));
        _builder = builder ?? throw new ArgumentNullException(nameof(builder));
        _keepAlive = keepAlive;
    }

    protected override string DefaultName => "Show";

    protected override GameObject CreateGameObject(Transform parent, UiContext context)
    {
        if (_keepAlive)
        {
            UiNode child = _builder();
            GameObject childGo = child.Mount(parent, context);
            _condition.Bind(context.Scope, visible =>
            {
                if (childGo == null)
                    return;

                if (childGo.activeSelf != visible)
                {
                    childGo.SetActive(visible);
                    RectTransformHelper.RebuildLayoutUpwards(childGo.transform.parent);
                }
            });
            return childGo;
        }

        GameObject host = RectTransformHelper.CreateNode(ResolveName(), parent);
        VerticalLayoutGroup layout = host.AddComponent<VerticalLayoutGroup>();
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = true;

        MountedNode mounted = null;
        _condition.Bind(context.Scope, visible =>
        {
            if (host == null)
                return;

            if (visible)
            {
                if (mounted == null)
                {
                    UiNode child = _builder();
                    if (child != null)
                        mounted = child.MountManaged(host.transform, context.WithParentAxis(LayoutAxis.Vertical));
                }
                host.SetActive(true);
            }
            else
            {
                mounted?.Dispose();
                mounted = null;
                host.SetActive(false);
            }

            RectTransformHelper.RebuildLayoutUpwards(host.transform);
        });

        context.Scope.OnDispose(() =>
        {
            mounted?.Dispose();
            mounted = null;
        });

        return host;
    }
}

/// <summary>
/// 基于 <see cref="ReactiveList{T}"/> 的动态列表容器，增量响应增删改并为每一行管理独立 <see cref="UiScope"/>。
/// </summary>
public sealed class ForEachNode<T> : UiNode
{
    private readonly ReactiveList<T> _source;
    private readonly Func<T, int, UiNode> _itemBuilder;
    private readonly LayoutAxis _axis;
    private float _spacing;
    private Insets _padding;
    private CrossAxisAlign _crossAlign = CrossAxisAlign.Stretch;

    public ForEachNode(
        ReactiveList<T> source,
        Func<T, int, UiNode> itemBuilder,
        LayoutAxis axis = LayoutAxis.Vertical,
        float spacing = 0f,
        Insets? padding = null)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _itemBuilder = itemBuilder ?? throw new ArgumentNullException(nameof(itemBuilder));
        _axis = axis;
        _spacing = spacing;
        _padding = padding ?? Insets.Zero;
    }

    protected override string DefaultName => "ForEach";

    public ForEachNode<T> Spacing(float spacing)
    {
        _spacing = spacing;
        return this;
    }

    public ForEachNode<T> Padding(Insets padding)
    {
        _padding = padding;
        return this;
    }

    public ForEachNode<T> CrossAlign(CrossAxisAlign align)
    {
        _crossAlign = align;
        return this;
    }

    protected override GameObject CreateGameObject(Transform parent, UiContext context)
    {
        GameObject host = RectTransformHelper.CreateNode(ResolveName(), parent);

        HorizontalOrVerticalLayoutGroup layout = _axis == LayoutAxis.Vertical
            ? host.AddComponent<VerticalLayoutGroup>()
            : host.AddComponent<HorizontalLayoutGroup>();

        layout.spacing = _spacing;
        layout.padding = _padding.ToRectOffset();
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childAlignment = RectTransformHelper.ResolveChildAlignment(_axis, MainAxisAlign.Start, _crossAlign);

        if (_axis == LayoutAxis.Vertical)
        {
            layout.childForceExpandWidth = _crossAlign == CrossAxisAlign.Stretch;
            layout.childForceExpandHeight = false;
        }
        else
        {
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = _crossAlign == CrossAxisAlign.Stretch;
        }

        UiContext itemContext = context.WithParentAxis(_axis);
        var mountedItems = new List<MountedNode>();

        MountedNode MountItem(T item, int index)
        {
            UiNode node = _itemBuilder(item, index);
            return node?.MountManaged(host.transform, itemContext);
        }

        void ClearAll()
        {
            for (int i = mountedItems.Count - 1; i >= 0; i--)
                mountedItems[i]?.Dispose();
            mountedItems.Clear();
        }

        void RebuildAll()
        {
            ClearAll();
            for (int i = 0; i < _source.Count; i++)
                mountedItems.Add(MountItem(_source[i], i));
            RectTransformHelper.RebuildLayoutUpwards(host.transform);
        }

        RebuildAll();

        context.Scope.Add(_source.Subscribe(change =>
        {
            if (host == null)
                return;

            switch (change.Kind)
            {
                case ListChangeKind.Add:
                    mountedItems.Add(MountItem(change.Item, change.Index));
                    break;

                case ListChangeKind.Insert:
                    MountedNode inserted = MountItem(change.Item, change.Index);
                    if (inserted?.GameObject != null)
                        inserted.GameObject.transform.SetSiblingIndex(change.Index);
                    mountedItems.Insert(change.Index, inserted);
                    break;

                case ListChangeKind.Remove:
                    if (change.Index >= 0 && change.Index < mountedItems.Count)
                    {
                        mountedItems[change.Index]?.Dispose();
                        mountedItems.RemoveAt(change.Index);
                    }
                    break;

                case ListChangeKind.Replace:
                    if (change.Index >= 0 && change.Index < mountedItems.Count)
                    {
                        mountedItems[change.Index]?.Dispose();
                        MountedNode replacement = MountItem(change.Item, change.Index);
                        if (replacement?.GameObject != null)
                            replacement.GameObject.transform.SetSiblingIndex(change.Index);
                        mountedItems[change.Index] = replacement;
                    }
                    break;

                case ListChangeKind.Reset:
                    RebuildAll();
                    return;
            }

            RectTransformHelper.RebuildLayoutUpwards(host.transform);
        }));

        context.Scope.OnDispose(ClearAll);

        return host;
    }
}
