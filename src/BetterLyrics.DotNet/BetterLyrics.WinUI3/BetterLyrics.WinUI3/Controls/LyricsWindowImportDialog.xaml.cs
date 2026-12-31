using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Settings;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace BetterLyrics.WinUI3.Controls;

public sealed partial class LyricsWindowImportDialog : ContentDialog
{
    private static readonly string[] SupportedFileTypeFilter =
        [ModeBundleHelper.FileExtension, ".json", ".zip"];

    private readonly ILocalizationService _localizationService =
        Ioc.Default.GetRequiredService<ILocalizationService>();

    private readonly IFilePickerProvider _filePickerProvider =
        Ioc.Default.GetRequiredService<IFilePickerProvider>();

    private bool _isLayoutFileMode;
    private LayoutProfile? _importedLayoutFile;

    public LyricsWindowImportDialog(IReadOnlyList<LayoutProfile> layoutProfiles)
    {
        InitializeComponent();

        Title = _localizationService.GetLocalizedString("LyricsWindowImportDialogTitle");
        PrimaryButtonText = _localizationService.GetLocalizedString("SettingsPageImport/Content");
        CloseButtonText = _localizationService.GetLocalizedString("Cancel");

        LayoutComboBox.ItemsSource = layoutProfiles;
        if (layoutProfiles.Count > 0)
        {
            LayoutComboBox.SelectedIndex = 0;
        }

        IsPrimaryButtonEnabled = false;
        UpdatePreview();
    }

    public LyricsWindowStatus? ImportedMode { get; private set; }

    public LayoutProfile? ImportedLayoutFile => _isLayoutFileMode ? _importedLayoutFile : null;

    public LayoutProfile? SelectedExistingLayout { get; private set; }

    public Task LoadInitialFileAsync(string filePath) => LoadPickedFileAsync(filePath, false);

    private void Dialog_PrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        if (ImportedMode == null)
        {
            args.Cancel = true;
            return;
        }

