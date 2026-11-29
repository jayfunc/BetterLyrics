using BetterLyrics.Core.Helpers.Lyrics;
using BetterLyrics.Core.Models.Lyrics;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class LyricsSynchronizerTests
{
    [TestMethod]
    public void EmptyList_ReturnsZero()
    {
        var synchronizer = new LyricsSynchronizer();

        Assert.AreEqual(0, synchronizer.GetCurrentLineIndex(1_000, null));
        Assert.AreEqual(0, synchronizer.GetCurrentLineIndex(1_000, []));
    }

    [TestMethod]
    public void ReturnsLineContainingCurrentTime()
    {
        var synchronizer = new LyricsSynchronizer();
        var lines = new List<BaseRenderLyricsLine>
        {
            CreateLine(1_000),
            CreateLine(2_000),
            CreateLine(3_000)
        };

        Assert.AreEqual(0, synchronizer.GetCurrentLineIndex(1_500, lines));
        Assert.AreEqual(1, synchronizer.GetCurrentLineIndex(2_000, lines));
        Assert.AreEqual(2, synchronizer.GetCurrentLineIndex(3_500, lines));
    }

    [TestMethod]
    public void BeforeFirstLine_ReturnsFirstLine()
    {
        var synchronizer = new LyricsSynchronizer();
        var lines = new List<BaseRenderLyricsLine> { CreateLine(1_000), CreateLine(2_000) };

        Assert.AreEqual(0, synchronizer.GetCurrentLineIndex(0, lines));
    }

    [TestMethod]
    public void AfterLastLine_KeepsLastLine()
    {
        var synchronizer = new LyricsSynchronizer();
        var lines = new List<BaseRenderLyricsLine> { CreateLine(1_000), CreateLine(2_000) };

        Assert.AreEqual(1, synchronizer.GetCurrentLineIndex(60_000, lines));
    }

    [TestMethod]
    public void Reset_RecomputesFromTheStart()
    {
        var synchronizer = new LyricsSynchronizer();
        var lines = new List<BaseRenderLyricsLine>
        {
            CreateLine(1_000),
            CreateLine(2_000),
            CreateLine(3_000)
        };

        Assert.AreEqual(2, synchronizer.GetCurrentLineIndex(3_500, lines));
        synchronizer.Reset();
        Assert.AreEqual(0, synchronizer.GetCurrentLineIndex(1_500, lines));
    }

    [TestMethod]
    public void WhenNoPrimaryLaneLineMatches_FallsBackToLowestLane()
    {
        var synchronizer = new LyricsSynchronizer();
        var lines = new List<BaseRenderLyricsLine>
        {
            CreateLine(0),
            CreateLine(5_000, lane: 1),
            CreateLine(6_000)
        };

        Assert.AreEqual(1, synchronizer.GetCurrentLineIndex(5_500, lines));
    }

    private static BaseRenderLyricsLine CreateLine(int startMs, int lane = 0)
    {
        return new BaseRenderLyricsLine(new LyricsLine
        {
            StartMs = startMs,
            EndMs = startMs + 1_000,
            PrimaryText = "line"
        })
        {
            LaneIndex = lane
        };
    }
}