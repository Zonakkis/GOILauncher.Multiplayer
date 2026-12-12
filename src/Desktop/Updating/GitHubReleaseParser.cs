using System;
using System.Collections.Generic;

namespace GOILauncher.Multiplayer.Updating;

internal sealed class ReleaseUpdateInfo
{
    public string TagName { get; set; } = string.Empty;
    public SemVer Version { get; set; }
    public string Title { get; set; } = string.Empty;
    public string ReleaseNotes { get; set; } = string.Empty;
    public string HtmlUrl { get; set; } = string.Empty;
    public string AssetName { get; set; } = string.Empty;
    public string DownloadUrl { get; set; } = string.Empty;
    public long AssetSizeBytes { get; set; }
    public bool IsPrerelease { get; set; }
    public string PublishedAt { get; set; } = string.Empty;
}

/// <summary>
/// 解析 GitHub Releases 信息：默认走 releases/latest 302 重定向（无 API 频率限制），自定义源兼容 Releases API JSON。
/// </summary>
internal static class GitHubReleaseParser
{
    public const string DefaultRepoWebBaseUrl = "https://github.com/Zonakkis/GOILauncher.Multiplayer";
    private const string BepInExAssetSuffix = "-BepInEx5.zip";
    private const string PreferredAssetPrefix = "GOILauncher.Multiplayer";
    private const string TagMarker = "/releases/tag/";

    /// <summary>
    /// 从 https://github.com/&lt;owner&gt;/&lt;repo&gt;/releases/latest 重定向后的最终 URL 中解析最新正式版与确定性安装包地址。
    /// 若仓库尚无正式发行版（重定向回 /releases），返回 null。
    /// </summary>
    public static ReleaseUpdateInfo TryParseLatestRedirectUrl(string finalUrl)
    {
        if (string.IsNullOrWhiteSpace(finalUrl))
            return null;

        if (!Uri.TryCreate(finalUrl.Trim(), UriKind.Absolute, out Uri uri))
            return null;

        string path = uri.AbsolutePath;
        int markerIndex = path.IndexOf(TagMarker, StringComparison.OrdinalIgnoreCase);
        if (markerIndex < 0)
            return null;

        string tagRaw = path.Substring(markerIndex + TagMarker.Length).Trim('/');
        int slashIdx = tagRaw.IndexOf('/');
        if (slashIdx >= 0)
            tagRaw = tagRaw.Substring(0, slashIdx);

        string tagName = Uri.UnescapeDataString(tagRaw);
        if (!SemVer.TryParse(tagName, out SemVer version) || version.IsPrerelease)
            return null;

        string repoBaseUrl = $"{uri.Scheme}://{uri.Authority}{path.Substring(0, markerIndex)}";
        string assetName = $"{PreferredAssetPrefix}-v{version}{BepInExAssetSuffix}";
        string escapedTag = Uri.EscapeDataString(tagName);
        string htmlUrl = $"{repoBaseUrl}/releases/tag/{escapedTag}";
        string downloadUrl = $"{repoBaseUrl}/releases/download/{escapedTag}/{assetName}";

        return new ReleaseUpdateInfo
        {
            TagName = tagName,
            Version = version,
            Title = tagName,
            HtmlUrl = htmlUrl,
            AssetName = assetName,
            DownloadUrl = downloadUrl,
            AssetSizeBytes = 0,
            IsPrerelease = false,
        };
    }

    public static ReleaseUpdateInfo SelectLatestApplicableRelease(string json)
    {
        object root = SimpleJson.Parse(json);
        List<Dictionary<string, object>> releaseObjects = new();

        if (root is Dictionary<string, object> singleObj)
        {
            releaseObjects.Add(singleObj);
        }
        else if (root is List<object> list)
        {
            foreach (object item in list)
            {
                if (item is Dictionary<string, object> dict)
                    releaseObjects.Add(dict);
            }
        }
        else
        {
            throw new FormatException("Unexpected GitHub Release JSON root.");
        }

        ReleaseUpdateInfo best = null;
        foreach (Dictionary<string, object> obj in releaseObjects)
        {
            ReleaseUpdateInfo candidate = TryParseRelease(obj);
            if (candidate == null)
                continue;

            if (candidate.IsPrerelease || candidate.Version.IsPrerelease)
                continue;

            if (best == null || candidate.Version > best.Version)
                best = candidate;
        }

        return best;
    }

