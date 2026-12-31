using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Extensions;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Entities;
using LiteDB;
using Microsoft.Extensions.Logging;

namespace BetterLyrics.Core.Implementations.Services;

/// <summary>
/// Singleton Service
/// </summary>
public class LyricsCacheService : ILyricsCacheService
{
    public const int MaxEntries = 1000;
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(90);

    private readonly IDatabaseService _databaseService;
    private readonly ILogger<LyricsCacheService> _logger;

    public LyricsCacheService(IDatabaseService databaseService, ILogger<LyricsCacheService> logger)
    {
        _databaseService = databaseService;
        _logger = logger;

        var col = _databaseService.LyricsCacheDb.GetCollection<LyricsCacheItem>("lyricsCache");
        col.EnsureIndex(x => x.CacheKey);
        col.EnsureIndex(x => x.Provider);
    }

    private ILiteCollection<LyricsCacheItem> GetCollection()
    {
        return _databaseService.LyricsCacheDb.GetCollection<LyricsCacheItem>("lyricsCache");
    }

    public async Task<LyricsCacheItem?> GetLyricsAsync(SongInfo songInfo, LyricsProvider provider, CancellationToken token)
    {
        var col = GetCollection();
        var key = songInfo.GetCacheKey();

        var existingItem = col.FindOne(x => x.CacheKey == key && x.Provider == provider);

        _logger.LogDebug("Lyrics cache {CacheStatus} for provider {Provider}: {Title} - {Artist}.",
            existingItem == null ? "miss" : "hit", provider, songInfo.Title, songInfo.Artist);

        return await Task.FromResult(existingItem);
    }

    public Task SaveLyricsAsync(SongInfo songInfo, LyricsCacheItem result, CancellationToken token)
    {
        var col = GetCollection();
        var key = songInfo.GetCacheKey();

        var existingItem = col.FindOne(x => x.CacheKey == key && x.Provider == result.Provider);

        if (existingItem == null)
        {
            var newItem = (LyricsCacheItem)result.Clone();
            newItem.CacheKey = key;
            newItem.UpdatedAt = DateTime.UtcNow;
            col.Insert(newItem);
        }
        else
        {
            existingItem.Title = result.Title;
            existingItem.Artist = result.Artist;
            existingItem.Album = result.Album;
            existingItem.Duration = result.Duration;

            existingItem.TransliterationProvider = result.TransliterationProvider;
            existingItem.TranslationProvider = result.TranslationProvider;

            existingItem.Raw = result.Raw;
            existingItem.Translation = result.Translation;

            existingItem.MatchPercentage = result.MatchPercentage;
            existingItem.Reference = result.Reference;
            existingItem.UpdatedAt = DateTime.UtcNow;

            col.Update(existingItem);
        }

        _logger.LogDebug("Lyrics cache saved for provider {Provider}: {Title} - {Artist}.", result.Provider,
            songInfo.Title, songInfo.Artist);

        return Task.CompletedTask;
    }

    public Task ClearCacheAsync()
    {
        var col = GetCollection();
        col.DeleteAll();
        _databaseService.LyricsCacheDb.Rebuild();
        _logger.LogInformation("Lyrics cache cleared and rebuilt.");
        return Task.CompletedTask;
    }

    public Task PruneAsync()
    {
        try
        {
            var col = GetCollection();
            col.EnsureIndex(x => x.UpdatedAt);

            var cutoff = DateTime.UtcNow - MaxAge;
            var removed = col.DeleteMany(x => x.UpdatedAt < cutoff);

            var count = col.Count();
            if (count > MaxEntries)
            {
                var excess = count - MaxEntries;
                var expired = col.Find(Query.All("UpdatedAt", Query.Ascending)).Take(excess).ToList();
                foreach (var item in expired)
                {
                    col.Delete(item.Id);
                }

                removed += expired.Count;
            }

            if (removed > 0)
            {
                _logger.LogInformation("Pruned {Count} expired lyrics cache entries.", removed);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to prune lyrics cache.");
        }

        return Task.CompletedTask;
    }
}