using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Extensions;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Interfaces.ViewModels;
using BetterLyrics.Core.Messages.MediaLibrary;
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
    IRecipient<CurrentSongInfoMetadataChangedMessage>,
    IRecipient<LyricsOffsetChangedMessage>,
    IRecipient<MediaSourceLyricsSearchTypeChangedMessage>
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
    private CancellationTokenSource? _sessionSearchCts;
    private readonly Dictionary<LyricsProvider, CancellationTokenSource> _providerSearchCts = [];
    private readonly List<LyricsProvider> _providerOrder = [];
    private int _searchVersion;

    public IGsmtcService GsmtcService { get; set; }

    [ObservableProperty] public partial AppSettings AppSettings { get; set; }

    [ObservableProperty] public partial ObservableCollection<LyricsCacheItem> LyricsSearchResults { get; set; } = [];

    [ObservableProperty] public partial LyricsCacheItem? SelectedLyricsSearchResult { get; set; }

    [ObservableProperty] public partial ObservableCollection<LyricsData>? LyricsDataArr { get; set; }

    [ObservableProperty] public partial int SelectedTrackIndex { get; set; } = 0;

    [ObservableProperty]
    public partial MappedSongSearchQuery? MappedSongSearchQuery { get; set; }

    [ObservableProperty] public partial bool IsSearching { get; set; } = false;

    [ObservableProperty] public partial bool SortByMatchPercentage { get; set; } = false;

    [ObservableProperty] public partial int CurrentSongOffsetMs { get; set; }

    [ObservableProperty] public partial bool CanAdjustCurrentSongOffset { get; set; }

    [ObservableProperty] public partial bool HasCurrentLyricsProvider { get; set; }

    [ObservableProperty] public partial LyricsProvider? CurrentLyricsProvider { get; set; }

    [ObservableProperty] public partial bool IsLyricsSourceManual { get; set; }

    [ObservableProperty] public partial bool IsLyricsSourceAuto { get; set; }

    [ObservableProperty] public partial bool IsLyricsSourcePureMusic { get; set; }

    [ObservableProperty] public partial LyricsProvider? BoundLyricsProvider { get; set; }

    [ObservableProperty] public partial string LyricsSourceAutoStrategyText { get; set; } = string.Empty;

    [ObservableProperty] public partial bool IsRedirectLyricsProviderSelected { get; set; }

    [ObservableProperty] public partial bool IsShowingActiveLyricsPreview { get; set; }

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
        if (_isSyncingCurrentSongOffset || !CanAdjustCurrentSongOffset) return;

        var songInfo = GsmtcService.CurrentSongInfo;
        var provider = GsmtcService.GetCurrentLyricsProvider();
        if (ReferenceEquals(songInfo, SongInfoExtensions.Placeholder) || provider == null) return;

        _lyricsOffsetService.SetOffset(songInfo, provider, value);
    }

    private void RefreshCurrentSongOffset()
    {
        var songInfo = GsmtcService.CurrentSongInfo;
        var provider = GsmtcService.GetCurrentLyricsProvider();
        var hasProvider = !ReferenceEquals(songInfo, SongInfoExtensions.Placeholder) && provider != null;
        var canAdjust = hasProvider && _hasSavedMapping && _savedLyricsProvider == provider;

        CurrentLyricsProvider = provider;
        HasCurrentLyricsProvider = hasProvider;
        CanAdjustCurrentSongOffset = canAdjust;

        _isSyncingCurrentSongOffset = true;
        try
        {
            CurrentSongOffsetMs = hasProvider ? _lyricsOffsetService.GetOffset(songInfo, provider) : 0;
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
            or nameof(IGsmtcService.CurrentLyricsDataArr)
            or nameof(IGsmtcService.CurrentLyricsSearchResult))
        {
            _appUIThreadProvider.Execute(() =>
            {
                RefreshCurrentSongOffset();
                RefreshActiveLyricsPreview();
            });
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

        RefreshCurrentSongOffset();
    }

    public async Task ApplySearchLinkAsync(string title, string artist, string album)
    {
        await _initializationTask;

        if (string.IsNullOrEmpty(title) && string.IsNullOrEmpty(artist) && string.IsNullOrEmpty(album))
        {
            return;
        }

        MappedSongSearchQuery ??= new MappedSongSearchQuery();
        MappedSongSearchQuery.MappedTitle = title;
        MappedSongSearchQuery.MappedArtist = artist;
        MappedSongSearchQuery.MappedAlbum = album;

        if (!IsSearching)
        {
            SearchCommand.Execute(null);
        }
    }

    private async Task InitMappedSongSearchQueryAsync()
    {
        CancelActiveSearches();
        LyricsSearchResults.Clear();
        SelectedLyricsSearchResult = null;
        RefreshActiveLyricsPreview();

        _hasSavedMapping = false;
        _savedPureMusic = false;
        _savedLyricsProvider = null;

        if (GsmtcService.CurrentSongInfo != SongInfoExtensions.Placeholder)
        {
            var found = await _songSearchMapService.TryGetMappingAsync(GsmtcService.CurrentSongInfo);

            if (found == null)
            {
                MappedSongSearchQuery = new MappedSongSearchQuery
                {
                    OriginalTitle = GsmtcService.CurrentSongInfo.Title,
                    OriginalArtist = GsmtcService.CurrentSongInfo.Artist,
                    OriginalAlbum = GsmtcService.CurrentSongInfo.Album,
                    MappedTitle = GsmtcService.CurrentSongInfo.Title,
                    MappedArtist = GsmtcService.CurrentSongInfo.Artist,
                    MappedAlbum = GsmtcService.CurrentSongInfo.Album
                };
            }
            else
            {
                MappedSongSearchQuery = (MappedSongSearchQuery)found.Clone();
                _hasSavedMapping = true;
                _savedPureMusic = found.IsMarkedAsPureMusic;
                _savedLyricsProvider = found.LyricsSearchProvider;
            }
        }

        RefreshLyricsSourceMode();
        RefreshActiveLyricsPreview();
    }

    public void RefreshActiveLyricsPreview()
    {
        if (SelectedLyricsSearchResult != null)
        {
            return;
        }

        var result = GsmtcService.CurrentLyricsSearchResult;
        var data = GsmtcService.CurrentLyricsData;

        // 解析完成前 Provider 为空（加载占位），此时不预览
        if (result?.IsFound == true && data?.Provider != null)
        {
            // 当前生效歌词使用与搜索结果一致的完整轨道（原文 + 翻译/音译等）；
            // 轨道列表尚未就绪或与当前歌词不同源时退化为只预览原文
            var tracks = GsmtcService.CurrentLyricsDataArr;
            LyricsDataArr = tracks is { Count: > 0 } && ReferenceEquals(tracks[0], data)
                ? [.. tracks]
                : [data];
            SelectedTrackIndex = 0;
            IsShowingActiveLyricsPreview = true;
        }
        else
        {
            LyricsDataArr = null;
            IsShowingActiveLyricsPreview = false;
        }
    }

    public void PlayLyricsLine(LyricsLine? value)
    {
        if (value?.StartMs == null)
        {
            return;
        }

        _ = GsmtcService.ChangePositionAsync(value.StartMs / 1000.0);
    }

    partial void OnMappedSongSearchQueryChanged(MappedSongSearchQuery? value)
    {
        WeakReferenceMessenger.Default.Send(new MappedSongSearchQueryChangedMessage(value));
    }

    partial void OnSelectedLyricsSearchResultChanged(LyricsCacheItem? value)
    {
        MappedSongSearchQuery?.LyricsSearchProvider = value?.Provider;
        IsRedirectLyricsProviderSelected = value != null;
        if (value?.Raw != null)
        {
            LyricsDataArr = [.. value.LyricsDataArr ?? []];
            SelectedTrackIndex = 0;
            IsShowingActiveLyricsPreview = false;
        }
        else if (value != null)
        {
            LyricsDataArr = null;
            IsShowingActiveLyricsPreview = false;
        }
        else
        {
            RefreshActiveLyricsPreview();
        }
    }

    [RelayCommand]
    private void Search()
    {
        if (MappedSongSearchQuery == null)
        {
            return;
        }

        CancelActiveSearches();
        LyricsSearchResults.Clear();
        SelectedLyricsSearchResult = null;
        MappedSongSearchQuery.LyricsSearchProvider = null;

        var activeProviders = _lyricsSearchService.GetActiveProviders();
        _providerOrder.Clear();
        _providerOrder.AddRange(activeProviders);
        foreach (var provider in activeProviders)
        {
            LyricsSearchResults.Add(new LyricsCacheItem
            {
                Provider = provider,
                IsSearching = true
            });
        }

        var sessionId = _searchVersion;
        var songInfo = ((SongInfo)GsmtcService.CurrentSongInfo.Clone())
            .WithTitle(MappedSongSearchQuery.MappedTitle)
            .WithArtist(MappedSongSearchQuery.MappedArtist)
            .WithAlbum(MappedSongSearchQuery.MappedAlbum);
        var checkCache = !_settingsService.AppSettings.GeneralSettings.IgnoreCacheWhenSearching;

        foreach (var provider in activeProviders)
        {
            StartProviderSearch(sessionId, provider, songInfo, checkCache);
        }

        IsSearching = _providerSearchCts.Count > 0;
    }

    [RelayCommand]
    private void StopSearch()
    {
        CancelActiveSearches();
        foreach (var item in LyricsSearchResults)
        {
            if (!item.IsSearching)
            {
                continue;
            }

            item.IsSearching = false;
            item.IsSearchStopped = true;
        }
    }

    public void StopActiveSearch()
    {
        if (_providerSearchCts.Count == 0)
        {
            return;
        }

        StopSearch();
    }

    public void StopSearchForProvider(LyricsProvider provider)
    {
        var item = LyricsSearchResults.FirstOrDefault(x => x.Provider == provider);
        if (item == null || !item.IsSearching)
        {
            return;
        }

        if (_providerSearchCts.Remove(provider, out var cts))
        {
            cts.Cancel();
        }

        item.IsSearching = false;
        item.IsSearchStopped = true;
        IsSearching = _providerSearchCts.Count > 0;
    }

    public void RetrySearchForProvider(LyricsProvider provider)
    {
        if (MappedSongSearchQuery == null)
        {
            return;
        }

        var item = LyricsSearchResults.FirstOrDefault(x => x.Provider == provider);
        if (item == null || item.IsSearching)
        {
            return;
        }

        var songInfo = ((SongInfo)GsmtcService.CurrentSongInfo.Clone())
            .WithTitle(MappedSongSearchQuery.MappedTitle)
            .WithArtist(MappedSongSearchQuery.MappedArtist)
            .WithAlbum(MappedSongSearchQuery.MappedAlbum);
        var checkCache = !_settingsService.AppSettings.GeneralSettings.IgnoreCacheWhenSearching;

        item.IsSearching = true;
        item.IsSearchStopped = false;
        StartProviderSearch(_searchVersion, provider, songInfo, checkCache);
    }

    private void StartProviderSearch(int sessionId, LyricsProvider provider, SongInfo songInfo, bool checkCache)
    {
        var sessionCts = _sessionSearchCts ??= new CancellationTokenSource();
        var cts = CancellationTokenSource.CreateLinkedTokenSource(sessionCts.Token);
        if (_providerSearchCts.TryGetValue(provider, out var previous))
        {
            previous.Cancel();
        }

        _providerSearchCts[provider] = cts;
        IsSearching = true;

        _ = Task.Run(async () =>
        {
            LyricsCacheItem? result = null;
            List<LyricsData>? lyricsDataArr = null;
            var isCanceled = false;
            try
            {
                result = await _lyricsSearchService.SearchSingleAsync(
                    (SongInfo)songInfo.Clone(), provider, checkCache, cts.Token);

                if (result.IsFound)
                {
                    var parser = new LyricsContentParser();
                    await parser.ParseAsync(result, cts.Token);
                    lyricsDataArr = parser.LyricsDataArr;
                }
            }
            catch (OperationCanceledException)
            {
                isCanceled = true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Search: Provider {Provider} failed while searching for lyrics.", provider);
            }

            _appUIThreadProvider.Execute(() =>
            {
                if (sessionId != _searchVersion)
                {
                    return;
                }

                if (!_providerSearchCts.TryGetValue(provider, out var current) || !ReferenceEquals(current, cts))
                {
                    return;
                }

                _providerSearchCts.Remove(provider);

                var index = -1;
                for (var i = 0; i < LyricsSearchResults.Count; i++)
                {
                    if (LyricsSearchResults[i].Provider == provider)
                    {
                        index = i;
                        break;
                    }
                }

                if (index != -1)
                {
                    if (result != null && !isCanceled)
                    {
                        result.IsSearching = false;
                        result.IsSearchStopped = false;
                        result.LyricsDataArr = lyricsDataArr;
                        LyricsSearchResults[index] = result;
                    }
                    else if (!isCanceled)
                    {
                        var item = LyricsSearchResults[index];
                        item.IsSearching = false;
                        item.IsSearchStopped = false;
                    }
                }

                IsSearching = _providerSearchCts.Count > 0;
                SortLyricsSearchResults();
            });
        });
    }

    private void CancelActiveSearches()
    {
        _searchVersion++;
        _sessionSearchCts?.Cancel();
        _sessionSearchCts = null;
        foreach (var cts in _providerSearchCts.Values)
        {
            cts.Cancel();
        }

        _providerSearchCts.Clear();
        IsSearching = false;
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (MappedSongSearchQuery == null)
        {
            return;
        }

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
        if (MappedSongSearchQuery == null)
        {
            return;
        }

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

            _globalToastProvider.Show("SearchLinkCopied", null, MessageSeverity.Success);
        }
        catch (Exception ex)
        {
            _globalToastProvider.Show("CopyToClipboardFailed", ex.Message, MessageSeverity.Error);
        }
    }

    public void Receive(CurrentSongInfoChangedMessage message)
    {
        _ = InitMappedSongSearchQueryAsync();
        RefreshCurrentSongOffset();
    }

    public void Receive(CurrentSongInfoMetadataChangedMessage message)
    {
        _ = InitMappedSongSearchQueryAsync();
        RefreshCurrentSongOffset();
    }

    public void Receive(LyricsOffsetChangedMessage message)
    {
        _appUIThreadProvider.Execute(RefreshCurrentSongOffset);
    }

    public void Receive(MediaSourceLyricsSearchTypeChangedMessage message)
    {
        if (message.Provider.Provider != GsmtcService.CurrentMediaSourceProviderInfo?.Provider)
        {
            return;
        }

        _appUIThreadProvider.Execute(RefreshLyricsSourceMode);
    }

    partial void OnSortByMatchPercentageChanged(bool value) => SortLyricsSearchResults();

    private void SortLyricsSearchResults()
    {
        if (LyricsSearchResults.Count < 2)
        {
            return;
        }

        var ordered = SortByMatchPercentage
            ? LyricsSearchResultSorter.SortByMatch(LyricsSearchResults)
            : LyricsSearchResultSorter.SortByProviderOrder(LyricsSearchResults, _providerOrder);

        for (var targetIndex = 0; targetIndex < ordered.Count; targetIndex++)
        {
            var item = ordered[targetIndex];
            var currentIndex = LyricsSearchResults.IndexOf(item);
            if (currentIndex != targetIndex)
            {
                LyricsSearchResults.Move(currentIndex, targetIndex);
            }
        }
    }
}