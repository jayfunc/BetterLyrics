// 2025/6/23 by Zhe Fang

using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Extensions;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Helpers.Widget;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Interfaces.ViewModels;
using BetterLyrics.Core.Messages.AppSettings;
using BetterLyrics.Core.Messages.SettingsNavigation;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Settings;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;

using IconType = FluentIcons.Common.Symbol;
namespace BetterLyrics.Core.ViewModels;

/// <summary>
/// Singleton ViewModel
/// </summary>
public partial class SettingsPageViewModel : ObservableRecipient, ISingletonViewModel,
    IRecipient<SettingsSectionChangedMessage>,
    IRecipient<SettingsSaveStatusChangedMessage>
{
    private readonly ILocalizationService _localizationService;
    private readonly IGlobalToastProvider _globalToastProvider;
    private readonly ISettingsService _settingsService;
    private readonly ILogger<SettingsPageViewModel> _logger;

    private readonly Debouncer _searchDebouncer = new();

    private AppSettingsSection? _appSubsection;
    private PlaybackLibSettingsSection? _playbackSubsection;
    private string? _playbackProvider;
    private PlaybackSourceConfigPage? _playbackConfigPage;
    private LyricsWindowManagerSettingsSection? _lyricsWindowSubsection;
    private LyricsWindowStatus? _selectedLyricsWindowStatus;

    [ObservableProperty] public partial SettingsNavMenuItem? SelectedNavItem { get; set; }

    [ObservableProperty] public partial string CurrentPath { get; set; } = string.Empty;
    [ObservableProperty] public partial string CurrentDeepLink { get; set; } = string.Empty;

    [ObservableProperty] public partial string SearchQuery { get; set; } = string.Empty;

    public ObservableCollection<SettingsNavMenuItem> NavItems { get; } = [];

    [ObservableProperty] public partial IReadOnlyList<SettingsPathSegment> PathSegments { get; set; } = [];

    public ObservableCollection<SettingSearchItem> FilteredSettings { get; } = [];

    [ObservableProperty] public partial bool IsSearching { get; set; }

    [ObservableProperty] public partial bool IsSavingSettings { get; set; }

    [ObservableProperty] public partial bool ShowSavedSettingsIndicator { get; set; }

    public SettingsPageViewModel(
        ILocalizationService localizationService,
        IGlobalToastProvider globalToastProvider,
        ISettingsService settingsService,
        ILogger<SettingsPageViewModel> logger)
    {
        _localizationService = localizationService;
        _globalToastProvider = globalToastProvider;
        _settingsService = settingsService;
        _logger = logger;


        NavItems.Add(new SettingsNavMenuItem
        {
            Label = _localizationService.GetLocalizedString("SettingsPageApp"),
            Icon = IconType.AppsSettings,
            Section = SettingsSection.App
        });
        NavItems.Add(new SettingsNavMenuItem
        {
            Label = _localizationService.GetLocalizedString("SettingsPageLyricsWindowMgr"),
            Icon = IconType.WindowMultiple,
            Section = SettingsSection.LyricsWindowMgr
        });
        NavItems.Add(new SettingsNavMenuItem
        {
            Label = _localizationService.GetLocalizedString("SettingsPageMediaLib"),
            Icon = IconType.Folder,
            Section = SettingsSection.MediaLib
        });
        NavItems.Add(new SettingsNavMenuItem
        {
            Label = _localizationService.GetLocalizedString("SettingsPagePlaybackLib"),
            Icon = IconType.FilmstripMusicNote2,
            Section = SettingsSection.PlaybackLib
        });
        NavItems.Add(new SettingsNavMenuItem
        {
            Label = _localizationService.GetLocalizedString("SettingsPagePlugins"),
            Icon = IconType.Apps,
            Section = SettingsSection.Plugins
        });
        NavItems.Add(new SettingsNavMenuItem
        {
            Label = _localizationService.GetLocalizedString("SettingsPageAbout"),
            Icon = IconType.Info,
            Section = SettingsSection.About
        });
        SelectedNavItem = NavItems[0];

        UpdateCurrentPath();

        IsActive = true;
    }

    partial void OnSelectedNavItemChanged(SettingsNavMenuItem? value)
    {
        UpdateCurrentPath();
    }

    public void UpdateCurrentPath()
    {
        if (SelectedNavItem == null)
        {
            return;
        }

        var displayPathSegments = new List<string> { _localizationService.GetLocalizedString("SettingsPageTitle"), GetLocalizedSectionName(SelectedNavItem.Section) };
        var uriSegments = new List<string> { "betterlyrics://settings", SelectedNavItem.Section.ToString().ToLowerInvariant() };
        var targets = new List<SettingSearchItem>
        {
            new() { Section = SettingsSection.App, Subsection = AppSettingsSection.Appearance },
            new() { Section = SelectedNavItem.Section }
        };

        if (SelectedNavItem.Section == SettingsSection.App)
        {
            uriSegments.Add(_appSubsection?.ToString().ToLowerInvariant() ?? "");

            displayPathSegments.Add(GetLocalizedSubsectionName(_appSubsection));

            targets[1].Subsection = AppSettingsSection.Appearance;
            targets.Add(new SettingSearchItem { Section = SettingsSection.App, Subsection = _appSubsection });
        }
        else if (SelectedNavItem.Section == SettingsSection.PlaybackLib)
        {
            string subsectionName = GetLocalizedSubsectionName(_playbackSubsection);

            targets[1].Subsection = PlaybackLibSettingsSection.General;

            if (_playbackSubsection == PlaybackLibSettingsSection.General && _playbackProvider != null)
            {
                uriSegments.Add(_playbackSubsection?.ToString().ToLowerInvariant() ?? "");
                uriSegments.Add(_playbackProvider);

                displayPathSegments.Add(subsectionName);
                displayPathSegments.Add(_playbackProvider);

                targets.Add(new SettingSearchItem { Section = SettingsSection.PlaybackLib, Subsection = PlaybackLibSettingsSection.General });
                targets.Add(new SettingSearchItem { Section = SettingsSection.PlaybackLib, Subsection = PlaybackLibSettingsSection.General, TargetParameter = _playbackProvider });

                if (_playbackConfigPage is PlaybackSourceConfigPage configPage && configPage != PlaybackSourceConfigPage.Main)
                {
                    uriSegments.Add(configPage.ToString().ToLowerInvariant());
                    displayPathSegments.Add(GetLocalizedConfigPageName(configPage));
                    targets.Add(new SettingSearchItem
                    {
                        Section = SettingsSection.PlaybackLib,
                        Subsection = PlaybackLibSettingsSection.General,
                        TargetParameter = _playbackProvider,
                        TargetPage = configPage
                    });
                }
            }
            else
            {
                uriSegments.Add(_playbackSubsection?.ToString().ToLowerInvariant() ?? "");
                displayPathSegments.Add(subsectionName);

                targets.Add(new SettingSearchItem { Section = SettingsSection.PlaybackLib, Subsection = _playbackSubsection });
            }
        }
        else if (SelectedNavItem.Section == SettingsSection.LyricsWindowMgr)
        {
            targets[1].Subsection = LyricsWindowManagerSettingsSection.Window;

            if (_selectedLyricsWindowStatus != null)
            {
                uriSegments.Add(_selectedLyricsWindowStatus.Id.ToString());
                uriSegments.Add(_lyricsWindowSubsection?.ToString().ToLowerInvariant() ?? "");

                displayPathSegments.Add(_selectedLyricsWindowStatus.Name);
                displayPathSegments.Add(GetLocalizedSubsectionName(_lyricsWindowSubsection));

                targets.Add(new SettingSearchItem { Section = SettingsSection.LyricsWindowMgr, Subsection = LyricsWindowManagerSettingsSection.Window, TargetParameter = _selectedLyricsWindowStatus.Id });
                targets.Add(new SettingSearchItem { Section = SettingsSection.LyricsWindowMgr, Subsection = _lyricsWindowSubsection, TargetParameter = _selectedLyricsWindowStatus.Id });
            }
        }

        CurrentPath = string.Join(" > ", displayPathSegments);
        CurrentDeepLink = string.Join("/", uriSegments);

        var newSegments = new List<SettingsPathSegment>(displayPathSegments.Count);
        for (var i = 0; i < displayPathSegments.Count; i++)
        {
            newSegments.Add(new SettingsPathSegment
            {
                Label = displayPathSegments[i],
                Target = targets[i]
            });
        }

        if (!AreSegmentsEqual(PathSegments, newSegments))
        {
            PathSegments = newSegments;
        }
    }

    private static bool AreSegmentsEqual(IReadOnlyList<SettingsPathSegment> left, IReadOnlyList<SettingsPathSegment> right)
    {
        if (left.Count != right.Count)
        {
            return false;
        }

        for (var i = 0; i < left.Count; i++)
        {
            var a = left[i];
            var b = right[i];
            if (a.Label != b.Label ||
                a.Target.Section != b.Target.Section ||
                !Equals(a.Target.Subsection, b.Target.Subsection) ||
                !Equals(a.Target.TargetPage, b.Target.TargetPage) ||
                !Equals(a.Target.TargetParameter, b.Target.TargetParameter))
            {
                return false;
            }
        }

        return true;
    }

    private string GetLocalizedSectionName(SettingsSection section)
    {
        string sectionUid = section switch
        {
            SettingsSection.App => "SettingsPageApp",
            SettingsSection.LyricsWindowMgr => "SettingsPageLyricsWindowMgr",
            SettingsSection.MediaLib => "SettingsPageMediaLib",
            SettingsSection.PlaybackLib => "SettingsPagePlaybackLib",
            SettingsSection.Plugins => "SettingsPagePlugins",
            SettingsSection.About => "SettingsPageAbout",
            _ => ""
        };
        return _localizationService.GetLocalizedString(sectionUid);
    }

    private string GetLocalizedConfigPageName(PlaybackSourceConfigPage page)
    {
        string uid = page switch
        {
            PlaybackSourceConfigPage.FieldCorrection => "MediaFieldCorrection/Text",
            PlaybackSourceConfigPage.AlbumArtSearchProviders => "SettingsPageAlbumArtSearchProvidersConfig/Text",
            PlaybackSourceConfigPage.LyricsSearchProviders => "SettingsPageLyricsSearchProvidersConfig/Text",
            _ => ""
        };
        return _localizationService.GetLocalizedString(uid);
    }

    private string GetLocalizedSubsectionName(Enum? subsection)
    {
        string subsectionUid = subsection switch
        {
            AppSettingsSection.Appearance => "SettingsPageAppAppearance/Text",
            AppSettingsSection.Window => "SettingsPageWindow/Text",
            AppSettingsSection.Shortcut => "SettingsPageShortcut/Text",
            AppSettingsSection.SystemTray => "AppSettingsControlSystemTray/Text",
            AppSettingsSection.Widgets => "SettingsPageWidget/Text",
            AppSettingsSection.Advanced => "SettingsPageAdvanced/Text",

            LyricsWindowManagerSettingsSection.Window => "SettingsPageWindow/Text",
            LyricsWindowManagerSettingsSection.Layout => "SettingsPageLayout/Text",
            LyricsWindowManagerSettingsSection.AlbumArt => "SettingsPageAlbumArt/Text",
            LyricsWindowManagerSettingsSection.LyricsStyle => "SettingsPageLyricsStyle/Text",
            LyricsWindowManagerSettingsSection.LyricsEffect => "SettingsPageLyricsEffect/Text",
            LyricsWindowManagerSettingsSection.LyricsBackground => "SettingsPageBackgroundOverlay/Text",
            LyricsWindowManagerSettingsSection.VisualStyle => "SettingsPageVisualStyle/Text",

            PlaybackLibSettingsSection.General => "SettingsPageConfigPlaybackSource/Text",
            PlaybackLibSettingsSection.LyricsProcessing => "SettingsPageLyricsProcessing/Text",
            PlaybackLibSettingsSection.Integration => "SettingsPageIntegration/Text",
            PlaybackLibSettingsSection.RealtimeStatus => "SettingsPageRealtimeStatus/Text",

            _ => ""
        };
        return _localizationService.GetLocalizedString(subsectionUid);
    }

    partial void OnSearchQueryChanged(string value)
    {
        _ = _searchDebouncer.RunAsync(async (token) =>
        {
            try
            {
                IsSearching = true;
                FilteredSettings.Clear();

                if (string.IsNullOrWhiteSpace(value))
                {
                    return;
                }

                FilteredSettings.Add(SettingSearchItemExtensions.LoadingPlaceholder);

                var matchedItems = await Task.Run(() =>
                {
                    var results = new List<SettingSearchItem>();

                    foreach (var staticItem in SettingSearchItemExtensions.AllItems)
                    {
                        if (token.IsCancellationRequested) return null;

                        if (!WidgetSupport.IsSupported && staticItem.Subsection is AppSettingsSection.Widgets) continue;

                        staticItem.Title = _localizationService.GetLocalizedString(staticItem.Uid);

                        if (staticItem.Title.Contains(value, StringComparison.OrdinalIgnoreCase) != true) continue;

                        string secName = GetLocalizedSectionName(staticItem.Section);
                        string basePath = _localizationService.GetLocalizedString("SettingsPageTitle") + $" > {secName}";

                        string subsecName = staticItem.Subsection != null ? GetLocalizedSubsectionName(staticItem.Subsection) : "";
                        string parentName = !string.IsNullOrEmpty(staticItem.ParentUid) ? _localizationService.GetLocalizedString(staticItem.ParentUid) : "";

                        bool isLyricsWindowMgr = staticItem.Section == SettingsSection.LyricsWindowMgr && staticItem.Subsection != null;
                        bool isPlaybackLib = staticItem.Section == SettingsSection.PlaybackLib && staticItem.Subsection is PlaybackLibSettingsSection.General && staticItem.Uid != "SettingsPageListenNewSession/Header";

                        if (isLyricsWindowMgr || isPlaybackLib)
                        {
                            if (isLyricsWindowMgr)
                            {
                                foreach (var window in _settingsService.AppSettings.WindowBoundsRecords)
                                {
                                    results.Add(new SettingSearchItem
                                    {
                                        Uid = staticItem.Uid,
                                        Title = staticItem.Title,
                                        Section = staticItem.Section,
                                        Subsection = staticItem.Subsection,
                                        TargetParameter = window.Id,
                                        Path = basePath + $" > {window.Name} > {subsecName}" + (!string.IsNullOrEmpty(parentName) ? $" > {parentName}" : "")
                                    });
                                }
                            }
                            else if (isPlaybackLib)
                            {
                                foreach (var provider in _settingsService.AppSettings.MediaSourceProvidersInfo)
                                {
                                    results.Add(new SettingSearchItem
                                    {
                                        Uid = staticItem.Uid,
                                        Title = staticItem.Title,
                                        Section = staticItem.Section,
                                        Subsection = staticItem.Subsection,
                                        TargetParameter = provider.Provider,
                                        TargetPage = staticItem.TargetPage,
                                        Path = basePath + $" > {subsecName} > {provider.Provider}" + (!string.IsNullOrEmpty(parentName) ? $" > {parentName}" : "")
                                    });
                                }
                            }
                        }
                        else
                        {
                            staticItem.Path = basePath;
                            if (!string.IsNullOrEmpty(subsecName)) staticItem.Path += $" > {subsecName}";
                            if (!string.IsNullOrEmpty(parentName)) staticItem.Path += $" > {parentName}";

                            results.Add(staticItem);
                        }
                    }

                    return results;
                }, token);

                if (token.IsCancellationRequested || matchedItems == null) return;

                FilteredSettings.Clear();
                foreach (var item in matchedItems)
                {
                    FilteredSettings.Add(item);
                }

                if (FilteredSettings.Count == 0)
                {
                    FilteredSettings.Add(SettingSearchItemExtensions.NoResultsPlaceholder);
                }
            }
            finally
            {
                IsSearching = false;
            }
        }, 400);
    }

    public void NavigateToSection(SettingsSection section)
    {
        var targetItem = NavItems.FirstOrDefault(m => m.Section == section);

        if (targetItem != null)
        {
            SelectedNavItem = targetItem;
        }
    }

    public void NavigateToSettingSearchItem(SettingSearchItem item)
    {
        NavigateToSection(item.Section);

        if (item.Subsection == null)
        {
            return;
        }

        if (item.Section == SettingsSection.App)
        {
            WeakReferenceMessenger.Default.Send(new AppSettingsNavigationRequestedMessage((AppSettingsSection)item.Subsection));
        }
        else if (item.Section == SettingsSection.PlaybackLib)
        {
            WeakReferenceMessenger.Default.Send(new PlaybackLibSettingsNavigationRequestedMessage(
                (PlaybackLibSettingsSection)item.Subsection,
                item.TargetParameter as string,
                item.TargetPage as PlaybackSourceConfigPage?
            ));
        }
        else if (item.Section == SettingsSection.LyricsWindowMgr)
        {
            WeakReferenceMessenger.Default.Send(new LyricsWindowNavigationRequestedMessage(
                (LyricsWindowManagerSettingsSection)item.Subsection,
                item.TargetParameter as Guid?
            ));
        }
    }

    [RelayCommand]
    private async Task CopyDeepLinkAsync()
    {
        if (!string.IsNullOrEmpty(CurrentDeepLink))
        {
            try
            {
                await TextCopy.ClipboardService.SetTextAsync(CurrentDeepLink);
                _globalToastProvider.Show("SettingsLinkCopied", null, MessageSeverity.Success);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to copy the settings deep link to the clipboard.");
                _globalToastProvider.Show("CopyToClipboardFailed", ex.Message, MessageSeverity.Error);
            }
        }
    }

    public void Receive(SettingsSaveStatusChangedMessage message)
    {
        IsSavingSettings = message.IsSaving;
        ShowSavedSettingsIndicator = message.ShowSaved;
    }

    public void Receive(SettingsSectionChangedMessage message)
    {
        switch (message.Section)
        {
            case SettingsSection.App:
                _appSubsection = message.Subsection as AppSettingsSection?;
                break;
            case SettingsSection.PlaybackLib:
                _playbackSubsection = message.Subsection as PlaybackLibSettingsSection?;
                _playbackProvider = message.Parameter as string;
                _playbackConfigPage = message.Page as PlaybackSourceConfigPage?;
                break;
            case SettingsSection.LyricsWindowMgr:
                _lyricsWindowSubsection = message.Subsection as LyricsWindowManagerSettingsSection?;
                _selectedLyricsWindowStatus = message.Parameter as LyricsWindowStatus;
                break;
        }

        UpdateCurrentPath();
    }
}