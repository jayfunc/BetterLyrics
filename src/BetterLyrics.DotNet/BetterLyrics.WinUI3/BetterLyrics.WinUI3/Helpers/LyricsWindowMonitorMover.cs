using BetterLyrics.Core.Extensions;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Models.Domain;
using BetterLyrics.Core.Models.Settings;
using BetterLyrics.WinUI3.Views;
using Microsoft.UI.Windowing;
using System.Threading.Tasks;
using WinUIEx;
using MonitorInfo = BetterLyrics.Core.Models.Domain.MonitorInfo;

namespace BetterLyrics.WinUI3.Helpers;

internal static class LyricsWindowMonitorMover
{
    /// <summary>
    /// Rebinds a lyrics window to <paramref name="monitor"/> and moves an already open window
    /// there, keeping the relative position and respecting the mode-specific placement rules.
    /// </summary>
    public static async Task MoveToMonitorAsync(
        IMonitorProvider monitorProvider,
        IWindowManagerProvider windowManagerProvider,
        LyricsWindowStatus status,
        MonitorInfo monitor)
    {
        var window = windowManagerProvider.GetNowPlayingWindow(status) as NowPlayingWindow;
        var targetRect = monitorProvider.GetMonitorRectFromDeviceName(monitor.GdiDeviceName);

        // Use the real window position and the monitor it currently sits on. The persisted
        // MonitorBounds/WindowBounds can be stale after the display topology changed or the OS
        // relocated an off-screen window, which would map to a wrong (often negative) position.
        AppRect windowRectBefore;
        AppRect monitorRectBefore;
        if (window?.AppWindow is { } appWindow)
        {
            var position = appWindow.Position;
            var size = appWindow.Size;
            windowRectBefore = new AppRect(position.X, position.Y, size.Width, size.Height);
            monitorRectBefore = monitorProvider.GetMonitorInfoFromWindow(window).Item2;
        }
        else
        {
            windowRectBefore = status.WindowBounds;
            monitorRectBefore = status.MonitorBounds;
        }

        var windowRectAfter = MonitorPlacement.MapAndClamp(monitorRectBefore, targetRect, windowRectBefore);

        if (!string.IsNullOrEmpty(monitor.DevicePath))
        {
            status.MonitorDevicePath = monitor.DevicePath;
        }

        if (!string.IsNullOrEmpty(monitor.EdidId))
        {
            status.MonitorEdid = monitor.EdidId;
        }

        status.MonitorDeviceName = monitor.GdiDeviceName;
        status.MonitorBounds = targetRect;

        // A display that is connected but not part of the active desktop has no desktop area to
        // move onto; only persist the binding so the window is placed once the display is enabled.
        if (!monitor.IsActive)
        {
            return;
        }

        status.WindowBounds = windowRectAfter;

        if (window is null)
        {
            return;
        }

        if (status.IsWallpaper)
        {
            status.IsLocked = false;
            await Task.Delay(500);
            windowManagerProvider.MoveAndResize(window, status.WindowBounds);
            await Task.Delay(500);
            status.IsLocked = true;
        }
        else if (status.IsPinToTaskbar)
        {
            status.IsLocked = false;
            await Task.Delay(500);
            windowManagerProvider.MoveAndResize(window, status.WindowBounds);
            await Task.Delay(500);
            status.IsLocked = true;
        }
        else if (status.IsWorkArea)
        {
            windowManagerProvider.MoveAndResize(window, status.GetAppBarBounds());
        }
        else if (status.IsFullscreen)
        {
            window.SetWindowPresenter(AppWindowPresenterKind.Overlapped);
            windowManagerProvider.MoveAndResize(window, status.WindowBounds);
            window.SetWindowPresenter(AppWindowPresenterKind.FullScreen);
        }
        else if (status.IsMaximized)
        {
            window.Restore();
            windowManagerProvider.MoveAndResize(window, status.WindowBounds);
            window.Maximize();
        }
        else
        {
            windowManagerProvider.MoveAndResize(window, status.WindowBounds);
        }
    }
}
