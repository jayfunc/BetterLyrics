using BetterLyrics.Core.Models.Settings;

namespace BetterLyrics.Core.Interfaces.Services;

/// <summary>
/// Tracks which lyrics window is currently being recorded so the window list menu can
/// offer start/stop and prevent two windows from encoding at the same time.
/// </summary>
public interface ILyricsWindowRecordingService
{
    /// <summary>Session-only choice shared by the recording menu items.</summary>
    bool IncludeAudio { get; set; }

    LyricsWindowStatus? ActiveTarget { get; }

    string? FinalPath { get; }

    bool IsRecordingTarget(LyricsWindowStatus target);

    bool TryBegin(LyricsWindowStatus target, string finalPath);

    void End(LyricsWindowStatus target);

    /// <summary>
    /// Starts recording the lyrics window under the cursor, or stops the active
    /// recording. Intended for the global shortcut.
    /// </summary>
    void ToggleRecording();
}
