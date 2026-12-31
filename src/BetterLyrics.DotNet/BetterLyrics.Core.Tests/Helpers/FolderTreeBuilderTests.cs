using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Entities;
using BetterLyrics.Core.Models.Settings;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class FolderTreeBuilderTests
{
    private string _root = null!;

    [TestInitialize]
    public void Setup()
    {
        _root = Path.Combine(Path.GetTempPath(), "BetterLyrics.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TestCleanup]
    public void Cleanup()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [TestMethod]
    public void Build_CreatesRootAndNestedFolders()
    {
        var config = new MediaFolder(_root) { Id = "f1", Name = "Library" };
        var tracks = new List<ExtendedTrack>
        {
            Track("f1", Path.Combine(_root, "Album", "Song.mp3")),
            Track("f1", Path.Combine(_root, "Album", "Second.mp3")),
            Track("f1", Path.Combine(_root, "Album", "Disc 1", "Third.mp3")),
            Track("f1", Path.Combine(_root, "TopLevel.flac"))
        };

        var roots = FolderTreeBuilder.Build(tracks, [config]);

        Assert.AreEqual(1, roots.Count);
        var root = roots[0];
        Assert.AreEqual("Library", root.FolderName);
        Assert.AreEqual("f1", root.MediaFolderId);
        Assert.AreEqual(FileSourceType.Local, root.SourceType);
        Assert.AreEqual(1, root.SubFolders.Count, "Only one top-level folder should exist.");

        var album = root.SubFolders[0];
        Assert.AreEqual("Album", album.FolderName);
        Assert.AreEqual(1, album.SubFolders.Count);
        Assert.AreEqual("Disc 1", album.SubFolders[0].FolderName);
    }

    [TestMethod]
    public void Build_IgnoresTracksWhoseFolderIsUnknown()
    {
        var config = new MediaFolder(_root) { Id = "f1", Name = "Library" };
        var tracks = new List<ExtendedTrack>
        {
            Track("missing", Path.Combine(_root, "Album", "Song.mp3"))
        };

        var roots = FolderTreeBuilder.Build(tracks, [config]);

        Assert.AreEqual(0, roots.Count);
    }

    [TestMethod]
    public void Build_SkipsTracksOutsideTheFolderBaseUri()
    {
        var config = new MediaFolder(_root) { Id = "f1", Name = "Library" };
        var tracks = new List<ExtendedTrack>
        {
            Track("f1", Path.Combine(Path.GetTempPath(), "Elsewhere", "Album", "Song.mp3"))
        };

        var roots = FolderTreeBuilder.Build(tracks, [config]);

        Assert.AreEqual(1, roots.Count);
        Assert.AreEqual(0, roots[0].SubFolders.Count);
    }

    [TestMethod]
    public void Build_DecodesFolderNamesFromTheUri()
    {
        var config = new MediaFolder(_root) { Id = "f1", Name = "Library" };
        var tracks = new List<ExtendedTrack>
        {
            Track("f1", Path.Combine(_root, "My Album", "Song.mp3"))
        };

        var roots = FolderTreeBuilder.Build(tracks, [config]);

        Assert.AreEqual("My Album", roots[0].SubFolders[0].FolderName);
    }

    [TestMethod]
    public void Build_CreatesOneRootPerConfiguredFolder()
    {
        var firstConfig = new MediaFolder(_root) { Id = "f1", Name = "First" };
        var secondRoot = Path.Combine(_root, "Second");
        var secondConfig = new MediaFolder(secondRoot) { Id = "f2", Name = "Second" };

        var tracks = new List<ExtendedTrack>
        {
            Track("f1", Path.Combine(_root, "A.mp3")),
            Track("f2", Path.Combine(secondRoot, "B.mp3"))
        };

        var roots = FolderTreeBuilder.Build(tracks, [firstConfig, secondConfig]);

        Assert.AreEqual(2, roots.Count);
        CollectionAssert.AreEquivalent(new[] { "First", "Second" },
            roots.Select(x => x.FolderName).ToArray());
    }

    private static ExtendedTrack Track(string folderId, string path)
    {
        return new ExtendedTrack(new FilesIndexItem
        {
            MediaFolderId = folderId,
            Uri = new Uri(Path.GetFullPath(path)).AbsoluteUri
        });
    }
}