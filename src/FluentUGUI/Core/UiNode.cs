using System;
using System.Collections.Generic;
using FluentUGUI.Reactive;
using FluentUGUI.Theme;
using UnityEngine;
using UnityEngine.UI;

namespace FluentUGUI.Core;

/// <summary>
/// 所有声明式 UI 描述节点的基类。节点本身只保存配置，调用 <see cref="Mount"/> 后才生成实际 UGUI 对象。
/// </summary>
public abstract class UiNode
{
    internal string NodeName;

    // LayoutElement 配置
    internal float? PreferredWidth;
    internal float? PreferredHeight;
    internal float? MinWidthValue;
    internal float? MinHeightValue;
    internal float? FlexWeight;
    internal float? ExplicitFlexibleWidth;
    internal float? ExplicitFlexibleHeight;
    internal bool? IgnoreLayoutValue;

    // 锚点配置（用于 Stack 或根节点直接定位）
    internal bool AnchorFillEnabled;
    internal Insets AnchorFillInsets;
    internal AnchorSpec? ExplicitAnchor;

    // 显隐与挂载后逃生舱
    internal Val<bool>? VisibleBinding;
    internal List<Action<GameObject>> MountedCallbacks;

    protected virtual string DefaultName => GetType().Name;

    /// <summary>
    /// 将当前节点及其子树挂载到指定父节点下，并把响应式订阅注册到 <paramref name="context"/> 的作用域中。
    /// </summary>
    public GameObject Mount(Transform parent, UiContext context)
    {
        if (context == null)
            throw new ArgumentNullException(nameof(context));

        GameObject go = CreateGameObject(parent, context);
        ApplyCommonModifiers(go, context);

        if (MountedCallbacks != null)
        {
            for (int i = 0; i < MountedCallbacks.Count; i++)
                MountedCallbacks[i]?.Invoke(go);
        }

        return go;
    }

    /// <summary>
    /// 使用独立子作用域挂载节点，返回可单独销毁的 <see cref="MountedNode"/>。
    /// </summary>
    public MountedNode MountManaged(Transform parent, UiContext context)
    {
        UiScope childScope = context.Scope.CreateChild();
        GameObject go = Mount(parent, context.WithScope(childScope));
        UiScope.AttachTo(go, childScope);
        return new MountedNode(go, childScope);
    }

    protected abstract GameObject CreateGameObject(Transform parent, UiContext context);

    protected string ResolveName() => string.IsNullOrEmpty(NodeName) ? DefaultName : NodeName;

