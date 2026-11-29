using BetterLyrics.Core.Helpers;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class PlayerIdHelperTests
{
    [TestMethod]
    [DataRow("cloudmusic.exe")]
    [DataRow("17588BrandonWong.LyricEase_abc")]
    [DataRow("48848aaaaaaccd.HyPlayer_x")]
    public void IsNeteaseFamily_RecognizesKnownPlayers(string id)
    {
        Assert.IsTrue(PlayerIdHelper.IsNeteaseFamily(id));
    }

    [TestMethod]
    [DataRow("QQMusic.exe")]
    public void IsQQFamily_RecognizesQQMusic(string id)
    {
        Assert.IsTrue(PlayerIdHelper.IsQQFamily(id));
    }

    [TestMethod]
    [DataRow("AppleMusic.exe")]
    [DataRow("AppleInc.AppleMusicWin_123")]
    public void IsAppleMusic_RecognizesAppleMusic(string id)
    {
        Assert.IsTrue(PlayerIdHelper.IsAppleMusic(id));
    }

    [TestMethod]
    [DataRow("cn.toside.music.desktop")]
    [DataRow("lx-music-desktop.exe")]
    public void IsLXMusic_RecognizesLXMusic(string id)
    {
        Assert.IsTrue(PlayerIdHelper.IsLXMusic(id));
    }

    [TestMethod]
    [DataRow("37412.BetterLyrics_abc")]
    [DataRow("BetterLyrics")]
    public void IsBetterLyrics_RecognizesOwnProcess(string id)
    {
        Assert.IsTrue(PlayerIdHelper.IsBetterLyrics(id));
    }

    [TestMethod]
    public void UnknownOrNullIds_AreNotRecognized()
    {
        Assert.IsFalse(PlayerIdHelper.IsNeteaseFamily(null));
        Assert.IsFalse(PlayerIdHelper.IsQQFamily(null));
        Assert.IsFalse(PlayerIdHelper.IsAppleMusic(null));
        Assert.IsFalse(PlayerIdHelper.IsLXMusic(null));
        Assert.IsFalse(PlayerIdHelper.IsBetterLyrics(null));

        Assert.IsFalse(PlayerIdHelper.IsNeteaseFamily("Spotify.exe"));
        Assert.IsFalse(PlayerIdHelper.IsQQFamily("cloudmusic.exe"));
    }
}