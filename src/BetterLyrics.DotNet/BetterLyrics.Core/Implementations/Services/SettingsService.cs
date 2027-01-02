// 2025/6/23 by Zhe Fang

using BetterLyrics.Core.Collections;
using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Extensions;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Domain;
using BetterLyrics.Core.Messages.AppSettings;
using BetterLyrics.Core.Models.Settings;
using BetterLyrics.Core.Serialization;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Text.Json;

namespace BetterLyrics.Core.Implementations.Services;

/// <summary>
/// Singleton Service
/// </summary>
public class SettingsService : ISettingsService
{
    private readonly IAppUIThreadProvider _appUiThreadProvider;
    private readonly ILocalizationService _localizationService;
    private readonly ISystemUIProvider _systemUiProvider;
    private readonly ILogger<SettingsService> _logger;
    private readonly DebouncedPersistenceQueue _writeQueue;
    private int _saveIndicatorVersion;
    private bool _isSavingSettings;
    private bool _showSavedSettingsIndicator;

    public AppSettings AppSettings { get; set; }

    private void SetSaveIndicator(bool isSaving, bool showSaved)
    {
        if (_isSavingSettings == isSaving && _showSavedSettingsIndicator == showSaved)
        {
            return;
        }

        _isSavingSettings = isSaving;
        _showSavedSettingsIndicator = showSaved;
        WeakReferenceMessenger.Default.Send(new SettingsSaveStatusChangedMessage(isSaving, showSaved));
    }

    public SettingsService(
        ILocalizationService localizationService,
        IAppUIThreadProvider appUiThreadProvider,
        ISystemUIProvider systemUiProvider,
        ILogger<SettingsService> logger)
    {
        _localizationService = localizationService;
        _appUiThreadProvider = appUiThreadProvider;
        _systemUiProvider = systemUiProvider;
        _logger = logger;
        _writeQueue = new DebouncedPersistenceQueue(SaveAppSettingsAsync, 250);

        AppSettings = ReadAppSettings();

        AppSettings.PropertyChanged += AppSettings_PropertyChanged;

        AppSettings.TranslationSettings.PropertyChanged += AppSettings_PropertyChanged;
        AppSettings.GeneralSettings.PropertyChanged += AppSettings_PropertyChanged;
        AppSettings.MusicGallerySettings.PropertyChanged += AppSettings_PropertyChanged;
        AppSettings.AdvancedSettings.PropertyChanged += AppSettings_PropertyChanged;
        AppSettings.LyricsSaveConfig.PropertyChanged += AppSettings_PropertyChanged;
        AppSettings.SystemTraySettings.PropertyChanged += AppSettings_PropertyChanged;
        AppSettings.LyricsCardSettings.PropertyChanged += AppSettings_PropertyChanged;
        AppSettings.DiscordSettings.PropertyChanged += AppSettings_PropertyChanged;
        AppSettings.LastFMSettings.PropertyChanged += AppSettings_PropertyChanged;

        AppSettings.MediaSourceProvidersInfo.CollectionChanged += AppSettings_CollectionChanged;
        AppSettings.MediaSourceProvidersInfo.ItemPropertyChanged += AppSettings_ItemPropertyChanged;

        AppSettings.ArtistImageSearchProvidersInfo.CollectionChanged += AppSettings_CollectionChanged;
        AppSettings.ArtistImageSearchProvidersInfo.ItemPropertyChanged += AppSettings_ItemPropertyChanged;

        AppSettings.LocalMediaFolders.CollectionChanged += AppSettings_CollectionChanged;
        AppSettings.LocalMediaFolders.ItemPropertyChanged += AppSettings_ItemPropertyChanged;

        AppSettings.MappedSongSearchQueries.CollectionChanged += AppSettings_CollectionChanged;
        AppSettings.MappedSongSearchQueries.ItemPropertyChanged += AppSettings_ItemPropertyChanged;

        AppSettings.WindowBoundsRecords.CollectionChanged += AppSettings_CollectionChanged;
        AppSettings.WindowBoundsRecords.ItemPropertyChanged += AppSettings_ItemPropertyChanged;

        AppSettings.StarredPlaylists.CollectionChanged += AppSettings_CollectionChanged;
        AppSettings.StarredPlaylists.ItemPropertyChanged += AppSettings_ItemPropertyChanged;

        AppSettings.PluginsInfo.CollectionChanged += AppSettings_CollectionChanged;
        AppSettings.PluginsInfo.ItemPropertyChanged += AppSettings_ItemPropertyChanged;

        AppSettings.LyricsCardConfigs.CollectionChanged += AppSettings_CollectionChanged;
        AppSettings.LyricsCardConfigs.ItemPropertyChanged += AppSettings_ItemPropertyChanged;

        AppSettings.LayoutProfiles.CollectionChanged += AppSettings_CollectionChanged;
        AppSettings.LayoutProfiles.ItemPropertyChanged += AppSettings_ItemPropertyChanged;

        //AppSettings.MusicGallerySettings.PlayQueuePaths.CollectionChanged += AppSettings_CollectionChanged;

        AppSettings.Version = MetadataHelper.AppVersion;

        _logger.LogInformation("Settings loaded from {SettingsPath}. App version: {AppVersion}.",
            PathHelper.SettingsFilePath, AppSettings.Version);
        _logger.LogDebug("Settings snapshot: media folders={FolderCount}, playback sources={ProviderCount}, plugins={PluginCount}, debug logs={WriteDebugLogs}.",
            AppSettings.LocalMediaFolders.Count, AppSettings.MediaSourceProvidersInfo.Count,
            AppSettings.PluginsInfo.Count, AppSettings.AdvancedSettings.WriteDebugLogs);

        EnsureMediaSourceProvidersInfo();
        EnsureArtistImageSearchProvidersInfo();
        EnsureStarredPlaylists();
        EnsureLayoutProfiles();
        EnsureLyricsWindowStatus();
    }

