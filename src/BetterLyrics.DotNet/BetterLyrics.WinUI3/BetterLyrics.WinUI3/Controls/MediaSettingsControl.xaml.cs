using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Models.Settings;
using BetterLyrics.Core.ViewModels;
using BetterLyrics.WinUI3.Helpers;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace BetterLyrics.WinUI3.Controls;

public sealed partial class MediaSettingsControl : BaseUserControl
{
    public MediaSettingsControlViewModel ViewModel => (MediaSettingsControlViewModel)DataContext;

    public MediaSettingsControl()
    {
        InitializeComponent();
        DataContext = Ioc.Default.GetRequiredService<MediaSettingsControlViewModel>();
    }

    protected override void BindGeneratedControls()
    {
        Bindings?.Update();
    }

    protected override void UnbindGeneratedControls()
    {
        Bindings?.StopTracking();
    }

    private async void SettingsPageRemovePathButton_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not MediaFolder folder) return;

        var localizationService = Ioc.Default.GetRequiredService<ILocalizationService>();
        var confirmed = await ConfirmDialogHelper.ShowConfirmAsync(
            XamlRoot,
            localizationService.GetLocalizedString("RemoveFolderConfirmTitle"),
            string.Format(
                localizationService.GetLocalizedString("RemoveFolderConfirmDescription"),
                string.IsNullOrWhiteSpace(folder.Name) ? folder.ConnectionSummary : folder.Name));
        if (!confirmed) return;

        ViewModel.RemoveFolder(folder);
    }

    private void ForceSyncButton_Click(object sender, RoutedEventArgs e)
    {
        var folder = (MediaFolder)((FrameworkElement)sender).DataContext;
        ViewModel.SyncFolder(folder, true);
    }

    private void SyncNowButton_Click(SplitButton sender, SplitButtonClickEventArgs args)
    {
        var folder = (MediaFolder)sender.DataContext;
        ViewModel.SyncFolder(folder, false);
    }
}