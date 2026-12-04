using System.Collections.Generic;
using FluentUGUI.Theme;
using UnityEngine;
using UnityEngine.UI;

namespace FluentUGUI.Graphics;

/// <summary>
/// 零贴图依赖的程序化圆角矩形图元：支持四角独立圆角、边缘抗锯齿羽化（Feather）与可选内描边。
/// 将填充色写入顶点颜色，从而可与 UGUI <see cref="Selectable"/> 的 ColorTint 过渡无缝叠加而无需每帧重建网格。
/// </summary>
[RequireComponent(typeof(CanvasRenderer))]
public sealed class RoundedRectGraphic : MaskableGraphic
{
    private CornerRadius _radius = CornerRadius.All(8f);
    private Color _fillColor = Color.white;
    private float _strokeWidth;
    private Color _strokeColor = Color.clear;
    private float _feather = 1.2f;
    private int _segments = 10;

    private readonly List<PerimeterSample> _samples = new(64);

    public CornerRadius Radius
    {
        get => _radius;
        set
        {
            if (_radius == value) return;
            _radius = value;
            SetVerticesDirty();
        }
    }

    public Color FillColor
    {
        get => _fillColor;
        set
        {
            if (_fillColor == value) return;
            _fillColor = value;
            SetVerticesDirty();
        }
    }

    public float StrokeWidth
    {
        get => _strokeWidth;
        set
        {
            float clamped = value < 0f ? 0f : value;
            if (Mathf.Approximately(_strokeWidth, clamped)) return;
            _strokeWidth = clamped;
            SetVerticesDirty();
        }
    }

    public Color StrokeColor
    {
        get => _strokeColor;
        set
        {
            if (_strokeColor == value) return;
            _strokeColor = value;
            SetVerticesDirty();
        }
    }

    public float Feather
    {
        get => _feather;
        set
        {
            float clamped = value < 0f ? 0f : value;
            if (Mathf.Approximately(_feather, clamped)) return;
            _feather = clamped;
            SetVerticesDirty();
        }
    }

    public int Segments
    {
        get => _segments;
        set
        {
            int clamped = Mathf.Clamp(value, 2, 32);
            if (_segments == clamped) return;
            _segments = clamped;
            SetVerticesDirty();
        }
    }

    public void SetFill(Color fillColor)
    {
        FillColor = fillColor;
    }

