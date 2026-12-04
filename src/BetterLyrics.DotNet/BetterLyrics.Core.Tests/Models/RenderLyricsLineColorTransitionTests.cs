using BetterLyrics.Core.Constants;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Domain;
using BetterLyrics.Core.Models.Lyrics;
using System;

namespace BetterLyrics.Core.Tests.Models;

[TestClass]
public sealed class RenderLyricsLineColorTransitionTests
{
    private static BaseRenderLyricsLine CreateLine() => new(new LyricsLine
    {
        StartMs = 0,
        EndMs = 1000,
        PrimaryText = "test"
    });

    [TestMethod]
    public void InitializeColorTransitions_AdoptsPaletteHueAsOpaque()
    {
        var line = CreateLine();
        var palette = new NowPlayingPalette
        {
            PlayedCurrentLineFillColor = new AppColor(255, 10, 20, 30),
            UnplayedCurrentLineFillColor = new AppColor(255, 40, 50, 60),
            PlayedTextStrokeColor = new AppColor(255, 70, 80, 90),
            UnplayedTextStrokeColor = new AppColor(255, 100, 110, 120)
        };

        line.InitializeColorTransitions(palette);

        Assert.AreEqual(new AppColor(255, 10, 20, 30), line.PlayedFillColorTransition.Value);
        Assert.AreEqual(new AppColor(255, 40, 50, 60), line.UnplayedFillColorTransition.Value);
        Assert.AreEqual(new AppColor(255, 70, 80, 90), line.PlayedStrokeColorTransition.Value);
        Assert.AreEqual(new AppColor(255, 100, 110, 120), line.UnplayedStrokeColorTransition.Value);
        Assert.IsFalse(line.PlayedFillColorTransition.IsTransitioning);
    }

    [TestMethod]
    public void InitializeColorTransitions_ForcesFullAlpha()
    {
        // 半透明调色板颜色只保留色相：可见度全部交给 opacity 过渡，避免 tint 再淡一次
        var line = CreateLine();

        line.InitializeColorTransitions(new NowPlayingPalette
        {
            PlayedCurrentLineFillColor = new AppColor(128, 10, 20, 30)
        });

        Assert.AreEqual(new AppColor(255, 10, 20, 30), line.PlayedFillColorTransition.Value);
    }

    [TestMethod]
    public void InitializeColorTransitions_KeepsTransparentColorsTransparent()
    {
        // 未计算的调色板是 (0,0,0,0)，不能被抬成不透明黑色
        var line = CreateLine();

        line.InitializeColorTransitions(default);

        Assert.AreEqual(Colors.Transparent, line.PlayedFillColorTransition.Value);
        Assert.AreEqual(Colors.Transparent, line.UnplayedFillColorTransition.Value);
        Assert.AreEqual(Colors.Transparent, line.PlayedStrokeColorTransition.Value);
        Assert.AreEqual(Colors.Transparent, line.UnplayedStrokeColorTransition.Value);
    }

    [TestMethod]
    public void UpdatePlayedColorFadeState_ArmsEvenWithStaggerDelay()
    {
        // 行离开播放时颜色过渡带错峰延迟，延迟段的值尚未变化，也必须进入播放色淡出状态，
        // 否则渲染器会在这一帧立刻切换到未播放色，非灰阶播放色出现跳变
        var line = CreateLine();
        var palette = CreateColoredPalette();
        line.InitializeColorTransitions(palette);

        StartNonPlayingColorFade(line, palette, delaySeconds: 0.05, durationSeconds: 0.5);
        line.UpdatePlayedColorFadeState(isPlaying: false, isPlayingChanged: true);

        Assert.IsTrue(line.IsFadingOutPlayedColor);
    }

