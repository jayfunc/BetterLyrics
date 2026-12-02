using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Models.Domain;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class MonitorPlacementTests
{
    [TestMethod]
    public void MapAndClamp_PullsStaleOffscreenWindowIntoTheMonitor()
    {
        // Reproduces the report: the persisted/current window rect sits far off to the left,
        // while the nearest monitor is already the target primary display.
        var target = new AppRect(0, 0, 1920, 1080);
        var windowBefore = new AppRect(-3602, 352, 1867, 831);

        var result = MonitorPlacement.MapAndClamp(target, target, windowBefore);

        Assert.IsTrue(result.IntersectsWith(target), $"Expected {result} to intersect {target}.");
        Assert.IsTrue(result.Left >= target.Left && result.Right <= target.Right);
        Assert.IsTrue(result.Top >= target.Top && result.Bottom <= target.Bottom);
    }

    [TestMethod]
    public void MapToMonitor_PreservesRelativePositionAcrossDifferentResolutions()
    {
        var beforeMonitor = new AppRect(1920, 0, 2560, 1440);
        var target = new AppRect(0, 0, 1920, 1080);
        var windowBefore = new AppRect(2020, 100, 800, 500);

        var result = MonitorPlacement.MapAndClamp(beforeMonitor, target, windowBefore);

        Assert.AreEqual(75, result.X, 0.001);
        Assert.AreEqual(75, result.Y, 0.001);
        Assert.AreEqual(600, result.Width, 0.001);
        Assert.AreEqual(375, result.Height, 0.001);
    }

    [TestMethod]
    public void ClampToMonitor_ShrinksOversizedWindowAndKeepsItVisible()
    {
        var monitor = new AppRect(0, 0, 1920, 1080);
        var oversized = new AppRect(-500, -500, 4000, 3000);

        var result = MonitorPlacement.ClampToMonitor(oversized, monitor);

        Assert.AreEqual(0, result.X, 0.001);
        Assert.AreEqual(0, result.Y, 0.001);
        Assert.AreEqual(1920, result.Width, 0.001);
        Assert.AreEqual(1080, result.Height, 0.001);
    }

    [TestMethod]
    public void MapToMonitor_HandlesUnknownPreviousMonitorSize()
    {
        var beforeMonitor = AppRect.Empty;
        var target = new AppRect(0, 0, 1920, 1080);
        var windowBefore = new AppRect(100, 100, 600, 400);

        var result = MonitorPlacement.MapAndClamp(beforeMonitor, target, windowBefore);

        Assert.IsTrue(result.IntersectsWith(target));
    }
}
