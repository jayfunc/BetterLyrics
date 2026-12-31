using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Models.Settings;
using BetterLyrics.Core.ViewModels;
using BetterLyrics.WinUI3.Helpers;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Linq;
using Windows.ApplicationModel.DataTransfer;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace BetterLyrics.WinUI3.Controls;

public sealed partial class WindowSettingsControl : BaseUserControl
{
    private readonly IGlobalToastProvider _globalToastProvider = Ioc.Default.GetRequiredService<IGlobalToastProvider>();
    private readonly ILyricsWindowVisibilityService _lyricsWindowVisibilityService = Ioc.Default.GetRequiredService<ILyricsWindowVisibilityService>();
    private readonly IMonitorProvider _monitorProvider = Ioc.Default.GetRequiredService<IMonitorProvider>();
    private readonly IWindowManagerProvider _windowManagerProvider = Ioc.Default.GetRequiredService<IWindowManagerProvider>();
    private readonly ILocalizationService _localizationService = Ioc.Default.GetRequiredService<ILocalizationService>();
    private bool _isRevertingNdiToggle;

    public WindowSettingsControlViewModel ViewModel => (WindowSettingsControlViewModel)DataContext;

    public static readonly DependencyProperty LyricsWindowStatusProperty =
        DependencyProperty.Register(nameof(LyricsWindowStatus), typeof(LyricsWindowStatus),
            typeof(WindowSettingsControl), new PropertyMetadata(default, OnLyricsWindowStatusChanged));

    public LyricsWindowStatus LyricsWindowStatus
    {
        get => (LyricsWindowStatus)GetValue(LyricsWindowStatusProperty);
        set => SetValue(LyricsWindowStatusProperty, value);
    }

    public static readonly DependencyProperty IsConfigNameVisibleProperty =
        DependencyProperty.Register(nameof(IsConfigNameVisible), typeof(bool),
            typeof(WindowSettingsControl), new PropertyMetadata(true));

    public bool IsConfigNameVisible
    {
        get => (bool)GetValue(IsConfigNameVisibleProperty);
        set => SetValue(IsConfigNameVisibleProperty, value);
    }

    public WindowSettingsControl()
    {
        InitializeComponent();
        DataContext = Ioc.Default.GetRequiredService<WindowSettingsControlViewModel>();
    }

    protected override void BindGeneratedControls()
    {
    }

    protected override void UnbindGeneratedControls()
    {
    }

    protected override void OnLoaded()
    {
        ViewModel.Attach();
        _ = ViewModel.InitializeAsync();
    }

    protected override void OnUnloaded()
    {
        ViewModel?.Detach();
    }

    private static void OnLyricsWindowStatusChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not WindowSettingsControl control)
        {
            return;
        }

        control.ViewModel.SetLyricsWindowStatus(control.LyricsWindowStatus);
    }

    private void RefreshMonitorButton_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.RefreshMonitors();
    }

    private async void MonitorComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // Only persist an explicit pick. The current binding may be a monitor that is no
        // longer present, in which case SelectedValue clears to null and must not erase it.
        var status = LyricsWindowStatus;
        if (status is null)
        {
            return;
        }

        if (sender is not ComboBox { SelectedValue: string gdiDeviceName })
        {
            return;
        }

        if (string.IsNullOrEmpty(gdiDeviceName))
        {
            return;
        }

        if (string.Equals(gdiDeviceName, status.MonitorDeviceName, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var option = ViewModel.Monitors.FirstOrDefault(m =>
            string.Equals(m.GdiDeviceName, gdiDeviceName, StringComparison.OrdinalIgnoreCase));
        if (option is null)
        {
            return;
        }

        // Reuse the same move logic as the "move to monitor" menu so every mode lands on the
        // chosen monitor with the correct geometry and the binding is persisted.
        await LyricsWindowMonitorMover.MoveToMonitorAsync(
            _monitorProvider, _windowManagerProvider, status, option.Monitor);

        // Show an already open window on the newly selected monitor.
        _lyricsWindowVisibilityService.NotifyBindingChanged(status);
    }

    private async void RefreshWallpaperButton_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.LoadWallpaperOptionsAsync(forceRefresh: true);
    }

    private void NdiOutputToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isRevertingNdiToggle)
        {
            return;
        }

        if (sender is not ToggleSwitch { IsOn: true })
        {
            return;
        }

        var ndiProvider = Ioc.Default.GetRequiredService<INdiOutputProvider>();
        if (ndiProvider.IsRuntimeAvailable)
        {
            return;
        }

        _isRevertingNdiToggle = true;
        try
        {
            if (LyricsWindowStatus is not null)
            {
                LyricsWindowStatus.IsNdiOutputEnabled = false;
            }

            ((ToggleSwitch)sender).IsOn = false;
        }
        finally
        {
            _isRevertingNdiToggle = false;
        }

        _globalToastProvider.Show(
            "WindowSettingsControlNdiOutput/Header",
            _localizationService.GetLocalizedString("WindowSettingsControlNdiOutputUnavailable"),
            MessageSeverity.Warning);
    }

    private void CopyWallpaperName_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string name })
        {
            return;
        }

        CopyToClipboard(name);
    }

    private void CopyCurrentWallpaperName_Click(object sender, RoutedEventArgs e) =>
        CopyToClipboard(ViewModel.CurrentWallpaperNames);

    private void CopyToClipboard(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        var dataPackage = new DataPackage
        {
            RequestedOperation = DataPackageOperation.Copy
        };
        dataPackage.SetText(text);
        Clipboard.SetContent(dataPackage);

        _globalToastProvider.Show("WallpaperNameCopied", null, MessageSeverity.Success);
    }
}
