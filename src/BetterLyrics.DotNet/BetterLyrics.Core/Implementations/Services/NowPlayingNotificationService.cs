using BetterLyrics.Core.Extensions;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Models;
using Microsoft.Extensions.Logging;
using System.ComponentModel;

namespace BetterLyrics.Core.Implementations.Services;

/// <summary>
/// Singleton Service
/// </summary>
public class NowPlayingNotificationService : INowPlayingNotificationService
{
    private readonly IGsmtcService _gsmtcService;
    private readonly INowPlayingToastProvider _nowPlayingToastProvider;
    private readonly ISettingsService _settingsService;
    private readonly ISongSearchMapService _songSearchMapService;
    private readonly ILogger<NowPlayingNotificationService> _logger;
    private readonly Debouncer _debouncer = new();
    private const int AlbumArtWaitTimeoutMs = 1200;

    private SongInfo _lastNotifiedSong = SongInfoExtensions.Placeholder;

    public NowPlayingNotificationService(
        IGsmtcService gsmtcService,
        INowPlayingToastProvider nowPlayingToastProvider,
        ISettingsService settingsService,
        ISongSearchMapService songSearchMapService,
        ILogger<NowPlayingNotificationService> logger)
    {
        _gsmtcService = gsmtcService;
        _nowPlayingToastProvider = nowPlayingToastProvider;
        _settingsService = settingsService;
        _songSearchMapService = songSearchMapService;
        _logger = logger;
    }

    public void Initialize()
    {
        _logger.LogDebug("Now playing notification service initialized.");
        _gsmtcService.PropertyChanged += GsmtcService_PropertyChanged;
    }

    private void GsmtcService_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IGsmtcService.CurrentSongInfo) || e.PropertyName == nameof(IGsmtcService.AlbumArtBytes))
        {
            if (_settingsService.AppSettings.GeneralSettings.ShowNowPlayingNotification)
            {
                _ = _debouncer.RunAsync(async token =>
                {
                    await Task.Delay(200, token); // Small delay to let album art load

                    if (token.IsCancellationRequested)
                    {
                        return;
                    }

                    var currentSong = _gsmtcService.CurrentSongInfo;

                    if (currentSong == SongInfoExtensions.Placeholder)
                    {
                        return;
                    }

                    // 同一首歌：封面迟到时原位刷新正在显示的 Toast，不重新弹出
                    if (IsSameSong(_lastNotifiedSong, currentSong))
                    {
                        var lateAlbumArt = _gsmtcService.AlbumArtBytes;
                        if (lateAlbumArt != null && lateAlbumArt.Length > 0)
                        {
                            await _nowPlayingToastProvider.UpdateAlbumArtAsync(lateAlbumArt);
                        }

                        return;
                    }

                    // 等待当前歌曲的封面解析结束（成功或无封面），避免弹出时封面区域空白
                    await _gsmtcService.WaitForAlbumArtAsync(TimeSpan.FromMilliseconds(AlbumArtWaitTimeoutMs), token);
                    if (token.IsCancellationRequested)
                    {
                        return;
                    }

                    currentSong = _gsmtcService.CurrentSongInfo;
                    if (currentSong == SongInfoExtensions.Placeholder)
                    {
                        return;
                    }

                    if (IsSameSong(_lastNotifiedSong, currentSong))
                    {
                        return;
                    }

                    var mappedInfo = await _songSearchMapService.GetMappingAsync(currentSong, token);
                    var displaySong = (SongInfo)currentSong.Clone();
                    displaySong.Title = mappedInfo.Title;
                    displaySong.Artist = mappedInfo.Artist;
                    displaySong.Album = mappedInfo.Album;

                    _lastNotifiedSong = currentSong;
                    var albumArt = _gsmtcService.AlbumArtBytes;
                    _logger.LogDebug("Showing now playing notification for {Title} - {Artist}.", currentSong.Title,
                        currentSong.Artist);
                    await _nowPlayingToastProvider.ShowAsync(displaySong, albumArt);

                    // 弹出过程中封面若刚好到达，补一次原位刷新
                    var latestAlbumArt = _gsmtcService.AlbumArtBytes;
                    if (!ReferenceEquals(latestAlbumArt, albumArt))
                    {
                        await _nowPlayingToastProvider.UpdateAlbumArtAsync(latestAlbumArt);
                    }
                });
            }
        }
    }

    private static bool IsSameSong(SongInfo left, SongInfo right) =>
        left.Title == right.Title && left.Artist == right.Artist;
}
