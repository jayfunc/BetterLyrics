using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Models.Entities;
using BetterLyrics.Core.Models.Lyrics;
using BetterLyrics.Sdk.Interfaces.Plugins;
using BetterLyrics.Sdk.Models.Lyrics;
using Microsoft.Extensions.Logging;
using System.Text;

namespace BetterLyrics.Core.Implementations.Services;

/// <summary>
/// Singleton Service
/// </summary>
public class LyricsPostProcessService : ILyricsPostProcessService
{
    private readonly ILogger<LyricsPostProcessService> _logger;
    private readonly ISettingsService _settingsService;

    public LyricsPostProcessService(ISettingsService settingsService, ILogger<LyricsPostProcessService> logger)
    {
        _settingsService = settingsService;
        _logger = logger;
    }

    public async Task<bool> PostProcessAsync(LyricsData lyricsData, LyricsCacheItem? lyricsSearchResult,
        CancellationToken token)
    {
        var processors = _settingsService.AppSettings.PluginsInfo
            .Where(x => x.IsEnabled && x.IsInitialized && x.Plugin is ILyricsPostProcessor)
            .Select(x => (Info: x, Processor: (ILyricsPostProcessor)x.Plugin!))
            .ToList();

        if (processors.Count == 0)
        {
            return false;
        }

        var lines = lyricsData.LyricsLines.Select(ToDto).ToList();
        var changed = false;

        foreach (var (info, processor) in processors)
        {
            token.ThrowIfCancellationRequested();

            var request = new LyricsPostProcessRequest
            {
                Title = lyricsSearchResult?.Title,
                Artist = lyricsSearchResult?.Artist,
                Album = lyricsSearchResult?.Album,
                Duration = lyricsSearchResult?.Duration,
                LanguageTag = lyricsData.LanguageTag,
                Lines = lines.AsReadOnly()
            };

            try
            {
                var result = await processor.PostProcessAsync(request, token);
                token.ThrowIfCancellationRequested();

                if (result?.Lines is null || result.Lines.SequenceEqual(lines))
                {
                    continue;
                }

                lines = result.Lines.ToList();
                changed = true;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Lyrics post-processor {PluginId} failed.", info.Id);
            }
        }

        if (!changed)
        {
            return false;
        }

        Apply(lyricsData, lines);
        return true;
    }

    private static LyricsPostProcessLine ToDto(LyricsLine line)
    {
        return new LyricsPostProcessLine
        {
            StartMs = line.StartMs,
            EndMs = line.EndMs,
            Text = line.PrimaryText,
            TranslationText = line.SecondaryText,
            TransliterationText = line.TertiaryText,
            PrimarySyllables = line.IsPrimaryHasRealSyllableInfo && line.PrimarySyllables.Count > 0
                ? line.PrimarySyllables.Select(ToSyllable).ToList()
                : null
        };
    }

    private static LyricsPostProcessSyllable ToSyllable(BaseLyrics syllable)
    {
        return new LyricsPostProcessSyllable
        {
            StartMs = syllable.StartMs,
            EndMs = syllable.EndMs,
            Text = syllable.Text
        };
    }

    private static void Apply(LyricsData lyricsData, IReadOnlyList<LyricsPostProcessLine> lines)
    {
        var reusable = new List<LyricsLine>(lyricsData.LyricsLines);
        var result = new List<LyricsLine>(lines.Count);

        foreach (var dto in lines)
        {
            var index = reusable.FindIndex(x => x.StartMs == dto.StartMs);
            var source = index >= 0 ? reusable[index] : null;
            if (source != null)
            {
                reusable.RemoveAt(index);
            }

            if (source != null && source.PrimaryText == dto.Text)
            {
                source.EndMs = dto.EndMs;
                source.SecondaryText = dto.TranslationText;
                source.TertiaryText = dto.TransliterationText;
                result.Add(source);
                continue;
            }

            // Changed or new text: keep word-by-word timing only when the processor returned
            // syllables that rebuild the new text; otherwise let the parser re-create even timing.
            var syllables = BuildSyllables(dto);
            result.Add(new LyricsLine
            {
                StartMs = dto.StartMs,
                EndMs = dto.EndMs,
                PrimaryText = dto.Text,
                SecondaryText = dto.TranslationText,
                TertiaryText = dto.TransliterationText,
                PrimarySyllables = syllables,
                IsPrimaryHasRealSyllableInfo = syllables.Count > 0
            });
        }

        lyricsData.LyricsLines = result;

        // The text may have changed language (for example, translations rewritten into another script).
        lyricsData.LanguageTag = null;
    }

    private static List<BaseLyrics> BuildSyllables(LyricsPostProcessLine dto)
    {
        if (dto.PrimarySyllables is not { Count: > 0 } syllables)
        {
            return [];
        }

        var startIndex = 0;
        var text = new StringBuilder(dto.Text.Length);
        var result = new List<BaseLyrics>(syllables.Count);

        foreach (var syllable in syllables)
        {
            result.Add(new BaseLyrics
            {
                StartIndex = startIndex,
                StartMs = syllable.StartMs,
                EndMs = syllable.EndMs,
                Text = syllable.Text
            });
            text.Append(syllable.Text);
            startIndex += syllable.Text.Length;
        }

        return text.ToString() == dto.Text ? result : [];
    }
}
