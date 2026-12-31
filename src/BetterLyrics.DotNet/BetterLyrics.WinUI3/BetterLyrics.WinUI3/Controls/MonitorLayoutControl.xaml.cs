using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Models.Domain;
using BetterLyrics.WinUI3.Hooks;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace BetterLyrics.WinUI3.Controls;

public sealed partial class MonitorLayoutControl : UserControl
{
    private readonly IMonitorProvider _monitorProvider = Ioc.Default.GetRequiredService<IMonitorProvider>();
    private readonly ILocalizationService _localizationService = Ioc.Default.GetRequiredService<ILocalizationService>();

    public MonitorLayoutControl()
    {
        InitializeComponent();
        Loaded += MonitorLayoutControl_Loaded;
        Unloaded += MonitorLayoutControl_Unloaded;
        SizeChanged += MonitorLayoutControl_SizeChanged;
    }

    private void MonitorLayoutControl_Loaded(object sender, RoutedEventArgs e)
    {
        _monitorProvider.MonitorsChanged += MonitorProvider_MonitorsChanged;
        RenderMonitors();
    }

    private void MonitorLayoutControl_Unloaded(object sender, RoutedEventArgs e)
    {
        _monitorProvider.MonitorsChanged -= MonitorProvider_MonitorsChanged;
    }

    private void MonitorProvider_MonitorsChanged(object? sender, EventArgs e)
    {
        // Wait a bit to ensure Windows display topology is fully updated
        Task.Run(async () =>
        {
            await Task.Delay(500);
            DispatcherQueue.TryEnqueue(() =>
            {
                RenderMonitors();
            });
        });
    }

