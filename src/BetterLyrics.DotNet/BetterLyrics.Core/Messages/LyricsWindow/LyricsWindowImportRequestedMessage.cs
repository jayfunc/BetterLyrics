namespace BetterLyrics.Core.Messages.LyricsWindow;

public sealed class LyricsWindowImportRequestedMessage(string filePath)
{
    public string FilePath { get; } = filePath;
}
