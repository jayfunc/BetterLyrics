namespace BetterLyrics.Core.Helpers;

public static class CacheMaintenanceHelper
{
    public static readonly TimeSpan AlbumArtMaxAge = TimeSpan.FromDays(30);

    public static int PruneAlbumArtCaches()
    {
        var cutoffUtc = DateTime.UtcNow - AlbumArtMaxAge;
        var directories = new[]
        {
            PathHelper.LocalAlbumArtCacheDirectory,
            PathHelper.AlbumArtViewCacheDirectory,
            PathHelper.iTunesAlbumArtCacheDirectory,
            PathHelper.KugouAlbumArtCacheDirectory,
            PathHelper.NeteaseAlbumArtCacheDirectory,
            PathHelper.LastFmAlbumArtCacheDirectory
        };
        return directories.Sum(directory => PruneDirectory(directory, cutoffUtc));
    }

    public static int PruneArtistImageCaches()
    {
        var cutoffUtc = DateTime.UtcNow - AlbumArtMaxAge;
        var directories = new[]
        {
            PathHelper.NeteaseArtistImageCacheDirectory,
            PathHelper.LastFmArtistImageCacheDirectory
        };
        return directories.Sum(directory => PruneDirectory(directory, cutoffUtc));
    }

    public static int PruneDirectory(string directory, DateTime cutoffUtc)
    {
        if (!Directory.Exists(directory))
        {
            return 0;
        }

        var removed = 0;
        foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
        {
            try
            {
                if (File.GetLastWriteTimeUtc(file) >= cutoffUtc)
                {
                    continue;
                }

                File.Delete(file);
                removed++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 正在被读取的缓存文件跳过
            }
        }
        return removed;
    }
}
