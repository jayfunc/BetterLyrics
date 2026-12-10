using BetterLyrics.Sdk.Models.Lyrics;

namespace BetterLyrics.Sdk.Interfaces.Plugins;

/// <summary>
/// Post-processes the final lyric lines after all built-in processing (info-line filter, translation,
/// transliteration, Chinese conversion) has completed, whether or not the built-in filter is enabled.
/// Every enabled post-processor runs in plugin order and receives the previous processor's output.
/// Keep the work local and fast: it runs on every lyric parse.
/// </summary>
public interface ILyricsPostProcessor
{
    /// <exception cref="OperationCanceledException"></exception>
    Task<LyricsPostProcessResult?> PostProcessAsync(LyricsPostProcessRequest request, CancellationToken token);
}
