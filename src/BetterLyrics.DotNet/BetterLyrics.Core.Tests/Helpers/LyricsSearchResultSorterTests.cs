using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Models.Entities;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class LyricsSearchResultSorterTests
{
    [TestMethod]
    public void SortByMatch_FoundResultsFirstByMatchDescending_UnfoundKeepRelativeOrder()
    {
        var low = Item(LyricsProvider.QQ, 60, found: true);
        var notFound = Item(LyricsProvider.Kugou, -1, found: false);
        var high = Item(LyricsProvider.Netease, 95, found: true);
        var searching = Item(LyricsProvider.LrcLib, -1, found: false);
        var medium = Item(LyricsProvider.AmllTtmlDb, 80, found: true);

        var sorted = LyricsSearchResultSorter.SortByMatch([low, notFound, high, searching, medium]);

        CollectionAssert.AreEqual(new[] { high, medium, low, notFound, searching }, sorted);
    }

    [TestMethod]
    public void SortByProviderOrder_RestoresSearchOrderAndPutsUnknownProvidersLast()
    {
        var qq = Item(LyricsProvider.QQ, 60, found: true);
        var kugou = Item(LyricsProvider.Kugou, 60, found: true);
        var unknown = Item(LyricsProvider.LocalLrcFile, 60, found: true);
        List<LyricsProvider> providerOrder = [LyricsProvider.Kugou, LyricsProvider.QQ];

        var sorted = LyricsSearchResultSorter.SortByProviderOrder([unknown, qq, kugou], providerOrder);

        CollectionAssert.AreEqual(new[] { kugou, qq, unknown }, sorted);
    }

    private static LyricsCacheItem Item(LyricsProvider provider, int matchPercentage, bool found)
    {
        return new LyricsCacheItem
        {
            Provider = provider,
            Raw = found ? "[00:01.00]line" : null,
            MatchPercentage = matchPercentage
        };
    }
}
