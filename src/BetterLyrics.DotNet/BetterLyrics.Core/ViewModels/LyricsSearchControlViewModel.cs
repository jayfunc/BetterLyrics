using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Extensions;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Interfaces.ViewModels;
using BetterLyrics.Core.Messages.Playback;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Entities;
using BetterLyrics.Core.Models.Lyrics;
using BetterLyrics.Core.Models.Settings;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Net;
using LyricsContentParser = BetterLyrics.Core.Helpers.Lyrics.ContentParser.LyricsContentParser;

namespace BetterLyrics.Core.ViewModels;

/// <summary>
/// Singleton ViewModel
/// </summary>
public partial class LyricsSearchControlViewModel : ObservableRecipient, ISingletonViewModel,
    IRecipient<CurrentSongInfoChangedMessage>,
    IRecipient<LyricsOffsetChangedMessage>
{
    private readonly IAppUIThreadProvider _appUIThreadProvider;
    private readonly IGlobalToastProvider _globalToastProvider;
    private readonly ILyricsSearchService _lyricsSearchService;
    private readonly ISettingsService _settingsService;
    private readonly ISongSearchMapService _songSearchMapService;
    private readonly ILyricsOffsetService _lyricsOffsetService;
    private readonly ILocalizationService _localizationService;
    private readonly ILogger<LyricsSearchControlViewModel> _logger;
    private bool _isSyncingCurrentSongOffset;
    private bool _hasSavedMapping;
    private bool _savedPureMusic;
    private LyricsProvider? _savedLyricsProvider;

    public IGsmtcService GsmtcService { get; set; }

    [ObservableProperty] public partial AppSettings AppSettings { get; set; }

    [ObservableProperty] public partial ObservableCollection<LyricsCacheItem> LyricsSearchResults { get; set; } = [];

    [ObservableProperty] public partial LyricsCacheItem? SelectedLyricsSearchResult { get; set; }

    [ObservableProperty] public partial ObservableCollection<LyricsData>? LyricsDataArr { get; set; }

    [ObservableProperty] public partial int SelectedTrackIndex { get; set; } = 0;

    [ObservableProperty]
    public partial MappedSongSearchQuery? MappedSongSearchQuery { get; set; }

    [ObservableProperty] public partial bool IsSearching { get; set; } = false;

    [ObservableProperty] public partial int CurrentSongOffsetMs { get; set; }

    [ObservableProperty] public partial bool CanAdjustCurrentSongOffset { get; set; }

    [ObservableProperty] public partial LyricsProvider? CurrentLyricsProvider { get; set; }

    [ObservableProperty] public partial bool IsLyricsSourceManual { get; set; }

    [ObservableProperty] public partial bool IsLyricsSourceAuto { get; set; }

    [ObservableProperty] public partial bool IsLyricsSourcePureMusic { get; set; }

    [ObservableProperty] public partial LyricsProvider? BoundLyricsProvider { get; set; }

    [ObservableProperty] public partial string LyricsSourceAutoStrategyText { get; set; } = string.Empty;

    private readonly Task _initializationTask;

    public LyricsSearchControlViewModel(
    ILyricsSearchService lyricsSearchService,
    IGsmtcService gsmtcService,
    ISettingsService settingsService,
    ISongSearchMapService songSearchMapService,
    IAppUIThreadProvider appUiThreadProvider,
    IGlobalToastProvider globalToastProvider,
    ILyricsOffsetService lyricsOffsetService,
    ILocalizationService localizationService,
    ILogger<LyricsSearchControlViewModel> logger)
    {
        _lyricsSearchService = lyricsSearchService;
        _settingsService = settingsService;
        _songSearchMapService = songSearchMapService;
        _appUIThreadProvider = appUiThreadProvider;
        _globalToastProvider = globalToastProvider;
        _lyricsOffsetService = lyricsOffsetService;
        _localizationService = localizationService;
        _logger = logger;

        GsmtcService = gsmtcService;
        AppSettings = _settingsService.AppSettings;

        GsmtcService.PropertyChanged += GsmtcService_PropertyChanged;
        RefreshCurrentSongOffset();

        _initializationTask = InitMappedSongSearchQueryAsync();

        IsActive = true;
    }

    partial void OnCurrentSongOffsetMsChanged(int value)
    {
        if (_isSyncingCurrentSongOffset) return;

        var songInfo = GsmtcService.CurrentSongInfo;
        var provider = GsmtcService.GetCurrentLyricsProvider();
        if (ReferenceEquals(songInfo, SongInfoExtensions.Placeholder) || provider == null) return;

        _lyricsOffsetService.SetOffset(songInfo, provider, value);
    }

    private void RefreshCurrentSongOffset()
    {
        var songInfo = GsmtcService.CurrentSongInfo;
        var provider = GsmtcService.GetCurrentLyricsProvider();
        var canAdjust = !ReferenceEquals(songInfo, SongInfoExtensions.Placeholder) && provider != null;

        CurrentLyricsProvider = provider;
        CanAdjustCurrentSongOffset = canAdjust;

        _isSyncingCurrentSongOffset = true;
        try
        {
            CurrentSongOffsetMs = canAdjust ? _lyricsOffsetService.GetOffset(songInfo, provider) : 0;
        }
        finally
        {
            _isSyncingCurrentSongOffset = false;
        }
    }

    private void GsmtcService_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(IGsmtcService.CurrentSongInfo)
            or nameof(IGsmtcService.CurrentLyricsData)
            or nameof(IGsmtcService.CurrentLyricsSearchResult))
        {
            _appUIThreadProvider.Execute(RefreshCurrentSongOffset);
        }

        if (e.PropertyName is nameof(IGsmtcService.CurrentSongInfo)
            or nameof(IGsmtcService.CurrentMediaSourceProviderInfo))
        {
            _appUIThreadProvider.Execute(RefreshLyricsSourceMode);
        }
    }

    public void RefreshLyricsSourceMode()
    {
        var songInfo = GsmtcService.CurrentSongInfo;
        var hasSong = !ReferenceEquals(songInfo, SongInfoExtensions.Placeholder);
        var isPureMusic = hasSong && _hasSavedMapping && _savedPureMusic;
        var isManual = hasSong && !isPureMusic && _hasSavedMapping && _savedLyricsProvider != null;
        var isAuto = hasSong && !isPureMusic && !isManual;

        IsLyricsSourcePureMusic = isPureMusic;
        IsLyricsSourceManual = isManual;
        IsLyricsSourceAuto = isAuto;
        BoundLyricsProvider = isManual ? _savedLyricsProvider : null;

        if (isAuto)
        {
            var searchType = GsmtcService.CurrentMediaSourceProviderInfo?.LyricsSearchType ?? LyricsSearchType.Sequential;
            LyricsSourceAutoStrategyText = _localizationService.GetLocalizedString(
                searchType == LyricsSearchType.BestMatch
                    ? "SettingsPageLyricsSearchBestMatch/Content"
                    : "SettingsPageLyricsSearchSequential/Content");
        }
        else
        {
            LyricsSourceAutoStrategyText = string.Empty;
        }
    }

    public async Task ApplySearchLinkAsync(string title, string artist, string album)
    {
        await _initializationTask;

        if (string.IsNullOrEmpty(title) && string.IsNullOrEmpty(artist) && string.IsNullOrEmpty(album))
            return;

        MappedSongSearchQuery ??= new MappedSongSearchQuery();
        MappedSongSearchQuery.MappedTitle = title;
        MappedSongSearchQuery.MappedArtist = artist;
        MappedSongSearchQuery.MappedAlbum = album;

        if (!IsSearching)
            SearchCommand.Execute(null);
    }

    private async Task InitMappedSongSearchQueryAsync()
    {
        LyricsSearchResults.Clear();
        LyricsDataArr = null;

        _hasSavedMapping = false;
        _savedPureMusic = false;
        _savedLyricsProvider = null;

        if (GsmtcService.CurrentSongInfo != SongInfoExtensions.Placeholder)
        {
            var found = await _songSearchMapService.TryGetMappingAsync(GsmtcService.CurrentSongInfo);

            if (found == null)
                MappedSongSearchQuery = new MappedSongSearchQuery
                {
                    OriginalTitle = GsmtcService.CurrentSongInfo.Title,
                    OriginalArtist = GsmtcService.CurrentSongInfo.Artist,
                    OriginalAlbum = GsmtcService.CurrentSongInfo.Album,
                    MappedTitle = GsmtcService.CurrentSongInfo.Title,
                    MappedArtist = GsmtcService.CurrentSongInfo.Artist,
                    MappedAlbum = GsmtcService.CurrentSongInfo.Album
                };
            else
            {
                MappedSongSearchQuery = (MappedSongSearchQuery)found.Clone();
                _hasSavedMapping = true;
                _savedPureMusic = found.IsMarkedAsPureMusic;
                _savedLyricsProvider = found.LyricsSearchProvider;
            }
        }

        RefreshLyricsSourceMode();
    }

    public void PlayLyricsLine(LyricsLine? value)
    {
        if (value?.StartMs == null) return;

        _ = GsmtcService.ChangePositionAsync(value.StartMs / 1000.0);
    }

    partial void OnMappedSongSearchQueryChanged(MappedSongSearchQuery? value)
    {
        WeakReferenceMessenger.Default.Send(new MappedSongSearchQueryChangedMessage(value));
    }

    partial void OnSelectedLyricsSearchResultChanged(LyricsCacheItem? value)
    {
        MappedSongSearchQuery?.LyricsSearchProvider = value?.Provider;
        if (value?.Raw != null)
        {
            LyricsDataArr = [.. value.LyricsDataArr ?? []];
            SelectedTrackIndex = 0;
        }
        else
        {
            LyricsDataArr = null;
        }
    }

    [RelayCommand]
    private void Search()
    {
        if (MappedSongSearchQuery == null) return;

        IsSearching = true;
        LyricsSearchResults.Clear();
        MappedSongSearchQuery.LyricsSearchProvider = null;

        var activeProviders = _lyricsSearchService.GetActiveProviders();
        foreach (var provider in activeProviders)
            LyricsSearchResults.Add(new LyricsCacheItem
            {
                Provider = provider,
                IsSearching = true
            });

        _ = Task.Run(async () =>
        {
            try
            {
                var songInfo = ((SongInfo)GsmtcService.CurrentSongInfo.Clone())
                    .WithTitle(MappedSongSearchQuery.MappedTitle)
                    .WithArtist(MappedSongSearchQuery.MappedArtist)
                    .WithAlbum(MappedSongSearchQuery.MappedAlbum);

                var checkCache = !_settingsService.AppSettings.GeneralSettings.IgnoreCacheWhenSearching;

                await foreach (var item in _lyricsSearchService.SearchAllAsync(songInfo, checkCache, CancellationToken.None))
                {
                    var index = -1;
                    for (var i = 0; i < LyricsSearchResults.Count; i++)
                    {
                        if (LyricsSearchResults[i].Provider == item.Provider)
                        {
                            index = i;
                            break;
                        }
                    }

                    if (index != -1)
                    {
                        var parser = new LyricsContentParser();
                        await parser.ParseAsync(item, CancellationToken.None);
                        _appUIThreadProvider.Execute(() =>
                        {
                            LyricsSearchResults[index] = item;
                            item.IsSearching = false;
                            item.LyricsDataArr = parser.LyricsDataArr;
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Search: An error occurred while searching for lyrics.");
            }
            finally
            {
                _appUIThreadProvider.Execute(() =>
                {
                    for (var i = LyricsSearchResults.Count - 1; i >= 0; i--)
                    {
                        var result = LyricsSearchResults[i];
                        if (result.IsSearching)
                        {
                            result.IsSearching = false;
                        }
                    }
                });
            }
            _appUIThreadProvider.Execute(() =>
            {
                IsSearching = false;
            });
        });
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (MappedSongSearchQuery == null) return;

        await _songSearchMapService.SaveMappingAsync(MappedSongSearchQuery);

        _hasSavedMapping = true;
        _savedPureMusic = MappedSongSearchQuery.IsMarkedAsPureMusic;
        _savedLyricsProvider = MappedSongSearchQuery.LyricsSearchProvider;
        MappedSongSearchQuery = (MappedSongSearchQuery)MappedSongSearchQuery.Clone();
        RefreshLyricsSourceMode();
        GsmtcService.UpdateLyrics();
    }

    [RelayCommand]
    private async Task ResetAsync()
    {
        if (MappedSongSearchQuery == null) return;

        await _songSearchMapService.DeleteMappingAsync(MappedSongSearchQuery);
        await InitMappedSongSearchQueryAsync();
        SelectedLyricsSearchResult = null;
        GsmtcService.UpdateLyrics();
    }

    [RelayCommand]
    private void ResetMappedTitle()
    {
        MappedSongSearchQuery?.MappedTitle = MappedSongSearchQuery?.OriginalTitle ?? string.Empty;
    }

    [RelayCommand]
    private void ResetMappedArtist()
    {
        MappedSongSearchQuery?.MappedArtist = MappedSongSearchQuery?.OriginalArtist ?? string.Empty;
    }

    [RelayCommand]
    private void ResetMappedAlbum()
    {
        MappedSongSearchQuery?.MappedAlbum = MappedSongSearchQuery?.OriginalAlbum ?? string.Empty;
    }

    [RelayCommand]
    private async Task CopySearchLinkAsync()
    {
        var uriString = $"betterlyrics://lyrics/search/" +
                        $"title={WebUtility.UrlEncode(MappedSongSearchQuery?.MappedTitle)}&" +
                        $"artist={WebUtility.UrlEncode(MappedSongSearchQuery?.MappedArtist)}&" +
                        $"album={WebUtility.UrlEncode(MappedSongSearchQuery?.MappedAlbum)}";
        try
        {
            await TextCopy.ClipboardService.SetTextAsync(uriString);

            _globalToastProvider.Show("ActionCompleted", null, MessageSeverity.Success);
        }
        catch (Exception ex)
        {
            _globalToastProvider.Show("Error", ex.Message, MessageSeverity.Error);
        }
    }

    public void Receive(CurrentSongInfoChangedMessage message)
    {
        _ = InitMappedSongSearchQueryAsync();
        RefreshCurrentSongOffset();
    }

    public void Receive(LyricsOffsetChangedMessage message)
    {
        _appUIThreadProvider.Execute(RefreshCurrentSongOffset);
    }
}