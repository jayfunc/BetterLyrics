using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Extensions;
using BetterLyrics.Core.Implementations.Services.FileSystemService.Providers;
using BetterLyrics.Core.Models.Entities;
using BetterLyrics.Core.Models.Settings;

namespace BetterLyrics.Core.Tests.Implementations;

[TestClass]
public sealed class LocalFileSystemTests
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
    public async Task ConnectAsync_SucceedsForExistingFolder()
    {
        var fileSystem = new LocalFileSystem(new MediaFolder(_root));

        Assert.IsTrue(await fileSystem.ConnectAsync());
    }

    [TestMethod]
    public async Task ConnectAsync_ThrowsForMissingFolder()
    {
        var missing = Path.Combine(_root, "missing");
        var fileSystem = new LocalFileSystem(new MediaFolder(missing));

        await Assert.ThrowsExactlyAsync<FileNotFoundException>(fileSystem.ConnectAsync);
    }

    [TestMethod]
    public void Constructor_RejectsNullConfiguration()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new LocalFileSystem(null!));
    }

    [TestMethod]
    public async Task GetFilesAsync_IncludesSupportedFilesAndDirectoriesOnly()
    {
        var song = Path.Combine(_root, "song.mp3");
        var notes = Path.Combine(_root, "notes.txt");
        var album = Path.Combine(_root, "Album");
        File.WriteAllBytes(song, []);
        File.WriteAllText(notes, "text");
        Directory.CreateDirectory(album);

        var fileSystem = new LocalFileSystem(new MediaFolder(_root) { Id = "folder-1" });

        var files = await fileSystem.GetFilesAsync();

        Assert.AreEqual(2, files.Count);
        Assert.IsTrue(files.Any(x => x.IsDirectory && x.FileName == "Album"));
        Assert.IsTrue(files.Any(x => !x.IsDirectory && x.FileName == "song.mp3"));
        Assert.IsFalse(files.Any(x => x.FileName == "notes.txt"));
        Assert.IsTrue(files.All(x => x.MediaFolderId == "folder-1"));
    }

    [TestMethod]
    public async Task GetFilesAsync_ReadsASubFolderWhenParentUriIsProvided()
    {
        var album = Path.Combine(_root, "Album");
        Directory.CreateDirectory(album);
        File.WriteAllBytes(Path.Combine(album, "inner.flac"), []);

        var fileSystem = new LocalFileSystem(new MediaFolder(_root) { Id = "folder-1" });
        var parent = new FilesIndexItem { Uri = new Uri(album).AbsoluteUri };

        var files = await fileSystem.GetFilesAsync(parent);

        Assert.AreEqual(1, files.Count);
        Assert.AreEqual("inner.flac", files[0].FileName);
    }

    [TestMethod]
    public async Task GetFilesAsync_MissingFolderReturnsEmpty()
    {
        var fileSystem = new LocalFileSystem(new MediaFolder(Path.Combine(_root, "missing")));

        Assert.AreEqual(0, (await fileSystem.GetFilesAsync()).Count);
    }

    [TestMethod]
    public void CreateFileSystem_ReturnsNullForDisabledFolder()
    {
        var folder = new MediaFolder(_root) { IsEnabled = false };

        Assert.IsNull(folder.CreateFileSystem());
    }

    [TestMethod]
    public void CreateFileSystem_ReturnsLocalFileSystemForLocalFolder()
    {
        var folder = new MediaFolder(_root) { SourceType = FileSourceType.Local };

        Assert.IsInstanceOfType<LocalFileSystem>(folder.CreateFileSystem());
    }
}