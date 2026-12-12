using System;

namespace GOILauncher.Multiplayer.Updating;

/// <summary>
/// 轻量 SemVer 2.0.0 版本号解析与比较器，支持可选前导 'v'、预发布标签（如 -beta.1）与忽略 +build 元数据。
/// </summary>
internal readonly struct SemVer : IComparable<SemVer>, IEquatable<SemVer>
{
    public int Major { get; }
    public int Minor { get; }
    public int Patch { get; }
    public string Prerelease { get; }

    public bool IsPrerelease => !string.IsNullOrEmpty(Prerelease);

    public SemVer(int major, int minor, int patch, string prerelease = "")
    {
        Major = major;
        Minor = minor;
        Patch = patch;
        Prerelease = prerelease ?? string.Empty;
    }

    public static bool TryParse(string text, out SemVer version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        string s = text.Trim();
        if (s.Length > 0 && (s[0] == 'v' || s[0] == 'V'))
            s = s.Substring(1);

        // 丢弃 +build 元数据（SemVer 2.0.0 规定构建元数据不参与版本优先级比较）。
        int plusIdx = s.IndexOf('+');
        if (plusIdx >= 0)
            s = s.Substring(0, plusIdx);

        string prerelease = string.Empty;
        int dashIdx = s.IndexOf('-');
        if (dashIdx >= 0)
        {
            prerelease = s.Substring(dashIdx + 1).Trim();
            s = s.Substring(0, dashIdx);
            if (prerelease.Length == 0)
                return false;
        }

        string[] parts = s.Split('.');
        if (parts.Length < 2 || parts.Length > 4)
            return false;

        if (!int.TryParse(parts[0], out int major) || major < 0)
            return false;
        if (!int.TryParse(parts[1], out int minor) || minor < 0)
            return false;

        int patch = 0;
        if (parts.Length >= 3 && (!int.TryParse(parts[2], out patch) || patch < 0))
            return false;

        if (parts.Length == 4 && (!int.TryParse(parts[3], out int rev) || rev < 0))
            return false;

        version = new SemVer(major, minor, patch, prerelease);
        return true;
    }

    public int CompareTo(SemVer other)
    {
        int c = Major.CompareTo(other.Major);
        if (c != 0) return c;

        c = Minor.CompareTo(other.Minor);
        if (c != 0) return c;

        c = Patch.CompareTo(other.Patch);
        if (c != 0) return c;

        bool aPre = IsPrerelease;
        bool bPre = other.IsPrerelease;
        if (!aPre && !bPre) return 0;
        if (!aPre) return 1;  // 正式版 > 预发布版
        if (!bPre) return -1;

        string[] aParts = Prerelease.Split('.');
        string[] bParts = other.Prerelease.Split('.');
        int count = Math.Min(aParts.Length, bParts.Length);
        for (int i = 0; i < count; i++)
        {
            bool aNum = int.TryParse(aParts[i], out int aVal);
            bool bNum = int.TryParse(bParts[i], out int bVal);

            if (aNum && bNum)
            {
                c = aVal.CompareTo(bVal);
                if (c != 0) return c;
            }
            else if (aNum != bNum)
            {
                // SemVer 2.0.0: 纯数字标识符优先级低于非纯数字标识符。
                return aNum ? -1 : 1;
            }
            else
            {
                c = string.CompareOrdinal(aParts[i], bParts[i]);
                if (c != 0) return c;
            }
        }

        return aParts.Length.CompareTo(bParts.Length);
    }

    public bool Equals(SemVer other) => CompareTo(other) == 0;

    public override bool Equals(object obj) => obj is SemVer other && Equals(other);

    public override int GetHashCode()
    {
        unchecked
        {
            int hash = Major * 397 ^ Minor;
            hash = hash * 397 ^ Patch;
            hash = hash * 397 ^ (Prerelease?.GetHashCode() ?? 0);
            return hash;
        }
    }

    public override string ToString() =>
        IsPrerelease ? $"{Major}.{Minor}.{Patch}-{Prerelease}" : $"{Major}.{Minor}.{Patch}";

    public static bool operator >(SemVer left, SemVer right) => left.CompareTo(right) > 0;
    public static bool operator <(SemVer left, SemVer right) => left.CompareTo(right) < 0;
    public static bool operator >=(SemVer left, SemVer right) => left.CompareTo(right) >= 0;
    public static bool operator <=(SemVer left, SemVer right) => left.CompareTo(right) <= 0;
    public static bool operator ==(SemVer left, SemVer right) => left.Equals(right);
    public static bool operator !=(SemVer left, SemVer right) => !left.Equals(right);
}
