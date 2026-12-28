using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Models;
using BetterLyrics.WinUI3.Extensions;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using WindowsMediaController;

namespace BetterLyrics.WinUI3.Providers;

/// <summary>
/// Singleton Provider
/// </summary>
public class MediaSessionProvider : IMediaSessionProvider
{
    private readonly MediaManager.MediaSession _session;
    private readonly ILogger<MediaSessionProvider> _logger;
    private readonly SemaphoreSlim _mediaPropsRefreshLock = new(1, 1);
    private MediaPropsSnapshot _snapshot;

    public string SessionId { get; }

    public MediaPropsSnapshot Snapshot => _snapshot;

    public string? Title { get; private set; }

    public string? Artist { get; private set; }

    public string? Album { get; private set; }

    public List<string>? Genres { get; private set; }

    public byte[]? Thumbnail { get; private set; }

    public SessionPlaybackStatus PlaybackStatus { get; private set; }

    public TimeSpan CurrentTime { get; private set; }

    public TimeSpan EndTime { get; private set; }

    public MediaSessionProvider(MediaManager.MediaSession session, ILogger<MediaSessionProvider> logger)
    {
        _session = session;
        _logger = logger;
        SessionId = session.Id;
        _snapshot = MediaPropsSnapshot.Empty(SessionId);

        // 初始化播放状态：MediaManager.Start() 期间的播放状态事件在 BetterLyrics 完成订阅前就已发出，
        // 若不在此读取，所有已存在的会话都会停留在默认的 Stopped，导致“正在播放的播放源优先”在选择时失效。
        RefreshPlaybackStatus();
    }

    public async Task TryRefreshMediaPropsAsync()
    {
        await _mediaPropsRefreshLock.WaitAsync();
        try
        {
            var mediaProperties = await _session.ControlSession?.TryGetMediaPropertiesAsync();

            var title = mediaProperties?.Title;
            var artist = mediaProperties?.Artist;
            var album = mediaProperties?.AlbumTitle;
            var albumArtist = mediaProperties?.AlbumArtist;
            var subtitle = mediaProperties?.Subtitle;
            var trackNumber = mediaProperties?.TrackNumber;
            var playbackType = mediaProperties?.PlaybackType.ToString();
            var genres = mediaProperties?.Genres?.ToList();

            // 封面读取失败不能拖累歌名/歌手等文字信息更新，失败时沿用上一张封面
            byte[]? thumbnail;
            string? thumbnailHash = null;
            if (mediaProperties == null)
            {
                thumbnail = null;
            }
            else
            {
                try
                {
                    thumbnail = await mediaProperties.Thumbnail.ToByteArrayAsync();
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "Failed to read thumbnail for session {SessionId}.", SessionId);
                    thumbnail = _snapshot.Thumbnail;
                    thumbnailHash = _snapshot.ThumbnailHash;
                }
            }

            if (thumbnail != null && thumbnailHash == null)
            {
                var previousThumbnail = _snapshot.Thumbnail;
                if (previousThumbnail != null && previousThumbnail.AsSpan().SequenceEqual(thumbnail))
                {
                    thumbnail = previousThumbnail;
                    thumbnailHash = _snapshot.ThumbnailHash;
                }
                else
                {
                    thumbnailHash = Convert.ToHexString(SHA256.HashData(thumbnail));
                }
            }

            Title = title;
            Artist = artist;
            Album = album;
            Genres = genres;
            Thumbnail = thumbnail;

            _snapshot = new MediaPropsSnapshot
            {
                SessionId = SessionId,
                Title = title,
                Artist = artist,
                Album = album,
                AlbumArtist = albumArtist,
                Subtitle = subtitle,
                TrackNumber = trackNumber,
                PlaybackType = playbackType,
                Genres = genres is null ? Array.Empty<string>() : genres,
                Thumbnail = thumbnail,
                ThumbnailHash = thumbnailHash,
            };
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to refresh media properties for session {SessionId}.", SessionId);
        }
        finally
        {
            _mediaPropsRefreshLock.Release();
        }
    }

    private void RefreshPlaybackStatus()
    {
        try
        {
            var playbackInfo = _session.ControlSession?.GetPlaybackInfo();
            if (playbackInfo != null)
            {
                PlaybackStatus = playbackInfo.PlaybackStatus switch
                {
                    Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing => SessionPlaybackStatus.Playing,
                    Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused => SessionPlaybackStatus.Paused,
                    _ => SessionPlaybackStatus.Stopped
                };
            }
            else
            {
                PlaybackStatus = SessionPlaybackStatus.Stopped;
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to refresh playback state for session {SessionId}.", SessionId);
            PlaybackStatus = SessionPlaybackStatus.Stopped;
        }
    }

    public Task TryRefreshPlaybackStateAsync()
    {
        RefreshPlaybackStatus();
        return Task.CompletedTask;
    }

    public async Task TryRefreshTimelinePropsAsync()
    {
        try
        {
            var timelineProperties = _session.ControlSession?.GetTimelineProperties();
            CurrentTime = timelineProperties?.Position ?? TimeSpan.Zero;
            EndTime = timelineProperties?.EndTime ?? TimeSpan.Zero;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to refresh timeline properties for session {SessionId}.", SessionId);
        }
    }

    public async Task TryChangePlaybackPositionAsync(TimeSpan timeSpan)
    {
        await _session.ControlSession.TryChangePlaybackPositionAsync(timeSpan.Ticks);
    }

    public async Task TryPauseAsync()
    {
        await _session.ControlSession.TryPauseAsync();
    }

    public async Task TryPlayAsync()
    {
        await _session.ControlSession.TryPlayAsync();
    }

    public async Task TrySkipNextAsync()
    {
        await _session.ControlSession.TrySkipNextAsync();
    }

    public async Task TrySkipPreviousAsync()
    {
        await _session.ControlSession.TrySkipPreviousAsync();
    }

    public async Task TryStopAsync()
    {
        await _session.ControlSession.TryStopAsync();
    }
}
