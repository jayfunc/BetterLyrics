using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Helpers.Lyrics;
using BetterLyrics.Core.Models.Settings;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class FixedRowLayoutTests
{
    private const float RatioTranslation = 0.7f;
    private const float RatioTransliteration = 0.55f;

    [TestMethod]
    public void CalculateFixedRowLayout_ContentFitsSlot_WhenAllLayersEnabled()
    {
        const double height = 64;
        const int rows = 2;
        const float innerSpacing = 0.1f;

        const float overallSpacing = 0.5f;

        var metrics = LyricsLayoutHelper.CalculateFixedRowLayout(
            400, height, rows, hasPhonetic: true, hasTranslation: true,
            RatioTransliteration, RatioTranslation, innerSpacing, overallSpacing);

        var slotHeight = (float)(height / rows);
        var content = metrics.MainLyricsSize *
                      (LyricsLayoutHelper.FixedRowLineHeightFactor *
                       (1 + RatioTranslation + RatioTransliteration) + innerSpacing * 2 + overallSpacing);

        Assert.IsTrue(content <= slotHeight + 0.01f,
            $"content {content} should fit into slot {slotHeight}");
    }

    [TestMethod]
    public void CalculateFixedRowLayout_MoreLayersMeanSmallerPrimary()
    {
        var plain = LyricsLayoutHelper.CalculateFixedRowLayout(
            400, 64, 2, false, false, RatioTransliteration, RatioTranslation, 0.1, 0.5);
        var withTranslation = LyricsLayoutHelper.CalculateFixedRowLayout(
            400, 64, 2, false, true, RatioTransliteration, RatioTranslation, 0.1, 0.5);
        var withAll = LyricsLayoutHelper.CalculateFixedRowLayout(
            400, 64, 2, true, true, RatioTransliteration, RatioTranslation, 0.1, 0.5);

        Assert.IsTrue(plain.MainLyricsSize > withTranslation.MainLyricsSize);
        Assert.IsTrue(withTranslation.MainLyricsSize > withAll.MainLyricsSize);
    }

    [TestMethod]
    public void CalculateFixedRowLayout_LargerOverallSpacingShrinksPrimary()
    {
        var tight = LyricsLayoutHelper.CalculateFixedRowLayout(
            400, 64, 2, false, false, RatioTransliteration, RatioTranslation, 0.1, 0);
        var loose = LyricsLayoutHelper.CalculateFixedRowLayout(
            400, 64, 2, false, false, RatioTransliteration, RatioTranslation, 0.1, 1.5);

        Assert.IsTrue(loose.MainLyricsSize < tight.MainLyricsSize);
    }

    [TestMethod]
    public void CalculateFixedRowLayout_HigherTranslationRatioEnlargesTranslation()
    {
        var small = LyricsLayoutHelper.CalculateFixedRowLayout(
            400, 64, 2, false, true, RatioTransliteration, 0.5, 0.1, 0.5);
        var large = LyricsLayoutHelper.CalculateFixedRowLayout(
            400, 64, 2, false, true, RatioTransliteration, 1.0, 0.1, 0.5);

        Assert.IsTrue(large.TranslationSize > small.TranslationSize);
        Assert.IsTrue(large.MainLyricsSize < small.MainLyricsSize);
    }

    [TestMethod]
    public void CalculateFixedRowLayout_ClampsRowCountToOne()
    {
        var metrics = LyricsLayoutHelper.CalculateFixedRowLayout(
            400, 64, 0, false, false, RatioTransliteration, RatioTranslation, 0.1, 0.5);

        Assert.IsTrue(metrics.MainLyricsSize > 0);
        Assert.IsTrue(metrics.MainLyricsSize <= 64);
    }

    [TestMethod]
    public void EffectiveFactor_ContinuousMode_UsesPercentage()
    {
        var style = new LyricsStyleSettings
        {
            LayoutMode = LyricsLayoutMode.Continuous,
            PlayingLineTopOffset = 30
        };

        Assert.AreEqual(0.3, style.GetEffectivePlayingLineTopOffsetFactor(false), 0.0001);
    }

    [TestMethod]
    public void EffectiveFactor_FixedRows_UsesPlayingSlot()
    {
        var style = new LyricsStyleSettings
        {
            LayoutMode = LyricsLayoutMode.FixedRows,
            FixedRowCount = 2,
            FixedRowPlayingPosition = 1
        };

        Assert.AreEqual(2, style.GetEffectiveFixedRowCount(false));
        Assert.AreEqual(1, style.GetEffectiveFixedRowPlayingPosition(false));
        Assert.AreEqual(0.25, style.GetEffectivePlayingLineTopOffsetFactor(false), 0.0001);
    }

    [TestMethod]
    public void EffectiveCount_SwitchesToAuxiliaryValue_WhenLyricsHaveAuxiliary()
    {
        var style = new LyricsStyleSettings
        {
            LayoutMode = LyricsLayoutMode.FixedRows,
            FixedRowCount = 5,
            FixedRowCountWithAuxiliary = 1,
            FixedRowPlayingPosition = 3
        };

        Assert.AreEqual(5, style.GetEffectiveFixedRowCount(false));
        Assert.AreEqual(1, style.GetEffectiveFixedRowCount(true));

        // 播放行位置会跟随有效行数收窄
        Assert.AreEqual(1, style.GetEffectiveFixedRowPlayingPosition(true));
        Assert.AreEqual(0.5, style.GetEffectivePlayingLineTopOffsetFactor(true), 0.0001);
    }

    [TestMethod]
    public void PlayingPosition_ClampsToVisibleRows()
    {
        var style = new LyricsStyleSettings
        {
            LayoutMode = LyricsLayoutMode.FixedRows,
            FixedRowCount = 2,
            FixedRowCountWithAuxiliary = 2,
            FixedRowPlayingPosition = 5
        };

        Assert.AreEqual(2, style.GetEffectiveFixedRowPlayingPosition(false));
        Assert.AreEqual(0.75, style.GetEffectivePlayingLineTopOffsetFactor(false), 0.0001);
    }

    [TestMethod]
    public void FixedRows_IsDisabledByAutoWrap()
    {
        var style = new LyricsStyleSettings
        {
            LayoutMode = LyricsLayoutMode.FixedRows,
            FixedRowCount = 3,
            FixedRowPlayingPosition = 2
        };

        Assert.IsTrue(style.IsFixedRowLayout);
        Assert.IsTrue(style.CanUseFixedRowLayout);

        style.AutoWrap = true;

        Assert.AreEqual(LyricsLayoutMode.Continuous, style.LayoutMode);
        Assert.IsFalse(style.IsFixedRowLayout);
    }

    [TestMethod]
    public void FixedRows_IsDisabledByVerticalOrientation()
    {
        var style = new LyricsStyleSettings
        {
            LayoutMode = LyricsLayoutMode.FixedRows,
            FixedRowCount = 3,
            FixedRowPlayingPosition = 2
        };

        style.LyricsLayoutOrientation = LyricsLayoutOrientation.Vertical;

        Assert.AreEqual(LyricsLayoutMode.Continuous, style.LayoutMode);
        Assert.IsFalse(style.CanUseFixedRowLayout);
    }

    [TestMethod]
    public void SelectingFixedRows_TurnsOffAutoWrap()
    {
        var style = new LyricsStyleSettings
        {
            AutoWrap = true
        };

        style.LayoutMode = LyricsLayoutMode.FixedRows;

        Assert.IsFalse(style.AutoWrap);
        Assert.IsTrue(style.CanUseFixedRowLayout);
    }
}
