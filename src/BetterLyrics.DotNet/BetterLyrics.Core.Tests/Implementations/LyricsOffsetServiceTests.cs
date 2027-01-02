using BetterLyrics.Core.Constants;
using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Extensions;
using BetterLyrics.Core.Implementations.Services;
using BetterLyrics.Core.Messages.Playback;
using BetterLyrics.Core.Models;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging.Abstractions;

namespace BetterLyrics.Core.Tests.Implementations;

[TestClass]
public sealed class LyricsOffsetServiceTests
{
    private string _directory = null!;
    private TestDatabaseService _database = null!;
    private LyricsOffsetService _service = null!;

    [TestInitialize]
    public void Setup()
    {
        _directory = Path.Combine(Path.GetTempPath(), "BetterLyrics.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _database = new TestDatabaseService(Path.Combine(_directory, "lyrics-offset.db"));
        _service = new LyricsOffsetService(_database, NullLogger<LyricsOffsetService>.Instance);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _service.Flush();
        _database.Dispose();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [TestMethod]
    public void SetThenGet_ReturnsOffsetPerProvider()
    {
        var song = Song("Title", "Artist", "Album");

        _service.SetOffset(song, LyricsProvider.QQ, 300);

        Assert.AreEqual(300, _service.GetOffset(song, LyricsProvider.QQ));
        Assert.AreEqual(0, _service.GetOffset(song, LyricsProvider.LrcLib));
    }

    [TestMethod]
    public void SetOffset_UpdatesExistingEntry()
    {
        var song = Song("Title", "Artist", "Album");

        _service.SetOffset(song, LyricsProvider.LrcLib, 100);
        _service.SetOffset(song, LyricsProvider.LrcLib, -200);

        Assert.AreEqual(-200, _service.GetOffset(song, LyricsProvider.LrcLib));
    }

    [TestMethod]
    public void GetOffset_MatchesNormalizedSongMetadata()
    {
        _service.SetOffset(Song("  My   Song ", "THE Artist", "Album"), LyricsProvider.Netease, 500);

        var found = _service.GetOffset(Song("my song", "the artist", "  album  "), LyricsProvider.Netease);

        Assert.AreEqual(500, found);
    }

    [TestMethod]
    public void SetOffset_ClampsToAllowedRange()
    {
        var song = Song("Title", "Artist", "Album");

        Assert.AreEqual(LyricsOffset.MaxMs, _service.SetOffset(song, LyricsProvider.QQ, 999999));
        Assert.AreEqual(LyricsOffset.MaxMs, _service.GetOffset(song, LyricsProvider.QQ));

        Assert.AreEqual(LyricsOffset.MinMs, _service.SetOffset(song, LyricsProvider.QQ, -999999));
        Assert.AreEqual(LyricsOffset.MinMs, _service.GetOffset(song, LyricsProvider.QQ));
    }

    [TestMethod]
    public void SetOffset_ZeroRemovesEntry()
    {
        var song = Song("Title", "Artist", "Album");
        _service.SetOffset(song, LyricsProvider.QQ, 300);

        var applied = _service.SetOffset(song, LyricsProvider.QQ, 0);

        Assert.AreEqual(0, applied);
        Assert.AreEqual(0, _service.GetOffset(song, LyricsProvider.QQ));

        _service.Flush();
        Assert.AreEqual(0, new LyricsOffsetService(_database, NullLogger<LyricsOffsetService>.Instance)
            .GetOffset(song, LyricsProvider.QQ));
    }

    [TestMethod]
    public void ResetOffset_RemovesOnlyRequestedProvider()
    {
        var song = Song("Title", "Artist", "Album");
        _service.SetOffset(song, LyricsProvider.QQ, 300);
        _service.SetOffset(song, LyricsProvider.LrcLib, -150);

        _service.ResetOffset(song, LyricsProvider.QQ);

        Assert.AreEqual(0, _service.GetOffset(song, LyricsProvider.QQ));
        Assert.AreEqual(-150, _service.GetOffset(song, LyricsProvider.LrcLib));
    }

    [TestMethod]
    public void GetOffsets_ReturnsOnlyNonZeroEntriesForRequestedSong()
    {
        var song = Song("Title", "Artist", "Album");
        var otherSong = Song("Other", "Artist", "Album");
        _service.SetOffset(song, LyricsProvider.QQ, 300);
        _service.SetOffset(song, LyricsProvider.LrcLib, -150);
        _service.SetOffset(otherSong, LyricsProvider.Netease, 500);

        var offsets = _service.GetOffsets(song);

        Assert.AreEqual(2, offsets.Count);
        CollectionAssert.AreEquivalent(
            new[] { (LyricsProvider.QQ, 300), (LyricsProvider.LrcLib, -150) },
            offsets.Select(x => (x.Provider!.Value, x.OffsetMs)).ToArray());
    }

    [TestMethod]
    public void Offset_PersistsAcrossServiceInstances()
    {
        var song = Song("Title", "Artist", "Album");
        _service.SetOffset(song, LyricsProvider.LocalLrcFile, 400);

        _service.Flush();
        var reloaded = new LyricsOffsetService(_database, NullLogger<LyricsOffsetService>.Instance);

        Assert.AreEqual(400, reloaded.GetOffset(song, LyricsProvider.LocalLrcFile));
    }

    [TestMethod]
    public async Task SetOffset_IsImmediateInMemory_AndPersistsAfterDebounce()
    {
        var song = Song("Title", "Artist", "Album");
        _service.SetOffset(song, LyricsProvider.QQ, 300);

        Assert.AreEqual(300, _service.GetOffset(song, LyricsProvider.QQ));
        Assert.AreEqual(0, new LyricsOffsetService(_database, NullLogger<LyricsOffsetService>.Instance)
            .GetOffset(song, LyricsProvider.QQ));

        await _service.WaitForPendingWritesAsync();

        Assert.AreEqual(300, new LyricsOffsetService(_database, NullLogger<LyricsOffsetService>.Instance)
            .GetOffset(song, LyricsProvider.QQ));
    }

    [TestMethod]
    public void Offset_PlaceholderSongIsIgnored()
    {
        _service.SetOffset(SongInfoExtensions.Placeholder, LyricsProvider.QQ, 300);

        Assert.AreEqual(0, _service.GetOffset(SongInfoExtensions.Placeholder, LyricsProvider.QQ));
    }

    [TestMethod]
    public void SetOffset_SendsChangedMessage()
    {
        var song = Song("Title", "Artist", "Album");
        LyricsOffsetChangedMessage? received = null;

        void Handler(object recipient, LyricsOffsetChangedMessage message) => received = message;

        WeakReferenceMessenger.Default.Register<LyricsOffsetChangedMessage>(this, Handler);
        try
        {
            _service.SetOffset(song, LyricsProvider.QQ, 200);
        }
        finally
        {
            WeakReferenceMessenger.Default.Unregister<LyricsOffsetChangedMessage>(this);
        }

        Assert.IsNotNull(received);
        Assert.AreEqual(song.GetLyricsOffsetKey(), received.SongKey);
        Assert.AreEqual(LyricsProvider.QQ, received.Provider);
        Assert.AreEqual(200, received.OffsetMs);
    }

    private static SongInfo Song(string title, string artist, string album)
    {
        return new SongInfo { Title = title, Artist = artist, Album = album };
    }
}
