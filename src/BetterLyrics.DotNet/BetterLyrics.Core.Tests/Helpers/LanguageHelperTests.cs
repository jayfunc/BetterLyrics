using BetterLyrics.Core.Helpers;
using NLanguageTag;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class LanguageHelperTests
{
    [TestMethod]
    public void ChineseConversion_RoundTrips()
    {
        Assert.AreEqual("漢字", LanguageHelper.ConvertSCToTC("汉字"));
        Assert.AreEqual("汉字", LanguageHelper.ConvertTCToSC("漢字"));
    }

    [TestMethod]
    public void GetPhoneticTag_ConvertsLanguageToLatinScript()
    {
        Assert.IsNull(LanguageHelper.GetPhoneticTag(null));

        var tag = LanguageHelper.GetPhoneticTag(LanguageHelper.MandarinChineseCode);

        Assert.IsNotNull(tag);
        Assert.AreEqual(Script.Latn, tag.Value.Script);
        Assert.IsTrue(LanguageHelper.IsPhoneticTag(tag));
        Assert.IsFalse(LanguageHelper.IsPhoneticTag(LanguageHelper.MandarinChineseCode));
    }

    [TestMethod]
    public void IsLanguageMatch_ComparesLanguageAndScript()
    {
        LanguageTag.TryParse("en-US", out var englishUs);
        LanguageTag.TryParse("en-GB", out var englishGb);
        LanguageTag.TryParse("zh-Hans", out var chinese);
        LanguageTag.TryParse("en-Latn", out var latinEnglish);

        Assert.IsTrue(LanguageHelper.IsLanguageMatch(englishUs, englishGb));
        Assert.IsTrue(LanguageHelper.IsLanguageMatch(englishUs, latinEnglish));
        Assert.IsFalse(LanguageHelper.IsLanguageMatch(englishUs, chinese));

        // Fuzzy matching ignores the script when it is unspecified.
        Assert.IsTrue(LanguageHelper.IsLanguageMatch(englishUs, "en", fuzzy: true));
    }

    [TestMethod]
    public void DetectLanguageTag_ReturnsNullForBlankInput()
    {
        Assert.IsNull(LanguageHelper.DetectLanguageTag((string?)null));
        Assert.IsNull(LanguageHelper.DetectLanguageTag("   "));
        Assert.IsNull(LanguageHelper.DetectLanguageTag(Array.Empty<string>()));
    }

    [TestMethod]
    public void DetectLanguageTag_RecognizesEnglishText()
    {
        var tag = LanguageHelper.DetectLanguageTag(
            "This is a plain English sentence used for language detection.");

        Assert.IsNotNull(tag);
        Assert.AreEqual(Language.EN, tag.Value.Language);
    }

    [TestMethod]
    public void DetectLanguageTag_RecognizesChineseText()
    {
        var tag = LanguageHelper.DetectLanguageTag(
            "今天天气很好，我们一起去公园散步吧。");

        Assert.IsNotNull(tag);
        Assert.AreEqual(Language.CMN, tag.Value.Language);
    }
}