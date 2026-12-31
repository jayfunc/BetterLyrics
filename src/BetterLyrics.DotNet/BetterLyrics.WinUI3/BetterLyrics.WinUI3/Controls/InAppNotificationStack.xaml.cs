using BetterLyrics.WinUI3.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Windows.Foundation;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace BetterLyrics.WinUI3.Controls;

public sealed partial class InAppNotificationStack : UserControl
{
    private const double HoverLift = 2;
    private const double HoverScale = 1.015;

    private sealed class NotificationVisuals
    {
        public required Border HoverBorder { get; init; }
        public required ScaleTransform ProgressScale { get; init; }
        public Storyboard? ProgressStoryboard { get; set; }
        public bool IsProgressPaused { get; set; }
    }

    private readonly Dictionary<NotificationItem, FrameworkElement> _itemContainerMap = new();
    private readonly Dictionary<NotificationItem, CancellationTokenSource> _autoCloseCts = new();
    private readonly Dictionary<NotificationItem, NotificationVisuals> _itemVisuals = new();
    private bool _isHovered;

    public InAppNotificationStack()
    {
        InitializeComponent();
    }

    public ObservableCollection<NotificationItem> Notifications { get; } = new();

    public void Show(string title, string? message, InfoBarSeverity severity = InfoBarSeverity.Informational, TimeSpan? duration = null, bool isClosable = true)
    {
        var item = new NotificationItem
        {
            Title = title,
            Message = message,
            Severity = severity,
            Duration = duration,
            IsClosable = isClosable
        };

        item.OnCloseRequest = i => RemoveItem(i);
        Notifications.Add(item);

        // 悬停期间不启动倒计时，等指针离开后统一重新计时
        if (!_isHovered)
        {
            StartAutoCloseCountdown(item);
        }
    }

    private void StartAutoCloseCountdown(NotificationItem item)
    {
        if (item.Duration is not { } duration || duration <= TimeSpan.Zero)
        {
            return;
        }

        CancelAutoCloseCountdown(item);

        var cts = new CancellationTokenSource();
        _autoCloseCts[item] = cts;
        _ = AutoCloseAsync(item, duration, cts);
    }

    private void CancelAutoCloseCountdown(NotificationItem item)
    {
        if (!_autoCloseCts.Remove(item, out var cts))
        {
            return;
        }

        cts.Cancel();
        cts.Dispose();
    }

    private void CancelAllAutoCloseCountdowns()
    {
        foreach (var item in _autoCloseCts.Keys.ToList())
        {
            CancelAutoCloseCountdown(item);
        }
    }

    private void RestartAllAutoCloseCountdowns()
    {
        foreach (var item in Notifications.Where(x => !x.IsRemoving).ToList())
        {
            StartAutoCloseCountdown(item);
        }
    }

