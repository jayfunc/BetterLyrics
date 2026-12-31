using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Settings;
using BetterLyrics.Core.ViewModels;
using BetterLyrics.WinUI3.Helpers;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace BetterLyrics.WinUI3.Controls;

public sealed partial class PlaybackSettingsControl : BaseUserControl
{
    private readonly IGlobalToastProvider _globalToastProvider = Ioc.Default.GetRequiredService<IGlobalToastProvider>();
    private readonly IFilePickerProvider _filePickerProvider = Ioc.Default.GetRequiredService<IFilePickerProvider>();
    private readonly IProgramProvider _programProvider = Ioc.Default.GetRequiredService<IProgramProvider>();

    public PlaybackSettingsControlViewModel ViewModel => (PlaybackSettingsControlViewModel)DataContext;

    public PlaybackSettingsControl()
    {
        InitializeComponent();
        DataContext = Ioc.Default.GetRequiredService<PlaybackSettingsControlViewModel>();
    }

    protected override void BindGeneratedControls()
    {
        Bindings?.Update();
    }

    protected override void UnbindGeneratedControls()
    {
        Bindings?.StopTracking();
    }

    private void AlbumArtSearchProvidersListView_DragItemsCompleted(ListViewBase sender,
        DragItemsCompletedEventArgs args)
    {
        ViewModel.SelectedMediaSourceProvider?.AlbumArtSearchProvidersInfo?.Refresh();
    }

    private void LyricsSearchProvidersListView_DragItemsCompleted(ListViewBase sender,
        DragItemsCompletedEventArgs args)
    {
        ViewModel.SelectedMediaSourceProvider?.LyricsSearchProvidersInfo?.Refresh();
    }

    private void MediaSourceProvidersListView_DragItemsCompleted(ListViewBase sender,
        DragItemsCompletedEventArgs args)
    {
        ViewModel.AppSettings.MediaSourceProvidersInfo?.Refresh();
    }

