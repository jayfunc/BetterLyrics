using BetterLyrics.Core.Models;

namespace BetterLyrics.Core.Interfaces.Providers;

public interface INowPlayingToastProvider
{
    void Initialize();
    Task ShowAsync(SongInfo song, byte[]? albumArtBytes);

    /// <summary>
    /// Toast 正在显示时原位更新封面，不重新弹出也不重置计时。
    /// </summary>
    Task UpdateAlbumArtAsync(byte[]? albumArtBytes);
}
