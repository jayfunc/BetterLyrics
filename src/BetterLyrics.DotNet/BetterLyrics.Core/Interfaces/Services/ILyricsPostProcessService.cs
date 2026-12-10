using BetterLyrics.Core.Models.Entities;
using BetterLyrics.Core.Models.Lyrics;

namespace BetterLyrics.Core.Interfaces.Services;

public interface ILyricsPostProcessService
{
    /// <summary>
    /// Runs every enabled <c>ILyricsPostProcessor</c> plugin over the parsed original lyrics.
    /// </summary>
    /// <returns><see langword="true"/> when at least one plugin changed the lines.</returns>
    Task<bool> PostProcessAsync(LyricsData lyricsData, LyricsCacheItem? lyricsSearchResult, CancellationToken token);
}
