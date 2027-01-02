using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Implementations.Services;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Entities;
using Microsoft.Extensions.Logging.Abstractions;

namespace BetterLyrics.Core.Tests.Implementations;

[TestClass]
public sealed class SongSearchMapServiceTests
{
    private string _directory = null!;
    private TestDatabaseService _database = null!;
    private SongSearchMapService _service = null!;

    [TestInitialize]
    public void Setup()
    {
        _directory = Path.Combine(Path.GetTempPath(), "BetterLyrics.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _database = new TestDatabaseService(Path.Combine(_directory, "search-map.db"));
        _service = new SongSearchMapService(_database, NullLogger<SongSearchMapService>.Instance);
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
    public async Task SaveThenTryGet_ReturnsMapping()
    {
        await _service.SaveMappingAsync(Mapping("Title", "Artist", "Album", "Mapped", "Mapped Artist"));

        var found = await _service.TryGetMappingAsync(Song("Title", "Artist", "Album"));

        Assert.IsNotNull(found);
        Assert.AreEqual("Mapped", found.MappedTitle);
        Assert.AreEqual("Mapped Artist", found.MappedArtist);
    }

    [TestMethod]
    public async Task SaveMapping_UpdatesExistingEntryForSameOriginalMetadata()
    {
        await _service.SaveMappingAsync(Mapping("Title", "Artist", "Album", "First", "Artist 1"));
        await _service.SaveMappingAsync(Mapping("Title", "Artist", "Album", "Second", "Artist 2"));

        var all = await _service.TryGetMappingAsync(Song("Title", "Artist", "Album"));

        Assert.IsNotNull(all);
        Assert.AreEqual("Second", all.MappedTitle);
        Assert.AreEqual("Artist 2", all.MappedArtist);
    }

    [TestMethod]
    public async Task TryGetMapping_ReturnsNullForUnknownSong()
    {
        Assert.IsNull(await _service.TryGetMappingAsync(Song("Unknown", "Nobody", "Nothing")));
    }

    [TestMethod]
    public async Task GetMappingAsync_FallsBackToOriginalMetadata()
    {
        var song = Song("Title", "Artist", "Album");

        var mapping = await _service.GetMappingAsync(song);

        Assert.AreEqual(("Title", "Artist", "Album"), mapping);
    }

    [TestMethod]
    public async Task GetMappingAsync_ReturnsMappedMetadata()
    {
        await _service.SaveMappingAsync(Mapping("Title", "Artist", "Album", "Mapped", "Mapped Artist", "Mapped Album"));

        var mapping = await _service.GetMappingAsync(Song("Title", "Artist", "Album"));

        Assert.AreEqual(("Mapped", "Mapped Artist", "Mapped Album"), mapping);
    }

    [TestMethod]
    public async Task DeleteMappingAsync_RemovesOnlyTheRequestedEntry()
    {
        await _service.SaveMappingAsync(Mapping("A", "Artist", "Album", "Mapped A", "Artist"));
        await _service.SaveMappingAsync(Mapping("B", "Artist", "Album", "Mapped B", "Artist"));

        await _service.DeleteMappingAsync(Mapping("A", "Artist", "Album", "Mapped A", "Artist"));

        Assert.IsNull(await _service.TryGetMappingAsync(Song("A", "Artist", "Album")));
        Assert.IsNotNull(await _service.TryGetMappingAsync(Song("B", "Artist", "Album")));
    }

    [TestMethod]
    public async Task SaveMapping_PersistsProviderAndPureMusicFlag()
    {
        var mapping = Mapping("Title", "Artist", "Album", "Mapped", "Artist");
        mapping.IsMarkedAsPureMusic = true;
        mapping.LyricsSearchProvider = LyricsProvider.QQ;

        await _service.SaveMappingAsync(mapping);
        var found = await _service.TryGetMappingAsync(Song("Title", "Artist", "Album"));

        Assert.IsNotNull(found);
        Assert.IsTrue(found.IsMarkedAsPureMusic);
        Assert.AreEqual(LyricsProvider.QQ, found.LyricsSearchProvider);
    }

    [TestMethod]
    public async Task SaveMapping_IsImmediateInMemory_AndPersistsAfterDebounce()
    {
        await _service.SaveMappingAsync(Mapping("Title", "Artist", "Album", "Mapped", "Artist"));

        Assert.IsNotNull(_service.TryGetMapping(Song("Title", "Artist", "Album")));
        Assert.IsNull(new SongSearchMapService(_database, NullLogger<SongSearchMapService>.Instance)
            .TryGetMapping(Song("Title", "Artist", "Album")));

        await _service.WaitForPendingWritesAsync();

        var persisted = new SongSearchMapService(_database, NullLogger<SongSearchMapService>.Instance)
            .TryGetMapping(Song("Title", "Artist", "Album"));
        Assert.IsNotNull(persisted);
        Assert.AreEqual("Mapped", persisted.MappedTitle);
    }

    private static SongInfo Song(string title, string artist, string album)
    {
        return new SongInfo { Title = title, Artist = artist, Album = album };
    }

    private static MappedSongSearchQuery Mapping(string title, string artist, string album,
        string mappedTitle, string mappedArtist, string mappedAlbum = "")
    {
        return new MappedSongSearchQuery
        {
            OriginalTitle = title,
            OriginalArtist = artist,
            OriginalAlbum = album,
            MappedTitle = mappedTitle,
            MappedArtist = mappedArtist,
            MappedAlbum = mappedAlbum
        };
    }
}