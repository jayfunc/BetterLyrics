using BetterLyrics.Core.Helpers;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class DebouncedPersistenceQueueTests
{
    [TestMethod]
    public async Task Schedule_CoalescesWrites_AndFlushAsyncCompletesAllWaiters()
    {
        var flushCount = 0;
        var queue = new DebouncedPersistenceQueue(async () =>
        {
            await Task.Delay(10);
            Interlocked.Increment(ref flushCount);
        }, 100);

        var first = queue.Schedule();
        var second = queue.Schedule();

        await queue.FlushAsync();
        await Task.WhenAll(first, second);

        Assert.AreEqual(1, flushCount);
        Assert.IsTrue(first.IsCompletedSuccessfully);
        Assert.IsTrue(second.IsCompletedSuccessfully);
    }

    [TestMethod]
    public void Flush_RunsPendingWriteSynchronously()
    {
        var flushCount = 0;
        var queue = new DebouncedPersistenceQueue(() => Interlocked.Increment(ref flushCount), 5000);

        var pending = queue.Schedule();
        queue.Flush();

        Assert.AreEqual(1, flushCount);
        Assert.IsTrue(pending.IsCompletedSuccessfully);
    }
}
