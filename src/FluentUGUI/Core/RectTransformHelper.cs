using FluentUGUI.Theme;
using UnityEngine;
using UnityEngine.UI;

namespace FluentUGUI.Core;

internal static class RectTransformHelper
{
    public static GameObject CreateNode(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go;
    }

    public static void Stretch(RectTransform rt, Insets insets)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = new Vector2(insets.Left, insets.Bottom);
        rt.offsetMax = new Vector2(-insets.Right, -insets.Top);
    }

    public static void Stretch(GameObject go)
    {
        Stretch(go.GetComponent<RectTransform>(), Insets.Zero);
    }

    public static TextAnchor ResolveChildAlignment(LayoutAxis axis, MainAxisAlign main, CrossAxisAlign cross)
    {
        int horizontal;
        int vertical;

        if (axis == LayoutAxis.Vertical)
        {
            vertical = main switch
            {
                MainAxisAlign.Center => 1,
                MainAxisAlign.End => 2,
                _ => 0
            };

            horizontal = cross switch
            {
                CrossAxisAlign.Center => 1,
                CrossAxisAlign.End => 2,
                _ => 0
            };
        }
        else
        {
            horizontal = main switch
            {
                MainAxisAlign.Center => 1,
                MainAxisAlign.End => 2,
                _ => 0
            };

            vertical = cross switch
            {
                CrossAxisAlign.Center => 1,
                CrossAxisAlign.End => 2,
                _ => 0
            };
        }

        return (vertical * 3 + horizontal) switch
        {
            0 => TextAnchor.UpperLeft,
            1 => TextAnchor.UpperCenter,
            2 => TextAnchor.UpperRight,
            3 => TextAnchor.MiddleLeft,
            4 => TextAnchor.MiddleCenter,
            5 => TextAnchor.MiddleRight,
            6 => TextAnchor.LowerLeft,
            7 => TextAnchor.LowerCenter,
            _ => TextAnchor.LowerRight
        };
    }

    public static Vector2 AnchorToNormalized(TextAnchor anchor) => anchor switch
    {
        TextAnchor.UpperLeft => new Vector2(0f, 1f),
        TextAnchor.UpperCenter => new Vector2(0.5f, 1f),
        TextAnchor.UpperRight => new Vector2(1f, 1f),
        TextAnchor.MiddleLeft => new Vector2(0f, 0.5f),
        TextAnchor.MiddleCenter => new Vector2(0.5f, 0.5f),
        TextAnchor.MiddleRight => new Vector2(1f, 0.5f),
        TextAnchor.LowerLeft => new Vector2(0f, 0f),
        TextAnchor.LowerCenter => new Vector2(0.5f, 0f),
        _ => new Vector2(1f, 0f)
    };

    public static void RebuildLayoutUpwards(Transform start)
    {
        if (start == null)
            return;

        Transform current = start;
        for (int depth = 0; depth < 4 && current != null; depth++)
        {
            if (current is RectTransform rt)
                LayoutRebuilder.MarkLayoutForRebuild(rt);

            current = current.parent;
        }
    }
}
