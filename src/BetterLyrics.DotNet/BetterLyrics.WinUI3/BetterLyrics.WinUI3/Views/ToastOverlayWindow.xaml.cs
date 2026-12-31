using BetterLyrics.Core.Enums;
using BetterLyrics.WinUI3.Controls;
using BetterLyrics.WinUI3.Extensions;
using BetterLyrics.WinUI3.Helpers;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using System;
using System.Collections.Specialized;
using Vanara.PInvoke;
using Windows.Graphics;
using WinRT.Interop;
using WinUIEx;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace BetterLyrics.WinUI3.Views;

/// <summary>
/// An empty window that can be used on its own or navigated to within a Frame.
/// </summary>
public sealed partial class ToastOverlayWindow : BaseWindow
{
    private OverlayInputHelper? _overlayInputHelper;

    public InAppNotificationStack Stack => NotificationStack;

    public ToastOverlayWindow()
    {
        InitializeComponent();
        this.Init("ToastOverlayTitle", titleBarHeightOption: TitleBarHeightOption.Collapsed, backdropType: BackdropType.Transparent);
        _windowManagerProvider.SetIsBorderless(this, true);
        _windowManagerProvider.SetIsClickThrough(this, true);
        AppWindow.IsShownInSwitchers = false;
    }

    public void Init(DisplayArea displayArea, int targetWidth = 592)
    {
        var targetRect = displayArea.OuterBounds;

        // Move onto the target display first so GetDpiForWindow reports that display's DPI.
        AppWindow.MoveAndResize(new RectInt32(targetRect.X, targetRect.Y, targetWidth, targetRect.Height));

        // targetWidth is in DIPs; AppWindow works in physical pixels.
        var dpi = User32.GetDpiForWindow(WindowNative.GetWindowHandle(this));
        var targetWidthPx = (int)Math.Round(targetWidth * dpi / 96.0);
        var xMargin = Math.Max((targetRect.Width - targetWidthPx) / 2, 0);

        AppWindow.MoveAndResize(new RectInt32(
            targetRect.X + xMargin,
            targetRect.Y,
            targetRect.Width - xMargin * 2,
            targetRect.Height));

        this.SetIsAlwaysOnTop(true);
        this.Hide();
    }

    public void StartOverlayInputHelper()
    {
        _overlayInputHelper?.Start();
    }

    private void NotificationStack_Loaded(object sender, RoutedEventArgs e)
    {
        NotificationStack.Notifications.CollectionChanged += (_, a) =>
        {
            if (a.Action == NotifyCollectionChangedAction.Remove)
            {
                if (NotificationStack.Notifications.Count == 0)
                {
                    this.Hide();
                    _overlayInputHelper?.Stop();
                }
            }
        };
        _overlayInputHelper = new OverlayInputHelper(this)
        {
            OnInteractiveAreaMoved = args =>
            {
                var isOverStack = args.Elements.Contains(NotificationStack);
                SetClickThrough(!isOverStack);
                NotificationStack.SetPointerOver(isOverStack);
            },
            OnInteractiveAreaExited = () =>
            {
                SetClickThrough(true);
                NotificationStack.SetPointerOver(false);
            }
        };
        _overlayInputHelper.Register(RootGrid);
        _overlayInputHelper.Register(NotificationStack);
    }

    private bool _isClickThrough = true;

    private void SetClickThrough(bool enabled)
    {
        if (_isClickThrough == enabled)
        {
            return;
        }

        _isClickThrough = enabled;
        _windowManagerProvider.SetIsClickThrough(this, enabled);
    }

    private void NotificationStack_Unloaded(object sender, RoutedEventArgs e)
    {
        _overlayInputHelper?.Stop();
        _overlayInputHelper = null;
    }
}