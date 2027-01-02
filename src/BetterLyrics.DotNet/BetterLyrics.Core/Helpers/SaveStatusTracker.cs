namespace BetterLyrics.Core.Helpers;

/// <summary>
/// Tracks debounced save progress and drives the "saving / saved" indicator state machine.
/// </summary>
public sealed class SaveStatusTracker
{
    private const int SavedIndicatorDurationMs = 2000;

    private readonly Action<bool, bool> _applyState;
    private readonly Action<Action> _invokeOnUiThread;
    private int _version;

    public SaveStatusTracker(Action<bool, bool> applyState, Action<Action> invokeOnUiThread)
    {
        _applyState = applyState;
        _invokeOnUiThread = invokeOnUiThread;
    }

    public int BeginSaving()
    {
        var version = Interlocked.Increment(ref _version);
        InvokeIfCurrent(version, () => _applyState(true, false));
        return version;
    }

    public void CompleteSaving(int version)
    {
        if (version != Volatile.Read(ref _version))
        {
            return;
        }

        InvokeIfCurrent(version, () => _applyState(false, true));
        _ = HideSavedAsync(version);
    }

    public async Task CompleteSavingWhenPersistedAsync(Task pendingWrite, int version)
    {
        try
        {
            await pendingWrite;
        }
        catch
        {
        }

        CompleteSaving(version);
    }

    public void Cancel()
    {
        Interlocked.Increment(ref _version);
        _invokeOnUiThread(() => _applyState(false, false));
    }

    public void InvalidateAndRun(Action action)
    {
        var version = Interlocked.Increment(ref _version);
        _invokeOnUiThread(() =>
        {
            action();
            if (version == Volatile.Read(ref _version))
            {
                _applyState(false, false);
            }
        });
    }

    private void InvokeIfCurrent(int version, Action action)
    {
        _invokeOnUiThread(() =>
        {
            if (version == Volatile.Read(ref _version))
            {
                action();
            }
        });
    }

    private async Task HideSavedAsync(int version)
    {
        await Task.Delay(SavedIndicatorDurationMs);
        InvokeIfCurrent(version, () => _applyState(false, false));
    }
}
