namespace BetterLyrics.Core.Interfaces.Services;

/// <summary>
/// Publishes the current playback state for the Windows widget provider process
/// and listens for playback commands sent by the widget.
/// </summary>
public interface IWidgetLiveStateService
{
    void Initialize();
}
