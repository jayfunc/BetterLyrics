// 2025/6/23 by Zhe Fang

using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Extensions;
using BetterLyrics.Core.Helpers.Lyrics.MetadataParser;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Models.Entities;
using BetterLyrics.Core.Models.Lyrics;
using CommunityToolkit.Mvvm.DependencyInjection;
using Lyricify.Lyrics.Helpers.Optimization;
using Lyricify.Lyrics.Parsers;
using Microsoft.Extensions.Logging;

namespace BetterLyrics.Core.Helpers.Lyrics.ContentParser;

public partial class LyricsContentParser
{
    private static readonly ILogger<LyricsContentParser> _logger =
        Ioc.Default.GetRequiredService<ILogger<LyricsContentParser>>();

    private static readonly IGlobalToastProvider _globalToastProvider =
        Ioc.Default.GetRequiredService<IGlobalToastProvider>();

    private static readonly ITransliterationService _transliterationService =
        Ioc.Default.GetRequiredService<ITransliterationService>();

    private static readonly ITranslationService _translationService =
        Ioc.Default.GetRequiredService<ITranslationService>();

    private static readonly ILyricsPostProcessService _lyricsPostProcessService =
        Ioc.Default.GetRequiredService<ILyricsPostProcessService>();

    private static readonly ISettingsService _settingsService =
        Ioc.Default.GetRequiredService<ISettingsService>();

    private static readonly IAppUIThreadProvider _appUIThreadProvider =
        Ioc.Default.GetRequiredService<IAppUIThreadProvider>();

    public List<LyricsData> LyricsDataArr { get; private set; } = [];

    private async Task<List<LyricsData>> PreParseAsync(LyricsCacheItem? lyricsSearchResult, LyricsParseRule rule, CancellationToken token)
    {
        LyricsDataArr = [];
        var embeddedOffsetMs = 0;
        if (string.IsNullOrWhiteSpace(lyricsSearchResult?.Raw))
        {
            AddLyricsData(LyricsDataExtensions.NotFoundPlaceholder);
        }
        else
        {
            switch (lyricsSearchResult.Raw.DetectFormat())
            {
                case LyricsFormat.Lrc:
                case LyricsFormat.Eslrc:
                    // LRC [offset] 正数表示歌词整体提前，与内部“提前量”同向
                    embeddedOffsetMs = ClampAdvanceOffset(
                        LyricsMetadataParser.Parse(lyricsSearchResult.Raw, ".lrc").Offset);
                    ParseLrc(lyricsSearchResult.Raw, lyricsSearchResult?.Provider, rule);
                    break;
                case LyricsFormat.Qrc:
                    ParseQrcKrc(QrcParser.Parse(lyricsSearchResult.Raw).Lines, lyricsSearchResult?.Provider);
                    break;
                case LyricsFormat.Krc:
                    ParseQrcKrc(KrcParser.Parse(lyricsSearchResult.Raw).Lines, lyricsSearchResult?.Provider);
                    break;
                case LyricsFormat.Ttml:
                    embeddedOffsetMs = ParseTtml(lyricsSearchResult.Raw, lyricsSearchResult?.Provider, rule);
                    break;
            }

            if (LyricsDataArr.Count == 0)
            {
                AddLyricsData(LyricsDataExtensions.NotFoundPlaceholder);
            }
        }

        LoadTranslation(lyricsSearchResult, rule);
        LoadTransliteration(lyricsSearchResult, rule);

        await GenerateTranslationLyricsDataAsync(rule, token);
        await GenerateTransliterationLyricsDataAsync(rule, token);

        EnsureSyllables(lyricsSearchResult?.Duration);
        EnsureEndMs(lyricsSearchResult?.Duration);

        if (embeddedOffsetMs != 0)
        {
            ApplyEmbeddedOffset(embeddedOffsetMs);
        }

        return LyricsDataArr;
    }

    private void AddLyricsData(LyricsData data)
    {
        if (LyricsDataArr.Count == 0)
        {
            if (data != LyricsDataExtensions.NotFoundPlaceholder)
            {
                data.IsProviderSameAsOriginal = true;
            }
        }
        else
        {
            var original = LyricsDataArr[0];
            data.IsProviderSameAsOriginal = data.Provider == original.Provider;
        }
        LyricsDataArr.Add(data);
    }

