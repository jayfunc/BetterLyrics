using BetterLyrics.Core.Helpers;
using System.IO.Compression;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class AppDataBackupHelperTests
{
    private string _directory = null!;

    [TestInitialize]
    public void Setup()
    {
        _directory = Path.Combine(Path.GetTempPath(), "BetterLyrics.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
    }

    [TestCleanup]
    public void Cleanup()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [TestMethod]
    public void IsValidBackupArchive_WithSettingsMarker_ReturnsTrue()
    {
        var archivePath = CreateZip("backup.zip", ("settings/settings.json", "{}"));

        Assert.IsTrue(AppDataBackupHelper.IsValidBackupArchive(archivePath));
    }

    [TestMethod]
    public void IsValidBackupArchive_WithoutSettingsMarker_ReturnsFalse()
    {
        var archivePath = CreateZip("backup.zip", ("plugins/foo.dll", "data"));

        Assert.IsFalse(AppDataBackupHelper.IsValidBackupArchive(archivePath));
    }

    [TestMethod]
    public void IsValidBackupArchive_WithTraversalEntry_ReturnsFalse()
    {
        var archivePath = CreateZip("backup.zip", ("../evil.txt", "x"), ("settings/settings.json", "{}"));

        Assert.IsFalse(AppDataBackupHelper.IsValidBackupArchive(archivePath));
    }

    [TestMethod]
    public void IsValidBackupArchive_MissingOrCorruptFile_ReturnsFalse()
    {
        var missingPath = Path.Combine(_directory, "missing.zip");
        var corruptPath = Path.Combine(_directory, "corrupt.zip");
        File.WriteAllText(corruptPath, "not a zip archive");

        Assert.IsFalse(AppDataBackupHelper.IsValidBackupArchive(missingPath));
        Assert.IsFalse(AppDataBackupHelper.IsValidBackupArchive(corruptPath));
    }

    [TestMethod]
    public void BackupDirectory_ReplacesExistingBackup()
    {
        var source = Path.Combine(_directory, "source");
        var backup = Path.Combine(_directory, "backup");
        Directory.CreateDirectory(Path.Combine(source, "settings"));
        File.WriteAllText(Path.Combine(source, "settings", "settings.json"), "new");
        Directory.CreateDirectory(backup);
        File.WriteAllText(Path.Combine(backup, "stale.txt"), "stale");

        AppDataBackupHelper.BackupDirectory(source, backup);

        Assert.IsFalse(File.Exists(Path.Combine(backup, "stale.txt")));
        Assert.AreEqual("new", File.ReadAllText(Path.Combine(backup, "settings", "settings.json")));
    }

    [TestMethod]
    public void RestoreDirectory_RestoresBackupAndRemovesImportedExtras()
    {
        var backup = Path.Combine(_directory, "backup");
        var target = Path.Combine(_directory, "target");
        Directory.CreateDirectory(Path.Combine(backup, "settings"));
        File.WriteAllText(Path.Combine(backup, "settings", "settings.json"), "original");
        Directory.CreateDirectory(Path.Combine(target, "settings"));
        File.WriteAllText(Path.Combine(target, "settings", "settings.json"), "imported");
        File.WriteAllText(Path.Combine(target, "imported-extra.txt"), "extra");

        AppDataBackupHelper.RestoreDirectory(backup, target);

        Assert.AreEqual("original", File.ReadAllText(Path.Combine(target, "settings", "settings.json")));
        Assert.IsFalse(File.Exists(Path.Combine(target, "imported-extra.txt")));
    }

    private string CreateZip(string fileName, params (string Entry, string Content)[] entries)
    {
        var path = Path.Combine(_directory, fileName);
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (entry, content) in entries)
        {
            using var writer = new StreamWriter(archive.CreateEntry(entry).Open());
            writer.Write(content);
        }
        return path;
    }
}
