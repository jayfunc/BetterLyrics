using NLanguageTag;

namespace BetterLyrics.Sdk.Interfaces.Plugins;

/// <summary>
/// Provides machine translation of lyric text.
/// When several translator plugins are enabled, the host uses the first one that returns a result.
/// </summary>
public interface ILyricsTranslator
{
    /// <summary>
    /// Translates a block of lyric lines and returns the same number of lines.
    /// Return <see langword="null"/>, an empty string, or the input unchanged to signal that no
    /// translation was produced so the host can continue with the next provider.
    /// </summary>
    /// <exception cref="OperationCanceledException"></exception>
    Task<string?> GetTranslationAsync(string text, LanguageTag? targetLangTag, CancellationToken token);
}
