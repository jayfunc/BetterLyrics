using BetterLyrics.Core.Models.Widget;

namespace BetterLyrics.Core.Tests.Models;

[TestClass]
public sealed class WidgetSnapshotTests
{
    [TestMethod]
    public void ContentEquals_IgnoresTimingFields()
    {
        var a = new WidgetSnapshot { Title = "Song", LyricLine = "line", PositionMs = 1000, UpdatedAtUnixMs = 1 };
        var b = new WidgetSnapshot { Title = "Song", LyricLine = "line", PositionMs = 5000, UpdatedAtUnixMs = 2 };

        Assert.IsTrue(a.ContentEquals(b));
    }

    [TestMethod]
    public void ContentEquals_DetectsContentChange()
    {
        var a = new WidgetSnapshot { Title = "Song", LyricLine = "line" };
        var b = new WidgetSnapshot { Title = "Song", LyricLine = "next line" };

        Assert.IsFalse(a.ContentEquals(b));
        Assert.IsFalse(a.ContentEquals(null));
    }

    [TestMethod]
    public void ContentEquals_DetectsPreviousLineChange()
    {
        var a = new WidgetSnapshot { PreviousLyricLine = "previous" };
        var b = new WidgetSnapshot { PreviousLyricLine = "other" };

        Assert.IsFalse(a.ContentEquals(b));
    }

    [TestMethod]
    public void ContentEquals_DetectsAlbumArtChange()
    {
        var a = new WidgetSnapshot { AlbumArtVersion = "abc" };
        var b = new WidgetSnapshot { AlbumArtVersion = "def" };

        Assert.IsFalse(a.ContentEquals(b));
    }

    [TestMethod]
    public void ContentEquals_DetectsSecondContextLineChange()
    {
        var a = new WidgetSnapshot { SecondPreviousLyricLine = "older", SecondNextLyricLine = "later" };
        var b = new WidgetSnapshot { SecondPreviousLyricLine = "other", SecondNextLyricLine = "later" };

        Assert.IsFalse(a.ContentEquals(b));

        b.SecondPreviousLyricLine = "older";
        b.SecondNextLyricLine = "different";

        Assert.IsFalse(a.ContentEquals(b));
    }

    [TestMethod]
    public void IsStale_ComparesAgeAgainstMaxAge()
    {
        var snapshot = new WidgetSnapshot { UpdatedAtUnixMs = 10_000 };

        Assert.IsFalse(snapshot.IsStale(40_000, 60_000));
        Assert.IsTrue(snapshot.IsStale(80_000, 60_000));
        Assert.IsTrue(new WidgetSnapshot().IsStale(1_000, 60_000));
    }
}
