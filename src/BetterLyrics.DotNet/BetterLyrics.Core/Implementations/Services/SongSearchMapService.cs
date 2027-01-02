using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Entities;
using LiteDB;
using Microsoft.Extensions.Logging;

namespace BetterLyrics.Core.Implementations.Services;

/// <summary>
/// Singleton Service
/// </summary>
public class SongSearchMapService : ISongSearchMapService
{
    private readonly IDatabaseService _databaseService;
    private readonly ILogger<SongSearchMapService> _logger;
    private readonly object _gate = new();
    private readonly Dictionary<MappingKey, MappedSongSearchQuery> _cache = [];
    private readonly HashSet<MappingKey> _dirtyKeys = [];
    private readonly HashSet<MappingKey> _deletedKeys = [];
    private readonly DebouncedPersistenceQueue _writeQueue;

    public SongSearchMapService(IDatabaseService databaseService, ILogger<SongSearchMapService> logger)
    {
        _databaseService = databaseService;
        _logger = logger;
        _writeQueue = new DebouncedPersistenceQueue(PersistPending);

        var col = _databaseService.SongSearchMapDb.GetCollection<MappedSongSearchQuery>("songSearchMap");

        try
        {
            col.DropIndex("OriginalTitle");
            col.DropIndex("OriginalArtist");
            col.DropIndex("OriginalAlbum");
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to drop legacy song search map indexes.");
        }

        LoadMappings();
    }

    private void LoadMappings()
    {
        try
        {
            lock (_gate)
            {
                _cache.Clear();

                foreach (var item in GetCollection().FindAll())
                {
                    _cache[KeyOf(item)] = item;
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to load song search mappings.");
        }
    }

    private ILiteCollection<MappedSongSearchQuery> GetCollection()
    {
        return _databaseService.SongSearchMapDb.GetCollection<MappedSongSearchQuery>("songSearchMap");
    }

    public Task SaveMappingAsync(MappedSongSearchQuery mapping)
    {
        var key = KeyOf(mapping);
        MappedSongSearchQuery stored;

        lock (_gate)
        {
            stored = (MappedSongSearchQuery)mapping.Clone();
            if (_cache.TryGetValue(key, out var existing))
            {
                stored.Id = existing.Id;
            }

            _cache[key] = stored;
            _dirtyKeys.Add(key);
            _deletedKeys.Remove(key);
        }

        _ = _writeQueue.Schedule();
        return Task.CompletedTask;
    }

    public MappedSongSearchQuery? TryGetMapping(SongInfo songInfo)
    {
        var key = KeyOf(songInfo);

        lock (_gate)
        {
            return _cache.TryGetValue(key, out var item)
                ? (MappedSongSearchQuery)item.Clone()
                : null;
        }
    }

    public async Task<MappedSongSearchQuery?> TryGetMappingAsync(SongInfo songInfo, CancellationToken token = default)
    {
        return await Task.FromResult(TryGetMapping(songInfo));
    }

    public async Task<(string Title, string Artist, string Album)> GetMappingAsync(SongInfo songInfo,
        CancellationToken token = default)
    {
        var mappedTitle = songInfo.Title;
        var mappedArtist = songInfo.Artist;
        var mappedAlbum = songInfo.Album;

        var mapped = await TryGetMappingAsync(songInfo, token);

        if (mapped != null)
        {
            mappedTitle = mapped.MappedTitle;
            mappedArtist = mapped.MappedArtist;
            mappedAlbum = mapped.MappedAlbum;
        }

        return (mappedTitle, mappedArtist, mappedAlbum);
    }

    public Task DeleteMappingAsync(MappedSongSearchQuery mapping)
    {
        var key = KeyOf(mapping);

        lock (_gate)
        {
            _cache.Remove(key);
            _dirtyKeys.Remove(key);
            _deletedKeys.Add(key);
        }

        _ = _writeQueue.Schedule();
        return Task.CompletedTask;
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
        List<MappingKey> dirty;
        List<MappingKey> deleted;

        lock (_gate)
        {
            if (_dirtyKeys.Count == 0 && _deletedKeys.Count == 0)
            {
                return;
            }

            dirty = [.. _dirtyKeys];
            deleted = [.. _deletedKeys];
            _dirtyKeys.Clear();
            _deletedKeys.Clear();
        }

        try
        {
            var col = GetCollection();

            foreach (var key in dirty)
            {
                MappedSongSearchQuery? item;
                lock (_gate)
                {
                    item = _cache.TryGetValue(key, out var cached)
                        ? (MappedSongSearchQuery)cached.Clone()
                        : null;
                }

                if (item == null)
                {
                    continue;
                }

                var existing = col.FindOne(x =>
                    x.OriginalTitle == key.Title &&
                    x.OriginalArtist == key.Artist &&
                    x.OriginalAlbum == key.Album);

                if (existing != null)
                {
                    existing.MappedTitle = item.MappedTitle;
                    existing.MappedArtist = item.MappedArtist;
                    existing.MappedAlbum = item.MappedAlbum;
                    existing.IsMarkedAsPureMusic = item.IsMarkedAsPureMusic;
                    existing.LyricsSearchProvider = item.LyricsSearchProvider;
                    col.Update(existing);

                    lock (_gate)
                    {
                        if (_cache.TryGetValue(key, out var cached))
                        {
                            cached.Id = existing.Id;
                        }
                    }

                    _logger.LogDebug("Updated song search mapping: {OriginalTitle} - {OriginalArtist} -> {MappedTitle} - {MappedArtist}.",
                        existing.OriginalTitle, existing.OriginalArtist, existing.MappedTitle, existing.MappedArtist);
                }
                else
                {
                    col.Insert(item);

                    lock (_gate)
                    {
                        if (_cache.TryGetValue(key, out var cached))
                        {
                            cached.Id = item.Id;
                        }
                    }

                    _logger.LogDebug("Created song search mapping: {OriginalTitle} - {OriginalArtist} -> {MappedTitle} - {MappedArtist}.",
                        item.OriginalTitle, item.OriginalArtist, item.MappedTitle, item.MappedArtist);
                }
            }

            foreach (var key in deleted)
            {
                var existing = col.FindOne(x =>
                    x.OriginalTitle == key.Title &&
                    x.OriginalArtist == key.Artist &&
                    x.OriginalAlbum == key.Album);

                if (existing != null)
                {
                    col.Delete(existing.Id);
                    _logger.LogDebug("Deleted song search mapping: {OriginalTitle} - {OriginalArtist}.",
                        key.Title, key.Artist);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to persist song search mappings.");
        }
    }

    private static MappingKey KeyOf(SongInfo songInfo) => new(songInfo.Title, songInfo.Artist, songInfo.Album);

    private static MappingKey KeyOf(MappedSongSearchQuery mapping) =>
        new(mapping.OriginalTitle, mapping.OriginalArtist, mapping.OriginalAlbum);

    private readonly record struct MappingKey(string Title, string Artist, string Album);
}