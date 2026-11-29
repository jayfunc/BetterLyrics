using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Entities;

namespace BetterLyrics.Core.Tests.Models;

[TestClass]
public sealed class ExtendedTrackTests
{
    [TestMethod]
    public void LocalTrack_ExposesFileNameAndFolders()
    {
        var directory = Path.Combine(Path.GetTempPath(), "BetterLyrics", "Album");
        var path = Path.Combine(directory, "Song Name.mp3");
        var track = CreateTrack(new Uri(path).AbsoluteUri);

        Assert.AreEqual("Song Name.mp3", track.FileName);
        Assert.AreEqual("Album", track.ParentFolderName);
        Assert.AreEqual(directory, track.ParentFolderPath);
    }

    [TestMethod]
    public void RemoteTrack_ExposesDecodedFileNameAndFolders()
    {
        var track = CreateTrack("https://example.com/Music/My%20Album/Song%20Name.mp3");

        Assert.AreEqual("Song Name.mp3", track.FileName);
        Assert.AreEqual("My Album", track.ParentFolderName);
        Assert.AreEqual("https://example.com/Music/My%20Album/", track.ParentFolderPath);
    }

    [TestMethod]
    public void MissingUri_ReturnsEmptyPaths()
    {
        var track = new ExtendedTrack();

        Assert.AreEqual("", track.FileName);
        Assert.AreEqual("", track.ParentFolderName);
        Assert.AreEqual("", track.ParentFolderPath);
    }

    [TestMethod]
    public void MissingTitle_FallsBackToFileNameWithoutExtension()
    {
        var track = CreateTrack("https://example.com/Music/Song%20Name.mp3", fileName: "Song Name.mp3");

        Assert.AreEqual("Song Name", track.Title);
    }

    private static ExtendedTrack CreateTrack(string uri, string fileName = "")
    {
        return new ExtendedTrack(new FilesIndexItem
        {
            Uri = uri,
            FileName = fileName
        });
    }
}