    private void MonitorLayoutControl_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        RenderMonitors();
    }

    private sealed record LayoutBox(string Name, double X, double Y, double Width, double Height,
        bool IsPrimary, bool IsActive);

    private sealed class LayoutGroup(string name, double x, double y, double width, double height,
        bool isPrimary, bool isActive)
    {
        public string Name { get; } = name;
        public double X { get; set; } = x;
        public double Y { get; } = y;
        public double Width { get; } = width;
        public double Height { get; } = height;
        public bool IsPrimary { get; } = isPrimary;
        public bool IsActive { get; } = isActive;
    }

    private void RenderMonitors()
    {
        MonitorCanvas.Children.Clear();

        var availableWidth = ActualWidth;
        if (availableWidth <= 0)
        {
            return;
        }

        var boxes = BuildLayoutBoxes();
        if (boxes.Count == 0)
        {
            return;
        }

        // Displays that share a source (mirrored/cloned) collapse into one logical box; distinct
        // displays keep their own box even when the API reports identical bounds for them.
        var groups = boxes
            .GroupBy(b => b.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => new LayoutGroup(
                g.Key,
                g.Min(b => b.X),
                g.Min(b => b.Y),
                g.Max(b => b.X + b.Width) - g.Min(b => b.X),
                g.Max(b => b.Y + b.Height) - g.Min(b => b.Y),
                g.Any(b => b.IsPrimary),
                g.Any(b => b.IsActive)))
            .ToList();

        // A connected-but-disabled display has no reliable on-screen position and can be reported
        // on top of the active one. Nudge overlapping boxes aside so every monitor stays visible
        // instead of being hidden behind another.
        ResolveOverlaps(groups);

        var minX = groups.Min(m => m.X);
        var minY = groups.Min(m => m.Y);
        var maxX = groups.Max(m => m.X + m.Width);
        var maxY = groups.Max(m => m.Y + m.Height);

        var totalWidth = maxX - minX;
        var totalHeight = maxY - minY;

        if (totalWidth <= 0 || totalHeight <= 0)
        {
            return;
        }

        // 根据控件实际可用宽度计算缩放，限制最大高度为 120
        var maxHeight = 120.0;
        var scaleX = (availableWidth - 48) / totalWidth; // 左右留 24 边距
        var scaleY = maxHeight / totalHeight;
        var scale = Math.Min(scaleX, scaleY);
        if (scale <= 0)
        {
            scale = scaleX;
        }

        MonitorCanvas.Width = totalWidth * scale;
        MonitorCanvas.Height = totalHeight * scale;

        foreach (var group in groups)
        {
            var rectWidth = group.Width * scale - 2;
            var rectHeight = group.Height * scale - 2;

            if (rectWidth <= 0 || rectHeight <= 0)
            {
                continue;
            }

            var isPrimary = group.IsPrimary;
            var isActive = group.IsActive;
            var displayName = group.Name;
            if (!isActive)
            {
                displayName = $"{displayName}\n{_localizationService.GetLocalizedString("MonitorInactiveBadge")}";
            }

            var rect = new Rectangle
            {
                Width = rectWidth,
                Height = rectHeight,
                Fill = isPrimary
                    ? (Brush)Application.Current.Resources["AccentAcrylicBackgroundFillColorDefaultBrush"]
                    : (Brush)Application.Current.Resources["CardBackgroundFillColorDefaultBrush"],
                Stroke = (Brush)Application.Current.Resources["ControlElevationBorderBrush"],
                StrokeThickness = 1,
                RadiusX = 4,
                RadiusY = 4
            };
            ToolTipService.SetToolTip(rect, displayName);

            // A connected display that is not part of the active desktop stays visible but is
            // dimmed (like the system display settings), instead of being hidden.
            if (!isActive)
            {
                rect.Opacity = 0.35;
                rect.StrokeDashArray = new DoubleCollection { 4, 3 };
            }

            var x = (group.X - minX) * scale + 1;
            var y = (group.Y - minY) * scale + 1;

            Canvas.SetLeft(rect, x);
            Canvas.SetTop(rect, y);

            MonitorCanvas.Children.Add(rect);

            var textBlock = new TextBlock
            {
                Text = displayName,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                Foreground = isPrimary
                    ? new SolidColorBrush(Colors.White)
                    : (Brush)Application.Current.Resources["TextFillColorPrimaryBrush"],
                FontSize = 12,
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextWrapping = TextWrapping.Wrap
            };
            if (!isActive)
            {
                textBlock.Opacity = 0.5;
            }

            ToolTipService.SetToolTip(textBlock, displayName);

            var textContainer = new Grid
            {
                Width = rectWidth,
                Height = rectHeight,
                Padding = new Thickness(4),
                Background = new SolidColorBrush(Colors.Transparent)
            };
            ToolTipService.SetToolTip(textContainer, displayName);
            textContainer.Children.Add(textBlock);

            Canvas.SetLeft(textContainer, x);
            Canvas.SetTop(textContainer, y);

            MonitorCanvas.Children.Add(textContainer);
        }
    }

    private static void ResolveOverlaps(List<LayoutGroup> groups)
    {
        const double gap = 8;
        var placed = new List<LayoutGroup>();

        // Keep active (and primary) displays at their real positions and move the rest aside.
        foreach (var group in groups
                     .OrderByDescending(g => g.IsActive)
                     .ThenByDescending(g => g.IsPrimary))
        {
            if (placed.Count > 0 && placed.Any(p => Overlaps(group, p)))
            {
                group.X = placed.Max(p => p.X + p.Width) + gap;
            }

            placed.Add(group);
        }
    }

    private static bool Overlaps(LayoutGroup a, LayoutGroup b)
    {
        return a.X < b.X + b.Width &&
               b.X < a.X + a.Width &&
               a.Y < b.Y + b.Height &&
               b.Y < a.Y + a.Height;
    }

    private List<LayoutBox> BuildLayoutBoxes()
    {
        var primaryDeviceName = _monitorProvider.GetPrimaryMonitorDeviceName();
        var boxes = new List<LayoutBox>();

        foreach (var monitor in DisplayConfigMonitorHook.GetLayoutMonitors())
        {
            // Only active displays have a meaningful on-screen source position in CCD. For a
            // connected-but-disabled display the last-known arrangement from the registry is
            // far more accurate, so prefer it there instead of the source mode position.
            var bounds = monitor.IsActive ? monitor.Bounds : AppRect.Empty;
            if (bounds.IsEmpty)
            {
                bounds = _monitorProvider.GetMonitorRectFromDeviceName(monitor.GdiDeviceName);
            }

            if (bounds.IsEmpty || bounds.Width <= 0 || bounds.Height <= 0)
            {
                continue;
            }

            var name = string.IsNullOrEmpty(monitor.GdiDeviceName) ? monitor.FriendlyName : monitor.GdiDeviceName;
            var isPrimary = monitor.IsActive &&
                            string.Equals(monitor.GdiDeviceName, primaryDeviceName,
                                StringComparison.OrdinalIgnoreCase);

            boxes.Add(new LayoutBox(name, bounds.X, bounds.Y, bounds.Width, bounds.Height, isPrimary,
                monitor.IsActive));
        }

        if (boxes.Count > 0)
        {
            return boxes;
        }

        // Fallback when the CCD layout is unavailable: draw the active monitors only.
        foreach (var name in _monitorProvider.GetMonitors()
                     .Select(m => m.GdiDeviceName)
                     .Where(name => !string.IsNullOrEmpty(name))
                     .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var rect = _monitorProvider.GetMonitorRectFromDeviceName(name);
            if (rect.Width <= 0 || rect.Height <= 0)
            {
                continue;
            }

            boxes.Add(new LayoutBox(name, rect.X, rect.Y, rect.Width, rect.Height,
                string.Equals(name, primaryDeviceName, StringComparison.OrdinalIgnoreCase), true));
        }

        return boxes;
    }
}
