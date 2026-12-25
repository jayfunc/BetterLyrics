using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.WinUI3.Extensions;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using System;
using System.IO;
using WinUIEx;

namespace BetterLyrics.WinUI3.Views;

public sealed partial class GuideWindow : BaseWindow
{
    private const int StepCount = 5;

    private static readonly Uri AppLogoUri = new(PackageHelper.IsDevPackage
        ? "ms-appx:///Assets/Logo.Dev.png"
        : "ms-appx:///Assets/Logo.png");

    private readonly Border[] _stepDots;
    private readonly bool _animationsEnabled;
    private int _stepIndex;

    public ImageSource AppLogoSource { get; } = new BitmapImage(AppLogoUri);

    public Brush? GuideWallpaperBrush { get; } = CreateGuideWallpaperBrush();

    private static Brush? CreateGuideWallpaperBrush()
    {
        try
        {
            var (_, monitorBounds) = Ioc.Default.GetRequiredService<IMonitorProvider>().GetPrimaryMonitorInfo();
            var path = Ioc.Default.GetRequiredService<ISystemUIProvider>()
                .GetWallpaperPath(monitorBounds, fallbackToWindowsDefault: true);
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;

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
        GoToStep(0);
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

    private void SkipButton_Click(object sender, RoutedEventArgs e) => Close();

    private void StartButton_Click(object sender, RoutedEventArgs e) => Close();

    private void OpenSwitcherButton_Click(object sender, RoutedEventArgs e)
    {
        _windowManagerProvider.OpenOrShowWindow(WindowType.LyricsWindowSwitchWindow);
    }
}
