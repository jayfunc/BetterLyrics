using BetterLyrics.Core.Constants;
using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Extensions;
using BetterLyrics.Core.Helpers;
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
    private readonly HashSet<LyricsOffsetKey> _dirtyKeys = [];
    private readonly DebouncedPersistenceQueue _writeQueue;

    public LyricsOffsetService(IDatabaseService databaseService, ILogger<LyricsOffsetService> logger)
    {
        _databaseService = databaseService;
        _logger = logger;

        _writeQueue = new DebouncedPersistenceQueue(PersistPending);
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

    public IReadOnlyList<LyricsOffsetItem> GetOffsets(SongInfo songInfo)
    {
        if (ReferenceEquals(songInfo, SongInfoExtensions.Placeholder))
        {
            return [];
        }

        var songKey = songInfo.GetLyricsOffsetKey();

        lock (_gate)
        {
            return _offsets.Values
                .Where(x => x.SongKey == songKey && x.OffsetMs != 0)
                .OrderByDescending(x => x.UpdatedAt)
                .ToList();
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
                _dirtyKeys.Add(key);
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

                _offsets[key] = item;
                _dirtyKeys.Add(key);
            }
        }

        _ = _writeQueue.Schedule();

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
            if (_offsets.Remove(key, out _))
            {
                _dirtyKeys.Add(key);
                removed = true;
            }
        }

        if (removed)
        {
            _ = _writeQueue.Schedule();
            WeakReferenceMessenger.Default.Send(new LyricsOffsetChangedMessage(songKey, provider, 0));
        }
    }

    public Task WaitForPendingWritesAsync()
    {
        return _writeQueue.WaitForPendingAsync();
    }

    public void Flush()
    {
        _writeQueue.Flush();
    }

    private void PersistPending()
    {
        List<LyricsOffsetKey> keys;

        lock (_gate)
        {
            if (_dirtyKeys.Count == 0)
            {
                return;
            }

            keys = [.. _dirtyKeys];
            _dirtyKeys.Clear();
        }

        foreach (var key in keys)
        {
            LyricsOffsetItem? snapshot;

            lock (_gate)
            {
                snapshot = _offsets.TryGetValue(key, out var item)
                    ? new LyricsOffsetItem
                    {
                        Id = item.Id,
                        SongKey = item.SongKey,
                        Title = item.Title,
                        Artist = item.Artist,
                        Album = item.Album,
                        DurationMs = item.DurationMs,
                        Provider = item.Provider,
                        OffsetMs = item.OffsetMs,
                        UpdatedAt = item.UpdatedAt
                    }
                    : null;
            }

            if (snapshot == null)
            {
                DeleteFromDatabase(key);
            }
            else
            {
                SaveToDatabase(key, snapshot);
            }
        }
    }

    private void SaveToDatabase(LyricsOffsetKey key, LyricsOffsetItem snapshot)
    {
        try
        {
            var col = GetCollection();

            if (snapshot.Id != 0)
            {
                col.Update(snapshot);
            }
            else
            {
                col.Insert(snapshot);

                lock (_gate)
                {
                    if (_offsets.TryGetValue(key, out var live))
                    {
                        live.Id = snapshot.Id;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to save lyrics offset for {Title} - {Artist}.",
                snapshot.Title, snapshot.Artist);
        }
    }

    private void DeleteFromDatabase(LyricsOffsetKey key)
    {
        try
        {
            var col = GetCollection();
            var existing = col.Find(x => x.SongKey == key.SongKey)
                .FirstOrDefault(x => x.Provider == key.Provider);

            if (existing != null)
            {
                col.Delete(existing.Id);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to delete lyrics offset for {SongKey} - {Provider}.",
                key.SongKey, key.Provider);
        }
    }

    private readonly record struct LyricsOffsetKey(string SongKey, LyricsProvider? Provider);
}
