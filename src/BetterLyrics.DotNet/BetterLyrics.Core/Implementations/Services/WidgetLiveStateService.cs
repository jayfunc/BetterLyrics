using BetterLyrics.Core.Constants;
using BetterLyrics.Core.Extensions;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Helpers.Widget;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Messages.Playback;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Lyrics;
using BetterLyrics.Core.Models.Widget;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging;
using System.ComponentModel;
using System.IO.Pipes;
using System.Security.Cryptography;

namespace BetterLyrics.Core.Implementations.Services;

/// <summary>
/// Singleton Service
/// </summary>
public partial class WidgetLiveStateService : IWidgetLiveStateService, IDisposable,
    IRecipient<LyricsOffsetChangedMessage>,
    IRecipient<CurrentSongInfoMetadataChangedMessage>
{
    private readonly IGsmtcService _gsmtcService;
    private readonly ISettingsService _settingsService;
    private readonly ILocalizationService _localizationService;
    private readonly ILyricsOffsetService _lyricsOffsetService;
    private readonly ILogger<WidgetLiveStateService> _logger;
    private readonly Debouncer _debouncer = new();
    private readonly SemaphoreSlim _albumArtGate = new(1, 1);
    private readonly object _publishGate = new();

    private readonly CancellationTokenSource _commandCts = new();
    private Task? _commandTask;
    private Timer? _heartbeatTimer;
    private WidgetSnapshot? _lastWrittenSnapshot;
    private string _albumArtVersion = "";
    private string _albumArtSongKey = "";
    private bool _initialized;
    private bool _stopped;

    public WidgetLiveStateService(
        IGsmtcService gsmtcService,
        ISettingsService settingsService,
        ILocalizationService localizationService,
        ILyricsOffsetService lyricsOffsetService,
        ILogger<WidgetLiveStateService> logger)
    {
        _gsmtcService = gsmtcService;
        _settingsService = settingsService;
        _localizationService = localizationService;
        _lyricsOffsetService = lyricsOffsetService;
        _logger = logger;
    }

    public void Initialize()
    {
        if (_initialized)
        {
            return;
        }

        // Third-party widgets require the Windows 11 22H2 widgets board (build 22621+).
        if (!WidgetSupport.IsSupported)
        {
            return;
        }

        _initialized = true;

        _gsmtcService.PropertyChanged += OnGsmtcServicePropertyChanged;
        _settingsService.AppSettings.WidgetSettings.PropertyChanged += OnWidgetSettingsPropertyChanged;
        WeakReferenceMessenger.Default.RegisterAll(this);

        PublishSnapshot(force: true);
        _ = UpdateAlbumArtAsync();

        // The provider treats old snapshots as a closed app, so keep the timestamp fresh while running.
        _heartbeatTimer = new Timer(
            _ => PublishSnapshot(force: true),
            null,
            WidgetConstants.SnapshotHeartbeatMilliseconds,
            WidgetConstants.SnapshotHeartbeatMilliseconds);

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

        if (e.PropertyName == nameof(IGsmtcService.AlbumArtBytes))
        {
            _ = UpdateAlbumArtAsync();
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
            lock (_publishGate)
            {
                if (_stopped)
                {
                    return;
                }

                var snapshot = BuildSnapshot();

                if (!force && snapshot.ContentEquals(_lastWrittenSnapshot))
                {
                    return;
                }

                _lastWrittenSnapshot = snapshot;
                WidgetSnapshotStore.Write(snapshot);
            }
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

        var lyricsData = _gsmtcService.CurrentLyricsData;
        var lines = lyricsData?.LyricsLines;
        var hasLyrics = lines is { Count: > 0 } && !ReferenceEquals(lyricsData, LyricsDataExtensions.NotFoundPlaceholder);
        var positionMs = _gsmtcService.CurrentPosition.TotalMilliseconds +
                         _gsmtcService.GetEffectiveLyricsOffsetMs(_lyricsOffsetService);

        var secondPreviousLyricLine = string.Empty;
        var previousLyricLine = string.Empty;
        var lyricLine = string.Empty;
        var nextLyricLine = string.Empty;
        var secondNextLyricLine = string.Empty;
        var translationLine = string.Empty;

        if (hasSong && settings.ShowLyrics && hasLyrics)
        {
            var context = WidgetLyricsResolver.ResolveWindow(lines, positionMs, 2, 2, song.Title, song.Artist);

            secondPreviousLyricLine = GetContextLine(lines!, context.PreviousIndexes, 1);
            previousLyricLine = GetContextLine(lines!, context.PreviousIndexes, 0);
            secondNextLyricLine = GetContextLine(lines!, context.NextIndexes, 1);
            nextLyricLine = GetContextLine(lines!, context.NextIndexes, 0);

            if (context.CurrentIndex >= 0)
            {
                var current = lines![context.CurrentIndex];
                lyricLine = current.PrimaryText;
                translationLine = current.SecondaryText ?? string.Empty;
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
            SecondPreviousLyricLine = secondPreviousLyricLine,
            PreviousLyricLine = previousLyricLine,
            LyricLine = lyricLine,
            NextLyricLine = nextLyricLine,
            SecondNextLyricLine = secondNextLyricLine,
            TranslationLine = translationLine,
            StatusText = statusText,
            AlbumArtVersion = hasSong && _albumArtSongKey.Length > 0 && _albumArtSongKey == GetSongKey(song)
                ? _albumArtVersion
                : "",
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

    private static string GetContextLine(IReadOnlyList<LyricsLine> lines, IReadOnlyList<int> indexes, int position)
    {
        return position < indexes.Count ? lines[indexes[position]].PrimaryText : string.Empty;
    }

    private static string GetSongKey(SongInfo song) => $"{song.Title}\u001F{song.Artist}";

    private string GetCurrentSongKey()
    {
        var song = _gsmtcService.CurrentSongInfo;
        return ReferenceEquals(song, SongInfoExtensions.Placeholder) || string.IsNullOrWhiteSpace(song.Title)
            ? ""
            : GetSongKey(song);
    }

    private async Task UpdateAlbumArtAsync()
    {
        try
        {
            var bytes = _gsmtcService.AlbumArtBytes;
            var songKey = GetCurrentSongKey();
            var changed = false;

            await _albumArtGate.WaitAsync();
            try
            {
                byte[]? small = null;

                if (songKey.Length > 0 && bytes is { Length: > 0 })
                {
                    small = await AlbumArtImageHelper.DownscaleAsync(bytes, WidgetConstants.AlbumArtMaxEdge);
                }

                if (small is { Length: > 0 })
                {
                    var version = Convert.ToHexString(SHA256.HashData(small))[..16];

                    if (version != _albumArtVersion || songKey != _albumArtSongKey)
                    {
                        WriteAlbumArtFile(small);
                        _albumArtVersion = version;
                        _albumArtSongKey = songKey;
                        changed = true;
                    }
                }
                else if (_albumArtVersion.Length > 0 || _albumArtSongKey.Length > 0)
                {
                    TryDeleteAlbumArtFile();
                    _albumArtVersion = "";
                    _albumArtSongKey = "";
                    changed = true;
                }
            }
            finally
            {
                _albumArtGate.Release();
            }

            if (changed)
            {
                PublishSnapshot(force: false);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to publish the widget album art.");
        }
    }

    private static void WriteAlbumArtFile(byte[] bytes)
    {
        var path = PathHelper.WidgetAlbumArtPath;
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var tempPath = path + ".tmp";
        File.WriteAllBytes(tempPath, bytes);
        File.Move(tempPath, path, true);
    }

    private static void TryDeleteAlbumArtFile()
    {
        try
        {
            if (File.Exists(PathHelper.WidgetAlbumArtPath))
            {
                File.Delete(PathHelper.WidgetAlbumArtPath);
            }
        }
        catch
        {
            // Best effort: a stale cover must never break the widget.
        }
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
                if (token.IsCancellationRequested)
                {
                    break;
                }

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

    public void Receive(LyricsOffsetChangedMessage message)
    {
        _ = _debouncer.RunAsync(() => PublishSnapshot(force: false), 100);
    }

    public void Receive(CurrentSongInfoMetadataChangedMessage message)
    {
        // 封面字节可能没变（引用复用了同一张图），但歌曲标识已变，需要刷新封面对应的歌曲键
        _ = UpdateAlbumArtAsync();
        _ = _debouncer.RunAsync(() => PublishSnapshot(force: false), 200);
    }

    public void Dispose()
    {
        _gsmtcService.PropertyChanged -= OnGsmtcServicePropertyChanged;
        _settingsService.AppSettings.WidgetSettings.PropertyChanged -= OnWidgetSettingsPropertyChanged;
        WeakReferenceMessenger.Default.UnregisterAll(this);

        lock (_publishGate)
        {
            _stopped = true;
        }

        _heartbeatTimer?.Dispose();
        _heartbeatTimer = null;

        _commandCts.Cancel();
        _commandCts.Dispose();
        _debouncer.Dispose();
        _albumArtGate.Dispose();

        // The provider runs in its own process; tell it the playback session ended so the
        // widget doesn't keep showing a paused/playing card for an app that was closed.
        if (_initialized)
        {
            PublishIdleSnapshot();
        }

        GC.SuppressFinalize(this);
    }

    private void PublishIdleSnapshot()
    {
        try
        {
            var snapshot = new WidgetSnapshot
            {
                ShowLyrics = true,
                StatusText = _localizationService.GetLocalizedString("WidgetNothingPlaying"),
                UpdatedAtUnixMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            };

            lock (_publishGate)
            {
                _lastWrittenSnapshot = snapshot;
                WidgetSnapshotStore.Write(snapshot);
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to publish the idle widget snapshot.");
        }
    }
}