        SelectedExistingLayout = _isLayoutFileMode ? null : LayoutComboBox.SelectedItem as LayoutProfile;
    }

    private async void ModePickButton_Click(object sender, RoutedEventArgs e)
    {
        var (_, filePath) = await _filePickerProvider.PickSingleFileAsync(
            SupportedFileTypeFilter, WindowType.SettingsWindow);
        if (filePath != null)
        {
            await LoadPickedFileAsync(filePath, false);
        }
    }

    private async void LayoutPickButton_Click(object sender, RoutedEventArgs e)
    {
        var (_, filePath) = await _filePickerProvider.PickSingleFileAsync(
            SupportedFileTypeFilter, WindowType.SettingsWindow);
        if (filePath != null)
        {
            await LoadPickedFileAsync(filePath, true);
        }
    }

    private void ModeClearButton_Click(object sender, RoutedEventArgs e)
    {
        ImportedMode = null;
        ModePickButton.Visibility = Visibility.Visible;
        ModeFileState.Visibility = Visibility.Collapsed;
        SetModeError(null);
        UpdatePreview();
        UpdatePrimaryButtonState();
    }

    private void LayoutClearButton_Click(object sender, RoutedEventArgs e)
    {
        _isLayoutFileMode = false;
        _importedLayoutFile = null;
        LayoutExistingState.Visibility = Visibility.Visible;
        LayoutFileState.Visibility = Visibility.Collapsed;
        SetLayoutError(null);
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
        if (filePath == null)
        {
            return;
        }

        e.Handled = true;
        await LoadPickedFileAsync(filePath, false);
    }

    private void LayoutDropZone_DragEnter(object sender, DragEventArgs e) => UpdateDragFeedback(LayoutDropZone, e);

    private void LayoutDropZone_DragOver(object sender, DragEventArgs e) => UpdateDragFeedback(LayoutDropZone, e);

    private void LayoutDropZone_DragLeave(object sender, DragEventArgs e) => ResetDragFeedback(LayoutDropZone);

    private async void LayoutDropZone_Drop(object sender, DragEventArgs e)
    {
        ResetDragFeedback(LayoutDropZone);
        var filePath = await GetDroppedFilePathAsync(e);
        if (filePath == null)
        {
            return;
        }

        e.Handled = true;
        await LoadPickedFileAsync(filePath, true);
    }

    private static void UpdateDragFeedback(Grid dropZone, DragEventArgs e)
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

    private static void ResetDragFeedback(Grid dropZone)
    {
        dropZone.ClearValue(Grid.BorderBrushProperty);
    }

    private static async Task<string?> GetDroppedFilePathAsync(DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            return null;
        }

        var items = await e.DataView.GetStorageItemsAsync();
        return items.OfType<StorageFile>().FirstOrDefault()?.Path;
    }

    private static bool IsArchiveFile(string filePath)
    {
        var extension = Path.GetExtension(filePath);
        if (extension.Equals(ModeBundleHelper.FileExtension, StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".zip", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        try
        {
            Span<byte> signature = stackalloc byte[2];
            using var stream = File.OpenRead(filePath);
            return stream.Read(signature) == 2 &&
                   signature[0] == (byte)'P' &&
                   signature[1] == (byte)'K';
        }
        catch (Exception)
        {
            return false;
        }
    }

    private async Task LoadPickedFileAsync(string filePath, bool fromLayoutZone)
    {
        if (IsArchiveFile(filePath))
        {
            await LoadBundleFileAsync(filePath, fromLayoutZone);
        }
        else if (fromLayoutZone)
        {
            await LoadLayoutFileAsync(filePath);
        }
        else
        {
            await LoadModeFileAsync(filePath);
        }
    }

    private async Task LoadModeFileAsync(string filePath)
    {
        var json = await ReadJsonFileAsync(filePath);
        LyricsWindowStatus? status = null;
        var valid = json != null && ModeBundleHelper.TryDeserializeMode(json, out status);
        ImportedMode = valid ? status : null;

        ModeFileNameText.Text = Path.GetFileName(filePath);
        ModePickButton.Visibility = Visibility.Collapsed;
        ModeFileState.Visibility = Visibility.Visible;
        SetModeError(valid ? null : "LyricsWindowImportDialogInvalidModeFile/Text");

        UpdatePreview();
        UpdatePrimaryButtonState();
    }

    private async Task LoadLayoutFileAsync(string filePath)
    {
        var json = await ReadJsonFileAsync(filePath);
        LayoutProfile? layout = null;
        var valid = json != null && ModeBundleHelper.TryDeserializeLayout(json, out layout);
        _isLayoutFileMode = true;
        _importedLayoutFile = valid ? layout : null;

        LayoutFileNameText.Text = Path.GetFileName(filePath);
        LayoutExistingState.Visibility = Visibility.Collapsed;
        LayoutFileState.Visibility = Visibility.Visible;
        SetLayoutError(valid ? null : "LyricsWindowImportDialogInvalidLayoutFile/Text");

        UpdatePreview();
        UpdatePrimaryButtonState();
    }

    private async Task LoadBundleFileAsync(string filePath, bool fromLayoutZone)
    {
        ModeBundleReadResult result;

        try
        {
            await using var stream = File.OpenRead(filePath);
            result = ModeBundleHelper.Read(stream);
        }
        catch (Exception)
        {
            result = new ModeBundleReadResult(ModeBundleReadStatus.InvalidPackage, null, null);
        }

        if (result.Status != ModeBundleReadStatus.Success || result.Mode == null)
        {
            var errorKey = result.Status == ModeBundleReadStatus.UnsupportedVersion
                ? "LyricsWindowImportDialogUnsupportedPackage/Text"
                : "LyricsWindowImportDialogInvalidPackage/Text";

            if (fromLayoutZone)
            {
                SetLayoutError(errorKey);
            }
            else
            {
                SetModeError(errorKey);
            }

            return;
        }

        SetModeError(null);
        SetLayoutError(null);

        ImportedMode = result.Mode;
        ModeFileNameText.Text = Path.GetFileName(filePath);
        ModePickButton.Visibility = Visibility.Collapsed;
        ModeFileState.Visibility = Visibility.Visible;

        if (result.Layout != null)
        {
            ApplyBundleLayout(result.Layout, Path.GetFileName(filePath));
        }

        UpdatePreview();
        UpdatePrimaryButtonState();
    }

    private void ApplyBundleLayout(LayoutProfile layout, string packageFileName)
    {
        if (layout.Mode != NowPlayingLayoutMode.Custom)
        {
            var systemProfile = LayoutComboBox.Items.OfType<LayoutProfile>()
                .FirstOrDefault(x => x.Mode == layout.Mode);

            if (systemProfile != null)
            {
                _isLayoutFileMode = false;
                _importedLayoutFile = null;
                LayoutExistingState.Visibility = Visibility.Visible;
                LayoutFileState.Visibility = Visibility.Collapsed;
                LayoutComboBox.SelectedItem = systemProfile;
                return;
            }

            layout.Mode = NowPlayingLayoutMode.Custom;
        }

        _isLayoutFileMode = true;
        _importedLayoutFile = layout;
        LayoutFileNameText.Text = string.IsNullOrWhiteSpace(layout.Name) ? packageFileName : layout.Name;
        LayoutExistingState.Visibility = Visibility.Collapsed;
        LayoutFileState.Visibility = Visibility.Visible;
    }

    private void SetModeError(string? key)
    {
        SetError(ModeErrorText, key);
    }

    private void SetLayoutError(string? key)
    {
        SetError(LayoutErrorText, key);
    }

    private void SetError(TextBlock textBlock, string? key)
    {
        if (key == null)
        {
            textBlock.Visibility = Visibility.Collapsed;
            return;
        }

        textBlock.Text = _localizationService.GetLocalizedString(key);
        textBlock.Visibility = Visibility.Visible;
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

    private void UpdatePreview()
    {
        var layout = _isLayoutFileMode
            ? _importedLayoutFile
            : LayoutComboBox.SelectedItem as LayoutProfile;

        var activePreview = _isLayoutFileMode ? LayoutFilePreview : ExistingLayoutPreview;
        var inactivePreview = _isLayoutFileMode ? ExistingLayoutPreview : LayoutFilePreview;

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
        IsPrimaryButtonEnabled = ImportedMode != null && (!_isLayoutFileMode || _importedLayoutFile != null);
    }
}
