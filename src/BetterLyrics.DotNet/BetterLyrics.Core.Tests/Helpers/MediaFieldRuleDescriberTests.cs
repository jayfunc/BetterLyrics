using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Helpers.MediaFieldCorrection;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Models.Settings;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class MediaFieldRuleDescriberTests
{
    [TestMethod]
    public void GetFieldName_UsesLocalizedFieldNames()
    {
        var localization = new DictionaryLocalizationService
        {
            ["MediaFieldTitle/Content"] = "标题",
            ["MediaFieldArtist/Content"] = "歌手"
        };

        Assert.AreEqual("标题", MediaFieldRuleDescriber.GetFieldName(MediaField.Title, localization));
        Assert.AreEqual("歌手", MediaFieldRuleDescriber.GetFieldName(MediaField.Artist, localization));
    }

    [TestMethod]
    public void GetFieldName_FallsBackToEnumNameWhenMissing()
    {
        Assert.AreEqual("Album", MediaFieldRuleDescriber.GetFieldName(MediaField.Album,
            new DictionaryLocalizationService()));
    }

    [TestMethod]
    public void Describe_FormatsEachRuleKind()
    {
        var localization = new DictionaryLocalizationService
        {
            ["MediaFieldTitle/Content"] = "标题",
            ["MediaFieldRuleSummaryTemplate"] = "模板：{0} 图案 {1}",
            ["MediaFieldRuleSummaryRegexExtract"] = "提取：{0} 正则 {1}",
            ["MediaFieldRuleSummaryRegexReplace"] = "替换：{0} 正则 {1} 为 {2}"
        };

        var template = MediaFieldRuleDescriber.Describe(Rule(MediaFieldRuleKind.Template,
            MediaField.Title, "{title}", ""), localization);
        var extract = MediaFieldRuleDescriber.Describe(Rule(MediaFieldRuleKind.RegexExtract,
            MediaField.Title, "\\d+", ""), localization);
        var replace = MediaFieldRuleDescriber.Describe(Rule(MediaFieldRuleKind.RegexReplace,
            MediaField.Title, "\\s+", " "), localization);

        Assert.AreEqual("模板：标题 图案 {title}", template);
        Assert.AreEqual("提取：标题 正则 \\d+", extract);
        Assert.AreEqual("替换：标题 正则 \\s+ 为  ", replace);
    }

    [TestMethod]
    public void Describe_ShowsEmptyReplacementForDeletionRules()
    {
        var localization = new DictionaryLocalizationService
        {
            ["MediaFieldRuleSummaryRegexReplace"] = "替换：{0} {1} 为 {2}"
        };

        var description = MediaFieldRuleDescriber.Describe(
            Rule(MediaFieldRuleKind.RegexReplace, MediaField.Album, "Single$", ""), localization);

        Assert.AreEqual("替换：Album Single$ 为 \"\"", description);
    }

    [TestMethod]
    public void Describe_ReturnsLocalizationKeyWhenTemplateIsMissing()
    {
        var description = MediaFieldRuleDescriber.Describe(
            Rule(MediaFieldRuleKind.Template, MediaField.Title, "{title}", ""),
            new DictionaryLocalizationService());

        Assert.AreEqual("MediaFieldRuleSummaryTemplate", description);
    }

    [TestMethod]
    public void Describe_ReturnsTemplateWhenItsPlaceholdersAreInvalid()
    {
        var localization = new DictionaryLocalizationService
        {
            ["MediaFieldRuleSummaryTemplate"] = "{0} {1} {2}",
            ["MediaFieldTitle/Content"] = "标题"
        };

        var description = MediaFieldRuleDescriber.Describe(
            Rule(MediaFieldRuleKind.Template, MediaField.Title, "{title}", ""), localization);

        Assert.AreEqual("{0} {1} {2}", description);
    }

    private static MediaFieldMappingRule Rule(MediaFieldRuleKind kind, MediaField source, string pattern,
        string replacement)
    {
        return new MediaFieldMappingRule
        {
            Kind = kind,
            Source = source,
            Pattern = pattern,
            Replacement = replacement
        };
    }

    private sealed class DictionaryLocalizationService : Dictionary<string, string>, ILocalizationService
    {
        public string GetLocalizedString(string id) => TryGetValue(id, out var value) ? value : "";
    }
}