using System;

namespace FluentUGUI.Theme;

/// <summary>
/// 圆角半径定义，支持统一圆角或四角独立配置（顺时针：TopLeft, TopRight, BottomRight, BottomLeft）。
/// </summary>
public readonly struct CornerRadius : IEquatable<CornerRadius>
{
    public static readonly CornerRadius Zero = new(0f, 0f, 0f, 0f);

    public float TopLeft { get; }
    public float TopRight { get; }
    public float BottomRight { get; }
    public float BottomLeft { get; }

    public CornerRadius(float topLeft, float topRight, float bottomRight, float bottomLeft)
    {
        TopLeft = topLeft < 0f ? 0f : topLeft;
        TopRight = topRight < 0f ? 0f : topRight;
        BottomRight = bottomRight < 0f ? 0f : bottomRight;
        BottomLeft = bottomLeft < 0f ? 0f : bottomLeft;
    }

    public static CornerRadius All(float radius) => new(radius, radius, radius, radius);

    public static CornerRadius Top(float radius) => new(radius, radius, 0f, 0f);

    public static CornerRadius Bottom(float radius) => new(0f, 0f, radius, radius);

    public static CornerRadius Left(float radius) => new(radius, 0f, 0f, radius);

    public static CornerRadius Right(float radius) => new(0f, radius, radius, 0f);

    public static implicit operator CornerRadius(float radius) => All(radius);

    public bool Equals(CornerRadius other) =>
        TopLeft.Equals(other.TopLeft) &&
        TopRight.Equals(other.TopRight) &&
        BottomRight.Equals(other.BottomRight) &&
        BottomLeft.Equals(other.BottomLeft);

    public override bool Equals(object obj) => obj is CornerRadius other && Equals(other);

    public override int GetHashCode()
    {
        unchecked
        {
            int hash = TopLeft.GetHashCode();
            hash = (hash * 397) ^ TopRight.GetHashCode();
            hash = (hash * 397) ^ BottomRight.GetHashCode();
            hash = (hash * 397) ^ BottomLeft.GetHashCode();
            return hash;
        }
    }

    public static bool operator ==(CornerRadius a, CornerRadius b) => a.Equals(b);
    public static bool operator !=(CornerRadius a, CornerRadius b) => !a.Equals(b);
}
