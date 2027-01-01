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

    private static BaseRenderLyricsLine CreateTimedLine(int startMs, int endMs, double top,
        params (int StartMs, int EndMs, double Width)[] chars)
    {
        var line = new BaseRenderLyricsLine(new LyricsLine
        {
            StartMs = startMs,
            EndMs = endMs,
            PrimaryText = "timed line"
        })
        {
            TopLeftPosition = new Vector2(0, (float)top),
            CenterPosition = new Vector2(0, (float)top + 10),
            BottomRightPosition = new Vector2(100, (float)top + 20),
            PrimaryTextLayoutBounds = new AppRect(0, 0, 1000, 20)
        };

        for (var i = 0; i < chars.Length; i++)
        {
            var c = chars[i];
            line.PrimaryRenderChars.Add(new BaseRenderLyricsChar(
                new BaseLyrics { StartMs = c.StartMs, EndMs = c.EndMs, Text = "字" },
                new AppRect(0, 0, c.Width, 20)));
        }

        return line;
    }

    private static void UpdateLines(
        LyricsAnimator animator,
        List<BaseRenderLyricsLine> lines,
        int primaryIndex,
        double positionMs,
        ValueTransition<double> canvasScrollTransition,
        WordByWordEffectMode wordByWordMode = WordByWordEffectMode.Auto)
    {
        animator.UpdateLines(
            lines, 0, lines.Count - 1, primaryIndex,
            400, 400, 0, 0.5,
            new LyricsStyleSettings { AutoWrap = false, LyricsAlignmentType = TextAlignmentType.Left },
            new LyricsEffectSettings { WordByWordEffectMode = wordByWordMode },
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

    [TestMethod]
    public void UpdateLines_NonWrapScrollFollowsCharProgressAcrossRest()
    {
        var line = CreateTimedLine(0, 5000, 0,
            (0, 400, 10),
            (400, 2600, 10),
            (4200, 4600, 10),
            (4600, 5000, 10));
        var lines = new List<BaseRenderLyricsLine>
        {
            line,
            CreateLine(9000, 10000, "next line", 100)
        };
        var animator = new LyricsAnimator();
        var transition = new ValueTransition<double>(
            0, EasingHelper.GetInterpolatorByEasingType<double>(EasingType.Sine), 0.5);

        // 1500ms: 第一个字完成，第二个字走了一半 -> playedFraction = 0.375
        UpdateLines(animator, lines, 0, 1500, transition);
        Assert.AreEqual(-175, line.PrimaryXOffsetTransition.Value, 0.001);

        // 3000ms ~ 4000ms: 处于字间停顿，播放位置保持在 0.5，滚动停止不动
        UpdateLines(animator, lines, 0, 3000, transition);
        Assert.AreEqual(-300, line.PrimaryXOffsetTransition.Value, 0.001);
        UpdateLines(animator, lines, 0, 4000, transition);
        Assert.AreEqual(-300, line.PrimaryXOffsetTransition.Value, 0.001);

        // 4600ms: 第三个字完成 -> 0.75
        UpdateLines(animator, lines, 0, 4600, transition);
        Assert.AreEqual(-550, line.PrimaryXOffsetTransition.Value, 0.001);

        // 歌词唱完但下一句未开始：停在滚动终点
        UpdateLines(animator, lines, 0, 7000, transition);
        Assert.AreEqual(-600, line.PrimaryXOffsetTransition.Value, 0.001);
    }

    [TestMethod]
    public void UpdateLines_NonWrapScrollUsesClampedWindowInsteadOfInflatedLineEnd()
    {
        var line = CreateTimedLine(40000, 90000, 0,
            (40000, 42000, 10),
            (42000, 44000, 10),
            (44000, 46000, 10),
            (46000, 48000, 10));
        var lines = new List<BaseRenderLyricsLine> { line };
        var animator = new LyricsAnimator();
        var transition = new ValueTransition<double>(
            0, EasingHelper.GetInterpolatorByEasingType<double>(EasingType.Sine), 0.5);

        // 44000ms: 内容窗口(48s)走了一半 -> 0.5
        UpdateLines(animator, lines, 0, 44000, transition);
        Assert.AreEqual(-300, line.PrimaryXOffsetTransition.Value, 0.001);

        // 内容窗口结束：滚动到终点，不再被 90s 的行 EndMs 拖慢
        UpdateLines(animator, lines, 0, 50000, transition);
        Assert.AreEqual(-600, line.PrimaryXOffsetTransition.Value, 0.001);
        UpdateLines(animator, lines, 0, 60000, transition);
        Assert.AreEqual(-600, line.PrimaryXOffsetTransition.Value, 0.001);
    }

    [TestMethod]
    public void UpdateLines_NonWrapScrollWorksWhenWordByWordDisabled()
    {
        var line = CreateTimedLine(0, 5000, 0,
            (0, 400, 10),
            (400, 2600, 10),
            (4200, 4600, 10),
            (4600, 5000, 10));
        var lines = new List<BaseRenderLyricsLine>
        {
            line,
            CreateLine(9000, 10000, "next line", 100)
        };
        var animator = new LyricsAnimator();
        var transition = new ValueTransition<double>(
            0, EasingHelper.GetInterpolatorByEasingType<double>(EasingType.Sine), 0.5);

        UpdateLines(animator, lines, 0, 1500, transition, WordByWordEffectMode.Never);
        Assert.AreEqual(-175, line.PrimaryXOffsetTransition.Value, 0.001);
    }
}
