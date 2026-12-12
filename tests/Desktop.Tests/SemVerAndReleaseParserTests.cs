using FluentAssertions;
using GOILauncher.Multiplayer.Updating;
using NUnit.Framework;

namespace Desktop.Tests;

[TestFixture]
public sealed class SemVerAndReleaseParserTests
{
    [TestCase("v0.1.0", 0, 1, 0, "")]
    [TestCase("0.2.3", 0, 2, 3, "")]
    [TestCase("v1.4.0-beta.2", 1, 4, 0, "beta.2")]
    [TestCase("2.0.0-rc.1+build.99", 2, 0, 0, "rc.1")]
    public void SemVer_TryParse_ParsesValidVersions(string input, int major, int minor, int patch, string pre)
    {
        SemVer.TryParse(input, out SemVer ver).Should().BeTrue();
        ver.Major.Should().Be(major);
        ver.Minor.Should().Be(minor);
        ver.Patch.Should().Be(patch);
        ver.Prerelease.Should().Be(pre);
    }

    [TestCase("")]
    [TestCase("not-a-version")]
    [TestCase("v1.0.0-")]
    [TestCase("v-1.0.0")]
    public void SemVer_TryParse_RejectsInvalidVersions(string input)
    {
        SemVer.TryParse(input, out _).Should().BeFalse();
    }

    [Test]
    public void SemVer_Ordering_FollowsSemVer2Precedence()
    {
        SemVer.TryParse("0.1.0", out SemVer v010).Should().BeTrue();
        SemVer.TryParse("0.2.0-beta.1", out SemVer beta1).Should().BeTrue();
        SemVer.TryParse("0.2.0-beta.2", out SemVer beta2).Should().BeTrue();
        SemVer.TryParse("0.2.0-beta.10", out SemVer beta10).Should().BeTrue();
        SemVer.TryParse("0.2.0-rc.1", out SemVer rc1).Should().BeTrue();
        SemVer.TryParse("0.2.0", out SemVer v020).Should().BeTrue();

        (v010 < beta1).Should().BeTrue();
        (beta1 < beta2).Should().BeTrue();
        (beta2 < beta10).Should().BeTrue();
        (beta10 < rc1).Should().BeTrue();
        (rc1 < v020).Should().BeTrue();
    }

