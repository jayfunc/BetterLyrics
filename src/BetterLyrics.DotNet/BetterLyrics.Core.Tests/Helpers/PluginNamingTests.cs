using BetterLyrics.Core.Helpers;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class PluginNamingTests
{
    [TestMethod]
    [DataRow("BetterLyrics.Plugins.Source.LRCLIB")]
    [DataRow("BetterLyrics.Plugins.Translation.LocalAI")]
    [DataRow("BetterLyrics.Plugins.Transliteration.Romaji")]
    [DataRow("BetterLyrics.Plugins.PostProcessor.JapaneseKanji")]
    [DataRow("BetterLyrics.Plugins.AI.Local.LLM")]
    public void IsValid_AcceptsConformingIds(string pluginId)
    {
        Assert.IsTrue(PluginNaming.IsValid(pluginId));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("MyPlugin")]
    [DataRow("BetterLyrics.Plugins.Source")]
    [DataRow("BetterLyrics.Plugins.Unknown.MyPlugin")]
    [DataRow("BetterLyrics.Plugin.Source.MyPlugin")]
    [DataRow("BetterLyrics.Plugins.Source.lrclib")]
    [DataRow("BetterLyrics.Plugins.Source.LRC-LIB")]
    [DataRow("BetterLyrics.Plugins.source.LRCLIB")]
    public void IsValid_RejectsNonConformingIds(string pluginId)
    {
        Assert.IsFalse(PluginNaming.IsValid(pluginId));
    }

    [TestMethod]
    public void IsValid_RejectsNull()
    {
        Assert.IsFalse(PluginNaming.IsValid(null));
    }
}
