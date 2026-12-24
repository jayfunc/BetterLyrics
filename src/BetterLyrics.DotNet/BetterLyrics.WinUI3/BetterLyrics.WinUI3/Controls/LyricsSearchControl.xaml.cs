using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Extensions;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Helpers.Lyrics;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Models.Entities;
using BetterLyrics.Core.Models.Lyrics;
using BetterLyrics.Core.ViewModels;
using BetterLyrics.WinUI3.Converters;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Linq;
using System.Threading.Tasks;
using Windows.Storage;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace BetterLyrics.WinUI3.Controls;

public sealed partial class LyricsSearchControl : BaseUserControl
{
    private readonly IGlobalToastProvider _globalToastProvider = Ioc.Default.GetRequiredService<IGlobalToastProvider>();
    private readonly ILocalizationService _localizationService = Ioc.Default.GetRequiredService<ILocalizationService>();

    public LyricsSearchControlViewModel ViewModel => (LyricsSearchControlViewModel)DataContext;

    public LyricsSearchControl()
    {
        InitializeComponent();
        DataContext = Ioc.Default.GetRequiredService<LyricsSearchControlViewModel>();
    }

    protected override void OnLoaded()
    {
        base.OnLoaded();
        ViewModel.RefreshLyricsSourceMode();
        ViewModel.RefreshActiveLyricsPreview();
    }

    protected override void BindGeneratedControls()
    {
        Bindings?.Update();
    }

    protected override void UnbindGeneratedControls()
    {
        Bindings.StopTracking();
    }

    private void ConvertRomajiToKanji(TextBox textBox)
    {
        var selectedText = textBox.SelectedText;
        var selectionStart = textBox.SelectionStart;
        var selectionLength = textBox.SelectionLength;

        var kanji = LanguageHelper.ConvertRomajiToKanji(selectedText);

        textBox.Text = textBox.Text.Remove(selectionStart, selectionLength).Insert(selectionStart, kanji);
        textBox.SelectionStart = selectionStart;
        textBox.SelectionLength = kanji.Length;
    }

    private void PlayLyricsLineButton_Click(object sender, RoutedEventArgs e)
    {
        var lyricsLine = (LyricsLine)((Button)sender).DataContext;
        ViewModel.PlayLyricsLine(lyricsLine);
    }

    private void RetrySearchButton_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is LyricsCacheItem item)
            ViewModel.RetrySearchForProvider(item.Provider);
    }

    private void StopProviderSearchButton_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is LyricsCacheItem item)
            ViewModel.StopSearchForProvider(item.Provider);
    }

    private void ConvertMappedAlbumToKanjiButton_Click(object sender, RoutedEventArgs e)
    {
        ConvertRomajiToKanji(MappedAlbumTextBox);
    }

    private void ConvertMappedArtistToKanjiButton_Click(object sender, RoutedEventArgs e)
    {
        ConvertRomajiToKanji(MappedArtistTextBox);
    }

    private void ConvertMappedTitleToKanjiButton_Click(object sender, RoutedEventArgs e)
    {
        ConvertRomajiToKanji(MappedTitleTextBox);
    }

    public static InfoTagTheme GetInfoTagTheme(bool isIntrinsic)
    {
        return isIntrinsic ? InfoTagTheme.Accent : InfoTagTheme.Default;
    }

    private async Task SaveLyricsAsync(LyricsFormat lyricsFormat)
    {
        var selectedResult = ViewModel.SelectedLyricsSearchResult;
        var lyricsSearchResult = selectedResult ?? ViewModel.GsmtcService.CurrentLyricsSearchResult;
        if (lyricsSearchResult == null) return;

        var lyricsData = selectedResult != null
            ? (selectedResult.IsFound ? selectedResult.LyricsDataArr?.FirstOrDefault() : null)
            : ViewModel.GsmtcService.CurrentLyricsData;
        if (lyricsData == null) return;

        var sourceName = LyricsProviderToDisplayNameConverter.GetDisplayName(lyricsSearchResult.Provider);

        var contentToWrite = LyricsConverter.Convert(
            lyricsData,
            lyricsSearchResult.Title,
            lyricsSearchResult.Artist,
            lyricsSearchResult.Album,
            lyricsSearchResult.Duration,
            ViewModel.AppSettings.LyricsSaveConfig,
            lyricsFormat,
            sourceName);

        if (contentToWrite == null) return;

        var ext = lyricsFormat.ToFileExtension();
        var pattern = ViewModel.AppSettings.LyricsSaveConfig.FileNamePattern;
        if (string.IsNullOrWhiteSpace(pattern)) pattern = "{Artist} - {Title}";

        var name = pattern
            .Replace("{Artist}", lyricsSearchResult.Artist ?? string.Empty)
            .Replace("{Title}", lyricsSearchResult.Title ?? string.Empty)
            .Replace("{Album}", lyricsSearchResult.Album ?? string.Empty)
            .Trim();

        var safeTitle = FileHelper.SanitizeFileName(name);
        var fileName = $"{safeTitle}{ext}";

        var folderPath = ViewModel.AppSettings.LyricsSaveConfig.SaveLocation;

        try
        {
            var folder = await StorageFolder.GetFolderFromPathAsync(folderPath);
            var storageFile = await folder.CreateFileAsync(fileName, CreationCollisionOption.GenerateUniqueName);
            await FileIO.WriteTextAsync(storageFile, contentToWrite);

            _globalToastProvider.Show(
                "LyricsSaveToastTitle",
                string.Format(
                    _localizationService.GetLocalizedString("LyricsSaveToastMessage"),
                    sourceName,
                    storageFile.Path),
                MessageSeverity.Success);
        }
        catch (Exception ex)
        {
            _globalToastProvider.Show("LyricsSaveFailed", ex.Message, MessageSeverity.Error);
        }
    }

    private async void SaveLyricsAsLrcMenuFlyoutItem_Click(object sender, RoutedEventArgs e)
    {
        await SaveLyricsAsync(LyricsFormat.Lrc);
    }

    private async void SaveLyricsAsTtmlMenuFlyoutItem_Click(object sender, RoutedEventArgs e)
    {
        await SaveLyricsAsync(LyricsFormat.Ttml);
    }
}