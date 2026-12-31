using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Models;
using BetterLyrics.WinUI3.Extensions;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using WinUIEx;

namespace BetterLyrics.WinUI3.Views;

public sealed partial class GuideWindow : BaseWindow
{
    private const int StepCount = 5;

    private static readonly Uri AppLogoUri = new(PackageHelper.IsDevPackage
        ? "ms-appx:///Assets/Logos/Logo.Dev.png"
        : "ms-appx:///Assets/Logos/Logo.png");

    private readonly Border[] _stepDots;
    private readonly bool _animationsEnabled;
    private int _stepIndex;
    private bool _isSkipPromptOpen;

    public ImageSource AppLogoSource { get; } = new BitmapImage(AppLogoUri);

    public Brush? GuideWallpaperBrush { get; } = CreateGuideWallpaperBrush();

    private static Brush? CreateGuideWallpaperBrush()
    {
        try
        {
            var (_, monitorBounds) = Ioc.Default.GetRequiredService<IMonitorProvider>().GetPrimaryMonitorInfo();
            var path = Ioc.Default.GetRequiredService<ISystemUIProvider>()
                .GetWallpaperPath(monitorBounds, fallbackToWindowsDefault: true);
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                return null;
            }

            var bitmap = new BitmapImage { DecodePixelWidth = 996 };
            bitmap.UriSource = new Uri(path);
            return new ImageBrush
            {
                ImageSource = bitmap,
                Stretch = Stretch.UniformToFill
            };
        }
        catch
        {
            return null;
        }
    }

    public GuideWindow()
    {
        InitializeComponent();

        _animationsEnabled = Ioc.Default.GetRequiredService<ISettingsService>()
            .AppSettings.GeneralSettings.EnhanceControlInteractiveAnimations;

        this.Init("GuideWindowTitle");
        this.SetWindowSize(980, 640);
        this.SetIsResizable(false);
        this.SetIsMaximizable(false);
        this.SetIsMinimizable(false);
        this.CenterOnScreen();

        _stepDots = [Dot0, Dot1, Dot2, Dot3, Dot4];
        InitializeGuideAnimations();
        InitializeSettingLinks();
        GoToStep(0);
    }

    private void InitializeSettingLinks()
    {
        var localizationService = Ioc.Default.GetRequiredService<ILocalizationService>();
        var settingsLabel = localizationService.GetLocalizedString("SettingsPageTitle");

        SetLinkedText(
            Step2ShortcutText,
            "GuideStep2Bullet2/Text",
            (settingsLabel, new SettingSearchItem
            {
                Section = SettingsSection.App,
                Subsection = AppSettingsSection.Shortcut,
                Uid = "SettingsPageLyricsWindowSwitchHotKey/Header",
                Title = localizationService.GetLocalizedString("SettingsPageLyricsWindowSwitchHotKey/Header"),
            }));

        SetLinkedText(
            Step3ManagerText,
            "GuideStep3Bullet3/Text",
            ($"{settingsLabel} > {localizationService.GetLocalizedString("SettingsPageLyricsWindowMgr")}",
                new SettingSearchItem { Section = SettingsSection.LyricsWindowMgr }));

        var playbackSettingsLabel = $"{settingsLabel} > {localizationService.GetLocalizedString("SettingsPagePlaybackLib")}";
        var playbackSettingsItem = new SettingSearchItem
        {
            Section = SettingsSection.PlaybackLib,
            Subsection = PlaybackLibSettingsSection.General,
        };
        SetLinkedText(
            Step4PlaybackSourcesText,
            "GuideStep4Bullet1/Text",
            (playbackSettingsLabel, playbackSettingsItem));
        SetLinkedText(
            Step4MediaLibraryText,
            "GuideStep4Bullet2/Text",
            ($"{settingsLabel} > {localizationService.GetLocalizedString("SettingsPageMediaLib")}",
                new SettingSearchItem { Section = SettingsSection.MediaLib }));
        SetLinkedText(
            Step4LyricsSourcesText,
            "GuideStep4Bullet3/Text",
            (playbackSettingsLabel, playbackSettingsItem),
            ($"{settingsLabel} > {localizationService.GetLocalizedString("SettingsPagePlugins")}",
                new SettingSearchItem { Section = SettingsSection.Plugins }));

        SetLinkedText(
            Step5SettingsText,
            "GuideStep5Description/Text",
            (settingsLabel, new SettingSearchItem
            {
                Section = SettingsSection.App,
                Subsection = AppSettingsSection.Appearance,
            }));

        var gettingStartedTitle = localizationService.GetLocalizedString("AboutControlGuide/Header");
        SetLinkedText(
            Step5ReplayGuideText,
            "GuideStep5Bullet3/Text",
            ($"{settingsLabel} > {localizationService.GetLocalizedString("SettingsPageAbout")} > {gettingStartedTitle}",
                new SettingSearchItem
                {
                    Section = SettingsSection.About,
                    Uid = "AboutControlGuide/Header",
                    Title = gettingStartedTitle,
                }));
    }

    private void SetLinkedText(TextBlock textBlock, string resourceKey, params (string Label, SettingSearchItem Target)[] links)
    {
        var localizationService = Ioc.Default.GetRequiredService<ILocalizationService>();
        var segments = Regex.Split(localizationService.GetLocalizedString(resourceKey), @"\{(\d+)\}");

        textBlock.Inlines.Clear();
        for (var i = 0; i < segments.Length; i++)
        {
            if (i % 2 == 0)
            {
                if (segments[i].Length > 0)
                {
                    textBlock.Inlines.Add(new Run { Text = segments[i] });
                }
            }
            else if (int.TryParse(segments[i], out var linkIndex) && linkIndex >= 0 && linkIndex < links.Length)
            {
                var (label, target) = links[linkIndex];
                var hyperlink = new Hyperlink();
                hyperlink.Inlines.Add(new Run { Text = label });
                hyperlink.Click += (_, _) => _ = OpenSettingAsync(target);
                textBlock.Inlines.Add(hyperlink);
            }
        }
    }

    private async Task OpenSettingAsync(SettingSearchItem item)
    {
        var settingsWindow = _windowManagerProvider.OpenOrShowWindow<SettingsWindow>();
        await settingsWindow.NavigateToSettingAsync(item);
    }

    protected override void OnClosed()
    {
        StopGuideAnimations();

        var generalSettings = Ioc.Default.GetRequiredService<ISettingsService>().AppSettings.GeneralSettings;
        if (!generalSettings.HasCompletedOnboarding)
        {
            generalSettings.HasCompletedOnboarding = true;
        }

        base.OnClosed();
    }

    private void GoToStep(int index)
    {
        index = Math.Clamp(index, 0, StepCount - 1);
        _stepIndex = index;

        StepSwitch.Value = (GuideStep)index;

        var isFirst = index == 0;
        var isLast = index == StepCount - 1;

        BackButton.Visibility = isFirst ? Visibility.Collapsed : Visibility.Visible;
        SkipButton.Visibility = isLast ? Visibility.Collapsed : Visibility.Visible;
        NextButton.Visibility = isLast ? Visibility.Collapsed : Visibility.Visible;
        StartButton.Visibility = isLast ? Visibility.Visible : Visibility.Collapsed;

        for (var i = 0; i < _stepDots.Length; i++)
        {
            var isCurrent = i == index;
            _stepDots[i].Width = isCurrent ? 18 : 6;
            _stepDots[i].Opacity = isCurrent ? 1 : 0.28;
        }
    }

    private void BackButton_Click(object sender, RoutedEventArgs e) => GoToStep(_stepIndex - 1);

    private void NextButton_Click(object sender, RoutedEventArgs e) => GoToStep(_stepIndex + 1);

    private void SkipButton_Click(object sender, RoutedEventArgs e) => _ = ShowSkipPromptAsync();

    private async Task ShowSkipPromptAsync()
    {
        if (_isSkipPromptOpen)
        {
            return;
        }

        _isSkipPromptOpen = true;

        try
        {
            var localizationService = Ioc.Default.GetRequiredService<ILocalizationService>();
            var settingsLabel = localizationService.GetLocalizedString("SettingsPageTitle");
            var gettingStartedTitle = localizationService.GetLocalizedString("AboutControlGuide/Header");
            var gettingStartedPath =
                $"{settingsLabel} > {localizationService.GetLocalizedString("SettingsPageAbout")} > {gettingStartedTitle}";

            var dialog = new ContentDialog
            {
                XamlRoot = RootGrid.XamlRoot,
                Style = (Style?)Application.Current.Resources["DefaultContentDialogStyle"],
                Title = localizationService.GetLocalizedString("GuideWindowTitle"),
                Content = string.Format(localizationService.GetLocalizedString("GuideStep5Bullet3/Text"), gettingStartedPath),
                PrimaryButtonText = localizationService.GetLocalizedString("GuideOpenSettingsButton"),
                CloseButtonText = localizationService.GetLocalizedString("Close"),
                DefaultButton = ContentDialogButton.Primary,
            };

            if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            {
                _ = OpenSettingAsync(new SettingSearchItem
                {
                    Section = SettingsSection.About,
                    Uid = "AboutControlGuide/Header",
                    Title = gettingStartedTitle,
                });
            }

            Close();
        }
        finally
        {
            _isSkipPromptOpen = false;
        }
    }

    private void StartButton_Click(object sender, RoutedEventArgs e) => Close();

    private void OpenSwitcherButton_Click(object sender, RoutedEventArgs e)
    {
        _windowManagerProvider.OpenOrShowWindow(WindowType.LyricsWindowSwitchWindow);
    }
}
