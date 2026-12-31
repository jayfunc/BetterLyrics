using BetterLyrics.Core.Models;
using System.Diagnostics;
using System.IO.Compression;
using System.Text;

namespace BetterLyrics.Core.Helpers;

/// <summary>
/// 打包诊断信息（日志 + 运行环境摘要 + 系统/崩溃材料）供用户反馈问题使用。
/// </summary>
public static class AppDiagnosticsHelper
{
    public const string SummaryEntryName = "diagnostics.txt";
    private const string LogEntryPrefix = "logs/";
    private const int CopyBufferSize = 1024 * 1024;

    public static void CreateArchive(string archivePath, string logDirectory,
        IEnumerable<(string Key, string Value)> diagnostics,
        IEnumerable<DiagnosticsTextEntry>? textEntries = null,
        IEnumerable<DiagnosticsFileAttachment>? fileAttachments = null,
        IProgress<DiagnosticsArchiveProgress>? progress = null)
    {
        var logFiles = Directory.Exists(logDirectory)
            ? Directory.GetFiles(logDirectory, "log-*.txt").OrderBy(x => x, StringComparer.Ordinal).ToList()
            : [];
        var entries = textEntries?.ToList() ?? [];
        var attachments = (fileAttachments ?? [])
            .Where(x => File.Exists(x.SourcePath))
            .ToList();
        var summaryLines = diagnostics.ToList();

        long totalBytes = 0;
        foreach (var file in logFiles)
        {
            try
            {
                totalBytes += new FileInfo(file).Length;
            }
            catch (Exception)
            {
            }
        }
        foreach (var textEntry in entries)
        {
            totalBytes += Encoding.UTF8.GetByteCount(textEntry.Content);
        }

        foreach (var attachment in attachments)
        {
            try
            {
                totalBytes += new FileInfo(attachment.SourcePath).Length;
            }
            catch (Exception)
            {
            }
        }
        totalBytes += Encoding.UTF8.GetByteCount(
            string.Join(Environment.NewLine, summaryLines.Select(x => string.IsNullOrEmpty(x.Key) ? x.Value : $"{x.Key}: {x.Value}"))) + 1;

        var tracker = new ProgressTracker(totalBytes, progress);
        tracker.Report(0, force: true);

        // 保存对话框返回前可能已创建占位文件，这里必须允许覆盖而不是要求文件不存在
        using var fileStream = new FileStream(archivePath, FileMode.Create, FileAccess.Write, FileShare.None);
        using var archive = new ZipArchive(fileStream, ZipArchiveMode.Create);

        foreach (var file in logFiles)
        {
            var entry = archive.CreateEntry(LogEntryPrefix + Path.GetFileName(file), CompressionLevel.Optimal);
            // 日志文件可能正被 Serilog 写入，按共享读取方式打开
            using var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var output = entry.Open();
            CopyWithProgress(input, output, tracker);
        }

        foreach (var textEntry in entries)
        {
            var entry = archive.CreateEntry(NormalizeEntryPath(textEntry.EntryPath), CompressionLevel.Optimal);
            using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
            writer.Write(textEntry.Content);
            tracker.Report(Encoding.UTF8.GetByteCount(textEntry.Content), force: false);
        }

        foreach (var attachment in attachments)
        {
            try
            {
                var entry = archive.CreateEntry(NormalizeEntryPath(attachment.EntryPath),
                    attachment.CompressionLevel);
                using var input = new FileStream(attachment.SourcePath, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite);
                using var output = entry.Open();
                CopyWithProgress(input, output, tracker);
            }
            catch (IOException)
            {
                tracker.Report(GetFileLengthSafe(attachment.SourcePath), force: false);
            }
            catch (UnauthorizedAccessException)
            {
                tracker.Report(GetFileLengthSafe(attachment.SourcePath), force: false);
            }
        }

        var summaryEntry = archive.CreateEntry(SummaryEntryName, CompressionLevel.Optimal);
        using (var summaryWriter = new StreamWriter(summaryEntry.Open(), new UTF8Encoding(false)))
        {
            foreach (var (key, value) in summaryLines)
            {
                summaryWriter.WriteLine(string.IsNullOrEmpty(key) ? value : $"{key}: {value}");
            }
        }

        tracker.Report(totalBytes - tracker.BytesProcessed, force: true);
    }

    private static void CopyWithProgress(Stream input, Stream output, ProgressTracker tracker)
    {
        var buffer = new byte[CopyBufferSize];
        int read;
        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
        {
            output.Write(buffer, 0, read);
            tracker.Report(read, force: false);
        }
    }

    private static long GetFileLengthSafe(string path)
    {
        try
        {
            return File.Exists(path) ? new FileInfo(path).Length : 0;
        }
        catch (Exception)
        {
            return 0;
        }
    }

    private static string NormalizeEntryPath(string entryPath) =>
        entryPath.Replace('\\', '/').TrimStart('/');

    private sealed class ProgressTracker(long totalBytes, IProgress<DiagnosticsArchiveProgress>? progress)
    {
        private readonly Stopwatch _stopwatch = Stopwatch.StartNew();
        private long _lastReportTime;

        public long BytesProcessed { get; private set; }

        public void Report(long deltaBytes, bool force)
        {
            BytesProcessed += deltaBytes;
            if (progress == null)
            {
                return;
            }

            if (BytesProcessed < totalBytes)
            {
                var elapsed = _stopwatch.ElapsedMilliseconds;
                if (!force && elapsed - _lastReportTime < 100)
                {
                    return;
                }

                _lastReportTime = elapsed;
            }

            progress.Report(new DiagnosticsArchiveProgress(Math.Min(BytesProcessed, totalBytes), totalBytes));
        }
    }
}