    /// <summary>
    /// 仅对 GitHub 公网地址拼接镜像前缀，避免干扰本地 127.0.0.1 / 局域网测试服务器地址。
    /// </summary>
    public static string ApplyMirrorPrefix(string url, string mirrorPrefix)
    {
        if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(mirrorPrefix))
            return url;

        string trimmedUrl = url.Trim();
        if (!IsGitHubDownloadHost(trimmedUrl))
            return trimmedUrl;

        string prefix = mirrorPrefix.Trim();
        if (!prefix.EndsWith("/", StringComparison.Ordinal))
            prefix += "/";

        return prefix + trimmedUrl;
    }

    private static bool IsGitHubDownloadHost(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri uri))
            return false;

        string host = uri.Host;
        return host.Equals("github.com", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".github.com", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase);
    }

    private static ReleaseUpdateInfo TryParseRelease(Dictionary<string, object> obj)
    {
        if (GetBool(obj, "draft"))
            return null;

        string tagName = GetString(obj, "tag_name");
        if (!SemVer.TryParse(tagName, out SemVer version))
            return null;

        if (!TrySelectBepInExAsset(obj, out string assetName, out string downloadUrl, out long size))
            return null;

        string name = GetString(obj, "name");
        return new ReleaseUpdateInfo
        {
            TagName = tagName,
            Version = version,
            Title = string.IsNullOrWhiteSpace(name) ? tagName : name,
            ReleaseNotes = GetString(obj, "body"),
            HtmlUrl = GetString(obj, "html_url"),
            AssetName = assetName,
            DownloadUrl = downloadUrl,
            AssetSizeBytes = size,
            IsPrerelease = GetBool(obj, "prerelease") || version.IsPrerelease,
            PublishedAt = GetString(obj, "published_at"),
        };
    }

    private static bool TrySelectBepInExAsset(
        Dictionary<string, object> releaseObj,
        out string assetName,
        out string downloadUrl,
        out long assetSize)
    {
        assetName = string.Empty;
        downloadUrl = string.Empty;
        assetSize = 0;

        if (!releaseObj.TryGetValue("assets", out object assetsObj) || assetsObj is not List<object> assets)
            return false;

        Dictionary<string, object> fallback = null;
        foreach (object item in assets)
        {
            if (item is not Dictionary<string, object> asset)
                continue;

            string name = GetString(asset, "name");
            string url = GetString(asset, "browser_download_url");
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(url))
                continue;

            if (!name.EndsWith(BepInExAssetSuffix, StringComparison.OrdinalIgnoreCase))
                continue;

            if (name.StartsWith(PreferredAssetPrefix, StringComparison.OrdinalIgnoreCase))
            {
                assetName = name;
                downloadUrl = url;
                assetSize = GetLong(asset, "size");
                return true;
            }

            fallback ??= asset;
        }

        if (fallback != null)
        {
            assetName = GetString(fallback, "name");
            downloadUrl = GetString(fallback, "browser_download_url");
            assetSize = GetLong(fallback, "size");
            return true;
        }

        return false;
    }

    private static string GetString(Dictionary<string, object> obj, string key) =>
        obj.TryGetValue(key, out object val) && val is string s ? s : string.Empty;

    private static bool GetBool(Dictionary<string, object> obj, string key) =>
        obj.TryGetValue(key, out object val) && val is bool b && b;

    private static long GetLong(Dictionary<string, object> obj, string key)
    {
        if (!obj.TryGetValue(key, out object val) || val == null)
            return 0;

        if (val is long l) return l;
        if (val is double d) return (long)d;
        return 0;
    }
}
