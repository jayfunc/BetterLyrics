using BetterLyrics.Core.Helpers.Widget;
using BetterLyrics.Core.Models.Lyrics;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class WidgetLyricsResolverTests
{
    private static LyricsLine Line(int startMs, string text = "text") => new() { StartMs = startMs, PrimaryText = text };

    [TestMethod]
    public void Resolve_ReturnsMinusOne_ForEmptyOrNull()
    {
        Assert.AreEqual((-1, -1, -1), WidgetLyricsResolver.Resolve(null, 0));
        Assert.AreEqual((-1, -1, -1), WidgetLyricsResolver.Resolve([], 1000));
    }

    [TestMethod]
    public void Resolve_ReturnsFirstLine_WhenBeforeFirstTimestamp()
    {
        var lines = new[] { Line(2000, "a"), Line(4000, "b") };

        Assert.AreEqual((-1, 0, 1), WidgetLyricsResolver.Resolve(lines, 0));
    }

    [TestMethod]
    public void Resolve_ReturnsPreviousCurrentAndNext_WithinLine()
    {
        var lines = new[] { Line(1000, "a"), Line(3000, "b"), Line(5000, "c") };

        Assert.AreEqual((0, 1, 2), WidgetLyricsResolver.Resolve(lines, 3200));
    }

    [TestMethod]
    public void Resolve_ReturnsExactLine_AtBoundary()
    {
        var lines = new[] { Line(1000, "a"), Line(3000, "b") };

        Assert.AreEqual((-1, 0, 1), WidgetLyricsResolver.Resolve(lines, 1000));
    }

    [TestMethod]
    public void Resolve_SkipsEmptyLines()
    {
        var lines = new[] { Line(1000, "a"), Line(2000, ""), Line(3000, "  "), Line(4000, "d") };

        Assert.AreEqual((-1, 0, 3), WidgetLyricsResolver.Resolve(lines, 1500));
    }

    [TestMethod]
    public void Resolve_LastLine_HasNoNext()
    {
        var lines = new[] { Line(1000, "a"), Line(2000, "b") };

        Assert.AreEqual((0, 1, -1), WidgetLyricsResolver.Resolve(lines, 9999));
    }

    [TestMethod]
    public void Resolve_SkipsLeadingTitleAndInfoLines()
    {
        var lines = new[]
        {
            Line(0, "爱情闯进门（《爱情闯进门》偶像剧主题曲）- BY2"),
            Line(0, "词：刘永辉/张研宁"),
            Line(12000, "第一句歌词"),
            Line(14000, "第二句歌词"),
        };

        Assert.AreEqual((-1, 2, 3), WidgetLyricsResolver.Resolve(lines, 12300, "爱情闯进门", "BY2"));
    }

    [TestMethod]
    public void Resolve_KeepsTitleRepeatedLater()
    {
        var lines = new[]
        {
            Line(0, "Song - Artist"),
            Line(1000, "first"),
            Line(2000, "Song"),
            Line(3000, "third"),
        };

        Assert.AreEqual((1, 2, 3), WidgetLyricsResolver.Resolve(lines, 2100, "Song", "Artist"));
    }

    [TestMethod]
    public void Resolve_UnsyncedLyrics_StartsFromFirstLine()
    {
        var lines = new[] { Line(0, "a"), Line(0, "b"), Line(0, "c") };

        Assert.AreEqual((-1, 0, 1), WidgetLyricsResolver.Resolve(lines, 5000));
    }

    [TestMethod]
    public void ResolveWindow_ReturnsTwoContextLinesEachSide()
    {
        var lines = new[] { Line(1000, "a"), Line(2000, "b"), Line(3000, "c"), Line(4000, "d"), Line(5000, "e") };

        var context = WidgetLyricsResolver.ResolveWindow(lines, 3200, 2, 2);

        Assert.AreEqual(2, context.CurrentIndex);
        CollectionAssert.AreEqual(new[] { 1, 0 }, context.PreviousIndexes.ToArray());
        CollectionAssert.AreEqual(new[] { 3, 4 }, context.NextIndexes.ToArray());
    }

    [TestMethod]
    public void ResolveWindow_ClampsAtEdges()
    {
        var lines = new[] { Line(1000, "a"), Line(2000, "b"), Line(3000, "c") };

        var start = WidgetLyricsResolver.ResolveWindow(lines, 0, 2, 2);
        Assert.AreEqual(0, start.CurrentIndex);
        Assert.AreEqual(0, start.PreviousIndexes.Count);
        CollectionAssert.AreEqual(new[] { 1, 2 }, start.NextIndexes.ToArray());

        var end = WidgetLyricsResolver.ResolveWindow(lines, 9999, 2, 2);
        Assert.AreEqual(2, end.CurrentIndex);
        CollectionAssert.AreEqual(new[] { 1, 0 }, end.PreviousIndexes.ToArray());
        Assert.AreEqual(0, end.NextIndexes.Count);
    }

    [TestMethod]
    public void ResolveWindow_EmptyInput_ReturnsNoIndexes()
    {
        var context = WidgetLyricsResolver.ResolveWindow(null, 0, 2, 2);

        Assert.AreEqual(-1, context.CurrentIndex);
        Assert.AreEqual(0, context.PreviousIndexes.Count);
        Assert.AreEqual(0, context.NextIndexes.Count);
    }
}
