namespace BetterLyrics.Core.Models;

/// <summary>
/// 一次封面检索的结果：<paramref name="DisplayBytes"/> 是供显示/调色板使用的降采样副本，
/// <paramref name="OriginalBytes"/> 保留来源尺寸，用于右键尺寸信息与导出。
/// </summary>
public sealed record AlbumArtSearchResult(byte[] DisplayBytes, byte[]? OriginalBytes);