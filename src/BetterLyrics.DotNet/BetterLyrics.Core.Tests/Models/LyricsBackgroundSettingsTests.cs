using BetterLyrics.Core.Models.Settings;

namespace BetterLyrics.Core.Tests.Models;

[TestClass]
public sealed class LyricsBackgroundSettingsTests
{
    [TestMethod]
    public void NewSettings_DefaultToDisabledSnowAccumulation()
    {
        var settings = new LyricsBackgroundSettings();

        Assert.IsFalse(settings.IsSnowFlakeOverlayEnabled);
        Assert.IsFalse(settings.IsSnowAccumulationEnabled);
        Assert.IsTrue(settings.IsProgressBarSnowAccumulationEnabled);
        Assert.AreEqual(600, settings.SnowAccumulationMaxParticleCount);
        Assert.IsFalse(settings.IsSnowAccumulationOptionsEnabled);
    }

    [TestMethod]
    public void Clone_PreservesSnowAccumulationSettings()
    {
        var settings = new LyricsBackgroundSettings
        {
            IsSnowFlakeOverlayEnabled = true,
            IsSnowAccumulationEnabled = true,
            IsProgressBarSnowAccumulationEnabled = false,
            SnowAccumulationMaxParticleCount = 123
        };

        var clone = (LyricsBackgroundSettings)settings.Clone();

        Assert.IsTrue(clone.IsSnowFlakeOverlayEnabled);
        Assert.IsTrue(clone.IsSnowAccumulationEnabled);
        Assert.IsFalse(clone.IsProgressBarSnowAccumulationEnabled);
        Assert.AreEqual(123, clone.SnowAccumulationMaxParticleCount);
        Assert.IsTrue(clone.IsSnowAccumulationOptionsEnabled);
    }

    [TestMethod]
    public void AccumulationOptions_AreOnlyEnabledWhenSnowLayerAndAccumulationAreOn()
    {
        var settings = new LyricsBackgroundSettings
        {
            IsSnowFlakeOverlayEnabled = false,
            IsSnowAccumulationEnabled = true
        };
        Assert.IsFalse(settings.IsSnowAccumulationOptionsEnabled);

        settings.IsSnowFlakeOverlayEnabled = true;
        Assert.IsTrue(settings.IsSnowAccumulationOptionsEnabled);

        settings.IsSnowAccumulationEnabled = false;
        Assert.IsFalse(settings.IsSnowAccumulationOptionsEnabled);
    }

    [TestMethod]
    public void AccumulationToggles_NotifyComputedOptionsEnabledProperty()
    {
        var settings = new LyricsBackgroundSettings();
        var changedProperties = new List<string?>();
        settings.PropertyChanged += (_, args) => changedProperties.Add(args.PropertyName);

        settings.IsSnowFlakeOverlayEnabled = true;
        settings.IsSnowAccumulationEnabled = true;

        Assert.IsTrue(changedProperties.Contains(nameof(LyricsBackgroundSettings.IsSnowAccumulationOptionsEnabled)));
    }
}
