using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Helpers;

namespace BetterLyrics.Core.Extensions;

public static class ArtistImageProviderExtensions
{
    extension(ArtistImageProvider provider)
    {
        public string GetCacheDirectory()
        {
            return provider switch
            {
                ArtistImageProvider.Netease => PathHelper.NeteaseArtistImageCacheDirectory,
                ArtistImageProvider.LastFm => PathHelper.LastFmArtistImageCacheDirectory,
                _ => throw new ArgumentOutOfRangeException()
            };
        }
    }
}
