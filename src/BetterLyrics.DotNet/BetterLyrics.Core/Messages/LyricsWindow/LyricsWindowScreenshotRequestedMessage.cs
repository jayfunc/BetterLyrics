using BetterLyrics.Core.Models.Settings;

namespace BetterLyrics.Core.Messages.LyricsWindow;

public sealed class LyricsWindowScreenshotRequestedMessage(LyricsWindowStatus target, string? filePath)
{
    public LyricsWindowStatus Target { get; } = target;

    /// <summary>null 表示复制到剪贴板，而不是保存为文件。</summary>
    public string? FilePath { get; } = filePath;
}
