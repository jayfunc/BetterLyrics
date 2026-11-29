using BetterLyrics.Core.Helpers;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class StringHelperTests
{
    [TestMethod]
    [DataRow("Hello, World!", "helloworld")]
    [DataRow("A_B-C.D", "abcd")]
    [DataRow("周杰伦 - 晴天", "周杰伦晴天")]
    [DataRow("", "")]
    public void Normalize_KeepsLettersAndDigitsOnly(string source, string expected)
    {
        Assert.AreEqual(expected, StringHelper.Normalize(source));
    }

    [TestMethod]
    public void IsSwitchableNormalizedMatch_AcceptsEitherPartOrder()
    {
        Assert.IsTrue(StringHelper.IsSwitchableNormalizedMatch("Artist - Title", "Artist", "Title"));
        Assert.IsTrue(StringHelper.IsSwitchableNormalizedMatch("Title - Artist", "Artist", "Title"));
    }

    [TestMethod]
    public void IsSwitchableNormalizedMatch_RejectsUnrelatedText()
    {
        Assert.IsFalse(StringHelper.IsSwitchableNormalizedMatch("Artist - Title", "Artist", "Album"));
        Assert.IsFalse(StringHelper.IsSwitchableNormalizedMatch("Artist - Title - Extra", "Artist", "Title"));
    }
}