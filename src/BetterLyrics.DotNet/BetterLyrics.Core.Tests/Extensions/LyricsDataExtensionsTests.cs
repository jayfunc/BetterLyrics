using BetterLyrics.Core.Extensions;
using BetterLyrics.Core.Models.Lyrics;

namespace BetterLyrics.Core.Tests.Extensions;

[TestClass]
public sealed class LyricsDataExtensionsTests
{
    [TestMethod]
    public void SetTranslatedText_MatchesLinesWithinTolerance()
    {
        var original = new LyricsData(
        [
            new LyricsLine { StartMs = 1_000, PrimaryText = "Hello" },
            new LyricsLine { StartMs = 2_100, PrimaryText = "World" }
        ]);
        var translation = new LyricsData(
        [
            new LyricsLine { StartMs = 1_030, PrimaryText = "你好" },
            new LyricsLine { StartMs = 2_300, PrimaryText = "世界" }
        ]);

        original.SetTranslatedText(translation, toleranceMs: 50);

        Assert.AreEqual("你好", original.LyricsLines[0].SecondaryText);
        Assert.AreEqual("", original.LyricsLines[1].SecondaryText);
    }

    [TestMethod]
    public void SetPhoneticText_MatchesLinesWithinTolerance()
    {
        var original = new LyricsData(
        [
            new LyricsLine { StartMs = 1_000, PrimaryText = "你好" },
            new LyricsLine { StartMs = 2_000, PrimaryText = "世界" }
        ]);
        var phonetic = new LyricsData(
        [
            new LyricsLine { StartMs = 1_000, PrimaryText = "ni hao" }
        ]);

        original.SetPhoneticText(phonetic, toleranceMs: 50);

        Assert.AreEqual("ni hao", original.LyricsLines[0].TertiaryText);
        Assert.AreEqual("", original.LyricsLines[1].TertiaryText);
    }

    [TestMethod]
    public void SetTranslation_AssignsLinesInOrderAndPadsMissingOnes()
    {
        var lyrics = new LyricsData(
        [
            new LyricsLine { StartMs = 1_000, PrimaryText = "One" },
            new LyricsLine { StartMs = 2_000, PrimaryText = "Two" },
            new LyricsLine { StartMs = 3_000, PrimaryText = "Three" }
        ]);

        lyrics.SetTranslation("一\n二");

        Assert.AreEqual("一", lyrics.LyricsLines[0].SecondaryText);
        Assert.AreEqual("二", lyrics.LyricsLines[1].SecondaryText);
        Assert.AreEqual("", lyrics.LyricsLines[2].SecondaryText);
    }

    [TestMethod]
    public void SetTransliteration_AssignsLinesInOrderAndPadsMissingOnes()
    {
        var lyrics = new LyricsData(
        [
            new LyricsLine { StartMs = 1_000, PrimaryText = "One" },
            new LyricsLine { StartMs = 2_000, PrimaryText = "Two" }
        ]);

        lyrics.SetTransliteration("wan\ntu\nthree");

        Assert.AreEqual("wan", lyrics.LyricsLines[0].TertiaryText);
        Assert.AreEqual("tu", lyrics.LyricsLines[1].TertiaryText);
    }

    [TestMethod]
    public void GetLyricsLine_ReturnsThePrecedingLineForTheGivenTime()
    {
        var lyrics = new LyricsData(
        [
            new LyricsLine { StartMs = 1_000, PrimaryText = "One" },
            new LyricsLine { StartMs = 2_000, PrimaryText = "Two" }
        ]);

        Assert.IsNull(lyrics.GetLyricsLine(0.5));
        Assert.AreEqual("One", lyrics.GetLyricsLine(1.5)?.PrimaryText);
        Assert.AreEqual("One", lyrics.GetLyricsLine(1.999)?.PrimaryText);
        Assert.AreEqual("Two", lyrics.GetLyricsLine(2.0)?.PrimaryText);
        Assert.AreEqual("Two", lyrics.GetLyricsLine(10.0)?.PrimaryText);
    }

    [TestMethod]
    public void IsWordByWord_RequiresRealSyllableInfo()
    {
        var lyrics = new LyricsData(
        [
            new LyricsLine { PrimaryText = "Line", IsPrimaryHasRealSyllableInfo = false },
            new LyricsLine { PrimaryText = "Word", IsPrimaryHasRealSyllableInfo = true }
        ]);

        Assert.IsTrue(lyrics.IsWordByWord);
        Assert.AreEqual("Line\nWord", lyrics.WrappedPrimaryText);
    }
}