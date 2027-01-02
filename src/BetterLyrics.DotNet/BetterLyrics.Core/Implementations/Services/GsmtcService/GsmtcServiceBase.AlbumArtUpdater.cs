using BetterLyrics.Core.Constants;
using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Extensions;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Messages.Playback;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Domain;
using BetterLyrics.Core.Models.Settings;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.DependencyInjection;

namespace BetterLyrics.Core.Implementations.Services.GsmtcService;

public abstract partial class GsmtcServiceBase : IGsmtcService
{
    private readonly Debouncer _albumArtDebouncer = new();
    private readonly ISystemUIProvider _systemUIProvider = Ioc.Default.GetService<ISystemUIProvider>();

    private Task _albumArtSettledTask = Task.CompletedTask;

    [ObservableProperty]
    public partial byte[]? AlbumArtBytes { get; set; }

    /// <summary>
    /// 封面来源的原始字节（未降采样），用于显示原始尺寸与导出。
    /// </summary>
    [ObservableProperty]
    public partial byte[]? OriginalAlbumArtBytes { get; set; }

    partial void OnAlbumArtBytesChanged(byte[]? value) =>
        SendMessage(new AlbumArtBytesChangedMessage(value));

    public async Task<NowPlayingPalette> CalculateAlbumArtThemeColorsAsync(LyricsWindowStatus lyricsWindowStatus,
        AppColor backdropAccentColor, CancellationToken token = default)
    {
        var (accents, lights, darks) = await PaletteHelper.GetThemeColorsBatchAsync(
            AlbumArtBytes, 4, lyricsWindowStatus.PaletteGeneratorType,
            lyricsWindowStatus.PaletteChromaWeight, lyricsWindowStatus.PaletteToneWeight, lyricsWindowStatus.PalettePopulationWeight,
            lyricsWindowStatus.PaletteDarkToneThreshold, lyricsWindowStatus.PaletteLightToneThreshold);
        token.ThrowIfCancellationRequested();

        var accentColors = accents.Select(ColorHelper.FromVector3).ToList();
        var lightAccentColors = lights.Select(ColorHelper.FromVector3).ToList();
        var darkAccentColors = darks.Select(ColorHelper.FromVector3).ToList();

        var result = new NowPlayingPalette
        {
            UnderlayColor = backdropAccentColor
        };

        AppTheme themeTypeSent;
        if (lyricsWindowStatus.IsAdaptToEnvironment)
        {
            themeTypeSent = ColorHelper.GetElementThemeFromBackgroundColor(result.UnderlayColor);
        }
        else if (lyricsWindowStatus.IsAdaptToAlbumArt)
        {
            themeTypeSent = ColorHelper.GetElementThemeFromBackgroundColor(accentColors.First());
        }
        else
        {
            themeTypeSent = lyricsWindowStatus.WindowTheme;
        }

        var isLight = themeTypeSent switch
        {
            AppTheme.Default => _systemUIProvider.GetAppTheme() == AppTheme.Light,
            AppTheme.Light => true,
            _ => false
        };

        AppColor adaptiveGrayedFontColor;
        AppColor grayedEnvironmentalColor;
        AppColor? adaptiveColoredFontColor;

        var darkColor = Colors.Black;
        var lightColor = Colors.White;

        if (isLight)
        {
            adaptiveGrayedFontColor = darkColor;
            // brightness = 0.7f;
            grayedEnvironmentalColor = lightColor;

            result.AccentColor1 = lightAccentColors.ElementAtOrDefault(0);
            result.AccentColor2 = lightAccentColors.ElementAtOrDefault(1);
            result.AccentColor3 = lightAccentColors.ElementAtOrDefault(2);
            result.AccentColor4 = lightAccentColors.ElementAtOrDefault(3);
        }
        else
        {
            adaptiveGrayedFontColor = lightColor;
            // brightness = 0.3f;
            grayedEnvironmentalColor = darkColor;

            result.AccentColor1 = darkAccentColors.ElementAtOrDefault(0);
            result.AccentColor2 = darkAccentColors.ElementAtOrDefault(1);
            result.AccentColor3 = darkAccentColors.ElementAtOrDefault(2);
            result.AccentColor4 = darkAccentColors.ElementAtOrDefault(3);
        }

        if (lyricsWindowStatus.IsAdaptToEnvironment)
        {
            adaptiveColoredFontColor = ColorHelper.GetForegroundColor(result.UnderlayColor);
        }
        else
        {
            if (isLight)
            {
                adaptiveColoredFontColor = darkAccentColors.ElementAtOrDefault(0);
            }
            else
            {
                adaptiveColoredFontColor = lightAccentColors.ElementAtOrDefault(0);
            }
        }

        result.ThemeType = themeTypeSent;

        // 背景字色
        result.NonCurrentLineFillColor = lyricsWindowStatus.LyricsStyleSettings.LyricsBgFontColorType switch
        {
            LyricsFontColorType.AdaptiveGrayed => adaptiveGrayedFontColor,
            LyricsFontColorType.AdaptiveColored => adaptiveColoredFontColor ?? adaptiveGrayedFontColor,
            LyricsFontColorType.Custom => lyricsWindowStatus.LyricsStyleSettings.LyricsCustomBgFontColor,
            _ => adaptiveGrayedFontColor
        };

        // 频谱填充色
        result.SpectrumColor = lyricsWindowStatus.LyricsBackgroundSettings.SpectrumColorType switch
        {
            LyricsFontColorType.AdaptiveGrayed => adaptiveGrayedFontColor,
            LyricsFontColorType.AdaptiveColored => adaptiveColoredFontColor ?? adaptiveGrayedFontColor,
            LyricsFontColorType.Custom => lyricsWindowStatus.LyricsBackgroundSettings.SpectrumCustomColor,
            _ => adaptiveGrayedFontColor
        };

        // 前景字色
        result.PlayedCurrentLineFillColor = lyricsWindowStatus.LyricsStyleSettings.LyricsPlayedFgFontColorType switch
        {
            LyricsFontColorType.AdaptiveGrayed => adaptiveGrayedFontColor,
            LyricsFontColorType.AdaptiveColored => adaptiveColoredFontColor ?? adaptiveGrayedFontColor,
            LyricsFontColorType.Custom => lyricsWindowStatus.LyricsStyleSettings.LyricsCustomPlayedFgFontColor,
            _ => adaptiveGrayedFontColor
        };
        result.UnplayedCurrentLineFillColor =
            lyricsWindowStatus.LyricsStyleSettings.LyricsUnplayedFgFontColorType switch
            {
                LyricsFontColorType.AdaptiveGrayed => adaptiveGrayedFontColor,
                LyricsFontColorType.AdaptiveColored => adaptiveColoredFontColor ?? adaptiveGrayedFontColor,
                LyricsFontColorType.Custom => lyricsWindowStatus.LyricsStyleSettings.LyricsCustomUnplayedFgFontColor,
                _ => adaptiveGrayedFontColor
            };

        // 描边颜色
        result.PlayedTextStrokeColor = lyricsWindowStatus.LyricsStyleSettings.LyricsPlayedStrokeFontColorType switch
        {
            LyricsFontColorType.AdaptiveGrayed => grayedEnvironmentalColor.WithBrightness(0.7),
            LyricsFontColorType.AdaptiveColored => result.UnderlayColor.WithBrightness(0.7),
            LyricsFontColorType.Custom => lyricsWindowStatus.LyricsStyleSettings.LyricsCustomPlayedStrokeFontColor,
            _ => Colors.Transparent
        };
        result.UnplayedTextStrokeColor = lyricsWindowStatus.LyricsStyleSettings.LyricsUnplayedStrokeFontColorType switch
        {
            LyricsFontColorType.AdaptiveGrayed => grayedEnvironmentalColor.WithBrightness(0.7),
            LyricsFontColorType.AdaptiveColored => result.UnderlayColor.WithBrightness(0.7),
            LyricsFontColorType.Custom => lyricsWindowStatus.LyricsStyleSettings.LyricsCustomUnplayedStrokeFontColor,
            _ => Colors.Transparent
        };
        return result;
    }

