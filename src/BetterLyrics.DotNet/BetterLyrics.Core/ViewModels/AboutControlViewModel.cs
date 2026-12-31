using BetterLyrics.Core.Constants;
using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Extensions;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Interfaces.ViewModels;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Settings;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace BetterLyrics.Core.ViewModels;

/// <summary>
/// Transient ViewModel
/// </summary>
public partial class AboutControlViewModel : ObservableObject, ITransientViewModel
{
    private readonly IGlobalToastProvider _globalToastProvider;
    private readonly ILocalizationService _localizationService;
    private readonly ILyricsCacheService _lyricsCacheService;
    private readonly ISettingsService _settingsService;
    private readonly IWindowManagerProvider _windowManagerProvider;
    private readonly IAssetReaderProvider _assetReaderProvider;
    private readonly ILauncherProvider _launcherProvider;
    private readonly IFilePickerProvider _filePickerProvider;
    private readonly ISystemDiagnosticsProvider _systemDiagnosticsProvider;
    private readonly IDatabaseService _databaseService;
    private readonly IGsmtcService _gsmtcService;
    private readonly IMonitorProvider _monitorProvider;
    private readonly ILyricsOffsetService _lyricsOffsetService;
    private readonly INdiOutputProvider _ndiOutputProvider;
    private readonly ILogger<AboutControlViewModel> _logger;

    [ObservableProperty] public partial IAppUpdateService AppUpdateService { get; set; }
    [ObservableProperty] public partial AppSettings AppSettings { get; set; }
    [ObservableProperty] public partial bool IsCrashDumpCollectionEnabled { get; set; }
    [ObservableProperty] public partial bool IsExportingDiagnostics { get; set; }
    [ObservableProperty] public partial double DiagnosticsExportProgress { get; set; }
    [ObservableProperty] public partial string DiagnosticsExportStatusText { get; set; } = string.Empty;

    public ObservableCollection<Contributor> Contributors { get; set; } = new();
    public ObservableCollection<Donor> Donors { get; set; } = new();

    /// <summary>Displayed as its own centered line after the donor grid.</summary>
    public string PurchasedUsersText => _localizationService.GetLocalizedString("SettingsPageUserWhoPurchased");

    public AboutControlViewModel(ISettingsService settingsService, ILyricsCacheService lyricsCacheService,
        IAppUpdateService appUpdateService, ILocalizationService localizationService,
        IGlobalToastProvider globalToastProvider, IWindowManagerProvider windowManagerProvider,
        IAssetReaderProvider assetReaderProvider, ILauncherProvider launcherProvider,
        IFilePickerProvider filePickerProvider, ISystemDiagnosticsProvider systemDiagnosticsProvider,
        IDatabaseService databaseService,
        IGsmtcService gsmtcService, IMonitorProvider monitorProvider,
        ILyricsOffsetService lyricsOffsetService, INdiOutputProvider ndiOutputProvider,
        ILogger<AboutControlViewModel> logger)
    {
        _settingsService = settingsService;
        _lyricsCacheService = lyricsCacheService;
        _localizationService = localizationService;
        _globalToastProvider = globalToastProvider;
        _windowManagerProvider = windowManagerProvider;
        _assetReaderProvider = assetReaderProvider;
        _launcherProvider = launcherProvider;
        _filePickerProvider = filePickerProvider;
        _systemDiagnosticsProvider = systemDiagnosticsProvider;
        _databaseService = databaseService;
        _gsmtcService = gsmtcService;
        _monitorProvider = monitorProvider;
        _lyricsOffsetService = lyricsOffsetService;
        _ndiOutputProvider = ndiOutputProvider;
        _logger = logger;

        AppUpdateService = appUpdateService;
        IsCrashDumpCollectionEnabled = _systemDiagnosticsProvider.IsCrashDumpCollectionEnabled;

        AppSettings = _settingsService.AppSettings;
        _ = LoadContributorsAsync();
        _ = LoadDonorsAsync();
    }

    public async Task<bool> SetCrashDumpCollectionEnabledAsync(bool enabled)
    {
        var success = await _systemDiagnosticsProvider.SetCrashDumpCollectionEnabledAsync(enabled);
        IsCrashDumpCollectionEnabled = _systemDiagnosticsProvider.IsCrashDumpCollectionEnabled;
        _globalToastProvider.Show(
            success
                ? (enabled ? "ToastCrashDumpEnabled" : "ToastCrashDumpDisabled")
                : (enabled ? "CrashDumpEnableFailed" : "CrashDumpDisableFailed"),
            null,
            success ? MessageSeverity.Success : MessageSeverity.Warning);
        return success;
    }

