using BetterLyrics.Core.Extensions;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Models;

namespace BetterLyrics.Core.Tests.Extensions;

[TestClass]
public sealed class SongInfoExtensionsTests
{
    [TestMethod]
    public void GetCacheKey_IsStableAndIgnoresSurroundingWhitespace()
    {
        var first = new SongInfo
        {
            Title = " Song ",
            Artist = " Artist ",
            Album = " Album ",
            DurationMs = 200_000
        };
        var second = new SongInfo
        {
            Title = "Song",
            Artist = "Artist",
            Album = "Album",
            DurationMs = 200_400
        };

        Assert.AreEqual(first.GetCacheKey(), second.GetCacheKey());
        Assert.AreEqual(64, first.GetCacheKey().Length);
    }

    [TestMethod]
    public void GetCacheKey_ChangesWithMetadata()
    {
        var song = new SongInfo { Title = "A", Artist = "B", Album = "C", DurationMs = 100_000 };

        Assert.AreNotEqual(song.GetCacheKey(), song.WithTitle("Other").GetCacheKey());
        Assert.AreNotEqual(song.GetCacheKey(), song.WithArtist("Other").GetCacheKey());
        Assert.AreNotEqual(song.GetCacheKey(), song.WithAlbum("Other").GetCacheKey());
    }

    [TestMethod]
    public void WithMethods_UpdateAndReturnSameInstance()
    {
        var song = new SongInfo();

        Assert.AreSame(song, song.WithTitle("Title"));
        Assert.AreSame(song, song.WithArtist("Artist"));
        Assert.AreSame(song, song.WithAlbum("Album"));
        Assert.AreSame(song, song.WithSongId("id-1"));

        Assert.AreEqual("Title", song.Title);
        Assert.AreEqual("Artist", song.Artist);
        Assert.AreEqual("Album", song.Album);
        Assert.AreEqual("id-1", song.SongId);
    }

    [TestMethod]
    public void ToPlayHistoryItem_MapsFieldsAndFallsBackForMissingPlayer()
    {
        var startedAt = new DateTime(2024, 1, 2, 3, 4, 5, DateTimeKind.Local);
        var song = new SongInfo
        {
            Title = "Title",
            Artist = "Artist",
            Album = "Album",
            DurationMs = 123_000,
            PlayerId = null,
            StartedAt = startedAt.ToBinary()
        };

        var item = song.ToPlayHistoryItem(60_000);

        Assert.IsNotNull(item);
        Assert.AreEqual("Title", item.Title);
        Assert.AreEqual("Artist", item.Artist);
        Assert.AreEqual("Album", item.Album);
        Assert.AreEqual("N/A", item.PlayerId);
        Assert.AreEqual(123_000, item.TotalDurationMs);
        Assert.AreEqual(60_000, item.DurationPlayedMs);
        Assert.AreEqual(startedAt, item.StartedAt);
    }

    [TestMethod]
    public void ToPlayHistoryItem_KeepsPlayerIdWhenPresent()
    {
        var song = new SongInfo { PlayerId = "player-1" };

        Assert.AreEqual("player-1", song.ToPlayHistoryItem(0)?.PlayerId);
    }

    [TestMethod]
    public void Placeholder_HasNeutralValues()
    {
        Assert.AreEqual("N/A", SongInfoExtensions.Placeholder.Title);
        Assert.AreEqual("N/A", SongInfoExtensions.Placeholder.Artist);
        Assert.AreEqual("N/A", SongInfoExtensions.Placeholder.Album);
        Assert.AreEqual(0, SongInfoExtensions.Placeholder.DurationMs);
    }
}

[TestClass]
public sealed class FileHelperTests
{
    [TestMethod]
    public void SanitizeFileName_ReplacesInvalidCharacters()
    {
        var invalid = Path.GetInvalidFileNameChars();
        var name = $"a{invalid[0]}b{invalid[^1]}c";

        Assert.AreEqual("a_b_c", FileHelper.SanitizeFileName(name));
    }

    [TestMethod]
    public void SanitizeFileName_UsesCustomReplacement()
    {
        var invalid = Path.GetInvalidFileNameChars();

        Assert.AreEqual("a b c", FileHelper.SanitizeFileName($"a{invalid[0]}b{invalid[^1]}c", ' '));
    }

    [TestMethod]
    public void SanitizeFileName_LeavesValidNamesUntouched()
    {
        Assert.AreEqual("Artist - Song [Remix].mp3", FileHelper.SanitizeFileName("Artist - Song [Remix].mp3"));
    }
}