using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Extensions;
using BetterLyrics.Core.Helpers;

namespace BetterLyrics.Core.Tests.Extensions;

[TestClass]
public sealed class LyricsFormatExtensionsTests
{
    [TestMethod]
    public void ToFileExtension_MapsEveryFormat()
    {
        Assert.AreEqual(".lrc", LyricsFormat.Lrc.ToFileExtension());
        Assert.AreEqual(".qrc", LyricsFormat.Qrc.ToFileExtension());
        Assert.AreEqual(".krc", LyricsFormat.Krc.ToFileExtension());
        Assert.AreEqual(".eslrc", LyricsFormat.Eslrc.ToFileExtension());
        Assert.AreEqual(".ttml", LyricsFormat.Ttml.ToFileExtension());
        Assert.AreEqual(".*", LyricsFormat.NotSpecified.ToFileExtension());
    }

    [TestMethod]
    public void ToLyricsProvider_OnlyMapsLocalFileFormats()
    {
        Assert.AreEqual(LyricsProvider.LocalLrcFile, LyricsFormat.Lrc.ToLyricsProvider());
        Assert.AreEqual(LyricsProvider.LocalEslrcFile, LyricsFormat.Eslrc.ToLyricsProvider());
        Assert.AreEqual(LyricsProvider.LocalTtmlFile, LyricsFormat.Ttml.ToLyricsProvider());
        Assert.IsNull(LyricsFormat.Qrc.ToLyricsProvider());
        Assert.IsNull(LyricsFormat.Krc.ToLyricsProvider());
    }
}

[TestClass]
public sealed class LyricsProviderExtensionsTests
{
    [TestMethod]
    public void GetLyricsFormat_MapsKnownProviders()
    {
        Assert.AreEqual(LyricsFormat.Qrc, LyricsProvider.QQ.GetLyricsFormat());
        Assert.AreEqual(LyricsFormat.Krc, LyricsProvider.Kugou.GetLyricsFormat());
        Assert.AreEqual(LyricsFormat.Lrc, LyricsProvider.Netease.GetLyricsFormat());
        Assert.AreEqual(LyricsFormat.Ttml, LyricsProvider.AmllTtmlDb.GetLyricsFormat());
        Assert.AreEqual(LyricsFormat.Eslrc, LyricsProvider.LocalEslrcFile.GetLyricsFormat());
        Assert.AreEqual(LyricsFormat.NotSpecified, LyricsProvider.LibreTranslate.GetLyricsFormat());
    }

    [TestMethod]
    public void LocalAndCacheableFlags_AreConsistent()
    {
        Assert.IsTrue(LyricsProvider.LocalMusicFile.IsLocal());
        Assert.IsTrue(LyricsProvider.LocalLrcFile.IsLocal());
        Assert.IsTrue(LyricsProvider.LocalEslrcFile.IsLocal());
        Assert.IsTrue(LyricsProvider.LocalTtmlFile.IsLocal());

        Assert.IsFalse(LyricsProvider.QQ.IsLocal());
        Assert.IsTrue(LyricsProvider.QQ.IsCacheable());
        Assert.IsFalse(LyricsProvider.LocalLrcFile.IsCacheable());
    }

    [TestMethod]
    public void PluginProvider_IsDetectedByNumericRange()
    {
        Assert.IsFalse(LyricsProvider.BetterLyrics.IsPlugin());
        Assert.IsTrue(((LyricsProvider)1000).IsPlugin());
    }

    [TestMethod]
    public void InternalProviders_AreDetected()
    {
        Assert.IsTrue(LyricsProvider.BetterLyrics.IsInternal());
        Assert.IsTrue(LyricsProvider.LibreTranslate.IsInternal());
        Assert.IsFalse(LyricsProvider.QQ.IsInternal());
    }
}

[TestClass]
public sealed class EnumExtensionsTests
{
    [TestMethod]
    public void GetNext_WrapsAroundEnumValues()
    {
        Assert.AreEqual(EasingType.SmoothStep, EasingType.Linear.GetNext());
        Assert.AreEqual(EasingType.Linear, EasingType.Spring.GetNext());
    }

    [TestMethod]
    public void GetNext_UnknownValueFallsBackToFirstValue()
    {
        Assert.AreEqual(EasingType.Linear, ((EasingType)999).GetNext());
    }
}