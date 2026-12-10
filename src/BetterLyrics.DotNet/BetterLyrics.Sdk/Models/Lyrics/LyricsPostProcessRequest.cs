using NLanguageTag;

namespace BetterLyrics.Sdk.Models.Lyrics;

/// <summary>
/// Metadata and current lines supplied to a lyrics post-processor.
/// All enabled post-processors run in plugin order; each one receives the output of the previous one.
/// </summary>
public sealed class LyricsPostProcessRequest
{
    public string? Title { get; init; }
    public string? Artist { get; init; }
    public string? Album { get; init; }

    /// <summary>
    /// Track duration in seconds.
    /// </summary>
    public double? Duration { get; init; }

    /// <summary>
    /// Detected language of the lyrics.
    /// </summary>
    public LanguageTag? LanguageTag { get; init; }

    public IReadOnlyList<LyricsPostProcessLine> Lines { get; init; } = [];
}
