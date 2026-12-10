using BetterLyrics.Sdk.Models.Lyrics;

namespace BetterLyrics.Sdk.Interfaces.Plugins;

/// <summary>
/// Adds a lyrics search provider to BetterLyrics.
/// </summary>
public interface ILyricsSource
{
    /// <summary>
    /// Searches for lyrics of the given track.
    /// </summary>
    /// <param name="title">Track title.</param>
    /// <param name="artist">Track artist. May contain multiple artists separated by the player.</param>
    /// <param name="album">Album name.</param>
    /// <param name="duration">Track duration in seconds.</param>
    /// <param name="token">Cancellation token; abort network work when it fires.</param>
    /// <exception cref="OperationCanceledException"></exception>
    /// <returns>
    /// A <see cref="LyricsSearchResult"/> whose <see cref="LyricsSearchResult.Raw"/> holds LRC / ESLRC /
    /// TTML text. The host detects the format automatically. Return an empty or <see langword="null"/>
    /// <c>Raw</c> when nothing was found.
    /// </returns>
    Task<LyricsSearchResult> GetLyricsAsync(string title, string artist, string album, double duration,
        CancellationToken token);
}
