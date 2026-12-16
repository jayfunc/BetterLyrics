using BetterLyrics.Core.Events;
using Microsoft.UI.Xaml;
using System;
using Vanara.PInvoke;

namespace BetterLyrics.WinUI3.Helpers;

/// <summary>
/// 为覆盖层窗口提供自带计时器的交互区域检测
/// </summary>
public class OverlayInputHelper
{
    private readonly DispatcherTimer _timer;
    private readonly OverlayInputTracker _tracker;

    public Action<InteractiveAreaEventArgs>? OnInteractiveAreaEntered
    {
        get => _tracker.OnInteractiveAreaEntered;
        set => _tracker.OnInteractiveAreaEntered = value;
    }

    public Action? OnInteractiveAreaExited
    {
        get => _tracker.OnInteractiveAreaExited;
        set => _tracker.OnInteractiveAreaExited = value;
    }

    public Action<InteractiveAreaEventArgs>? OnInteractiveAreaMoved
    {
        get => _tracker.OnInteractiveAreaMoved;
        set => _tracker.OnInteractiveAreaMoved = value;
    }

    public OverlayInputHelper(Window window)
    {
        _tracker = new OverlayInputTracker(window);

        _timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(50)
        };
        _timer.Tick += Timer_Tick;
    }

    public void Register(FrameworkElement element) => _tracker.Register(element);

    public void Unregister(FrameworkElement element) => _tracker.Unregister(element);

    public void Start()
    {
        _timer.Start();
        _tracker.Begin();
    }

    public void Stop()
    {
        _timer.Stop();
        _timer.Tick -= Timer_Tick;

        // 断开对窗口内元素与回调闭包的引用，
        // 否则 DispatcherTimer 可能通过处理器间接持有整个视觉树
        _tracker.Clear();
    }

    private void Timer_Tick(object? sender, object e)
    {
        if (!User32.GetCursorPos(out var mousePoint)) return;

        _tracker.Poll(mousePoint);
    }
}
