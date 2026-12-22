using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Interfaces.Services;

namespace BetterLyrics.Core.Extensions;

public static class LyricsOffsetExtensions
{
    public static LyricsProvider? GetCurrentLyricsProvider(this IGsmtcService gsmtcService)
    {
        return gsmtcService.CurrentLyricsSearchResult?.ProviderIfFound ?? gsmtcService.CurrentLyricsData?.Provider;
    }

    public static int GetEffectiveLyricsOffsetMs(this IGsmtcService gsmtcService,
        ILyricsOffsetService lyricsOffsetService)
    {
        var providerOffset = gsmtcService.CurrentMediaSourceProviderInfo?.PositionOffset ?? 0;
        var songOffset = lyricsOffsetService.GetOffset(gsmtcService.CurrentSongInfo,
            gsmtcService.GetCurrentLyricsProvider());

        return providerOffset + songOffset;
    }
}
