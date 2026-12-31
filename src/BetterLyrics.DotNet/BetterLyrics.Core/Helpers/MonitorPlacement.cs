using BetterLyrics.Core.Models.Domain;

namespace BetterLyrics.Core.Helpers;

public static class MonitorPlacement
{
    /// <summary>
    /// Maps a window rect from its current monitor onto a target monitor, scaling the relative
    /// position and size by the monitors' resolution ratio.
    /// </summary>
    public static AppRect MapToMonitor(AppRect monitorRectBefore, AppRect monitorRectAfter, AppRect windowRectBefore)
    {
        // Guard against a status whose previous monitor bounds were never populated.
        var xRatio = monitorRectBefore.Width > 0 ? monitorRectAfter.Width / monitorRectBefore.Width : 1;
        var yRatio = monitorRectBefore.Height > 0 ? monitorRectAfter.Height / monitorRectBefore.Height : 1;

        var newX = monitorRectAfter.X + (windowRectBefore.X - monitorRectBefore.X) * xRatio;
        var newY = monitorRectAfter.Y + (windowRectBefore.Y - monitorRectBefore.Y) * yRatio;
        var newWidth = windowRectBefore.Width * xRatio;
        var newHeight = windowRectBefore.Height * yRatio;
        return new AppRect(newX, newY, newWidth, newHeight);
    }

    /// <summary>
    /// Forces the rect to stay inside the monitor so a stale or off-screen position can never
    /// leave the window outside the visible area.
    /// </summary>
    public static AppRect ClampToMonitor(AppRect rect, AppRect monitor)
    {
        if (monitor.IsEmpty)
        {
            return rect;
        }

        var width = Math.Min(rect.Width, monitor.Width);
        var height = Math.Min(rect.Height, monitor.Height);
        var left = Math.Clamp(rect.Left, monitor.Left, Math.Max(monitor.Left, monitor.Right - width));
        var top = Math.Clamp(rect.Top, monitor.Top, Math.Max(monitor.Top, monitor.Bottom - height));

        return new AppRect(left, top, width, height);
    }

    public static AppRect MapAndClamp(AppRect monitorRectBefore, AppRect monitorRectAfter, AppRect windowRectBefore) =>
        ClampToMonitor(MapToMonitor(monitorRectBefore, monitorRectAfter, windowRectBefore), monitorRectAfter);
}
