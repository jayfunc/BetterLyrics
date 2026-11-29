using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Helpers.Lyrics;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class LyricsGapHelperTests
{
    [TestMethod]
    public void FindGaps_NullOrEmptyInput_ReturnsEmpty()
    {
        Assert.AreEqual(0, LyricsGapHelper.FindGaps(null).Count);
        Assert.AreEqual(0, LyricsGapHelper.FindGaps([]).Count);
    }

    [TestMethod]
    public void FindGaps_DetectsGapBetweenLyricLines()
    {
        var gaps = LyricsGapHelper.FindGaps(
        [
            new LyricsGapLine(0, 10_000, false),
            new LyricsGapLine(15_000, 17_000, false)
        ]);

        Assert.AreEqual(1, gaps.Count);
        Assert.AreEqual(10_000, gaps[0].StartMs);
        Assert.AreEqual(15_000, gaps[0].EndMs);
        Assert.AreEqual(5_000, gaps[0].DurationMs);
        Assert.AreEqual(-1, gaps[0].MarkerLineIndex);
        Assert.AreEqual(0, gaps[0].PreviousLineIndex);
        Assert.AreEqual(1, gaps[0].NextLineIndex);
    }

    [TestMethod]
    public void FindGaps_IncludesIntroButNotOutro()
    {
        var gaps = LyricsGapHelper.FindGaps(
        [
            new LyricsGapLine(5_000, 6_000, false),
            new LyricsGapLine(10_000, 11_000, false)
        ]);

        Assert.AreEqual(2, gaps.Count);
        Assert.AreEqual(0, gaps[0].StartMs);
        Assert.AreEqual(5_000, gaps[0].EndMs);
        Assert.AreEqual(-1, gaps[0].PreviousLineIndex);
        Assert.AreEqual(0, gaps[0].NextLineIndex);

        Assert.AreEqual(6_000, gaps[1].StartMs);
        Assert.AreEqual(10_000, gaps[1].EndMs);
    }

    [TestMethod]
    public void FindGaps_FiltersGapsShorterThanMinimum()
    {
        var lines = new[]
        {
            new LyricsGapLine(0, 12_000, false),
            new LyricsGapLine(12_500, 14_000, false)
        };

        Assert.AreEqual(0, LyricsGapHelper.FindGaps(lines, minimumDurationMs: 1_000).Count);
        Assert.AreEqual(1, LyricsGapHelper.FindGaps(lines, minimumDurationMs: 500).Count);
    }

    [TestMethod]
    public void FindGaps_UsesEmptyLineAsMarker()
    {
        var gaps = LyricsGapHelper.FindGaps(
        [
            new LyricsGapLine(0, 12_000, false),
            new LyricsGapLine(12_000, 15_000, true),
            new LyricsGapLine(15_000, 17_000, false)
        ]);

        Assert.AreEqual(1, gaps.Count);
        Assert.AreEqual(1, gaps[0].MarkerLineIndex);
        Assert.AreEqual(0, gaps[0].PreviousLineIndex);
        Assert.AreEqual(2, gaps[0].NextLineIndex);
    }

    [TestMethod]
    public void FindGaps_EmptyLineNotCoveringTheGapIsNotAMarker()
    {
        var gaps = LyricsGapHelper.FindGaps(
        [
            new LyricsGapLine(0, 12_000, false),
            new LyricsGapLine(12_000, 13_000, true),
            new LyricsGapLine(15_000, 17_000, false)
        ]);

        Assert.AreEqual(1, gaps.Count);
        Assert.AreEqual(-1, gaps[0].MarkerLineIndex);
    }

    [TestMethod]
    public void FindGaps_MergesOverlappingLines()
    {
        var gaps = LyricsGapHelper.FindGaps(
        [
            new LyricsGapLine(0, 14_000, false),
            new LyricsGapLine(12_000, 16_000, false),
            new LyricsGapLine(20_000, 22_000, false)
        ]);

        Assert.AreEqual(1, gaps.Count);
        Assert.AreEqual(16_000, gaps[0].StartMs);
        Assert.AreEqual(20_000, gaps[0].EndMs);
    }

    [TestMethod]
    public void FindGaps_LineWithoutEndTimeDoesNotCoverElapsedTime()
    {
        var gaps = LyricsGapHelper.FindGaps(
        [
            new LyricsGapLine(10_000, null, false),
            new LyricsGapLine(20_000, 21_000, false)
        ]);

        Assert.AreEqual(1, gaps.Count);
        Assert.AreEqual(0, gaps[0].StartMs);
        Assert.AreEqual(20_000, gaps[0].EndMs);
        Assert.AreEqual(-1, gaps[0].PreviousLineIndex);
        Assert.AreEqual(1, gaps[0].NextLineIndex);
    }

    [TestMethod]
    public void FindGapAt_ReturnsContainingGap()
    {
        var gaps = new List<LyricsGapSegment>
        {
            new(1_000, 2_000, -1, 0, 1),
            new(5_000, 7_000, -1, 1, 2)
        };

        Assert.AreEqual(gaps[1], LyricsGapHelper.FindGapAt(gaps, 5_000));
        Assert.IsNull(LyricsGapHelper.FindGapAt(gaps, 7_000));
        Assert.IsNull(LyricsGapHelper.FindGapAt(gaps, 3_000));
        Assert.IsNull(LyricsGapHelper.FindGapAt(null, 1_000));
    }
}