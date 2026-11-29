using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Helpers;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class LyricsWindowVisibilityPolicyTests
{
    [TestMethod]
    public void AllConditionsAllow_ReportsNoHideReason()
    {
        var reasons = LyricsWindowVisibilityPolicy.GetHideReasons(
            isWallpaperBound: false,
            isWallpaperMatched: true,
            hideWindowWhenPaused: true,
            isPlaying: true,
            hideWindowWhenNullSession: true,
            hasMediaSession: true,
            isTargetMonitorConnected: true,
            isUserHidden: false);

        Assert.AreEqual(LyricsWindowHideReason.None, reasons);
        Assert.IsTrue(LyricsWindowVisibilityPolicy.ShouldShow(reasons));
    }

    [TestMethod]
    public void EachConditionAddsItsOwnReason()
    {
        Assert.AreEqual(LyricsWindowHideReason.UserHidden, Get(isUserHidden: true));
        Assert.AreEqual(LyricsWindowHideReason.WallpaperMismatch,
            Get(isWallpaperBound: true, isWallpaperMatched: false));
        Assert.AreEqual(LyricsWindowHideReason.MediaPaused, Get(isPlaying: false));
        Assert.AreEqual(LyricsWindowHideReason.NoMediaSession, Get(hasMediaSession: false));
        Assert.AreEqual(LyricsWindowHideReason.MonitorDisconnected, Get(isTargetMonitorConnected: false));
    }

    [TestMethod]
    public void DisabledPolicies_DoNotHideEvenWhenConditionIsTrue()
    {
        var reasons = LyricsWindowVisibilityPolicy.GetHideReasons(
            isWallpaperBound: false,
            isWallpaperMatched: false,
            hideWindowWhenPaused: false,
            isPlaying: false,
            hideWindowWhenNullSession: false,
            hasMediaSession: false,
            isTargetMonitorConnected: true,
            isUserHidden: false);

        Assert.AreEqual(LyricsWindowHideReason.None, reasons);
    }

    [TestMethod]
    public void MultipleReasonsAreCombined()
    {
        var reasons = LyricsWindowVisibilityPolicy.GetHideReasons(
            isWallpaperBound: true,
            isWallpaperMatched: false,
            hideWindowWhenPaused: true,
            isPlaying: false,
            hideWindowWhenNullSession: true,
            hasMediaSession: false,
            isTargetMonitorConnected: false,
            isUserHidden: true);

        Assert.AreEqual(
            LyricsWindowHideReason.UserHidden |
            LyricsWindowHideReason.WallpaperMismatch |
            LyricsWindowHideReason.MediaPaused |
            LyricsWindowHideReason.NoMediaSession |
            LyricsWindowHideReason.MonitorDisconnected,
            reasons);

        Assert.IsFalse(LyricsWindowVisibilityPolicy.ShouldShow(reasons));
    }

    private static LyricsWindowHideReason Get(
        bool isWallpaperBound = false,
        bool isWallpaperMatched = true,
        bool hideWindowWhenPaused = true,
        bool isPlaying = true,
        bool hideWindowWhenNullSession = true,
        bool hasMediaSession = true,
        bool isTargetMonitorConnected = true,
        bool isUserHidden = false)
    {
        return LyricsWindowVisibilityPolicy.GetHideReasons(
            isWallpaperBound,
            isWallpaperMatched,
            hideWindowWhenPaused,
            isPlaying,
            hideWindowWhenNullSession,
            hasMediaSession,
            isTargetMonitorConnected,
            isUserHidden);
    }
}