    public async Task<LyricsData> ParseAsync(LyricsCacheItem? lyricsSearchResult, CancellationToken token)
    {
        var settings = _settingsService.AppSettings.TranslationSettings;
        var rule = new LyricsParseRule(settings);

        if (lyricsSearchResult != null)
        {
            _appUIThreadProvider.Execute(() =>
            {
                lyricsSearchResult.TransliterationProvider = null;
                lyricsSearchResult.TranslationProvider = null;
            });
        }

        await PreParseAsync(lyricsSearchResult, rule, token);

        var original = LyricsDataArr.First();

        // 歌词过滤
        if (rule.IsFilterEnabled)
        {
            original.LyricsLines.RemoveAll(x =>
                InfoLines.IsInfoLine(x.PrimaryText));
        }

        // 应用音译
        var phoneticTag = LanguageHelper.GetPhoneticTag(original.LanguageTag);
        if (phoneticTag != null && rule.IsRomanizationAllowed(phoneticTag, original.LanguageTag))
        {
            var phoneticTracks = LyricsDataArr.Where(x => LanguageHelper.IsPhoneticTag(x.LanguageTag)).ToList();
            var phoneticLyricsData = phoneticTracks.Count == 1
                ? phoneticTracks.First()
                : phoneticTracks.FirstOrDefault(x => LanguageHelper.IsLanguageMatch(x.LanguageTag, phoneticTag));

            if (phoneticLyricsData != null)
            {
                original.SetPhoneticText(phoneticLyricsData);
                _appUIThreadProvider.Execute(() =>
                {
                    lyricsSearchResult?.TransliterationProvider = phoneticLyricsData.Provider;
                });
            }
        }

        // 应用翻译
        var targetTranslationLangTag = rule.TargetTranslationTag;
        var isOriginalAlreadyInTargetLanguage = LanguageHelper.IsLanguageMatch(original.LanguageTag, targetTranslationLangTag, true);
        if (rule.IsTranslationEnabled && !isOriginalAlreadyInTargetLanguage)
        {
            var found = LyricsDataArr.Where(x => LanguageHelper.IsLanguageMatch(x.LanguageTag, targetTranslationLangTag, true))
                .OrderByDescending(x => x.LyricsLines.Count).FirstOrDefault();
            if (found != null)
            {
                original.SetTranslatedText(found);
                _appUIThreadProvider.Execute(() =>
                {
                    lyricsSearchResult?.TranslationProvider = found.Provider;
                });
            }
        }

        // 应用简体中文/繁体中文
        if (rule.ChineseConversion != ChineseConversion.Unspecified)
        {
            var convertFunc = rule.ChineseConversion == ChineseConversion.S2T
                ? (Func<string, string>)LanguageHelper.ConvertSCToTC
                : LanguageHelper.ConvertTCToSC;

            bool isOriginalChinese = LanguageHelper.IsLanguageMatch(original.LanguageTag, LanguageHelper.MandarinChineseCode, true);
            bool isTranslationChinese = LanguageHelper.IsLanguageMatch(rule.TargetTranslationTag, LanguageHelper.MandarinChineseCode, true);

            if (isOriginalChinese || isTranslationChinese)
            {
                foreach (var item in original.LyricsLines)
                {
                    if (isOriginalChinese)
                    {
                        if (item.PrimaryText != null)
                        {
                            item.PrimaryText = convertFunc(item.PrimaryText);
                        }

                        if (item.PrimarySyllables != null)
                        {
                            foreach (var s in item.PrimarySyllables)
                            {
                                if (s.Text != null)
                                {
                                    s.Text = convertFunc(s.Text);
                                }
                            }
                        }
                    }
                    if (isTranslationChinese)
                    {
                        if (item.SecondaryText != null)
                        {
                            item.SecondaryText = convertFunc(item.SecondaryText);
                        }
                    }
                }
            }
        }

        // 用户自定义歌词后处理：内置过滤、翻译、音译、简繁转换全部完成后再执行（无论过滤是否开启）
        if (original != LyricsDataExtensions.NotFoundPlaceholder)
        {
            var postProcessed = await _lyricsPostProcessService.PostProcessAsync(original, lyricsSearchResult, token);
            if (postProcessed)
            {
                EnsureSyllables(lyricsSearchResult?.Duration);
                EnsureEndMs(lyricsSearchResult?.Duration);
            }
        }

        return original;
    }

    private void LoadTranslation(LyricsCacheItem? lyricsSearchResult, LyricsParseRule rule)
    {
        if (rule.IsTranslationEnabled)
        {
            if (!string.IsNullOrWhiteSpace(lyricsSearchResult?.Translation))
            {
                switch (lyricsSearchResult.Provider)
                {
                    case LyricsProvider.QQ:
                    case LyricsProvider.Kugou:
                    case LyricsProvider.Netease:
                        ParseLrc(lyricsSearchResult.Translation, lyricsSearchResult.Provider, rule);
                        break;
                }
            }
        }
    }

