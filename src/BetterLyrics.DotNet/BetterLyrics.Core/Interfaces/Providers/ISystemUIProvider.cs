using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Models.Domain;

namespace BetterLyrics.Core.Interfaces.Providers;

public interface ISystemUIProvider
{
    AppColor GetAccentColor(IntPtr myHwnd, WindowPixelSampleMode mode);

    string GetWallpaperPath(AppRect monitorBounds, bool fallbackToWindowsDefault = false);

    AppTheme GetAppTheme();
    AppTheme GetSystemTheme();

    void SetAppLanguage(string languageCode);
}