using BetterLyrics.Core.Helpers;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class LatestOnlyTaskRunnerTests
{
    [TestMethod]
    public async Task RunAsync_ExecutesTask()
    {
        var runner = new LatestOnlyTaskRunner();
        var executed = false;

        await runner.RunAsync(_ =>
        {
            executed = true;
            return Task.CompletedTask;
        });

        Assert.IsTrue(executed);
    }

    [TestMethod]
    public async Task RunAsync_RetriesUntilSuccess()
    {
        var runner = new LatestOnlyTaskRunner();
        var attempts = 0;

        await runner.RunAsync(_ =>
        {
            attempts++;
            if (attempts < 3)
            {
                throw new InvalidOperationException("not yet");
            }

            return Task.CompletedTask;
        }, maxRetries: 3, delayMilliseconds: 1);

        Assert.AreEqual(3, attempts);
    }

    [TestMethod]
    public async Task RunAsync_GivesUpAfterMaxRetries()
    {
        var runner = new LatestOnlyTaskRunner();
        var attempts = 0;

        await runner.RunAsync(_ =>
        {
            attempts++;
            throw new InvalidOperationException("always fails");
        }, maxRetries: 2, delayMilliseconds: 1);

        Assert.AreEqual(2, attempts);
    }

    [TestMethod]
    public async Task RunAsync_NewCallCancelsPreviousCall()
    {
        var runner = new LatestOnlyTaskRunner();
        var firstStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondExecuted = false;

        var first = runner.RunAsync(async token =>
        {
            firstStarted.SetResult();
            await Task.Delay(Timeout.Infinite, token);
        });

        await firstStarted.Task;

        await runner.RunAsync(_ =>
        {
            secondExecuted = true;
            return Task.CompletedTask;
        });

        await first;

        Assert.IsTrue(secondExecuted);
    }

    [TestMethod]
    public async Task GenericRunAsync_ReturnsResult()
    {
        var runner = new LatestOnlyTaskRunner();

        var result = await runner.RunAsync(_ => Task.FromResult(42));

        Assert.AreEqual(42, result);
    }

    [TestMethod]
    public async Task GenericRunAsync_ReturnsDefaultAfterFailure()
    {
        var runner = new LatestOnlyTaskRunner();

        var result = await runner.RunAsync<int>(_ =>
            throw new InvalidOperationException("failure"), maxRetries: 2, delayMilliseconds: 1);

        Assert.AreEqual(0, result);
    }

    [TestMethod]
    public async Task GenericRunAsync_ReturnsDefaultOnCancellation()
    {
        var runner = new LatestOnlyTaskRunner();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var first = runner.RunAsync<int>(async token =>
        {
            started.SetResult();
            await Task.Delay(Timeout.Infinite, token);
            return 1;
        });

        await started.Task;

        var second = await runner.RunAsync(_ => Task.FromResult(2));
        var firstResult = await first;

        Assert.AreEqual(2, second);
        Assert.AreEqual(0, firstResult);
    }
}