    private async Task LoadContributorsAsync()
    {
        var lines = await _assetReaderProvider.ReadAllLinesAsync("Data/Contributors.csv");

        for (var i = 1; i < lines.Count; i++)
        {
            var line = lines[i];
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var parts = Regex.Split(line, ",(?=(?:[^\"]*\"[^\"]*\")*[^\"]*$)");

            if (parts.Length >= 4)
            {
                Contributors.Add(new Contributor
                {
                    Header = parts[0].Trim('"', ' '),
                    AvatarSource = parts[1].Trim('"', ' '),
                    Badges = parts[2].Trim('"', ' '),
                    Description = parts[3].Trim('"', ' ')
                });
            }
        }
    }

    private async Task LoadDonorsAsync()
    {
        var lines = await _assetReaderProvider.ReadAllLinesAsync("Data/Donors.csv");

        for (var i = 1; i < lines.Count; i++)
        {
            var line = lines[i];
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var parts = Regex.Split(line, ",(?=(?:[^\"]*\"[^\"]*\")*[^\"]*$)");

            if (parts.Length >= 2)
            {
                Donors.Add(new Donor
                {
                    Date = parts[0].Trim('"', ' '),
                    PatronName = parts[1].Trim('"', ' ')
                });
            }
        }
    }

    [RelayCommand]
    private async Task LaunchProjectGitHubPageAsync()
    {
        await _launcherProvider.LaunchUriAsync(new Uri(Link.BetterLyricsGitHub));
    }

    [RelayCommand]
    private async Task OpenCacheFolderAsync()
    {
        await _launcherProvider.LaunchFolderPathAsync(PathHelper.CacheFolderPath);
    }

    [RelayCommand]
    private async Task OpenSettingsFolderAsync()
    {
        await _launcherProvider.LaunchFolderPathAsync(PathHelper.LocalFolderPath);
    }

    [RelayCommand]
    private async Task ImportSettingsAsync()
    {
        var (_, filePath) = await _filePickerProvider.PickSingleFileAsync([".zip"], WindowType.SettingsWindow);
        if (filePath == null)
        {
            return;
        }

        var tempExtractPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        var backupPath = PathHelper.ImportBackupDirectory;
        var hasStartedOverwrite = false;

        try
        {
            if (!AppDataBackupHelper.IsValidBackupArchive(filePath))
            {
                _logger.LogWarning("Settings import rejected: {Path} is not a valid app data backup.", filePath);
                _globalToastProvider.Show("ImportSettingsFailed",
                    _localizationService.GetLocalizedString("ImportSettingsInvalidBackup"), MessageSeverity.Error);
                return;
            }

            Directory.CreateDirectory(tempExtractPath);
            await using (var stream = File.OpenRead(filePath))
            {
                await ZipFile.ExtractToDirectoryAsync(stream, tempExtractPath);
            }

            // 覆盖前先备份当前数据，覆盖中途失败时用于回滚
            AppDataBackupHelper.BackupDirectory(PathHelper.LocalFolderPath, backupPath);

            GC.Collect();
            GC.WaitForPendingFinalizers();
            SqliteConnection.ClearAllPools();
            (_databaseService as IDisposable)?.Dispose();

            hasStartedOverwrite = true;
            DirectoryHelper.CopyDirectory(tempExtractPath, PathHelper.LocalFolderPath, true);

            _windowManagerProvider.RestartApp();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Settings import failed for {Path}.", filePath);

            if (hasStartedOverwrite)
            {
                try
                {
                    AppDataBackupHelper.RestoreDirectory(backupPath, PathHelper.LocalFolderPath);
                    _logger.LogInformation("App data restored from import backup at {BackupPath}.", backupPath);
                }
                catch (Exception restoreEx)
                {
                    _logger.LogError(restoreEx, "Failed to restore app data from {BackupPath}.", backupPath);
                    _globalToastProvider.Show("RestoreSettingsFailed", restoreEx.Message, MessageSeverity.Error);
                    return;
                }
            }

            _globalToastProvider.Show("ImportSettingsFailed", ex.Message, MessageSeverity.Error);
        }
        finally
        {
            try
            {
                if (Directory.Exists(tempExtractPath))
                {
                    Directory.Delete(tempExtractPath, true);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to clean up temporary import folder {Path}.", tempExtractPath);
            }
        }
    }

    [RelayCommand]
    private async Task ExportSettingsAsync()
    {
        try
        {
            var suggestedFileName =
                $"{Core.Constants.App.AppName}_{_settingsService.AppSettings.Version}_{DateTime.Now:yyyyMMdd_HHmmss}";
            IDictionary<string, IList<string>> fileTypeChoices = new Dictionary<string, IList<string>>
            {
                { "Zip Archive", new List<string> { ".zip" } }
            };

            var (_, filePath) =
                await _filePickerProvider.PickSaveFileAsync(fileTypeChoices,
                    suggestedFileName, WindowType.SettingsWindow);
            if (filePath == null)
            {
                return;
            }

            var tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
            Directory.CreateDirectory(tempDir);

            DirectoryHelper.CopyDirectory(PathHelper.LocalFolderPath, tempDir, true);

            var tempZipPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".zip");

            await ZipFile.CreateFromDirectoryAsync(tempDir, tempZipPath);

            await using (var sourceStream = File.OpenRead(tempZipPath))
            await using (var destStream = File.OpenWrite(filePath))
            {
                await sourceStream.CopyToAsync(destStream);
                destStream.SetLength(sourceStream.Length);
            }

            Directory.Delete(tempDir, true);
            File.Delete(tempZipPath);

            _globalToastProvider.Show("ToastSettingsExported", null, MessageSeverity.Success);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to export settings.");
            _globalToastProvider.Show("ExportSettingsFailed", ex.Message, MessageSeverity.Error);
        }
    }

