using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Helpers.Lyrics;
using BetterLyrics.Core.Helpers.Lyrics.MetadataParser;
using BetterLyrics.Core.Models.Lyrics;
using BetterLyrics.Core.Models.Settings;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class LyricsConverterTests
{
    [TestMethod]
    public void FormatTimestamps_UseExpectedPatterns()
    {
        Assert.AreEqual("01:05.001", LyricsConverter.FormatToLineTimestamp(65_001).Trim('[', ']'));
        Assert.AreEqual("[01:05.001]", LyricsConverter.FormatToLineTimestamp(65_001));
        Assert.AreEqual("03:15", LyricsConverter.FormatToMetadataTimestamp(195.5));
        Assert.AreEqual("<00:01.500>", LyricsConverter.FormatToSyllableTimestamp(1_500));
        Assert.AreEqual("<00:00.000>", LyricsConverter.FormatToSyllableTimestamp(null));
        Assert.AreEqual("00:03:15.500", LyricsConverter.FormatToTtmlTimestamp(195_500));
    }

    [TestMethod]
    public void ConvertLrc_WritesMetadataAndPlainLines()
    {
        var config = new LyricsSaveConfig
        {
            InSyllablesFormat = false,
            IncludeTranslation = false,
            IncludeTransliteration = false
        };
        var lyrics = new LyricsData(
        [
            new LyricsLine { StartMs = 1_000, EndMs = 3_000, PrimaryText = "Hello" }
        ]);

        var lrc = LyricsConverter.Convert(lyrics, "Song", "Artist", "Album", 195.5, config, LyricsFormat.Lrc, "酷狗音乐");

        Assert.IsNotNull(lrc);
        StringAssert.Contains(lrc, "[ti:Song]");
        StringAssert.Contains(lrc, "[ar:Artist]");
        StringAssert.Contains(lrc, "[al:Album]");
        StringAssert.Contains(lrc, "[length:03:15]");
        StringAssert.Contains(lrc, "[source:酷狗音乐]");
        StringAssert.Contains(lrc, "[00:01.000]Hello");
    }

    [TestMethod]
    public void ConvertLrc_SyllableFormatWritesWordTimestamps()
    {
        var config = new LyricsSaveConfig
        {
            InSyllablesFormat = true,
            IncludeTranslation = false,
            IncludeTransliteration = false
        };
        var line = new LyricsLine { StartMs = 1_000, EndMs = 2_000, PrimaryText = "Hello" };
        line.PrimarySyllables.Add(new BaseLyrics { StartMs = 1_000, EndMs = 1_500, Text = "Hel", StartIndex = 0 });
        line.PrimarySyllables.Add(new BaseLyrics { StartMs = 1_500, EndMs = 2_000, Text = "lo", StartIndex = 3 });

        var lrc = LyricsConverter.Convert(
            new LyricsData([line]), "Song", null, null, null, config, LyricsFormat.Lrc);

        Assert.IsNotNull(lrc);
        StringAssert.Contains(lrc, "[00:01.000]<00:01.000>Hel<00:01.500>lo<00:02.000>");
    }

    [TestMethod]
    public void ConvertLrc_EmptySyllablesFallsBackToPlainText()
    {
        var config = new LyricsSaveConfig
        {
            InSyllablesFormat = true,
            IncludeTranslation = false,
            IncludeTransliteration = false
        };
        var lyrics = new LyricsData(
        [
            new LyricsLine { StartMs = 1_000, EndMs = 2_000, PrimaryText = "Hello" }
        ]);

        var lrc = LyricsConverter.Convert(lyrics, "Song", null, null, null, config, LyricsFormat.Lrc);

        Assert.IsNotNull(lrc);
        StringAssert.Contains(lrc, "[00:01.000]Hello");
    }

    [TestMethod]
    public void ConvertLrc_InOneLineUsesSlashForTranslation()
    {
        var config = new LyricsSaveConfig
        {
            InSyllablesFormat = false,
            IncludeTranslation = true,
            IncludeTransliteration = false,
            InOneLine = true
        };
        var line = new LyricsLine
        {
            StartMs = 1_000,
            EndMs = 2_000,
            PrimaryText = "Hello",
            SecondaryText = "你好"
        };

        var lrc = LyricsConverter.Convert(
            new LyricsData([line]), null, null, null, null, config, LyricsFormat.Lrc);

        Assert.IsNotNull(lrc);
        StringAssert.Contains(lrc, "[00:01.000]Hello / [00:01.000]你好");
    }

    [TestMethod]
    public void ConvertLrc_SeparateLinesFormatPlacesTranslationOnItsOwnLine()
    {
        var config = new LyricsSaveConfig
        {
            InSyllablesFormat = false,
            IncludeTranslation = true,
            IncludeTransliteration = false,
            InOneLine = false
        };
        var line = new LyricsLine
        {
            StartMs = 1_000,
            EndMs = 2_000,
            PrimaryText = "Hello",
            SecondaryText = "你好"
        };

        var lrc = LyricsConverter.Convert(
            new LyricsData([line]), null, null, null, null, config, LyricsFormat.Lrc);

        Assert.IsNotNull(lrc);
        StringAssert.Contains(lrc, "[00:01.000]Hello" + Environment.NewLine + "[00:01.000]你好");
    }

    [TestMethod]
    public void ConvertTtml_ProducesMetadataParsableByTheMetadataParser()
    {
        var config = new LyricsSaveConfig
        {
            InSyllablesFormat = false,
            IncludeTranslation = true,
            IncludeTransliteration = false
        };
        var line = new LyricsLine
        {
            StartMs = 1_000,
            EndMs = 2_000,
            PrimaryText = "Hello",
            SecondaryText = "你好"
        };

        var ttml = LyricsConverter.Convert(
            new LyricsData([line]), "Song & Title", "Artist", "Album", 195.5,
            config, LyricsFormat.Ttml, "酷狗音乐");

        Assert.IsNotNull(ttml);
        StringAssert.Contains(ttml, "itunes:timing=\"Line\"");
        StringAssert.Contains(ttml, "<betterlyrics:meta key=\"source\" value=\"酷狗音乐\" />");
        StringAssert.Contains(ttml, "<span ttm:role=\"x-translation\">你好</span>");

        var metadata = LyricsMetadataParser.Parse(ttml, ".ttml");

        Assert.AreEqual("Song & Title", metadata.Title);
        Assert.AreEqual("Artist", metadata.Artist);
        Assert.AreEqual("Album", metadata.Album);
        Assert.AreEqual("3:15.500", metadata.Length);
    }

    [TestMethod]
    public void Convert_ReturnsNullForNullLyrics()
    {
        Assert.IsNull(LyricsConverter.Convert(null, null, null, null, null, new LyricsSaveConfig(),
            LyricsFormat.Lrc));
    }

    [TestMethod]
    public void UnsupportedFormat_ReturnsEmptyString()
    {
        var result = LyricsConverter.Convert(new LyricsData(), null, null, null, null, new LyricsSaveConfig(),
            LyricsFormat.Qrc);

        Assert.AreEqual("", result);
    }
}