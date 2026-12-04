using System;
using UnityEngine;

namespace FluentUGUI.Theme;

/// <summary>
/// 统一四边边距，彻底规避 Unity / UniverseLib 的非直觉顺序陷阱，顺序固定为 (Left, Top, Right, Bottom)。
/// </summary>
public readonly struct Insets : IEquatable<Insets>
{
    public static readonly Insets Zero = new(0f, 0f, 0f, 0f);

    public float Left { get; }
    public float Top { get; }
    public float Right { get; }
    public float Bottom { get; }

    public Insets(float left, float top, float right, float bottom)
    {
        Left = left;
        Top = top;
        Right = right;
        Bottom = bottom;
    }

    public static Insets All(float value) => new(value, value, value, value);

    public static Insets Symmetric(float horizontal, float vertical) =>
        new(horizontal, vertical, horizontal, vertical);

    public static Insets H(float horizontal) => new(horizontal, 0f, horizontal, 0f);

    public static Insets V(float vertical) => new(0f, vertical, 0f, vertical);

    public static Insets LTRB(float left, float top, float right, float bottom) =>
        new(left, top, right, bottom);

    public RectOffset ToRectOffset() => new(
        Mathf.RoundToInt(Left),
        Mathf.RoundToInt(Right),
        Mathf.RoundToInt(Top),
        Mathf.RoundToInt(Bottom));

    public bool Equals(Insets other) =>
        Left.Equals(other.Left) &&
        Top.Equals(other.Top) &&
        Right.Equals(other.Right) &&
        Bottom.Equals(other.Bottom);

    public override bool Equals(object obj) => obj is Insets other && Equals(other);

    public override int GetHashCode()
    {
        unchecked
        {
            int hash = Left.GetHashCode();
            hash = (hash * 397) ^ Top.GetHashCode();
            hash = (hash * 397) ^ Right.GetHashCode();
            hash = (hash * 397) ^ Bottom.GetHashCode();
            return hash;
        }
    }

    public static bool operator ==(Insets a, Insets b) => a.Equals(b);
    public static bool operator !=(Insets a, Insets b) => !a.Equals(b);
}
