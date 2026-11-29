using BetterLyrics.Core.Helpers;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class DebouncerTests
{
    [TestMethod]
    public async Task RunAsync_OnlyExecutesTheLatestCall()
    {
        using var debouncer = new Debouncer();
        var calls = new List<int>();

        var first = debouncer.RunAsync(() => calls.Add(1), 50);
        var second = debouncer.RunAsync(() => calls.Add(2), 50);
        var third = debouncer.RunAsync(() => calls.Add(3), 50);

        await Task.WhenAll(first, second, third);

        CollectionAssert.AreEqual(new[] { 3 }, calls);
    }

    [TestMethod]
    public async Task Cancel_PreventsPendingExecution()
    {
        using var debouncer = new Debouncer();
        var executed = false;

        var run = debouncer.RunAsync(() => executed = true, 50);
        debouncer.Cancel();
        await run;

        Assert.IsFalse(executed);
    }

    [TestMethod]
    public async Task ZeroDelay_ExecutesImmediately()
    {
        using var debouncer = new Debouncer();
        var executed = false;

        await debouncer.RunAsync(() => executed = true, 0);

        Assert.IsTrue(executed);
    }

    [TestMethod]
    public async Task AsyncOverload_AwaitsAction()
    {
        using var debouncer = new Debouncer();
        var completed = false;

        await debouncer.RunAsync(async () =>
        {
            await Task.Delay(10);
            completed = true;
        }, 0);

        Assert.IsTrue(completed);
    }

    [TestMethod]
    public async Task CancellationAwareOverload_PassesAnUncanceledToken()
    {
        using var debouncer = new Debouncer();
        CancellationToken captured = default;

        await debouncer.RunAsync(token =>
        {
            captured = token;
            return Task.CompletedTask;
        }, 0);

        Assert.IsTrue(captured.CanBeCanceled);
        Assert.IsFalse(captured.IsCancellationRequested);
    }
}