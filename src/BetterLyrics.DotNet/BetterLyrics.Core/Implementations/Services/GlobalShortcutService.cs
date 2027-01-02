using BetterLyrics.Core.Constants;
using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Extensions;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Messages.AppSettings;
using BetterLyrics.Core.Models.Entities;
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
    private readonly ISongSearchMapService _songSearchMapService;
    private readonly ILyricsWindowRecordingService _recordingService;
    private readonly ILyricsWindowScreenshotService _screenshotService;
    private readonly ILyricsOffsetService _lyricsOffsetService;
    private readonly ILocalizationService _localizationService;
    private readonly IGlobalToastProvider _globalToastProvider;
    private readonly ILogger<GlobalShortcutService> _logger;

    public GlobalShortcutService(
        IGlobalShortcutProvider shortcutProvider,
        ISettingsService settingsService,
        IWindowManagerProvider windowManagerProvider,
        IGsmtcService gsmtcService,
        ISongSearchMapService songSearchMapService,
        ILyricsWindowRecordingService recordingService,
        ILyricsWindowScreenshotService screenshotService,
        ILyricsOffsetService lyricsOffsetService,
        ILocalizationService localizationService,
        IGlobalToastProvider globalToastProvider,
        ILogger<GlobalShortcutService> logger)
    {
        _shortcutProvider = shortcutProvider;
        _settingsService = settingsService;
        _windowManagerProvider = windowManagerProvider;
        _gsmtcService = gsmtcService;
        _songSearchMapService = songSearchMapService;
        _recordingService = recordingService;
        _screenshotService = screenshotService;
        _lyricsOffsetService = lyricsOffsetService;
        _localizationService = localizationService;
        _globalToastProvider = globalToastProvider;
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
        UpdateLyricsOffsetAdvanceShortcut();
        UpdateLyricsOffsetDelayShortcut();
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
    private void UpdateLyricsOffsetAdvanceShortcut()
    {
        var settings = _settingsService.AppSettings.GeneralSettings;
        UpdateShortcut(
            ShortcutId.LyricsOffsetAdvance,
            settings.LyricsOffsetAdvanceShortcut,
            settings.EnableLyricsOffsetAdvanceShortcut,
            () => AdjustCurrentSongLyricsOffset(LyricsOffset.StepMs)
        );
    }
    private void UpdateLyricsOffsetDelayShortcut()
    {
        var settings = _settingsService.AppSettings.GeneralSettings;
        UpdateShortcut(
            ShortcutId.LyricsOffsetDelay,
            settings.LyricsOffsetDelayShortcut,
            settings.EnableLyricsOffsetDelayShortcut,
            () => AdjustCurrentSongLyricsOffset(-LyricsOffset.StepMs)
        );
    }
    private void AdjustCurrentSongLyricsOffset(int deltaMs)
    {
        var songInfo = _gsmtcService.CurrentSongInfo;
        var provider = _gsmtcService.GetCurrentLyricsProvider();

        if (ReferenceEquals(songInfo, SongInfoExtensions.Placeholder) || provider == null)
        {
            _globalToastProvider.Show(
                "LyricsOffsetToastTitle",
                _localizationService.GetLocalizedString("LyricsOffsetToastUnavailable"),
                MessageSeverity.Informational,
                TimeSpan.FromSeconds(2));
            return;
        }

        var mapping = _songSearchMapService.TryGetMapping(songInfo);
        if (mapping?.LyricsSearchProvider != provider)
        {
            if (mapping != null)
            {
                mapping.LyricsSearchProvider = provider;
                mapping.IsMarkedAsPureMusic = false;
                _ = _songSearchMapService.SaveMappingAsync(mapping);
            }
            else
            {
                var newMapping = new MappedSongSearchQuery
                {
                    OriginalTitle = songInfo.Title,
                    OriginalArtist = songInfo.Artist,
                    OriginalAlbum = songInfo.Album,
                    MappedTitle = songInfo.Title,
                    MappedArtist = songInfo.Artist,
                    MappedAlbum = songInfo.Album,
                    IsMarkedAsPureMusic = false,
                    LyricsSearchProvider = provider
                };
                _ = _songSearchMapService.SaveMappingAsync(newMapping);
            }
        }

        var currentOffset = _lyricsOffsetService.GetOffset(songInfo, provider);
        var updatedOffset = _lyricsOffsetService.SetOffset(songInfo, provider, currentOffset + deltaMs);

        string message;
        if (updatedOffset == 0)
        {
            message = _localizationService.GetLocalizedString("LyricsOffsetToastReset");
        }
        else if (updatedOffset > 0)
        {
            message = string.Format(
                _localizationService.GetLocalizedString("LyricsOffsetToastAdvance"),
                Math.Abs(updatedOffset));
        }
        else
        {
            message = string.Format(
                _localizationService.GetLocalizedString("LyricsOffsetToastDelay"),
                Math.Abs(updatedOffset));
        }

        _globalToastProvider.Show("LyricsOffsetToastTitle", message, MessageSeverity.Informational,
            TimeSpan.FromSeconds(2));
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
            case ShortcutId.LyricsOffsetAdvance:
                UpdateLyricsOffsetAdvanceShortcut();
                break;
            case ShortcutId.LyricsOffsetDelay:
                UpdateLyricsOffsetDelayShortcut();
                break;
        }
    }
}
