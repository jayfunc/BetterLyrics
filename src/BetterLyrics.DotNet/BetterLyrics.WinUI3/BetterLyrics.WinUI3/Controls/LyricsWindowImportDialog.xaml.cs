using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Settings;
using BetterLyrics.Core.Serialization;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace BetterLyrics.WinUI3.Controls;

public sealed partial class LyricsWindowImportDialog : ContentDialog
{
    private readonly ILocalizationService _localizationService =
        Ioc.Default.GetRequiredService<ILocalizationService>();

    private readonly IFilePickerProvider _filePickerProvider =
        Ioc.Default.GetRequiredService<IFilePickerProvider>();

    private string? _layoutFilePath;
    private LayoutProfile? _importedLayoutFile;

    public LyricsWindowImportDialog(IReadOnlyList<LayoutProfile> layoutProfiles)
    {
        InitializeComponent();

        Title = _localizationService.GetLocalizedString("LyricsWindowImportDialogTitle");
        PrimaryButtonText = _localizationService.GetLocalizedString("SettingsPageImport/Content");
        CloseButtonText = _localizationService.GetLocalizedString("Cancel");

        LayoutComboBox.ItemsSource = layoutProfiles;
        if (layoutProfiles.Count > 0) LayoutComboBox.SelectedIndex = 0;

        IsPrimaryButtonEnabled = false;
        UpdatePreview();
    }

    public LyricsWindowStatus? ImportedMode { get; private set; }

    public LayoutProfile? ImportedLayoutFile => _layoutFilePath != null ? _importedLayoutFile : null;

    public LayoutProfile? SelectedExistingLayout { get; private set; }

    private void Dialog_PrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        if (ImportedMode == null)
        {
            args.Cancel = true;
            return;
        }

