using System.IO.Compression;
using BetterLyrics.Core.Helpers;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class AppDiagnosticsHelperTests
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
        if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
    }

    [TestMethod]
    public void CreateArchive_IncludesLogsAndSummary()
    {
        var logDirectory = Path.Combine(_directory, "logs");
        Directory.CreateDirectory(logDirectory);
        File.WriteAllText(Path.Combine(logDirectory, "log-20261224.txt"), "line-1");
        File.WriteAllText(Path.Combine(logDirectory, "other.txt"), "ignored");
        var archivePath = Path.Combine(_directory, "diagnostics.zip");

        AppDiagnosticsHelper.CreateArchive(archivePath, logDirectory,
            [("", "== App =="), ("App version", "1.2.3"), ("OS", "Test OS")]);

        using var archive = ZipFile.OpenRead(archivePath);
        var names = archive.Entries.Select(x => x.FullName).ToList();
        CollectionAssert.Contains(names, "logs/log-20261224.txt");
        CollectionAssert.Contains(names, AppDiagnosticsHelper.SummaryEntryName);
        CollectionAssert.DoesNotContain(names, "logs/other.txt");

        using var reader = new StreamReader(archive.GetEntry("logs/log-20261224.txt")!.Open());
        Assert.AreEqual("line-1", reader.ReadToEnd());

        using var summaryReader = new StreamReader(archive.GetEntry(AppDiagnosticsHelper.SummaryEntryName)!.Open());
        var summary = summaryReader.ReadToEnd();
        StringAssert.Contains(summary, "== App ==");
        Assert.IsFalse(summary.Contains(": == App =="));
        StringAssert.Contains(summary, "App version: 1.2.3");
        StringAssert.Contains(summary, "OS: Test OS");
    }

    [TestMethod]
    public void CreateArchive_OverwritesExistingFile()
    {
        var archivePath = Path.Combine(_directory, "diagnostics.zip");
        File.WriteAllText(archivePath, "placeholder");

        AppDiagnosticsHelper.CreateArchive(archivePath, Path.Combine(_directory, "logs"), [("App version", "1.0")]);

        using var archive = ZipFile.OpenRead(archivePath);
        Assert.IsNotNull(archive.GetEntry(AppDiagnosticsHelper.SummaryEntryName));
    }

    [TestMethod]
    public void CreateArchive_WithoutLogDirectory_StillWritesSummary()
    {
        var archivePath = Path.Combine(_directory, "diagnostics.zip");

        AppDiagnosticsHelper.CreateArchive(archivePath, Path.Combine(_directory, "missing"), [("App version", "1.0")]);

        using var archive = ZipFile.OpenRead(archivePath);
        Assert.IsNotNull(archive.GetEntry(AppDiagnosticsHelper.SummaryEntryName));
    }
}
