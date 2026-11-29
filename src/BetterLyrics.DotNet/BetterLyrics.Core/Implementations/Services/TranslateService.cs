using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Serialization;
using Microsoft.Extensions.Logging;
using NLanguageTag;
using System.Text.Json;

namespace BetterLyrics.Core.Implementations.Services;

/// <summary>
/// Singleton Service
/// </summary>
public class TranslationService(ISettingsService settingsService, IPluginService pluginService,
    IHttpClientFactory httpClientFactory, ILogger<TranslationService> logger) : ITranslationService
{
    private readonly HttpClient _client = httpClientFactory.CreateClient();
    private readonly ILogger<TranslationService> _logger = logger;
    private readonly IPluginService _pluginService = pluginService;
    private readonly ISettingsService _settingsService = settingsService;

    public async Task<string> TranslateTextAsync(string text, LanguageTag? targetLangTag, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            _logger.LogWarning("Translation skipped because the source text is empty.");
            throw new Exception(text + " is empty or null.");
        }

        // 与歌词解析保持同一策略：逐行检测后投票，避免整段混语言文本被 CLD3 判为不可靠
        var originalLangTag = LanguageHelper.DetectLanguageTag(text.Split('\n'));
        if (originalLangTag == null || originalLangTag == targetLangTag)
        {
            return text; // No translation needed
        }

        if (string.IsNullOrEmpty(_settingsService.AppSettings.TranslationSettings.LibreTranslateServer))
        {
            _logger.LogWarning("Translation failed because the LibreTranslate server URL is not configured.");
            throw new Exception("LibreTranslate server URL is not set in settings.");
        }

        _logger.LogDebug("Translating lyrics text to {TargetLanguage}.", targetLangTag);

        var url = $"{_settingsService.AppSettings.TranslationSettings.LibreTranslateServer}/translate";
        var requestBody = new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>("q", text),
            new KeyValuePair<string, string>("source", originalLangTag?.Language?.Macrolanguage?.ToString() ?? (originalLangTag?.Language?.ToString() ?? "auto")),
            new KeyValuePair<string, string>("target", targetLangTag?.Language?.Macrolanguage?.ToString() ?? (targetLangTag?.Language?.ToString() ?? ""))
        ]);
        var response = await _client.PostAsync(url, requestBody, token);

        try
        {
            response.EnsureSuccessStatusCode();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "LibreTranslate request failed with status code {StatusCode}.", response.StatusCode);
            throw;
        }

        var json = await response.Content.ReadAsStringAsync(token);

        var result = JsonSerializer.Deserialize(json, SourceGenerationContext.Default.LibreTranslateResponse);
        return result?.TranslatedText ?? string.Empty;

        //var translatorPlugin = _pluginService.GetPlugin<ILyricsTranslator>();
        //if (translatorPlugin != null)
        //{
        //    var translatedText = await translatorPlugin.GetTranslationAsync(text, targetLangCode);
        //    if (!string.IsNullOrWhiteSpace(translatedText))
        //    {
        //        return translatedText;
        //    }
        //    else
        //    {
        //        throw new Exception("Translation failed or returned empty result.");
        //    }
        //}
        //else
        //{
        //    throw new Exception("No translation plugin available.");
        //}
    }

    public async Task<string> TranslateTextAsync(string text, string? targetLangCode, CancellationToken token)
    {
        return await TranslateTextAsync(text, LanguageTag.TryParse(targetLangCode, out var languageTag) ? languageTag : null, token);
    }
}