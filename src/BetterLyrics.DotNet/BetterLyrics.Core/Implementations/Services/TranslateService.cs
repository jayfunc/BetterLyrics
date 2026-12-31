using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Serialization;
using BetterLyrics.Sdk.Interfaces.Plugins;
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

    public bool IsAvailable =>
        _settingsService.AppSettings.TranslationSettings.IsLibreTranslateEnabled ||
        _settingsService.AppSettings.PluginsInfo.Any(x =>
            x.IsEnabled && x.IsInitialized && x.Plugin is ILyricsTranslator);

    public async Task<string> TranslateTextAsync(string text, LanguageTag? targetLangTag, CancellationToken token)
    {
        return (await TranslateWithProviderAsync(text, targetLangTag, token)).Text;
    }

    public Task<string> TranslateTextAsync(string text, string? targetLangCode, CancellationToken token)
    {
        return TranslateTextAsync(text, LanguageTag.TryParse(targetLangCode, out var languageTag) ? languageTag : null,
            token);
    }

    public async Task<(string Text, LyricsProvider Provider)> TranslateWithProviderAsync(string text,
        LanguageTag? targetLangTag, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return (string.Empty, LyricsProvider.BetterLyrics);
        }

        // 与歌词解析保持同一策略：逐行检测后投票，避免整段混语言文本被 CLD3 判为不可靠
        var originalLangTag = LanguageHelper.DetectLanguageTag(text.Split('\n'));
        if (originalLangTag == null || originalLangTag == targetLangTag)
        {
            return (text, LyricsProvider.BetterLyrics);
        }

        // LibreTranslate is the explicit choice when the user turns it on; plugins are used otherwise.
        if (_settingsService.AppSettings.TranslationSettings.IsLibreTranslateEnabled)
        {
            var translated = await TranslateWithLibreTranslateAsync(text, originalLangTag, targetLangTag, token);
            return (translated, LyricsProvider.LibreTranslate);
        }

        foreach (var pluginInfo in _settingsService.AppSettings.PluginsInfo)
        {
            if (!pluginInfo.IsEnabled || !pluginInfo.IsInitialized ||
                pluginInfo.Plugin is not ILyricsTranslator translator)
            {
                continue;
            }

            try
            {
                var translated = await translator.GetTranslationAsync(text, targetLangTag, token);
                token.ThrowIfCancellationRequested();

                if (!string.IsNullOrWhiteSpace(translated) && translated != text)
                {
                    _logger.LogDebug("Translation applied by plugin {PluginId}.", pluginInfo.Id);
                    return (translated, (LyricsProvider)_pluginService.GetPluginHashedId(pluginInfo.Id));
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Translation plugin {PluginId} failed.", pluginInfo.Id);
            }
        }

        _logger.LogDebug("No translation provider produced a result.");
        return (string.Empty, LyricsProvider.BetterLyrics);
    }

    private async Task<string> TranslateWithLibreTranslateAsync(string text, LanguageTag? originalLangTag,
        LanguageTag? targetLangTag, CancellationToken token)
    {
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
            new KeyValuePair<string, string>("source",
                originalLangTag?.Language?.Macrolanguage?.ToString() ?? originalLangTag?.Language?.ToString() ?? "auto"),
            new KeyValuePair<string, string>("target",
                targetLangTag?.Language?.Macrolanguage?.ToString() ?? targetLangTag?.Language?.ToString() ?? "")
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
    }
}
