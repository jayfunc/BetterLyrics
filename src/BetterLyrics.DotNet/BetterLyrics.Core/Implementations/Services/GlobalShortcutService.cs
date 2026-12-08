using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Messages.AppSettings;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging;

namespace BetterLyrics.Core.Implementations.Services;

/// <summary>
/// Singleton Service
/// </summary>
public class GlobalShortcutService : IGlobalShortcutService,
    IRecipient<GlobalShortcutChangedMessage>
{
    private readonly IGlobalShortcutProvider _shortcutProvider;
    private readonly ISettingsService _settingsService;
    private readonly IWindowManagerProvider _windowManagerProvider;
    private readonly IGsmtcService _gsmtcService;
    private readonly ILyricsWindowRecordingService _recordingService;
    private readonly ILyricsWindowScreenshotService _screenshotService;
    private readonly ILogger<GlobalShortcutService> _logger;

    public GlobalShortcutService(
        IGlobalShortcutProvider shortcutProvider,
        ISettingsService settingsService,
        IWindowManagerProvider windowManagerProvider,
        IGsmtcService gsmtcService,
        ILyricsWindowRecordingService recordingService,
        ILyricsWindowScreenshotService screenshotService,
        ILogger<GlobalShortcutService> logger)
    {
        _shortcutProvider = shortcutProvider;
        _settingsService = settingsService;
        _windowManagerProvider = windowManagerProvider;
        _gsmtcService = gsmtcService;
        _recordingService = recordingService;
        _screenshotService = screenshotService;
        _logger = logger;

        WeakReferenceMessenger.Default.RegisterAll(this);
        RefreshAllHotKeys();
    }

    public bool IsHotKeyRegistered(List<string> keys)
    {
        return _shortcutProvider.IsHotKeyRegistered(keys);
    }
    public void RefreshAllHotKeys()
    {
        _logger.LogInformation("Refreshing all global shortcuts.");
        UpdateLyricsWindowSwitchShortcut();
        UpdatePlayOrPauseSongShortcut();
        UpdatePreviousSongShortcut();
        UpdateNextSongShortcut();
        UpdateLyricsWindowShowHideShortcut();
        UpdateLyricsWindowRecordingShortcut();
        UpdateLyricsWindowScreenshotShortcut();
    }

    private void LogShortcutUpdate(ShortcutId shortcutId, List<string> keys)
    {
        var registered = _shortcutProvider.IsHotKeyRegistered(keys);
        if (registered)
        {
            _logger.LogDebug("Registered shortcut {ShortcutId} with keys {Keys}.", shortcutId,
                string.Join("+", keys));
        }
        else
        {
            _logger.LogWarning("Failed to register shortcut {ShortcutId} with keys {Keys}.", shortcutId,
                string.Join("+", keys));
        }
    }
    private void UpdateShortcut(ShortcutId shortcutId, List<string> keys, bool enabled, Action action)
    {
        if (!enabled)
        {
            _shortcutProvider.UnregisterHotKey((int)shortcutId);
            _logger.LogInformation("Shortcut {ShortcutId} is disabled.", shortcutId);
            return;
        }

        _shortcutProvider.UpdateHotKey((int)shortcutId, keys, action);
        LogShortcutUpdate(shortcutId, keys);
    }
    private void UpdateLyricsWindowSwitchShortcut()
    {
        var settings = _settingsService.AppSettings.GeneralSettings;
        UpdateShortcut(
            ShortcutId.LyricsWindowSwitch,
            settings.LyricsWindowSwitchShortcut,
            settings.EnableLyricsWindowSwitchShortcut,
            () => _windowManagerProvider.OpenOrShowWindow(WindowType.LyricsWindowSwitchWindow)
        );
    }
    private void UpdatePlayOrPauseSongShortcut()
    {
        var settings = _settingsService.AppSettings.GeneralSettings;
        UpdateShortcut(
            ShortcutId.PlayOrPauseSong,
            settings.PlayOrPauseShortcut,
            settings.EnablePlayOrPauseShortcut,
            () =>
            {
                if (_gsmtcService.CurrentIsPlaying)
                {
                    _ = _gsmtcService.PauseAsync();
                }
                else
                {
                    _ = _gsmtcService.PlayAsync();
                }
            }
        );
    }
    private void UpdatePreviousSongShortcut()
    {
        var settings = _settingsService.AppSettings.GeneralSettings;
        UpdateShortcut(
            ShortcutId.PreviousSong,
            settings.PreviousSongShortcut,
            settings.EnablePreviousSongShortcut,
            () => { _ = _gsmtcService.PreviousAsync(); }
        );
    }
    private void UpdateNextSongShortcut()
    {
        var settings = _settingsService.AppSettings.GeneralSettings;
        UpdateShortcut(
            ShortcutId.NextSong,
            settings.NextSongShortcut,
            settings.EnableNextSongShortcut,
            () => { _ = _gsmtcService.NextAsync(); }
        );
    }
    private void UpdateLyricsWindowShowHideShortcut()
    {
        var settings = _settingsService.AppSettings.GeneralSettings;
        UpdateShortcut(
            ShortcutId.LyricsWindowShowOrHide,
            settings.ShowOrHideLyricsWindowShortcut,
            settings.EnableShowOrHideLyricsWindowShortcut,
            () => _windowManagerProvider.ToggleWindows(WindowType.NowPlayingWindow)
        );
    }
    private void UpdateLyricsWindowRecordingShortcut()
    {
        var settings = _settingsService.AppSettings.GeneralSettings;
        UpdateShortcut(
            ShortcutId.LyricsWindowRecordingToggle,
            settings.LyricsWindowRecordingShortcut,
            settings.EnableLyricsWindowRecordingShortcut,
            _recordingService.ToggleRecording
        );
    }
    private void UpdateLyricsWindowScreenshotShortcut()
    {
        var settings = _settingsService.AppSettings.GeneralSettings;
        UpdateShortcut(
            ShortcutId.LyricsWindowScreenshot,
            settings.LyricsWindowScreenshotShortcut,
            settings.EnableLyricsWindowScreenshotShortcut,
            _screenshotService.Capture
        );
    }

    public void Receive(GlobalShortcutChangedMessage message)
    {
        switch (message.ShortcutId)
        {
            case ShortcutId.LyricsWindowSwitch:
                UpdateLyricsWindowSwitchShortcut();
                break;
            case ShortcutId.PlayOrPauseSong:
                UpdatePlayOrPauseSongShortcut();
                break;
            case ShortcutId.PreviousSong:
                UpdatePreviousSongShortcut();
                break;
            case ShortcutId.NextSong:
                UpdateNextSongShortcut();
                break;
            case ShortcutId.LyricsWindowShowOrHide:
                UpdateLyricsWindowShowHideShortcut();
                break;
            case ShortcutId.LyricsWindowRecordingToggle:
                UpdateLyricsWindowRecordingShortcut();
                break;
            case ShortcutId.LyricsWindowScreenshot:
                UpdateLyricsWindowScreenshotShortcut();
                break;
        }
    }
}
