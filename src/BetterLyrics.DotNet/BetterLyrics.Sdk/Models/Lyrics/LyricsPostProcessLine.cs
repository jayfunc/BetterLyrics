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
    /// Changing it drops this line's word-by-word timing unless <see cref="PrimarySyllables"/> is
    /// also returned; otherwise the host re-creates even timing.
    /// </summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>
    /// Real word-by-word timing supplied by the lyric source (KRC/QRC/enhanced LRC/TTML), in display
    /// order. Null when the line has no real timing. When changing <see cref="Text"/>, return
    /// syllables whose texts concatenate to the new text to keep the original timing; the host falls
    /// back to even timing when the texts do not match.
    /// </summary>
    public IReadOnlyList<LyricsPostProcessSyllable>? PrimarySyllables { get; init; }

    /// <summary>
    /// Translation text, empty when no translation is displayed.
    /// </summary>
    public string TranslationText { get; init; } = string.Empty;

    /// <summary>
    /// Transliteration text, empty when no transliteration is displayed.
    /// </summary>
    public string TransliterationText { get; init; } = string.Empty;
}
