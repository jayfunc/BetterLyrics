using NLanguageTag;

namespace BetterLyrics.Sdk.Models.Lyrics;

/// <summary>
/// One displayed lyric line after the built-in processing (filter, translation, transliteration,
/// Chinese conversion) has completed.
/// </summary>
public sealed record LyricsPostProcessLine
{
    public int StartMs { get; init; }
    public int? EndMs { get; init; }

    /// <summary>
    /// Original (primary) text shown in the main lyric layer.
    /// Changing it drops this line's word-by-word timing; the host re-creates even timing.
    /// </summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>
    /// Translation text, empty when no translation is displayed.
    /// </summary>
    public string TranslationText { get; init; } = string.Empty;

    /// <summary>
    /// Transliteration text, empty when no transliteration is displayed.
    /// </summary>
    public string TransliterationText { get; init; } = string.Empty;
}
