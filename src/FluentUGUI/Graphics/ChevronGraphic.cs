using UnityEngine;
using UnityEngine.UI;

namespace FluentUGUI.Graphics;

/// <summary>
/// 零贴图依赖的程序化折叠箭头（Chevron）图元，支持平滑翻转（收起向下 / 展开向上），
/// 避免各平台字体对 Unicode 三角符号渲染偏位或缺失的问题。
/// </summary>
[RequireComponent(typeof(CanvasRenderer))]
public sealed class ChevronGraphic : MaskableGraphic
{
    private float _thickness = 1.8f;
    private bool _flipped;

    public float Thickness
    {
        get => _thickness;
        set
        {
            float clamped = value < 0.5f ? 0.5f : value;
            if (Mathf.Approximately(_thickness, clamped)) return;
            _thickness = clamped;
            SetVerticesDirty();
        }
    }

    public bool Flipped
    {
        get => _flipped;
        set
        {
            if (_flipped == value) return;
            _flipped = value;
            SetVerticesDirty();
        }
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();

        Rect rect = GetPixelAdjustedRect();
        if (rect.width <= 1f || rect.height <= 1f)
            return;

        Vector2 center = rect.center;
        float halfW = rect.width * 0.34f;
        float halfH = rect.height * 0.19f;
        float sign = _flipped ? -1f : 1f;

        // 默认向下 V：左高 -> 中低 -> 右高；Flipped 时上下镜像为向上 ^
        Vector2 left = center + new Vector2(-halfW, halfH * sign);
        Vector2 apex = center + new Vector2(0f, -halfH * sign);
        Vector2 right = center + new Vector2(halfW, halfH * sign);

        Vector2 d1 = (apex - left).normalized;
        Vector2 d2 = (right - apex).normalized;

        // 指向 V 内侧（向上，Flipped 时向下）的单位法线
        Vector2 n1 = new Vector2(-d1.y, d1.x) * sign;
        Vector2 n2 = new Vector2(-d2.y, d2.x) * sign;

        float halfT = _thickness * 0.5f;
        float cosTheta = Mathf.Max(0.35f, Mathf.Abs(d1.x));
        Vector2 apexOffset = new(0f, (halfT / cosTheta) * sign);

        Color32 col = color;

        int lIn = AddVert(vh, left + n1 * halfT, col);
        int lOut = AddVert(vh, left - n1 * halfT, col);
        int aIn = AddVert(vh, apex + apexOffset, col);
        int aOut = AddVert(vh, apex - apexOffset, col);
        int rIn = AddVert(vh, right + n2 * halfT, col);
        int rOut = AddVert(vh, right - n2 * halfT, col);

        vh.AddTriangle(lIn, lOut, aOut);
        vh.AddTriangle(lIn, aOut, aIn);
        vh.AddTriangle(aIn, aOut, rOut);
        vh.AddTriangle(aIn, rOut, rIn);
    }

    private static int AddVert(VertexHelper vh, Vector2 pos, Color32 col)
    {
        int idx = vh.currentVertCount;
        UIVertex v = UIVertex.simpleVert;
        v.position = pos;
        v.color = col;
        v.uv0 = Vector2.zero;
        vh.AddVert(v);
        return idx;
    }
}
