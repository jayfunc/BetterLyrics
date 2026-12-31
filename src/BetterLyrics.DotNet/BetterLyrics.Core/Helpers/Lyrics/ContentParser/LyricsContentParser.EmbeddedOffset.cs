using BetterLyrics.Core.Constants;
using BetterLyrics.Core.Extensions;
using BetterLyrics.Core.Models.Lyrics;

namespace BetterLyrics.Core.Helpers.Lyrics.ContentParser;

public partial class LyricsContentParser
{
    /// <summary>
    /// 把内嵌偏移换算为“提前量”（正数表示歌词提前显示，与播放器偏移、逐曲偏移同向），并限制异常值。
    /// </summary>
    private static int ClampAdvanceOffset(long advanceMs) =>
        (int)Math.Clamp(advanceMs, -LyricsOffset.MaxEmbeddedMs, LyricsOffset.MaxEmbeddedMs);

    /// <summary>
    /// 在歌词解析完成后统一平移所有轨道的时间轴，保证译文/音译与原文及渲染结果保持一致。
    /// </summary>
    private void ApplyEmbeddedOffset(int advanceMs)
    {
        var deltaMs = -advanceMs;
        foreach (var data in LyricsDataArr)
        {
            // 占位歌词是共享单例，不能改写其时间
            if (ReferenceEquals(data, LyricsDataExtensions.NotFoundPlaceholder))
            {
                continue;
            }

            foreach (var line in data.LyricsLines)
            {
                ShiftLine(line, deltaMs);
            }
        }
    }

    private static void ShiftLine(LyricsLine line, int deltaMs)
    {
        line.StartMs += deltaMs;
        if (line.EndMs is { } endMs)
        {
            line.EndMs = endMs + deltaMs;
        }

        ShiftBaseLyrics(line.PrimarySyllables, deltaMs);
        ShiftBaseLyrics(line.SecondarySyllables, deltaMs);
        ShiftBaseLyrics(line.TertiarySyllables, deltaMs);
        ShiftBaseLyrics(line.PrimaryChars, deltaMs);
        ShiftBaseLyrics(line.SecondaryChars, deltaMs);
        ShiftBaseLyrics(line.TertiaryChars, deltaMs);
    }

    private static void ShiftBaseLyrics(List<BaseLyrics> items, int deltaMs)
    {
        foreach (var item in items)
        {
            item.StartMs += deltaMs;
            if (item.EndMs is { } endMs)
            {
                item.EndMs = endMs + deltaMs;
            }
        }
    }
}