    public void SetStroke(float width, Color strokeColor)
    {
        float clamped = width < 0f ? 0f : width;
        if (Mathf.Approximately(_strokeWidth, clamped) && _strokeColor == strokeColor)
            return;

        _strokeWidth = clamped;
        _strokeColor = strokeColor;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();

        Rect rect = GetPixelAdjustedRect();
        if (rect.width <= 0.01f || rect.height <= 0.01f)
            return;

        float minDim = Mathf.Min(rect.width, rect.height);
        float maxRadius = minDim * 0.5f;

        // 按 CSS border-radius 规则按比例钳制四角半径，避免相邻圆角重叠自交。
        float rTL = Mathf.Min(_radius.TopLeft, maxRadius);
        float rTR = Mathf.Min(_radius.TopRight, maxRadius);
        float rBR = Mathf.Min(_radius.BottomRight, maxRadius);
        float rBL = Mathf.Min(_radius.BottomLeft, maxRadius);

        float scale = 1f;
        if (rTL + rTR > rect.width) scale = Mathf.Min(scale, rect.width / (rTL + rTR));
        if (rBL + rBR > rect.width) scale = Mathf.Min(scale, rect.width / (rBL + rBR));
        if (rTL + rBL > rect.height) scale = Mathf.Min(scale, rect.height / (rTL + rBL));
        if (rTR + rBR > rect.height) scale = Mathf.Min(scale, rect.height / (rTR + rBR));

        rTL *= scale;
        rTR *= scale;
        rBR *= scale;
        rBL *= scale;

        _samples.Clear();
        BuildPerimeterSamples(rect, rTR, rTL, rBL, rBR, _segments, _samples);
        int count = _samples.Count;
        if (count < 3)
            return;

        float aa = Mathf.Min(_feather, minDim * 0.25f);
        bool hasStroke = _strokeWidth > 0.01f && _strokeColor.a > 0.001f;
        float stroke = hasStroke ? Mathf.Min(_strokeWidth, minDim * 0.5f) : 0f;

        Color32 baseColor = color;
        Color32 fill = MultiplyColor(baseColor, _fillColor);
        Color32 fillTransparent = new(fill.r, fill.g, fill.b, 0);

        Vector2 center = rect.center;

        if (!hasStroke)
        {
            if (fill.a == 0)
                return;

            // 中心点 + 内圈（完整填充）+ 外羽化圈（alpha=0）
            int centerIndex = AddVertex(vh, center, fill);
            int innerStart = centerIndex + 1;
            int outerStart = innerStart + count;

            for (int i = 0; i < count; i++)
            {
                Vector2 innerPos = InsetPoint(_samples[i], aa * 0.5f);
                AddVertex(vh, innerPos, fill);
            }

            if (aa > 0.01f)
            {
                for (int i = 0; i < count; i++)
                {
                    Vector2 outerPos = OutsetPoint(_samples[i], aa * 0.5f);
                    AddVertex(vh, outerPos, fillTransparent);
                }
            }

            for (int i = 0; i < count; i++)
            {
                int next = (i + 1) % count;
                vh.AddTriangle(centerIndex, innerStart + i, innerStart + next);

                if (aa > 0.01f)
                {
                    int a0 = innerStart + i;
                    int a1 = innerStart + next;
                    int b0 = outerStart + i;
                    int b1 = outerStart + next;
                    vh.AddTriangle(a0, b0, b1);
                    vh.AddTriangle(a0, b1, a1);
                }
            }
        }
        else
        {
            Color32 rawStroke = MultiplyColor(baseColor, _strokeColor);
            // 半透明描边（如暗色磨砂卡片的 9% 白色高光边）叠加在填充底色之上，避免边缘透底。
            Color32 strokeCol = CompositeOver(fill, rawStroke);
            Color32 strokeTransparent = new(strokeCol.r, strokeCol.g, strokeCol.b, 0);

            float fillInset = stroke;
            float outerInset = Mathf.Min(aa * 0.5f, stroke * 0.5f);

            // 1. 内部填充区
            if (fill.a > 0 && fillInset < minDim * 0.5f - 0.01f)
            {
                int centerIndex = AddVertex(vh, center, fill);
                int fillRingStart = centerIndex + 1;

                for (int i = 0; i < count; i++)
                    AddVertex(vh, InsetPoint(_samples[i], fillInset), fill);

                for (int i = 0; i < count; i++)
                {
                    int next = (i + 1) % count;
                    vh.AddTriangle(centerIndex, fillRingStart + i, fillRingStart + next);
                }
            }

            // 2. 内描边带 [strokeInner .. strokeOuter] + 外抗锯齿羽化带
            int innerRingStart = vh.currentVertCount;
            for (int i = 0; i < count; i++)
                AddVertex(vh, InsetPoint(_samples[i], fillInset), strokeCol);

            int outerSolidStart = vh.currentVertCount;
            for (int i = 0; i < count; i++)
                AddVertex(vh, InsetPoint(_samples[i], outerInset), strokeCol);

            int outerFeatherStart = vh.currentVertCount;
            if (aa > 0.01f)
            {
                for (int i = 0; i < count; i++)
                    AddVertex(vh, OutsetPoint(_samples[i], aa * 0.5f), strokeTransparent);
            }

            for (int i = 0; i < count; i++)
            {
                int next = (i + 1) % count;
                AddQuadRing(vh, innerRingStart, outerSolidStart, i, next);
                if (aa > 0.01f)
                    AddQuadRing(vh, outerSolidStart, outerFeatherStart, i, next);
            }
        }
    }

