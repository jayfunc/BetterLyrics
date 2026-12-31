using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Models.Entities;

namespace BetterLyrics.Core.Helpers;

public static class LyricsSearchResultSorter
{
    /// <summary>
    /// 已找到的结果按匹配度降序在前；搜索中/未找到保持原有相对顺序排在后面。
    /// </summary>
    public static List<LyricsCacheItem> SortByMatch(IEnumerable<LyricsCacheItem> results)
    {
        return results
            .Select((item, index) => (item, index))
            .OrderByDescending(x => x.item.IsFound ? x.item.MatchPercentage : int.MinValue)
            .ThenBy(x => x.index)
            .Select(x => x.item)
            .ToList();
    }

    /// <summary>
    /// 按搜索开始时启用的词源顺序排列，不在列表中的词源排到最后。
    /// </summary>
    public static List<LyricsCacheItem> SortByProviderOrder(IEnumerable<LyricsCacheItem> results,
        IReadOnlyList<LyricsProvider> providerOrder)
    {
        return results
            .Select((item, index) => (item, index))
            .OrderBy(x => IndexOf(providerOrder, x.item.Provider) is var providerIndex && providerIndex >= 0
                ? providerIndex
                : int.MaxValue)
            .ThenBy(x => x.index)
            .Select(x => x.item)
            .ToList();
    }

    private static int IndexOf(IReadOnlyList<LyricsProvider> providerOrder, LyricsProvider provider)
    {
        for (var i = 0; i < providerOrder.Count; i++)
        {
            if (providerOrder[i] == provider)
            {
                return i;
            }
        }

        return -1;
    }
}
