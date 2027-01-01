using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Helpers.Lyrics;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Domain;
using BetterLyrics.Core.Models.Lyrics;
using BetterLyrics.Core.Models.Settings;
using System.Numerics;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class LyricsAnimatorNonWrapScrollTests
{
    private static BaseRenderLyricsLine CreateLine(int startMs, int endMs, string text, double top)
    {
        var line = new BaseRenderLyricsLine(new LyricsLine
        {
            StartMs = startMs,
            EndMs = endMs,
            PrimaryText = text
        })
        {
            TopLeftPosition = new Vector2(0, (float)top),
            CenterPosition = new Vector2(0, (float)top + 10),
            BottomRightPosition = new Vector2(100, (float)top + 20)
        };

        if (!string.IsNullOrWhiteSpace(text))
        {
            line.PrimaryRenderChars.Add(new BaseRenderLyricsChar(
                new BaseLyrics { StartMs = startMs, EndMs = endMs, Text = text },
                new AppRect(0, 0, 10, 20)));
            line.PrimaryTextLayoutBounds = new AppRect(0, 0, 1000, 20);
        }

        return line;
    }

    private static void UpdateLines(
        LyricsAnimator animator,
        List<BaseRenderLyricsLine> lines,
        int primaryIndex,
        double positionMs,
        ValueTransition<double> canvasScrollTransition)
    {
        animator.UpdateLines(
            lines, 0, lines.Count - 1, primaryIndex,
            400, 400, 0, 0.5,
            new LyricsStyleSettings { AutoWrap = false, LyricsAlignmentType = TextAlignmentType.Left },
            new LyricsEffectSettings(),
            canvasScrollTransition,
            new NowPlayingPalette(),
            TimeSpan.FromMilliseconds(400),
            false, false, false, false, false, positionMs);
    }

    [TestMethod]
    public void UpdateLines_HoldsNonWrapScrollUntilNextLyricStarts()
    {
        var lines = new List<BaseRenderLyricsLine>
        {
            CreateLine(0, 1000, "long line", 0),
            CreateLine(3000, 5000, "next line", 100)
        };
        var animator = new LyricsAnimator();
        var transition = new ValueTransition<double>(
            0, EasingHelper.GetInterpolatorByEasingType<double>(EasingType.Sine), 0.5);

        // 播放中：progress 0.5 -> offset = -(0.5 - 0.2) * 1000 = -300
        UpdateLines(animator, lines, 0, 500, transition);
        Assert.AreEqual(-300, lines[0].PrimaryXOffsetTransition.Value, 0.001);

        // 播放窗口结束、下一句尚未开始：停在滚动终点，不回位
        UpdateLines(animator, lines, 0, 1100, transition);
        Assert.AreEqual(-600, lines[0].PrimaryXOffsetTransition.Value, 0.001);
        Assert.IsFalse(lines[0].PrimaryXOffsetTransition.IsTransitioning);

        // 下一句歌词开始：本句不再是当前行，开始回位到初始 offset
        UpdateLines(animator, lines, 1, 3000, transition);
        Assert.AreEqual(0, lines[0].PrimaryXOffsetTransition.TargetValue, 0.001);
        Assert.IsTrue(lines[0].PrimaryXOffsetTransition.Value > -600);
    }

    [TestMethod]
    public void UpdateLines_NonWrapScrollIgnoresGapPlaceholderLines()
    {
        var lines = new List<BaseRenderLyricsLine>
        {
            CreateLine(0, 1000, "long line", 0),
            CreateLine(1000, 3000, "", 100), // 间隙占位行
            CreateLine(3000, 5000, "next line", 200)
        };
        var animator = new LyricsAnimator();
        var transition = new ValueTransition<double>(
            0, EasingHelper.GetInterpolatorByEasingType<double>(EasingType.Sine), 0.5);

        UpdateLines(animator, lines, 0, 500, transition);
        UpdateLines(animator, lines, 1, 1500, transition);

        // 间隙占位行成为当前行时，本句歌词仍应停在滚动终点
        Assert.AreEqual(-600, lines[0].PrimaryXOffsetTransition.Value, 0.001);

        UpdateLines(animator, lines, 2, 3000, transition);
        Assert.AreEqual(0, lines[0].PrimaryXOffsetTransition.TargetValue, 0.001);
    }
}