    [Test]
    public void GitHubReleaseParser_FiltersDraftAndPrerelease_AndSelectsBepInExZip()
    {
        const string json = """
        [
          {
            "tag_name": "v0.4.0",
            "name": "Draft Release",
            "draft": true,
            "prerelease": false,
            "html_url": "https://github.com/Zonakkis/GOILauncher.Multiplayer/releases/tag/v0.4.0",
            "assets": [
              {
                "name": "GOILauncher.Multiplayer-v0.4.0-BepInEx5.zip",
                "size": 1000,
                "browser_download_url": "https://github.com/Zonakkis/GOILauncher.Multiplayer/releases/download/v0.4.0/GOILauncher.Multiplayer-v0.4.0-BepInEx5.zip"
              }
            ]
          },
          {
            "tag_name": "v0.3.0-beta.1",
            "name": "Beta 0.3.0",
            "draft": false,
            "prerelease": true,
            "html_url": "https://github.com/Zonakkis/GOILauncher.Multiplayer/releases/tag/v0.3.0-beta.1",
            "assets": [
              {
                "name": "GOILauncher.Multiplayer.modpack",
                "size": 500,
                "browser_download_url": "https://github.com/Zonakkis/GOILauncher.Multiplayer/releases/download/v0.3.0-beta.1/GOILauncher.Multiplayer.modpack"
              },
              {
                "name": "GOILauncher.Multiplayer-v0.3.0-beta.1-BepInEx5.zip",
                "size": 2048,
                "browser_download_url": "https://github.com/Zonakkis/GOILauncher.Multiplayer/releases/download/v0.3.0-beta.1/GOILauncher.Multiplayer-v0.3.0-beta.1-BepInEx5.zip"
              }
            ]
          },
          {
            "tag_name": "v0.2.0",
            "name": "Stable 0.2.0",
            "draft": false,
            "prerelease": false,
            "html_url": "https://github.com/Zonakkis/GOILauncher.Multiplayer/releases/tag/v0.2.0",
            "body": "Line 1\nLine 2 \"quoted\" \u4e2d\u6587",
            "assets": [
              {
                "name": "GOILauncher.Multiplayer-v0.2.0-Server.zip",
                "size": 9999,
                "browser_download_url": "https://github.com/Zonakkis/GOILauncher.Multiplayer/releases/download/v0.2.0/GOILauncher.Multiplayer-v0.2.0-Server.zip"
              },
              {
                "name": "GOILauncher.Multiplayer-v0.2.0-BepInEx5.zip",
                "size": 4096,
                "browser_download_url": "https://github.com/Zonakkis/GOILauncher.Multiplayer/releases/download/v0.2.0/GOILauncher.Multiplayer-v0.2.0-BepInEx5.zip"
              }
            ]
          }
        ]
        """;

        ReleaseUpdateInfo stable = GitHubReleaseParser.SelectLatestApplicableRelease(json);
        stable.Should().NotBeNull();
        stable.Version.ToString().Should().Be("0.2.0");
        stable.AssetName.Should().Be("GOILauncher.Multiplayer-v0.2.0-BepInEx5.zip");
        stable.AssetSizeBytes.Should().Be(4096);
        stable.ReleaseNotes.Should().Contain("中文").And.Contain("\"quoted\"");
        stable.IsPrerelease.Should().BeFalse();
    }

    [Test]
    public void ApplyMirrorPrefix_OnlyRewritesGitHubHosts()
    {
        const string ghUrl = "https://github.com/Zonakkis/GOILauncher.Multiplayer/releases/download/v0.2.0/pkg.zip";
        const string localUrl = "http://127.0.0.1:18080/download/pkg.zip";

        GitHubReleaseParser.ApplyMirrorPrefix(ghUrl, "https://gh-proxy.com")
            .Should().Be("https://gh-proxy.com/" + ghUrl);

        GitHubReleaseParser.ApplyMirrorPrefix(localUrl, "https://gh-proxy.com")
            .Should().Be(localUrl);
    }

    [Test]
    public void TryParseLatestRedirectUrl_ExtractsTagAndBuildsDeterministicAssetUrl()
    {
        const string finalUrl = "https://github.com/Zonakkis/GOILauncher.Multiplayer/releases/tag/v0.1.1";

        ReleaseUpdateInfo info = GitHubReleaseParser.TryParseLatestRedirectUrl(finalUrl);

        info.Should().NotBeNull();
        info.TagName.Should().Be("v0.1.1");
        info.Version.ToString().Should().Be("0.1.1");
        info.AssetName.Should().Be("GOILauncher.Multiplayer-v0.1.1-BepInEx5.zip");
        info.HtmlUrl.Should().Be(finalUrl);
        info.DownloadUrl.Should().Be(
            "https://github.com/Zonakkis/GOILauncher.Multiplayer/releases/download/v0.1.1/GOILauncher.Multiplayer-v0.1.1-BepInEx5.zip");
    }

    [TestCase("https://github.com/Zonakkis/GOILauncher.Multiplayer/releases")]
    [TestCase("https://github.com/Zonakkis/GOILauncher.Multiplayer/releases/tag/v0.2.0-beta.1")]
    [TestCase("https://github.com/Zonakkis/GOILauncher.Multiplayer/releases/tag/not-semver")]
    [TestCase("")]
    public void TryParseLatestRedirectUrl_ReturnsNullWhenNoStableTag(string finalUrl)
    {
        GitHubReleaseParser.TryParseLatestRedirectUrl(finalUrl).Should().BeNull();
    }
}
