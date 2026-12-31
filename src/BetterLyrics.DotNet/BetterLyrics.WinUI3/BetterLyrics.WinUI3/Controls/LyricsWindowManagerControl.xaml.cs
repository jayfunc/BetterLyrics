using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Messages.LyricsWindow;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Settings;
using BetterLyrics.Core.Serialization;
using BetterLyrics.Core.ViewModels;
using BetterLyrics.WinUI3.Helpers;
using BetterLyrics.WinUI3.Views;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace BetterLyrics.WinUI3.Controls;

public sealed partial class LyricsWindowManagerControl : BaseUserControl
{
    private readonly IGlobalToastProvider _globalToastProvider = Ioc.Default.GetRequiredService<IGlobalToastProvider>();
    private readonly ILocalizationService _localizationService = Ioc.Default.GetRequiredService<ILocalizationService>();
    private readonly IFilePickerProvider _filePickerProvider = Ioc.Default.GetRequiredService<IFilePickerProvider>();
    private readonly IWindowManagerProvider _windowManagerProvider = Ioc.Default.GetRequiredService<IWindowManagerProvider>();
    private readonly IMonitorProvider _monitorProvider = Ioc.Default.GetRequiredService<IMonitorProvider>();
    private readonly ILyricsWindowVisibilityService _lyricsWindowVisibilityService = Ioc.Default.GetRequiredService<ILyricsWindowVisibilityService>();
    private readonly ILyricsWindowRecordingService _recordingService = Ioc.Default.GetRequiredService<ILyricsWindowRecordingService>();
    private readonly ILauncherProvider _launcherProvider = Ioc.Default.GetRequiredService<ILauncherProvider>();

    private bool _isImportDialogOpen;

    public LyricsWindowManagerControlViewModel ViewModel => (LyricsWindowManagerControlViewModel)DataContext;

    public LyricsWindowManagerControl()
    {
        InitializeComponent();
        DataContext = Ioc.Default.GetRequiredService<LyricsWindowManagerControlViewModel>();

        PageHeader.Title = _localizationService.GetLocalizedString("SettingsPageRecordedWindowStatus/Text");
        ModesStoreMenuItem.Text = _localizationService.GetLocalizedString("SettingsPageModesStore/Content");
    }

    protected override void BindGeneratedControls()
    {
        Bindings?.Update();
    }

    protected override void UnbindGeneratedControls()
    {
        Bindings?.StopTracking();
    }

    private async void DeleteMenuFlyoutItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuFlyoutItem menuFlyoutItem)
        {
            if (menuFlyoutItem.DataContext is LyricsWindowStatus data)
            {
                if (!await ConfirmDialogHelper.ShowDeleteConfirmAsync(XamlRoot, data.Name))
                {
                    return;
                }

                var windows = _windowManagerProvider.GetWindows<NowPlayingWindow>();
                var window = windows.FirstOrDefault(x => x.LyricsWindowStatus == data);
                if (window != null)
                {
                    _windowManagerProvider.CloseWindow(window);
                }

                ViewModel.AppSettings.WindowBoundsRecords.Remove(data);
            }
        }
    }

    private async void ShareMenuFlyoutItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuFlyoutItem menuFlyoutItem)
        {
            if (menuFlyoutItem.DataContext is LyricsWindowStatus data)
            {
                IDictionary<string, IList<string>> fileTypeChoices = new Dictionary<string, IList<string>>
                {
                    { "JSON", new List<string> { ".json" } }
                };
                var suggestedFileName = $"BetterLyrics_LyricsWindow_{data.Name}.json";
                string? filePath;
                if (Parent is FlyoutPresenter)
                {
                    (_, filePath) = await _filePickerProvider.PickSaveFileAsync(fileTypeChoices,
                        suggestedFileName, WindowType.NowPlayingWindow);
                }
                else
                {
                    (_, filePath) = await _filePickerProvider.PickSaveFileAsync(fileTypeChoices,
                        suggestedFileName, WindowType.SettingsWindow);
                }

                if (filePath != null)
                {
                    var clonedData = (LyricsWindowStatus)data.Clone();
                    clonedData.IsDefault = false;
                    var json = JsonSerializer.Serialize(clonedData,
                        SourceGenerationContext.Default.LyricsWindowStatus);
                    await File.WriteAllTextAsync(filePath, json);
                    _globalToastProvider.Show("ToastWindowConfigExported", null, MessageSeverity.Success);
                }
            }
        }
    }

    private async void ExportModeWithLayoutMenuFlyoutItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem menuFlyoutItem)
        {
            return;
        }

        if (menuFlyoutItem.DataContext is not LyricsWindowStatus data)
        {
            return;
        }

        var layoutProfile = ViewModel.AppSettings.LayoutProfiles.FirstOrDefault(x => x.Id == data.LayoutProfileId);
        if (layoutProfile == null)
        {
            return;
        }

        IDictionary<string, IList<string>> fileTypeChoices = new Dictionary<string, IList<string>>
        {
            { "BLM", new List<string> { ModeBundleHelper.FileExtension } }
        };
        var suggestedFileName = $"BetterLyrics_Mode_{data.Name}";
        string? filePath;
        if (Parent is FlyoutPresenter)
        {
            (_, filePath) = await _filePickerProvider.PickSaveFileAsync(fileTypeChoices,
                suggestedFileName, WindowType.NowPlayingWindow);
        }
        else
        {
            (_, filePath) = await _filePickerProvider.PickSaveFileAsync(fileTypeChoices,
                suggestedFileName, WindowType.SettingsWindow);
        }

        if (filePath == null)
        {
            return;
        }

        var clonedMode = (LyricsWindowStatus)data.Clone();
        clonedMode.IsDefault = false;

        var clonedLayout = (LayoutProfile)layoutProfile.Clone();
        // Clone 会把布局标成自定义副本；保留原 Mode，让导入端能识别系统内置布局并复用本机模板。
        clonedLayout.Mode = layoutProfile.Mode;

        await using (var stream = File.Create(filePath))
        {
            ModeBundleHelper.Write(stream, clonedMode, clonedLayout);
        }

        _globalToastProvider.Show("ToastWindowConfigExported", null, MessageSeverity.Success);
    }

    private void SaveScreenshotMenuFlyoutItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem menuFlyoutItem)
        {
            return;
        }

        if (menuFlyoutItem.DataContext is not LyricsWindowStatus data)
        {
            return;
        }

        if (_windowManagerProvider.GetNowPlayingWindow(data) == null)
        {
            return;
        }

        // 截图属于“捕获类”内容：直接存到 图片\BetterLyrics，不再弹保存对话框
        var filePath = PathHelper.CreateSaveFilePath(SaveLocationKind.Screenshot,
            $"{data.Name} {DateTime.Now:yyyy-MM-dd HH-mm-ss}", ".png");
        WeakReferenceMessenger.Default.Send(new LyricsWindowScreenshotRequestedMessage(data, filePath));
    }

    private async void SaveScreenshotAsMenuFlyoutItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem menuFlyoutItem)
        {
            return;
        }

        if (menuFlyoutItem.DataContext is not LyricsWindowStatus data)
        {
            return;
        }

        if (_windowManagerProvider.GetNowPlayingWindow(data) == null)
        {
            return;
        }

        IDictionary<string, IList<string>> fileTypeChoices = new Dictionary<string, IList<string>>
        {
            { "PNG", new List<string> { ".png" } }
        };

        var windowName = string.Concat(data.Name.Split(Path.GetInvalidFileNameChars()));
        var suggestedFileName = $"{windowName} {DateTime.Now:yyyy-MM-dd HH-mm-ss}";
        string? filePath;
        if (Parent is FlyoutPresenter)
        {
            (_, filePath) = await _filePickerProvider.PickSaveFileAsync(fileTypeChoices,
                suggestedFileName, WindowType.NowPlayingWindow, data);
        }
        else
        {
            (_, filePath) = await _filePickerProvider.PickSaveFileAsync(fileTypeChoices,
                suggestedFileName, WindowType.SettingsWindow);
        }

        if (filePath == null)
        {
            return;
        }

        WeakReferenceMessenger.Default.Send(new LyricsWindowScreenshotRequestedMessage(data, filePath));
    }

    private void CopyScreenshotMenuFlyoutItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem menuFlyoutItem)
        {
            return;
        }

        if (menuFlyoutItem.DataContext is not LyricsWindowStatus data)
        {
            return;
        }

        if (_windowManagerProvider.GetNowPlayingWindow(data) == null)
        {
            return;
        }

        WeakReferenceMessenger.Default.Send(new LyricsWindowScreenshotRequestedMessage(data, null));
    }

    private async void OpenScreenshotFolderMenuFlyoutItem_Click(object sender, RoutedEventArgs e) =>
        await OpenSaveFolderAsync(SaveLocationKind.Screenshot);

    private async void OpenRecordingsFolderMenuFlyoutItem_Click(object sender, RoutedEventArgs e) =>
        await OpenSaveFolderAsync(SaveLocationKind.Recording);

    private async Task OpenSaveFolderAsync(SaveLocationKind kind)
    {
        try
        {
            await _launcherProvider.LaunchFolderPathAsync(PathHelper.GetSaveFolder(kind));
        }
        catch (Exception ex)
        {
            _globalToastProvider.Show("OpenFolderFailed", ex.Message, MessageSeverity.Error);
        }
    }

    private void RecordToggleMenuFlyoutItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem menuFlyoutItem)
        {
            return;
        }

        if (menuFlyoutItem.DataContext is not LyricsWindowStatus data)
        {
            return;
        }

        if (_recordingService.IsRecordingTarget(data))
        {
            WeakReferenceMessenger.Default.Send(
                new LyricsWindowRecordingRequestedMessage(data, false, null, false));
            return;
        }

        if (_recordingService.ActiveTarget != null)
        {
            return;
        }

        if (_windowManagerProvider.GetNowPlayingWindow(data) == null)
        {
            return;
        }

        // 保存路径由窗口页面自动生成（视频\BetterLyrics），点击即开始，不再弹保存对话框
        WeakReferenceMessenger.Default.Send(
            new LyricsWindowRecordingRequestedMessage(data, true, null, _recordingService.IncludeAudio));
    }

    private void RecordIncludeAudioMenuFlyoutItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleMenuFlyoutItem toggle)
        {
            _recordingService.IncludeAudio = toggle.IsChecked;
        }
    }

    private void CopyMenuFlyoutItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuFlyoutItem menuFlyoutItem)
        {
            if (menuFlyoutItem.DataContext is LyricsWindowStatus data)
            {
                var clonedData = (LyricsWindowStatus)data.Clone();
                clonedData.IsDefault = false;
                ViewModel.AppSettings.WindowBoundsRecords.Add(clonedData);
            }
        }
    }

    private async void ImportButton_Click(object sender, RoutedEventArgs e)
    {
        await ShowImportDialogAsync();
    }

    private async void ModesStoreMenuItem_Click(object sender, RoutedEventArgs e)
    {
        await _launcherProvider.LaunchUriAsync(new Uri(BetterLyrics.Core.Constants.Link.ModesStore));
    }

    protected override void OnLoaded()
    {
        WeakReferenceMessenger.Default.Register<LyricsWindowManagerControl, LyricsWindowImportRequestedMessage>(this,
            static (recipient, message) => recipient.HandleImportRequested(message));
    }

    protected override void OnUnloaded()
    {
        WeakReferenceMessenger.Default.Unregister<LyricsWindowImportRequestedMessage>(this);
    }

    private async void HandleImportRequested(LyricsWindowImportRequestedMessage message)
    {
        await ShowImportDialogAsync(message.FilePath);
    }

    private async Task ShowImportDialogAsync(string? initialFilePath = null)
    {
        if (_isImportDialogOpen)
        {
            return;
        }

        _isImportDialogOpen = true;

        try
        {
            var dialog = new LyricsWindowImportDialog(ViewModel.AppSettings.LayoutProfiles)
            {
                XamlRoot = XamlRoot
            };

            if (initialFilePath != null)
            {
                await dialog.LoadInitialFileAsync(initialFilePath);
            }

            if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            {
                return;
            }

            if (dialog.ImportedMode is not { } data)
            {
                return;
            }

            data.Id = Guid.NewGuid();

            if (dialog.ImportedLayoutFile is { } layoutProfile)
            {
                layoutProfile.Id = Guid.NewGuid();
                ViewModel.AppSettings.LayoutProfiles.Add(layoutProfile);
                data.LayoutProfileId = layoutProfile.Id;
                _globalToastProvider.Show("ToastLayoutProfileImported", null, MessageSeverity.Success);
            }
            else
            {
                data.LayoutProfileId = (dialog.SelectedExistingLayout
                                        ?? ViewModel.AppSettings.LayoutProfiles.FirstOrDefault())?.Id
                                       ?? Guid.Empty;
            }

            // Resolve a possibly legacy monitor binding from the imported file.
            ViewModel.NormalizeMonitorBinding(data);
            ViewModel.AppSettings.WindowBoundsRecords.Add(data);
            _globalToastProvider.Show("ToastWindowConfigImported", null, MessageSeverity.Success);
        }
        finally
        {
            _isImportDialogOpen = false;
        }
    }

    private void ConfigButton_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.ShowConfigPanelCommand.Execute((LyricsWindowStatus)((Button)sender).DataContext);
    }

    public void ShowConfigPanel(LyricsWindowStatus? status)
    {
        ViewModel.ShowConfigPanelCommand.Execute(status);
    }

    private void CopyAndTransformMenuFlyoutItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuFlyoutItem menuFlyoutItem)
        {
            if (menuFlyoutItem.DataContext is LyricsWindowStatus data)
            {
                var to = menuFlyoutItem.Tag.ToString();
                if (to == null)
                {
                    return;
                }

                var clonedData = (LyricsWindowStatus)data.Clone();
                clonedData.IsDefault = false;
                clonedData.IsPinToTaskbar = false;
                clonedData.IsWorkArea = false;
                clonedData.IsLocked = false;
                clonedData.IsWallpaper = false;

                clonedData.Name = _localizationService.GetLocalizedString(to);
                switch (to)
                {
                    case "StandardMode":
                        break;
                    case "DesktopMode":
                        clonedData.IsLocked = true;
                        break;
                    case "DockedMode":
                        clonedData.IsWorkArea = true;
                        clonedData.IsLocked = true;
                        break;
                    case "FullscreenMode":
                        break;
                    case "NarrowMode":
                        break;
                    case "TaskbarMode":
                        clonedData.IsPinToTaskbar = true;
                        clonedData.IsLocked = true;
                        break;
                    case "WallpaperMode":
                        clonedData.IsWallpaper = true;
                        break;
                }

                ViewModel.AppSettings.WindowBoundsRecords.Add(clonedData);
            }
        }
    }

    private void WindowStatusListView_DragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs args)
    {
        ViewModel.AppSettings.WindowBoundsRecords?.Refresh();
    }

    private void MenuBarItemFlyout_Opened(object sender, object e)
    {
        var menuFlyout = (MenuFlyout)sender;
        var menuFlyoutSubItem = (MenuFlyoutSubItem)menuFlyout.Items.Last();
        var status = (LyricsWindowStatus)menuFlyoutSubItem.DataContext;

        // 截图依赖可见窗口持续绘制；隐藏、最小化或未打开的窗口无法出图。
        // “打开截图文件夹”不依赖窗口状态，因此菜单本身保持可用，只禁用捕获类操作。
        var targetWindow = _windowManagerProvider.GetNowPlayingWindow(status);
        var canCapture = status.WindowState == LyricsWindowState.Opened &&
                         targetWindow != null &&
                         !_windowManagerProvider.IsWindowMinimized(targetWindow);

        var exportSubItem = menuFlyout.Items.OfType<MenuFlyoutSubItem>()
            .FirstOrDefault(x => (string?)x.Tag == "Export");
        if (exportSubItem != null)
        {
            var withLayoutItem = exportSubItem.Items.OfType<MenuFlyoutItem>()
                .FirstOrDefault(x => (string?)x.Tag == "ModeWithLayout");
            if (withLayoutItem != null)
            {
                withLayoutItem.IsEnabled = ViewModel.AppSettings.LayoutProfiles.Any(p => p.Id == status.LayoutProfileId);
            }
        }

        var screenshotSubItem = menuFlyout.Items.OfType<MenuFlyoutSubItem>()
            .FirstOrDefault(x => (string?)x.Tag == "Screenshot");
        if (screenshotSubItem != null)
        {
            screenshotSubItem.IsEnabled = true;
            foreach (var item in screenshotSubItem.Items.OfType<MenuFlyoutItem>()
                         .Where(x => (string?)x.Tag == "ScreenshotCapture"))
            {
                item.IsEnabled = canCapture;
            }
        }

        var recordSubItem = menuFlyout.Items.OfType<MenuFlyoutSubItem>()
            .FirstOrDefault(x => (string?)x.Tag == "Record");
        if (recordSubItem != null)
        {
            // 窗口已不在（例如异常关闭）却仍登记为录制中时，清掉过期状态
            if (_recordingService.IsRecordingTarget(status) && targetWindow == null)
            {
                _recordingService.End(status);
            }

            // 录制依赖画布持续绘制；正在录制的窗口即使最小化也允许停止。
            // “打开录屏文件夹”始终可用，因此菜单本身不禁用，只控制各操作项。
            var isThisRecording = _recordingService.IsRecordingTarget(status);
            var isOtherRecording = !isThisRecording && _recordingService.ActiveTarget != null;
            recordSubItem.IsEnabled = true;

            var toggle = recordSubItem.Items.OfType<MenuFlyoutItem>()
                .FirstOrDefault(x => (string?)x.Tag == "RecordToggle");
            if (toggle != null)
            {
                toggle.Text = _localizationService.GetLocalizedString(isThisRecording
                    ? "LyricsWindowSettingsControlStopRecording/Text"
                    : "LyricsWindowSettingsControlStartRecording/Text");
                toggle.IsEnabled = isThisRecording || (!isOtherRecording && canCapture);
            }

            var audioItem = recordSubItem.Items.OfType<ToggleMenuFlyoutItem>()
                .FirstOrDefault(x => (string?)x.Tag == "RecordIncludeAudio");
            if (audioItem != null)
            {
                audioItem.IsChecked = _recordingService.IncludeAudio;
                audioItem.IsEnabled = !isThisRecording && !isOtherRecording;
            }
        }

        menuFlyoutSubItem.Items.Clear();
        foreach (var monitor in _monitorProvider.GetAllConnectedMonitors())
        {
            var text = monitor.DisplayName;
            if (monitor.IsInactive)
            {
                text = $"{text} ({_localizationService.GetLocalizedString("MonitorInactiveBadge")})";
            }

            var menuFlyoutItem = new MenuFlyoutItem
            {
                Text = text,
                // A connected-but-disabled display has no desktop area to move a window onto.
                IsEnabled = monitor.IsActive
            };
            menuFlyoutItem.Click += async (_, _) =>
            {
                await LyricsWindowMonitorMover.MoveToMonitorAsync(
                    _monitorProvider, _windowManagerProvider, status, monitor);

                // Moving alone does not reveal a window that was hidden while its bound monitor
                // was missing; re-evaluate so it shows up on the newly chosen monitor.
                _lyricsWindowVisibilityService.NotifyBindingChanged(status);
            };
            menuFlyoutSubItem.Items.Add(menuFlyoutItem);
        }
    }
}