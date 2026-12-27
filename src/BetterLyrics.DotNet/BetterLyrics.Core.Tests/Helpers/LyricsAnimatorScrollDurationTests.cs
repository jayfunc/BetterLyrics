using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Helpers.Lyrics;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Domain;
using BetterLyrics.Core.Models.Lyrics;
using BetterLyrics.Core.Models.Settings;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class LyricsAnimatorScrollDurationTests
{
    private static BaseRenderLyricsLine CreateLine(double top)
    {
        var line = new BaseRenderLyricsLine(new LyricsLine
        {
            StartMs = 0,
            EndMs = 1000,
            PrimaryText = "test"
        })
        {
            TopLeftPosition = new Vector2(0, (float)top),
            CenterPosition = new Vector2(0, (float)top + 10),
            BottomRightPosition = new Vector2(100, (float)top + 20)
        };
        line.PrimaryRenderChars.Add(new BaseRenderLyricsChar(
            new BaseLyrics { StartMs = 0, EndMs = 1000, Text = "t" },
            new AppRect(0, 0, 10, 20)));
        return line;
    }

    [TestMethod]
    public void UpdateLines_ClampsNegativeScrollDurationForPreloadLine()
    {
        // 可见行较少时，循环包含 endIndex + 1 的预加载行会让 factor 超过 1；
        // 当底部滚动时长与基础滚动时长不同（如 50ms 对 500ms）时，外推会得到负时长并抛异常
        var lines = Enumerable.Range(0, 5).Select(i => CreateLine(i * 100)).ToList();
        var style = new LyricsStyleSettings();
        var effect = new LyricsEffectSettings
        {
            LyricsScrollDuration = 500,
            LyricsScrollTopDuration = 500,
            LyricsScrollBottomDuration = 50
        };
        var canvasScrollTransition = new ValueTransition<double>(
            0, EasingHelper.GetInterpolatorByEasingType<double>(EasingType.Sine), 0.5);
        var animator = new LyricsAnimator();

        animator.UpdateLines(
            lines, 0, 2, 0,
            400, 400, 0, 0.5,
            style, effect, canvasScrollTransition,
            new NowPlayingPalette(),
            TimeSpan.FromMilliseconds(16),
            false, false, true, false, false, 0);

        foreach (var line in lines)
        {
            Assert.IsTrue(line.BlurAmountTransition.DurationSeconds >= 0);
            Assert.IsTrue(line.ScaleTransition.DurationSeconds >= 0);
            Assert.IsTrue(line.OffsetTransition.DurationSeconds >= 0);
        }
        Assert.AreEqual(0.05, lines[3].BlurAmountTransition.DurationSeconds, 0.0001);
    }
}
