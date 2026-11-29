using BetterLyrics.Core.Helpers;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class AsyncPollerTests
{
    [TestMethod]
    public async Task Start_RunsActionRepeatedly()
    {
        using var poller = new AsyncPoller(intervalMilliseconds: 10);
        var ticks = 0;

        poller.Start(_ =>
        {
            Interlocked.Increment(ref ticks);
            return Task.CompletedTask;
        });

        var deadline = DateTime.UtcNow.AddSeconds(2);
        while (Volatile.Read(ref ticks) < 3 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10);
        }

        poller.Stop();

        Assert.IsGreaterThanOrEqualTo(3, Volatile.Read(ref ticks));
    }

    [TestMethod]
    public async Task Stop_StopsFurtherTicks()
    {
        var poller = new AsyncPoller(intervalMilliseconds: 10);
        var ticks = 0;

        poller.Start(_ =>
        {
            Interlocked.Increment(ref ticks);
            return Task.CompletedTask;
        });

        await Task.Delay(60);
        poller.Stop();
        await Task.Delay(40);

        var afterStop = Volatile.Read(ref ticks);
        await Task.Delay(80);

        Assert.AreEqual(afterStop, Volatile.Read(ref ticks));
    }
}