    /// <summary>
    /// Export settings to specific folder
    /// </summary>
    /// <param name="exportPath">Target folder path (not file path)</param>
    public void ExportSettings(string exportPath)
    {
        // 导出到文件
        var fileName = $"BetterLyrics_Settings_Export_{DateTime.Now:yyyyMMdd_HHmmss}.json";
        var exportFilePath = Path.Combine(exportPath, fileName);

        var exportJson = JsonSerializer.Serialize(AppSettings, SourceGenerationContext.Default.AppSettings);
        File.WriteAllText(exportFilePath, exportJson);

        _logger.LogInformation("Settings exported to {Path}.", exportFilePath);
    }

    /// <summary>
    /// Indicate a value whether import action is successfullt done
    /// </summary>
    /// <param name="importPath"></param>
    /// <returns></returns>
    public bool ImportSettings(string importPath)
    {
        if (!File.Exists(importPath))
        {
            _logger.LogWarning("Settings import failed: file does not exist at {Path}.", importPath);
            return false;
        }

        try
        {
            var importJson = File.ReadAllText(importPath);
            if (string.IsNullOrWhiteSpace(importJson) || importJson.StartsWith('\0'))
            {
                _logger.LogWarning("Settings import failed: file at {Path} is empty or invalid.", importPath);
                return false;
            }

            var importData = JsonSerializer.Deserialize(importJson, SourceGenerationContext.Default.AppSettings);

            if (importData == null)
            {
                _logger.LogWarning("Settings import failed: deserialized settings are null for {Path}.", importPath);
                return false;
            }

            AppSettings = importData;
            SaveAppSettings();
            _logger.LogInformation("Settings imported from {Path}.", importPath);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Settings import failed for {Path}.", importPath);
            return false;
        }
    }

    private void EnsureMediaSourceProvidersInfo()
    {
        foreach (var x in AppSettings.MediaSourceProvidersInfo)
        {
            // 同步歌词提供源
            SyncProviderInfo(
                x.LyricsSearchProvidersInfo,
                p => p.Provider,
                p => new LyricsSearchProviderInfo(p, true),
                p => p.IsInternal()
            );

            // 同步封面提供源
            SyncProviderInfo(
                x.AlbumArtSearchProvidersInfo,
                p => p.Provider,
                p => new AlbumArtSearchProviderInfo(p, true)
            );

            // 为历史配置补齐字段纠正的默认规则（例如 Apple Music 的「歌手 — 专辑」拆分）
            x.EnsureFieldCorrectionRulesSeeded();
        }
    }

