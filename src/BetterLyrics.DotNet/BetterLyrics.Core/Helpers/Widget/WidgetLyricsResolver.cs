using BetterLyrics.Core.Models.Lyrics;
using Lyricify.Lyrics.Helpers.Optimization;

namespace BetterLyrics.Core.Helpers.Widget;

/// <summary>
/// Indexes of the lyric lines surrounding the current playback position.
/// Previous and next indexes are ordered from the current line outwards (nearest first).
/// </summary>
public readonly record struct WidgetLyricContext(
    IReadOnlyList<int> PreviousIndexes,
    int CurrentIndex,
    IReadOnlyList<int> NextIndexes);

public static class WidgetLyricsResolver
{
    /// <summary>
    /// Returns the indexes of the previous, current and next displayable lines.
    /// Indexes refer to the original collection and are -1 when there is nothing to show.
    /// </summary>
    public static (int PreviousIndex, int CurrentIndex, int NextIndex) Resolve(
        IReadOnlyList<LyricsLine>? lines,
        double positionMs,
        string title = "",
        string artist = "")
    {
        var context = ResolveWindow(lines, positionMs, 1, 1, title, artist);

        return (
            context.PreviousIndexes.Count > 0 ? context.PreviousIndexes[0] : -1,
            context.CurrentIndex,
            context.NextIndexes.Count > 0 ? context.NextIndexes[0] : -1);
    }

    /// <summary>
    /// Returns the current displayable line plus up to <paramref name="previousCount"/> lines before it
    /// and <paramref name="nextCount"/> lines after it. Context indexes are ordered nearest first.
    /// </summary>
    public static WidgetLyricContext ResolveWindow(
        IReadOnlyList<LyricsLine>? lines,
        double positionMs,
        int previousCount,
        int nextCount,
        string title = "",
        string artist = "")
    {
        if (lines == null || lines.Count == 0)
        {
            return new([], -1, []);
        }

        var displayable = BuildDisplayableIndexes(lines, title, artist);
        if (displayable.Count == 0)
        {
            return new([], -1, []);
        }

        var currentPosition = FindCurrentPosition(lines, displayable, positionMs);

        var previous = new List<int>(previousCount);
        for (var index = currentPosition - 1; index >= 0 && previous.Count < previousCount; index--)
        {
            previous.Add(displayable[index]);
        }

        var next = new List<int>(nextCount);
        for (var index = currentPosition + 1; index < displayable.Count && next.Count < nextCount; index++)
        {
            next.Add(displayable[index]);
        }

        return new WidgetLyricContext(previous, displayable[currentPosition], next);
    }

    private static int FindCurrentPosition(IReadOnlyList<LyricsLine> lines, List<int> displayable, double positionMs)
    {
        var isSynced = false;
        foreach (var index in displayable)
        {
            if (lines[index].StartMs > 0)
            {
                isSynced = true;
                break;
            }
        }

        if (!isSynced)
        {
            return 0;
        }

        var currentPosition = 0;
        var low = 0;
        var high = displayable.Count - 1;
        var found = false;

        while (low <= high)
        {
            var mid = low + (high - low) / 2;
            if (lines[displayable[mid]].StartMs <= positionMs)
            {
                currentPosition = mid;
                found = true;
                low = mid + 1;
            }
            else
            {
                high = mid - 1;
            }
        }

        // Before the first timestamp keep showing the opening line instead of the last one.
        return found ? currentPosition : 0;
    }

    private static List<int> BuildDisplayableIndexes(IReadOnlyList<LyricsLine> lines, string title, string artist)
    {
        var result = new List<int>(lines.Count);
        var hasContent = false;

        for (var i = 0; i < lines.Count; i++)
        {
            var text = lines[i].PrimaryText;

            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            if (InfoLines.IsInfoLine(text))
            {
                continue;
            }

            // Only leading lines can be the song title/artist header; title repetitions later are real lyrics.
            if (!hasContent && IsTitleHeader(text, title, artist))
            {
                continue;
            }

            hasContent = true;
            result.Add(i);
        }

        return result;
    }

    private static bool IsTitleHeader(string text, string title, string artist)
    {
        var normalizedTitle = Normalize(title);
        if (normalizedTitle.Length == 0)
        {
            return false;
        }

        var normalizedText = Normalize(text);
        if (normalizedText == normalizedTitle)
        {
            return true;
        }

        if (!normalizedText.Contains(normalizedTitle, StringComparison.Ordinal))
        {
            return false;
        }

        var normalizedArtist = Normalize(artist);
        if (normalizedArtist.Length > 0 && normalizedText.Contains(normalizedArtist, StringComparison.Ordinal))
        {
            return true;
        }

        // Decorated title lines such as "Song (Drama Theme) - Artist" only reach this point
        // when the artist is missing from the media metadata.
        return text.Contains('《') || text.Contains('（') || text.Contains('(') || text.Contains('-');
    }

    private static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var buffer = new char[value.Length];
        var length = 0;

        foreach (var c in value)
        {
            if (!char.IsLetterOrDigit(c))
            {
                continue;
            }

            buffer[length++] = char.ToLowerInvariant(c);
        }

        return new string(buffer, 0, length);
    }
}