    private async Task AutoCloseAsync(NotificationItem item, TimeSpan duration, CancellationTokenSource cts)
    {
        try
        {
            await Task.Delay(duration, cts.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        DispatcherQueue.TryEnqueue(() =>
        {
            // 倒计时期间可能因悬停/手动关闭被取消或重启，只处理当前仍是同一轮倒计时的条目
            if (!_autoCloseCts.TryGetValue(item, out var current) || !ReferenceEquals(current, cts))
            {
                return;
            }

            if (Notifications.Contains(item))
            {
                RemoveItem(item);
            }
        });
    }

    private async void RemoveItem(NotificationItem item)
    {
        if (!Notifications.Contains(item) || item.IsRemoving)
        {
            return;
        }

        item.IsRemoving = true;
        CancelAutoCloseCountdown(item);

        if (_itemContainerMap.TryGetValue(item, out var container))
        {
            await PlayExitAnimationAsync(container);
        }

        if (Notifications.Contains(item))
        {
            Notifications.Remove(item);
            _itemContainerMap.Remove(item);
        }

        StopProgressAnimation(item);
        _itemVisuals.Remove(item);

        if (Notifications.Count == 0)
        {
            _isHovered = false;
        }
    }

    private Task PlayExitAnimationAsync(FrameworkElement element)
    {
        var tcs = new TaskCompletionSource<bool>();

        var sb = new Storyboard();
        var duration = TimeSpan.FromMilliseconds(200);

        var opacityAnim = new DoubleAnimation
        {
            To = 0,
            Duration = duration,
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };
        Storyboard.SetTarget(opacityAnim, element);
        Storyboard.SetTargetProperty(opacityAnim, "Opacity");
        sb.Children.Add(opacityAnim);

        var transform = element.RenderTransform as TranslateTransform;
        if (transform == null)
        {
            if (element is Grid g && g.RenderTransform is TranslateTransform gridTrans)
            {
                transform = gridTrans;
            }
        }

        if (transform != null)
        {
            var moveAnim = new DoubleAnimation
            {
                To = transform.Y + 20,
                Duration = duration,
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
            };
            Storyboard.SetTarget(moveAnim, transform);
            Storyboard.SetTargetProperty(moveAnim, "Y");
            sb.Children.Add(moveAnim);
        }

        sb.Completed += (s, e) => tcs.TrySetResult(true);

        sb.Begin();

        return tcs.Task;
    }

    private void OnInfoBarCloseButtonClick(InfoBar sender, object args)
    {
        if (sender.DataContext is NotificationItem item)
        {
            RemoveItem(item);
        }
    }

    private void StartProgressAnimation(NotificationItem item)
    {
        if (item.Duration is not { } duration || duration <= TimeSpan.Zero)
        {
            return;
        }

        if (!_itemVisuals.TryGetValue(item, out var visuals))
        {
            return;
        }

        visuals.ProgressStoryboard?.Stop();
        visuals.IsProgressPaused = false;
        visuals.ProgressScale.ScaleX = 1;

        var animation = new DoubleAnimation
        {
            From = 1,
            To = 0,
            Duration = duration
        };
        Storyboard.SetTarget(animation, visuals.ProgressScale);
        Storyboard.SetTargetProperty(animation, "ScaleX");

        var storyboard = new Storyboard();
        storyboard.Children.Add(animation);
        visuals.ProgressStoryboard = storyboard;
        storyboard.Begin();
    }

    private void StopProgressAnimation(NotificationItem item)
    {
        if (!_itemVisuals.TryGetValue(item, out var visuals))
        {
            return;
        }

        visuals.ProgressStoryboard?.Stop();
        visuals.ProgressStoryboard = null;
        visuals.IsProgressPaused = false;
    }

    private void PauseAllProgressAnimations()
    {
        foreach (var visuals in _itemVisuals.Values)
        {
            if (visuals.ProgressStoryboard is not { } storyboard || visuals.IsProgressPaused)
            {
                continue;
            }

            storyboard.Pause();
            visuals.IsProgressPaused = true;
        }
    }

    private void RestartAllProgressAnimations()
    {
        foreach (var item in Notifications.Where(x => !x.IsRemoving).ToList())
        {
            StartProgressAnimation(item);
        }
    }

    /// <summary>
    /// 由覆盖层窗口的输入轮询驱动，避免在鼠标穿透与可交互状态切换时丢失 XAML 悬停事件
    /// </summary>
    public void SetPointerOver(bool isHovered)
    {
        if (_isHovered == isHovered)
        {
            return;
        }

        _isHovered = isHovered;
        if (_isHovered)
        {
            // 悬停期间暂停自动关闭与进度展示，避免用户查看细节时被收起
            CancelAllAutoCloseCountdowns();
            PauseAllProgressAnimations();
        }
        else
        {
            // 指针离开后完整重新计时并重置进度
            RestartAllAutoCloseCountdowns();
            RestartAllProgressAnimations();
        }

        UpdateLayoutPositions();
    }

    private void UpdateLayoutPositions()
    {
        double currentY = 0;
        var activeItems = Notifications.Where(i => !i.IsRemoving).ToList();

        for (var i = activeItems.Count - 1; i >= 0; i--)
        {
            var item = activeItems[i];
            if (_itemContainerMap.TryGetValue(item, out var element))
            {
                var group = element.RenderTransform as TransformGroup;
                var scaleTransform = group?.Children.OfType<ScaleTransform>().FirstOrDefault();
                var translateTransform = group?.Children.OfType<TranslateTransform>().FirstOrDefault();

                if (translateTransform != null && scaleTransform != null)
                {
                    double targetY = 0;
                    double targetZ = 0;
                    double targetScale = 1;
                    var itemHeight = element.ActualHeight > 0 ? element.ActualHeight : 68;

                    if (_isHovered)
                    {
                        targetY = currentY - HoverLift;
                        targetZ = 32;
                        targetScale = HoverScale;

                        currentY -= itemHeight + 10;
                    }
                    else
                    {
                        var stackIndex = activeItems.Count - 1 - i;
                        var visibleStackLimit = 3;
                        var visualIndex = Math.Min(stackIndex, visibleStackLimit);

                        targetY = -(visualIndex * 12);

                        targetZ = Math.Max(0, 32 - visualIndex * 8);

                        targetScale = 1.0 - visualIndex * 0.04;
                    }

                    _itemVisuals.TryGetValue(item, out var visuals);
                    AnimateTo(translateTransform, scaleTransform, element, targetY, targetZ, targetScale,
                        visuals?.HoverBorder, _isHovered ? 1.0 : 0.0);
                }
            }
        }
    }

    private void AnimateTo(TranslateTransform trans, ScaleTransform scale, FrameworkElement element, double targetY,
        double targetZ, double targetScale, Border? hoverBorder, double hoverBorderOpacity)
    {
        var sb = new Storyboard();
        var duration = new Duration(TimeSpan.FromMilliseconds(300));
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        var animY = new DoubleAnimation { To = targetY, Duration = duration, EasingFunction = ease };
        Storyboard.SetTarget(animY, trans);
        Storyboard.SetTargetProperty(animY, "Y");
        sb.Children.Add(animY);

        var animScaleX = new DoubleAnimation { To = targetScale, Duration = duration, EasingFunction = ease };
        Storyboard.SetTarget(animScaleX, scale);
        Storyboard.SetTargetProperty(animScaleX, "ScaleX");
        sb.Children.Add(animScaleX);

        var animScaleY = new DoubleAnimation { To = targetScale, Duration = duration, EasingFunction = ease };
        Storyboard.SetTarget(animScaleY, scale);
        Storyboard.SetTargetProperty(animScaleY, "ScaleY");
        sb.Children.Add(animScaleY);

        if (hoverBorder != null)
        {
            var animHoverBorder = new DoubleAnimation
            {
                To = hoverBorderOpacity,
                Duration = duration,
                EasingFunction = ease
            };
            Storyboard.SetTarget(animHoverBorder, hoverBorder);
            Storyboard.SetTargetProperty(animHoverBorder, "Opacity");
            sb.Children.Add(animHoverBorder);
        }

        var receiver = (element as Grid).Children[1] as Grid;
        var currentTrans = receiver.Translation;
        receiver.Translation = new Vector3(currentTrans.X, currentTrans.Y, (float)targetZ);

        sb.Begin();
    }

    private void OnItemContainerLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is Grid rootGrid && rootGrid.DataContext is NotificationItem item)
        {
            var infoBar = rootGrid.Children[0] as InfoBar;
            var receiver = rootGrid.Children[1];

            if (receiver != null && infoBar != null && infoBar.Shadow is ThemeShadow themeShadow)
            {
                themeShadow.Receivers.Add(receiver);
            }

            rootGrid.RenderTransformOrigin = new Point(0.5, 1.0);
            _itemContainerMap[item] = rootGrid;

            var hoverBorder = rootGrid.Children.OfType<Border>().FirstOrDefault(x => x.Name == "HoverBorder");
            var progressRoot = rootGrid.Children.OfType<Grid>().FirstOrDefault(x => x.Name == "ProgressRoot");
            var progressFill = progressRoot?.Children.OfType<Border>().FirstOrDefault(x => x.Name == "ProgressFill");
            var progressTrack = progressRoot?.Children.OfType<Border>().FirstOrDefault(x => x.Name == "ProgressTrack");
            var progressScale = progressFill?.RenderTransform as ScaleTransform;

            if (hoverBorder != null && progressRoot != null && progressScale != null)
            {
                if (GetSeverityBrush(item.Severity) is { } brush)
                {
                    hoverBorder.BorderBrush = brush;
                    progressFill!.Background = brush;
                    if (progressTrack != null)
                    {
                        progressTrack.Background = brush;
                    }
                }

                if (item.Duration is not { } duration || duration <= TimeSpan.Zero)
                {
                    progressRoot.Visibility = Visibility.Collapsed;
                }

                _itemVisuals[item] = new NotificationVisuals
                {
                    HoverBorder = hoverBorder,
                    ProgressScale = progressScale
                };
            }

            UpdateLayoutPositions();
            if (!_isHovered)
            {
                StartProgressAnimation(item);
            }
        }
    }

    private static Brush? GetSeverityBrush(InfoBarSeverity severity)
    {
        var key = severity switch
        {
            InfoBarSeverity.Success => "SystemFillColorSuccessBrush",
            InfoBarSeverity.Warning => "SystemFillColorCautionBrush",
            InfoBarSeverity.Error => "SystemFillColorCriticalBrush",
            _ => "AccentFillColorDefaultBrush"
        };
        return Application.Current.Resources.TryGetValue(key, out var value) ? value as Brush : null;
    }
}