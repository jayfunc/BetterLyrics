// 2025/6/23 by Zhe Fang

using BetterLyrics.Core.Constants;
using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Extensions;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Messages.LyricsWindow;
using BetterLyrics.Core.Messages.Playback;
using BetterLyrics.Core.Models.Domain;
using BetterLyrics.Core.Models.Settings;
using BetterLyrics.WinUI3.Extensions;
using BetterLyrics.WinUI3.Helpers;
using BetterLyrics.WinUI3.Hooks;
using BetterLyrics.WinUI3.Providers;
using BetterLyrics.WinUI3.UITest;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Vanara.PInvoke;
using Windows.Graphics;
using WinRT.Interop;
using WinUIEx;
using WinUIEx.Messaging;
using static Vanara.PInvoke.User32;
using Message = BetterLyrics.WinUI3.Constants.Message;

namespace BetterLyrics.WinUI3.Views;

public sealed partial class NowPlayingWindow : BaseWindow,
    IRecipient<CurrentIsPlayingChangedMessage>,
    IRecipient<AlbumArtBytesChangedMessage>,
    IRecipient<LyricsStyleColorConfigChangedMessage>,
    IRecipient<LyricsBackgroundColorConfigChangedMessage>,
    IRecipient<LyricsWindowPaletteConfigChangedMessage>,
    IRecipient<LyricsWindowAdaptToEnvironmentChangedMessage>,
    IRecipient<LyricsWindowShownInSwitchersChangedMessage>,
    IRecipient<LyricsWindowAlwaysOnTopChangedMessage>,
    IRecipient<LyricsWindowAlwaysOnTopPollingChangedMessage>,
    IRecipient<LyricsWindowLockConfigChangedMessage>,
    IRecipient<LyricsWindowPlayingBarConfigChangedMessage>,
    IRecipient<LyricsWindowWorkAreaConfigChangedMessage>,
    IRecipient<LyricsWindowNameChangedMessage>,
    IRecipient<LyricsWindowTaskbarPlacementChangedMessage>,
    IRecipient<LyricsWindowTitleBarAreaChangedMessage>,
    IRecipient<LyricsWindowMouseEnterOpacityChangedMessage>
{
    private readonly Debouncer _albumArtThemeColorsDebounder = new();
    private readonly AsyncPoller _alwaysOnTopPoller = new();

    private bool _isMouseInsideWindow;

    private readonly IAppUIThreadProvider _appUIThreadProvider = Ioc.Default.GetRequiredService<IAppUIThreadProvider>();

    private readonly IGsmtcService _gsmtcService = Ioc.Default.GetRequiredService<IGsmtcService>();

    private readonly ILogger<NowPlayingWindow> _logger = Ioc.Default.GetRequiredService<ILogger<NowPlayingWindow>>();

    private readonly ISettingsService _settingsService = Ioc.Default.GetRequiredService<ISettingsService>();
    private readonly AsyncPoller _underlayColorPoller = new();
    private readonly Debouncer _windowBoundsChangeDebouncer = new();

    private readonly IMonitorProvider _monitorProvider = Ioc.Default.GetRequiredService<IMonitorProvider>();

    private readonly ILyricsWindowVisibilityService _lyricsWindowVisibilityService = Ioc.Default.GetRequiredService<ILyricsWindowVisibilityService>();

    private readonly ITaskbarThumbnailProvider _taskbarThumbnailProvider = Ioc.Default.GetRequiredService<ITaskbarThumbnailProvider>();

    private AppColor _backdropAccentColor = Colors.Transparent;
    private OverlayInputTracker? _overlayInputTracker;
    private TaskbarHook? _taskbarHook;
    private WindowMessageMonitor? _wmm;
    private uint _taskbarButtonCreatedMsg;

    protected override bool EnableAppThemeChangeSync => false;

    public LyricsWindowStatus LyricsWindowStatus { get; }

    public NowPlayingWindow(LyricsWindowStatus status)
    {
        InitializeComponent();
        NowPlayingPage.CursorInsideWindowChanged += NowPlayingPage_CursorInsideWindowChanged;
        NowPlayingPage.CursorPolled += NowPlayingPage_CursorPolled;
        _wmm = new WindowMessageMonitor(this);
        _wmm.WindowMessageReceived += Wmm_WindowMessageReceived;
        _taskbarButtonCreatedMsg = User32.RegisterWindowMessage("TaskbarButtonCreated");

        LyricsWindowStatus = status;
        NowPlayingPage.LyricsWindowStatus = LyricsWindowStatus;

        this.Init(title: status.Name, titleBarHeightOption: TitleBarHeightOption.Collapsed,
            backdropType: BackdropType.Transparent);
        _windowManagerProvider.MoveAndResize(
            this,
            status.IsWorkArea ? status.GetAppBarBounds() : status.WindowBounds);

        AppWindow.Closing += AppWindow_Closing;

        RequestUpdateAlbumArtThemeColors();

        LyricsWindowStatus.WindowState = LyricsWindowState.Opened;
        LyricsWindowStatus.HideReasons = LyricsWindowHideReason.None;
        LyricsWindowStatus.IsUserHidden = false;
        LyricsWindowStatus.IsMinimized = false;
    }

    private void Wmm_WindowMessageReceived(object? sender, WindowMessageEventArgs e)
    {
        var msgId = e.Message.MessageId;
        if (msgId == _taskbarButtonCreatedMsg)
        {
            var hwnd = WindowNative.GetWindowHandle(this);
            _taskbarThumbnailProvider.InitializeButtons(hwnd);
            _taskbarThumbnailProvider.UpdatePlayPauseState(hwnd, _gsmtcService.CurrentIsPlaying);
        }
        else if (msgId == Message.WM_APPBAR_CALLBACK)
        {
            var notification = (Shell32.ABN)e.Message.WParam;

            switch (notification)
            {
                case Shell32.ABN.ABN_POSCHANGED:
                    // 位置发生变化
                    _windowManagerProvider.MoveAndResize(this, LyricsWindowStatus.GetAppBarBounds());
                    break;

                case Shell32.ABN.ABN_STATECHANGE:
                    // 状态（自动隐藏/置顶）发生了改变
                    _windowManagerProvider.MoveAndResize(this, LyricsWindowStatus.GetAppBarBounds());
                    break;

                case Shell32.ABN.ABN_FULLSCREENAPP:
                    // 有其他窗口进入或退出了全屏状态
                    // e.Message.LParam == 1 代表有窗口全屏
                    _windowManagerProvider.MoveAndResize(this, LyricsWindowStatus.GetAppBarBounds());
                    break;
            }

            e.Handled = true;
        }
        else if (msgId == (uint)WindowMessage.WM_COMMAND)
        {
            var commandId = (int)((e.Message.WParam >> 16) & 0xFFFF);
            if (commandId == Shell32.THBN_CLICKED)
            {
                var buttonId = (int)(e.Message.WParam & 0xFFFF);
                switch (buttonId)
                {
                    case TaskbarThumbnailProvider.THB_PREVIOUS:
                        _gsmtcService.PreviousAsync();
                        break;
                    case TaskbarThumbnailProvider.THB_PLAYPAUSE:
                        if (_gsmtcService.CurrentIsPlaying)
                        {
                            _gsmtcService.PauseAsync();
                        }
                        else
                        {
                            _gsmtcService.PlayAsync();
                        }
                        break;
                    case TaskbarThumbnailProvider.THB_NEXT:
                        _gsmtcService.NextAsync();
                        break;
                }
                e.Handled = true;
            }
        }
        else if (msgId == (uint)WindowMessage.WM_SIZE)
        {
            // AppWindow.Changed is the primary source, but WM_SIZE also covers
            // minimize/restore paths such as Win+D and the system menu.
            SyncMinimizedState();
        }
        else if (msgId == (uint)WindowMessage.WM_SETTINGCHANGE)
        {
            var changedSetting = Marshal.PtrToStringUni(e.Message.LParam);
            if (changedSetting == "Desktop")
            {
                if (LyricsWindowStatus.IsWallpaper && LyricsWindowStatus.IsLocked)
                {
                    _appUIThreadProvider.Execute(() =>
                    {
                        WorkerWHook.UnpinFromDesktop(this);
                        WorkerWHook.PinToDesktop(this);
                    });
                }
            }
        }
    }

    private void InitStatus()
    {
        SyncMinimizedState();
        OnIsShownInSwitchersChanged();
        OnIsAlwaysOnTopChanged();
        OnTitleBarAreaChanged();
        OnIsAdaptToEnvironmentChanged();

        if (LyricsWindowStatus.IsPinToTaskbar)
        {
            AppWindow.Changed += AppWindow_Changed;
            OnIsLockedChanged();
        }
        else if (LyricsWindowStatus.IsWallpaper)
        {
            AppWindow.Changed += AppWindow_Changed;
            OnIsLockedChanged();
        }
        else if (LyricsWindowStatus.IsWorkArea)
        {
            _windowManagerProvider.SetIsAppBar(this, true);
            LyricsWindowStatus.IsLocked = true;
            UpdateBackdropAccentColor();
            OnIsLockedChanged();
            AppWindow.Changed += AppWindow_Changed;
        }
        else
        {
            OnIsLockedChanged();
            AppWindow.Changed += AppWindow_Changed;
            if (LyricsWindowStatus.IsFullscreen)
            {
                this.SetWindowPresenter(AppWindowPresenterKind.FullScreen);
            }
            else if (LyricsWindowStatus.IsMaximized)
            {
                this.Maximize();
            }
        }

        if (!Visible)
        {
            Activate();
        }

        _lyricsWindowVisibilityService.NotifyWindowLoaded(LyricsWindowStatus);
        UpdateNowPlayingBarStatus();
        UpdateMouseEnterOpacityTracking();
    }

    private void SyncMinimizedState()
    {
        var isMinimized = _windowManagerProvider.IsWindowMinimized(this);
        if (LyricsWindowStatus.IsMinimized != isMinimized)
        {
            LyricsWindowStatus.IsMinimized = isMinimized;
        }
    }

    public void UpdateBackdropAccentColor()
    {
        var oldValue = _backdropAccentColor;
        var newValue = ColorHelper.GetAccentColor(
            WindowNative.GetWindowHandle(this),
            LyricsWindowStatus.EnvironmentSampleMode);
        // 防止不必要刷新导致界面不流畅
        if (newValue != oldValue)
        {
            _backdropAccentColor = newValue;
            RequestUpdateAlbumArtThemeColors();
        }
    }

    private void RequestUpdateAlbumArtThemeColors()
    {
        _ = _albumArtThemeColorsDebounder.RunAsync(async () =>
        {
            var result = await _gsmtcService.CalculateAlbumArtThemeColorsAsync(LyricsWindowStatus, _backdropAccentColor);

            _appUIThreadProvider.Execute(() =>
            {
                NowPlayingPage.LyricsWindowStatus?.WindowPalette = result;
                RootGrid.RequestedTheme = result.ThemeType.ToElementTheme();
            });
        });
    }

    private void UpdateMonitorNameAndBounds()
    {
        if (LyricsWindowStatus.WindowState == LyricsWindowState.Closed)
        {
            return;
        }

        // MonitorFromWindow on a destroyed handle falls back to the primary display, which would
        // overwrite the saved binding with DISPLAY1.
        var hwnd = WindowNative.GetWindowHandle(this);
        if (hwnd == IntPtr.Zero || !IsWindow(hwnd))
        {
            return;
        }

        var (name, rect) = _monitorProvider.GetMonitorInfoFromWindow(this);

        var currentMonitor = _monitorProvider.GetMonitors()
            .FirstOrDefault(m => string.Equals(m.GdiDeviceName, name, StringComparison.OrdinalIgnoreCase));

        var savedMonitor = _monitorProvider.ResolveMonitor(
            LyricsWindowStatus.MonitorDevicePath,
            LyricsWindowStatus.MonitorEdid,
            LyricsWindowStatus.MonitorDeviceName);

        // Prevent overwriting the saved monitor if it was just disconnected and the OS moved us.
        // The saved binding is kept so that it can be restored when the monitor comes back.
        if (savedMonitor is null &&
            (!string.IsNullOrEmpty(LyricsWindowStatus.MonitorDevicePath) ||
             !string.IsNullOrEmpty(LyricsWindowStatus.MonitorDeviceName)))
        {
            return;
        }

        LyricsWindowStatus.MonitorDeviceName = name;
        LyricsWindowStatus.MonitorBounds = rect;

        if (currentMonitor is not null)
        {
            if (!string.IsNullOrEmpty(currentMonitor.DevicePath))
            {
                LyricsWindowStatus.MonitorDevicePath = currentMonitor.DevicePath;
            }

            if (!string.IsNullOrEmpty(currentMonitor.EdidId))
            {
                LyricsWindowStatus.MonitorEdid = currentMonitor.EdidId;
            }
        }
    }

    // ====

    private void OnIsShownInSwitchersChanged()
    {
        _windowManagerProvider.SetIsShownInSwitchers(this, LyricsWindowStatus.IsShownInSwitchers);
    }

    private AppRect CalculatePlacement(AppRect currentWindowBounds, AppRect currentDisplayBounds, AppRect targetDisplayBounds, bool fitFullscreen)
    {
        if (fitFullscreen && IsNearlyEqual(currentWindowBounds, currentDisplayBounds, 3))
        {
            return targetDisplayBounds;
        }

        var relativeX = currentWindowBounds.Left - currentDisplayBounds.Left;
        var relativeY = currentWindowBounds.Top - currentDisplayBounds.Top;

        var width = Math.Min(currentWindowBounds.Width, targetDisplayBounds.Width);
        var height = Math.Min(currentWindowBounds.Height, targetDisplayBounds.Height);
        var left = targetDisplayBounds.Left + Math.Clamp(relativeX, 0, targetDisplayBounds.Width - width);
        var top = targetDisplayBounds.Top + Math.Clamp(relativeY, 0, targetDisplayBounds.Height - height);

        return new AppRect(left, top, width, height);
    }

    private bool IsNearlyEqual(AppRect rect1, AppRect rect2, double tolerance)
    {
        return Math.Abs(rect1.Left - rect2.Left) <= tolerance &&
               Math.Abs(rect1.Top - rect2.Top) <= tolerance &&
               Math.Abs(rect1.Right - rect2.Right) <= tolerance &&
               Math.Abs(rect1.Bottom - rect2.Bottom) <= tolerance;
    }

    private void OnIsAlwaysOnTopChanged()
    {
        _windowManagerProvider.SetIsAlwaysOnTop(this, LyricsWindowStatus.IsAlwaysOnTop);
        PinFillFontIcon.Opacity = LyricsWindowStatus.IsAlwaysOnTop ? 1 : 0;
        OnIsAlwaysOnTopPollingChanged();
    }

    private void OnIsAlwaysOnTopPollingChanged()
    {
        _alwaysOnTopPoller.Stop();
        LyricsWindowStatus.IsAlwaysOnTopPollingTimerRunning = false;

        if (LyricsWindowStatus.IsAlwaysOnTop && LyricsWindowStatus.IsAlwaysOnTopPolling)
        {
            _alwaysOnTopPoller.Start(async token =>
            {
                if (LyricsWindowStatus?.IsWallpaper != true)
                {
                    _appUIThreadProvider.Execute(() =>
                    {
                        _windowManagerProvider.SetIsAlwaysOnTop(this, true);
                    });
                }
            });
            LyricsWindowStatus.IsAlwaysOnTopPollingTimerRunning = true;
        }
    }

    private void OnIsLockedChanged()
    {
        if (LyricsWindowStatus.IsBorderlessWhenLocked)
        {
            _windowManagerProvider.SetIsBorderless(this, LyricsWindowStatus.IsLocked);
        }

        if (!LyricsWindowStatus.IsWallpaper)
        {
            _windowManagerProvider.SetIsBorderless(this, LyricsWindowStatus.IsLocked);
        }

        UnlockButton.Visibility = LyricsWindowStatus.IsAlwaysHideUnlockButton ? Visibility.Collapsed : Visibility.Visible;
        StopOverlayInputHelper();

        if (LyricsWindowStatus.IsLocked)
        {
            LockToggleButtonContainer.Visibility = Visibility.Visible;
            if (LyricsWindowStatus.IsWallpaper)
            {
                WorkerWHook.PinToDesktop(this);
            }
            else
            {
                if (LyricsWindowStatus.IsPinToTaskbar)
                {
                    PinToTaskbar();
                }

                if (!LyricsWindowStatus.IsAlwaysHideUnlockButton || LyricsWindowStatus.KeepNowPlayingBarInteractiveWhenLocked)
                {
                    StartOverlayInputHelper();
                }
                else
                {
                    _windowManagerProvider.SetIsClickThrough(this, true);
                }
            }
        }
        else
        {
            LockToggleButtonContainer.Visibility = Visibility.Collapsed;
            UnlockButton.Opacity = 0;
            _windowManagerProvider.SetIsClickThrough(this, false);
            if (LyricsWindowStatus.IsWallpaper)
            {
                WorkerWHook.UnpinFromDesktop(this);
            }
            else if (LyricsWindowStatus.IsPinToTaskbar)
            {
                _taskbarHook?.Dispose();
                _taskbarHook = null;
            }
        }
    }

    private void PinToTaskbar()
    {
        _taskbarHook?.Dispose();
        _taskbarHook = null;

        _taskbarHook = new TaskbarHook(this, LyricsWindowStatus.TaskbarPlacement, LyricsWindowStatus.MonitorBounds);
    }

    /// <summary>
    /// Reserves the docked work area again after the window has been shown.
    /// Hiding a docked window unregisters its AppBar, which restores the full
    /// desktop work area. Every show path must re-register the AppBar, otherwise
    /// Windows keeps the expanded work area and foreground windows no longer
    /// avoid the docked lyrics until the window is recreated.
    /// </summary>
    public void EnsureAppBarRegistered()
    {
        var status = LyricsWindowStatus;
        if (!status.IsWorkArea)
        {
            return;
        }

        _logger.LogDebug("Restoring the AppBar reservation of docked lyrics window \"{Name}\".", status.Name);
        _windowManagerProvider.SetIsAppBar(this, true);
        _windowManagerProvider.MoveAndResize(this, status.GetAppBarBounds());
    }

    public void ShowFromVisibilityPolicy()
    {
        var status = LyricsWindowStatus;

        MoveToTargetMonitorIfNeeded();

        if (Visible && status.WindowState == LyricsWindowState.Opened)
        {
            return;
        }

        // OpenOrShowWindow also re-registers the AppBar of a docked window.
        _windowManagerProvider.OpenOrShowWindow<NowPlayingWindow>(status);

        if (status.IsLocked && !status.IsWallpaper &&
            (!status.IsAlwaysHideUnlockButton || status.KeepNowPlayingBarInteractiveWhenLocked))
        {
            RestartOverlayInputHelper();
        }
    }

    public void HideFromVisibilityPolicy(LyricsWindowHideReason reasons)
    {
        _windowManagerProvider.HideWindow(this, reasons);
        StopOverlayInputHelper();
    }

    private void MoveToTargetMonitorIfNeeded()
    {
        var status = LyricsWindowStatus;

        // Resolve the persisted identity (device path / EDID) to the GDI name that is valid for
        // the current topology. Fall back to the legacy GDI name for settings written by older
        // versions.
        var target = _monitorProvider.ResolveMonitor(
            status.MonitorDevicePath,
            status.MonitorEdid,
            status.MonitorDeviceName);

        if (target is null || string.IsNullOrEmpty(target.GdiDeviceName))
        {
            return;
        }

        var targetMonitor = target.GdiDeviceName;

        var targetRect = _monitorProvider.GetMonitorRectFromDeviceName(targetMonitor);
        if (targetRect == AppRect.Empty)
        {
            return;
        }

        // MonitorFromWindow reports the nearest monitor even for a fully off-screen window, so
        // the monitor identity alone cannot prove the window is actually visible on the target.
        // Check the real window rect and reposition when it does not intersect the target.
        var windowRect = GetWindowBounds();
        if (windowRect.IntersectsWith(targetRect))
        {
            return;
        }

        var currentMonitorInfo = _monitorProvider.GetMonitorInfoFromWindow(this);
        var newBounds = CalculatePlacement(windowRect, currentMonitorInfo.Item2, targetRect, true);
        status.WindowBounds = newBounds;
        _windowManagerProvider.MoveAndResize(this, newBounds);
    }

    private AppRect GetWindowBounds()
    {
        if (AppWindow is not { } appWindow)
        {
            return LyricsWindowStatus.WindowBounds;
        }

        var position = appWindow.Position;
        var size = appWindow.Size;
        return new AppRect(position.X, position.Y, size.Width, size.Height);
    }

    private void OnIsAdaptToEnvironmentChanged()
    {
        _underlayColorPoller.Stop();
        LyricsWindowStatus.IsUnderlayColorTimerRunning = false;

        if (LyricsWindowStatus.IsAdaptToEnvironment)
        {
            _underlayColorPoller.Start(async token =>
            {
                _appUIThreadProvider.Execute(() =>
                {
                    UpdateBackdropAccentColor();
                });
            });
            LyricsWindowStatus.IsUnderlayColorTimerRunning = true;
        }
        else
        {
            _backdropAccentColor = Colors.Transparent;
            RequestUpdateAlbumArtThemeColors();
        }
    }

    private void OnWorkAreaChanged()
    {
        // Do not call UpdateMonitorNameAndBounds() here: the user just picked a monitor in the
        // settings UI, and the window is still on the old monitor. Overwriting the binding with
        // the current window position would undo the selection.
        if (LyricsWindowStatus.IsWorkArea)
        {
            var target = _monitorProvider.ResolveMonitor(
                LyricsWindowStatus.MonitorDevicePath,
                LyricsWindowStatus.MonitorEdid,
                LyricsWindowStatus.MonitorDeviceName);

            if (target is not null && !string.IsNullOrEmpty(target.GdiDeviceName))
            {
                LyricsWindowStatus.MonitorBounds =
                    _monitorProvider.GetMonitorRectFromDeviceName(target.GdiDeviceName);
            }

            _windowManagerProvider.UpdateAppBar(this);
            LyricsWindowStatus.IsLocked = true;
        }
    }

    private void OnTitleBarAreaChanged()
    {
        SetTitleBarArea(LyricsWindowStatus.TitleBarArea);
    }

    // ====

    public void SetTitleBarArea(TitleBarArea titleBarArea)
    {
        if (AppWindow == null)
        {
            return;
        }

        var scale = RootGrid.XamlRoot?.RasterizationScale ?? 1.0;

        switch (titleBarArea)
        {
            case TitleBarArea.None:
                AppWindow.TitleBar.SetDragRectangles([new RectInt32(0, 0, 0, 0)]);
                break;

            case TitleBarArea.Top:
                AppWindow.TitleBar.SetDragRectangles([
                    new RectInt32(
                        0,
                        0,
                        (int)(TopCommandGrid.ActualWidth * scale),
                        (int)(TopCommandGrid.ActualHeight * scale)
                    )
                ]);
                break;

            case TitleBarArea.Whole:
                AppWindow.TitleBar.SetDragRectangles([
                    new RectInt32(
                        0,
                        0,
                        (int)(RootGrid.ActualWidth * scale),
                        (int)(RootGrid.ActualHeight * scale)
                    )
                ]);
                break;
        }
    }

    private void AppWindow_Closing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (!UiTestSession.IsEnabled && _settingsService.AppSettings.GeneralSettings.ExitOnLyricsWindowClosed)
        {
            _windowManagerProvider.ExitApp();
        }
    }

    protected override void OnClosed()
    {
        StopOverlayInputHelper();

        NowPlayingPage.CursorInsideWindowChanged -= NowPlayingPage_CursorInsideWindowChanged;
        NowPlayingPage.CursorPolled -= NowPlayingPage_CursorPolled;

        DetachXamlEventHandlers();

        RootGrid.XamlRoot?.Changed -= XamlRoot_Changed;

        AppWindow?.Changed -= AppWindow_Changed;
        AppWindow?.Closing -= AppWindow_Closing;

        _wmm?.WindowMessageReceived -= Wmm_WindowMessageReceived;
        _wmm?.Dispose();
        _wmm = null;

        _alwaysOnTopPoller.Stop();
        _alwaysOnTopPoller.Dispose();
        LyricsWindowStatus.IsAlwaysOnTopPollingTimerRunning = false;

        LyricsWindowStatus.IsCursorHoverPollTimerRunning = false;

        _underlayColorPoller.Stop();
        _underlayColorPoller.Dispose();
        LyricsWindowStatus.IsUnderlayColorTimerRunning = false;

        _albumArtThemeColorsDebounder.Dispose();
        _windowBoundsChangeDebouncer.Dispose();

        _taskbarHook?.Dispose();
        _taskbarHook = null;
    }

    /// <summary>
    /// A must call method to detach all XAML event handlers to prevent memory leaks.
    /// </summary>
    private void DetachXamlEventHandlers()
    {
        RootGrid.Loaded -= RootGrid_Loaded;
        RootGrid.SizeChanged -= RootGrid_SizeChanged;

        TopCommandGrid.PointerEntered -= TopCommandGrid_PointerEntered;
        TopCommandGrid.PointerExited -= TopCommandGrid_PointerExited;

        MusicGalleryButton.Click -= MusicGalleryButton_Click;
        SettingsWindowButton.Click -= SettingsWindowButton_Click;
        LyricsWindowSwitchButton.Click -= LyricsWindowSwitchButton_Click;

        LockButton.Click -= LockButton_Click;
        AOTButton.Click -= AOTButton_Click;
        FullscreenButton.Click -= FullscreenButton_Click;
        MinimizeButton.Click -= MinimizeButton_Click;
        MaximizeButton.Click -= MaximizeButton_Click;
        CloseButton.Click -= CloseButton_Click;

        UnlockButton.Click -= UnlockButton_Click;
        UnlockButton.PointerEntered -= UnlockButton_PointerEntered;
        UnlockButton.PointerExited -= UnlockButton_PointerExited;
    }

    private void AppWindow_Changed(AppWindow sender, AppWindowChangedEventArgs args)
    {
        if (args.DidPositionChange || args.DidSizeChange || args.DidPresenterChange)
        {
            SyncMinimizedState();

            if (AppWindow == null)
            {
                return;
            }

            var presenter = AppWindow.Presenter;

            //Debug.WriteLine(
            //    "AppWindow changed: " +
            //    "PositionChanged={0}, " +
            //    "SizeChanged={1}, " +
            //    "PresenterChanged={2}, " +
            //    "CurrentPresenter={3}, PresenterType={4}",
            //    args.DidPositionChange, args.DidSizeChange, args.DidPresenterChange, presenter?.GetType().Name, presenter?.Kind.ToString());

            if (presenter?.Kind == AppWindowPresenterKind.Overlapped)
            {
                if (presenter is OverlappedPresenter overlappedPresenter)
                {
                    if (overlappedPresenter.State == OverlappedPresenterState.Restored)
                    {
                        EnterMaximizeFontIcon.Opacity = 1;
                        ExitMaximizeFontIcon.Opacity = 0;
                        LyricsWindowStatus.IsMaximized = false;
                    }
                    else if (overlappedPresenter.State == OverlappedPresenterState.Maximized)
                    {
                        EnterMaximizeFontIcon.Opacity = 0;
                        ExitMaximizeFontIcon.Opacity = 1;
                        LyricsWindowStatus.IsMaximized = true;
                    }

                    EnterFullscreenFontIcon.Opacity = 1;
                    ExitFullscreenFontIcon.Opacity = 0;
                    MaximizeButton.Visibility = Visibility.Visible;
                    AOTButton.Visibility = Visibility.Visible;
                    MinimizeButton.Visibility = Visibility.Visible;
                    LockButton.Visibility = Visibility.Visible;

                    LyricsWindowStatus.IsFullscreen = false;
                }
            }
            else if (presenter?.Kind == AppWindowPresenterKind.FullScreen)
            {
                EnterMaximizeFontIcon.Opacity = 0;
                ExitMaximizeFontIcon.Opacity = 0;

                EnterFullscreenFontIcon.Opacity = 0;
                ExitFullscreenFontIcon.Opacity = 1;
                MaximizeButton.Visibility = Visibility.Collapsed;
                AOTButton.Visibility = Visibility.Collapsed;
                MinimizeButton.Visibility = Visibility.Collapsed;
                LockButton.Visibility = Visibility.Collapsed;

                LyricsWindowStatus.IsMaximized = false;
                LyricsWindowStatus.IsFullscreen = true;
            }

            if (args.DidPositionChange || args.DidSizeChange)
            {
                var size = AppWindow.Size;
                var rect = AppWindow.Position;

                if (rect.X < 0 && rect.Y < 0 && rect.X + size.Width < 0 && rect.Y + size.Height < 0)
                {
                }
                // 仅非壁纸模式才忽略最大化全屏化
                // 壁纸模式将记忆最大化全屏化之后的坐标以便正确固定到桌面
                else if (!LyricsWindowStatus.IsWallpaper &&
                         (LyricsWindowStatus.IsMaximized || LyricsWindowStatus.IsFullscreen))
                {
                }
                // 忽略壁纸模式+已锁定状态防止在固定到桌面的过程中由于坐标系变换导致的错误的坐标被记忆
                else if (LyricsWindowStatus.IsWallpaper && LyricsWindowStatus.IsLocked)
                {
                }
                else
                {
                    _ = _windowBoundsChangeDebouncer.RunAsync(() =>
                    {
                        if (LyricsWindowStatus.WindowState == LyricsWindowState.Closed)
                        {
                            return;
                        }

                        LyricsWindowStatus.WindowBounds = new AppRect(rect.X, rect.Y, size.Width, size.Height);
                        UpdateMonitorNameAndBounds();
                    });
                }
            }
        }
    }

    private void TopCommandGrid_PointerEntered(object sender, PointerRoutedEventArgs e)
    {
        TopCommandGrid.Opacity = 1f;
    }

    private void TopCommandGrid_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        TopCommandGrid.Opacity = 0f;
    }

    private void MusicGalleryButton_Click(object sender, RoutedEventArgs e)
    {
        _windowManagerProvider.OpenOrShowWindow<MusicGalleryWindow>();
    }

    private async void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        if (!UiTestSession.IsEnabled && _settingsService.AppSettings.GeneralSettings.ExitOnLyricsWindowClosed)
        {
            _windowManagerProvider.ExitApp();
        }
        else
        {
            // 实测：任务栏缩略图关闭（指针在窗口外）、指针在窗口内但未点击按钮时 Alt+F4、
            // 点击按钮后移出窗口再从任务栏关闭，均可正常回收；唯独"点击顶栏关闭按钮、指针仍停在按钮上"时无法回收。
            // 因此先隐藏窗口，让 XAML 收到指针离开并复位按钮的 PointerOver/Pressed 状态，
            // 再投递 WM_CLOSE，与任务栏缩略图关闭走完全相同的路径（AppWindow.Closing -> PrepareWindowClosing）。
            TopCommandFlyout.Hide();
            AppWindow?.Hide();

            await Task.Delay(200);

            User32.PostMessage(WindowNative.GetWindowHandle(this), (uint)WindowMessage.WM_CLOSE);
        }
    }

    private void LyricsWindowSwitchButton_Click(object sender, RoutedEventArgs e)
    {
        _windowManagerProvider.OpenOrShowWindow<LyricsWindowSwitchWindow>();
    }

    private void SettingsWindowButton_Click(object sender, RoutedEventArgs e)
    {
        _windowManagerProvider.OpenOrShowWindow<SettingsWindow>();
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e)
    {
        _windowManagerProvider.MinimizeWindow(this);
    }

    private void RootGrid_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateNowPlayingBarStatus();
        UpdateTopCommandGridStatus();
        OnTitleBarAreaChanged();
    }

    private void UpdateNowPlayingBarStatus()
    {
        var bar = NowPlayingPage.PlaybackControlBar;
        bar?.UpdateStatus();
    }

    private void UpdateMouseEnterOpacityTracking()
    {
        var isEnabled = LyricsWindowStatus.IsMouseEnterOpacityEnabled;
        if (!isEnabled)
        {
            _isMouseInsideWindow = false;
        }

        NowPlayingPage.SetWindowHoverTracking(isEnabled);
        ApplyWindowOpacity();
    }

    private void NowPlayingPage_CursorInsideWindowChanged(bool isInside)
    {
        _isMouseInsideWindow = isInside;
        ApplyWindowOpacity();
    }

    private void NowPlayingPage_CursorPolled(POINT cursor)
    {
        _overlayInputTracker?.Poll(cursor);
    }

    private void ApplyWindowOpacity()
    {
        var targetOpacity = LyricsWindowStatus.IsMouseEnterOpacityEnabled && _isMouseInsideWindow
            ? Math.Clamp(LyricsWindowStatus.MouseEnterOpacity, 0, 100) / 100.0
            : 1.0;

        if (Math.Abs(RootGrid.Opacity - targetOpacity) > 0.001)
        {
            RootGrid.Opacity = targetOpacity;
        }
    }

    private void UpdateTopCommandGridStatus()
    {
        if (RootGrid.ActualWidth < 400 || RootGrid.ActualHeight <= 64)
        {
            TopCenterCommandGrid.Visibility = Visibility.Visible;
            if (TopCommandGrid.Children.Contains(TopLeftCommandGrid))
            {
                TopCommandGrid.Children.Remove(TopLeftCommandGrid);
            }

            if (TopCommandGrid.Children.Contains(TopRightCommandGrid))
            {
                TopCommandGrid.Children.Remove(TopRightCommandGrid);
            }

            if (!TopCommandFlyoutContainer.Children.Contains(TopLeftCommandGrid))
            {
                TopCommandFlyoutContainer.Children.Add(TopLeftCommandGrid);
            }

            if (!TopCommandFlyoutContainer.Children.Contains(TopRightCommandGrid))
            {
                TopCommandFlyoutContainer.Children.Add(TopRightCommandGrid);
            }
        }
        else
        {
            TopCenterCommandGrid.Visibility = Visibility.Collapsed;
            TopCommandFlyoutContainer.Children.Clear();
            if (!TopCommandGrid.Children.Contains(TopLeftCommandGrid))
            {
                TopCommandGrid.Children.Add(TopLeftCommandGrid);
            }

            if (!TopCommandGrid.Children.Contains(TopRightCommandGrid))
            {
                TopCommandGrid.Children.Add(TopRightCommandGrid);
            }
        }
    }


    private void StartOverlayInputHelper()
    {
        if (_overlayInputTracker != null)
        {
            return;
        }

        _overlayInputTracker = new OverlayInputTracker(this);
        _overlayInputTracker.Register(RootGrid);
        _overlayInputTracker.Register(LockToggleButtonContainer);
        var bar = NowPlayingPage.PlaybackControlBar;
        if (LyricsWindowStatus.KeepNowPlayingBarInteractiveWhenLocked && bar != null)
        {
            _overlayInputTracker.Register(bar);
        }

        _overlayInputTracker.OnInteractiveAreaMoved = args =>
        {
            if (args.Elements.Contains(LockToggleButtonContainer) || (bar != null && args.Elements.Contains(bar)))
            {
                _windowManagerProvider.SetIsClickThrough(this, false);
            }
            else
            {
                UnlockButton.Opacity = 1;
                _windowManagerProvider.SetIsClickThrough(this, true);
            }
        };
        _overlayInputTracker.OnInteractiveAreaExited = () =>
        {
            UnlockButton.Opacity = 0;
            _windowManagerProvider.SetIsClickThrough(this, true);
        };
        _overlayInputTracker.Begin();
    }

    public void StopOverlayInputHelper()
    {
        _overlayInputTracker?.Clear();
        _overlayInputTracker = null;
    }

    public void RestartOverlayInputHelper()
    {
        StopOverlayInputHelper();
        StartOverlayInputHelper();
    }

    private void UnlockButton_PointerEntered(object sender, PointerRoutedEventArgs e)
    {
        if (LyricsWindowStatus.IsLocked)
        {
            UnlockButton.Opacity = 1;
        }
    }

    private void UnlockButton_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        if (LyricsWindowStatus.IsLocked)
        {
            UnlockButton.Opacity = 0;
        }
    }

    private void UnlockButton_Click(object sender, RoutedEventArgs e)
    {
        LyricsWindowStatus.IsLocked = false;
    }

    private void LockButton_Click(object sender, RoutedEventArgs e)
    {
        LyricsWindowStatus.IsLocked = true;
    }

    private void AOTButton_Click(object sender, RoutedEventArgs e)
    {
        LyricsWindowStatus.IsAlwaysOnTop = !LyricsWindowStatus.IsAlwaysOnTop;
    }

    private void FullscreenButton_Click(object sender, RoutedEventArgs e)
    {
        if (EnterFullscreenFontIcon.Opacity == 1)
        {
            this.SetWindowPresenter(AppWindowPresenterKind.FullScreen);
        }
        else if (ExitFullscreenFontIcon.Opacity == 1)
        {
            this.SetWindowPresenter(AppWindowPresenterKind.Overlapped);
        }
    }

    private void MaximizeButton_Click(object sender, RoutedEventArgs e)
    {
        if (EnterMaximizeFontIcon.Opacity == 1)
        {
            this.Maximize();
        }
        else if (ExitMaximizeFontIcon.Opacity == 1)
        {
            this.Restore();
        }
    }

    private void RootGrid_Loaded(object sender, RoutedEventArgs e)
    {
        InitStatus();
        RootGrid.XamlRoot?.Changed += XamlRoot_Changed;
        OnTitleBarAreaChanged();
    }

    private void XamlRoot_Changed(XamlRoot sender, XamlRootChangedEventArgs args)
    {
        OnTitleBarAreaChanged();
    }

    public void Receive(LyricsStyleColorConfigChangedMessage message)
    {
        if (message.Sender == LyricsWindowStatus.LyricsStyleSettings)
        {
            RequestUpdateAlbumArtThemeColors();
        }
    }

    public void Receive(LyricsBackgroundColorConfigChangedMessage message)
    {
        if (message.Sender == LyricsWindowStatus.LyricsBackgroundSettings)
        {
            RequestUpdateAlbumArtThemeColors();
        }
    }

    public void Receive(LyricsWindowPaletteConfigChangedMessage message)
    {
        if (message.Sender == LyricsWindowStatus)
        {
            RequestUpdateAlbumArtThemeColors();
        }
    }

    public void Receive(LyricsWindowAdaptToEnvironmentChangedMessage message)
    {
        if (message.Sender == LyricsWindowStatus)
        {
            OnIsAdaptToEnvironmentChanged();
            RequestUpdateAlbumArtThemeColors();
        }
    }

    public void Receive(CurrentIsPlayingChangedMessage message)
    {
        _taskbarThumbnailProvider.UpdatePlayPauseState(WindowNative.GetWindowHandle(this), _gsmtcService.CurrentIsPlaying);
    }

    public void Receive(LyricsWindowShownInSwitchersChangedMessage message)
    {
        if (message.Sender == LyricsWindowStatus)
        {
            OnIsShownInSwitchersChanged();
        }
    }

    public void Receive(LyricsWindowAlwaysOnTopChangedMessage message)
    {
        if (message.Sender == LyricsWindowStatus)
        {
            OnIsAlwaysOnTopChanged();
        }
    }

    public void Receive(LyricsWindowAlwaysOnTopPollingChangedMessage message)
    {
        if (message.Sender == LyricsWindowStatus)
        {
            OnIsAlwaysOnTopPollingChanged();
        }
    }

    public void Receive(LyricsWindowLockConfigChangedMessage message)
    {
        if (message.Sender == LyricsWindowStatus)
        {
            OnIsLockedChanged();
        }
    }

    public void Receive(LyricsWindowPlayingBarConfigChangedMessage message)
    {
        if (message.Sender == LyricsWindowStatus)
        {
            UpdateNowPlayingBarStatus();
        }
    }

    public void Receive(AlbumArtBytesChangedMessage message)
    {
        RequestUpdateAlbumArtThemeColors();
    }

    public void Receive(LyricsWindowWorkAreaConfigChangedMessage message)
    {
        if (message.Sender == LyricsWindowStatus)
        {
            OnWorkAreaChanged();
        }
    }

    public void Receive(LyricsWindowNameChangedMessage message)
    {
        if (message.Sender == LyricsWindowStatus)
        {
            Title = $"{LyricsWindowStatus.Name} - {Core.Constants.App.AppName}";
        }
    }

    public void Receive(LyricsWindowTaskbarPlacementChangedMessage message)
    {
        if (message.Sender == LyricsWindowStatus)
        {
            _taskbarHook?.UpdatePlacement(LyricsWindowStatus.TaskbarPlacement);
        }
    }

    public void Receive(LyricsWindowTitleBarAreaChangedMessage message)
    {
        if (message.Sender == LyricsWindowStatus)
        {
            OnTitleBarAreaChanged();
        }
    }

    public void Receive(LyricsWindowMouseEnterOpacityChangedMessage message)
    {
        if (message.Sender == LyricsWindowStatus)
        {
            UpdateMouseEnterOpacityTracking();
        }
    }
}