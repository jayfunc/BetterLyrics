using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Implementations.Services;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Entities;
using Microsoft.Extensions.Logging.Abstractions;

namespace BetterLyrics.Core.Tests.Implementations;

[TestClass]
public sealed class LyricsCacheServiceTests
{
    private string _directory = null!;
    private TestDatabaseService _database = null!;
    private LyricsCacheService _service = null!;

    [TestInitialize]
    public void Setup()
    {
        _directory = Path.Combine(Path.GetTempPath(), "BetterLyrics.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _database = new TestDatabaseService(Path.Combine(_directory, "lyrics.db"));
        _service = new LyricsCacheService(_database, NullLogger<LyricsCacheService>.Instance);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _database.Dispose();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [TestMethod]
    public async Task SaveThenGet_ReturnsCachedLyricsForTheSameProvider()
    {
        var song = Song();
        await _service.SaveLyricsAsync(song, Item(LyricsProvider.QQ, "[00:01.00]Hello"), CancellationToken.None);

        var found = await _service.GetLyricsAsync(song, LyricsProvider.QQ, CancellationToken.None);

        Assert.IsNotNull(found);
        Assert.AreEqual("[00:01.00]Hello", found.Raw);
        Assert.AreEqual(LyricsProvider.QQ, found.Provider);
    }

    [TestMethod]
    public async Task GetLyricsAsync_DoesNotReturnLyricsFromAnotherProvider()
    {
        var song = Song();
        await _service.SaveLyricsAsync(song, Item(LyricsProvider.QQ, "raw"), CancellationToken.None);

        Assert.IsNull(await _service.GetLyricsAsync(song, LyricsProvider.Kugou, CancellationToken.None));
    }

    [TestMethod]
    public async Task GetLyricsAsync_DoesNotReturnLyricsForAnotherSong()
    {
        await _service.SaveLyricsAsync(Song(), Item(LyricsProvider.QQ, "raw"), CancellationToken.None);

        Assert.IsNull(await _service.GetLyricsAsync(
            new SongInfo { Title = "Other", Artist = "Other", Album = "Other", DurationMs = 1 },
            LyricsProvider.QQ, CancellationToken.None));
    }

    [TestMethod]
    public async Task SaveLyricsAsync_UpdatesExistingEntryInsteadOfDuplicating()
    {
        var song = Song();
        await _service.SaveLyricsAsync(song, Item(LyricsProvider.QQ, "first"), CancellationToken.None);
        await _service.SaveLyricsAsync(song, Item(LyricsProvider.QQ, "second"), CancellationToken.None);

        var found = await _service.GetLyricsAsync(song, LyricsProvider.QQ, CancellationToken.None);
        var count = _database.LyricsCacheDb.GetCollection<LyricsCacheItem>("lyricsCache").Count();

        Assert.AreEqual(1, count);
        Assert.AreEqual("second", found?.Raw);
    }

    [TestMethod]
    public async Task SaveLyricsAsync_DoesNotMutateTheCallerItem()
    {
        var item = Item(LyricsProvider.QQ, "raw");

        await _service.SaveLyricsAsync(Song(), item, CancellationToken.None);

        Assert.IsNull(item.CacheKey);
    }

    [TestMethod]
    public async Task ClearCacheAsync_RemovesEverything()
    {
        await _service.SaveLyricsAsync(Song(), Item(LyricsProvider.QQ, "raw"), CancellationToken.None);

        await _service.ClearCacheAsync();

        Assert.IsNull(await _service.GetLyricsAsync(Song(), LyricsProvider.QQ, CancellationToken.None));
    }

    [TestMethod]
    public async Task SaveLyricsAsync_SetsUpdatedAt()
    {
        var before = DateTime.UtcNow.AddSeconds(-1);

        await _service.SaveLyricsAsync(Song(), Item(LyricsProvider.QQ, "raw"), CancellationToken.None);

        var found = await _service.GetLyricsAsync(Song(), LyricsProvider.QQ, CancellationToken.None);
        Assert.IsNotNull(found);
        Assert.IsTrue(found.UpdatedAt >= before);
    }

    [TestMethod]
    public async Task PruneAsync_RemovesExpiredEntriesAndKeepsFreshOnes()
    {
        var col = _database.LyricsCacheDb.GetCollection<LyricsCacheItem>("lyricsCache");
        col.Insert(new LyricsCacheItem
        {
            CacheKey = "expired-key",
            Provider = LyricsProvider.QQ,
            Raw = "old",
            UpdatedAt = DateTime.UtcNow - LyricsCacheService.MaxAge - TimeSpan.FromDays(1)
        });
        await _service.SaveLyricsAsync(Song(), Item(LyricsProvider.QQ, "fresh"), CancellationToken.None);

        await _service.PruneAsync();

        Assert.IsNull(col.FindOne(x => x.CacheKey == "expired-key"));
        Assert.IsNotNull(await _service.GetLyricsAsync(Song(), LyricsProvider.QQ, CancellationToken.None));
    }

    [TestMethod]
    public async Task PruneAsync_TrimsToMaxEntriesKeepingNewest()
    {
        var col = _database.LyricsCacheDb.GetCollection<LyricsCacheItem>("lyricsCache");
        var now = DateTime.UtcNow;
        var items = Enumerable.Range(0, LyricsCacheService.MaxEntries + 3)
            .Select(i => new LyricsCacheItem
            {
                CacheKey = $"key-{i}",
                Provider = LyricsProvider.QQ,
                Raw = "raw",
                UpdatedAt = now.AddMinutes(-i)
            })
            .ToList();
        col.InsertBulk(items);

        await _service.PruneAsync();

        Assert.AreEqual(LyricsCacheService.MaxEntries, col.Count());
        var oldestKey = $"key-{LyricsCacheService.MaxEntries + 2}";
        Assert.IsNotNull(col.FindOne(x => x.CacheKey == "key-0"));
        Assert.IsNull(col.FindOne(x => x.CacheKey == oldestKey));
    }

    private static SongInfo Song()
    {
        return new SongInfo
        {
            Title = "Song",
            Artist = "Artist",
            Album = "Album",
            DurationMs = 200_000
        };
    }

    private static LyricsCacheItem Item(LyricsProvider provider, string raw)
    {
        return new LyricsCacheItem
        {
            Provider = provider,
            Raw = raw,
            Title = "Song",
            Artist = "Artist",
            Album = "Album",
            Duration = 200
        };
    }
}