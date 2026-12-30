using System;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.ViewModels;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;
using Windows.UI.ViewManagement;

namespace BetterLyrics.WinUI3.Controls;

public sealed partial class SystemTray : UserControl
{
    // H.NotifyIcon sizes its hidden host window from item DesiredSize before the items
    // are attached to a MenuFlyoutPresenter, so WinUI has not applied the IconPlaceholder
    // visual state yet (MenuFlyoutItemPlaceholderThemeThickness = 28) and the first
    // popup is 28 DIP too narrow, clipping the labels.
    private const double MenuFlyoutItemIconPlaceholderWidth = 28;

    private readonly UISettings _uiSettings;

    private readonly IAppUIThreadProvider _appUiThreadProvider = Ioc.Default.GetRequiredService<IAppUIThreadProvider>();

    public SystemTrayViewModel ViewModel => (SystemTrayViewModel)DataContext;


    public SystemTray()
    {
        InitializeComponent();
        DataContext = Ioc.Default.GetRequiredService<SystemTrayViewModel>();

        _uiSettings = new UISettings();
        _uiSettings.ColorValuesChanged += UiSettings_ColorValuesChanged;
    }

    private void UiSettings_ColorValuesChanged(UISettings sender, object args)
    {
        _appUiThreadProvider.Execute(() =>
        {
            ViewModel.UpdateSystemTrayIcon();
        });
    }

    private void TrayIcon_Loaded(object sender, RoutedEventArgs e)
    {
        ViewModel.UpdateSystemTrayIcon();
        ReserveMenuIconPlaceholderWidth();
    }

    private void ReserveMenuIconPlaceholderWidth()
    {
        MenuFlyoutItem[] items =
        [
            SwitchMenuItem,
            SearchMenuItem,
            MusicGalleryMenuItem,
            StatsMenuItem,
            LyricsCardMenuItem,
            SettingsMenuItem,
            RestartMenuItem,
            ExitMenuItem,
        ];

        foreach (var item in items)
        {
            item.ApplyTemplate();
            item.Measure(new Size(10000, 10000));
            item.MinWidth = Math.Ceiling(item.DesiredSize.Width + MenuFlyoutItemIconPlaceholderWidth);
        }
    }
}