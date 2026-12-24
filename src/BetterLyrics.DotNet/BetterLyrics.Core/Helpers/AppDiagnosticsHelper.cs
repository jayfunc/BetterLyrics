using System.IO.Compression;
using System.Text;

namespace BetterLyrics.Core.Helpers;

/// <summary>
/// 打包诊断信息（日志 + 运行环境摘要）供用户反馈问题使用。
/// </summary>
public static class AppDiagnosticsHelper
{
    public const string SummaryEntryName = "diagnostics.txt";
    private const string LogEntryPrefix = "logs/";

    public static void CreateArchive(string archivePath, string logDirectory,
        IEnumerable<(string Key, string Value)> diagnostics)
    {
        // 保存对话框返回前可能已创建占位文件，这里必须允许覆盖而不是要求文件不存在
        using var fileStream = new FileStream(archivePath, FileMode.Create, FileAccess.Write, FileShare.None);
        using var archive = new ZipArchive(fileStream, ZipArchiveMode.Create);

        if (Directory.Exists(logDirectory))
            foreach (var file in Directory.GetFiles(logDirectory, "log-*.txt").OrderBy(x => x, StringComparer.Ordinal))
            {
                var entry = archive.CreateEntry(LogEntryPrefix + Path.GetFileName(file), CompressionLevel.Optimal);
                // 日志文件可能正被 Serilog 写入，按共享读取方式打开
                using var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var output = entry.Open();
                input.CopyTo(output);
            }

        var summaryEntry = archive.CreateEntry(SummaryEntryName, CompressionLevel.Optimal);
        using var writer = new StreamWriter(summaryEntry.Open(), new UTF8Encoding(false));
        foreach (var (key, value) in diagnostics)
            writer.WriteLine(string.IsNullOrEmpty(key) ? value : $"{key}: {value}");
    }
}