    private static void BuildPerimeterSamples(
        Rect rect,
        float rTR,
        float rTL,
        float rBL,
        float rBR,
        int segments,
        List<PerimeterSample> output)
    {
        // 逆时针采样四个圆角：右上 -> 左上 -> 左下 -> 右下
        AppendCorner(output, new Vector2(rect.xMax - rTR, rect.yMax - rTR), rTR, 0f, Mathf.PI * 0.5f, 1f, 1f, segments);
        AppendCorner(output, new Vector2(rect.xMin + rTL, rect.yMax - rTL), rTL, Mathf.PI * 0.5f, Mathf.PI, -1f, 1f, segments);
        AppendCorner(output, new Vector2(rect.xMin + rBL, rect.yMin + rBL), rBL, Mathf.PI, Mathf.PI * 1.5f, -1f, -1f, segments);
        AppendCorner(output, new Vector2(rect.xMax - rBR, rect.yMin + rBR), rBR, Mathf.PI * 1.5f, Mathf.PI * 2f, 1f, -1f, segments);
    }

    private static void AppendCorner(
        List<PerimeterSample> output,
        Vector2 cornerCenter,
        float radius,
        float startAngle,
        float endAngle,
        float miterX,
        float miterY,
        int segments)
    {
        if (radius <= 0.01f)
        {
            output.Add(new PerimeterSample(cornerCenter, new Vector2(miterX, miterY), 0f, isSharpCorner: true));
            return;
        }

        for (int i = 0; i <= segments; i++)
        {
            float t = (float)i / segments;
            float angle = Mathf.Lerp(startAngle, endAngle, t);
            float cos = Mathf.Cos(angle);
            float sin = Mathf.Sin(angle);
            Vector2 normal = new(cos, sin);
            Vector2 pos = cornerCenter + normal * radius;
            output.Add(new PerimeterSample(pos, normal, radius, isSharpCorner: false));
        }
    }

    private static Vector2 InsetPoint(PerimeterSample sample, float inset)
    {
        if (inset <= 0f)
            return sample.Position;

        if (sample.IsSharpCorner)
            return sample.Position - sample.Normal * inset;

        float effective = Mathf.Min(inset, sample.Radius);
        return sample.Position - sample.Normal * effective;
    }

    private static Vector2 OutsetPoint(PerimeterSample sample, float outset)
    {
        if (outset <= 0f)
            return sample.Position;

        return sample.Position + sample.Normal * outset;
    }

    private static int AddVertex(VertexHelper vh, Vector2 position, Color32 color32)
    {
        int index = vh.currentVertCount;
        UIVertex v = UIVertex.simpleVert;
        v.position = position;
        v.color = color32;
        v.uv0 = Vector2.zero;
        vh.AddVert(v);
        return index;
    }

    private static void AddQuadRing(VertexHelper vh, int ringA, int ringB, int i, int next)
    {
        int a0 = ringA + i;
        int a1 = ringA + next;
        int b0 = ringB + i;
        int b1 = ringB + next;
        vh.AddTriangle(a0, b0, b1);
        vh.AddTriangle(a0, b1, a1);
    }

    private static Color32 MultiplyColor(Color32 a, Color b)
    {
        Color c = new(
            (a.r / 255f) * b.r,
            (a.g / 255f) * b.g,
            (a.b / 255f) * b.b,
            (a.a / 255f) * b.a);
        return c;
    }

    internal static Color32 CompositeOver(Color32 dst, Color32 src)
    {
        float sa = src.a / 255f;
        float da = dst.a / 255f;
        float outA = sa + da * (1f - sa);
        if (outA <= 0.0001f)
            return default;

        float r = ((src.r / 255f) * sa + (dst.r / 255f) * da * (1f - sa)) / outA;
        float g = ((src.g / 255f) * sa + (dst.g / 255f) * da * (1f - sa)) / outA;
        float b = ((src.b / 255f) * sa + (dst.b / 255f) * da * (1f - sa)) / outA;
        return new Color32
        {
            r = ToByte(r),
            g = ToByte(g),
            b = ToByte(b),
            a = ToByte(outA),
        };
    }

    private static byte ToByte(float channel)
    {
        if (channel <= 0f) return 0;
        if (channel >= 1f) return 255;
        return (byte)System.Math.Round(channel * 255f);
    }

    private readonly struct PerimeterSample
    {
        public readonly Vector2 Position;
        public readonly Vector2 Normal;
        public readonly float Radius;
        public readonly bool IsSharpCorner;

        public PerimeterSample(Vector2 position, Vector2 normal, float radius, bool isSharpCorner)
        {
            Position = position;
            Normal = normal;
            Radius = radius;
            IsSharpCorner = isSharpCorner;
        }
    }
}