    protected virtual void ApplyCommonModifiers(GameObject go, UiContext context)
    {
        RectTransform rt = go.GetComponent<RectTransform>();

        if (ExplicitAnchor.HasValue)
        {
            ApplyAnchorSpec(rt, ExplicitAnchor.Value);
        }
        else if (AnchorFillEnabled)
        {
            RectTransformHelper.Stretch(rt, AnchorFillInsets);
        }

        // 若未在 LayoutGroup 内（如 Stack 子项），固定宽高直接写到 sizeDelta 以便独立生效。
        if (context.ParentAxis == null && !AnchorFillEnabled && (!ExplicitAnchor.HasValue || ExplicitAnchor.Value.UsesSizeDelta))
        {
            Vector2 size = rt.sizeDelta;
            if (PreferredWidth.HasValue) size.x = PreferredWidth.Value;
            if (PreferredHeight.HasValue) size.y = PreferredHeight.Value;
            rt.sizeDelta = size;
        }

        bool needsLayoutElement =
            PreferredWidth.HasValue ||
            PreferredHeight.HasValue ||
            MinWidthValue.HasValue ||
            MinHeightValue.HasValue ||
            FlexWeight.HasValue ||
            ExplicitFlexibleWidth.HasValue ||
            ExplicitFlexibleHeight.HasValue ||
            IgnoreLayoutValue.HasValue;

        if (needsLayoutElement)
        {
            LayoutElement le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();

            if (IgnoreLayoutValue.HasValue)
                le.ignoreLayout = IgnoreLayoutValue.Value;

            bool flexOnWidth = FlexWeight.HasValue && context.ParentAxis != LayoutAxis.Vertical;
            bool flexOnHeight = FlexWeight.HasValue && context.ParentAxis != LayoutAxis.Horizontal;

            if (PreferredWidth.HasValue)
            {
                le.preferredWidth = PreferredWidth.Value;
                if (!MinWidthValue.HasValue && !flexOnWidth)
                    le.minWidth = PreferredWidth.Value;
                if (!ExplicitFlexibleWidth.HasValue && !flexOnWidth)
                    le.flexibleWidth = 0f;
            }

            if (PreferredHeight.HasValue)
            {
                le.preferredHeight = PreferredHeight.Value;
                if (!MinHeightValue.HasValue && !flexOnHeight)
                    le.minHeight = PreferredHeight.Value;
                if (!ExplicitFlexibleHeight.HasValue && !flexOnHeight)
                    le.flexibleHeight = 0f;
            }

            if (MinWidthValue.HasValue)
                le.minWidth = MinWidthValue.Value;

            if (MinHeightValue.HasValue)
                le.minHeight = MinHeightValue.Value;

            if (FlexWeight.HasValue)
            {
                float weight = FlexWeight.Value;
                if (context.ParentAxis == LayoutAxis.Horizontal)
                {
                    le.flexibleWidth = weight;
                    if (!MinWidthValue.HasValue && !PreferredWidth.HasValue)
                        le.minWidth = 0f;
                }
                else if (context.ParentAxis == LayoutAxis.Vertical)
                {
                    le.flexibleHeight = weight;
                    if (!MinHeightValue.HasValue && !PreferredHeight.HasValue)
                        le.minHeight = 0f;
                }
                else
                {
                    le.flexibleWidth = weight;
                    le.flexibleHeight = weight;
                }
            }

            if (ExplicitFlexibleWidth.HasValue)
                le.flexibleWidth = ExplicitFlexibleWidth.Value;

            if (ExplicitFlexibleHeight.HasValue)
                le.flexibleHeight = ExplicitFlexibleHeight.Value;
        }

        if (VisibleBinding.HasValue)
        {
            VisibleBinding.Value.Bind(context.Scope, visible =>
            {
                if (go != null && go.activeSelf != visible)
                    go.SetActive(visible);
            });
        }
    }

    private static void ApplyAnchorSpec(RectTransform rt, AnchorSpec spec)
    {
        rt.anchorMin = spec.AnchorMin;
        rt.anchorMax = spec.AnchorMax;
        rt.pivot = spec.Pivot;

        if (spec.UsesSizeDelta)
        {
            rt.anchoredPosition = spec.AnchoredPosition;
            if (spec.SizeDelta.HasValue)
                rt.sizeDelta = spec.SizeDelta.Value;
        }
        else
        {
            rt.offsetMin = spec.OffsetMin;
            rt.offsetMax = spec.OffsetMax;
        }
    }

    internal readonly struct AnchorSpec
    {
        public readonly Vector2 AnchorMin;
        public readonly Vector2 AnchorMax;
        public readonly Vector2 Pivot;
        public readonly Vector2 OffsetMin;
        public readonly Vector2 OffsetMax;
        public readonly Vector2 AnchoredPosition;
        public readonly Vector2? SizeDelta;
        public readonly bool UsesSizeDelta;

        public AnchorSpec(Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 offsetMin, Vector2 offsetMax)
        {
            AnchorMin = anchorMin;
            AnchorMax = anchorMax;
            Pivot = pivot;
            OffsetMin = offsetMin;
            OffsetMax = offsetMax;
            AnchoredPosition = Vector2.zero;
            SizeDelta = null;
            UsesSizeDelta = false;
        }

        public AnchorSpec(Vector2 anchor, Vector2 pivot, Vector2 anchoredPosition, Vector2? sizeDelta)
        {
            AnchorMin = anchor;
            AnchorMax = anchor;
            Pivot = pivot;
            OffsetMin = Vector2.zero;
            OffsetMax = Vector2.zero;
            AnchoredPosition = anchoredPosition;
            SizeDelta = sizeDelta;
            UsesSizeDelta = true;
        }
    }
}
