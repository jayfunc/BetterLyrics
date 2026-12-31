using BetterLyrics.Core.Constants;
using BetterLyrics.Core.Enums;

namespace BetterLyrics.Core.Helpers;

public static class PathHelper
{
#if WINDOWS
    public static string LocalFolderPath => Windows.Storage.ApplicationData.Current.LocalFolder.Path;
    public static string CacheFolderPath => Windows.Storage.ApplicationData.Current.LocalCacheFolder.Path;
#else
    private static string BaseDataFolderPath
    {
        get
        {
            if (OperatingSystem.IsBrowser())
            {
                return $"/data/{App.AppName}";
            }
            else
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), App.AppName);
            }
        }
    }
    public static string LocalFolderPath => Path.Combine(BaseDataFolderPath, "state");
    public static string CacheFolderPath => Path.Combine(BaseDataFolderPath, "cache");
#endif

    private static string AssetsFolderPath
    {
        get
        {
            return SystemHelper.CurrentFramework switch
            {
                SoftwareFramework.WinUI3 => Path.Combine("ms-appx:///", "Assets"),
                SoftwareFramework.Avalonia => Path.Combine("avares://BetterLyrics.Avalonia/", "Assets"),
                _ => throw new NotSupportedException("Unsupported framework type.")
            };
        }
    }

    public static string DocumentsFolderPath => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

    public static string SettingsDirectory => Path.Combine(LocalFolderPath, "settings");
    public static string SettingsFilePath => Path.Combine(SettingsDirectory, "settings.json");

    public static string AlbumArtPlaceholderPath => Path.Combine(AssetsFolderPath, "Images", "AlbumArtPlaceholder.png");

    public static string LogDirectory => Path.Combine(CacheFolderPath, "logs");
    public static string LogFilePattern => Path.Combine(LogDirectory, "log-.txt");

    public static string LyricsCacheDirectory => Path.Combine(CacheFolderPath, "lyrics");
    public static string AmllTtmlDbIndexPath => Path.Combine(LyricsCacheDirectory, "amll-ttml-db-index.jsonl");

    public static string AmllTtmlDbLastUpdatedPath =>
        Path.Combine(LyricsCacheDirectory, "amll-ttml-db-last-updated.txt");

    public static string AlbumArtCacheDirectory => Path.Combine(CacheFolderPath, "album-art");
    public static string AlbumArtViewCacheDirectory => Path.Combine(AlbumArtCacheDirectory, "view");
    public static string LocalAlbumArtCacheDirectory => Path.Combine(AlbumArtCacheDirectory, "local");
    public static string iTunesAlbumArtCacheDirectory => Path.Combine(AlbumArtCacheDirectory, "itunes");
    public static string KugouAlbumArtCacheDirectory => Path.Combine(AlbumArtCacheDirectory, "kugou");
    public static string NeteaseAlbumArtCacheDirectory => Path.Combine(AlbumArtCacheDirectory, "netease");
    public static string LastFmAlbumArtCacheDirectory => Path.Combine(AlbumArtCacheDirectory, "lastfm");

    public static string ArtistImageCacheDirectory => Path.Combine(CacheFolderPath, "artist-image");
    public static string NeteaseArtistImageCacheDirectory => Path.Combine(ArtistImageCacheDirectory, "netease");
    public static string LastFmArtistImageCacheDirectory => Path.Combine(ArtistImageCacheDirectory, "lastfm");

    public static string PlayQueuePath => Path.Combine(LocalFolderPath, "play-queue.m3u");

    public static string WidgetStatePath => Path.Combine(LocalFolderPath, WidgetConstants.StateFileName);
    public static string WidgetAlbumArtPath => Path.Combine(LocalFolderPath, WidgetConstants.AlbumArtFileName);

    public static string PlayHistoryPath => Path.Combine(LocalFolderPath, "play-history.db");
    public static string FilesIndexPath => Path.Combine(LocalFolderPath, "files-index.db");
    public static string SongSearchMapPath => Path.Combine(LocalFolderPath, "song-search-map.db");
    public static string LyricsCachePath => Path.Combine(LyricsCacheDirectory, "lyrics-cache.db");

    public static string PlayHistoryLiteDbPath => Path.Combine(LocalFolderPath, "play-history.litedb");
    public static string FilesIndexLiteDbPath => Path.Combine(LocalFolderPath, "files-index.litedb");
    public static string SongSearchMapLiteDbPath => Path.Combine(LocalFolderPath, "song-search-map.litedb");
    public static string LyricsCacheLiteDbPath => Path.Combine(LyricsCacheDirectory, "lyrics-cache.litedb");
    public static string PlaybackStateLiteDbPath => Path.Combine(LocalFolderPath, "playback-state.litedb");
    public static string LyricsOffsetLiteDbPath => Path.Combine(LocalFolderPath, "lyrics-offset.litedb");

    public static string ImportBackupDirectory => Path.Combine(CacheFolderPath, "import-backup");

    public static string PluginsDirectory => Path.Combine(LocalFolderPath, "plugins");
    public static string PendingPluginsDirectory => Path.Combine(LocalFolderPath, "plugins-pending");

    /// <summary>
    /// Returns (and creates) the auto-save folder for captured content, grouped by kind
    /// under the app data folder.
    /// </summary>
    public static string GetSaveFolder(SaveLocationKind kind)
    {
        var subfolder = kind switch
        {
            SaveLocationKind.Screenshot => "Screenshots",
            SaveLocationKind.AlbumArt => "AlbumArt",
            SaveLocationKind.SharedImage => "ShareImages",
            SaveLocationKind.Recording => "Recordings",
            _ => "Saves"
        };

        var folder = Path.Combine(LocalFolderPath, subfolder);
        Directory.CreateDirectory(folder);
        return folder;
    }

    /// <summary>
    /// Returns a non-existing file path under <see cref="GetSaveFolder"/>. Names are
    /// sanitized, and a numeric suffix avoids overwriting a file saved in the same second.
    /// </summary>
    public static string CreateSaveFilePath(SaveLocationKind kind, string baseName, string extension)
    {
        var folder = GetSaveFolder(kind);

        if (!extension.StartsWith('.'))
        {
            extension = "." + extension;
        }

        var name = FileHelper.SanitizeFileName(
            string.IsNullOrWhiteSpace(baseName) ? App.AppName : baseName).Trim();
        if (name.Length == 0)
        {
            name = App.AppName;
        }

        var candidate = Path.Combine(folder, name + extension);
        for (var i = 2; File.Exists(candidate); i++)
        {
            candidate = Path.Combine(folder, $"{name} ({i}){extension}");
        }

        return candidate;
    }


    public static void EnsureDirectories()
    {
        Directory.CreateDirectory(SettingsDirectory);
        Directory.CreateDirectory(LogDirectory);
        Directory.CreateDirectory(LyricsCacheDirectory);

        Directory.CreateDirectory(LocalAlbumArtCacheDirectory);
        Directory.CreateDirectory(AlbumArtViewCacheDirectory);
        Directory.CreateDirectory(iTunesAlbumArtCacheDirectory);
        Directory.CreateDirectory(KugouAlbumArtCacheDirectory);
        Directory.CreateDirectory(NeteaseAlbumArtCacheDirectory);
        Directory.CreateDirectory(LastFmAlbumArtCacheDirectory);

        Directory.CreateDirectory(PluginsDirectory);
        Directory.CreateDirectory(PendingPluginsDirectory);
    }
}