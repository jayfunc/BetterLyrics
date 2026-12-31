using BetterLyrics.Core.Constants;
using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Extensions;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Messages.Playback;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Entities;
using CommunityToolkit.Mvvm.Messaging;
using LiteDB;
using Microsoft.Extensions.Logging;

namespace BetterLyrics.Core.Implementations.Services;

/// <summary>
/// Singleton Service
/// </summary>
public class LyricsOffsetService : ILyricsOffsetService
{
    private readonly IDatabaseService _databaseService;
    private readonly ILogger<LyricsOffsetService> _logger;
    private readonly object _gate = new();
    private readonly Dictionary<LyricsOffsetKey, LyricsOffsetItem> _offsets = [];

    public LyricsOffsetService(IDatabaseService databaseService, ILogger<LyricsOffsetService> logger)
    {
        _databaseService = databaseService;
        _logger = logger;

        LoadOffsets();
    }

    private ILiteCollection<LyricsOffsetItem> GetCollection()
    {
        return _databaseService.LyricsOffsetDb.GetCollection<LyricsOffsetItem>("lyricsOffsets");
    }

    private void LoadOffsets()
    {
        try
        {
            lock (_gate)
            {
                _offsets.Clear();

                foreach (var item in GetCollection().FindAll())
                {
                    if (item.OffsetMs == 0)
                    {
                        continue;
                    }

                    _offsets[new LyricsOffsetKey(item.SongKey, item.Provider)] = item;
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to load lyrics offsets.");
        }
    }

    public int GetOffset(SongInfo songInfo, LyricsProvider? provider)
    {
        if (ReferenceEquals(songInfo, SongInfoExtensions.Placeholder))
        {
            return 0;
        }

        var key = new LyricsOffsetKey(songInfo.GetLyricsOffsetKey(), provider);

        lock (_gate)
        {
            return _offsets.TryGetValue(key, out var item) ? item.OffsetMs : 0;
        }
    }

    public int SetOffset(SongInfo songInfo, LyricsProvider? provider, int offsetMs)
    {
        if (ReferenceEquals(songInfo, SongInfoExtensions.Placeholder))
        {
            return 0;
        }

        offsetMs = Math.Clamp(offsetMs, LyricsOffset.MinMs, LyricsOffset.MaxMs);

        if (offsetMs == 0)
        {
            ResetOffset(songInfo, provider);
            return 0;
        }

        var songKey = songInfo.GetLyricsOffsetKey();
        var key = new LyricsOffsetKey(songKey, provider);
        var previousOffset = 0;

        lock (_gate)
        {
            if (_offsets.TryGetValue(key, out var existing))
            {
                previousOffset = existing.OffsetMs;

                existing.Title = songInfo.Title;
                existing.Artist = songInfo.Artist;
                existing.Album = songInfo.Album;
                existing.DurationMs = (int)Math.Round(songInfo.DurationMs);
                existing.OffsetMs = offsetMs;
                existing.UpdatedAt = DateTime.UtcNow;

                TrySave(existing, false);
            }
            else
            {
                var item = new LyricsOffsetItem
                {
                    SongKey = songKey,
                    Title = songInfo.Title,
                    Artist = songInfo.Artist,
                    Album = songInfo.Album,
                    DurationMs = (int)Math.Round(songInfo.DurationMs),
                    Provider = provider,
                    OffsetMs = offsetMs,
                    UpdatedAt = DateTime.UtcNow
                };

                // 数据库写入失败时仍保留本次会话内的偏移，避免界面显示与生效结果不一致
                TrySave(item, true);
                _offsets[key] = item;
            }
        }

        if (previousOffset != offsetMs)
        {
            WeakReferenceMessenger.Default.Send(new LyricsOffsetChangedMessage(songKey, provider, offsetMs));
        }

        return offsetMs;
    }

    public void ResetOffset(SongInfo songInfo, LyricsProvider? provider)
    {
        if (ReferenceEquals(songInfo, SongInfoExtensions.Placeholder))
        {
            return;
        }

        var songKey = songInfo.GetLyricsOffsetKey();
        var key = new LyricsOffsetKey(songKey, provider);
        var removed = false;

        lock (_gate)
        {
            if (_offsets.Remove(key, out var existing))
            {
                TryDelete(existing);
                removed = true;
            }
        }

        if (removed)
        {
            WeakReferenceMessenger.Default.Send(new LyricsOffsetChangedMessage(songKey, provider, 0));
        }
    }

    private bool TrySave(LyricsOffsetItem item, bool isNew)
    {
        try
        {
            var col = GetCollection();

            if (isNew)
            {
                col.Insert(item);
            }
            else
            {
                col.Update(item);
            }

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to save lyrics offset for {Title} - {Artist}.",
                item.Title, item.Artist);
            return false;
        }
    }

    private void TryDelete(LyricsOffsetItem item)
    {
        try
        {
            if (item.Id != 0)
            {
                GetCollection().Delete(item.Id);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to delete lyrics offset for {Title} - {Artist}.",
                item.Title, item.Artist);
        }
    }

    private readonly record struct LyricsOffsetKey(string SongKey, LyricsProvider? Provider);
}
