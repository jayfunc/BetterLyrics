using BetterLyrics.Core.Models.Lyrics;

namespace BetterLyrics.Core.Helpers.Widget;

public static class WidgetLyricsResolver
{
    /// <summary>
    /// Returns the index of the line currently displayed and the next non-empty line.
    /// Both indexes are -1 when there is nothing to show.
    /// </summary>
    public static (int CurrentIndex, int NextIndex) Resolve(IReadOnlyList<LyricsLine>? lines, double positionMs)
    {
        if (lines == null || lines.Count == 0) return (-1, -1);

        var current = -1;
        var low = 0;
        var high = lines.Count - 1;

        while (low <= high)
        {
            var mid = low + (high - low) / 2;
            if (lines[mid].StartMs <= positionMs)
            {
                current = mid;
                low = mid + 1;
            }
            else
            {
                high = mid - 1;
            }
        }

        if (current < 0) current = 0;

        var next = -1;
        for (var i = current + 1; i < lines.Count; i++)
        {
            if (!string.IsNullOrWhiteSpace(lines[i].PrimaryText))
            {
                next = i;
                break;
            }
        }

        return (current, next);
    }
}
