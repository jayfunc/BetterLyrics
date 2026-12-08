using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Messages.LyricsWindow;
using BetterLyrics.Core.Models.Settings;
using BetterLyrics.WinUI3.Views;
using CommunityToolkit.Mvvm.Messaging;
using System;
using System.Linq;
using Vanara.PInvoke;
using WinRT.Interop;

namespace BetterLyrics.WinUI3.Services;

public sealed class LyricsWindowRecordingService : ILyricsWindowRecordingService
{
    private readonly object _gate = new();
    private readonly IWindowManagerProvider _windowManagerProvider;
    private readonly IGlobalToastProvider _toastProvider;
    private LyricsWindowStatus? _activeTarget;
    private string? _finalPath;

    public LyricsWindowRecordingService(IWindowManagerProvider windowManagerProvider,
        IGlobalToastProvider toastProvider)
    {
        _windowManagerProvider = windowManagerProvider;
        _toastProvider = toastProvider;
    }

    public bool IncludeAudio { get; set; } = true;

    public LyricsWindowStatus? ActiveTarget
    {
        get
        {
            lock (_gate) return _activeTarget;
        }
    }

    public string? FinalPath
    {
        get
        {
            lock (_gate) return _finalPath;
        }
    }

    public bool IsRecordingTarget(LyricsWindowStatus target) =>
        ReferenceEquals(ActiveTarget, target);

    public bool TryBegin(LyricsWindowStatus target, string finalPath)
    {
        lock (_gate)
        {
            if (_activeTarget != null) return false;

            _activeTarget = target;
            _finalPath = finalPath;
            return true;
        }
    }

    public void End(LyricsWindowStatus target)
    {
        lock (_gate)
        {
            if (!ReferenceEquals(_activeTarget, target)) return;

            _activeTarget = null;
            _finalPath = null;
        }
    }

    public void ToggleRecording()
    {
        if (ActiveTarget is { } active)
        {
            // 窗口已不存在（异常关闭）时清掉过期状态并继续走开始流程
            if (_windowManagerProvider.GetNowPlayingWindow(active) == null)
            {
                End(active);
            }
            else
            {
                WeakReferenceMessenger.Default.Send(
                    new LyricsWindowRecordingRequestedMessage(active, false, null, false));
                return;
            }
        }

        if (FindTargetWindow()?.LyricsWindowStatus is not { } status) return;

        WeakReferenceMessenger.Default.Send(
            new LyricsWindowRecordingRequestedMessage(status, true, null, IncludeAudio));
    }

    /// <summary>
    /// Picks the visible lyrics window under the cursor; overlapping windows resolve to
    /// the smallest one (usually the more specific overlay). A single visible window is
    /// used directly so one-window setups do not depend on cursor position.
    /// </summary>
    private NowPlayingWindow? FindTargetWindow()
    {
        var windows = _windowManagerProvider.GetWindows<NowPlayingWindow>()
            .Where(w => w.LyricsWindowStatus is { WindowState: LyricsWindowState.Opened })
            .Where(w => !_windowManagerProvider.IsWindowMinimized(w))
            .Where(w => User32.IsWindowVisible(WindowNative.GetWindowHandle(w)))
            .ToList();

        if (windows.Count == 0)
        {
            _toastProvider.Show("LyricsWindowRecordingNoWindow", null, MessageSeverity.Informational);
            return null;
        }

        if (User32.GetCursorPos(out var cursor))
        {
            NowPlayingWindow? smallest = null;
            long smallestArea = long.MaxValue;

            foreach (var window in windows)
            {
                var hwnd = WindowNative.GetWindowHandle(window);
                if (!User32.GetWindowRect(hwnd, out var rect)) continue;
                if (cursor.X < rect.Left || cursor.X >= rect.Right ||
                    cursor.Y < rect.Top || cursor.Y >= rect.Bottom) continue;

                var area = (long)(rect.Right - rect.Left) * (rect.Bottom - rect.Top);
                if (area < smallestArea)
                {
                    smallestArea = area;
                    smallest = window;
                }
            }

            if (smallest != null) return smallest;
        }

        if (windows.Count == 1) return windows[0];

        _toastProvider.Show("LyricsWindowRecordingPointToWindow", null, MessageSeverity.Informational);
        return null;
    }
}
