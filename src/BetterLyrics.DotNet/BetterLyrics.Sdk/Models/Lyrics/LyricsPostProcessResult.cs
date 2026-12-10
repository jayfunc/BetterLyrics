namespace BetterLyrics.Sdk.Models.Lyrics;

/// <summary>
/// Result of a post-processing pass.
/// </summary>
public sealed class LyricsPostProcessResult
{
    /// <summary>
    /// Replacement lines. Return <see langword="null"/> (or <see cref="Unchanged"/>) to leave the lyrics
    /// untouched. Lines may be reordered, removed, or added; added lines are given even timing by the host.
    /// </summary>
    public IReadOnlyList<LyricsPostProcessLine>? Lines { get; init; }

    public static LyricsPostProcessResult Unchanged { get; } = new();
}
