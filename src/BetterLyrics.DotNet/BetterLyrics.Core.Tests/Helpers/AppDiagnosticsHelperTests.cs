using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Models;
using System.IO.Compression;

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
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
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

    [TestMethod]
    public void CreateArchive_IncludesTextEntriesAndAttachments()
    {
        var archivePath = Path.Combine(_directory, "diagnostics.zip");
        var attachmentPath = Path.Combine(_directory, "settings.json");
        File.WriteAllBytes(attachmentPath, [1, 2, 3, 4]);

        AppDiagnosticsHelper.CreateArchive(archivePath, Path.Combine(_directory, "missing"),
            [("App version", "1.0")],
            [new DiagnosticsTextEntry(@"system\event-log.txt", "event line")],
            [
                new DiagnosticsFileAttachment("settings.json", attachmentPath),
                new DiagnosticsFileAttachment("crash/missing.dmp", Path.Combine(_directory, "missing.dmp"))
            ]);

        using var archive = ZipFile.OpenRead(archivePath);
        var names = archive.Entries.Select(x => x.FullName).ToList();
        CollectionAssert.Contains(names, "system/event-log.txt");
        CollectionAssert.Contains(names, "settings.json");
        CollectionAssert.DoesNotContain(names, "crash/missing.dmp");

        using var textReader = new StreamReader(archive.GetEntry("system/event-log.txt")!.Open());
        Assert.AreEqual("event line", textReader.ReadToEnd());

        using var attachmentStream = archive.GetEntry("settings.json")!.Open();
        using var copy = new MemoryStream();
        attachmentStream.CopyTo(copy);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4 }, copy.ToArray());
    }

    [TestMethod]
    public void CreateArchive_ReportsProgressToCompletion()
    {
        var logDirectory = Path.Combine(_directory, "logs");
        Directory.CreateDirectory(logDirectory);
        File.WriteAllBytes(Path.Combine(logDirectory, "log-20261224.txt"), new byte[200_000]);
        var attachmentPath = Path.Combine(_directory, "crash.dmp");
        File.WriteAllBytes(attachmentPath, new byte[300_000]);
        var archivePath = Path.Combine(_directory, "diagnostics.zip");
        var reports = new List<DiagnosticsArchiveProgress>();

        AppDiagnosticsHelper.CreateArchive(archivePath, logDirectory,
            [("App version", "1.0")],
            [new DiagnosticsTextEntry("system/event-log.txt", new string('x', 1000))],
            [new DiagnosticsFileAttachment("crash/crash.dmp", attachmentPath, CompressionLevel.Fastest)],
            new SynchronousProgress<DiagnosticsArchiveProgress>(reports.Add));

        Assert.IsTrue(reports.Count >= 2);
        Assert.AreEqual(0, reports[0].BytesProcessed);
        Assert.IsTrue(reports[^1].TotalBytes > 0);
        Assert.AreEqual(reports[^1].TotalBytes, reports[^1].BytesProcessed);
    }

    private sealed class SynchronousProgress<T>(Action<T> handler) : IProgress<T>
    {
        public void Report(T value) => handler(value);
    }
}
