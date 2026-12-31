using BetterLyrics.Core.Collections;
using BetterLyrics.Core.Constants;
using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Events;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Helpers.MediaFieldCorrection;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Interfaces.ViewModels;
using BetterLyrics.Core.Messages.SettingsNavigation;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Settings;
using BetterLyrics.Core.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Hqub.Lastfm.Entities;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BetterLyrics.Core.ViewModels;

/// <summary>
/// Transient ViewModel
/// </summary>
public partial class PlaybackSettingsControlViewModel : ObservableRecipient, ITransientViewModel,
    IRecipient<PlaybackLibSettingsNavigationRequestedMessage>
{
    private readonly IAppUIThreadProvider _appUiThreadProvider;
    private readonly IGlobalToastProvider _globalToastProvider;
    private readonly ILastFmService _lastFmService;
    private readonly IListenBrainzService _listenBrainzService;
    private readonly IPasswordVaultProvider _passwordVaultProvider;
    private readonly ITranslationService _translationService;
    private readonly IFilePickerProvider _filePickerProvider;
    private readonly IProgramProvider _programProvider;
    private readonly ILocalizationService _localizationService;
    private readonly ILogger<PlaybackSettingsControlViewModel> _logger;

    public IGsmtcService GsmtcService { get; }

    [ObservableProperty] public partial AppSettings AppSettings { get; set; }

    [ObservableProperty] public partial MediaSourceProviderInfo? SelectedMediaSourceProvider { get; set; }

    private readonly ObservableCollection<MediaSourceProviderInfo> _filteredMediaSourceProviders = [];
    private readonly Dictionary<string, string> _mediaSourceProviderDisplayNames = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsProviderSearchActive))]
    [NotifyPropertyChangedFor(nameof(CanReorderProviders))]
    [NotifyPropertyChangedFor(nameof(DisplayedMediaSourceProvidersInfo))]
    [NotifyPropertyChangedFor(nameof(HasVisibleProviders))]
    [NotifyPropertyChangedFor(nameof(HasNoMatchingProviders))]
    public partial string ProviderSearchQuery { get; set; } = string.Empty;

    public bool IsProviderSearchActive => !string.IsNullOrWhiteSpace(ProviderSearchQuery);

    public bool CanReorderProviders => !IsProviderSearchActive;

    public bool HasProviders => AppSettings.MediaSourceProvidersInfo.Count > 0;

    public bool HasVisibleProviders => IsProviderSearchActive
        ? _filteredMediaSourceProviders.Count > 0
        : AppSettings.MediaSourceProvidersInfo.Count > 0;

    public bool HasNoMatchingProviders => IsProviderSearchActive
        && AppSettings.MediaSourceProvidersInfo.Count > 0
        && _filteredMediaSourceProviders.Count == 0;

    public object DisplayedMediaSourceProvidersInfo =>
        IsProviderSearchActive ? _filteredMediaSourceProviders : AppSettings.MediaSourceProvidersInfo;

    public string ListenNewSessionLabel { get; }

    /// <summary>
    /// 「插入示例」列表，直接展示图案原文。
    /// </summary>
    public ObservableCollection<MediaFieldCorrectionSnippetItemViewModel> FieldCorrectionSnippets { get; } = [];

    /// <summary>
    /// 当前播放器的字段纠正规则列表（已翻译成自然语言）。
    /// </summary>
    public BulkObservableCollection<MediaFieldRuleItemViewModel> FieldCorrectionRules { get; } = [];

    [ObservableProperty] public partial bool HasFieldCorrectionRules { get; set; }

    [ObservableProperty] public partial string FieldCorrectionRuleCountText { get; set; } = string.Empty;

    [ObservableProperty] public partial bool CanResetFieldCorrectionRules { get; set; }

    [ObservableProperty] public partial string FieldCorrectionPreviewHeader { get; set; } = string.Empty;

    /// <summary>
    /// 只列出被规则改动过的字段；没有变化时显示提示语。
    /// </summary>
    [ObservableProperty] public partial string FieldCorrectionPreviewText { get; set; } = string.Empty;

    [ObservableProperty] public partial bool IsLastFmAlbumArtUnavailable { get; set; }

    private MediaSourceProviderInfo? _fieldCorrectionProvider;

    private readonly Debouncer _fieldCorrectionPreviewDebouncer = new();
    private long _fieldCorrectionPreviewVersion;
    private bool _isSyncingLastFmState;
    private MediaSourceProviderInfo? _summaryProvider;
    private MediaSourceProviderInfo? _configPathProvider;

    public ObservableCollection<PlaybackLibSettingsNavMenuItem> NavItems = [];

    [ObservableProperty] public partial PlaybackLibSettingsNavMenuItem? SelectedNavItem { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAuthorizeLastFm))]
    [NotifyPropertyChangedFor(nameof(CanReadLastFmUserInfo))]
    public partial bool IsLastFmAuthenticated { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAuthorizeLastFm))]
    public partial bool IsLastFmConfigured { get; set; }

    [ObservableProperty] public partial User? LastFmUser { get; set; }

    [ObservableProperty] public partial string LastFmApiKey { get; set; }

    [ObservableProperty] public partial string LastFmSharedSecret { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsUsingBuiltInLastFmCredentials))]
    [NotifyPropertyChangedFor(nameof(CanEditLastFmCredentials))]
    [NotifyPropertyChangedFor(nameof(CanReadLastFmUserInfo))]
    public partial LastFMCredentialMode LastFmCredentialMode { get; set; }

    public bool CanAuthorizeLastFm => IsLastFmConfigured && !IsLastFmAuthenticated;

    public bool IsUsingBuiltInLastFmCredentials => LastFmCredentialMode == LastFMCredentialMode.BuiltIn;

    public bool CanEditLastFmCredentials => !IsUsingBuiltInLastFmCredentials;

    public bool CanReadLastFmUserInfo => IsLastFmAuthenticated && LastFmCredentialMode == LastFMCredentialMode.Custom;

    [ObservableProperty] public partial bool IsListenBrainzAuthenticated { get; set; }

    [ObservableProperty] public partial string? ListenBrainzUsername { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSaveListenBrainzToken))]
    public partial string ListenBrainzToken { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSaveListenBrainzToken))]
    public partial bool IsListenBrainzSavingToken { get; set; }

    public bool CanSaveListenBrainzToken =>
        !string.IsNullOrWhiteSpace(ListenBrainzToken) && !IsListenBrainzSavingToken;

    private readonly IDiscordService _discordService;

    [ObservableProperty] public partial DiscordRPC.User? DiscordUser { get; set; }

    [ObservableProperty] public partial bool IsLibreTranslateServerTesting { get; set; } = false;

    [ObservableProperty] public partial bool IsLxMusicServerTesting { get; set; } = false;

    [ObservableProperty] public partial int SelectedTargetLanguageIndex { get; set; }

    [ObservableProperty] public partial string AppleMusicMediaUserToken { get; set; }

    [ObservableProperty] public partial string? DiscordUsername { get; set; }

    [ObservableProperty] public partial bool IsDiscordConnected { get; set; }

    [ObservableProperty] public partial bool IsConfigPanelOpen { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConfigMainPage))]
    [NotifyPropertyChangedFor(nameof(IsConfigSubPage))]
    [NotifyPropertyChangedFor(nameof(ConfigPageTitle))]
    public partial PlaybackSourceConfigPage ConfigPage { get; set; }

    public bool IsConfigMainPage => ConfigPage == PlaybackSourceConfigPage.Main;

    public bool IsConfigSubPage => ConfigPage != PlaybackSourceConfigPage.Main;

    public string ConfigPageTitle => ConfigPage switch
    {
        PlaybackSourceConfigPage.FieldCorrection => _localizationService.GetLocalizedString("MediaFieldCorrection/Text"),
        PlaybackSourceConfigPage.AlbumArtSearchProviders => _localizationService.GetLocalizedString("SettingsPageAlbumArtSearchProvidersConfig/Text"),
        PlaybackSourceConfigPage.LyricsSearchProviders => _localizationService.GetLocalizedString("SettingsPageLyricsSearchProvidersConfig/Text"),
        _ => string.Empty
    };

    public string AlbumArtProvidersSummary
    {
        get
        {
            var providers = SelectedMediaSourceProvider?.AlbumArtSearchProvidersInfo;
            return providers == null
                ? string.Empty
                : FormatProvidersSummary(providers.Count(x => x.IsEnabled), providers.Count);
        }
    }

    public string LyricsProvidersSummary
    {
        get
        {
            var providers = SelectedMediaSourceProvider?.LyricsSearchProvidersInfo;
            return providers == null
                ? string.Empty
                : FormatProvidersSummary(providers.Count(x => x.IsEnabled), providers.Count);
        }
    }

    public ObservableCollection<PlaybackSourceConfigPathItem> ConfigPathItems { get; } = [];

    public PlaybackSettingsControlViewModel(
    ISettingsService settingsService, IGsmtcService gsmtcService, ITranslationService libreTranslationService,
    ILastFmService lastFmService, IListenBrainzService listenBrainzService,
    IAppUIThreadProvider appUiThreadProvider, IPasswordVaultProvider passwordVaultProvider,
    IGlobalToastProvider globalToastProvider, IFilePickerProvider filePickerProvider, IProgramProvider programProvider,
    IDiscordService discordService, ILocalizationService localizationService,
    ILogger<PlaybackSettingsControlViewModel> logger)
    {
        GsmtcService = gsmtcService;

        _logger = logger;
        _translationService = libreTranslationService;
        _appUiThreadProvider = appUiThreadProvider;
        _localizationService = localizationService;
        _passwordVaultProvider = passwordVaultProvider;
        _globalToastProvider = globalToastProvider;
        _filePickerProvider = filePickerProvider;
        _programProvider = programProvider;

        _lastFmService = lastFmService;
        _listenBrainzService = listenBrainzService;

        _discordService = discordService;
        DiscordUser = _discordService.CurrentUser;
        DiscordUsername = DiscordUser != null ? $"{DiscordUser.Username}" : null;
        IsDiscordConnected = DiscordUser != null;

        AppSettings = settingsService.AppSettings;

        AppleMusicMediaUserToken =
            _passwordVaultProvider.Get(App.AppName, AppleMusic.MediaUserTokenKey) ??
            "";

        SelectedTargetLanguageIndex = LanguageHelper.SupportedTranslationTargetLanguages.ToList().FindIndex(x =>
            x.LanguageCode == AppSettings.TranslationSettings.SelectedTargetLanguageCode);

        SyncLastFmState();

        IsListenBrainzAuthenticated = _listenBrainzService.IsAuthenticated;
        ListenBrainzUsername = _listenBrainzService.Username;
        ListenBrainzToken = _listenBrainzService.UserToken ?? string.Empty;

        SelectedMediaSourceProvider = AppSettings.MediaSourceProvidersInfo.FirstOrDefault();

        ListenNewSessionLabel = _localizationService.GetLocalizedString("SettingsPageListenNewSession/Header");

        NavItems.Add(new PlaybackLibSettingsNavMenuItem
        {
            Label = _localizationService.GetLocalizedString("SettingsPageConfigPlaybackSource/Text"),
            Section = PlaybackLibSettingsSection.General
        });
        NavItems.Add(new PlaybackLibSettingsNavMenuItem
        {
            Label = _localizationService.GetLocalizedString("SettingsPageLyricsProcessing/Text"),
            Section = PlaybackLibSettingsSection.LyricsProcessing
        });
        NavItems.Add(new PlaybackLibSettingsNavMenuItem
        {
            Label = _localizationService.GetLocalizedString("SettingsPageIntegration/Text"),
            Section = PlaybackLibSettingsSection.Integration
        });
        SelectedNavItem = NavItems[0];

        foreach (var snippet in MediaFieldCorrectionPresets.Snippets)
        {
            FieldCorrectionSnippets.Add(new MediaFieldCorrectionSnippetItemViewModel(
                snippet, _localizationService.GetLocalizedString(snippet.DescriptionKey)));
        }

        FieldCorrectionRules.CollectionChanged += FieldCorrectionRules_CollectionChanged;
        UpdateFieldCorrectionRuleCount();
    }

    protected override void OnActivated()
    {
        base.OnActivated();

        _lastFmService.UserChanged += LastFMService_UserChanged;
        _lastFmService.IsAuthenticatedChanged += LastFMService_IsAuthenticatedChanged;
        _listenBrainzService.AuthenticationChanged += ListenBrainzService_AuthenticationChanged;
        _discordService.UserChanged += DiscordService_UserChanged;
        AppSettings.MediaSourceProvidersInfo.CollectionChanged += MediaSourceProvidersInfo_CollectionChanged;
        GsmtcService.PropertyChanged += GsmtcService_PropertyChanged;

        // 重新激活时恢复规则监听，保证面板重新打开后规则编辑仍然实时生效
        AttachFieldCorrectionRules(SelectedMediaSourceProvider);
        AttachProviderSummaryNotifications(SelectedMediaSourceProvider);

        // 重新激活时同步一次外部状态，避免控件隐藏期间状态变旧
        SyncLastFmState();
        SyncListenBrainzState();
        DiscordUser = _discordService.CurrentUser;
        DiscordUsername = DiscordUser != null ? $"{DiscordUser.Username}" : null;
        IsDiscordConnected = DiscordUser != null;

        // 预热显示名缓存，输入搜索词时可以直接按名称过滤
        _ = LoadMediaSourceProviderDisplayNamesAsync(ProviderSearchQuery.Trim());
    }

    protected override void OnDeactivated()
    {
        _lastFmService.UserChanged -= LastFMService_UserChanged;
        _lastFmService.IsAuthenticatedChanged -= LastFMService_IsAuthenticatedChanged;
        _listenBrainzService.AuthenticationChanged -= ListenBrainzService_AuthenticationChanged;
        _discordService.UserChanged -= DiscordService_UserChanged;
        AppSettings.MediaSourceProvidersInfo.CollectionChanged -= MediaSourceProvidersInfo_CollectionChanged;
        GsmtcService.PropertyChanged -= GsmtcService_PropertyChanged;

        DetachFieldCorrectionRules();
        DetachProviderSummaryNotifications();

        base.OnDeactivated();
    }

    partial void OnSelectedTargetLanguageIndexChanged(int value)
    {
        AppSettings.TranslationSettings.SelectedTargetLanguageCode =
            LanguageHelper.SupportedTranslationTargetLanguages[value].LanguageCode;
    }

    partial void OnSelectedNavItemChanged(PlaybackLibSettingsNavMenuItem? value)
    {
        NotifySettingsPathChanged();
    }

    partial void OnConfigPageChanged(PlaybackSourceConfigPage value)
    {
        UpdateConfigPathItems();
        NotifySettingsPathChanged();
    }

    partial void OnSelectedMediaSourceProviderChanged(MediaSourceProviderInfo? value)
    {
        NotifySettingsPathChanged();

        AttachFieldCorrectionRules(value);
        AttachProviderSummaryNotifications(value);
        UpdateLastFmAlbumArtAvailability();
    }

    private void NotifySettingsPathChanged()
    {
        WeakReferenceMessenger.Default.Send(new SettingsSectionChangedMessage(
            this, SettingsSection.PlaybackLib, SelectedNavItem?.Section, SelectedMediaSourceProvider?.Provider,
            ConfigPage == PlaybackSourceConfigPage.Main ? null : ConfigPage));
    }

    private void AttachProviderSummaryNotifications(MediaSourceProviderInfo? provider)
    {
        DetachProviderSummaryNotifications();

        _summaryProvider = provider;

        if (provider != null)
        {
            provider.PropertyChanged += ProviderSummaryPropertyChanged;
            provider.AlbumArtSearchProvidersInfo.ItemPropertyChanged += ProviderSummaryProviders_Changed;
            provider.AlbumArtSearchProvidersInfo.CollectionChanged += ProviderSummaryCollection_Changed;
            provider.LyricsSearchProvidersInfo.ItemPropertyChanged += ProviderSummaryProviders_Changed;
            provider.LyricsSearchProvidersInfo.CollectionChanged += ProviderSummaryCollection_Changed;
        }

        NotifyProviderSummariesChanged();
        UpdateConfigPathItems();
    }

    private void DetachProviderSummaryNotifications()
    {
        if (_summaryProvider == null)
        {
            return;
        }

        _summaryProvider.PropertyChanged -= ProviderSummaryPropertyChanged;
        _summaryProvider.AlbumArtSearchProvidersInfo.ItemPropertyChanged -= ProviderSummaryProviders_Changed;
        _summaryProvider.AlbumArtSearchProvidersInfo.CollectionChanged -= ProviderSummaryCollection_Changed;
        _summaryProvider.LyricsSearchProvidersInfo.ItemPropertyChanged -= ProviderSummaryProviders_Changed;
        _summaryProvider.LyricsSearchProvidersInfo.CollectionChanged -= ProviderSummaryCollection_Changed;
        _summaryProvider = null;
    }

    private void ProviderSummaryProviders_Changed(object? sender, ItemPropertyChangedEventArgs e)
    {
        NotifyProviderSummariesChanged();
    }

    private void ProviderSummaryCollection_Changed(object? sender, NotifyCollectionChangedEventArgs e)
    {
        NotifyProviderSummariesChanged();
    }

    private void ProviderSummaryPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MediaSourceProviderInfo.IsFocused))
        {
            UpdateConfigPathPlaybackState();
        }
    }

    private void NotifyProviderSummariesChanged()
    {
        OnPropertyChanged(nameof(AlbumArtProvidersSummary));
        OnPropertyChanged(nameof(LyricsProvidersSummary));
    }

    private void UpdateConfigPathItems()
    {
        var provider = SelectedMediaSourceProvider;

        if (!ReferenceEquals(_configPathProvider, provider))
        {
            _configPathProvider = provider;
            ConfigPathItems.Clear();

            if (provider != null)
            {
                ConfigPathItems.Add(new PlaybackSourceConfigPathItem
                {
                    Aumid = provider.Provider,
                    IsFocused = provider.IsFocused,
                    IsPlaying = GsmtcService.CurrentIsPlaying
                });
            }
        }
        else if (provider != null && ConfigPathItems.Count > 0)
        {
            ConfigPathItems[0].IsFocused = provider.IsFocused;
            ConfigPathItems[0].IsPlaying = GsmtcService.CurrentIsPlaying;
        }

        if (provider == null)
        {
            return;
        }

        if (ConfigPage == PlaybackSourceConfigPage.Main)
        {
            if (ConfigPathItems.Count > 1)
            {
                ConfigPathItems.RemoveAt(1);
            }
        }
        else
        {
            if (ConfigPathItems.Count > 1)
            {
                ConfigPathItems.RemoveAt(1);
            }

            ConfigPathItems.Add(new PlaybackSourceConfigPathItem { Label = ConfigPageTitle });
        }
    }

    private void UpdateConfigPathPlaybackState()
    {
        if (ConfigPathItems.Count == 0 || !ConfigPathItems[0].IsProvider)
        {
            return;
        }

        ConfigPathItems[0].IsFocused = SelectedMediaSourceProvider?.IsFocused ?? false;
        ConfigPathItems[0].IsPlaying = GsmtcService.CurrentIsPlaying;
    }

    private string FormatProvidersSummary(int enabledCount, int totalCount)
    {
        var template = _localizationService.GetLocalizedString("PlaybackSourceConfigProvidersSummary");
        return string.IsNullOrEmpty(template)
            ? $"{enabledCount}/{totalCount}"
            : string.Format(template, enabledCount, totalCount);
    }

    private void GsmtcService_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IGsmtcService.CurrentRawSongInfo))
        {
            RefreshFieldCorrectionPreview();
        }
        else if (e.PropertyName == nameof(IGsmtcService.CurrentIsPlaying))
        {
            UpdateConfigPathPlaybackState();
        }
    }

    private void DetachFieldCorrectionRules()
    {
        if (_fieldCorrectionProvider == null)
        {
            return;
        }

        _fieldCorrectionProvider.FieldMappingRules.CollectionChanged -= FieldMappingRules_CollectionChanged;
        _fieldCorrectionProvider.FieldMappingRules.ItemPropertyChanged -= FieldMappingRules_ItemPropertyChanged;
        _fieldCorrectionProvider = null;
    }

    private void AttachFieldCorrectionRules(MediaSourceProviderInfo? provider)
    {
        DetachFieldCorrectionRules();

        _fieldCorrectionProvider = provider;

        if (provider != null)
        {
            provider.FieldMappingRules.CollectionChanged += FieldMappingRules_CollectionChanged;
            provider.FieldMappingRules.ItemPropertyChanged += FieldMappingRules_ItemPropertyChanged;
        }

        CanResetFieldCorrectionRules = PlayerIdHelper.IsAppleMusic(provider?.Provider);
        RefreshFieldCorrectionRules();
    }

    private void FieldMappingRules_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add
                when e.NewStartingIndex >= 0 && e.NewItems is { Count: 1 } && e.NewItems[0] is MediaFieldMappingRule added:
                FieldCorrectionRules.Insert(e.NewStartingIndex,
                    new MediaFieldRuleItemViewModel(added, _localizationService));
                break;

            case NotifyCollectionChangedAction.Remove
                when e.OldStartingIndex >= 0 && e.OldStartingIndex < FieldCorrectionRules.Count:
                FieldCorrectionRules[e.OldStartingIndex].Detach();
                FieldCorrectionRules.RemoveAt(e.OldStartingIndex);
                break;

            case NotifyCollectionChangedAction.Move
                when e.OldStartingIndex >= 0 && e.NewStartingIndex >= 0:
                FieldCorrectionRules.Move(e.OldStartingIndex, e.NewStartingIndex);
                break;

            default:
                // Reset（导入、清空、恢复默认）等操作直接整体重建
                RefreshFieldCorrectionRules();
                return;
        }

        RefreshFieldCorrectionPreview();
    }

    private void FieldMappingRules_ItemPropertyChanged(object? sender, ItemPropertyChangedEventArgs e)
    {
        RefreshFieldCorrectionPreview();
    }

    /// <summary>
    /// 用当前播放器上报的原始字段演示规则效果；没有正在播放的歌曲时使用示例数据。
    /// 规则可能有成千上万条，试算放到后台线程并做防抖，避免切歌时卡住界面。
    /// </summary>
    public void RefreshFieldCorrectionPreview()
    {
        var raw = GsmtcService.CurrentRawSongInfo;

        var title = raw?.Title;
        var artist = raw?.Artist;
        var album = raw?.Album;

        FieldCorrectionPreviewHeader = raw == null
            ? GetFallbackString("MediaFieldPreviewHeaderSample", "Sample result (nothing is playing)")
            : GetFallbackString("MediaFieldPreviewHeaderCurrent", "Result for the current song");

        if (raw == null)
        {
            title = GetFallbackString("MediaFieldPreviewSampleTitle", "Sample Song (Live)");
            artist = GetFallbackString("MediaFieldPreviewSampleArtist", "Sample Artist — Sample Album - Single");
            album = GetFallbackString("MediaFieldPreviewSampleAlbum", "Sample Album - EP");
        }

        // 快照在界面线程取，后台线程只读快照
        List<MediaFieldMappingRule>? rules = null;
        try
        {
            rules = _fieldCorrectionProvider?.FieldMappingRules.ToList();
        }
        catch (InvalidOperationException)
        {
        }

        var version = Interlocked.Increment(ref _fieldCorrectionPreviewVersion);

        _ = _fieldCorrectionPreviewDebouncer.RunAsync(() =>
        {
            var corrected = MediaFieldCorrectionEngine.Apply(rules, title, artist, album);

            _appUiThreadProvider.Execute(() =>
            {
                if (Interlocked.Read(ref _fieldCorrectionPreviewVersion) != version)
                {
                    return;
                }

                var rows = new List<string>();
                AppendPreviewRow(rows, MediaField.Title, title, corrected.Title);
                AppendPreviewRow(rows, MediaField.Artist, artist, corrected.Artist);
                AppendPreviewRow(rows, MediaField.Album, album, corrected.Album);

                FieldCorrectionPreviewText = rows.Count > 0
                    ? string.Join(Environment.NewLine, rows)
                    : GetFallbackString("MediaFieldPreviewNoChange", "No field changed");
            });
        }, 150);
    }

    private void AppendPreviewRow(List<string> rows, MediaField field, string? raw, string? corrected)
    {
        if (string.Equals(raw ?? string.Empty, corrected ?? string.Empty, StringComparison.Ordinal))
        {
            return;
        }

        var label = MediaFieldRuleDescriber.GetFieldName(field, _localizationService);
        var arrow = GetFallbackString("MediaFieldCorrectionPreviewArrow", "→");
        rows.Add($"{label}: {raw} {arrow} {corrected}");
    }

    private string GetFallbackString(string key, string fallback)
    {
        var value = _localizationService.GetLocalizedString(key);
        return string.IsNullOrEmpty(value) ? fallback : value;
    }

    public void RefreshFieldCorrectionRules()
    {
        var providerRules = _fieldCorrectionProvider?.FieldMappingRules;

        // 拖拽排序等场景下镜像列表已经与配置一致，不必重建（避免长列表回到顶部）
        if (providerRules != null &&
            providerRules.Count == FieldCorrectionRules.Count &&
            providerRules.SequenceEqual(FieldCorrectionRules.Select(x => x.Rule)))
        {
            RefreshFieldCorrectionPreview();
            return;
        }

        foreach (var item in FieldCorrectionRules)
        {
            item.Detach();
        }

        var items = new List<MediaFieldRuleItemViewModel>();

        if (providerRules != null)
        {
            foreach (var rule in providerRules)
            {
                items.Add(new MediaFieldRuleItemViewModel(rule, _localizationService));
            }
        }

        // 一次 Reset，避免大批量规则时每个元素都通知界面
        FieldCorrectionRules.ReplaceAll(items);

        RefreshFieldCorrectionPreview();
    }

    private void FieldCorrectionRules_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        UpdateFieldCorrectionRuleCount();
    }

    private void UpdateFieldCorrectionRuleCount()
    {
        HasFieldCorrectionRules = FieldCorrectionRules.Count > 0;

        var template = _localizationService.GetLocalizedString("MediaFieldCorrectionRuleCount");
        FieldCorrectionRuleCountText = string.IsNullOrEmpty(template)
            ? FieldCorrectionRules.Count.ToString()
            : string.Format(template, FieldCorrectionRules.Count);
    }

    public MediaFieldMappingRule CreateFieldCorrectionRule()
    {
        return new MediaFieldMappingRule
        {
            Kind = MediaFieldRuleKind.Template,
            Source = MediaField.Title,
            Pattern = string.Empty
        };
    }

    /// <summary>
    /// 规则编辑器需要示例数据做实时试算：优先用当前歌曲，没有则用示例值。
    /// </summary>
    public MediaFieldRuleEditorViewModel CreateFieldCorrectionRuleEditor(MediaFieldMappingRule rule)
    {
        var raw = GsmtcService.CurrentRawSongInfo;

        var sample = raw == null
            ? new MediaFieldCorrectionResult(
                GetFallbackString("MediaFieldPreviewSampleTitle", "Sample Song (Live)"),
                GetFallbackString("MediaFieldPreviewSampleArtist", "Sample Artist — Sample Album - Single"),
                GetFallbackString("MediaFieldPreviewSampleAlbum", "Sample Album - EP"))
            : new MediaFieldCorrectionResult(raw.Title, raw.Artist, raw.Album);

        return new MediaFieldRuleEditorViewModel(rule, _localizationService, sample);
    }

    public void AddFieldCorrectionSnippet(MediaFieldCorrectionSnippetItemViewModel? snippet)
    {
        if (_fieldCorrectionProvider == null || snippet == null)
        {
            return;
        }

        _fieldCorrectionProvider.FieldMappingRules.Add(snippet.CreateRule());
    }

    public void AddFieldCorrectionRule(MediaFieldMappingRule rule)
    {
        _fieldCorrectionProvider?.FieldMappingRules.Add(rule);
    }

    public void RemoveFieldCorrectionRule(MediaFieldRuleItemViewModel? item)
    {
        if (item == null)
        {
            return;
        }

        _fieldCorrectionProvider?.FieldMappingRules.Remove(item.Rule);
    }

    public void ClearFieldCorrectionRules()
    {
        _fieldCorrectionProvider?.FieldMappingRules.ReplaceAll([]);
    }

    /// <summary>
    /// 恢复该播放器的内置默认规则（目前只有 Apple Music 有默认规则）。
    /// </summary>
    public void ResetFieldCorrectionRules()
    {
        var provider = _fieldCorrectionProvider;
        if (provider == null)
        {
            return;
        }

        if (PlayerIdHelper.IsAppleMusic(provider.Provider))
        {
            provider.FieldMappingRules.ReplaceAll(MediaFieldCorrectionPresets.CreateAppleMusicRules());
        }
        else
        {
            provider.FieldMappingRules.ReplaceAll([]);
        }
    }

    /// <summary>
    /// 列表拖拽排序完成后，把界面顺序写回配置（规则按顺序执行，顺序有意义）。
    /// </summary>
    public void PersistFieldCorrectionRuleOrder()
    {
        var provider = _fieldCorrectionProvider;
        if (provider == null)
        {
            return;
        }

        var ordered = FieldCorrectionRules.Select(x => x.Rule).ToList();
        if (ordered.Count != provider.FieldMappingRules.Count)
        {
            return;
        }

        if (ordered.SequenceEqual(provider.FieldMappingRules))
        {
            return;
        }

        provider.FieldMappingRules.ReplaceAll(ordered);
    }

    private void MediaSourceProvidersInfo_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        SelectedMediaSourceProvider = AppSettings.MediaSourceProvidersInfo.FirstOrDefault();
        ApplyLastFmReadAvailability();

        OnPropertyChanged(nameof(HasProviders));

        if (IsProviderSearchActive)
        {
            RefreshFilteredMediaSourceProviders();
        }
        else
        {
            NotifyProviderSearchResultsChanged();
        }
    }

    partial void OnProviderSearchQueryChanged(string value)
    {
        RefreshFilteredMediaSourceProviders();
    }

    private void RefreshFilteredMediaSourceProviders()
    {
        _filteredMediaSourceProviders.Clear();

        var query = ProviderSearchQuery.Trim();
        if (query.Length == 0)
        {
            NotifyProviderSearchResultsChanged();
            return;
        }

        var hasUnknownDisplayName = false;

        foreach (var provider in AppSettings.MediaSourceProvidersInfo)
        {
            if (MatchesProviderSearch(provider, query))
            {
                _filteredMediaSourceProviders.Add(provider);
            }
            else if (!_mediaSourceProviderDisplayNames.ContainsKey(provider.Provider))
            {
                hasUnknownDisplayName = true;
            }
        }

        NotifyProviderSearchResultsChanged();

        if (hasUnknownDisplayName)
        {
            _ = LoadMediaSourceProviderDisplayNamesAsync(query);
        }
    }

    private bool MatchesProviderSearch(MediaSourceProviderInfo provider, string query)
    {
        if (provider.Provider.Contains(query, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return _mediaSourceProviderDisplayNames.TryGetValue(provider.Provider, out var displayName)
               && displayName.Contains(query, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 列表里展示的是应用显示名，按名称搜索前需要先通过 AUMID 解析出显示名。
    /// </summary>
    private async Task LoadMediaSourceProviderDisplayNamesAsync(string query)
    {
        foreach (var provider in AppSettings.MediaSourceProvidersInfo.ToList())
        {
            if (_mediaSourceProviderDisplayNames.ContainsKey(provider.Provider))
            {
                continue;
            }

            string? displayName = null;
            try
            {
                displayName = await _programProvider.GetDisplayNameByAumidAsync(provider.Provider);
            }
            catch
            {
            }

            _mediaSourceProviderDisplayNames[provider.Provider] = string.IsNullOrWhiteSpace(displayName)
                ? provider.Provider
                : displayName;
        }

        if (ProviderSearchQuery.Trim() == query)
        {
            RefreshFilteredMediaSourceProviders();
        }
    }

    private void NotifyProviderSearchResultsChanged()
    {
        OnPropertyChanged(nameof(HasVisibleProviders));
        OnPropertyChanged(nameof(HasNoMatchingProviders));
        OnPropertyChanged(nameof(DisplayedMediaSourceProvidersInfo));
    }

    private void LastFMService_IsAuthenticatedChanged(object? sender, LastFMIsAuthenticatedChangedEventArgs e)
    {
        IsLastFmAuthenticated = e.IsAuthenticated;
    }

    private void LastFMService_UserChanged(object? sender, LastFMUserChangedEventArgs e)
    {
        LastFmUser = e.User;
    }

    private void ListenBrainzService_AuthenticationChanged(object? sender,
        ListenBrainzAuthenticationChangedEventArgs e)
    {
        _appUiThreadProvider.Execute(() =>
        {
            IsListenBrainzAuthenticated = e.IsAuthenticated;
            ListenBrainzUsername = e.UserName;

            // The token was cleared (sign-out / server rejection), so the input must be emptied as well.
            if (!e.IsAuthenticated)
            {
                ListenBrainzToken = string.Empty;
            }
        });
    }

    private void SyncListenBrainzState()
    {
        IsListenBrainzAuthenticated = _listenBrainzService.IsAuthenticated;
        ListenBrainzUsername = _listenBrainzService.Username;
    }

    private void DiscordService_UserChanged(object? sender, DiscordRPC.User? e)
    {
        _appUiThreadProvider.Execute(() =>
        {
            DiscordUser = e;
            DiscordUsername = e != null ? $"{e.Username}" : null;
            IsDiscordConnected = e != null;
        });
    }

    [RelayCommand]
    private async Task StopTrackAsync()
    {
        // 该方法应仅在针对内置播放器的 InfoBar 打开时调用
        await GsmtcService.StopAsync();
    }

    [RelayCommand]
    private async Task ImportMemoryReaderConfigAsync()
    {
        string[] fileTypeFilter = [".json"];
        var (_, filePath) = await _filePickerProvider.PickSingleFileAsync(fileTypeFilter, WindowType.SettingsWindow);
        if (filePath != null)
        {
            var json = await File.ReadAllTextAsync(filePath);
            SelectedMediaSourceProvider?.MemoryReaderConfig = JsonSerializer.Deserialize(json,
                SourceGenerationContext.Default.MemoryReaderConfig);
            _globalToastProvider.Show("ToastMemoryReaderConfigImported", null, MessageSeverity.Success);
        }
    }

    private static readonly JsonSerializerOptions _fieldRulePackageJsonOptions = new()
    {
        WriteIndented = true,
        // 让导出的规则文件保持可读（中文、破折号等不会被转义）
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() }
    };

    [RelayCommand]
    private async Task ExportFieldCorrectionRulesAsync()
    {
        var provider = _fieldCorrectionProvider;
        if (provider == null || provider.FieldMappingRules.Count == 0)
        {
            return;
        }

        // 把播放器 ID 一起写进文件名，导出多个播放器的规则时才能区分
        var suggestedFileName =
            $"BetterLyrics_FieldRules_{FileHelper.SanitizeFileName(provider.Provider)}.json";

        var (_, filePath) = await _filePickerProvider.PickSaveFileAsync(
            new Dictionary<string, IList<string>> { { "JSON", new List<string> { ".json" } } },
            suggestedFileName,
            WindowType.SettingsWindow);

        if (string.IsNullOrEmpty(filePath))
        {
            return;
        }

        try
        {
            var package = new MediaFieldRulePackage
            {
                PlayerId = provider.Provider,
                Rules = [.. provider.FieldMappingRules]
            };

            await File.WriteAllTextAsync(filePath, JsonSerializer.Serialize(package, _fieldRulePackageJsonOptions));
            _globalToastProvider.Show("ToastSongInfoRulesExported", null, MessageSeverity.Success);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to export field correction rules.");
            _globalToastProvider.Show("ExportFieldRulesFailed", ex.Message, MessageSeverity.Error);
        }
    }

    [RelayCommand]
    private async Task ImportFieldCorrectionRulesAsync()
    {
        var provider = _fieldCorrectionProvider;
        if (provider == null)
        {
            return;
        }

        string[] fileTypeFilter = [".json"];
        var (_, filePath) = await _filePickerProvider.PickSingleFileAsync(fileTypeFilter, WindowType.SettingsWindow);
        if (string.IsNullOrEmpty(filePath))
        {
            return;
        }

        try
        {
            var json = await File.ReadAllTextAsync(filePath);

            // 反序列化和克隆都放到后台，几千条规则也不会卡住界面
            var imported = await Task.Run(() =>
            {
                var package = JsonSerializer.Deserialize<MediaFieldRulePackage>(json, _fieldRulePackageJsonOptions);
                if (package?.Rules is not { Count: > 0 })
                {
                    return null;
                }

                return package.Rules.Select(rule => rule.Clone()).ToList();
            });

            if (imported == null)
            {
                _globalToastProvider.Show("MediaFieldCorrectionImportInvalid", null, MessageSeverity.Error);
                return;
            }

            // 一次 Reset 替换全部规则，避免逐条通知触发全量重建
            provider.FieldMappingRules.ReplaceAll(imported);

            // 后台预热图案缓存，避免第一次切歌时才集中解析大量正则
            _ = Task.Run(() => MediaFieldCorrectionEngine.WarmUp(imported));

            _globalToastProvider.Show("ToastSongInfoRulesImported", null, MessageSeverity.Success);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to import field correction rules.");
            _globalToastProvider.Show("ImportFieldRulesFailed", ex.Message, MessageSeverity.Error);
        }
    }

    [RelayCommand]
    private void LibreTranslateServerTest()
    {
        IsLibreTranslateServerTesting = true;
        _ = Task.Run(async () =>
        {
            try
            {
                await _translationService.TranslateTextAsync(
                    "Hello, world!", AppSettings.TranslationSettings.SelectedTargetLanguageCode,
                    CancellationToken.None);
                _appUiThreadProvider.Execute(() =>
                {
                    _globalToastProvider.Show("LibreTranslateTestSuccess", null,
                        MessageSeverity.Success);
                });
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "LibreTranslate server connectivity test failed.");
                _appUiThreadProvider.Execute(() =>
                {
                    _globalToastProvider.Show("LibreTranslateTestFailed", null, MessageSeverity.Error);
                });
            }

            _appUiThreadProvider.Execute(() =>
            {
                IsLibreTranslateServerTesting = false;
            });
        });
    }

    [RelayCommand]
    private async Task LastFmAuthAsync()
    {
        await _lastFmService.AuthAsync();
    }

    [RelayCommand]
    private async Task LastFmUnAuthAsync()
    {
        await _lastFmService.UnAuthAsync();
    }

    [RelayCommand]
    private async Task LastFmRefreshAsync()
    {
        await _lastFmService.RefreshAsync();
    }

    [RelayCommand]
    private async Task SaveLastFmCredentialsAsync()
    {
        await _lastFmService.ConfigureAsync(LastFmApiKey, LastFmSharedSecret);

        // Reflect the normalized values (trimmed / cleared) and the mode switch back to the UI.
        SyncLastFmState();

        _globalToastProvider.Show("ToastLastFmCredentialsSaved", null, MessageSeverity.Success);
    }

    private void SyncLastFmState()
    {
        _isSyncingLastFmState = true;
        try
        {
            LastFmCredentialMode = _lastFmService.CredentialMode;
            IsLastFmAuthenticated = _lastFmService.IsAuthenticated;
            IsLastFmConfigured = _lastFmService.IsConfigured;
            LastFmUser = _lastFmService.User;
            LastFmApiKey = LastFmCredentialMode == LastFMCredentialMode.Custom
                ? _lastFmService.ApiKey ?? string.Empty
                : string.Empty;
            LastFmSharedSecret = LastFmCredentialMode == LastFMCredentialMode.Custom
                ? _lastFmService.SharedSecret ?? string.Empty
                : string.Empty;
        }
        finally
        {
            _isSyncingLastFmState = false;
        }

        ApplyLastFmReadAvailability();
    }

    private void ApplyLastFmReadAvailability()
    {
        var lastFmReadsAvailable = LastFmCredentialMode == LastFMCredentialMode.Custom;
        foreach (var source in AppSettings.MediaSourceProvidersInfo)
        {
            foreach (var provider in source.AlbumArtSearchProvidersInfo)
            {
                provider.IsReadAvailable = lastFmReadsAvailable || provider.Provider != AlbumArtProvider.LastFm;
            }
        }

        UpdateLastFmAlbumArtAvailability();
    }

    private void UpdateLastFmAlbumArtAvailability()
    {
        IsLastFmAlbumArtUnavailable = SelectedMediaSourceProvider?.AlbumArtSearchProvidersInfo
            .FirstOrDefault(x => x.Provider == AlbumArtProvider.LastFm) is { IsReadAvailable: false };
    }

    partial void OnLastFmCredentialModeChanged(LastFMCredentialMode value)
    {
        if (_isSyncingLastFmState) return;
        _ = SetLastFmCredentialModeAsync(value);
    }

    private async Task SetLastFmCredentialModeAsync(LastFMCredentialMode mode)
    {
        await _lastFmService.SetCredentialModeAsync(mode);
        SyncLastFmState();
    }

    [RelayCommand]
    private async Task SaveListenBrainzTokenAsync()
    {
        if (string.IsNullOrWhiteSpace(ListenBrainzToken))
        {
            return;
        }

        IsListenBrainzSavingToken = true;
        try
        {
            if (await _listenBrainzService.SaveTokenAsync(ListenBrainzToken))
            {
                // Keep the stored token in the field so it is visible (masked) while connected.
                ListenBrainzToken = _listenBrainzService.UserToken ?? string.Empty;
                _globalToastProvider.Show("ToastListenBrainzConnected", null, MessageSeverity.Success);
            }
        }
        finally
        {
            IsListenBrainzSavingToken = false;
            SyncListenBrainzState();
        }
    }

    [RelayCommand]
    private async Task ClearListenBrainzTokenAsync()
    {
        await _listenBrainzService.ClearTokenAsync();
        ListenBrainzToken = string.Empty;
        SyncListenBrainzState();
        _globalToastProvider.Show("ToastListenBrainzDisconnected", null, MessageSeverity.Success);
    }

    [RelayCommand]
    private void LxMusicServerTest()
    {
        IsLxMusicServerTesting = true;
        _ = Task.Run(async () =>
        {
            var testResult =
                await NetHelper.CheckConnectivityAsync($"{AppSettings.GeneralSettings.LXMusicServer}/status");
            _appUiThreadProvider.Execute(() =>
            {
                if (testResult)
                {
                    _globalToastProvider.Show("LxMusicServerTestSuccess", null, MessageSeverity.Success);
                }
                else
                {
                    _globalToastProvider.Show("LxMusicServerTestFailed", null, MessageSeverity.Error);
                }

                IsLxMusicServerTesting = false;
            });
        });
    }

    [RelayCommand]
    private void SaveAmllTtmlDbBaseUrl()
    {
        _globalToastProvider.Show("ToastAmllTtmlDbBaseUrlSaved", null, MessageSeverity.Success);
        GsmtcService.UpdateLyrics();
    }

    [RelayCommand]
    private void SaveAppleMusicMediaUserToken()
    {
        _passwordVaultProvider.Delete(App.AppName, AppleMusic.MediaUserTokenKey);
        _passwordVaultProvider.Save(App.AppName, AppleMusic.MediaUserTokenKey,
            AppleMusicMediaUserToken);
        GsmtcService.UpdateLyrics();
        _globalToastProvider.Show("ToastAppleMusicTokenSaved", null, MessageSeverity.Success);
    }

    [RelayCommand]
    private void SyncAlbumArtSearchProvidersToAll()
    {
        var source = SelectedMediaSourceProvider;
        if (source == null)
        {
            return;
        }

        var sourceOrder = source.AlbumArtSearchProvidersInfo
            .Select(x => (x.Provider, x.IsEnabled))
            .ToList();
        var sourceState = sourceOrder.ToDictionary(x => x.Provider, x => x.IsEnabled);

        foreach (var target in AppSettings.MediaSourceProvidersInfo)
        {
            if (ReferenceEquals(target, source))
            {
                continue;
            }

            var targetList = target.AlbumArtSearchProvidersInfo;
            foreach (var item in targetList)
            {
                if (sourceState.TryGetValue(item.Provider, out var isEnabled))
                {
                    item.IsEnabled = isEnabled;
                }
            }

            var ordered = new List<AlbumArtSearchProviderInfo>(targetList.Count);
            foreach (var (provider, _) in sourceOrder)
            {
                var match = targetList.FirstOrDefault(x => x.Provider == provider);
                if (match != null)
                {
                    ordered.Add(match);
                }
            }
            foreach (var item in targetList)
            {
                if (!ordered.Contains(item))
                {
                    ordered.Add(item);
                }
            }

            targetList.ReplaceAll(ordered);
        }
    }

    [RelayCommand]
    private void SyncLyricsSearchProvidersToAll()
    {
        var source = SelectedMediaSourceProvider;
        if (source == null)
        {
            return;
        }

        var sourceOrder = source.LyricsSearchProvidersInfo.ToList();
        var sourceByProvider = sourceOrder.ToDictionary(x => x.Provider);

        foreach (var target in AppSettings.MediaSourceProvidersInfo)
        {
            if (ReferenceEquals(target, source))
            {
                continue;
            }

            target.LyricsSearchType = source.LyricsSearchType;
            target.MatchingThreshold = source.MatchingThreshold;

            var targetList = target.LyricsSearchProvidersInfo;
            foreach (var item in targetList)
            {
                if (!sourceByProvider.TryGetValue(item.Provider, out var sourceItem))
                {
                    continue;
                }

                item.IsEnabled = sourceItem.IsEnabled;
                item.IgnoreCacheWhenSearching = sourceItem.IgnoreCacheWhenSearching;
                item.IsMatchingThresholdOverwritten = sourceItem.IsMatchingThresholdOverwritten;
                item.MatchingThreshold = sourceItem.MatchingThreshold;
            }

            var ordered = new List<LyricsSearchProviderInfo>(targetList.Count);
            foreach (var sourceItem in sourceOrder)
            {
                var match = targetList.FirstOrDefault(x => x.Provider == sourceItem.Provider);
                if (match != null)
                {
                    ordered.Add(match);
                }
            }
            foreach (var item in targetList)
            {
                if (!ordered.Contains(item))
                {
                    ordered.Add(item);
                }
            }

            targetList.ReplaceAll(ordered);
        }
    }

    [RelayCommand]
    private void ShowConfigSubPage(PlaybackSourceConfigPage page)
    {
        ConfigPage = page;
    }

    [RelayCommand]
    private void NavigateBack()
    {
        if (ConfigPage != PlaybackSourceConfigPage.Main)
        {
            ConfigPage = PlaybackSourceConfigPage.Main;
            return;
        }

        CloseConfigPanel();
    }

    [RelayCommand]
    private void CloseConfigPanel()
    {
        ConfigPage = PlaybackSourceConfigPage.Main;
        SelectedMediaSourceProvider = null;
        IsConfigPanelOpen = false;
    }

    [RelayCommand]
    private void ShowConfigPanel(MediaSourceProviderInfo? info)
    {
        ConfigPage = PlaybackSourceConfigPage.Main;
        SelectedMediaSourceProvider = info;
        IsConfigPanelOpen = info != null;
        SelectedNavItem = NavItems[0];
    }

    public void Receive(PlaybackLibSettingsNavigationRequestedMessage message)
    {
        var target = message.TargetSessionId != null
            ? AppSettings.MediaSourceProvidersInfo.FirstOrDefault(w => w.Provider == message.TargetSessionId)
            : null;

        ShowConfigPanel(target);
        SelectedNavItem = NavItems.FirstOrDefault(x => x.Section == message.TargetSection) ?? NavItems[0];
        ConfigPage = message.TargetConfigPage ?? PlaybackSourceConfigPage.Main;
    }
}