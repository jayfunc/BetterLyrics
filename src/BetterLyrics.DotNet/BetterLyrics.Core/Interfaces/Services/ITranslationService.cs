using BetterLyrics.Core.Enums;
using NLanguageTag;

namespace BetterLyrics.Core.Interfaces.Services;

public interface ITranslationService
{
    /// <summary>
    /// True when LibreTranslate is enabled or at least one enabled translator plugin exists.
    /// </summary>
    bool IsAvailable { get; }

    Task<string> TranslateTextAsync(string text, LanguageTag? targetLangTag, CancellationToken token);
    Task<string> TranslateTextAsync(string text, string? targetLangCode, CancellationToken token);

    /// <summary>
    /// Translates and reports which provider produced the result so lyrics attribution stays correct.
    /// </summary>
    Task<(string Text, LyricsProvider Provider)> TranslateWithProviderAsync(string text, LanguageTag? targetLangTag,
        CancellationToken token);
}