    private void ConfigButton_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.ShowConfigPanelCommand.Execute((MediaSourceProviderInfo)((Button)sender).DataContext);
    }

    public void ShowCurrentConfigPanel()
    {
        ViewModel.ShowConfigPanelCommand.Execute(ViewModel.GsmtcService.CurrentMediaSourceProviderInfo);
    }

    private void ConfigPathBreadcrumbBar_ItemClicked(BreadcrumbBar sender, BreadcrumbBarItemClickedEventArgs args)
    {
        if (args.Item is PlaybackSourceConfigPathItem { IsProvider: true } && ViewModel.IsConfigSubPage)
        {
            ViewModel.NavigateBackCommand.Execute(null);
        }
    }

    private async void AddCustomRule_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new MediaFieldRuleEditorDialog(ViewModel) { XamlRoot = XamlRoot };
        await dialog.ShowAsync();
    }

    private async void EditRule_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not MediaFieldRuleItemViewModel item)
        {
            return;
        }

        var dialog = new MediaFieldRuleEditorDialog(ViewModel, item.Rule) { XamlRoot = XamlRoot };
        await dialog.ShowAsync();
    }

    private void DeleteRule_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not MediaFieldRuleItemViewModel item)
        {
            return;
        }

        ViewModel.RemoveFieldCorrectionRule(item);
    }

    private void SnippetListView_ItemClick(object sender, ItemClickEventArgs e)
    {
        InsertSnippetButton.Flyout?.Hide();

        if (e.ClickedItem is MediaFieldCorrectionSnippetItemViewModel snippet)
        {
            ViewModel.AddFieldCorrectionSnippet(snippet);
        }
    }

    private void RuleSearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        LocateRule(sender.Text, 0);
    }

    private void RuleSearchBox_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        var items = ViewModel.FieldCorrectionRules;
        var current = FieldCorrectionRulesListView.SelectedItem is MediaFieldRuleItemViewModel selected
            ? items.IndexOf(selected)
            : -1;

        LocateRule(sender.Text, current + 1);
    }

    private void LocateRule(string? query, int startIndex)
    {
        var items = ViewModel.FieldCorrectionRules;

        if (string.IsNullOrWhiteSpace(query) || items.Count == 0)
        {
            FieldCorrectionRulesListView.SelectedItem = null;
            return;
        }

        for (var offset = 0; offset < items.Count; offset++)
        {
            var index = (startIndex + offset) % items.Count;
            var item = items[index];

            if (item.Rule.Pattern.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                item.Rule.Replacement.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                FieldCorrectionRulesListView.SelectedItem = item;
                FieldCorrectionRulesListView.ScrollIntoView(item);
                return;
            }
        }

        FieldCorrectionRulesListView.SelectedItem = null;
    }

    private void FieldCorrectionRulesListView_DragItemsCompleted(ListViewBase sender,
        DragItemsCompletedEventArgs args)
    {
        ViewModel.PersistFieldCorrectionRuleOrder();
    }

    private async void ImportRules_Click(object sender, RoutedEventArgs e)
    {
        var localizationService = Ioc.Default.GetRequiredService<ILocalizationService>();
        var confirmed = await ConfirmDialogHelper.ShowConfirmAsync(
            XamlRoot,
            localizationService.GetLocalizedString("MediaFieldCorrectionImportConfirmTitle"),
            localizationService.GetLocalizedString("MediaFieldCorrectionImportConfirmDescription"));
        if (!confirmed)
        {
            return;
        }

        ViewModel.ImportFieldCorrectionRulesCommand.Execute(null);
    }

    private void ExportRules_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.ExportFieldCorrectionRulesCommand.Execute(null);
    }

    private async void ResetRules_Click(object sender, RoutedEventArgs e)
    {
        var localizationService = Ioc.Default.GetRequiredService<ILocalizationService>();
        var confirmed = await ConfirmDialogHelper.ShowConfirmAsync(
            XamlRoot,
            localizationService.GetLocalizedString("MediaFieldCorrectionResetConfirmTitle"),
            localizationService.GetLocalizedString("MediaFieldCorrectionResetConfirmDescription"));
        if (!confirmed)
        {
            return;
        }

        ViewModel.ResetFieldCorrectionRules();
    }

    private async void ClearRules_Click(object sender, RoutedEventArgs e)
    {
        var localizationService = Ioc.Default.GetRequiredService<ILocalizationService>();
        var confirmed = await ConfirmDialogHelper.ShowConfirmAsync(
            XamlRoot,
            localizationService.GetLocalizedString("MediaFieldCorrectionClearConfirmTitle"),
            localizationService.GetLocalizedString("MediaFieldCorrectionClearConfirmDescription"));
        if (!confirmed)
        {
            return;
        }

        ViewModel.ClearFieldCorrectionRules();
    }

    private async void ImportMemoryReaderConfigButton_Click(object sender, RoutedEventArgs e)
    {
        var provider = ViewModel.SelectedMediaSourceProvider;
        if (provider == null)
        {
            return;
        }

        var localizationService = Ioc.Default.GetRequiredService<ILocalizationService>();
        var displayName = await _programProvider.GetDisplayNameByAumidAsync(provider.Provider) ?? provider.Provider;
        var confirmed = await ConfirmDialogHelper.ShowConfirmAsync(
            XamlRoot,
            localizationService.GetLocalizedString("MemoryReaderConfigImportConfirmTitle"),
            string.Format(
                localizationService.GetLocalizedString("MemoryReaderConfigImportConfirmDescription"),
                displayName));
        if (!confirmed)
        {
            return;
        }

        ViewModel.ImportMemoryReaderConfigCommand.Execute(null);
    }

    private async void SyncAlbumArtSearchProvidersToAllButton_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedMediaSourceProvider == null)
        {
            return;
        }

        var localizationService = Ioc.Default.GetRequiredService<ILocalizationService>();
        var confirmed = await ConfirmDialogHelper.ShowConfirmAsync(
            XamlRoot,
            localizationService.GetLocalizedString("AlbumArtSearchProvidersSyncConfirmTitle"),
            localizationService.GetLocalizedString("AlbumArtSearchProvidersSyncConfirmDescription"));
        if (!confirmed)
        {
            return;
        }

        ViewModel.SyncAlbumArtSearchProvidersToAllCommand.Execute(null);
        _globalToastProvider.Show("ToastAlbumArtProvidersSynced", null, MessageSeverity.Success);
    }

    private async void SyncLyricsSearchProvidersToAllButton_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedMediaSourceProvider == null)
        {
            return;
        }

        var localizationService = Ioc.Default.GetRequiredService<ILocalizationService>();
        var confirmed = await ConfirmDialogHelper.ShowConfirmAsync(
            XamlRoot,
            localizationService.GetLocalizedString("LyricsSearchProvidersSyncConfirmTitle"),
            localizationService.GetLocalizedString("LyricsSearchProvidersSyncConfirmDescription"));
        if (!confirmed)
        {
            return;
        }

        ViewModel.SyncLyricsSearchProvidersToAllCommand.Execute(null);
        _globalToastProvider.Show("ToastLyricsProvidersSynced", null, MessageSeverity.Success);
    }

    private async void DeleteButton_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not MediaSourceProviderInfo data)
        {
            return;
        }

        var displayName = await _programProvider.GetDisplayNameByAumidAsync(data.Provider) ?? data.Provider;
        if (!await ConfirmDialogHelper.ShowDeleteConfirmAsync(XamlRoot, displayName))
        {
            return;
        }

        ViewModel.AppSettings.MediaSourceProvidersInfo.Remove(data);
    }

    private async void BrowseLyricsSaveLocationButton_Click(object sender, RoutedEventArgs e)
    {
        var (_, folderPath) = await _filePickerProvider.PickSingleFolderAsync(WindowType.SettingsWindow);
        if (folderPath == null)
        {
            return;
        }

        ViewModel.AppSettings.LyricsSaveConfig.SaveLocation = folderPath;
    }
}
