// 2025/6/23 by Zhe Fang

using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Domain;
using BetterLyrics.Core.Models.Entities;
using BetterLyrics.Core.Models.Lyrics;
using BetterLyrics.Core.Models.Settings;
using System.ComponentModel;

namespace BetterLyrics.Core.Interfaces.Services;

/// <summary>
/// Interface for GlobalSystemMediaTransportControlsSession Service
/// </summary>
public interface IGsmtcService : INotifyPropertyChanged
{
    MediaSourceProviderInfo? CurrentMediaSourceProviderInfo { get; }
    bool IsExternalSourceActive { get; }

    bool IsScrobbled { get; }
    TimeSpan ScrobbledDuration { get; }
    TimeSpan TargetScrobbledDuration { get; }

    bool CurrentIsPlaying { get; }
    SongInfo CurrentSongInfo { get; }

    /// <summary>
    /// 播放器上报的原始歌曲信息（未经字段纠正规则处理）。
    /// </summary>
    SongInfo? CurrentRawSongInfo { get; }

    TimeSpan CurrentPosition { get; }
    LyricsData? CurrentLyricsData { get; }

    /// <summary>
    /// 当前生效歌词解析得到的全部轨道（原文、翻译、音译等），与 <see cref="CurrentLyricsData"/> 同源；
    /// 解析完成前或未找到歌词时为 null。
    /// </summary>
    List<LyricsData>? CurrentLyricsDataArr { get; }

    byte[]? AlbumArtBytes { get; }

    /// <summary>
    /// 封面来源的原始字节（未降采样），用于显示原始尺寸与导出。
    /// </summary>
    byte[]? OriginalAlbumArtBytes { get; }

    /// <summary>
    /// 等待当前歌曲的专辑封面管线结束（成功写入封面或确认无可用封面），超时后直接返回。
    /// </summary>
    Task WaitForAlbumArtAsync(TimeSpan timeout, CancellationToken token = default);

    LyricsCacheItem? CurrentLyricsSearchResult { get; }
    Task PlayAsync();
    Task PauseAsync();
    Task StopAsync();
    Task PreviousAsync();
    Task NextAsync();
    Task ChangePositionAsync(double seconds);
    Task ChangeLyricsLineAsync(int index);

    void UpdateLyrics();

    Task<NowPlayingPalette> CalculateAlbumArtThemeColorsAsync(LyricsWindowStatus lyricsWindowStatus,
        AppColor backdropAccentColor, CancellationToken token = default);

    Task<List<AppColor>> GetAlbumArtAccentColorsAsync(PaletteGeneratorType paletteGeneratorType, bool isDark,
        CancellationToken token = default);
}