        SelectedExistingLayout = _layoutFilePath == null ? LayoutComboBox.SelectedItem as LayoutProfile : null;
    }

    private async void ModePickButton_Click(object sender, RoutedEventArgs e)
    {
        var (_, filePath) = await _filePickerProvider.PickSingleFileAsync([".json"], WindowType.SettingsWindow);
        if (filePath != null) await LoadModeFileAsync(filePath);
    }

    private async void LayoutPickButton_Click(object sender, RoutedEventArgs e)
    {
        var (_, filePath) = await _filePickerProvider.PickSingleFileAsync([".json"], WindowType.SettingsWindow);
        if (filePath != null) await LoadLayoutFileAsync(filePath);
    }

    private void ModeClearButton_Click(object sender, RoutedEventArgs e)
    {
        ImportedMode = null;
        ModePickButton.Visibility = Visibility.Visible;
        ModeFileState.Visibility = Visibility.Collapsed;
        ModeErrorText.Visibility = Visibility.Collapsed;
        UpdatePreview();
        UpdatePrimaryButtonState();
    }

    private void LayoutClearButton_Click(object sender, RoutedEventArgs e)
    {
        _layoutFilePath = null;
        _importedLayoutFile = null;
        LayoutExistingState.Visibility = Visibility.Visible;
        LayoutFileState.Visibility = Visibility.Collapsed;
        LayoutErrorText.Visibility = Visibility.Collapsed;
        UpdatePreview();
        UpdatePrimaryButtonState();
    }

    private void LayoutComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdatePreview();
    }

    private void ModeDropZone_DragEnter(object sender, DragEventArgs e) => UpdateDragFeedback(ModeDropZone, e);

    private void ModeDropZone_DragOver(object sender, DragEventArgs e) => UpdateDragFeedback(ModeDropZone, e);

    private void ModeDropZone_DragLeave(object sender, DragEventArgs e) => ResetDragFeedback(ModeDropZone);

    private async void ModeDropZone_Drop(object sender, DragEventArgs e)
    {
        ResetDragFeedback(ModeDropZone);
        var filePath = await GetDroppedFilePathAsync(e);
        if (filePath == null) return;

        e.Handled = true;
        await LoadModeFileAsync(filePath);
    }

    private void LayoutDropZone_DragEnter(object sender, DragEventArgs e) => UpdateDragFeedback(LayoutDropZone, e);

    private void LayoutDropZone_DragOver(object sender, DragEventArgs e) => UpdateDragFeedback(LayoutDropZone, e);

    private void LayoutDropZone_DragLeave(object sender, DragEventArgs e) => ResetDragFeedback(LayoutDropZone);

    private async void LayoutDropZone_Drop(object sender, DragEventArgs e)
    {
        ResetDragFeedback(LayoutDropZone);
        var filePath = await GetDroppedFilePathAsync(e);
        if (filePath == null) return;

        e.Handled = true;
        await LoadLayoutFileAsync(filePath);
    }

    private static void UpdateDragFeedback(Border dropZone, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            e.AcceptedOperation = DataPackageOperation.None;
            return;
        }

        e.AcceptedOperation = DataPackageOperation.Copy;
        e.DragUIOverride.IsCaptionVisible = false;
        dropZone.BorderBrush = (Brush)Application.Current.Resources["AccentFillColorDefaultBrush"];
    }

    private static void ResetDragFeedback(Border dropZone)
    {
        dropZone.BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"];
    }

    private static async Task<string?> GetDroppedFilePathAsync(DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return null;

        var items = await e.DataView.GetStorageItemsAsync();
        return items.OfType<StorageFile>().FirstOrDefault()?.Path;
    }

    private async Task LoadModeFileAsync(string filePath)
    {
        var json = await ReadJsonFileAsync(filePath);
        LyricsWindowStatus? status = null;
        var valid = json != null && TryParseMode(json, out status);
        ImportedMode = valid ? status : null;

        ModeFileNameText.Text = Path.GetFileName(filePath);
        ModePickButton.Visibility = Visibility.Collapsed;
        ModeFileState.Visibility = Visibility.Visible;
        ModeErrorText.Visibility = valid ? Visibility.Collapsed : Visibility.Visible;

        UpdatePreview();
        UpdatePrimaryButtonState();
    }

    private async Task LoadLayoutFileAsync(string filePath)
    {
        var json = await ReadJsonFileAsync(filePath);
        LayoutProfile? layout = null;
        var valid = json != null && TryParseLayout(json, out layout);
        _layoutFilePath = filePath;
        _importedLayoutFile = valid ? layout : null;

        LayoutFileNameText.Text = Path.GetFileName(filePath);
        LayoutExistingState.Visibility = Visibility.Collapsed;
        LayoutFileState.Visibility = Visibility.Visible;
        LayoutErrorText.Visibility = valid ? Visibility.Collapsed : Visibility.Visible;

        UpdatePreview();
        UpdatePrimaryButtonState();
    }

    private static async Task<string?> ReadJsonFileAsync(string filePath)
    {
        try
        {
            return await File.ReadAllTextAsync(filePath);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static bool TryParseMode(string json, out LyricsWindowStatus? status)
    {
        status = null;

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty(nameof(LyricsWindowStatus.WindowBounds), out _))
                return false;

            status = JsonSerializer.Deserialize(json, SourceGenerationContext.Default.LyricsWindowStatus);
            return status != null;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool TryParseLayout(string json, out LayoutProfile? layout)
    {
        layout = null;

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty(nameof(LayoutProfile.RowDefinitions), out _) ||
                !document.RootElement.TryGetProperty(nameof(LayoutProfile.ColumnDefinitions), out _) ||
                !document.RootElement.TryGetProperty(nameof(LayoutProfile.Placements), out _))
                return false;

            layout = JsonSerializer.Deserialize(json, SourceGenerationContext.Default.LayoutProfile);
            return layout != null;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void UpdatePreview()
    {
        var isFileMode = _layoutFilePath != null;
        var layout = isFileMode
            ? _importedLayoutFile
            : LayoutComboBox.SelectedItem as LayoutProfile;

        var activePreview = isFileMode ? LayoutFilePreview : ExistingLayoutPreview;
        var inactivePreview = isFileMode ? ExistingLayoutPreview : LayoutFilePreview;

        inactivePreview.Visibility = Visibility.Collapsed;

        if (layout == null)
        {
            activePreview.Visibility = Visibility.Collapsed;
            activePreview.LayoutProfile = null!;
            return;
        }

        activePreview.TargetBounds = ImportedMode is { } mode ? mode.WindowBounds : null!;
        activePreview.LayoutProfile = layout;
        activePreview.Visibility = Visibility.Visible;
    }

    private void UpdatePrimaryButtonState()
    {
        IsPrimaryButtonEnabled = ImportedMode != null && (_layoutFilePath == null || _importedLayoutFile != null);
    }
}