    [RelayCommand]
    private async Task ClearCacheFilesAsync()
    {
        await _lyricsCacheService.ClearCacheAsync();

        DirectoryHelper.DeleteAllFiles(PathHelper.LyricsCacheDirectory);

        // 清理所有来源的封面缓存，避免只清掉 iTunes 一家
        foreach (var albumArtCacheDirectory in new[]
                 {
                     PathHelper.LocalAlbumArtCacheDirectory,
                     PathHelper.iTunesAlbumArtCacheDirectory,
                     PathHelper.KugouAlbumArtCacheDirectory,
                     PathHelper.NeteaseAlbumArtCacheDirectory,
                     PathHelper.LastFmAlbumArtCacheDirectory,
                     PathHelper.NeteaseArtistImageCacheDirectory,
                     PathHelper.LastFmArtistImageCacheDirectory
                 })
        {
            DirectoryHelper.DeleteAllFiles(albumArtCacheDirectory);
        }

        _logger.LogInformation("Application cache files cleared.");
        _globalToastProvider.Show("ToastCacheCleared", null, MessageSeverity.Success);
    }

    [RelayCommand]
    private async Task ExportDiagnosticsAsync()
    {
        try
        {
            var suggestedFileName =
                $"{Core.Constants.App.AppName}_Diagnostics_{DateTime.Now:yyyyMMdd_HHmmss}";
            IDictionary<string, IList<string>> fileTypeChoices = new Dictionary<string, IList<string>>
            {
                { "Zip Archive", new List<string> { ".zip" } }
            };

            var (_, filePath) =
                await _filePickerProvider.PickSaveFileAsync(fileTypeChoices,
                    suggestedFileName, WindowType.SettingsWindow);
            if (filePath == null)
            {
                return;
            }

            var diagnostics = BuildDiagnosticsSummary();
            var statusPrefix = _localizationService.GetLocalizedString("DiagnosticsExportingStatus");

            void UpdateProgress(double percent)
            {
                if (!IsExportingDiagnostics)
                {
                    return;
                }

                DiagnosticsExportProgress = Math.Clamp(percent, 0, 100);
                DiagnosticsExportStatusText = $"{statusPrefix} {DiagnosticsExportProgress:0}%";
            }

            IsExportingDiagnostics = true;
            DiagnosticsExportProgress = 0;
            DiagnosticsExportStatusText = $"{statusPrefix} 0%";
            try
            {
                var progress = new Progress<DiagnosticsArchiveProgress>(p =>
                {
                    var percent = p.TotalBytes > 0
                        ? (double)p.BytesProcessed / p.TotalBytes * 100
                        : 100;
                    UpdateProgress(percent);
                });

                await Task.Run(() =>
                {
                    var systemDiagnostics = _systemDiagnosticsProvider.Collect();
                    var allDiagnostics = diagnostics.Concat(systemDiagnostics.SummaryLines).ToList();
                    AppDiagnosticsHelper.CreateArchive(filePath, PathHelper.LogDirectory, allDiagnostics,
                        systemDiagnostics.TextEntries, systemDiagnostics.Attachments, progress);
                });
            }
            finally
            {
                IsExportingDiagnostics = false;
            }

            _globalToastProvider.Show("ToastDiagnosticsExported", null, MessageSeverity.Success);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to export diagnostics.");
            _globalToastProvider.Show("ExportDiagnosticsFailed", ex.Message, MessageSeverity.Error);
        }
    }

