using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Extensions;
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
        // 纯 LRC 行的 EndMs 保留整句时间窗（最后一句取曲尾），伪音节会收敛到估算内容窗口
        Assert.AreEqual(10_000, second.EndMs);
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

    [TestMethod]
    public async Task ParseLrc_PositiveEmbeddedOffset_AdvancesLyrics()
    {
        var result = await _parser.ParseAsync(new LyricsCacheItem
        {
            Provider = LyricsProvider.Netease,
            Duration = 10,
            Raw = "[offset:500]\n[00:02.00]First line\n[00:04.00]Second line"
        }, CancellationToken.None);

        var first = result.LyricsLines[0];
        Assert.AreEqual(1_500, first.StartMs);
        Assert.AreEqual(3_500, first.EndMs);
        Assert.AreEqual(1_500, first.PrimarySyllables[0].StartMs);
        Assert.AreEqual(3_500, first.PrimarySyllables[^1].EndMs);

        var second = result.LyricsLines[1];
        Assert.AreEqual(3_500, second.StartMs);
        Assert.AreEqual(9_500, second.EndMs);
    }

    [TestMethod]
    public async Task ParseLrc_NegativeEmbeddedOffset_DelaysLyrics()
    {
        var result = await _parser.ParseAsync(new LyricsCacheItem
        {
            Provider = LyricsProvider.Netease,
            Duration = 5,
            Raw = "[offset:-500]\n[00:01.00]Hello"
        }, CancellationToken.None);

        var line = result.LyricsLines.Single();
        Assert.AreEqual(1_500, line.StartMs);
        Assert.AreEqual(5_500, line.EndMs);
        Assert.AreEqual(1_500, line.PrimarySyllables[0].StartMs);
    }

    [TestMethod]
    public async Task ParseLrc_EmbeddedOffset_ShiftsWordTimingsAndSiblingTracks()
    {
        TranslationSettings.IsTranslationEnabled = true;
        TranslationSettings.SelectedTargetLanguageCode = "zh";

        var result = await _parser.ParseAsync(new LyricsCacheItem
        {
            Provider = LyricsProvider.Netease,
            Duration = 10,
            Raw = "[offset:200]\n[00:01.00]Hello\n[00:01.00]你好\n[00:04.00]World\n[00:04.00]世界"
        }, CancellationToken.None);

        Assert.AreEqual(2, _parser.LyricsDataArr.Count);
        Assert.AreEqual(800, _parser.LyricsDataArr[0].LyricsLines[0].StartMs);
        Assert.AreEqual(800, _parser.LyricsDataArr[1].LyricsLines[0].StartMs);
        Assert.AreEqual("你好", result.LyricsLines[0].SecondaryText);
        Assert.AreEqual("世界", result.LyricsLines[1].SecondaryText);

        _parser = new LyricsContentParser();
        var wordTimed = await _parser.ParseAsync(new LyricsCacheItem
        {
            Provider = LyricsProvider.Netease,
            Duration = 5,
            Raw = "[offset:200]\n<00:01.00>Hel<00:01.50>lo"
        }, CancellationToken.None);

        var line = wordTimed.LyricsLines.Single();
        Assert.IsTrue(line.IsPrimaryHasRealSyllableInfo);
        Assert.AreEqual(800, line.StartMs);
        Assert.AreEqual(2_300, line.EndMs);
        Assert.AreEqual(800, line.PrimarySyllables[0].StartMs);
        Assert.AreEqual(1_300, line.PrimarySyllables[0].EndMs);
        Assert.AreEqual(1_300, line.PrimarySyllables[1].StartMs);
        Assert.AreEqual(2_300, line.PrimarySyllables[1].EndMs);
    }

    [TestMethod]
    public async Task ParseTtml_LyricOffset_DelaysLyrics()
    {
        const string raw = """
            <tt xmlns="http://www.w3.org/ns/ttml"
                xmlns:ttm="http://www.w3.org/ns/ttml#metadata"
                xml:lang="en">
              <head>
                <iTunesMetadata xmlns="http://music.apple.com/lyric-ttml-internal">
                  <audio lyricOffset="0.500" role="spatial"/>
                </iTunesMetadata>
              </head>
              <body>
                <div>
                  <p begin="0:00:01.000" end="0:00:02.000">Hello</p>
                </div>
              </body>
            </tt>
            """;

        var result = await _parser.ParseAsync(new LyricsCacheItem
        {
            Provider = LyricsProvider.AppleMusic,
            Raw = raw
        }, CancellationToken.None);

        var line = result.LyricsLines.Single();
        Assert.AreEqual(1_500, line.StartMs);
        Assert.AreEqual(2_500, line.EndMs);
        Assert.AreEqual(1_500, line.PrimarySyllables[0].StartMs);
    }

    [TestMethod]
    public async Task ParseTtml_NegativeLyricOffset_AdvancesLyrics()
    {
        const string raw = """
            <tt xmlns="http://www.w3.org/ns/ttml"
                xmlns:ttm="http://www.w3.org/ns/ttml#metadata"
                xml:lang="en">
              <head>
                <iTunesMetadata xmlns="http://music.apple.com/lyric-ttml-internal">
                  <audio lyricOffset="-0.200" role="spatial"/>
                </iTunesMetadata>
              </head>
              <body>
                <div>
                  <p begin="0:00:01.000" end="0:00:02.000">Hello</p>
                </div>
              </body>
            </tt>
            """;

        var result = await _parser.ParseAsync(new LyricsCacheItem
        {
            Provider = LyricsProvider.AppleMusic,
            Raw = raw
        }, CancellationToken.None);

        var line = result.LyricsLines.Single();
        Assert.AreEqual(800, line.StartMs);
        Assert.AreEqual(1_800, line.EndMs);
    }

    [TestMethod]
    public async Task ParseLrc_EmbeddedOffset_LeavesSharedPlaceholderUntouched()
    {
        var placeholder = LyricsDataExtensions.NotFoundPlaceholder.LyricsLines[0];
        var originalStart = placeholder.StartMs;
        var originalEnd = placeholder.EndMs;

        var result = await _parser.ParseAsync(new LyricsCacheItem
        {
            Provider = LyricsProvider.Netease,
            Raw = "[offset:500]"
        }, CancellationToken.None);

        Assert.AreEqual("LyricsNotFound", result.LyricsLines[0].PrimaryText);
        Assert.AreEqual(originalStart, placeholder.StartMs);
        Assert.AreEqual(originalEnd, placeholder.EndMs);
    }

    [TestMethod]
    public async Task ParseLrc_KeepsNormalHeuristicSyllableWindow()
    {
        var result = await _parser.ParseAsync(new LyricsCacheItem
        {
            Provider = LyricsProvider.Netease,
            Duration = 10,
            Raw = "[00:01.00]短句\n[00:04.00]下一句"
        }, CancellationToken.None);

        var first = result.LyricsLines[0];
        Assert.AreEqual(1_000, first.StartMs);
        Assert.AreEqual(4_000, first.EndMs);
        Assert.AreEqual(4_000, first.PrimarySyllables[^1].EndMs);
    }

    [TestMethod]
    public async Task ParseLrc_ClampsInflatedGapHeuristicSyllables()
    {
        var result = await _parser.ParseAsync(new LyricsCacheItem
        {
            Provider = LyricsProvider.Netease,
            Duration = 40,
            Raw = "[00:02.00]这是一句会拖很久的歌词\n[00:20.00]下一句"
        }, CancellationToken.None);

        var first = result.LyricsLines[0];
        Assert.AreEqual("这是一句会拖很久的歌词", first.PrimaryText);
        Assert.AreEqual(11, first.PrimarySyllables.Count);
        // 行窗口保持到下一句，不被伪音节收敛影响
        Assert.AreEqual(20_000, first.EndMs);
        // 11 个汉字 * 260ms = 2860ms
        Assert.AreEqual(2_000, first.PrimarySyllables[0].StartMs);
        Assert.AreEqual(4_860, first.PrimarySyllables[^1].EndMs);
    }

    [TestMethod]
    public async Task ParseLrc_LastLineHeuristicSyllablesClampedByMaxEstimate()
    {
        var longText = new string('歌', 40);
        var result = await _parser.ParseAsync(new LyricsCacheItem
        {
            Provider = LyricsProvider.Netease,
            Duration = 120,
            Raw = $"[00:05.00]{longText}"
        }, CancellationToken.None);

        var line = result.LyricsLines.Single();
        // 行窗口仍是整首歌，但伪音节只覆盖 9000ms 上限
        Assert.AreEqual(120_000, line.EndMs);
        Assert.AreEqual(40, line.PrimarySyllables.Count);
        Assert.AreEqual(5_000, line.PrimarySyllables[0].StartMs);
        Assert.AreEqual(14_000, line.PrimarySyllables[^1].EndMs);
    }
}
