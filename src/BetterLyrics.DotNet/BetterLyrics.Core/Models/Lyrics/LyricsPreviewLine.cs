using CommunityToolkit.Mvvm.ComponentModel;

namespace BetterLyrics.Core.Models.Lyrics;

public partial class LyricsPreviewLine : ObservableObject
{
    public LyricsPreviewLine(LyricsLine line)
    {
        Line = line;
        StartMs = line.StartMs;
    }

    public LyricsLine Line { get; }

    public string PrimaryText => Line.PrimaryText;

    [ObservableProperty] public partial int StartMs { get; set; }

    public void ApplyOffset(int offsetMs)
    {
        StartMs = Math.Max(0, Line.StartMs - offsetMs);
    }
}
