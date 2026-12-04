using BetterLyrics.Core.Constants;

namespace BetterLyrics.Core.Models.Widget;

/// <summary>
/// Snapshot of the current playback published to the Windows widget provider process.
/// The provider runs in a separate process instance, so the state is exchanged through a file.
/// </summary>
public sealed class WidgetSnapshot
{
    public string Title { get; set; } = "";
    public string Artist { get; set; } = "";
    public string Album { get; set; } = "";

    public string SecondPreviousLyricLine { get; set; } = "";
    public string PreviousLyricLine { get; set; } = "";
    public string LyricLine { get; set; } = "";
    public string NextLyricLine { get; set; } = "";
    public string SecondNextLyricLine { get; set; } = "";
    public string TranslationLine { get; set; } = "";
    public string StatusText { get; set; } = "";
    public string AlbumArtVersion { get; set; } = "";

    public bool HasSong { get; set; }
    public bool HasLyrics { get; set; }
    public bool IsPlaying { get; set; }
    public bool ShowLyrics { get; set; }
    public bool ShowControls { get; set; }

    public long PositionMs { get; set; }
    public long DurationMs { get; set; }
    public long UpdatedAtUnixMs { get; set; }

    /// <summary>
    /// Compares the displayed content only, ignoring timing fields that change continuously.
    /// </summary>
    public bool ContentEquals(WidgetSnapshot? other)
    {
        return other != null &&
               Title == other.Title &&
               Artist == other.Artist &&
               Album == other.Album &&
               SecondPreviousLyricLine == other.SecondPreviousLyricLine &&
               PreviousLyricLine == other.PreviousLyricLine &&
               LyricLine == other.LyricLine &&
               NextLyricLine == other.NextLyricLine &&
               SecondNextLyricLine == other.SecondNextLyricLine &&
               TranslationLine == other.TranslationLine &&
               StatusText == other.StatusText &&
               AlbumArtVersion == other.AlbumArtVersion &&
               HasSong == other.HasSong &&
               HasLyrics == other.HasLyrics &&
               IsPlaying == other.IsPlaying &&
               ShowLyrics == other.ShowLyrics &&
               ShowControls == other.ShowControls;
    }

    /// <summary>
    /// A snapshot older than <paramref name="maxAgeMs"/> means the app is no longer publishing
    /// (closed or crashed), so the provider should show the idle card instead of stale playback.
    /// </summary>
    public bool IsStale(long nowUnixMs, long maxAgeMs = WidgetConstants.SnapshotStaleMilliseconds)
    {
        return UpdatedAtUnixMs <= 0 || nowUnixMs - UpdatedAtUnixMs > maxAgeMs;
    }
}
