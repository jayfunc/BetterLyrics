using BetterLyrics.Core.Implementations.Services;
using BetterLyrics.Core.Models.Entities;
using Microsoft.Extensions.Logging.Abstractions;

namespace BetterLyrics.Core.Tests.Implementations;

[TestClass]
public sealed class PlayHistoryServiceTests
{
    private string _directory = null!;
    private string _databasePath = null!;
    private TestDatabaseService _database = null!;
    private PlayHistoryService _service = null!;
    private DateTime _now;

    [TestInitialize]
    public void Setup()
    {
        _directory = Path.Combine(Path.GetTempPath(), "BetterLyrics.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _databasePath = Path.Combine(_directory, "history.db");
        _database = new TestDatabaseService(_databasePath);
        _service = new PlayHistoryService(_database, NullLogger<PlayHistoryService>.Instance);
        _now = DateTime.UtcNow;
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
    public async Task AddLogAsync_StoresRecord()
    {
        await _service.AddLogAsync(Item("A", "Artist", "P1", _now.AddHours(-1), 200_000, 150_000));

        var logs = await _service.GetRecentLogsAsync();

        Assert.AreEqual(1, logs.Count);
        Assert.AreEqual("A", logs[0].Title);
    }

    [TestMethod]
    public async Task GetRecentLogsAsync_ReturnsNewestFirstAndHonorsLimit()
    {
        await _service.AddLogAsync(Item("Old", "Artist", "P1", _now.AddHours(-3), 100_000, 100_000));
        await _service.AddLogAsync(Item("New", "Artist", "P1", _now.AddHours(-1), 100_000, 100_000));
        await _service.AddLogAsync(Item("Middle", "Artist", "P1", _now.AddHours(-2), 100_000, 100_000));

        var logs = await _service.GetRecentLogsAsync(limit: 2);

        Assert.AreEqual(2, logs.Count);
        Assert.AreEqual("New", logs[0].Title);
        Assert.AreEqual("Middle", logs[1].Title);
    }

    [TestMethod]
    public async Task GetLogsByDateRangeAsync_FiltersInclusiveRange()
    {
        await _service.AddLogAsync(Item("Inside", "Artist", "P1", _now.AddHours(-2), 100_000, 100_000));
        await _service.AddLogAsync(Item("Outside", "Artist", "P1", _now.AddHours(-10), 100_000, 100_000));

        var logs = await _service.GetLogsByDateRangeAsync(_now.AddHours(-3), _now);

        Assert.AreEqual(1, logs.Count);
        Assert.AreEqual("Inside", logs[0].Title);
    }

    [TestMethod]
    public async Task GetTopSongsAsync_GroupsByTitleAndArtist()
    {
        await _service.AddLogAsync(Item("A", "Artist", "P1", _now.AddHours(-1), 100_000, 100_000));
        await _service.AddLogAsync(Item("A", "Artist", "P1", _now.AddHours(-2), 100_000, 100_000));
        await _service.AddLogAsync(Item("B", "Artist", "P1", _now.AddHours(-3), 100_000, 100_000));

        var top = await _service.GetTopSongsAsync(_now.AddDays(-1), _now, limit: 10);

        Assert.AreEqual(2, top.Count);
        Assert.AreEqual("A", top[0].Title);
        Assert.AreEqual(2, top[0].PlayCount);
        Assert.AreEqual("B", top[1].Title);
    }

    [TestMethod]
    public async Task GetTopArtistsAsync_SumsPlayedDuration()
    {
        await _service.AddLogAsync(Item("A", "Artist", "P1", _now.AddHours(-1), 200_000, 150_000));
        await _service.AddLogAsync(Item("B", "Artist", "P1", _now.AddHours(-2), 180_000, 120_000));
        await _service.AddLogAsync(Item("C", "Other", "P2", _now.AddHours(-3), 100_000, 50_000));

        var top = await _service.GetTopArtistsAsync(_now.AddDays(-1), _now);

        Assert.AreEqual(2, top.Count);
        Assert.AreEqual("Artist", top[0].Artist);
        Assert.AreEqual(2, top[0].PlayCount);
        Assert.AreEqual(270, top[0].TotalDurationSeconds, 1e-9);
        Assert.AreEqual("Other", top[1].Artist);
    }

    [TestMethod]
    public async Task GetTotalListeningDurationAsync_CountsAtMostFullTrackLength()
    {
        await _service.AddLogAsync(Item("A", "Artist", "P1", _now.AddHours(-1), 200_000, 150_000));
        await _service.AddLogAsync(Item("B", "Artist", "P1", _now.AddHours(-2), 180_000, 120_000));
        await _service.AddLogAsync(Item("C", "Other", "P2", _now.AddHours(-3), 100_000, 500_000));

        var total = await _service.GetTotalListeningDurationAsync(_now.AddDays(-1), _now);

        Assert.AreEqual(TimeSpan.FromMilliseconds(150_000 + 120_000 + 100_000), total);
    }

    [TestMethod]
    public async Task GetPlayerDistributionAsync_GroupsByPlayer()
    {
        await _service.AddLogAsync(Item("A", "Artist", "P1", _now.AddHours(-1), 100_000, 100_000));
        await _service.AddLogAsync(Item("B", "Artist", "P1", _now.AddHours(-2), 100_000, 100_000));
        await _service.AddLogAsync(Item("C", "Artist", "P2", _now.AddHours(-3), 100_000, 100_000));

        var distribution = await _service.GetPlayerDistributionAsync(_now.AddDays(-1), _now);

        Assert.AreEqual(2, distribution.Count);
        Assert.AreEqual("P1", distribution[0].PlayerId);
        Assert.AreEqual(2, distribution[0].Count);
        Assert.AreEqual("P2", distribution[1].PlayerId);
    }

    [TestMethod]
    public async Task DeleteLogAsync_RemovesSingleRecord()
    {
        var item = Item("A", "Artist", "P1", _now, 100_000, 100_000);
        await _service.AddLogAsync(item);

        await _service.DeleteLogAsync(item.Id);

        Assert.AreEqual(0, (await _service.GetRecentLogsAsync()).Count);
    }

    [TestMethod]
    public async Task ClearHistoryAsync_RemovesEverything()
    {
        await _service.AddLogAsync(Item("A", "Artist", "P1", _now, 100_000, 100_000));
        await _service.AddLogAsync(Item("B", "Artist", "P1", _now, 100_000, 100_000));

        await _service.ClearHistoryAsync();

        Assert.AreEqual(0, (await _service.GetRecentLogsAsync()).Count);
    }

    [TestMethod]
    public async Task GenerateTestDataAsync_AddsRecordsAndSkipsShortPlaybacks()
    {
        await _service.GenerateTestDataAsync(count: 50);

        var logs = await _service.GetRecentLogsAsync(limit: 1_000);

        Assert.IsTrue(logs.Count > 0);
        Assert.IsTrue(logs.All(x => x.DurationPlayedMs >= x.TotalDurationMs / 2));
    }

    private static PlayHistoryItem Item(string title, string artist, string playerId, DateTime startedAt,
        double totalMs, double playedMs)
    {
        return new PlayHistoryItem
        {
            Title = title,
            Artist = artist,
            Album = "Album",
            PlayerId = playerId,
            StartedAt = startedAt,
            TotalDurationMs = totalMs,
            DurationPlayedMs = playedMs
        };
    }

}