    private void EnsureArtistImageSearchProvidersInfo()
    {
        SyncProviderInfo(
            AppSettings.ArtistImageSearchProvidersInfo,
            p => p.Provider,
            p => new ArtistImageSearchProviderInfo(p, true));
    }

    private void EnsureLyricsWindowStatus()
    {
        var records = AppSettings.WindowBoundsRecords;
        var layoutProfiles = AppSettings.LayoutProfiles;
        if (records.Count == 0)
        {
            foreach (var mode in Enum.GetValues<LyricsWindowMode>())
            {
                records.Add(new LyricsWindowStatus(mode)
                {
                    IsDefault = mode == LyricsWindowMode.Standard
                });
            }
        }

        foreach (var item in records)
        {
            if (item.LayoutProfileId == Guid.Empty)
            {
                var mode = item.GetDefaultLayoutProfileMode();
                var layoutProfile = layoutProfiles.FirstOrDefault(p => p.Mode == mode);
                if (layoutProfile != null)
                {
                    item.LayoutProfileId = layoutProfile.Id;
                }
            }
        }

        var playerLyricsWindowStatus = AppSettings.MusicGallerySettings.LyricsWindowStatus;
        if (playerLyricsWindowStatus.LayoutProfileId == Guid.Empty)
        {
            var layoutProfile = layoutProfiles.FirstOrDefault(p => p.Mode == NowPlayingLayoutMode.LeftAlbumArtRightLyrics);
            if (layoutProfile != null)
            {
                playerLyricsWindowStatus.LayoutProfileId = layoutProfile.Id;
            }
        }
    }

    private void EnsureLayoutProfiles()
    {
        foreach (var mode in Enum.GetValues<NowPlayingLayoutMode>())
        {
            if (mode == NowPlayingLayoutMode.Custom)
            {
                continue;
            }

            var existing = AppSettings.LayoutProfiles.FirstOrDefault(p => p.Mode == mode);
            if (existing == null)
            {
                AppSettings.LayoutProfiles.Add(new LayoutProfile(mode));
            }
            else
            {
                var id = existing.Id;
                var index = AppSettings.LayoutProfiles.IndexOf(existing);
                AppSettings.LayoutProfiles[index] = new LayoutProfile(mode)
                {
                    Id = id
                };
            }
        }

        foreach (var profile in AppSettings.LayoutProfiles)
        {
            if (profile.Mode == NowPlayingLayoutMode.Custom && !profile.IsPlaybackControlMigrated)
            {
                if (profile.Placements.All(p => p.ComponentType != ComponentType.PlaybackControl))
                {
                    profile.Placements.Add(new ComponentPlacement
                    {
                        ComponentType = ComponentType.PlaybackControl,
                        Row = 0,
                        Column = 0,
                        RowSpan = profile.RowDefinitions.Count > 0 ? profile.RowDefinitions.Count : 1,
                        ColumnSpan = profile.ColumnDefinitions.Count > 0 ? profile.ColumnDefinitions.Count : 1,
                        HorizontalAlignment = AppHorizontalAlignment.Stretch,
                        VerticalAlignment = AppVerticalAlignment.Bottom
                    });
                }
                profile.IsPlaybackControlMigrated = true;
            }
        }
    }

    /// <summary>
    /// 通用同步方法：仅管理枚举值 < 1000 的项
    /// </summary>
    private void SyncProviderInfo<TEnum, TItem>(
        IList<TItem> collection,
        Func<TItem, TEnum> enumSelector,
        Func<TEnum, TItem> itemFactory,
        Func<TEnum, bool>? shouldExclude = null)
        where TEnum : struct, Enum
        where TItem : INotifyPropertyChanged
    {
        var allEnums = Enum.GetValues<TEnum>();
        var targetValidEnums = new HashSet<TEnum>();

        foreach (var e in allEnums)
        {
            if (Convert.ToInt32(e) >= 1000)
            {
                continue;
            }
            if (shouldExclude != null && shouldExclude(e))
            {
                continue;
            }
            targetValidEnums.Add(e);
        }

        var itemsToRemove = collection.Where(item =>
        {
            var enumVal = enumSelector(item);
            var intVal = Convert.ToInt32(enumVal);

            if (intVal >= 1000)
            {
                return false;
            }

            return !targetValidEnums.Contains(enumVal);
        }).ToList();

        foreach (var item in itemsToRemove)
        {
            collection.Remove(item);
        }

        var existingEnums = collection.Select(enumSelector).ToHashSet();

        foreach (var p in targetValidEnums)
        {
            if (!existingEnums.Contains(p))
            {
                collection.Add(itemFactory(p));
            }
        }
    }

