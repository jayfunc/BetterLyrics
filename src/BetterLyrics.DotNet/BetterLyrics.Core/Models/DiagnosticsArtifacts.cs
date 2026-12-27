using System.IO.Compression;

namespace BetterLyrics.Core.Models;

public sealed record DiagnosticsTextEntry(string EntryPath, string Content);

public sealed record DiagnosticsFileAttachment(
    string EntryPath,
    string SourcePath,
    CompressionLevel CompressionLevel = CompressionLevel.Optimal);

public sealed record SystemDiagnosticsSnapshot(
    IReadOnlyList<(string Key, string Value)> SummaryLines,
    IReadOnlyList<DiagnosticsTextEntry> TextEntries,
    IReadOnlyList<DiagnosticsFileAttachment> Attachments);

public sealed record DiagnosticsArchiveProgress(long BytesProcessed, long TotalBytes);
