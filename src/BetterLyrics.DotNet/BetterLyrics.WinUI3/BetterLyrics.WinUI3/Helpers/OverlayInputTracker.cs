using BetterLyrics.Core.Events;
using Microsoft.UI.Xaml;
using System;
using System.Collections.Generic;
using Vanara.PInvoke;
using Windows.Foundation;
using WinRT.Interop;

namespace BetterLyrics.WinUI3.Helpers;

/// <summary>
/// 用于检测光标是否落在覆盖层窗口的交互区域内，不持有计时器
/// </summary>
public class OverlayInputTracker
{
    private readonly IntPtr _hwnd;
    private readonly List<FrameworkElement> _interactiveControls = new();

    private bool _wasOverControl;

    public Action<InteractiveAreaEventArgs>? OnInteractiveAreaEntered;
    public Action? OnInteractiveAreaExited;
    public Action<InteractiveAreaEventArgs>? OnInteractiveAreaMoved;

    public OverlayInputTracker(Window window)
    {
        _hwnd = WindowNative.GetWindowHandle(window);
    }

    public void Register(FrameworkElement element)
    {
        if (!_interactiveControls.Contains(element))
        {
            _interactiveControls.Add(element);
        }
    }

    public void Unregister(FrameworkElement element)
    {
        if (_interactiveControls.Contains(element))
        {
            _interactiveControls.Remove(element);
        }
    }

    public void Begin()
    {
        OnInteractiveAreaExited?.Invoke();
    }

    /// <summary>
    /// 停止检测时复位悬停状态，保留已注册的控件与回调，便于下次 Start 后继续工作
    /// </summary>
    public void Reset()
    {
        _wasOverControl = false;
        OnInteractiveAreaExited?.Invoke();
    }

    public void Poll(POINT mousePoint)
    {
        var isOverAnyControl = false;

        List<object> overlappedElements = new();

        foreach (var control in _interactiveControls)
        {
            if (control.XamlRoot == null || !control.XamlRoot.IsHostVisible)
            {
                continue;
            }

            var bounds = GetElementScreenBounds(control);

            if (mousePoint.X >= bounds.X &&
                mousePoint.X <= bounds.X + bounds.Width &&
                mousePoint.Y >= bounds.Y &&
                mousePoint.Y <= bounds.Y + bounds.Height)
            {
                isOverAnyControl = true;
                overlappedElements.Add(control);
            }
        }

        if (isOverAnyControl)
        {
            OnInteractiveAreaMoved?.Invoke(new InteractiveAreaEventArgs(overlappedElements));
        }

        if (isOverAnyControl != _wasOverControl)
        {
            if (isOverAnyControl)
            {
                OnInteractiveAreaEntered?.Invoke(new InteractiveAreaEventArgs(overlappedElements));
            }
            else
            {
                OnInteractiveAreaExited?.Invoke();
            }

            _wasOverControl = isOverAnyControl;
        }
    }

    public void Clear()
    {
        _interactiveControls.Clear();
        OnInteractiveAreaEntered = null;
        OnInteractiveAreaExited = null;
        OnInteractiveAreaMoved = null;
        _wasOverControl = false;
    }

    private Rect GetElementScreenBounds(FrameworkElement element)
    {
        try
        {
            var transform = element.TransformToVisual(null);
            var topLeft = transform.TransformPoint(new Point(0, 0));
            var dpiScale = element.XamlRoot.RasterizationScale;

            var clientX = (int)(topLeft.X * dpiScale);
            var clientY = (int)(topLeft.Y * dpiScale);

            var point = new POINT { X = clientX, Y = clientY };
            User32.ClientToScreen(_hwnd, ref point);

            return new Rect(point.X, point.Y, element.ActualWidth * dpiScale, element.ActualHeight * dpiScale);
        }
        catch
        {
            return Rect.Empty;
        }
    }
}
