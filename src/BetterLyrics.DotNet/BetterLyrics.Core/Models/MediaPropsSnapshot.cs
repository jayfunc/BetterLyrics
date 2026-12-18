namespace BetterLyrics.Core.Models;

/// <summary>
/// 播放器上报的一次完整媒体属性快照，作为差异比较的唯一输入。
/// </summary>
public sealed class MediaPropsSnapshot
{
    public string SessionId { get; init; } = string.Empty;

    public string? Title { get; init; }
    public string? Artist { get; init; }
    public string? Album { get; init; }
    public string? AlbumArtist { get; init; }
    public string? Subtitle { get; init; }
    public int? TrackNumber { get; init; }
    public string? PlaybackType { get; init; }

    public IReadOnlyList<string> Genres { get; init; } = [];

    public byte[]? Thumbnail { get; init; }
    public string? ThumbnailHash { get; init; }

    public static MediaPropsSnapshot Empty(string sessionId) => new() { SessionId = sessionId };
}
