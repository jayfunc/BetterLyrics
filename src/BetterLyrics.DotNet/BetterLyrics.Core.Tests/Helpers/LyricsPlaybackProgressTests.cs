using BetterLyrics.Core.Models.Domain;
using BetterLyrics.Core.Models.Lyrics;
using System.Numerics;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class LyricsPlaybackProgressTests
{
    private static BaseRenderLyricsLine CreateLine(int startMs, int endMs, string text,
        params (string Text, int StartMs, int EndMs, double Width)[] chars)
    {
        var line = new BaseRenderLyricsLine(new LyricsLine
        {
            StartMs = startMs,
            EndMs = endMs,
            PrimaryText = text
        });
        foreach (var c in chars)
        {
            line.PrimaryRenderChars.Add(new BaseRenderLyricsChar(
                new BaseLyrics { StartMs = c.StartMs, EndMs = c.EndMs, Text = c.Text },
                new AppRect(0, 0, c.Width, 20)));
        }

        return line;
    }

    [TestMethod]
    public void GetPlayedFraction_IsWidthWeightedCharProgress()
    {
        var line = CreateLine(0, 3000, "abc",
            ("a", 0, 400, 100),
            ("b", 400, 2600, 150),
            ("c", 2600, 3000, 50));

        Assert.AreEqual(0, line.GetPlayedFraction(0), 0.0001);
        Assert.AreEqual(100 * 0.5 / 300, line.GetPlayedFraction(200), 0.0001);
        Assert.AreEqual((100 + 150 * 1100.0 / 2200.0) / 300, line.GetPlayedFraction(1500), 0.0001);
        Assert.AreEqual(1, line.GetPlayedFraction(3000), 0.0001);
        Assert.AreEqual(1, line.GetPlayedFraction(5000), 0.0001);
    }

    [TestMethod]
    public void GetPlayedFraction_HoldsAcrossCharRest()
    {
        var line = CreateLine(0, 4400, "abc",
            ("a", 0, 400, 100),
            ("b", 400, 800, 100),
            ("c", 4000, 4400, 100));

        Assert.AreEqual(200.0 / 300.0, line.GetPlayedFraction(2000), 0.0001);
        Assert.AreEqual(200.0 / 300.0, line.GetPlayedFraction(3800), 0.0001);
        Assert.AreEqual((200 + 100 * 0.5) / 300, line.GetPlayedFraction(4200), 0.0001);
    }

    [TestMethod]
    public void GetPlayedFraction_FallsBackToLineProgressWithoutChars()
    {
        var line = new BaseRenderLyricsLine(new LyricsLine
        {
            StartMs = 1000,
            EndMs = 2000,
            PrimaryText = "fallback"
        });

        Assert.AreEqual(0, line.GetPlayedFraction(500), 0.0001);
        Assert.AreEqual(0.5, line.GetPlayedFraction(1500), 0.0001);
        Assert.AreEqual(1, line.GetPlayedFraction(2500), 0.0001);
    }
}
