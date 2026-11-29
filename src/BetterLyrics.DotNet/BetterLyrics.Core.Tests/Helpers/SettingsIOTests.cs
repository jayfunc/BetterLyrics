using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Models.Settings;
using BetterLyrics.Core.Serialization;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class SettingsIOTests
{
    private string _directory = null!;
    private string _path = null!;

    private static System.Text.Json.Serialization.Metadata.JsonTypeInfo<Dictionary<string, string>> JsonTypeInfo =>
        SourceGenerationContext.Default.DictionaryStringString;

    [TestInitialize]
    public void Setup()
    {
        _directory = Path.Combine(Path.GetTempPath(), "BetterLyrics.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _path = Path.Combine(_directory, "settings.json");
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
    public void SaveThenRead_RoundTripsSettings()
    {
        var settings = new Dictionary<string, string> { ["Version"] = "1.2.3" };

        SettingsIO.SaveSettings(_path, settings, JsonTypeInfo);
        var loaded = SettingsIO.ReadSettings(_path, JsonTypeInfo);

        Assert.AreEqual("1.2.3", loaded["Version"]);
    }

    [TestMethod]
    public void SecondSave_CreatesBackupFile()
    {
        SettingsIO.SaveSettings(_path, new Dictionary<string, string> { ["Version"] = "1" }, JsonTypeInfo);
        SettingsIO.SaveSettings(_path, new Dictionary<string, string> { ["Version"] = "2" }, JsonTypeInfo);

        Assert.IsTrue(File.Exists(_path));
        Assert.IsTrue(File.Exists(_path + ".bak"));
    }

    [TestMethod]
    public void CorruptPrimaryFile_FallsBackToBackup()
    {
        SettingsIO.SaveSettings(_path, new Dictionary<string, string> { ["Version"] = "1" }, JsonTypeInfo);
        SettingsIO.SaveSettings(_path, new Dictionary<string, string> { ["Version"] = "2" }, JsonTypeInfo);

        File.WriteAllText(_path, "{ this is not valid json");

        var loaded = SettingsIO.ReadSettings(_path, JsonTypeInfo);

        Assert.AreEqual("1", loaded["Version"]);
    }

    [TestMethod]
    public void NullByteFile_FallsBackToEmptyInstance()
    {
        File.WriteAllText(_path, "\0garbage");

        var loaded = SettingsIO.ReadSettings(_path, JsonTypeInfo);

        Assert.AreEqual(0, loaded.Count);
    }

    [TestMethod]
    public void MissingFile_ReturnsEmptyInstance()
    {
        var loaded = SettingsIO.ReadSettings(_path, JsonTypeInfo);

        Assert.AreEqual(0, loaded.Count);
    }

    [TestMethod]
    public void Save_LeavesNoTemporaryFilesBehind()
    {
        SettingsIO.SaveSettings(_path, new Dictionary<string, string> { ["Version"] = "1" }, JsonTypeInfo);

        Assert.AreEqual(1, Directory.GetFiles(_directory).Length);
    }

    [TestMethod]
    public void AppSettings_RoundTripsThroughTheSourceGeneratedContext()
    {
        var settings = new AppSettings { Version = "9.9.9" };
        settings.TranslationSettings.IsTranslationEnabled = false;
        settings.LocalMediaFolders.Add(new MediaFolder("/music/library") { Id = "folder-1" });

        SettingsIO.SaveSettings(_path, settings, SourceGenerationContext.Default.AppSettings);
        var loaded = SettingsIO.ReadSettings(_path, SourceGenerationContext.Default.AppSettings);

        Assert.AreEqual("9.9.9", loaded.Version);
        Assert.IsFalse(loaded.TranslationSettings.IsTranslationEnabled);
        Assert.AreEqual(1, loaded.LocalMediaFolders.Count);
        Assert.AreEqual("folder-1", loaded.LocalMediaFolders[0].Id);
        Assert.AreEqual("/music/library", loaded.LocalMediaFolders[0].UriPath);
    }
}