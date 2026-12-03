namespace BetterLyrics.Core.Helpers.Widget;

public static class WidgetSupport
{
    /// <summary>
    /// Third-party widgets require the Windows 11 22H2 widgets board (build 22621+).
    /// </summary>
    public static bool IsSupported => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621);
}
