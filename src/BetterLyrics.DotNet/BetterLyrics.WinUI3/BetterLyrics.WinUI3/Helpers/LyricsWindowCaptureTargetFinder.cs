using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.WinUI3.Views;
using System.Linq;
using Vanara.PInvoke;
using WinRT.Interop;

namespace BetterLyrics.WinUI3.Helpers;

internal enum CaptureTargetFindResult
{
    Found,
    NoWindow,
    Ambiguous
}

internal readonly record struct CaptureTargetSearch(
    CaptureTargetFindResult Result,
    NowPlayingWindow? Window);

internal static class LyricsWindowCaptureTargetFinder
{
    /// <summary>
    /// Picks the visible lyrics window under the cursor; overlapping windows resolve to
    /// the smallest one (usually the more specific overlay). A single visible window is
    /// used directly so one-window setups do not depend on cursor position.
    /// </summary>
    public static CaptureTargetSearch Find(IWindowManagerProvider windowManagerProvider)
    {
        var windows = windowManagerProvider.GetWindows<NowPlayingWindow>()
            .Where(w => w.LyricsWindowStatus is { WindowState: LyricsWindowState.Opened })
            .Where(w => !windowManagerProvider.IsWindowMinimized(w))
            .Where(w => User32.IsWindowVisible(WindowNative.GetWindowHandle(w)))
            .ToList();

        if (windows.Count == 0)
        {
            return new CaptureTargetSearch(CaptureTargetFindResult.NoWindow, null);
        }

        if (User32.GetCursorPos(out var cursor))
        {
            NowPlayingWindow? smallest = null;
            long smallestArea = long.MaxValue;

            foreach (var window in windows)
            {
                var hwnd = WindowNative.GetWindowHandle(window);
                if (!User32.GetWindowRect(hwnd, out var rect))
                {
                    continue;
                }

                if (cursor.X < rect.Left || cursor.X >= rect.Right ||
                    cursor.Y < rect.Top || cursor.Y >= rect.Bottom)
                {
                    continue;
                }

                var area = (long)(rect.Right - rect.Left) * (rect.Bottom - rect.Top);
                if (area < smallestArea)
                {
                    smallestArea = area;
                    smallest = window;
                }
            }

            if (smallest != null)
            {
                return new CaptureTargetSearch(CaptureTargetFindResult.Found, smallest);
            }
        }

        if (windows.Count == 1)
        {
            return new CaptureTargetSearch(CaptureTargetFindResult.Found, windows[0]);
        }

        return new CaptureTargetSearch(CaptureTargetFindResult.Ambiguous, null);
    }
}
