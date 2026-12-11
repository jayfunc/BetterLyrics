using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.ViewModels;
using BetterLyrics.WinUI3.Helpers;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using System;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace BetterLyrics.WinUI3.Controls;

public sealed partial class AboutControl : BaseUserControl
{
    private double _creditsOffset = 0;
    private bool _isCreditsHovered = false;
    private bool _creditsInitialized = false;

    private static readonly Uri AppLogoUri = new(PackageHelper.IsDevPackage
        ? "ms-appx:///Assets/Logo.Dev.png"
        : "ms-appx:///Assets/Logo.png");

    public ImageSource AppLogoSource { get; } = new BitmapImage(AppLogoUri);

    public IconElement AppLogoIcon { get; } = new BitmapIcon
    {
        UriSource = AppLogoUri,
        ShowAsMonochrome = false,
    };

    public AboutControlViewModel ViewModel => (AboutControlViewModel)DataContext;

    public AboutControl()
    {
        InitializeComponent();
        DataContext = Ioc.Default.GetRequiredService<AboutControlViewModel>();
    }

    protected override void BindGeneratedControls()
    {
        Bindings?.Update();
    }

    protected override void UnbindGeneratedControls()
    {
        Bindings?.StopTracking();
    }

    protected override void OnUnloaded()
    {
        Microsoft.UI.Xaml.Media.CompositionTarget.Rendering -= CompositionTarget_Rendering;
    }

    private void PlayCreditsButton_Click(object sender, RoutedEventArgs e)
    {
        CreditsTransform?.Y = 8000; // Move off-screen to prevent flash on next open
        CrtOverlay.Visibility = Visibility.Visible;
        CrtTurnOnStoryboard.Begin();
    }

    private void CloseCreditsButton_Click(object sender, RoutedEventArgs e)
    {
        CrtTurnOffStoryboard.Begin();
    }

    private void CrtTurnOnStoryboard_Completed(object sender, object e)
    {
        _creditsInitialized = false;
        Microsoft.UI.Xaml.Media.CompositionTarget.Rendering += CompositionTarget_Rendering;
    }

    private void CrtTurnOffStoryboard_Completed(object sender, object e)
    {
        Microsoft.UI.Xaml.Media.CompositionTarget.Rendering -= CompositionTarget_Rendering;
        CrtOverlay.Visibility = Visibility.Collapsed;
    }

    private void CompositionTarget_Rendering(object sender, object e)
    {
        if (CreditsScrollViewer == null || CreditsPanel == null) return;

        double containerHeight = CreditsScrollViewer.ActualHeight;
        double panelHeight = CreditsPanel.ActualHeight;

        if (containerHeight == 0 || panelHeight == 0) return;

        if (!_creditsInitialized)
        {
            _creditsOffset = containerHeight;
            _creditsInitialized = true;
        }

        if (!_isCreditsHovered)
        {
            _creditsOffset -= 0.8; // Vertical scroll speed
            double targetOffset = (containerHeight / 2) - panelHeight + 250;
            if (_creditsOffset <= targetOffset)
            {
                _creditsOffset = targetOffset; // Stop rolling
            }
            CreditsTransform?.Y = _creditsOffset;
        }
    }

    private void Credits_PointerEntered(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e) => _isCreditsHovered = true;
    private void Credits_PointerExited(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e) => _isCreditsHovered = false;

    private void AlipayWeChatPayButton_Click(object sender, RoutedEventArgs e)
    {
        AlipayWeChatPayFlyout.ShowAt(AlipayWeChatPayButton);
    }

    private void QQGroupButton_Click(object sender, RoutedEventArgs e)
    {
        QQGroupFlyout.ShowAt(QQGroupButton);
    }

    private async void ImportSettingsButton_Click(object sender, RoutedEventArgs e)
    {
        var localizationService = Ioc.Default.GetRequiredService<ILocalizationService>();
        var confirmed = await ConfirmDialogHelper.ShowConfirmAsync(
            XamlRoot,
            localizationService.GetLocalizedString("ImportSettingsConfirmTitle"),
            localizationService.GetLocalizedString("ImportSettingsConfirmDescription"));
        if (!confirmed) return;

        ViewModel.ImportSettingsCommand.Execute(null);
    }

    private async void ClearCacheButton_Click(object sender, RoutedEventArgs e)
    {
        var localizationService = Ioc.Default.GetRequiredService<ILocalizationService>();
        var confirmed = await ConfirmDialogHelper.ShowConfirmAsync(
            XamlRoot,
            localizationService.GetLocalizedString("ClearCacheConfirmTitle"),
            localizationService.GetLocalizedString("ClearCacheConfirmDescription"));
        if (!confirmed) return;

        ViewModel.ClearCacheFilesCommand.Execute(null);
    }
}