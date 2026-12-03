using BetterLyrics.Core.Constants;
using BetterLyrics.Core.Extensions;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Helpers.Widget;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Widget;
using Microsoft.Extensions.Logging;
using System.ComponentModel;
using System.IO.Pipes;

namespace BetterLyrics.Core.Implementations.Services;

/// <summary>
/// Singleton Service
/// </summary>
public class WidgetLiveStateService : IWidgetLiveStateService, IDisposable
{
    private readonly IGsmtcService _gsmtcService;
    private readonly ISettingsService _settingsService;
    private readonly ILocalizationService _localizationService;
    private readonly ILogger<WidgetLiveStateService> _logger;
    private readonly Debouncer _debouncer = new();

    private readonly CancellationTokenSource _commandCts = new();
    private Task? _commandTask;
    private WidgetSnapshot? _lastWrittenSnapshot;
    private bool _initialized;

    public WidgetLiveStateService(
        IGsmtcService gsmtcService,
        ISettingsService settingsService,
        ILocalizationService localizationService,
        ILogger<WidgetLiveStateService> logger)
    {
        _gsmtcService = gsmtcService;
        _settingsService = settingsService;
        _localizationService = localizationService;
        _logger = logger;
    }

    public void Initialize()
    {
        if (_initialized) return;
        _initialized = true;

        // Third-party widgets require the Windows 11 22H2 widgets board (build 22621+).
        if (!WidgetSupport.IsSupported) return;

        _gsmtcService.PropertyChanged += OnGsmtcServicePropertyChanged;
        _settingsService.AppSettings.WidgetSettings.PropertyChanged += OnWidgetSettingsPropertyChanged;

        PublishSnapshot(force: true);

        _commandTask = Task.Run(() => RunCommandServerAsync(_commandCts.Token));

        _logger.LogDebug("Windows widget live state service initialized.");
    }

    private void OnGsmtcServicePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(IGsmtcService.CurrentSongInfo)
            or nameof(IGsmtcService.CurrentLyricsData)
            or nameof(IGsmtcService.CurrentPosition)
            or nameof(IGsmtcService.CurrentIsPlaying))
        {
            _ = _debouncer.RunAsync(() => PublishSnapshot(force: false), 200);
        }
    }

    private void OnWidgetSettingsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        _ = _debouncer.RunAsync(() => PublishSnapshot(force: false), 100);
    }

    private void PublishSnapshot(bool force)
    {
        try
        {
            var snapshot = BuildSnapshot();

            if (!force && snapshot.ContentEquals(_lastWrittenSnapshot)) return;

            _lastWrittenSnapshot = snapshot;
            WidgetSnapshotStore.Write(snapshot);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to publish the Windows widget snapshot.");
        }
    }

    private WidgetSnapshot BuildSnapshot()
    {
        var settings = _settingsService.AppSettings.WidgetSettings;
        var song = _gsmtcService.CurrentSongInfo;
        var hasSong = !ReferenceEquals(song, SongInfoExtensions.Placeholder)
                      && !string.IsNullOrWhiteSpace(song.Title);

        var lines = _gsmtcService.CurrentLyricsData?.LyricsLines;
        var hasLyrics = lines is { Count: > 0 };
        var positionMs = _gsmtcService.CurrentPosition.TotalMilliseconds;

        var lyricLine = string.Empty;
        var nextLyricLine = string.Empty;
        var translationLine = string.Empty;

        if (hasSong && settings.ShowLyrics && hasLyrics)
        {
            var (currentIndex, nextIndex) = WidgetLyricsResolver.Resolve(lines, positionMs);

            if (currentIndex >= 0)
            {
                var current = lines![currentIndex];
                lyricLine = string.IsNullOrWhiteSpace(current.PrimaryText) ? "♪" : current.PrimaryText;
                translationLine = current.SecondaryText ?? string.Empty;
            }

            if (nextIndex >= 0)
            {
                nextLyricLine = lines![nextIndex].PrimaryText;
            }
        }

        var statusText = string.Empty;
        if (!hasSong)
        {
            statusText = _localizationService.GetLocalizedString("WidgetNothingPlaying");
        }
        else if (!hasLyrics)
        {
            statusText = _localizationService.GetLocalizedString("LyricsNotFound");
        }

        return new WidgetSnapshot
        {
            Title = hasSong ? song.Title : string.Empty,
            Artist = hasSong ? song.Artist : string.Empty,
            Album = hasSong ? song.Album : string.Empty,
            LyricLine = lyricLine,
            NextLyricLine = nextLyricLine,
            TranslationLine = translationLine,
            StatusText = statusText,
            HasSong = hasSong,
            HasLyrics = hasLyrics,
            IsPlaying = hasSong && _gsmtcService.CurrentIsPlaying,
            ShowLyrics = settings.ShowLyrics,
            ShowControls = settings.ShowPlaybackControls,
            PositionMs = (long)positionMs,
            DurationMs = (long)song.DurationMs,
            UpdatedAtUnixMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
        };
    }

    private async Task RunCommandServerAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(
                    WidgetConstants.CommandPipeName,
                    PipeDirection.In,
                    1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous);

                await server.WaitForConnectionAsync(token);

                using var reader = new StreamReader(server);
                var command = await reader.ReadLineAsync(token);
                DispatchCommand(command);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                if (token.IsCancellationRequested) break;

                _logger.LogDebug(ex, "Widget command pipe failed; retrying.");

                try
                {
                    await Task.Delay(500, token);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }

    private void DispatchCommand(string? rawCommand)
    {
        var command = rawCommand?.Trim().ToLowerInvariant();

        _logger.LogDebug("Widget command received: {Command}.", command);

        switch (command)
        {
            case WidgetConstants.PlayPauseVerb:
                _ = RunCommandAsync(() => _gsmtcService.CurrentIsPlaying
                    ? _gsmtcService.PauseAsync()
                    : _gsmtcService.PlayAsync(), command);
                break;
            case WidgetConstants.NextVerb:
                _ = RunCommandAsync(_gsmtcService.NextAsync, command);
                break;
            case WidgetConstants.PreviousVerb:
                _ = RunCommandAsync(_gsmtcService.PreviousAsync, command);
                break;
        }
    }

    private async Task RunCommandAsync(Func<Task> action, string? command)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Widget command \"{Command}\" failed.", command);
        }
    }

    public void Dispose()
    {
        _gsmtcService.PropertyChanged -= OnGsmtcServicePropertyChanged;
        _settingsService.AppSettings.WidgetSettings.PropertyChanged -= OnWidgetSettingsPropertyChanged;

        _commandCts.Cancel();
        _commandCts.Dispose();
        _debouncer.Dispose();

        GC.SuppressFinalize(this);
    }
}
