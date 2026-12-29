using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Interfaces.ViewModels;
using BetterLyrics.Core.Messages.AppSettings;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;

namespace BetterLyrics.Core.ViewModels;

/// <summary>
/// Singleton ViewModel
/// </summary>
public partial class SystemTrayViewModel : ObservableRecipient, ISingletonViewModel,
    IRecipient<ColorfulSystemTrayIconChangedMessage>
{
    private readonly IWindowManagerProvider _windowManagerProvider;
    private readonly ISettingsService _settingsService;
    private readonly ISystemUIProvider _systemUiProvider;

    public INavigationService NavigationService { get; }
    public IAppLifecycleService AppLifecycleService { get; }

    [ObservableProperty] public partial string TrayIconPath { get; set; } = GetDefaultTrayIconPath();

    public SystemTrayViewModel(
        INavigationService navigationService,
        IAppLifecycleService appLifecycleService,
        IWindowManagerProvider windowManagerProvider,
        ISettingsService settingsService,
        ISystemUIProvider systemUiProvider)
    {
        _windowManagerProvider = windowManagerProvider;
        _settingsService = settingsService;
        _systemUiProvider = systemUiProvider;
        NavigationService = navigationService;
        AppLifecycleService = appLifecycleService;

        IsActive = true;
    }

    private void TrayIconClickedCallback(SystemTrayClickCallback callback)
    {
        switch (callback)
        {
            case SystemTrayClickCallback.None:
                break;
            case SystemTrayClickCallback.LyricsWindowSwitchWindow:
                _windowManagerProvider.OpenOrShowWindow(WindowType.LyricsWindowSwitchWindow);
                break;
            case SystemTrayClickCallback.LyricsSearchWindow:
                _windowManagerProvider.OpenOrShowWindow(WindowType.LyricsSearchWindow);
                break;
            case SystemTrayClickCallback.MusicGalleryWindow:
                _windowManagerProvider.OpenOrShowWindow(WindowType.MusicGalleryWindow);
                break;
            case SystemTrayClickCallback.StatsWindow:
                _windowManagerProvider.OpenOrShowWindow(WindowType.StatsDashboardWindow);
                break;
            case SystemTrayClickCallback.LyricsCardWindow:
                _windowManagerProvider.OpenOrShowWindow(WindowType.LyricsShareWindow);
                break;
            case SystemTrayClickCallback.SettingsWindow:
                _windowManagerProvider.OpenOrShowWindow(WindowType.SettingsWindow);
                break;
        }
    }

    private static string GetDefaultTrayIconPath()
    {
        return PackageHelper.IsDevPackage
            ? "ms-appx:///Assets/Logos/Logo.Dev.ico"
            : "ms-appx:///Assets/Logos/Logo.ico";
    }

    public void UpdateSystemTrayIcon()
    {
        var suffix = PackageHelper.IsDevPackage ? ".Dev" : "";

        if (_settingsService.AppSettings.SystemTraySettings.ColorfulSystemTrayIcon)
        {
            TrayIconPath = $"ms-appx:///Assets/Logos/Logo{suffix}.ico";
        }
        else
        {
            var isDark = _systemUiProvider.GetSystemTheme() == AppTheme.Dark;
            TrayIconPath = $"ms-appx:///Assets/Logos/Logo{(isDark ? "White" : "Black")}{suffix}.ico";
        }
    }

    [RelayCommand]
    private void TrayIconClicked()
    {
        TrayIconClickedCallback(_settingsService.AppSettings.SystemTraySettings.SystemTrayClickCallback);
    }

    [RelayCommand]
    private void TrayIconDoubleClicked()
    {
        TrayIconClickedCallback(_settingsService.AppSettings.SystemTraySettings.SystemTrayDoubleClickCallback);
    }

    [RelayCommand]
    private void TrayIconMiddleClicked()
    {
        TrayIconClickedCallback(_settingsService.AppSettings.SystemTraySettings.SystemTrayMiddleClickCallback);
    }

    public void Receive(ColorfulSystemTrayIconChangedMessage message)
    {
        UpdateSystemTrayIcon();
    }
}