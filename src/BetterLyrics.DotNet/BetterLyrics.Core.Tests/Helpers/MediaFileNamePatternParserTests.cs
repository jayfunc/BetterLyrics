using BetterLyrics.Core.Helpers;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class MediaFileNamePatternParserTests
{
    [TestMethod]
    public void Parse_ExtractsArtistTitleAndAlbum()
    {
        var result = MediaFileNamePatternParser.Parse(
            "Artist - Song - Album",
            "{Artist} - {Title} - {Album}");

        Assert.AreEqual("Artist", result.Artist);
        Assert.AreEqual("Song", result.Title);
        Assert.AreEqual("Album", result.Album);
    }

    [TestMethod]
    public void Parse_LastPlaceholderConsumesRemainingSeparators()
    {
        var result = MediaFileNamePatternParser.Parse(
            "Artist - Song - Remix",
            "{Artist} - {Title}");

        Assert.AreEqual("Artist", result.Artist);
        Assert.AreEqual("Song - Remix", result.Title);
    }

    [TestMethod]
    public void Parse_IsCaseInsensitive()
    {
        var result = MediaFileNamePatternParser.Parse(
            "artist - song",
            "{Artist} - {Title}");

        Assert.AreEqual("artist", result.Artist);
        Assert.AreEqual("song", result.Title);
    }

    [TestMethod]
    public void Parse_IgnoresUnknownPlaceholders()
    {
        var result = MediaFileNamePatternParser.Parse(
            "Artist - Song - 2024",
            "{Artist} - {Title} - {Year}");

        Assert.AreEqual("Artist", result.Artist);
        Assert.AreEqual("Song", result.Title);
        Assert.IsNull(result.Album);
    }

    [TestMethod]
    public void Parse_ReturnsNullsWhenPatternDoesNotMatch()
    {
        var result = MediaFileNamePatternParser.Parse("Song", "{Artist} - {Title}");

        Assert.IsNull(result.Artist);
        Assert.IsNull(result.Title);
        Assert.IsNull(result.Album);
    }

    [TestMethod]
    public void Parse_EmptyOrInvalidPatternReturnsNulls()
    {
        Assert.AreEqual((null, null, null), MediaFileNamePatternParser.Parse("Song", ""));
        Assert.AreEqual((null, null, null), MediaFileNamePatternParser.Parse("Song", "   "));
        Assert.AreEqual((null, null, null), MediaFileNamePatternParser.Parse("Song", null!));
    }

    [TestMethod]
    public void ToRegexPattern_AnchorsAndDeclaresNamedGroups()
    {
        var regex = MediaFileNamePatternParser.ToRegexPattern("{Artist} - {Title}");

        StringAssert.StartsWith(regex, "^");
        StringAssert.EndsWith(regex, "$");
        StringAssert.Contains(regex, "(?<Artist>.*?)");
        StringAssert.Contains(regex, "(?<Title>.*?)");
    }

    [TestMethod]
    public void ToRegexPattern_EscapesLiteralSegments()
    {
        var regex = MediaFileNamePatternParser.ToRegexPattern("[{Artist}].(mp3)");

        StringAssert.Contains(regex, "\\[");
        StringAssert.Contains(regex, "\\.");
        StringAssert.Contains(regex, "\\(mp3\\)");
    }

    [TestMethod]
    public void ToRegexPattern_EmptyPatternReturnsEmptyString()
    {
        Assert.AreEqual("", MediaFileNamePatternParser.ToRegexPattern(""));
        Assert.AreEqual("", MediaFileNamePatternParser.ToRegexPattern("   "));
    }
}