using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Helpers.MediaFieldCorrection;
using BetterLyrics.Core.Models.Settings;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class MediaFieldCorrectionEngineTests
{
    [TestMethod]
    public void Apply_NullOrEmptyRules_ReturnsOriginalValues()
    {
        var result = MediaFieldCorrectionEngine.Apply(
            (IEnumerable<MediaFieldMappingRule>?)null, "Title", "Artist", "Album");

        Assert.AreEqual(new MediaFieldCorrectionResult("Title", "Artist", "Album"), result);

        result = MediaFieldCorrectionEngine.Apply([], "Title", "Artist", "Album");
        Assert.AreEqual(new MediaFieldCorrectionResult("Title", "Artist", "Album"), result);
    }

    [TestMethod]
    public void Template_WritesSlotsBackToNamedFields()
    {
        var rule = Rule(MediaFieldRuleKind.Template, MediaField.Title, "{artist} - {title}");

        var result = MediaFieldCorrectionEngine.Apply(rule, "Artist - Song", null, null);

        Assert.AreEqual(new MediaFieldCorrectionResult("Song", "Artist", null), result);
    }

    [TestMethod]
    public void Template_LastSlotConsumesRemainingText()
    {
        var rule = Rule(MediaFieldRuleKind.Template, MediaField.Title, "{title} - {artist}");

        var result = MediaFieldCorrectionEngine.Apply(rule, "Song - Artist - Remix", null, null);

        Assert.AreEqual("Song", result.Title);
        Assert.AreEqual("Artist - Remix", result.Artist);
    }

    [TestMethod]
    public void Template_UnknownSlotIsDiscarded()
    {
        var rule = Rule(MediaFieldRuleKind.Template, MediaField.Title, "{title} feat. {ignore}");

        var result = MediaFieldCorrectionEngine.Apply(rule, "Song feat. Guest", null, null);

        Assert.AreEqual("Song", result.Title);
        Assert.IsNull(result.Artist);
    }

    [TestMethod]
    public void Template_WildcardRemovesRemainingSuffix()
    {
        var rule = Rule(MediaFieldRuleKind.Template, MediaField.Title, "{title} ({ignore})*");

        var result = MediaFieldCorrectionEngine.Apply(rule, "Song (Live) extra", null, null);

        Assert.AreEqual("Song", result.Title);
    }

    [TestMethod]
    public void Template_HyphenMatchesEveryDashVariant()
    {
        var rule = Rule(MediaFieldRuleKind.Template, MediaField.Title, "{artist} - {title}");

        var result = MediaFieldCorrectionEngine.Apply(rule, "Artist — Song", null, null);

        Assert.AreEqual("Artist", result.Artist);
        Assert.AreEqual("Song", result.Title);
    }

    [TestMethod]
    public void Template_LongDashPatternDoesNotMatchShortHyphen()
    {
        var rule = Rule(MediaFieldRuleKind.Template, MediaField.Artist, "{artist} — {album}");

        var result = MediaFieldCorrectionEngine.Apply(rule, null, "Artist - Album", null);

        Assert.AreEqual("Artist - Album", result.Artist);
        Assert.IsNull(result.Album);
    }

    [TestMethod]
    public void Template_CharacterFamiliesCoverSlashAndColonVariants()
    {
        var colonRule = Rule(MediaFieldRuleKind.Template, MediaField.Title, "{artist}:{title}");
        var colonResult = MediaFieldCorrectionEngine.Apply(colonRule, "Artist：Song", null, null);
        Assert.AreEqual("Artist", colonResult.Artist);
        Assert.AreEqual("Song", colonResult.Title);

        var slashRule = Rule(MediaFieldRuleKind.Template, MediaField.Title, "{artist}/{title}");
        var slashResult = MediaFieldCorrectionEngine.Apply(slashRule, "Artist／Song", null, null);
        Assert.AreEqual("Artist", slashResult.Artist);
        Assert.AreEqual("Song", slashResult.Title);
    }

    [TestMethod]
    public void RegexExtract_WritesNamedGroups()
    {
        var rule = Rule(MediaFieldRuleKind.RegexExtract, MediaField.Title, "^(?<artist>.+?) - (?<title>.+)$");

        var result = MediaFieldCorrectionEngine.Apply(rule, "Artist - Song", null, null);

        Assert.AreEqual("Artist", result.Artist);
        Assert.AreEqual("Song", result.Title);
    }

    [TestMethod]
    public void RegexExtract_WithoutNamedGroups_KeepsMatchedText()
    {
        var rule = Rule(MediaFieldRuleKind.RegexExtract, MediaField.Title, "\\d+");

        var result = MediaFieldCorrectionEngine.Apply(rule, "Track 42", null, null);

        Assert.AreEqual("42", result.Title);
    }

    [TestMethod]
    public void RegexReplace_SupportsCaptureReferences()
    {
        var rule = Rule(MediaFieldRuleKind.RegexReplace, MediaField.Title, "(\\d+)", "v$1");

        var result = MediaFieldCorrectionEngine.Apply(rule, "Track 42", null, null);

        Assert.AreEqual("Track v42", result.Title);
    }

    [TestMethod]
    public void RegexReplace_DoesNotClearAField()
    {
        var rule = Rule(MediaFieldRuleKind.RegexReplace, MediaField.Title, "^.*$", "");

        var result = MediaFieldCorrectionEngine.Apply(rule, "Song", null, null);

        Assert.AreEqual("Song", result.Title);
    }

    [TestMethod]
    public void DisabledRules_AreSkipped()
    {
        var rule = Rule(MediaFieldRuleKind.RegexReplace, MediaField.Title, "^.*$", "Changed");
        rule.IsEnabled = false;

        var result = MediaFieldCorrectionEngine.Apply(rule, "Song", null, null);

        Assert.AreEqual("Song", result.Title);
    }

    [TestMethod]
    public void InvalidRegex_IsSkippedWithoutThrowing()
    {
        var rule = Rule(MediaFieldRuleKind.RegexExtract, MediaField.Title, "(");

        var result = MediaFieldCorrectionEngine.Apply(rule, "Song", null, null);

        Assert.AreEqual("Song", result.Title);
    }

    [TestMethod]
    public void RulesRunInOrder_AndLaterRulesSeeEarlierWrites()
    {
        var rules = new List<MediaFieldMappingRule>
        {
            Rule(MediaFieldRuleKind.Template, MediaField.Title, "{artist} - {title}"),
            Rule(MediaFieldRuleKind.RegexReplace, MediaField.Artist, "^Artist$", "A")
        };

        var result = MediaFieldCorrectionEngine.Apply(rules, "Artist - Song", null, null);

        Assert.AreEqual("A", result.Artist);
        Assert.AreEqual("Song", result.Title);
    }

    [TestMethod]
    public void IsValidPattern_ChecksTemplatesAndRegexes()
    {
        Assert.IsTrue(MediaFieldCorrectionEngine.IsValidPattern(MediaFieldRuleKind.Template, "{title}"));
        Assert.IsFalse(MediaFieldCorrectionEngine.IsValidPattern(MediaFieldRuleKind.Template, "title"));

        Assert.IsTrue(MediaFieldCorrectionEngine.IsValidPattern(MediaFieldRuleKind.RegexExtract, "\\d+"));
        Assert.IsFalse(MediaFieldCorrectionEngine.IsValidPattern(MediaFieldRuleKind.RegexExtract, "("));

        Assert.IsFalse(MediaFieldCorrectionEngine.IsValidPattern(MediaFieldRuleKind.RegexReplace, ""));
        Assert.IsFalse(MediaFieldCorrectionEngine.IsValidPattern(MediaFieldRuleKind.RegexReplace, "   "));
    }

    [TestMethod]
    public void HasSlot_RequiresBothBraces()
    {
        Assert.IsTrue(MediaFieldCorrectionEngine.HasSlot("{title}"));
        Assert.IsFalse(MediaFieldCorrectionEngine.HasSlot("{title"));
        Assert.IsFalse(MediaFieldCorrectionEngine.HasSlot("title}"));
        Assert.IsFalse(MediaFieldCorrectionEngine.HasSlot(null));
    }

    [TestMethod]
    public void AppleMusicPreset_SplitsArtistAndAlbumAndRemovesSuffix()
    {
        var result = MediaFieldCorrectionEngine.Apply(
            MediaFieldCorrectionPresets.CreateAppleMusicRules(),
            "Song",
            "Artist — Album - Single",
            "Album - Single");

        Assert.AreEqual("Song", result.Title);
        Assert.AreEqual("Artist", result.Artist);
        Assert.AreEqual("Album", result.Album);
    }

    private static MediaFieldMappingRule Rule(MediaFieldRuleKind kind, MediaField source, string pattern,
        string replacement = "")
    {
        return new MediaFieldMappingRule
        {
            Kind = kind,
            Source = source,
            Pattern = pattern,
            Replacement = replacement
        };
    }
}