namespace BetterLyrics.Core.Helpers;

public sealed partial class DebouncedPersistenceQueue : IDisposable
{
    private readonly Debouncer _debouncer = new();
    private readonly Func<Task> _flush;
    private readonly int _delayMilliseconds;
    private readonly object _gate = new();
    private readonly List<TaskCompletionSource> _pendingWaiters = [];
    private readonly SemaphoreSlim _flushGate = new(1, 1);

    public DebouncedPersistenceQueue(Action flush, int delayMilliseconds = 300)
        : this(() =>
        {
            flush();
            return Task.CompletedTask;
        }, delayMilliseconds)
    {
    }

    public DebouncedPersistenceQueue(Func<Task> flush, int delayMilliseconds = 300)
    {
        _flush = flush;
        _delayMilliseconds = delayMilliseconds;
    }

    public Task Schedule()
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        lock (_gate)
        {
            _pendingWaiters.Add(tcs);
        }

        _ = _debouncer.RunAsync(FlushPendingAsync, _delayMilliseconds);
        return tcs.Task;
    }

    public Task WaitForPendingAsync()
    {
        lock (_gate)
        {
            if (_pendingWaiters.Count == 0)
            {
                return Task.CompletedTask;
            }

            return Task.WhenAll(_pendingWaiters.Select(x => x.Task));
        }
    }

    public void Flush()
    {
        _debouncer.Cancel();
        FlushPendingAsync().GetAwaiter().GetResult();
    }

    public Task FlushAsync()
    {
        _debouncer.Cancel();
        return FlushPendingAsync();
    }

    private async Task FlushPendingAsync()
    {
        await _flushGate.WaitAsync();

        List<TaskCompletionSource> waiters;

        lock (_gate)
        {
            if (_pendingWaiters.Count == 0)
            {
                _flushGate.Release();
                return;
            }

            waiters = [.. _pendingWaiters];
        }

        Exception? error = null;

        try
        {
            await _flush();
        }
        catch (Exception ex)
        {
            error = ex;
        }
        finally
        {
            lock (_gate)
            {
                foreach (var waiter in waiters)
                {
                    _pendingWaiters.Remove(waiter);
                }
            }

            _flushGate.Release();

            foreach (var waiter in waiters)
            {
                if (error != null)
                {
                    waiter.TrySetException(error);
                }
                else
                {
                    waiter.TrySetResult();
                }
            }
        }
    }

    public void Dispose()
    {
        Flush();
        _debouncer.Dispose();
        _flushGate.Dispose();
    }
}
