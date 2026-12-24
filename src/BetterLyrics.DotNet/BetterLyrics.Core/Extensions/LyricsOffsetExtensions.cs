using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Interfaces.Services;

namespace BetterLyrics.Core.Extensions;

public static class LyricsOffsetExtensions
{
    public static LyricsProvider? GetCurrentLyricsProvider(this IGsmtcService gsmtcService)
    {
        return gsmtcService.CurrentLyricsSearchResult?.ProviderIfFound ?? gsmtcService.CurrentLyricsData?.Provider;
    }

    public static int GetProviderOffsetMs(this IGsmtcService gsmtcService)
    {
        return gsmtcService.CurrentMediaSourceProviderInfo?.PositionOffset ?? 0;
    }

    public static int GetSongLyricsOffsetMs(this IGsmtcService gsmtcService,
        ILyricsOffsetService lyricsOffsetService)
    {
        return lyricsOffsetService.GetOffset(gsmtcService.CurrentSongInfo,
            gsmtcService.GetCurrentLyricsProvider());
    }

    public static int GetEffectiveLyricsOffsetMs(this IGsmtcService gsmtcService, int songOffsetMs)
    {
        return gsmtcService.GetProviderOffsetMs() + songOffsetMs;
    }

    public static int GetEffectiveLyricsOffsetMs(this IGsmtcService gsmtcService,
        ILyricsOffsetService lyricsOffsetService)
    {
        return gsmtcService.GetEffectiveLyricsOffsetMs(gsmtcService.GetSongLyricsOffsetMs(lyricsOffsetService));
    }
}
