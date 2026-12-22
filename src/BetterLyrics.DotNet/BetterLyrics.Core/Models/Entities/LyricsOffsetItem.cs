using BetterLyrics.Core.Enums;

namespace BetterLyrics.Core.Models.Entities;

public class LyricsOffsetItem
{
    public int Id { get; set; }

    public string SongKey { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string Artist { get; set; } = string.Empty;

    public string Album { get; set; } = string.Empty;

    public int DurationMs { get; set; }

    public LyricsProvider? Provider { get; set; }

    public int OffsetMs { get; set; }

    public DateTime UpdatedAt { get; set; }
}
