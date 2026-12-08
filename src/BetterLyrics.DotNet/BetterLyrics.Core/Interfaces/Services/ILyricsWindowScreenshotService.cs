namespace BetterLyrics.Core.Interfaces.Services;

/// <summary>
/// Captures the lyrics window under the cursor and saves it to the screenshots
/// folder. Intended for the global shortcut.
/// </summary>
public interface ILyricsWindowScreenshotService
{
    void Capture();
}
