using BetterLyrics.Core.Helpers;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class ThrottleHelperTests
{
    [TestMethod]
    public void CanTrigger_OnlyAllowsOneCallPerInterval()
    {
        var throttle = new ThrottleHelper(TimeSpan.FromSeconds(30));

        Assert.IsTrue(throttle.CanTrigger());
        Assert.IsFalse(throttle.CanTrigger());
        Assert.IsFalse(throttle.CanTrigger());
    }

    [TestMethod]
    public void Reset_MakesTheNextCallTriggerAgain()
    {
        var throttle = new ThrottleHelper(TimeSpan.FromSeconds(30));

        Assert.IsTrue(throttle.CanTrigger());
        Assert.IsFalse(throttle.CanTrigger());

        throttle.Reset();

        Assert.IsTrue(throttle.CanTrigger());
    }

    [TestMethod]
    public void CanTrigger_AllowsAfterIntervalElapsed()
    {
        var throttle = new ThrottleHelper(TimeSpan.FromMilliseconds(20));

        Assert.IsTrue(throttle.CanTrigger());
        Assert.IsFalse(throttle.CanTrigger());

        Thread.Sleep(60);

        Assert.IsTrue(throttle.CanTrigger());
    }
}