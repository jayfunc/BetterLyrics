using BetterLyrics.Core.Constants;
using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Models.Lyrics;
using BetterLyrics.Core.ViewModels;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using File = System.IO.File;

namespace BetterLyrics.WinUI3.Views;

public sealed partial class LyricsSharePage : BasePage
{
    private readonly IGlobalToastProvider _globalToastProvider = Ioc.Default.GetRequiredService<IGlobalToastProvider>();

    private readonly ILauncherProvider _launcherProvider = Ioc.Default.GetRequiredService<ILauncherProvider>();

    public LyricsSharePageViewModel ViewModel => (LyricsSharePageViewModel)DataContext;

    public LyricsSharePage()
    {
        InitializeComponent();
        DataContext = Ioc.Default.GetRequiredService<LyricsSharePageViewModel>();
    }

    protected override void BindGeneratedControls()
    {
        Bindings?.Update();
    }

    protected override void UnbindGeneratedControls()
    {
        Bindings?.StopTracking();
    }

    private void LyricsListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var totalCount = LyricsListView.Items.Count;
        var selectedCount = LyricsListView.SelectedItems.Count;

        if (selectedCount == 0)
        {
            LyricsHostCheckBox.IsChecked = false;
        }
        else if (selectedCount == totalCount)
        {
            LyricsHostCheckBox.IsChecked = true;
        }
        else
        {
            LyricsHostCheckBox.IsChecked = null;
        }

        ViewModel.UpdateSelectedLyrics(LyricsListView.SelectedItems.Cast<LyricsLine>().ToList());
    }

    private async void SaveImage_Click(object sender, RoutedEventArgs e)
    {
        await SetPreviewModeAsync(true);

        try
        {
            using (var memoryStream =
                   await RenderToStreamAsync(PreviewCard, ImageQualitySlider.Value / 100.0 * 4.0))
            {
                // 分享图属于“捕获类”内容：直接存到 图片\BetterLyrics
                var filePath = PathHelper.CreateSaveFilePath(SaveLocationKind.SharedImage,
                    $"BetterLyrics_{ViewModel.SelectedStyleItem.StyleKey}_{DateTime.Now:yyyyMMdd_HHmmss_fff}",
                    ".png");

                await using (var sourceStream = memoryStream.AsStream())
                {
                    sourceStream.Position = 0;
                    await using (var fileStream = File.OpenWrite(filePath))
                    {
                        await sourceStream.CopyToAsync(fileStream);
                    }
                }

                _globalToastProvider.Show("ToastShareImageSaved", filePath, MessageSeverity.Success);
            }
        }
        catch (Exception ex)
        {
            _globalToastProvider.Show("ShareImageSaveFailed", ex.Message, MessageSeverity.Error);
        }
        finally
        {
            await SetPreviewModeAsync(false);
        }
    }

    private async void OpenSharedImagesFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await _launcherProvider.LaunchFolderPathAsync(
                PathHelper.GetSaveFolder(SaveLocationKind.SharedImage));
        }
        catch (Exception ex)
        {
            _globalToastProvider.Show("OpenFolderFailed", ex.Message, MessageSeverity.Error);
        }
    }

    private async void CopyImage_Click(object sender, RoutedEventArgs e)
    {
        await SetPreviewModeAsync(true);

        try
        {
            var memoryStream = await RenderToStreamAsync(PreviewCard, ImageQualitySlider.Value / 100.0 * 4.0);

            var dataPackage = new DataPackage
            {
                RequestedOperation = DataPackageOperation.Copy
            };

            var streamRef = RandomAccessStreamReference.CreateFromStream(memoryStream);
            dataPackage.SetBitmap(streamRef);

            Clipboard.SetContent(dataPackage);

            _globalToastProvider.Show("ShareImageCopied", null, MessageSeverity.Success);
        }
        catch (Exception ex)
        {
            _globalToastProvider.Show("CopyToClipboardFailed", ex.Message, MessageSeverity.Error);
        }
        finally
        {
            await SetPreviewModeAsync(false);
        }
    }

    private async Task SetPreviewModeAsync(bool isPreviewing)
    {
        if (isPreviewing)
        {
            ProcessingOverlay.Visibility = Visibility.Visible;
            ProcessingOverlay.Opacity = 1;
            await Task.Delay(Time.AnimationDuration);

            PreviewCardContainer.Stretch = Stretch.UniformToFill;
            LeftColDef.Width = RightColDef.Width = new GridLength(0, GridUnitType.Pixel);
            PreviewCard.UpdateLayout();
        }
        else
        {
            LeftColDef.Width = RightColDef.Width = new GridLength(1, GridUnitType.Star);
            PreviewCardContainer.Stretch = Stretch.Uniform;

            ProcessingOverlay.Opacity = 0;
            await Task.Delay(Time.AnimationDuration);
            ProcessingOverlay.Visibility = Visibility.Collapsed;
        }
    }

    private async Task<InMemoryRandomAccessStream> RenderToStreamAsync(UIElement element, double scaleFactor = 4.0)
    {
        var width = (int)(element.XamlRoot.Size.Width * scaleFactor);
        var renderWidth = (int)(((FrameworkElement)element).ActualWidth * scaleFactor);
        var renderHeight = (int)(((FrameworkElement)element).ActualHeight * scaleFactor);

        var renderTargetBitmap = new RenderTargetBitmap();
        await renderTargetBitmap.RenderAsync(element, renderWidth, renderHeight);

        var pixelBuffer = await renderTargetBitmap.GetPixelsAsync();
        var stream = new InMemoryRandomAccessStream();

        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);

        encoder.SetPixelData(
            BitmapPixelFormat.Bgra8,
            BitmapAlphaMode.Premultiplied,
            (uint)renderTargetBitmap.PixelWidth,
            (uint)renderTargetBitmap.PixelHeight,
            96,
            96,
            pixelBuffer.ToArray());

        await encoder.FlushAsync();

        stream.Seek(0);
        return stream;
    }

    private void LyricsHostCheckBox_Click(object sender, RoutedEventArgs e)
    {
        if (LyricsHostCheckBox.IsChecked == true)
        {
            LyricsListView.SelectAll();
        }
        else if (LyricsHostCheckBox.IsChecked == false)
        {
            LyricsListView.SelectedItems.Clear();
        }
    }
}