    private void LoadTransliteration(LyricsCacheItem? lyricsSearchResult, LyricsParseRule rule)
    {
        if (rule.AllowedRomanizationTags.Count > 0)
        {
            if (!string.IsNullOrWhiteSpace(lyricsSearchResult?.Transliteration))
            {
                switch (lyricsSearchResult.Provider)
                {
                    case LyricsProvider.Netease:
                        ParseLrc(lyricsSearchResult.Transliteration, lyricsSearchResult.Provider, rule);
                        break;
                }
            }
        }
    }

    private async Task GenerateTransliterationLyricsDataAsync(LyricsParseRule rule, CancellationToken token)
    {
        var main = LyricsDataArr.FirstOrDefault();
        if (main == null || main == LyricsDataExtensions.NotFoundPlaceholder)
        {
            return;
        }

        var phoneticTag = LanguageHelper.GetPhoneticTag(main.LanguageTag);
        if (phoneticTag == null || !rule.IsRomanizationAllowed(phoneticTag, main.LanguageTag))
        {
            return;
        }

        // Generate via plugins first
        if (!LyricsDataArr.Any(x => LanguageHelper.IsLanguageMatch(x.LanguageTag, phoneticTag)))
        {
            var (generatedRoman, transliterationSearchProvider) =
                await _transliterationService.TransliterateTextAsync(main.WrappedPrimaryText, phoneticTag, token);
            if (!string.IsNullOrEmpty(generatedRoman))
            {
                var generatedRomanSplited = generatedRoman.Split('\n');
                AddLyricsData(new LyricsData
                {
                    LanguageTag = phoneticTag,
                    Provider = transliterationSearchProvider,
                    TrackType = LyricsTrackType.Transliteration,
                    LyricsLines = main.LyricsLines.Select((line, index) => new LyricsLine
                    {
                        StartMs = line.StartMs,
                        EndMs = line.EndMs,
                        PrimaryText = generatedRomanSplited.Length > index ? generatedRomanSplited[index] : string.Empty,
                    }).ToList()
                });
            }
        }

        // Generate via built-in methods if no plugin-generated lyrics exist
        if (!LyricsDataArr.Any(x => LanguageHelper.IsLanguageMatch(x.LanguageTag, phoneticTag)))
        {
            if (LanguageHelper.IsLanguageMatch(phoneticTag, LanguageHelper.MandarinChineseLatnTag))
            {
                GeneratePinyinLyricsData(main);
            }
            else if (LanguageHelper.IsLanguageMatch(phoneticTag, LanguageHelper.YueChineseLatnTag))
            {
                GenerateJyutpingLyricsData(main);
            }
        }
    }

