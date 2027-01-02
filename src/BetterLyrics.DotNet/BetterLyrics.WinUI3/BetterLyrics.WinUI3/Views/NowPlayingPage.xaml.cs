// 2025/6/23 by Zhe Fang

using BetterLyrics.Core.Constants;
using BetterLyrics.Core.Effects;
using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Extensions;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Messages.LayoutChanged;
using BetterLyrics.Core.Messages.LyricsWindow;
using BetterLyrics.Core.Messages.Playback;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Domain;
using BetterLyrics.Core.Models.Lyrics;
using BetterLyrics.Core.Models.Settings;
using BetterLyrics.Core.ViewModels;
using BetterLyrics.WinUI3.Controls;
using BetterLyrics.WinUI3.Extensions;
using BetterLyrics.WinUI3.Helpers;
using BetterLyrics.WinUI3.Renderer;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Storage.Streams;
using WinUIEx;
using ColorExtensions = BetterLyrics.WinUI3.Extensions.ColorExtensions;
using FluentSymbolIcon = FluentIcons.WinUI.SymbolIcon;
using Symbol = FluentIcons.Common.Symbol;
using Win32Interop = Microsoft.UI.Win32Interop;

namespace BetterLyrics.WinUI3.Views;

public sealed partial class NowPlayingPage : BasePage,
    IRecipient<CurrentSongInfoChangedMessage>,
    IRecipient<CurrentSongInfoMetadataChangedMessage>,
    IRecipient<LyricsWindowLayoutProfileIdChangedMessage>,
    IRecipient<MappedSongSearchQueryChangedMessage>,
    IRecipient<LyricsWindowPaletteChangedMessage>,
    IRecipient<LyricsFontFamilyChangedMessage>,
    IRecipient<LyricsWindowLockConfigChangedMessage>,
    IRecipient<LayoutChangedMessage>,
    IRecipient<LyricsWindowScreenshotRequestedMessage>,
    IRecipient<LyricsWindowRecordingRequestedMessage>
{
    public static readonly DependencyProperty LyricsWindowStatusProperty =
        DependencyProperty.Register(nameof(LyricsWindowStatus), typeof(LyricsWindowStatus), typeof(NowPlayingPage),
            new PropertyMetadata(null, OnDependencyPropertyChanged));

    public LyricsWindowStatus? LyricsWindowStatus
    {
        get => (LyricsWindowStatus?)GetValue(LyricsWindowStatusProperty);
        set => SetValue(LyricsWindowStatusProperty, value);
    }

    public static readonly DependencyProperty IsBuiltInOnlyProperty =
        DependencyProperty.Register(nameof(IsBuiltInOnly), typeof(bool), typeof(NowPlayingPage),
            new PropertyMetadata(false, OnDependencyPropertyChanged));

    /// <summary>
    /// 为 true 时仅跟踪并显示内置播放器，否则跟踪当前 GSMTC 会话。
    /// </summary>
    public bool IsBuiltInOnly
    {
        get => (bool)GetValue(IsBuiltInOnlyProperty);
        set => SetValue(IsBuiltInOnlyProperty, value);
    }

    private LyricsWindowStatus? _lyricsWindowStatus = null;

    private readonly IGlobalToastProvider _globalToastProvider = Ioc.Default.GetRequiredService<IGlobalToastProvider>();

    private IGsmtcService _gsmtcService = Ioc.Default.GetRequiredService<IGsmtcService>();
    private readonly ISmtcService _smtcService = Ioc.Default.GetRequiredService<ISmtcService>();

    private readonly Debouncer _layoutChangedDebouncer = new();

    private readonly ParallaxTiltEffect _parallaxEffect = new();

    private readonly ISettingsService _settingsService = Ioc.Default.GetRequiredService<ISettingsService>();

    private readonly ILyricsWindowRecordingService _recordingService = Ioc.Default.GetRequiredService<ILyricsWindowRecordingService>();

    private readonly ILauncherProvider _launcherProvider = Ioc.Default.GetRequiredService<ILauncherProvider>();

    private readonly ILocalizationService _localizationService =
        Ioc.Default.GetRequiredService<ILocalizationService>();

    private readonly IWindowManagerProvider _windowManagerProvider =
        Ioc.Default.GetRequiredService<IWindowManagerProvider>();

    private string _displayedTitle = "";
    private string _displayedArtist = "";
    private string _displayedAlbum = "";

    private bool _isStoppingRecording;

    private readonly ISongSearchMapService _songSearchMapService = Ioc.Default.GetRequiredService<ISongSearchMapService>();

    private readonly DispatcherTimer _cursorHoverPollTimer = new()
    {
        Interval = TimeSpan.FromMilliseconds(50)
    };

    private IntPtr _windowHandle;

    private bool _isWindowHoverTracked;
    private bool _isCursorInsideWindow;

    public event Action<bool>? CursorInsideWindowChanged;
    public event Action<Vanara.PInvoke.POINT>? CursorPolled;

    private Rect _songTitleBounds;
    private Rect _songArtistBounds;
    private Rect _songAlbumBounds;

    private SongInfoAlignment _songTitleAlignment;
    private SongInfoAlignment _songArtistAlignment;
    private SongInfoAlignment _songAlbumAlignment;

    public NowPlayingPage()
    {
        InitializeComponent();
        DataContext = Ioc.Default.GetRequiredService<NowPlayingPageViewModel>();
        _cursorHoverPollTimer.Tick += CursorHoverPollTimer_Tick;
        NowPlayingCanvas.RecordingAborted += OnRecordingAborted;
    }

    public NowPlayingPageViewModel ViewModel => (NowPlayingPageViewModel)DataContext;

    public NowPlayingBar PlaybackControlBar => NowPlayingBar;

    public void Receive(LayoutChangedMessage message)
    {
        OnLayoutChanged();
    }

    public void Receive(LyricsWindowLayoutProfileIdChangedMessage message)
    {
        if (message.Sender == _lyricsWindowStatus)
        {
            OnLayoutChanged();
        }
    }

    public void Receive(MappedSongSearchQueryChangedMessage message)
    {
        _ = RefreshSongInfoAsync();
    }

    public void Receive(LyricsWindowPaletteChangedMessage message)
    {
        if (message.Sender == _lyricsWindowStatus)
        {
            _ = RenderSongInfoAsync();
        }
    }

    public void Receive(CurrentSongInfoChangedMessage message)
    {
        _ = RefreshSongInfoAsync();
        ResetSongInfoHover();
    }

    public void Receive(CurrentSongInfoMetadataChangedMessage message)
    {
        _ = RenderSongInfoAsync();
    }

    public void Receive(LyricsFontFamilyChangedMessage message)
    {
        if (message.Sender == _lyricsWindowStatus?.LyricsStyleSettings)
        {
            _ = RenderSongInfoAsync();
        }
    }

    public void Receive(LyricsWindowLockConfigChangedMessage message)
    {
        if (message.Sender == _lyricsWindowStatus)
        {
            UpdateLockedHoverTracking();
        }
    }

    public void Receive(LyricsWindowScreenshotRequestedMessage message)
    {
        if (message.Target != _lyricsWindowStatus)
        {
            return;
        }
        // 消息由设置窗口的 UI 线程发出，切回本页线程再访问剪贴板
        DispatcherQueue.TryEnqueue(() => _ = HandleScreenshotAsync(message.FilePath));
    }

    public void Receive(LyricsWindowRecordingRequestedMessage message)
    {
        if (message.Target != _lyricsWindowStatus)
        {
            return;
        }
        // 消息由设置窗口的 UI 线程发出，切回本页线程再操作画布与文件
        DispatcherQueue.TryEnqueue(() => _ = message.IsStarting
            ? HandleStartRecordingAsync(message.FilePath, message.IncludeAudio)
            : HandleStopRecordingAsync(showToast: true));
    }

    private async Task HandleStartRecordingAsync(string? finalPath, bool includeAudio)
    {
        if (_lyricsWindowStatus == null)
        {
            return;
        }

        try
        {
            finalPath ??= PathHelper.CreateSaveFilePath(SaveLocationKind.Recording,
                $"{_lyricsWindowStatus.Name} {DateTime.Now:yyyy-MM-dd HH-mm-ss}", ".mp4");
        }
        catch (Exception ex)
        {
            _globalToastProvider.Show("RecordingFailed", ex.Message, MessageSeverity.Error);
            return;
        }

        if (!_recordingService.TryBegin(_lyricsWindowStatus, finalPath))
        {
            // 同一时间只允许一个窗口录制，避免两路硬件编码互相抢占
            _globalToastProvider.Show("LyricsWindowRecordingBusy", null, MessageSeverity.Informational);
            return;
        }

        // 临时文件与最终文件放在同一目录，停止后只需一次改名即可完成落盘
        var tempPath = Path.ChangeExtension(finalPath, ".tmp.mp4");

        try
        {
            // 隐藏或最小化的窗口不会触发画布 Draw，超时后取消挂起请求
            await NowPlayingCanvas.StartRecordingAsync(tempPath, includeAudio)
                .WaitAsync(TimeSpan.FromSeconds(10));
        }
        catch (Exception ex)
        {
            await NowPlayingCanvas.StopRecordingAsync();
            TryDeleteFile(tempPath);
            _recordingService.End(_lyricsWindowStatus);
            _globalToastProvider.Show(
                ex is TimeoutException ? "ToastRecordingStartFailed" : "RecordingFailed",
                ex is TimeoutException ? null : ex.Message,
                MessageSeverity.Error);
            return;
        }

        RecordingIndicator.Visibility = Visibility.Visible;
        _globalToastProvider.Show("LyricsWindowRecordingStarted", null, MessageSeverity.Success);

        if (includeAudio && !NowPlayingCanvas.RecordingAudioEnabled)
        {
            _globalToastProvider.Show("LyricsWindowRecordingAudioUnavailable", null,
                MessageSeverity.Informational);
        }
    }

    private Task HandleStopRecordingAsync(bool showToast) => FinalizeActiveRecordingAsync(showToast);

    private void OnRecordingAborted()
    {
        // 在画布中止线程上先记下临时文件，避免随后开始的新录制把共享路径清掉
        var tempPath = NowPlayingCanvas.LastRecordingPath;
        DispatcherQueue.TryEnqueue(() => _ = FinalizeActiveRecordingAsync(showToast: true, tempPath));
    }

    /// <summary>
    /// Single exit path for user stops, window closes and internal aborts. The first
    /// caller finalizes the encoder and copies the temporary file; later callers no-op.
    /// </summary>
    private async Task FinalizeActiveRecordingAsync(bool showToast, string? knownTempPath = null)
    {
        if (_isStoppingRecording || _lyricsWindowStatus == null)
        {
            return;
        }

        if (!_recordingService.IsRecordingTarget(_lyricsWindowStatus))
        {
            return;
        }

        _isStoppingRecording = true;
        try
        {
            // 先同步清理状态，窗口关闭时即使 UI 线程随后退出也不会留下“仍在录制”的假状态
            var finalPath = _recordingService.FinalPath;
            _recordingService.End(_lyricsWindowStatus);
            RecordingIndicator.Visibility = Visibility.Collapsed;

            var tempPath = await NowPlayingCanvas.StopRecordingAsync();
            // 画布内部先一步停止时，从它已落盘的临时文件继续收尾
            tempPath ??= knownTempPath ?? NowPlayingCanvas.LastRecordingPath;

            if (tempPath == null || finalPath == null)
            {
                if (showToast && tempPath == null)
                {
                    _globalToastProvider.Show("RecordingFailed", NowPlayingCanvas.RecordingError,
                        MessageSeverity.Error);
                }

                return;
            }

            await CopyRecordingToTargetAsync(tempPath, finalPath, showToast);
        }
        finally
        {
            _isStoppingRecording = false;
        }
    }

    private async Task CopyRecordingToTargetAsync(string tempPath, string finalPath, bool showToast)
    {
        try
        {
            // 临时文件与目标同目录，改名完成；失败时保留临时文件，避免录制内容丢失
            await Task.Run(() => File.Move(tempPath, finalPath, overwrite: true));

            if (showToast)
            {
                _globalToastProvider.Show("LyricsWindowRecordingSaved", finalPath, MessageSeverity.Success);
            }
        }
        catch (Exception ex)
        {
            _globalToastProvider.Show("RecordingFailed", ex.Message, MessageSeverity.Error);
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // 临时文件清理失败不影响结果
        }
    }

    private async Task HandleScreenshotAsync(string? filePath)
    {
        try
        {
            // 隐藏或最小化的窗口不会触发画布 Draw，超时后取消挂起请求避免稍后意外出图
            using var stream = await NowPlayingCanvas.CaptureScreenshotAsync()
                .WaitAsync(TimeSpan.FromSeconds(10));

            if (filePath != null)
            {
                using var fileStream = File.Create(filePath);
                await stream.AsStreamForRead().CopyToAsync(fileStream);
                _globalToastProvider.Show("ToastScreenshotSaved", filePath, MessageSeverity.Success);
            }
            else
            {
                await ClipboardHelper.SetBitmapAsync(stream);
                _globalToastProvider.Show("ScreenshotCopied", null, MessageSeverity.Success);
            }

            PlayScreenshotFlash();
        }
        catch (TimeoutException)
        {
            NowPlayingCanvas.CancelScreenshot();
            _globalToastProvider.Show("ToastScreenshotFailed", null, MessageSeverity.Error);
        }
        catch (Exception ex)
        {
            _globalToastProvider.Show("ScreenshotFailed", ex.Message, MessageSeverity.Error);
        }
    }

    private static void OnDependencyPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is NowPlayingPage page)
        {
            if (e.Property == LyricsWindowStatusProperty)
            {
                if (e.OldValue is LyricsWindowStatus oldStatus && !ReferenceEquals(oldStatus, e.NewValue))
                {
                    oldStatus.IsCursorHoverPollTimerRunning = false;
                }

                page._lyricsWindowStatus = (LyricsWindowStatus?)e.NewValue;
                page.UpdateLockedHoverTracking();
                page.OnLayoutChanged();
            }
            else if (e.Property == IsBuiltInOnlyProperty)
            {
                page.ApplyGsmtcSource((bool)e.NewValue);
            }
        }
    }

    private void RenderTextBlock(TextBlock? sender, string? text, double fontSize)
    {
        if (sender == null || !double.IsNormal(fontSize) || text == null || _lyricsWindowStatus == null)
        {
            return;
        }

        var lyricsStyleSettings = _lyricsWindowStatus.LyricsStyleSettings;

        sender.Inlines.Clear();
        foreach (var ch in text)
        {
            var fontFamilyName = LanguageHelper.IsCJK(ch)
                ? lyricsStyleSettings.LyricsCJKFontFamily
                : lyricsStyleSettings.LyricsWesternFontFamily;
            sender.Inlines.Add(new Run { Text = $"{ch}", FontFamily = new FontFamily(fontFamilyName) });
        }

        sender.FontSize = fontSize;
        sender.Foreground =
            new SolidColorBrush(
                ColorExtensions.FromAppColor(_lyricsWindowStatus.WindowPalette.NonCurrentLineFillColor));
    }

    private async Task RenderSongInfoAsync()
    {
        try
        {
            if (_lyricsWindowStatus == null)
            {
                return;
            }

            var (mappedTitle, mappedArtist, mappedAlbum) =
                await _songSearchMapService.GetMappingAsync(_gsmtcService.CurrentSongInfo);

            _displayedTitle = mappedTitle ?? "";
            _displayedArtist = mappedArtist ?? "";
            _displayedAlbum = mappedAlbum ?? "";

            LyricsCard.Title = mappedTitle;
            LyricsCard.Artist = mappedArtist;

            var titleFontSize = GetSongInfoFontSize(SongTitleContainer);
            var artistFontSize = GetSongInfoFontSize(SongArtistContainer);
            var albumFontSize = GetSongInfoFontSize(SongAlbumContainer);

            RenderTextBlock(TitleTextBlock, mappedTitle, titleFontSize);
            RenderTextBlock(ArtistsTextBlock, mappedArtist, artistFontSize);
            RenderTextBlock(AlbumTextBlock, mappedAlbum, albumFontSize);

            // 立即完成布局，让画布读到新文本与区域的实际尺寸
            UpdateLayout();

            UpdateSongInfoLayout();

            NowPlayingCanvas.SetSongInfo(mappedTitle, mappedArtist, mappedAlbum,
                titleFontSize, artistFontSize, albumFontSize);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"RenderSongInfoAsync: {ex}");
        }
    }

    private void UpdateSongInfoLayout()
    {
        if (NowPlayingCanvas == null)
        {
            return;
        }

        _songTitleBounds = GetSongInfoBounds(SongTitleContainer);
        _songArtistBounds = GetSongInfoBounds(SongArtistContainer);
        _songAlbumBounds = GetSongInfoBounds(SongAlbumContainer);

        NowPlayingCanvas.SetSongInfoLayout(_songTitleBounds, _songArtistBounds, _songAlbumBounds);
        NowPlayingCanvas.SetSongInfoAlignment(SongInfoKind.Title, _songTitleAlignment);
        NowPlayingCanvas.SetSongInfoAlignment(SongInfoKind.Artist, _songArtistAlignment);
        NowPlayingCanvas.SetSongInfoAlignment(SongInfoKind.Album, _songAlbumAlignment);
    }

    // 尺寸变化时的轻量同步：只更新画布使用的字号与视口，不重建占位文本，
    // 避免整页重排抢在停手之后才把歌曲信息一次性跳到最终位置
    private void UpdateSongInfoGeometry()
    {
        if (NowPlayingCanvas == null || _lyricsWindowStatus == null)
        {
            return;
        }

        // 布局中没有歌曲信息时跳过，避免为不可见的文本反复重建画布排版
        if (SongTitleContainer?.Visibility != Visibility.Visible &&
            SongArtistContainer?.Visibility != Visibility.Visible &&
            SongAlbumContainer?.Visibility != Visibility.Visible)
        {
            return;
        }

        var titleFontSize = GetSongInfoFontSize(SongTitleContainer);
        var artistFontSize = GetSongInfoFontSize(SongArtistContainer);
        var albumFontSize = GetSongInfoFontSize(SongAlbumContainer);

        SetPlaceholderFontSize(TitleTextBlock, titleFontSize);
        SetPlaceholderFontSize(ArtistsTextBlock, artistFontSize);
        SetPlaceholderFontSize(AlbumTextBlock, albumFontSize);

        UpdateSongInfoLayout();

        NowPlayingCanvas.SetSongInfoFontSizes(titleFontSize, artistFontSize, albumFontSize);
    }

    private static void SetPlaceholderFontSize(TextBlock? block, double fontSize)
    {
        if (block == null || !(fontSize > 0))
        {
            return;
        }

        if (Math.Abs(block.FontSize - fontSize) < 0.01)
        {
            return;
        }

        block.FontSize = fontSize;
    }

    // 字号按组件占据的网格单元高度计算。垂直对齐不是 Stretch 时，容器高度由占位文本撑开，
    // 若再用容器 ActualHeight 推导字号，每次重新布局都会按自身字号再缩放一次，窗口反复缩放后文本越来越小。
    private double GetSongInfoFontSize(Grid? container)
    {
        if (container == null)
        {
            return 0;
        }

        var height = !double.IsNaN(container.Height) && container.Height > 0
            ? container.Height
            : GetSongInfoCellHeight(container);

        if (!(height > 0))
        {
            height = container.ActualHeight;
        }

        return Math.Max(0, height * 0.75);
    }

    private double GetSongInfoCellHeight(FrameworkElement element)
    {
        var rows = DynamicLayoutGrid?.RowDefinitions;
        if (rows == null || rows.Count == 0)
        {
            return 0;
        }

        var start = Math.Clamp(Grid.GetRow(element), 0, rows.Count - 1);
        var end = Math.Clamp(start + Math.Max(1, Grid.GetRowSpan(element)), start + 1, rows.Count);

        double height = 0;
        for (var i = start; i < end; i++)
        {
            height += rows[i].ActualHeight;
        }

        height += DynamicLayoutGrid!.RowSpacing * (end - start - 1);
        height -= element.Margin.Top + element.Margin.Bottom;

        return height;
    }

    private Rect GetSongInfoBounds(Grid? container)
    {
        if (container == null || RootGrid == null)
        {
            return new Rect();
        }

        if (container.Visibility != Visibility.Visible)
        {
            return new Rect();
        }

        if (container.ActualWidth <= 0 || container.ActualHeight <= 0)
        {
            return new Rect();
        }

        var bounds = container.TransformToVisual(RootGrid)
            .TransformBounds(new Rect(0, 0, container.ActualWidth, container.ActualHeight));
        var padding = container.Padding;

        return new Rect(
            bounds.X + padding.Left,
            bounds.Y + padding.Top,
            Math.Max(0, bounds.Width - padding.Left - padding.Right),
            Math.Max(0, bounds.Height - padding.Top - padding.Bottom));
    }

    private async Task RefreshSongInfoAsync()
    {
        try
        {
            NowPlayingCanvas.SetSongInfoOpacityTarget(0);
            await Task.Delay(Time.AnimationDuration);
            await RenderSongInfoAsync();
            NowPlayingCanvas.SetSongInfoOpacityTarget(1);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"RefreshSongInfoAsync: {ex}");
        }
    }

    private void ApplyLayoutProfile()
    {
        var profile =
            _settingsService.AppSettings.LayoutProfiles.FirstOrDefault(x =>
                x.Id == _lyricsWindowStatus?.LayoutProfileId);
        if (profile == null)
        {
            return;
        }

        DynamicLayoutGrid.Padding = new Thickness(
            profile.PaddingLeft,
            profile.PaddingTop,
            profile.PaddingRight,
            profile.PaddingBottom);

        DynamicLayoutGrid.ColumnSpacing = profile.ColumnSpacing;
        DynamicLayoutGrid.RowSpacing = profile.RowSpacing;

        DynamicLayoutGrid.RowDefinitions.Clear();
        DynamicLayoutGrid.ColumnDefinitions.Clear();

        foreach (var row in profile.RowDefinitions)
        {
            DynamicLayoutGrid.RowDefinitions.Add(new RowDefinition
            { Height = GridLengthExtensions.ParseGridLength(row) });
        }

        foreach (var col in profile.ColumnDefinitions)
        {
            DynamicLayoutGrid.ColumnDefinitions.Add(new ColumnDefinition
            { Width = GridLengthExtensions.ParseGridLength(col) });
        }

        foreach (var placement in profile.Placements)
        {
            FrameworkElement? targetElement = placement.ComponentType switch
            {
                ComponentType.Lyrics => LyricsContainer,
                ComponentType.LyricsCard => LyricsCardContainer,
                ComponentType.AlbumArt => AlbumArtContainer,
                ComponentType.SongTitle => SongTitleContainer,
                ComponentType.SongArtist => SongArtistContainer,
                ComponentType.SongAlbum => SongAlbumContainer,
                ComponentType.PlaybackControl => PlaybackControlContainer,
                _ => null
            };

            if (targetElement != null)
            {
                targetElement.Visibility = Visibility.Visible;

                Grid.SetRow(targetElement, placement.Row);
                Grid.SetColumn(targetElement, placement.Column);
                Grid.SetRowSpan(targetElement, placement.RowSpan);
                Grid.SetColumnSpan(targetElement, placement.ColumnSpan);

                targetElement.Margin = new Thickness(
                    placement.MarginLeft,
                    placement.MarginTop,
                    placement.MarginRight,
                    placement.MarginBottom);

                var padding = new Thickness(
                    placement.PaddingLeft,
                    placement.PaddingTop,
                    placement.PaddingRight,
                    placement.PaddingBottom);

                if (placement.ComponentType == ComponentType.PlaybackControl)
                {
                    NowPlayingBar.Padding = padding;
                    if (targetElement is Grid grid)
                    {
                        grid.Padding = new Thickness(0);
                    }
                }
                else
                {
                    if (targetElement is Grid grid)
                    {
                        grid.Padding = padding;
                    }
                    else if (targetElement is Border border)
                    {
                        border.Padding = padding;
                    }
                    else if (targetElement is Control control)
                    {
                        control.Padding = padding;
                    }
                }

                targetElement.Width = placement.Width;
                targetElement.Height = placement.Height;

                targetElement.HorizontalAlignment =
                    HorizontalAlignmentExtensions.FromAppHorizontalAlignment(placement.HorizontalAlignment);
                targetElement.VerticalAlignment =
                    VerticalAlignmentExtensions.FromAppVerticalAlignment(placement.VerticalAlignment);

                // 歌曲信息由画布绘制：容器需要占满所在格子，视口才是正确的可滚动宽度
                if (double.IsNaN(placement.Width) &&
                    placement.ComponentType is ComponentType.SongTitle
                        or ComponentType.SongArtist
                        or ComponentType.SongAlbum)
                {
                    targetElement.HorizontalAlignment = HorizontalAlignment.Stretch;
                }

                // 封面同样由画布绘制，空容器不再有内容撑开尺寸，未显式指定宽高时填满所在格子
                if (placement.ComponentType == ComponentType.AlbumArt)
                {
                    if (double.IsNaN(placement.Width))
                    {
                        targetElement.HorizontalAlignment = HorizontalAlignment.Stretch;
                    }

                    if (double.IsNaN(placement.Height))
                    {
                        targetElement.VerticalAlignment = VerticalAlignment.Stretch;
                    }
                }

                switch (placement.ComponentType)
                {
                    case ComponentType.AlbumArt:
                        // 封面由画布绘制，容器始终填满格子，对齐交给画布按真实图片边界摆放
                        NowPlayingCanvas.AlbumArtHorizontalAlignment = placement.HorizontalAlignment;
                        NowPlayingCanvas.AlbumArtVerticalAlignment = placement.VerticalAlignment;
                        break;
                    case ComponentType.SongTitle:
                        _songTitleAlignment = GetSongInfoAlignment(placement);
                        break;
                    case ComponentType.SongArtist:
                        _songArtistAlignment = GetSongInfoAlignment(placement);
                        break;
                    case ComponentType.SongAlbum:
                        _songAlbumAlignment = GetSongInfoAlignment(placement);
                        break;
                }
            }
        }
    }

    private static SongInfoAlignment GetSongInfoAlignment(ComponentPlacement placement)
    {
        // 设置了显式宽度时，对齐作用于组件盒子本身，盒内文本保持左对齐
        if (!double.IsNaN(placement.Width))
        {
            return SongInfoAlignment.Left;
        }

        return placement.HorizontalAlignment switch
        {
            AppHorizontalAlignment.Center => SongInfoAlignment.Center,
            AppHorizontalAlignment.Right => SongInfoAlignment.Right,
            _ => SongInfoAlignment.Left
        };
    }

    private void ShowContainers()
    {
        var profile =
            _settingsService.AppSettings.LayoutProfiles.FirstOrDefault(x =>
                x.Id == _lyricsWindowStatus?.LayoutProfileId);
        if (profile == null)
        {
            return;
        }

        foreach (var placement in profile.Placements)
        {
            FrameworkElement? targetElement = placement.ComponentType switch
            {
                ComponentType.Lyrics => LyricsContainer,
                ComponentType.LyricsCard => LyricsCardContainer,
                ComponentType.AlbumArt => AlbumArtContainer,
                ComponentType.SongTitle => SongTitleContainer,
                ComponentType.SongArtist => SongArtistContainer,
                ComponentType.SongAlbum => SongAlbumContainer,
                ComponentType.PlaybackControl => PlaybackControlContainer,
                _ => null
            };

            if (targetElement != null)
            {
                targetElement.Visibility = Visibility.Visible;
            }
        }
    }

    private void HideContainers()
    {
        LyricsContainer.Visibility = Visibility.Collapsed;
        LyricsCardContainer.Visibility = Visibility.Collapsed;
        AlbumArtContainer.Visibility = Visibility.Collapsed;
        SongTitleContainer.Visibility = Visibility.Collapsed;
        SongArtistContainer.Visibility = Visibility.Collapsed;
        SongAlbumContainer.Visibility = Visibility.Collapsed;
        PlaybackControlContainer.Visibility = Visibility.Collapsed;
    }

    private void UpdateLyricsLayout()
    {
        if (RootGrid == null || LyricsContainer == null || NowPlayingCanvas == null)
        {
            return;
        }

        if (_lyricsWindowStatus == null)
        {
            return;
        }

        if (!LyricsContainer.IsLoaded || !RootGrid.IsLoaded)
        {
            return;
        }

        if (LyricsContainer.Visibility == Visibility.Collapsed)
        {
            NowPlayingCanvas.LyricsOpacity = 0;
        }
        else
        {
            NowPlayingCanvas.LyricsOpacity = 1;

            var transform = LyricsContainer.TransformToVisual(RootGrid);
            var localRect =
                new Rect(0, 0, NowPlayingCanvas.ActualWidth, NowPlayingCanvas.ActualHeight);
            var relativeRect = transform.TransformBounds(localRect);

            NowPlayingCanvas.LyricsStartX = relativeRect.X;
            NowPlayingCanvas.LyricsStartY = relativeRect.Y;
            NowPlayingCanvas.LyricsWidth = LyricsContainer.ActualWidth;
            NowPlayingCanvas.LyricsHeight = LyricsContainer.ActualHeight;
        }
    }

    private void UpdateAlbumArtLayout()
    {
        if (RootGrid == null || AlbumArtContainer == null)
        {
            return;
        }

        if (!AlbumArtContainer.IsLoaded || !RootGrid.IsLoaded)
        {
            return;
        }

        // 布局配置里没有封面时容器保持折叠，ActualWidth 会保留上一次的值，
        // 不检查可见性会把旧矩形重新写回画布，导致封面无法隐藏
        if (AlbumArtContainer.Visibility != Visibility.Visible)
        {
            NowPlayingCanvas.AlbumArtRect = new Rect();
            return;
        }

        var transform = AlbumArtContainer.TransformToVisual(RootGrid);
        var localRect =
            new Rect(0, 0, AlbumArtContainer.ActualWidth, AlbumArtContainer.ActualHeight);
        NowPlayingCanvas.AlbumArtRect = transform.TransformBounds(localRect);
    }

    private void UpdateNowPlayingBarLayout()
    {
        if (RootGrid == null || PlaybackControlContainer == null)
        {
            return;
        }

        if (!PlaybackControlContainer.IsLoaded || !RootGrid.IsLoaded)
        {
            return;
        }

        if (PlaybackControlContainer.Visibility == Visibility.Collapsed)
        {
            NowPlayingCanvas.NowPlayingBarRect = new Rect(0, 0, 0, 0);
            NowPlayingCanvas.SnowProgressBarRect = new Rect(0, 0, 0, 0);
            return;
        }

        var transform = PlaybackControlContainer.TransformToVisual(RootGrid);
        var localRect =
            new Rect(0, 0, PlaybackControlContainer.ActualWidth, PlaybackControlContainer.ActualHeight);
        NowPlayingCanvas.NowPlayingBarRect = transform.TransformBounds(localRect);
        NowPlayingCanvas.SnowProgressBarRect = NowPlayingBar.GetProgressBarSnowRect(RootGrid);
    }

    private void OnLayoutChanged()
    {
        _ = _layoutChangedDebouncer.RunAsync(async () =>
        {
            HideContainers();

            ApplyLayoutProfile();

            // 折叠 / 重新显示发生在同一个 UI 回合内，画布矩形不清空，等新布局完成后再统一刷新，
            // 避免封面和歌曲信息出现「先消失再出现」的闪烁
            DynamicLayoutGrid.UpdateLayout();

            UpdateLyricsLayout();
            UpdateAlbumArtLayout();
            UpdateNowPlayingBarLayout();

            await RenderSongInfoAsync();

            ShowContainers();
        });
    }

    // 拖动窗口时逐帧同步画布几何，让歌曲信息与封面和歌词一样跟随尺寸变化，
    // 而不是等防抖后的整页重排才跳变
    private void RootGrid_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateLyricsLayout();
        UpdateAlbumArtLayout();
        UpdateNowPlayingBarLayout();
        UpdateSongInfoGeometry();
    }

    private void LyricsContainer_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateLyricsLayout();
    }

    private void SongInfoContainer_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateSongInfoGeometry();
    }

    private void AlbumArtContainer_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateAlbumArtLayout();
    }

    private void PlaybackControlContainer_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateNowPlayingBarLayout();
    }

    private void ResetSongInfoHover()
    {
        NowPlayingCanvas?.SetSongInfoHover(SongInfoKind.Title, false);
        NowPlayingCanvas?.SetSongInfoHover(SongInfoKind.Artist, false);
        NowPlayingCanvas?.SetSongInfoHover(SongInfoKind.Album, false);
    }

    // 锁定窗口除播放栏外均为鼠标穿透（WS_EX_TRANSPARENT），拿不到 PointerEntered，
    // 故在锁定期间轮询光标位置来驱动歌曲信息的悬停滚动；开启鼠标进入不透明度时也用此计时器
    private bool IsLockedHoverTrackingRequired =>
        _lyricsWindowStatus is { IsLocked: true, IsWallpaper: false };

    private bool IsHoverTrackingRequired =>
        IsLockedHoverTrackingRequired || _isWindowHoverTracked;

    public void SetWindowHoverTracking(bool enabled)
    {
        if (_isWindowHoverTracked == enabled)
        {
            return;
        }

        _isWindowHoverTracked = enabled;
        if (!enabled)
        {
            SetCursorInsideWindow(false);
        }

        UpdateHoverTracking();
    }

    private void UpdateLockedHoverTracking()
    {
        if (!IsLockedHoverTrackingRequired)
        {
            ResetSongInfoHover();
        }

        UpdateHoverTracking();
    }

    private void UpdateHoverTracking()
    {
        if (IsHoverTrackingRequired)
        {
            if (!_cursorHoverPollTimer.IsEnabled)
            {
                _cursorHoverPollTimer.Start();
            }

            SyncCursorHoverPollTimerStatus();
            PollCursorHover();
        }
        else
        {
            StopHoverTracking();
        }
    }

    private void StopHoverTracking()
    {
        if (_cursorHoverPollTimer.IsEnabled)
        {
            _cursorHoverPollTimer.Stop();
        }

        SyncCursorHoverPollTimerStatus();
        ResetSongInfoHover();
        SetCursorInsideWindow(false);
    }

    private void SyncCursorHoverPollTimerStatus()
    {
        if (_lyricsWindowStatus != null)
        {
            _lyricsWindowStatus.IsCursorHoverPollTimerRunning = _cursorHoverPollTimer.IsEnabled;
        }
    }

    private void CursorHoverPollTimer_Tick(object? sender, object e)
    {
        if (!IsHoverTrackingRequired)
        {
            StopHoverTracking();
            return;
        }

        PollCursorHover();
    }

    private void PollCursorHover()
    {
        if (!Vanara.PInvoke.User32.GetCursorPos(out var cursor))
        {
            return;
        }

        CursorPolled?.Invoke(cursor);
        if (IsLockedHoverTrackingRequired)
        {
            UpdateSongInfoHoverFromCursor(cursor);
        }

        if (_isWindowHoverTracked)
        {
            SetCursorInsideWindow(IsCursorInsideWindow(cursor));
        }
    }

    private void SetCursorInsideWindow(bool isInside)
    {
        if (_isCursorInsideWindow == isInside)
        {
            return;
        }

        _isCursorInsideWindow = isInside;
        CursorInsideWindowChanged?.Invoke(isInside);
    }

    private bool IsCursorInsideWindow(Vanara.PInvoke.POINT cursor)
    {
        var hwnd = GetWindowHandle(RootGrid);
        if (hwnd == IntPtr.Zero)
        {
            return false;
        }

        if (Vanara.PInvoke.User32.IsIconic(hwnd) || !Vanara.PInvoke.User32.IsWindowVisible(hwnd))
        {
            return false;
        }

        if (!Vanara.PInvoke.User32.GetWindowRect(hwnd, out var rect))
        {
            return false;
        }

        if (cursor.X < rect.Left || cursor.X >= rect.Right ||
            cursor.Y < rect.Top || cursor.Y >= rect.Bottom)
        {
            return false;
        }

        // 点击穿透和壁纸模式窗口不会被 WindowFromPoint 命中，直接按窗口矩形判断
        var exStyle = Vanara.PInvoke.User32.GetWindowLong(hwnd, Vanara.PInvoke.User32.WindowLongFlags.GWL_EXSTYLE);
        if ((exStyle & (int)ExtendedWindowStyle.Transparent) != 0 ||
            _lyricsWindowStatus?.IsWallpaper == true)
        {
            return true;
        }

        var hit = Vanara.PInvoke.User32.WindowFromPoint(cursor);
        return hit != Vanara.PInvoke.HWND.NULL &&
               Vanara.PInvoke.User32.GetAncestor(hit, Vanara.PInvoke.User32.GetAncestorFlag.GA_ROOT) == (Vanara.PInvoke.HWND)hwnd;
    }

    private void UpdateSongInfoHover(Point position)
    {
        NowPlayingCanvas.SetSongInfoHover(SongInfoKind.Title, _songTitleBounds.Contains(position));
        NowPlayingCanvas.SetSongInfoHover(SongInfoKind.Artist, _songArtistBounds.Contains(position));
        NowPlayingCanvas.SetSongInfoHover(SongInfoKind.Album, _songAlbumBounds.Contains(position));
    }

    private void UpdateSongInfoHoverFromCursor(Vanara.PInvoke.POINT cursor)
    {
        NowPlayingCanvas.SetSongInfoHover(SongInfoKind.Title, IsCursorOver(_songTitleBounds, cursor));
        NowPlayingCanvas.SetSongInfoHover(SongInfoKind.Artist, IsCursorOver(_songArtistBounds, cursor));
        NowPlayingCanvas.SetSongInfoHover(SongInfoKind.Album, IsCursorOver(_songAlbumBounds, cursor));
    }

    private bool IsCursorOver(Rect bounds, Vanara.PInvoke.POINT cursor)
    {
        try
        {
            if (bounds.Width <= 0 || bounds.Height <= 0)
            {
                return false;
            }

            if (RootGrid.XamlRoot is not { IsHostVisible: true } xamlRoot)
            {
                return false;
            }

            var hwnd = GetWindowHandle(RootGrid);
            if (hwnd == IntPtr.Zero)
            {
                return false;
            }

            var topLeft = RootGrid.TransformToVisual(null)
                .TransformPoint(new Point(bounds.X, bounds.Y));
            var scale = xamlRoot.RasterizationScale;

            var point = new Vanara.PInvoke.POINT
            {
                X = (int)(topLeft.X * scale),
                Y = (int)(topLeft.Y * scale)
            };
            Vanara.PInvoke.User32.ClientToScreen(hwnd, ref point);

            return cursor.X >= point.X && cursor.X <= point.X + bounds.Width * scale &&
                   cursor.Y >= point.Y && cursor.Y <= point.Y + bounds.Height * scale;
        }
        catch
        {
            return false;
        }
    }

    private IntPtr GetWindowHandle(FrameworkElement element)
    {
        if (_windowHandle != IntPtr.Zero)
        {
            return _windowHandle;
        }

        if (element.XamlRoot == null)
        {
            return IntPtr.Zero;
        }

        _windowHandle = Win32Interop.GetWindowFromWindowId(element.XamlRoot.ContentIslandEnvironment.AppWindowId);
        return _windowHandle;
    }

    private void RootGrid_PointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        NowPlayingCanvas.HandlePointerWheelChanged(e);
    }

    private void RootGrid_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        NowPlayingCanvas.HandlePointerMoved(e);
        UpdateSongInfoHover(e.GetCurrentPoint(RootGrid).Position);
    }

    private void RootGrid_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        NowPlayingCanvas.HandlePointerReleased(e);
    }

    private void RootGrid_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        NowPlayingCanvas.HandlePointerExited(e);
        ResetSongInfoHover();
    }

    private void RootGrid_PointerEntered(object sender, PointerRoutedEventArgs e)
    {
        NowPlayingCanvas.HandlePointerEntered(e);
        UpdateSongInfoHover(e.GetCurrentPoint(RootGrid).Position);
    }

    private void RootGrid_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        NowPlayingCanvas.HandlePointerPressed(e);
    }

    private void SongInfoContainer_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        if (sender is not FrameworkElement container)
        {
            return;
        }

        var flyout = BuildSongInfoMenuFlyout(_displayedTitle, _displayedArtist, _displayedAlbum);
        flyout.ShowAt(container, e.GetPosition(container));
        e.Handled = true;
    }

    private void LyricsContainer_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        if (sender is not FrameworkElement container)
        {
            return;
        }

        var lineText = NowPlayingCanvas.TryGetHoveringLyricsLineText(out var hoveredLineText)
            ? hoveredLineText
            : null;
        ShowLyricsMenuFlyout(container, e.GetPosition(container), lineText);
        e.Handled = true;
    }

    private void LyricsCardContainer_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        if (sender is not FrameworkElement container)
        {
            return;
        }

        ShowLyricsMenuFlyout(container, e.GetPosition(container), TryGetLyricsCardLineText(e.OriginalSource));
        e.Handled = true;
    }

    private string? TryGetLyricsCardLineText(object? originalSource)
    {
        if (originalSource is not DependencyObject current)
        {
            return null;
        }

        while (current != null && !ReferenceEquals(current, LyricsCardContainer))
        {
            if (current is FrameworkElement { DataContext: LyricsLine line })
            {
                return string.IsNullOrWhiteSpace(line.PrimaryText) ? null : line.PrimaryText;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return null;
    }

    private MenuFlyout BuildSongInfoMenuFlyout(string title, string artist, string album)
    {
        var flyout = new MenuFlyout();

        var copyTitleItem = CreateMenuFlyoutItem("NowPlayingPageCopyTitle", Symbol.Copy,
            () => CopyTextToClipboard(title, "SongInfoCopied"));
        copyTitleItem.IsEnabled = !string.IsNullOrWhiteSpace(title);
        flyout.Items.Add(copyTitleItem);

        var copyArtistItem = CreateMenuFlyoutItem("NowPlayingPageCopyArtist", Symbol.Copy,
            () => CopyTextToClipboard(artist, "SongInfoCopied"));
        copyArtistItem.IsEnabled = !string.IsNullOrWhiteSpace(artist);
        flyout.Items.Add(copyArtistItem);

        var copyAlbumItem = CreateMenuFlyoutItem("NowPlayingPageCopyAlbum", Symbol.Copy,
            () => CopyTextToClipboard(album, "SongInfoCopied"));
        copyAlbumItem.IsEnabled = !string.IsNullOrWhiteSpace(album);
        flyout.Items.Add(copyAlbumItem);

        var fullSongInfo = FormatSongInfoText(title, artist, album);
        var copyAllItem = CreateMenuFlyoutItem("NowPlayingPageCopySongInfo", Symbol.Copy,
            () => CopyTextToClipboard(fullSongInfo, "SongInfoCopied"));
        copyAllItem.IsEnabled = !string.IsNullOrWhiteSpace(fullSongInfo);
        flyout.Items.Add(copyAllItem);

        flyout.Items.Add(new MenuFlyoutSeparator());

        flyout.Items.Add(CreateMenuFlyoutItem("LyricsPageLyricsSearch/Text", Symbol.Subtitles,
            () => _windowManagerProvider.OpenOrShowWindow<LyricsSearchWindow>()));

        var localFilePath = GetLocalSongFilePath();
        if (localFilePath != null)
        {
            flyout.Items.Add(CreateMenuFlyoutItem("MusicGalleryPageOpenInFileExplorer/Text", Symbol.FolderOpen,
                () => _ = OpenLocalSongFolderAsync(localFilePath)));
        }

        return flyout;
    }

    private void ShowLyricsMenuFlyout(FrameworkElement container, Point position, string? lineText)
    {
        var flyout = new MenuFlyout();

        if (lineText != null)
        {
            flyout.Items.Add(CreateMenuFlyoutItemCore(FormatCopyLyricsLineMenuText(lineText), Symbol.Copy,
                () => CopyTextToClipboard(lineText, "LyricsCopied")));
        }

        var allLyrics = GetPlainLyricsText();
        var copyAllItem = CreateMenuFlyoutItem("NowPlayingPageCopyAllLyrics", Symbol.Copy,
            () => CopyTextToClipboard(allLyrics, "LyricsCopied"));
        copyAllItem.IsEnabled = !string.IsNullOrWhiteSpace(allLyrics);
        flyout.Items.Add(copyAllItem);

        flyout.Items.Add(new MenuFlyoutSeparator());

        flyout.Items.Add(CreateMenuFlyoutItem("LyricsPageLyricsSearch/Text", Symbol.Subtitles,
            () => _windowManagerProvider.OpenOrShowWindow<LyricsSearchWindow>()));

        flyout.ShowAt(container, position);
    }

    private MenuFlyoutItem CreateMenuFlyoutItem(string resourceKey, Symbol? icon, Action action)
    {
        return CreateMenuFlyoutItemCore(_localizationService.GetLocalizedString(resourceKey), icon, action);
    }

    private static MenuFlyoutItem CreateMenuFlyoutItemCore(string text, Symbol? icon, Action action)
    {
        var item = new MenuFlyoutItem { Text = text };
        if (icon is { } symbol)
        {
            item.Icon = new FluentSymbolIcon { Symbol = symbol };
        }

        item.Click += (_, _) => action();
        return item;
    }

    private string FormatCopyLyricsLineMenuText(string lineText)
    {
        var template = _localizationService.GetLocalizedString("NowPlayingPageCopyLyricsLine");
        var singleLine = lineText.Replace("\r", " ").Replace("\n", " ").Trim();
        const int maxLength = 24;
        if (singleLine.Length > maxLength)
        {
            singleLine = singleLine[..maxLength] + "…";
        }

        return string.Format(template, singleLine);
    }

    private static string FormatSongInfoText(string title, string artist, string album)
    {
        var lines = new List<string>();
        var mainParts = new List<string>();
        if (!string.IsNullOrWhiteSpace(title))
        {
            mainParts.Add(title.Trim());
        }

        if (!string.IsNullOrWhiteSpace(artist))
        {
            mainParts.Add(artist.Trim());
        }

        if (mainParts.Count > 0)
        {
            lines.Add(string.Join(" - ", mainParts));
        }

        if (!string.IsNullOrWhiteSpace(album))
        {
            lines.Add(album.Trim());
        }

        return string.Join(Environment.NewLine, lines);
    }

    private string GetPlainLyricsText()
    {
        var lines = ViewModel.MediaSessionsService?.CurrentLyricsData?.LyricsLines;
        if (lines == null || lines.Count == 0)
        {
            return "";
        }

        return string.Join(Environment.NewLine,
            lines.Select(x => x.PrimaryText).Where(x => !string.IsNullOrWhiteSpace(x)));
    }

    private string? GetLocalSongFilePath()
    {
        if (_gsmtcService is not IBuiltInGsmtcService)
        {
            return null;
        }

        var uri = _smtcService.PlayingTrack?.Uri;
        if (string.IsNullOrEmpty(uri))
        {
            return null;
        }

        try
        {
            var filePath = uri.ToDecodedAbsoluteUri();
            return File.Exists(filePath) ? filePath : null;
        }
        catch
        {
            return null;
        }
    }

    private async Task OpenLocalSongFolderAsync(string filePath)
    {
        try
        {
            await _launcherProvider.SelectAndShowFileAsync(filePath);
        }
        catch (Exception ex)
        {
            _globalToastProvider.Show("OpenFolderFailed", ex.Message, MessageSeverity.Error);
        }
    }

    private void CopyTextToClipboard(string text, string successToastKey)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        _ = CopyTextToClipboardAsync(text, successToastKey);
    }

    private async Task CopyTextToClipboardAsync(string text, string successToastKey)
    {
        try
        {
            await ClipboardHelper.SetTextAsync(text);
            _globalToastProvider.Show(successToastKey, null, MessageSeverity.Success);
        }
        catch (Exception ex)
        {
            _globalToastProvider.Show("CopyToClipboardFailed", ex.Message, MessageSeverity.Error);
        }
    }

    private void AlbumArtMenuFlyout_Opening(object sender, object e)
    {
        var bytes = ViewModel.MediaSessionsService.OriginalAlbumArtBytes;
        var hasAlbumArt = HasOriginalAlbumArt();

        OpenAlbumArtMenuItem.IsEnabled = hasAlbumArt;
        SaveAlbumArtMenuItem.IsEnabled = hasAlbumArt;
        CopyAlbumArtMenuItem.IsEnabled = hasAlbumArt;

        string? width = null;
        string? height = null;
        if (bytes != null && AlbumArtImageHelper.TryGetPixelSize(bytes, out var w, out var h))
        {
            width = w.ToString();
            height = h.ToString();
        }

        AlbumArtWidthMenuItem.Text = FormatAlbumArtDimension("SettingsPageWidth/Header", width);
        AlbumArtHeightMenuItem.Text = FormatAlbumArtDimension("SettingsPageHeight/Header", height);
    }

    private bool HasOriginalAlbumArt()
    {
        if (_gsmtcService is IBuiltInGsmtcService)
        {
            var localPath = _smtcService.PlayingTrack?.LocalAlbumArtPath;
            if (!string.IsNullOrEmpty(localPath) && File.Exists(localPath))
            {
                return true;
            }
        }

        return ViewModel.MediaSessionsService.OriginalAlbumArtBytes is { Length: > 0 } ||
               ViewModel.MediaSessionsService.AlbumArtBytes is { Length: > 0 };
    }

    private string FormatAlbumArtDimension(string labelKey, string? value)
    {
        var label = _localizationService.GetLocalizedString(labelKey);
        return string.IsNullOrEmpty(value) ? $"{label} -" : $"{label} {value} px";
    }

    private void PlayScreenshotFlash()
    {
        ScreenshotFlashStoryboard.Stop();
        ScreenshotFlashStoryboard.Begin();
    }

    private async void OpenAlbumArtButton_Click(object sender, RoutedEventArgs e)
    {
        var imageBytes = await GetOriginalAlbumArtBytesAsync();
        if (imageBytes == null || imageBytes.Length == 0)
        {
            return;
        }

        try
        {
            var filePath = await AlbumArtImageHelper.GetOrCreateViewFilePathAsync(imageBytes);
            if (!await _launcherProvider.LaunchFilePathAsync(filePath))
            {
                _globalToastProvider.Show("OpenAlbumArtFailed", null, MessageSeverity.Warning);
            }
        }
        catch (Exception ex)
        {
            _globalToastProvider.Show("OpenAlbumArtFailed", ex.Message, MessageSeverity.Error);
        }
    }

    private async void SaveAlbumArtButton_Click(object sender, RoutedEventArgs e)
    {
        var imageBytes = await GetOriginalAlbumArtBytesAsync();

        if (imageBytes == null || imageBytes.Length == 0)
        {
            return;
        }

        try
        {
            var title = LyricsCard.Title;
            var artist = LyricsCard.Artist;
            var baseName = string.IsNullOrWhiteSpace(title)
                ? "AlbumArt"
                : string.IsNullOrWhiteSpace(artist) ? title : $"{title} - {artist}";

            // 直接保存到 LocalState\AlbumArt，扩展名按图片头判断，写入的仍是原始字节
            var filePath = PathHelper.CreateSaveFilePath(SaveLocationKind.AlbumArt,
                baseName, FileHelper.GetImageFileExtension(imageBytes));

            await File.WriteAllBytesAsync(filePath, imageBytes);
            _globalToastProvider.Show("ToastAlbumArtSaved", filePath, MessageSeverity.Success);
        }
        catch (Exception ex)
        {
            _globalToastProvider.Show("AlbumArtSaveFailed", ex.Message, MessageSeverity.Error);
        }
    }

    private async void OpenAlbumArtFolderButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await _launcherProvider.LaunchFolderPathAsync(
                PathHelper.GetSaveFolder(SaveLocationKind.AlbumArt));
        }
        catch (Exception ex)
        {
            _globalToastProvider.Show("OpenFolderFailed", ex.Message, MessageSeverity.Error);
        }
    }

    private async void CopyAlbumArtButton_Click(object sender, RoutedEventArgs e)
    {
        var imageBytes = await GetOriginalAlbumArtBytesAsync();
        if (imageBytes == null || imageBytes.Length == 0)
        {
            return;
        }

        try
        {
            var stream = new InMemoryRandomAccessStream();
            using (var writer = new DataWriter(stream.GetOutputStreamAt(0)))
            {
                writer.WriteBytes(imageBytes);
                await writer.StoreAsync();
            }

            stream.Seek(0);

            await ClipboardHelper.SetBitmapAsync(stream);

            _globalToastProvider.Show("AlbumArtCopied", null, MessageSeverity.Success);
        }
        catch (Exception ex)
        {
            _globalToastProvider.Show("CopyToClipboardFailed", ex.Message, MessageSeverity.Error);
        }
    }

    /// <summary>
    /// 保存时优先用封面来源的原图：内置播放器直接读本地封面文件（不依赖封面来源配置），
    /// 外部播放器使用其提供的最清晰副本。
    /// </summary>
    private async Task<byte[]?> GetOriginalAlbumArtBytesAsync()
    {
        if (_gsmtcService is IBuiltInGsmtcService)
        {
            var localPath = _smtcService.PlayingTrack?.LocalAlbumArtPath;
            if (!string.IsNullOrEmpty(localPath))
            {
                try
                {
                    if (File.Exists(localPath))
                    {
                        return await File.ReadAllBytesAsync(localPath);
                    }
                }
                catch
                {
                }
            }
        }

        return ViewModel.MediaSessionsService.OriginalAlbumArtBytes ??
               ViewModel.MediaSessionsService.AlbumArtBytes;
    }

    protected override void BindGeneratedControls()
    {
        Bindings?.Update();
    }

    protected override void UnbindGeneratedControls()
    {
        Bindings?.StopTracking();
    }

    private void ApplyGsmtcSource(bool isBuiltInOnly)
    {
        _gsmtcService = isBuiltInOnly
            ? Ioc.Default.GetRequiredService<IBuiltInGsmtcService>()
            : Ioc.Default.GetRequiredService<IGsmtcService>();

        ViewModel.MediaSessionsService = _gsmtcService;
        NowPlayingCanvas.GsmtcSource = _gsmtcService;
        LyricsCard.GsmtcSource = _gsmtcService;
        NowPlayingBar.IsBuiltInOnly = isBuiltInOnly;
    }

    protected override void OnLoaded()
    {
        UpdateLockedHoverTracking();

        if (_gsmtcService is not IBuiltInGsmtcService)
        {
            return;
        }

        // 内置播放器专用服务的消息走独立通道，不再接收默认通道（当前 GSMTC 会话）的同类消息
        var messenger = WeakReferenceMessenger.Default;
        messenger.Unregister<CurrentSongInfoChangedMessage>(this);
        messenger.Register<NowPlayingPage, CurrentSongInfoChangedMessage, string>(this, GsmtcMessageToken.BuiltIn,
            static (r, m) => r.Receive(m));
        messenger.Unregister<CurrentSongInfoMetadataChangedMessage>(this);
        messenger.Register<NowPlayingPage, CurrentSongInfoMetadataChangedMessage, string>(this, GsmtcMessageToken.BuiltIn,
            static (r, m) => r.Receive(m));
    }

    protected override void OnUnloaded()
    {
        StopHoverTracking();
        _isWindowHoverTracked = false;
        WeakReferenceMessenger.Default.UnregisterAll(this, GsmtcMessageToken.BuiltIn);
        _layoutChangedDebouncer.Dispose();
        NowPlayingCanvas.RecordingAborted -= OnRecordingAborted;

        // 窗口关闭时自动结束录制并保存已录内容
        if (_lyricsWindowStatus != null && _recordingService.IsRecordingTarget(_lyricsWindowStatus))
        {
            _ = HandleStopRecordingAsync(showToast: false);
        }
    }

    private void DynamicLayoutGrid_Loaded(object sender, RoutedEventArgs e)
    {
        OnLayoutChanged();
    }

    private void NowPlayingCanvas_Loaded(object sender, RoutedEventArgs e)
    {
        NowPlayingCanvas.ParallaxContext = _parallaxEffect;
    }
}
