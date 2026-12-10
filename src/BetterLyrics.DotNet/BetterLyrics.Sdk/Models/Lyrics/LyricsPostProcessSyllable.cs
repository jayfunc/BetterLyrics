namespace BetterLyrics.Sdk.Models.Lyrics;

/// <summary>
/// One timed segment of <see cref="LyricsPostProcessLine.Text"/>, in display order.
/// </summary>
public sealed record LyricsPostProcessSyllable
{
    public int StartMs { get; init; }
    public int? EndMs { get; init; }

    /// <summary>
    /// Text of this segment. The texts of all syllables of a line concatenate to the line's text.
    /// </summary>
    public string Text { get; init; } = string.Empty;
}
