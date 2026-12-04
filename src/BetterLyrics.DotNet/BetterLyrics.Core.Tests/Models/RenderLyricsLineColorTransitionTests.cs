using BetterLyrics.Core.Constants;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Domain;
using BetterLyrics.Core.Models.Lyrics;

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
}
