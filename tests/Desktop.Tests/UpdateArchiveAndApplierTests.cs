using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using FluentAssertions;
using GOILauncher.Multiplayer.Updater;
using DesktopContract = GOILauncher.Multiplayer.Updating.UpdatePendingContract;
using DesktopManifest = GOILauncher.Multiplayer.Updating.PendingUpdateManifest;
using DesktopArchiveExtractor = GOILauncher.Multiplayer.Updating.UpdateArchiveExtractor;
using NUnit.Framework;

namespace Desktop.Tests;

[TestFixture]
public sealed class UpdateArchiveAndApplierTests
{
    private string _tempRoot;

    [SetUp]
    public void SetUp()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "GOIMultiplayerUpdaterTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);
    }

    [TearDown]
    public void TearDown()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
                Directory.Delete(_tempRoot, recursive: true);
        }
        catch
        {
            // Ignore cleanup errors on tear down.
        }
    }

    [Test]
    public void ExtractPluginPayload_ExtractsOnlyPluginFilesAndIgnoresPatchers()
    {
        string zipPath = Path.Combine(_tempRoot, "release.zip");
        CreateZip(zipPath, new[]
        {
            ("BepInEx/plugins/GOILauncher.Multiplayer/GOILauncher.Multiplayer.dll", "new-main-dll"),
            ("BepInEx/plugins/GOILauncher.Multiplayer/GOILauncher.Multiplayer.Core.dll", "new-core-dll"),
            ("BepInEx/patchers/GOILauncher.Multiplayer.Updater.dll", "patcher-dll"),
        });

        string stageDir = Path.Combine(_tempRoot, "stage");
        DesktopArchiveExtractor.ExtractPluginPayload(zipPath, stageDir);

        File.ReadAllText(Path.Combine(stageDir, "GOILauncher.Multiplayer.dll")).Should().Be("new-main-dll");
        File.ReadAllText(Path.Combine(stageDir, "GOILauncher.Multiplayer.Core.dll")).Should().Be("new-core-dll");
        File.Exists(Path.Combine(stageDir, "GOILauncher.Multiplayer.Updater.dll")).Should().BeFalse();
    }

    [Test]
    public void ExtractPluginPayload_RejectsZipSlipPathTraversal()
    {
        string zipPath = Path.Combine(_tempRoot, "evil.zip");
        CreateZip(zipPath, new[]
        {
            ("BepInEx/plugins/GOILauncher.Multiplayer/GOILauncher.Multiplayer.dll", "main"),
            ("BepInEx/plugins/GOILauncher.Multiplayer/../../evil.dll", "pwned"),
        });

        string stageDir = Path.Combine(_tempRoot, "stage-evil");
        Action act = () => DesktopArchiveExtractor.ExtractPluginPayload(zipPath, stageDir);

        act.Should().Throw<InvalidDataException>();
        Directory.Exists(stageDir).Should().BeFalse();
    }

    [Test]
    public void PendingUpdateContract_RoundTripsPathsWithSpacesAndUnicode()
    {
        DesktopManifest original = new()
        {
            Version = "0.2.0-beta.1",
            TargetDir = @"E:\Games\掘地求升 Mod\BepInEx\plugins\GOILauncher.Multiplayer",
            StageDir = @"E:\Games\掘地求升 Mod\BepInEx\cache\GOILauncher.Multiplayer.Update\staging\0.2.0-beta.1",
            ArchivePath = @"E:\Games\掘地求升 Mod\BepInEx\cache\GOILauncher.Multiplayer.Update\downloads\pkg.zip",
            EntryDll = "GOILauncher.Multiplayer.dll",
            StagedAtUtc = "2026-12-12T12:00:00Z",
        };

        string serialized = DesktopContract.SerializeManifest(original);
        UpdatePendingContract.TryParseManifest(serialized, out PendingUpdateManifest parsed).Should().BeTrue();
        parsed.Version.Should().Be(original.Version);
        parsed.TargetDir.Should().Be(original.TargetDir);
        parsed.StageDir.Should().Be(original.StageDir);
        parsed.ArchivePath.Should().Be(original.ArchivePath);
        parsed.EntryDll.Should().Be(original.EntryDll);
        parsed.StagedAtUtc.Should().Be(original.StagedAtUtc);
    }

    [Test]
    public void PendingUpdateApplier_ReplacesManagedDllsPreservesUserFilesAndCleansUp()
    {
        string cachePath = Path.Combine(_tempRoot, "BepInEx", "cache");
        string pluginsPath = Path.Combine(_tempRoot, "BepInEx", "plugins");
        string targetDir = Path.Combine(pluginsPath, "GOILauncher.Multiplayer");
        Directory.CreateDirectory(targetDir);

        // Old version files + a non-managed user file.
        File.WriteAllText(Path.Combine(targetDir, "GOILauncher.Multiplayer.dll"), "old-v0.1.0");
        File.WriteAllText(Path.Combine(targetDir, "ObsoleteDependency.dll"), "obsolete");
        File.WriteAllText(Path.Combine(targetDir, "user-note.txt"), "keep-me");

        string updateCacheRoot = UpdatePendingContract.GetUpdateCacheRoot(cachePath);
        string stageDir = Path.Combine(updateCacheRoot, "staging", "0.2.0");
        string archivePath = Path.Combine(updateCacheRoot, "downloads", "v0.2.0.zip");
        Directory.CreateDirectory(stageDir);
        Directory.CreateDirectory(Path.GetDirectoryName(archivePath));
        File.WriteAllText(Path.Combine(stageDir, "GOILauncher.Multiplayer.dll"), "new-v0.2.0");
        File.WriteAllText(Path.Combine(stageDir, "NewDependency.dll"), "new-dep");
        File.WriteAllText(archivePath, "dummy-zip");

        PendingUpdateManifest manifest = new()
        {
            Version = "0.2.0",
            TargetDir = targetDir,
            StageDir = stageDir,
            ArchivePath = archivePath,
        };
        string pendingPath = UpdatePendingContract.GetPendingManifestPath(updateCacheRoot);
        UpdatePendingContract.WriteAllTextAtomic(pendingPath, UpdatePendingContract.SerializeManifest(manifest));

        // 1. Apply update on restart.
        UpdateApplyResult result = PendingUpdateApplier.ApplyPendingUpdate(cachePath, pluginsPath);

        result.Should().NotBeNull();
        result.Success.Should().BeTrue();
        result.TargetVersion.Should().Be("0.2.0");

        File.ReadAllText(Path.Combine(targetDir, "GOILauncher.Multiplayer.dll")).Should().Be("new-v0.2.0");
        File.ReadAllText(Path.Combine(targetDir, "NewDependency.dll")).Should().Be("new-dep");
        File.Exists(Path.Combine(targetDir, "ObsoleteDependency.dll")).Should().BeFalse();
        File.ReadAllText(Path.Combine(targetDir, "user-note.txt")).Should().Be("keep-me");

        File.Exists(pendingPath).Should().BeFalse();
        Directory.Exists(stageDir).Should().BeFalse();
        File.Exists(archivePath).Should().BeFalse();

        // 2. Subsequent normal startup cleans up backup directory.
        string backupRoot = Path.Combine(updateCacheRoot, UpdatePendingContract.BackupFolderName);
        Directory.Exists(backupRoot).Should().BeTrue();

        UpdateApplyResult nextStart = PendingUpdateApplier.ApplyPendingUpdate(cachePath, pluginsPath);
        nextStart.Should().BeNull();
        Directory.Exists(backupRoot).Should().BeFalse();
    }

    [Test]
    public void PendingUpdateApplier_RejectsTargetOutsidePluginsRoot()
    {
        string cachePath = Path.Combine(_tempRoot, "BepInEx", "cache");
        string pluginsPath = Path.Combine(_tempRoot, "BepInEx", "plugins");
        string outsideDir = Path.Combine(_tempRoot, "OutsideDir");
        Directory.CreateDirectory(pluginsPath);
        Directory.CreateDirectory(outsideDir);
        File.WriteAllText(Path.Combine(outsideDir, "important.dll"), "untouched");

        string updateCacheRoot = UpdatePendingContract.GetUpdateCacheRoot(cachePath);
        string stageDir = Path.Combine(updateCacheRoot, "staging", "0.2.0");
        Directory.CreateDirectory(stageDir);
        File.WriteAllText(Path.Combine(stageDir, "GOILauncher.Multiplayer.dll"), "new");

        string pendingPath = UpdatePendingContract.GetPendingManifestPath(updateCacheRoot);
        UpdatePendingContract.WriteAllTextAtomic(
            pendingPath,
            UpdatePendingContract.SerializeManifest(new PendingUpdateManifest
            {
                Version = "0.2.0",
                TargetDir = outsideDir,
                StageDir = stageDir,
            }));

        UpdateApplyResult result = PendingUpdateApplier.ApplyPendingUpdate(cachePath, pluginsPath);

        result.Should().NotBeNull();
        result.Success.Should().BeFalse();
        File.ReadAllText(Path.Combine(outsideDir, "important.dll")).Should().Be("untouched");
        File.Exists(pendingPath).Should().BeFalse("failed manifest must be removed to prevent boot loops");
    }

    private static void CreateZip(string zipPath, (string EntryName, string Content)[] entries)
    {
        using ZipArchive zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);
        foreach ((string entryName, string content) in entries)
        {
            ZipArchiveEntry entry = zip.CreateEntry(entryName);
            using StreamWriter writer = new(entry.Open(), Encoding.UTF8);
            writer.Write(content);
        }
    }
}