    private async Task GenerateTranslationLyricsDataAsync(LyricsParseRule rule, CancellationToken token)
    {
        var original = LyricsDataArr.FirstOrDefault();
        if (original == null || original == LyricsDataExtensions.NotFoundPlaceholder)
        {
            return;
        }

        var targetTranslationLangTag = rule.TargetTranslationTag;
        if (!rule.IsTranslationEnabled || targetTranslationLangTag == null)
        {
            return;
        }

        if (!_translationService.IsAvailable)
        {
            return;
        }

        if (LanguageHelper.IsLanguageMatch(original.LanguageTag, targetTranslationLangTag, true))
        {
            return;
        }

        if (LyricsDataArr.Any(x => LanguageHelper.IsLanguageMatch(x.LanguageTag, targetTranslationLangTag, true)))
        {
            return;
        }

        try
        {
            var (translated, translationProvider) =
                await _translationService.TranslateWithProviderAsync(original.WrappedPrimaryText,
                    targetTranslationLangTag, token);
            token.ThrowIfCancellationRequested();

            if (!string.IsNullOrEmpty(translated))
            {
                var translatedSplited = translated.Split('\n');
                AddLyricsData(new LyricsData
                {
                    LanguageTag = targetTranslationLangTag,
                    Provider = translationProvider,
                    TrackType = LyricsTrackType.Translation,
                    LyricsLines = original.LyricsLines.Select((line, index) => new LyricsLine
                    {
                        StartMs = line.StartMs,
                        EndMs = line.EndMs,
                        PrimaryText = translatedSplited.Length > index ? translatedSplited[index] : string.Empty,
                    }).ToList()
                });
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _globalToastProvider.Show("LibreTranslateFailed", ex.Message, MessageSeverity.Error);
        }
    }

    private void GeneratePinyinLyricsData(LyricsData originalLyricsData)
    {
        AddLyricsData(new LyricsData
        {
            LanguageTag = LanguageHelper.MandarinChineseLatnTag,
            Provider = LyricsProvider.BetterLyrics,
            TrackType = LyricsTrackType.Transliteration,
            LyricsLines = originalLyricsData.LyricsLines.Select(line => new LyricsLine
            {
                StartMs = line.StartMs,
                EndMs = line.EndMs,
                PrimaryText = LanguageHelper.ConvertHanziToPinyin(line.PrimaryText),
                PrimarySyllables = line.PrimarySyllables.Select(c => new BaseLyrics
                {
                    StartMs = c.StartMs,
                    EndMs = c.EndMs,
                    Text = LanguageHelper.ConvertHanziToPinyin(c.Text),
                    StartIndex = c.StartIndex
                }).ToList()
            }).ToList()
        });
    }

    private void GenerateJyutpingLyricsData(LyricsData originalLyricsData)
    {
        AddLyricsData(new LyricsData
        {
            LanguageTag = LanguageHelper.YueChineseLatnTag,
            Provider = LyricsProvider.BetterLyrics,
            TrackType = LyricsTrackType.Transliteration,
            LyricsLines = originalLyricsData.LyricsLines.Select(line => new LyricsLine
            {
                StartMs = line.StartMs,
                EndMs = line.EndMs,
                PrimaryText = LanguageHelper.ConvertHanziToJyutping(line.PrimaryText),
                PrimarySyllables = line.PrimarySyllables.Select(c => new BaseLyrics
                {
                    StartMs = c.StartMs,
                    EndMs = c.EndMs,
                    Text = LanguageHelper.ConvertHanziToJyutping(c.Text),
                    StartIndex = c.StartIndex
                }).ToList()
            }).ToList()
        });
    }

    /// <summary>
    /// 基于已经处理好的音节，确保整句话的 EndMs
    /// Invoke this after <see cref="EnsureSyllables" />
    /// </summary>
    private void EnsureEndMs(double? duration)
    {
        foreach (var lyricsData in LyricsDataArr)
        {
            if (lyricsData?.LyricsLines == null)
            {
                continue;
            }

            var lines = lyricsData.LyricsLines;

            for (var i = 0; i < lines.Count; i++)
            {
                var line = lines[i];
                if (line == null)
                {
                    continue;
                }

                var isLastLine = i + 1 >= lines.Count;
                // 如果是最后一句，使用歌曲总长作为参考
                var nextLineStartMs = isLastLine ? (int)(duration ?? 0) * 1000 : lines[i + 1].StartMs;

                // 确保基础的 EndMs：真实音节行取末音节结束；纯文本行保留整句时间窗（到下一句 / 曲尾），
                // 伪音节可能收敛到估算内容窗口，但行窗口语义保持不变
                if (line.EndMs == null)
                {
                    if (line.IsPrimaryHasRealSyllableInfo && line.PrimarySyllables.Count > 0)
                    {
                        line.EndMs = line.PrimarySyllables.Last().EndMs;
                    }
                    else
                    {
                        line.EndMs = line.StartMs >= nextLineStartMs ? line.StartMs + 1000 : nextLineStartMs;
                    }
                }
            }
        }
    }

    private const int HeuristicMinContentDurationMs = 1200;
    private const int HeuristicMaxContentDurationMs = 9000;
    private const double HeuristicClampRatio = 2.5;
    private const int HeuristicClampMinExcessMs = 2000;
    private const double HeuristicCjkCharMs = 260;
    private const double HeuristicLatinCharMs = 110;
    private const double HeuristicNeutralCharMs = 60;

    private static bool IsCjkChar(char ch)
    {
        return (ch >= 0x3040 && ch <= 0x30FF) || // 假名
               (ch >= 0x3400 && ch <= 0x4DBF) || // CJK 扩展 A
               (ch >= 0x4E00 && ch <= 0x9FFF) || // CJK 统一表意
               (ch >= 0xAC00 && ch <= 0xD7AF) || // 谚文
               (ch >= 0xF900 && ch <= 0xFAFF);   // 兼容表意
    }

    /// <summary>
    /// 估算一句话的实际演唱时长（毫秒），用于没有逐字时间戳的歌词
    /// </summary>
    private static int EstimateContentDurationMs(string text)
    {
        double totalMs = 0;
        foreach (var ch in text)
        {
            if (char.IsWhiteSpace(ch))
            {
                totalMs += HeuristicNeutralCharMs;
            }
            else if (IsCjkChar(ch))
            {
                totalMs += HeuristicCjkCharMs;
            }
            else
            {
                totalMs += HeuristicLatinCharMs;
            }
        }

        return (int)Math.Clamp(totalMs, HeuristicMinContentDurationMs, HeuristicMaxContentDurationMs);
    }

    /// <summary>
    /// 无逐字歌词的行时长可能一直拖到下一句甚至整首歌结尾；只有明显膨胀时才收敛到估算内容时长
    /// </summary>
    private static int ResolveHeuristicContentDurationMs(string text, int fullDurationMs)
    {
        if (fullDurationMs <= 0)
        {
            return fullDurationMs;
        }

        var estimateMs = EstimateContentDurationMs(text);
        if (fullDurationMs > estimateMs * HeuristicClampRatio &&
            fullDurationMs - estimateMs > HeuristicClampMinExcessMs)
        {
            return estimateMs;
        }

        return fullDurationMs;
    }

    /// <summary>
    /// 优先确保音节的完整性（补全缺失的 EndMs，或者为纯文本歌词生成平均音节）
    /// </summary>
    private void EnsureSyllables(double? duration)
    {
        foreach (var lyricsData in LyricsDataArr)
        {
            if (lyricsData?.LyricsLines == null)
            {
                continue;
            }

            var lines = lyricsData.LyricsLines;

            for (var i = 0; i < lines.Count; i++)
            {
                var line = lines[i];
                if (line == null)
                {
                    continue;
                }

                // 预先获取下一句的 StartMs（如果是最后一句，用歌曲总长或者 0 代替）
                var nextLineStartMs = i + 1 < lines.Count ? lines[i + 1].StartMs : (int)(duration ?? 0) * 1000;

                // 1. 如果已经有音节，按照新逻辑修复音节的 EndMs
                if (line.PrimarySyllables.Count > 0)
                {
                    for (var j = 0; j < line.PrimarySyllables.Count; j++)
                    {
                        var syllable = line.PrimarySyllables[j];
                        if (syllable.EndMs == null)
                        {
                            if (j < line.PrimarySyllables.Count - 1)
                            {
                                // 不是最后一个音节：取后一个音节的 StartMs
                                syllable.EndMs = line.PrimarySyllables[j + 1].StartMs;
                            }
                            else
                            {
                                // 最后一个音节
                                if (syllable.StartMs >= nextLineStartMs)
                                {
                                    // 背景歌词特殊情况：起唱时间已超过下一句，直接默认持续1秒
                                    syllable.EndMs = syllable.StartMs + 1000;
                                }
                                else
                                {
                                    // 默认持续1秒，和下一句的 StartMs 比较，取较小的
                                    syllable.EndMs = Math.Min(syllable.StartMs + 1000, nextLineStartMs);
                                }
                            }
                        }
                    }
                }
                // 2. 如果没有音节（如 LRC 格式），则基于预估的整句时间自动生成平均分布的音节
                else if (!line.IsPrimaryHasRealSyllableInfo)
                {
                    var content = line.PrimaryText;
                    var length = content.Length;
                    if (length == 0)
                    {
                        continue;
                    }

                    // 预估整句话的 EndMs（此时 EnsureEndMs 还没跑，需要临时计算用于平分时间）
                    var tempLineEndMs = line.EndMs ??
                                        (line.StartMs >= nextLineStartMs ? line.StartMs + 1000 : nextLineStartMs);
                    var fullDurationMs = tempLineEndMs - line.StartMs;

                    if (fullDurationMs <= 0)
                    {
                        continue;
                    }

                    // 行时长包含尾音停顿甚至整首歌尾奏时，伪音节只覆盖估算的内容窗口，
                    // 让高亮和滚动在演唱段内完成，而不是被间隙拖慢
                    var durationMs = ResolveHeuristicContentDurationMs(content, fullDurationMs);

                    var avgSyllableDuration = durationMs / length;
                    if (avgSyllableDuration == 0)
                    {
                        continue;
                    }

                    for (var j = 0; j < length; j++)
                    {
                        line.PrimarySyllables.Add(new BaseLyrics
                        {
                            Text = content[j].ToString(),
                            StartIndex = j,
                            StartMs = line.StartMs + avgSyllableDuration * j,
                            EndMs = line.StartMs + avgSyllableDuration * (j + 1)
                        });
                    }
                }
            }
        }
    }
}