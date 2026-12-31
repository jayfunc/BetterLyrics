using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Models.Settings;
using BetterLyrics.Core.ViewModels;
using BetterLyrics.WinUI3.Helpers;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Collections.Specialized;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace BetterLyrics.WinUI3.Controls;

public sealed partial class MediaSettingsControl : BaseUserControl
{
    private readonly string _fullFooterHint;
    private readonly string _ruleOnlyFooterHint;

    public MediaSettingsControlViewModel ViewModel => (MediaSettingsControlViewModel)DataContext;

    public MediaSettingsControl()
    {
        InitializeComponent();
        DataContext = Ioc.Default.GetRequiredService<MediaSettingsControlViewModel>();

        var localizationService = Ioc.Default.GetRequiredService<ILocalizationService>();
        PageHeader.Title = localizationService.GetLocalizedString("SettingsPageMusicLib/Header");
        PageHeader.Description = localizationService.GetLocalizedString("SettingsPageMusicLib/Description");
        _fullFooterHint = localizationService.GetLocalizedString("SettingsPageRemoveInfo/Title");
        _ruleOnlyFooterHint = localizationService.GetLocalizedString("SettingsPageFileNamePatternChangeHintInfoBar/Message");
        UpdateFooterHint();
    }

    protected override void OnLoaded()
    {
        ViewModel.AppSettings.LocalMediaFolders.CollectionChanged += LocalMediaFolders_CollectionChanged;
        UpdateFooterHint();
    }

    protected override void OnUnloaded()
    {
        ViewModel.AppSettings.LocalMediaFolders.CollectionChanged -= LocalMediaFolders_CollectionChanged;
    }

    private void LocalMediaFolders_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        UpdateFooterHint();
    }

    private void UpdateFooterHint()
    {
        var hasFolders = ViewModel.AppSettings.LocalMediaFolders.Count > 0;
        FooterHintTextBlock.Text = hasFolders ? _fullFooterHint : _ruleOnlyFooterHint;
        EmptyStatePanel.Visibility = hasFolders ? Visibility.Collapsed : Visibility.Visible;
    }

    private void AddLocalFolderButton_Click(SplitButton sender, SplitButtonClickEventArgs args)
    {
        ViewModel.AddMediaSourceCommand.Execute("Local");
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
        if ((sender as FrameworkElement)?.DataContext is not MediaFolder folder)
        {
            return;
        }

        var localizationService = Ioc.Default.GetRequiredService<ILocalizationService>();
        var confirmed = await ConfirmDialogHelper.ShowConfirmAsync(
            XamlRoot,
            localizationService.GetLocalizedString("RemoveFolderConfirmTitle"),
            string.Format(
                localizationService.GetLocalizedString("RemoveFolderConfirmDescription"),
                string.IsNullOrWhiteSpace(folder.Name) ? folder.ConnectionSummary : folder.Name));
        if (!confirmed)
        {
            return;
        }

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