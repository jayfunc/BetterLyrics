using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Entities;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class M3uPlaylistFileTests
{
    private string _directory = null!;
    private string _playlistPath = null!;

    [TestInitialize]
    public void Setup()
    {
        _directory = Path.Combine(Path.GetTempPath(), "BetterLyrics.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _playlistPath = Path.Combine(_directory, "queue.m3u");
    }

    [TestCleanup]
    public void Cleanup()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [TestMethod]
    public void Read_KeepsHeaderCommentsAndExtInfTogether()
    {
        var secondPath = Path.Combine(_directory, "second.mp3");
        File.WriteAllLines(_playlistPath,
        [
            "#EXTM3U",
            "#EXTINF:123,Artist - Song",
            "sub/song.mp3",
            "",
            "#EXTINF:-1,Second",
            new Uri(secondPath).AbsoluteUri,
            "# trailing comment"
        ]);

        var entries = M3uPlaylistFile.Read(_playlistPath);

        Assert.AreEqual(4, entries.Count);

        CollectionAssert.AreEqual(new[] { "#EXTM3U" }, entries[0].RawLines);
        Assert.IsNull(entries[0].TrackPath);

        CollectionAssert.AreEqual(
            new[] { "#EXTINF:123,Artist - Song", "sub/song.mp3" },
            entries[1].RawLines);
        Assert.AreEqual(
            Path.GetFullPath(Path.Combine(_directory, "sub", "song.mp3")),
            entries[1].TrackPath);

        CollectionAssert.AreEqual(
            new[] { "", "#EXTINF:-1,Second", new Uri(secondPath).AbsoluteUri },
            entries[2].RawLines);
        Assert.AreEqual(Path.GetFullPath(secondPath), entries[2].TrackPath);

        CollectionAssert.AreEqual(new[] { "# trailing comment" }, entries[3].RawLines);
        Assert.IsNull(entries[3].TrackPath);
    }

    [TestMethod]
    public void Write_RoundTripsRawLines()
    {
        File.WriteAllLines(_playlistPath,
        [
            "#EXTM3U",
            "#EXTINF:1,A",
            "a.mp3",
            "#EXTINF:2,B",
            "b.mp3"
        ]);

        var entries = M3uPlaylistFile.Read(_playlistPath);
        M3uPlaylistFile.Write(_playlistPath, entries);

        var reread = M3uPlaylistFile.Read(_playlistPath);

        Assert.AreEqual(entries.Count, reread.Count);
        for (var i = 0; i < entries.Count; i++)
        {
            CollectionAssert.AreEqual(entries[i].RawLines, reread[i].RawLines);
            Assert.AreEqual(entries[i].TrackPath, reread[i].TrackPath);
        }
    }

    [TestMethod]
    public void GetTracks_ReturnsLibraryMatchesInPlaylistOrderWithoutDuplicates()
    {
        var a = CreateTrack(Path.Combine(_directory, "a.mp3"));
        var b = CreateTrack(Path.Combine(_directory, "b.mp3"));
        var c = CreateTrack(Path.Combine(_directory, "c.mp3"));

        var entries = new List<M3uPlaylistEntry>
        {
            M3uPlaylistFile.CreateTrackEntry(Path.Combine(_directory, "b.mp3")),
            M3uPlaylistFile.CreateTrackEntry(Path.Combine(_directory, "missing.mp3")),
            M3uPlaylistFile.CreateTrackEntry(Path.Combine(_directory, "a.mp3")),
            M3uPlaylistFile.CreateTrackEntry(Path.Combine(_directory, "b.mp3"))
        };

        var tracks = M3uPlaylistFile.GetTracks(entries, [a, b, c]);

        Assert.AreEqual(2, tracks.Count);
        Assert.AreSame(b, tracks[0]);
        Assert.AreSame(a, tracks[1]);
    }

    [TestMethod]
    public void Reorder_MovesEntriesIntoDisplayOrderAndKeepsOtherEntriesInPlace()
    {
        var a = CreateTrack(Path.Combine(_directory, "a.mp3"));
        var b = CreateTrack(Path.Combine(_directory, "b.mp3"));
        var c = CreateTrack(Path.Combine(_directory, "c.mp3"));

        var header = new M3uPlaylistEntry();
        header.RawLines.Add("#EXTM3U");

        var entries = new List<M3uPlaylistEntry>
        {
            header,
            M3uPlaylistFile.CreateTrackEntry(a.UriToPath()),
            M3uPlaylistFile.CreateTrackEntry(b.UriToPath()),
            M3uPlaylistFile.CreateTrackEntry(c.UriToPath())
        };

        var success = M3uPlaylistFile.Reorder([c, a], entries);

        Assert.IsTrue(success);
        CollectionAssert.AreEqual(new[] { "#EXTM3U" }, entries[0].RawLines);
        Assert.AreEqual(c.UriToPath(), entries[1].TrackPath);
        Assert.AreEqual(b.UriToPath(), entries[2].TrackPath);
        Assert.AreEqual(a.UriToPath(), entries[3].TrackPath);

        success = M3uPlaylistFile.Reorder([b, c, a], entries);

        Assert.IsTrue(success);
        Assert.AreEqual(b.UriToPath(), entries[1].TrackPath);
        Assert.AreEqual(c.UriToPath(), entries[2].TrackPath);
        Assert.AreEqual(a.UriToPath(), entries[3].TrackPath);
    }

    [TestMethod]
    public void Reorder_RejectsDuplicateOrUnknownTracks()
    {
        var a = CreateTrack(Path.Combine(_directory, "a.mp3"));
        var b = CreateTrack(Path.Combine(_directory, "b.mp3"));

        var entries = new List<M3uPlaylistEntry>
        {
            M3uPlaylistFile.CreateTrackEntry(a.UriToPath()),
            M3uPlaylistFile.CreateTrackEntry(b.UriToPath())
        };

        Assert.IsFalse(M3uPlaylistFile.Reorder([a, a], entries));
        Assert.IsFalse(M3uPlaylistFile.Reorder([a, CreateTrack(Path.Combine(_directory, "c.mp3"))], entries));

        Assert.AreEqual(a.UriToPath(), entries[0].TrackPath);
        Assert.AreEqual(b.UriToPath(), entries[1].TrackPath);
    }

    [TestMethod]
    public void Reorder_WithAFilteredSubset_OnlyReordersTheVisibleEntries()
    {
        var a = CreateTrack(Path.Combine(_directory, "a.mp3"));
        var b = CreateTrack(Path.Combine(_directory, "b.mp3"));
        var c = CreateTrack(Path.Combine(_directory, "c.mp3"));

        var entries = new List<M3uPlaylistEntry>
        {
            M3uPlaylistFile.CreateTrackEntry(a.UriToPath()),
            M3uPlaylistFile.CreateTrackEntry(b.UriToPath()),
            M3uPlaylistFile.CreateTrackEntry(c.UriToPath())
        };

        Assert.IsTrue(M3uPlaylistFile.Reorder([c, a], entries));
        Assert.AreEqual(c.UriToPath(), entries[0].TrackPath);
        Assert.AreEqual(b.UriToPath(), entries[1].TrackPath);
        Assert.AreEqual(a.UriToPath(), entries[2].TrackPath);
    }

    [TestMethod]
    public void Reorder_RejectsNonFileTracks()
    {
        var a = CreateTrack(Path.Combine(_directory, "a.mp3"));
        var remote = new ExtendedTrack(new FilesIndexItem { Uri = "https://example.com/song.mp3" });

        var entries = new List<M3uPlaylistEntry>
        {
            M3uPlaylistFile.CreateTrackEntry(a.UriToPath())
        };

        Assert.IsFalse(M3uPlaylistFile.Reorder([remote], entries));
    }

    [TestMethod]
    public void CreateTrackEntry_StoresAbsolutePath()
    {
        var entry = M3uPlaylistFile.CreateTrackEntry(Path.Combine(_directory, "relative.mp3"));

        Assert.AreEqual(Path.GetFullPath(Path.Combine(_directory, "relative.mp3")), entry.TrackPath);
        Assert.AreEqual(1, entry.RawLines.Count);
    }

    [TestMethod]
    public void GetTrackPath_HandlesFileUrisAndRejectsRemoteUris()
    {
        var path = Path.Combine(_directory, "song.mp3");
        var local = CreateTrack(path);
        Assert.AreEqual(Path.GetFullPath(path), M3uPlaylistFile.GetTrackPath(local));

        var remote = new ExtendedTrack(new FilesIndexItem { Uri = "https://example.com/song.mp3" });
        Assert.IsNull(M3uPlaylistFile.GetTrackPath(remote));

        var empty = new ExtendedTrack();
        Assert.IsNull(M3uPlaylistFile.GetTrackPath(empty));
    }

    private static ExtendedTrack CreateTrack(string path)
    {
        return new ExtendedTrack(new FilesIndexItem
        {
            MediaFolderId = "folder",
            Uri = new Uri(Path.GetFullPath(path)).AbsoluteUri
        });
    }
}

internal static class ExtendedTrackTestExtensions
{
    public static string UriToPath(this ExtendedTrack track)
    {
        return new Uri(track.Uri).LocalPath;
    }
}