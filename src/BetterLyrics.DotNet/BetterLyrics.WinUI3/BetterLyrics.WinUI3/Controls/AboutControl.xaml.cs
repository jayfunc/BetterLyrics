using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.ViewModels;
using BetterLyrics.WinUI3.Helpers;
using BetterLyrics.WinUI3.Models;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace BetterLyrics.WinUI3.Controls;

public sealed partial class AboutControl : BaseUserControl
{
    private double _creditsOffset = 0;
    private bool _isCreditsHovered = false;
    private bool _creditsInitialized = false;

    private readonly ILocalizationService _localizationService =
        Ioc.Default.GetRequiredService<ILocalizationService>();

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

    private async void CrashDumpActionButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag } button) return;
        var enabled = string.Equals(tag, "enable", StringComparison.Ordinal);

        button.IsEnabled = false;
        try
        {
            await ViewModel.SetCrashDumpCollectionEnabledAsync(enabled);
        }
        finally
        {
            button.IsEnabled = true;
        }
    }

    private async void OpenSourceLicensesButton_Click(object sender, RoutedEventArgs e)
    {
        var document = TryLoadThirdPartyNotices();
        if (document is null || document.Packages.Count == 0)
        {
            await ShowPlainTextLicensesAsync();
            return;
        }

        var picker = new ComboBox
        {
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        picker.Items.Add(new ComboBoxItem
        {
            Content = $"{_localizationService.GetLocalizedString("AboutControlLicensesPackages")} ({document.Packages.Count})"
        });
        foreach (var section in document.Sections)
            picker.Items.Add(new ComboBoxItem { Content = section.Title, Tag = section });
        picker.SelectedIndex = 0;

        if (Resources["ThirdPartyPackageTemplate"] is not DataTemplate packageTemplate)
        {
            await ShowPlainTextLicensesAsync();
            return;
        }

        var packagesView = new ListView
        {
            ItemsSource = document.Packages,
            ItemTemplate = packageTemplate,
            SelectionMode = ListViewSelectionMode.None,
            IsItemClickEnabled = false
        };

        var licenseText = new TextBlock
        {
            IsTextSelectionEnabled = true,
            TextWrapping = TextWrapping.Wrap,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 12
        };

        var licenseView = new ScrollViewer
        {
            Padding = new Thickness(8),
            Visibility = Visibility.Collapsed,
            Content = licenseText
        };

        var host = new Grid();
        host.Children.Add(packagesView);
        host.Children.Add(licenseView);

        picker.SelectionChanged += (_, _) =>
        {
            if (picker.SelectedItem is not ComboBoxItem { Tag: ThirdPartyLicenseSection section })
            {
                packagesView.Visibility = Visibility.Visible;
                licenseView.Visibility = Visibility.Collapsed;
                return;
            }

            licenseText.Text = section.Text;
            packagesView.Visibility = Visibility.Collapsed;
            licenseView.Visibility = Visibility.Visible;
            licenseView.ChangeView(null, 0, null);
        };

        var layout = new Grid { Height = 440, RowSpacing = 8 };
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(picker, 0);
        Grid.SetRow(host, 1);
        layout.Children.Add(picker);
        layout.Children.Add(host);

        var dialog = new ContentDialog
        {
            Title = _localizationService.GetLocalizedString("AboutControlOpenSource/Header"),
            Content = layout,
            CloseButtonText = _localizationService.GetLocalizedString("Close") ?? string.Empty,
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };

        await dialog.ShowAsync();
    }

    private async Task ShowPlainTextLicensesAsync()
    {
        var viewer = new ScrollViewer
        {
            Height = 480,
            Padding = new Thickness(8),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollMode = ScrollMode.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollMode = ScrollMode.Auto,
            Content = new TextBlock
            {
                Text = ReadBundledLicenses(),
                IsTextSelectionEnabled = true,
                TextWrapping = TextWrapping.Wrap,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 12
            }
        };

        var dialog = new ContentDialog
        {
            Title = _localizationService.GetLocalizedString("AboutControlOpenSource/Header"),
            Content = viewer,
            CloseButtonText = _localizationService.GetLocalizedString("Close") ?? string.Empty,
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };

        await dialog.ShowAsync();
    }

    private static ThirdPartyNoticesDocument? TryLoadThirdPartyNotices()
    {
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "THIRD-PARTY-NOTICES.json");
            if (!File.Exists(path)) return null;

            return JsonSerializer.Deserialize<ThirdPartyNoticesDocument>(
                File.ReadAllText(path),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private string ReadBundledLicenses()
    {
        var baseDirectory = AppContext.BaseDirectory;
        var license = ReadTextFile(Path.Combine(baseDirectory, "LICENSE"));
        var notices = ReadTextFile(Path.Combine(baseDirectory, "THIRD-PARTY-NOTICES.md"));

        if (license is null && notices is null)
            return _localizationService.GetLocalizedString("AboutControlOpenSourceMissing");

        var builder = new StringBuilder();
        if (license is not null) builder.AppendLine(license.TrimEnd());
        if (notices is not null)
        {
            if (builder.Length > 0) builder.AppendLine().AppendLine(new string('-', 60)).AppendLine();
            builder.Append(notices.TrimEnd());
        }

        return builder.ToString();
    }

    private static string? ReadTextFile(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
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