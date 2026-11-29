using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Settings;

namespace BetterLyrics.Core.Tests.Extensions;

[TestClass]
public sealed class MediaFolderTests
{
    [TestMethod]
    public void LocalFolder_BuildsAFileUri()
    {
        var path = Path.Combine(Path.GetTempPath(), "BetterLyrics.Media");
        var folder = new MediaFolder(path);

        var uri = folder.GetStandardUri();

        Assert.IsTrue(folder.IsLocal);
        Assert.IsTrue(uri.IsFile);
        Assert.AreEqual(path, folder.ConnectionSummary);
        Assert.AreEqual(path, folder.UriPath);
    }

    [TestMethod]
    public void RemoteFolder_NormalizesSlashesAndBuildsUri()
    {
        var folder = new MediaFolder
        {
            Id = "folder-1",
            SourceType = FileSourceType.WebDAV,
            UriScheme = "https",
            UriHost = "example.com",
            UriPort = 8443,
            UriPath = "\\music\\albums",
            UserName = "jay"
        };

        Assert.AreEqual("https://example.com:8443/music/albums", folder.UriString);
        Assert.AreEqual("https://example.com:8443/music/albums (jay)", folder.ConnectionSummary);
        Assert.AreEqual("folder-1-jay", folder.VaultKey);
    }

    [TestMethod]
    public void RemoteFolder_WithoutUserName_HidesUserPart()
    {
        var folder = new MediaFolder
        {
            SourceType = FileSourceType.FTP,
            UriScheme = "ftp",
            UriHost = "nas.local",
            UriPort = -1,
            UriPath = "/share"
        };

        Assert.AreEqual("ftp://nas.local/share", folder.UriString);
        Assert.AreEqual("ftp://nas.local/share", folder.ConnectionSummary);
    }

    [TestMethod]
    public void SettingLocalLyricsPattern_RequestsNextSync()
    {
        var folder = new MediaFolder { Id = "folder-1" };
        folder.ForceNextSync = false;

        folder.LocalLyricsFilePattern = "{Title}.lrc";

        Assert.IsTrue(folder.ForceNextSync);
    }
}