    private IReadOnlyList<(string Key, string Value)> BuildDiagnosticsSummary()
    {
        var general = AppSettings.GeneralSettings;
        var translation = AppSettings.TranslationSettings;
        var lines = new List<(string Key, string Value)>();

        static string OnOff(bool value) => value ? "on" : "off";

        // App
        lines.Add(("", "== App =="));
        lines.Add(("App version", MetadataHelper.AppVersion));
        lines.Add(("App name", Core.Constants.App.AppName));
        lines.Add(("OS", RuntimeInformation.OSDescription));
        lines.Add(("Runtime", RuntimeInformation.FrameworkDescription));
        lines.Add(("Architecture", RuntimeInformation.ProcessArchitecture.ToString()));
        lines.Add(("UI language", general.LanguageCode));
        lines.Add(("System culture", CultureInfo.CurrentCulture.Name));
        lines.Add(("Debug logs", OnOff(AppSettings.AdvancedSettings.WriteDebugLogs)));

        // Display
        lines.Add(("", "== Display =="));
        try
        {
            var monitors = _monitorProvider.GetMonitors();
            lines.Add(("Monitors", $"{monitors.Count} active"));
            foreach (var monitor in monitors)
            {
                var rect = _monitorProvider.GetMonitorRectFromDeviceName(monitor.GdiDeviceName);
                lines.Add((monitor.GdiDeviceName, $"{rect.Width}x{rect.Height} at ({rect.X},{rect.Y})"));
            }
        }
        catch (Exception ex)
        {
            lines.Add(("Monitors", $"unavailable ({ex.GetType().Name})"));
        }

        // Media library
        var enabledFolders = AppSettings.LocalMediaFolders.Where(x => x.IsEnabled).ToList();
        var folderTypeSummary = string.Join(", ",
            enabledFolders.GroupBy(x => x.SourceType)
                .OrderBy(x => x.Key.ToString(), StringComparer.Ordinal)
                .Select(x => $"{x.Key} {x.Count()}"));
        lines.Add(("", "== Media library =="));
        lines.Add(("Media folders", enabledFolders.Count > 0 ? $"{enabledFolders.Count} ({folderTypeSummary})" : "0"));

        // Playback
        lines.Add(("", "== Playback =="));
        lines.Add(("External source active", OnOff(_gsmtcService.IsExternalSourceActive)));
        var playbackSource = _gsmtcService.CurrentMediaSourceProviderInfo;
        lines.Add(("Current playback source", string.IsNullOrWhiteSpace(playbackSource?.Provider) ? "(none)" : playbackSource.Provider));
        if (playbackSource != null)
        {
            lines.Add(("Playback offset", $"{playbackSource.PositionOffset} ms"));
            lines.Add(("Reset offset on song change", OnOff(playbackSource.ResetPositionOffsetOnSongChanged)));
            lines.Add(("Search type", playbackSource.LyricsSearchType.ToString()));
            lines.Add(("Match threshold", $"{playbackSource.MatchingThreshold}%"));
            lines.Add(("Timeline sync", playbackSource.IsTimelineSyncEnabled
                ? $"on ({playbackSource.TimelineSyncThreshold} ms)"
                : "off"));
            lines.Add(("Memory reader", OnOff(playbackSource.IsMemoryReaderEnabled)));
        }

        var song = _gsmtcService.CurrentSongInfo;
        var isSongPlaceholder = ReferenceEquals(song, SongInfoExtensions.Placeholder);
        if (!isSongPlaceholder)
        {
            lines.Add(("Current song", $"{song.Title} - {song.Artist} ({song.Duration:0}s)"));
        }

        var currentLyricsProvider = _gsmtcService.GetCurrentLyricsProvider();
        lines.Add(("Current lyrics provider", currentLyricsProvider?.ToString() ?? "(none)"));
        var lyricsResult = _gsmtcService.CurrentLyricsSearchResult;
        if (lyricsResult != null && lyricsResult.IsFound && lyricsResult.MatchPercentage >= 0)
        {
            lines.Add(("Current lyrics match", $"{lyricsResult.MatchPercentage}%"));
        }

        if (!isSongPlaceholder && currentLyricsProvider != null)
        {
            lines.Add(("Current song offset", $"{_lyricsOffsetService.GetOffset(song, currentLyricsProvider)} ms"));
        }

        // Playback sources
        lines.Add(("", "== Playback sources =="));
        var enabledSources = AppSettings.MediaSourceProvidersInfo
            .Where(x => x.IsEnabled)
            .OrderBy(x => x.Provider, StringComparer.Ordinal)
            .ToList();
        if (enabledSources.Count == 0)
        {
            lines.Add(("Sources", "(none)"));
        }

        foreach (var source in enabledSources)
        {
            var name = string.IsNullOrWhiteSpace(source.Provider) ? "(unknown)" : source.Provider;
            var lyricsProviders = string.Join(", ", source.LyricsSearchProvidersInfo
                .Where(x => x.IsEnabled)
                .Select(x => x.Provider.ToString()));
            var albumArtProviders = string.Join(", ", source.AlbumArtSearchProvidersInfo
                .Where(x => x.IsEnabled)
                .Select(x => x.Provider.ToString()));
            var integrations = new List<string>();
            if (source.IsLastFMTrackEnabled)
            {
                integrations.Add("Last.fm");
            }

            if (source.IsListenBrainzTrackEnabled)
            {
                integrations.Add("ListenBrainz");
            }

            if (source.IsDiscordPresenceEnabled)
            {
                integrations.Add("Discord");
            }

            lines.Add((name,
                $"lyrics: {(lyricsProviders.Length > 0 ? lyricsProviders : "none")} | " +
                $"album art: {(albumArtProviders.Length > 0 ? albumArtProviders : "none")} | " +
                $"integrations: {(integrations.Count > 0 ? string.Join(", ", integrations) : "none")}"));
        }

        // Lyrics processing
        lines.Add(("", "== Lyrics processing =="));
        lines.Add(("Translation", translation.IsTranslationEnabled
            ? $"enabled (target {translation.SelectedTargetLanguageCode})"
            : "off"));
        lines.Add(("LibreTranslate", translation.IsLibreTranslateEnabled
            ? (string.IsNullOrWhiteSpace(translation.LibreTranslateServer) ? "on (server not set)" : "on")
            : "off"));
        lines.Add(("Transliteration",
            $"Mandarin={OnOff(translation.IsMandarinRomanizationEnabled)}, " +
            $"Cantonese={OnOff(translation.IsCantoneseRomanizationEnabled)}, " +
            $"Japanese={OnOff(translation.IsJapaneseRomanizationEnabled)}, " +
            $"Korean={OnOff(translation.IsKoreanRomanizationEnabled)}"));
        lines.Add(("Chinese conversion", translation.ChineseConversion.ToString()));
        lines.Add(("Lyrics filter", OnOff(translation.IsFilterEnabled)));

        // Plugins
        lines.Add(("", "== Plugins =="));
        if (AppSettings.PluginsInfo.Count == 0)
        {
            lines.Add(("Plugins", "(none)"));
        }
        else
        {
            foreach (var plugin in AppSettings.PluginsInfo.OrderBy(x => x.Id, StringComparer.Ordinal))
            {
                var version = plugin.Plugin?.Version ?? "?";
                lines.Add((plugin.Id,
                    $"v{version} - {(plugin.IsEnabled ? "enabled" : "disabled")}, {(plugin.IsInitialized ? "initialized" : "not initialized")}"));
            }
        }

        // Output
        lines.Add(("", "== Output =="));
        var ndiAvailable = false;
        try
        {
            ndiAvailable = _ndiOutputProvider.IsRuntimeAvailable;
        }
        catch (Exception)
        {
        }
        lines.Add(("NDI runtime", ndiAvailable ? "available" : "unavailable"));

        return lines;
    }

    [RelayCommand]
    private void ReplayGuide()
    {
        _windowManagerProvider.OpenOrShowWindow(WindowType.GuideWindow);
    }

    [RelayCommand]
    private async Task OpenAppStorePageAsync()
    {
        await _launcherProvider.LaunchUriAsync(new Uri(Link.StorePage));
    }

    [RelayCommand]
    private async Task CheckAppUpdateAsync()
    {
        await AppUpdateService.UpdateAvailabilityAsync();
    }
}