    public async Task<List<AppColor>> GetAlbumArtAccentColorsAsync(PaletteGeneratorType paletteGeneratorType,
        bool isDark, CancellationToken token = default)
    {
        var colors = (await PaletteHelper.GetAccentColorsAsync(AlbumArtBytes, 4, paletteGeneratorType, isDark))
            .Select(ColorHelper.FromVector3).ToList();
        token.ThrowIfCancellationRequested();

        return colors;
    }

    private void UpdateAlbumArt(bool ignoreCache = false, bool notifyEvenIfUnchanged = false)
    {
        // Debouncer 只执行最新一次调用，其返回的 Task 在该次刷新结束时完成，直接作为就绪信号
        _albumArtSettledTask = _albumArtDebouncer.RunAsync(
            async token => await RefreshArtAlbumAsync(ignoreCache, notifyEvenIfUnchanged, token));
    }

    public async Task WaitForAlbumArtAsync(TimeSpan timeout, CancellationToken token = default)
    {
        var settledTask = _albumArtSettledTask;
        if (settledTask.IsCompleted || timeout <= TimeSpan.Zero)
        {
            return;
        }

        await Task.WhenAny(settledTask, Task.Delay(timeout, token));
    }

    private void ResetAlbumArt()
    {
        OriginalAlbumArtBytes = null;
        AlbumArtBytes = null;
    }

    /// <summary>
    /// 强制重新通知当前封面，即使图片字节没有变化。
    /// 系统息屏/挂起期间 UI 可能错过封面刷新，亮屏后需要让绑定与画布重新加载当前封面。
    /// </summary>
    private void NotifyAlbumArtChanged()
    {
        OnPropertyChanged(nameof(AlbumArtBytes));
        SendMessage(new AlbumArtBytesChangedMessage(AlbumArtBytes));
    }

    private async Task RefreshArtAlbumAsync(bool ignoreCache, bool notifyEvenIfUnchanged, CancellationToken token)
    {
        var previousBytes = AlbumArtBytes;

        if (CurrentSongInfo != SongInfoExtensions.Placeholder)
        {
            var result = await Task.Run(
                async () => await _albumArtSearchService.SearchAsync(CurrentSongInfo, _smtcAlbumArtBuffer,
                    ignoreCache, token), token);
            token.ThrowIfCancellationRequested();

            OriginalAlbumArtBytes = result?.OriginalBytes;
            // 外部播放器/网络来源的封面尺寸不可控，统一降到屏幕级别后再交给 UI 与调色板
            AlbumArtBytes = await AlbumArtImageHelper.DownscaleAsync(result?.DisplayBytes, token: token);
        }
        else
        {
            OriginalAlbumArtBytes = null;
            AlbumArtBytes = null;
        }

        // 换歌后封面内容可能恰好与上一首完全相同，属性不会触发通知；
        // 这里强制通知一次，让依赖封面变更消息的界面（如桌面小组件）刷新上下文
        if (notifyEvenIfUnchanged && ReferenceEquals(previousBytes, AlbumArtBytes))
        {
            NotifyAlbumArtChanged();
        }
    }
}