using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Helpers.Lyrics.ContentParser;
using BetterLyrics.Core.Models.Entities;
using BetterLyrics.Core.Models.Settings;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class LyricsContentParserTests
{
    private LyricsContentParser _parser = null!;

    private static TranslationSettings TranslationSettings =>
        TestBootstrap.Settings.AppSettings.TranslationSettings;

    [TestInitialize]
    public void Setup()
    {
        TranslationSettings.IsTranslationEnabled = false;
        TranslationSettings.IsLibreTranslateEnabled = false;
        TranslationSettings.SelectedTargetLanguageCode = "en";
        TranslationSettings.IsMandarinRomanizationEnabled = false;
        TranslationSettings.IsCantoneseRomanizationEnabled = false;
        TranslationSettings.IsJapaneseRomanizationEnabled = false;
        TranslationSettings.IsKoreanRomanizationEnabled = false;
        TranslationSettings.ChineseConversion = ChineseConversion.Unspecified;
        TranslationSettings.IsFilterEnabled = false;

        _parser = new LyricsContentParser();
    }

    [TestMethod]
    public async Task ParseLrc_BuildsLinesAndGeneratesSyllables()
    {
        var result = await _parser.ParseAsync(new LyricsCacheItem
        {
            Provider = LyricsProvider.Netease,
            Duration = 10,
            Raw = "[00:01.00]First line\n[00:03.50]Second line"
        }, CancellationToken.None);

        Assert.AreEqual(2, result.LyricsLines.Count);

        var first = result.LyricsLines[0];
        Assert.AreEqual(1_000, first.StartMs);
        Assert.AreEqual(3_500, first.EndMs);
        Assert.AreEqual("First line", first.PrimaryText);
        Assert.IsFalse(first.IsPrimaryHasRealSyllableInfo);
        Assert.AreEqual("First line".Length, first.PrimarySyllables.Count);
        Assert.AreEqual(1_000, first.PrimarySyllables[0].StartMs);
        Assert.AreEqual(3_500, first.PrimarySyllables[^1].EndMs);

        var second = result.LyricsLines[1];
        Assert.AreEqual(3_500, second.StartMs);
        // Syllable durations are distributed with integer division, so the last
        // line can end a few milliseconds before the reported track duration.
        Assert.AreEqual(9_990, second.EndMs);
    }

    [TestMethod]
    public async Task ParseLrc_KeepsRealSyllableTimings()
    {
        var result = await _parser.ParseAsync(new LyricsCacheItem
        {
            Provider = LyricsProvider.Netease,
            Duration = 5,
            Raw = "<00:01.00>Hel<00:01.50>lo"
        }, CancellationToken.None);

        var line = result.LyricsLines.Single();
        Assert.AreEqual("Hello", line.PrimaryText);
        Assert.IsTrue(line.IsPrimaryHasRealSyllableInfo);
        Assert.AreEqual(2, line.PrimarySyllables.Count);
        Assert.AreEqual(1_000, line.PrimarySyllables[0].StartMs);
        Assert.AreEqual(1_500, line.PrimarySyllables[0].EndMs);
        Assert.AreEqual(2_500, line.PrimarySyllables[1].EndMs);
        Assert.AreEqual(2_500, line.EndMs);
    }

    [TestMethod]
    public async Task ParseLrc_DropsExtraLanguageTracksWhenTranslationIsDisabled()
    {
        var result = await _parser.ParseAsync(new LyricsCacheItem
        {
            Provider = LyricsProvider.Netease,
            Duration = 10,
            Raw = "[00:01.00]Hello\n[00:01.00]你好\n[00:02.00]World\n[00:02.00]世界"
        }, CancellationToken.None);

        Assert.AreEqual(1, _parser.LyricsDataArr.Count);
        Assert.AreEqual(2, result.LyricsLines.Count);
        Assert.AreEqual("Hello", result.LyricsLines[0].PrimaryText);
        Assert.AreEqual("World", result.LyricsLines[1].PrimaryText);
    }

    [TestMethod]
    public async Task ParseTtml_AppliesTranslationTrackOnMatchingTimestamps()
    {
        TranslationSettings.IsTranslationEnabled = true;
        TranslationSettings.SelectedTargetLanguageCode = "zh";

        const string raw = """
            <tt xmlns="http://www.w3.org/ns/ttml"
                xmlns:ttm="http://www.w3.org/ns/ttml#metadata"
                xml:lang="en">
              <body>
                <div>
                  <p begin="0:00:01.000" end="0:00:02.000">Hello<span ttm:role="x-translation" xml:lang="zh">你好</span></p>
                </div>
              </body>
            </tt>
            """;

        var result = await _parser.ParseAsync(new LyricsCacheItem
        {
            Provider = LyricsProvider.AmllTtmlDb,
            Raw = raw
        }, CancellationToken.None);

        Assert.AreEqual(2, _parser.LyricsDataArr.Count);
        Assert.AreEqual(1, result.LyricsLines.Count);
        Assert.AreEqual("Hello", result.LyricsLines[0].PrimaryText);
        Assert.AreEqual("你好", result.LyricsLines[0].SecondaryText);
        Assert.AreEqual(1_000, result.LyricsLines[0].StartMs);
        Assert.AreEqual(2_000, result.LyricsLines[0].EndMs);
    }

    [TestMethod]
    public async Task ParseAsync_EmptyRaw_ReturnsNotFoundPlaceholder()
    {
        var result = await _parser.ParseAsync(new LyricsCacheItem
        {
            Provider = LyricsProvider.Netease,
            Raw = ""
        }, CancellationToken.None);

        Assert.AreEqual(1, result.LyricsLines.Count);
        Assert.AreEqual("LyricsNotFound", result.LyricsLines[0].PrimaryText);
    }

    [TestMethod]
    public async Task ParseAsync_NullResult_ReturnsNotFoundPlaceholder()
    {
        var result = await _parser.ParseAsync(null, CancellationToken.None);

        Assert.AreEqual(1, result.LyricsLines.Count);
        Assert.AreEqual("LyricsNotFound", result.LyricsLines[0].PrimaryText);
    }

    [TestMethod]
    public async Task ParseAsync_InvalidTtml_FallsBackToPlaceholder()
    {
        var result = await _parser.ParseAsync(new LyricsCacheItem
        {
            Provider = LyricsProvider.AmllTtmlDb,
            Raw = "<tt xmlns=\"http://www.w3.org/ns/ttml\"><body><div><p begin=\"bad\""
        }, CancellationToken.None);

        Assert.AreEqual(1, result.LyricsLines.Count);
        Assert.AreEqual("LyricsNotFound", result.LyricsLines[0].PrimaryText);
    }
}