    private void EnsureStarredPlaylists()
    {
        if (!AppSettings.StarredPlaylists.Any(x => x.IsDefault))
        {
            AppSettings.StarredPlaylists.Insert(0, new SongsTabInfo
            {
                Name = _localizationService.GetLocalizedString("MusicGalleryPageAllSongs"),
                Icon = nameof(FluentIcons.Common.Symbol.Grid),
                FilterProperty = CommonSongProperty.Title,
                FilterValue = string.Empty
            });
        }
    }

    private void AppSettings_ItemPropertyChanged(object? sender, ItemPropertyChangedEventArgs e)
    {
        WriteAppSettings();
    }

    private void AppSettings_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        WriteAppSettings();
    }

    private void AppSettings_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(GeneralSettings.LanguageCode))
        {
            _systemUiProvider.SetAppLanguage(AppSettings.GeneralSettings.LanguageCode);
        }
        WriteAppSettings();
    }

    private static AppSettings ReadAppSettings()
    {
        return SettingsIO.ReadSettings(PathHelper.SettingsFilePath, SourceGenerationContext.Default.AppSettings);
    }

    private void WriteAppSettings()
    {
        var version = Interlocked.Increment(ref _saveIndicatorVersion);

        ExecuteOnUIThread(() =>
        {
            if (version != Volatile.Read(ref _saveIndicatorVersion))
            {
                return;
            }

            SetSaveIndicator(true, false);
        });

        var pendingWrite = _writeQueue.Schedule();
        _ = CompleteSavingWhenPersistedAsync(version, pendingWrite);
    }

    private async Task CompleteSavingWhenPersistedAsync(int version, Task pendingWrite)
    {
        try
        {
            await pendingWrite;
        }
        catch
        {
        }

        if (version != Volatile.Read(ref _saveIndicatorVersion))
        {
            return;
        }

        ExecuteOnUIThread(() =>
        {
            if (version != Volatile.Read(ref _saveIndicatorVersion))
            {
                return;
            }

            SetSaveIndicator(false, true);
        });

        _ = HideSavedSettingsIndicatorAsync(version);
    }

    private Task SaveAppSettingsAsync()
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        ExecuteOnUIThread(() =>
        {
            try
            {
                SaveAppSettings();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to save settings to {SettingsPath}.", PathHelper.SettingsFilePath);
            }
            finally
            {
                tcs.TrySetResult();
            }
        });

        return tcs.Task;
    }

    private async Task HideSavedSettingsIndicatorAsync(int version)
    {
        await Task.Delay(2000);

        ExecuteOnUIThread(() =>
        {
            if (version == Volatile.Read(ref _saveIndicatorVersion))
            {
                SetSaveIndicator(false, false);
            }
        });
    }

    public Task WaitForPendingWritesAsync()
    {
        return _writeQueue.WaitForPendingAsync();
    }

    public void Flush()
    {
        var version = Interlocked.Increment(ref _saveIndicatorVersion);

        ExecuteOnUIThread(() =>
        {
            try
            {
                SaveAppSettings();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to save settings to {SettingsPath}.", PathHelper.SettingsFilePath);
            }

            if (version == Volatile.Read(ref _saveIndicatorVersion))
            {
                SetSaveIndicator(false, false);
            }
        });
    }

    private void ExecuteOnUIThread(Action action)
    {
        try
        {
            _appUiThreadProvider.Execute(action);
        }
        catch (InvalidOperationException)
        {
            action();
        }
    }

    private void SaveAppSettings()
    {
        SettingsIO.SaveSettings(PathHelper.SettingsFilePath, AppSettings, SourceGenerationContext.Default.AppSettings);
        _logger.LogDebug("Settings saved to {SettingsPath}.", PathHelper.SettingsFilePath);
    }
}