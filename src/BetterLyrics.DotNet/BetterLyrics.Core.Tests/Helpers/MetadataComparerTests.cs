using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Models;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class MetadataComparerTests
{
    [TestMethod]
    public void IdenticalMetadata_ReturnsPerfectScore()
    {
        var score = MetadataComparer.CalculateScore(CreateSong(), "Song", "Artist", "Album", 200);

        Assert.AreEqual(100, score);
    }

    [TestMethod]
    public void DurationWithinOneSecond_IsStillPerfect()
    {
        Assert.AreEqual(100, MetadataComparer.CalculateScore(CreateSong(), "Song", "Artist", "Album", 201));
        Assert.AreEqual(100, MetadataComparer.CalculateScore(CreateSong(), "Song", "Artist", "Album", 199));
    }

    [TestMethod]
    public void DurationDifference_ReducesScoreLinearly()
    {
        var perfect = MetadataComparer.CalculateScore(CreateSong(), "Song", "Artist", "Album", 200);
        var close = MetadataComparer.CalculateScore(CreateSong(), "Song", "Artist", "Album", 205);
        var far = MetadataComparer.CalculateScore(CreateSong(), "Song", "Artist", "Album", 215);

        Assert.IsGreaterThan(far, close);
        Assert.IsLessThan(perfect, close);
        Assert.AreEqual(70, far, "Only the three fully matching text fields should remain.");
    }

    [TestMethod]
    public void MetadataMismatch_ReducesScore()
    {
        var score = MetadataComparer.CalculateScore(CreateSong(), "Completely Different", "Nobody", "Unknown", 200);

        Assert.IsLessThan(50, score);
    }

    [TestMethod]
    public void MissingRemoteDuration_DoesNotContribute()
    {
        Assert.AreEqual(70, MetadataComparer.CalculateScore(CreateSong(), "Song", "Artist", "Album", null));
    }

    [TestMethod]
    public void WithoutMetadata_ComparesSortedFileNameFingerprints()
    {
        var song = new SongInfo
        {
            Title = "",
            Artist = "",
            Album = "",
            DurationMs = 0,
            LinkedFileName = "Artist - Song.flac"
        };

        var score = MetadataComparer.CalculateScore(
            song, compareTitle: null, compareArtist: null, compareAlbum: null,
            compareDuration: 200, compareFileName: "Song - Artist.mp3");

        Assert.AreEqual(100, score);
    }

    [TestMethod]
    public void ArrayOverload_PicksBestCandidatePerField()
    {
        var score = MetadataComparer.CalculateScore(
            CreateSong(),
            ["Wrong", "Song"],
            ["Nobody", "Artist"],
            ["Unknown", "Album"],
            200);

        Assert.AreEqual(100, score);
    }

    [TestMethod]
    public void CaseAndWhitespace_AreIgnored()
    {
        var score = MetadataComparer.CalculateScore(
            CreateSong(), "  song ", "ARTIST", "album ", 200);

        Assert.AreEqual(100, score);
    }

    private static SongInfo CreateSong()
    {
        return new SongInfo
        {
            Title = "Song",
            Artist = "Artist",
            Album = "Album",
            DurationMs = 200_000
        };
    }
}