    [TestMethod]
    public void UpdatePlayedColorFadeState_StaysArmedUntilColorsConverge()
    {
        var line = CreateLine();
        var palette = CreateColoredPalette();
        line.InitializeColorTransitions(palette);

        StartNonPlayingColorFade(line, palette, delaySeconds: 0.05, durationSeconds: 0.5);
        line.UpdatePlayedColorFadeState(isPlaying: false, isPlayingChanged: true);

        line.Update(TimeSpan.FromSeconds(0.2));
        line.UpdatePlayedColorFadeState(isPlaying: false, isPlayingChanged: false);
        Assert.IsTrue(line.IsFadingOutPlayedColor, "颜色仍在过渡中");

        line.Update(TimeSpan.FromSeconds(1));
        line.UpdatePlayedColorFadeState(isPlaying: false, isPlayingChanged: false);
        Assert.IsFalse(line.IsFadingOutPlayedColor, "两种颜色已收敛");
    }

    [TestMethod]
    public void UpdatePlayedColorFadeState_IgnoresPaletteDrivenColorChanges()
    {
        // 换封面等场景会让非播放行的颜色重新过渡，此时不能被误判为刚离开播放，
        // 否则历史行会整片闪一下播放色
        var line = CreateLine();
        var palette = CreateColoredPalette();
        line.InitializeColorTransitions(palette);

        StartNonPlayingColorFade(line, palette, delaySeconds: 0.05, durationSeconds: 0.5);
        line.UpdatePlayedColorFadeState(isPlaying: false, isPlayingChanged: false);

        Assert.IsFalse(line.IsFadingOutPlayedColor);
    }

    [TestMethod]
    public void UpdatePlayedColorFadeState_NotArmedWhenPlayedMatchesUnplayedColor()
    {
        // 默认灰阶调色板下播放色与未播放色相同，切换渲染方式本来就没有视觉差异
        var line = CreateLine();
        var palette = new NowPlayingPalette
        {
            PlayedCurrentLineFillColor = new AppColor(255, 255, 255, 255),
            UnplayedCurrentLineFillColor = new AppColor(255, 255, 255, 255),
            NonCurrentLineFillColor = new AppColor(255, 255, 255, 255),
            PlayedTextStrokeColor = Colors.Transparent,
            UnplayedTextStrokeColor = Colors.Transparent
        };
        line.InitializeColorTransitions(palette);

        StartNonPlayingColorFade(line, palette, delaySeconds: 0.05, durationSeconds: 0.5);
        line.UpdatePlayedColorFadeState(isPlaying: false, isPlayingChanged: true);

        Assert.IsFalse(line.IsFadingOutPlayedColor);
    }

    private static NowPlayingPalette CreateColoredPalette() => new()
    {
        PlayedCurrentLineFillColor = new AppColor(255, 200, 40, 40),
        UnplayedCurrentLineFillColor = new AppColor(255, 240, 240, 240),
        NonCurrentLineFillColor = new AppColor(255, 240, 240, 240),
        PlayedTextStrokeColor = Colors.Transparent,
        UnplayedTextStrokeColor = Colors.Transparent
    };

    private static void StartNonPlayingColorFade(BaseRenderLyricsLine line, NowPlayingPalette palette,
        double delaySeconds, double durationSeconds)
    {
        line.PlayedFillColorTransition.SetDuration(durationSeconds);
        line.PlayedFillColorTransition.SetDelay(delaySeconds);
        line.PlayedFillColorTransition.Start(palette.NonCurrentLineFillColor);

        line.UnplayedFillColorTransition.SetDuration(durationSeconds);
        line.UnplayedFillColorTransition.SetDelay(delaySeconds);
        line.UnplayedFillColorTransition.Start(palette.NonCurrentLineFillColor);

        line.PlayedStrokeColorTransition.SetDuration(durationSeconds);
        line.PlayedStrokeColorTransition.SetDelay(delaySeconds);
        line.PlayedStrokeColorTransition.Start(palette.UnplayedTextStrokeColor);

        line.UnplayedStrokeColorTransition.SetDuration(durationSeconds);
        line.UnplayedStrokeColorTransition.SetDelay(delaySeconds);
        line.UnplayedStrokeColorTransition.Start(palette.UnplayedTextStrokeColor);
    }
}
