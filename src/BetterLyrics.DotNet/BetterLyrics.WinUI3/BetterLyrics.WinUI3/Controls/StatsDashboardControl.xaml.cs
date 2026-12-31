using BetterLyrics.Core.Models;
using BetterLyrics.Core.ViewModels;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using System;
using System.ComponentModel;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace BetterLyrics.WinUI3.Controls;

public sealed partial class StatsDashboardControl : BaseUserControl
{
    private const double WideLayoutBreakpoint = 1280;
    private const double StackedHeaderBreakpoint = 1024;
    private const double CompactPageBreakpoint = 700;

    private readonly DispatcherTimer _heatmapHoverTimer;
    private VariableSizedWrapGrid? _currentWrapGrid;
    private bool? _isWideLayout;
    private bool? _isCompactPage;
    private bool? _isHeaderStacked;

    public StatsDashboardControlViewModel ViewModel => (StatsDashboardControlViewModel)DataContext;

    public StatsDashboardControl()
    {
        InitializeComponent();
        DataContext = Ioc.Default.GetRequiredService<StatsDashboardControlViewModel>();
        _heatmapHoverTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
#if DEBUG
        GenerateTestDataButton.Visibility = Visibility.Visible;
#endif
    }

    protected override void BindGeneratedControls()
    {
        Bindings?.Update();
    }

    protected override void UnbindGeneratedControls()
    {
        Bindings?.StopTracking();
    }

    protected override void OnLoaded()
    {
        _heatmapHoverTimer.Tick -= HeatmapHoverTimer_Tick;
        _heatmapHoverTimer.Tick += HeatmapHoverTimer_Tick;

        ViewModel.PropertyChanged -= ViewModel_PropertyChanged;
        ViewModel.PropertyChanged += ViewModel_PropertyChanged;

        DispatcherQueue.TryEnqueue(() =>
        {
            UpdateResponsiveLayout(RootGrid.ActualWidth);
            UpdateItemLayouts();
        });
    }

    protected override void OnUnloaded()
    {
        _heatmapHoverTimer.Tick -= HeatmapHoverTimer_Tick;
        _heatmapHoverTimer.Stop();
        ViewModel.PropertyChanged -= ViewModel_PropertyChanged;
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(StatsDashboardControlViewModel.SourceSeries)
            or nameof(StatsDashboardControlViewModel.TopArtists)
            or nameof(StatsDashboardControlViewModel.TopSongs)
            or nameof(StatsDashboardControlViewModel.HasData))
        {
            DispatcherQueue.TryEnqueue(UpdateItemLayouts);
        }
    }

    private void RootGrid_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateResponsiveLayout(e.NewSize.Width);
    }

    private void ArtistsRepeater_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateArtistsLayout();
    }

    private void TracksRepeater_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateTracksLayout();
    }

    private void SourcesRepeater_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateSourcesLayout();
    }

    private void UpdateResponsiveLayout(double width)
    {
        if (width <= 0)
        {
            return;
        }

        var stackedHeader = width < StackedHeaderBreakpoint;
        var wide = width >= WideLayoutBreakpoint;
        var compact = width < CompactPageBreakpoint;

        if (_isCompactPage != compact)
        {
            _isCompactPage = compact;
            RootGrid.Padding = compact
                ? new Thickness(16, 20, 16, 36)
                : new Thickness(36);
        }

        if (_isHeaderStacked != stackedHeader)
        {
            _isHeaderStacked = stackedHeader;
            ApplyHeaderLayout(stackedHeader);
        }

        if (_isWideLayout != wide)
        {
            _isWideLayout = wide;
            ApplyDashboardLayout(wide);
        }

        DispatcherQueue.TryEnqueue(UpdateItemLayouts);
    }

    private void ApplyHeaderLayout(bool stacked)
    {
        if (stacked)
        {
            Grid.SetRow(HeaderRight, 1);
            Grid.SetColumn(HeaderRight, 0);
            Grid.SetColumnSpan(HeaderRight, 2);
            HeaderRight.HorizontalAlignment = HorizontalAlignment.Stretch;
            Grid.SetColumnSpan(TitleBlock, 2);

            StatsDivider.Visibility = Visibility.Visible;

            StatColumn0.Width = new GridLength(1, GridUnitType.Star);
            StatColumn1.Width = new GridLength(1, GridUnitType.Star);
            StatColumn2.Width = new GridLength(1, GridUnitType.Star);

            StatBorder0.Padding = new Thickness(0, 0, 12, 0);
            StatBorder1.Padding = new Thickness(12, 0, 12, 0);
            StatBorder2.Padding = new Thickness(12, 0, 0, 0);
        }
        else
        {
            Grid.SetRow(HeaderRight, 0);
            Grid.SetColumn(HeaderRight, 1);
            Grid.SetColumnSpan(HeaderRight, 1);
            HeaderRight.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumnSpan(TitleBlock, 1);

            StatsDivider.Visibility = Visibility.Collapsed;

            StatColumn0.Width = GridLength.Auto;
            StatColumn1.Width = GridLength.Auto;
            StatColumn2.Width = GridLength.Auto;

            StatBorder0.Padding = new Thickness(0, 0, 24, 0);
            StatBorder1.Padding = new Thickness(16, 0, 24, 0);
            StatBorder2.Padding = new Thickness(16, 0, 0, 0);
        }
    }

    private void ApplyDashboardLayout(bool wide)
    {
        if (wide)
        {
            PlaceCard(HeatmapCard, 0, 0, 8);
            PlaceCard(HourlyCard, 0, 8, 4);
            PlaceCard(ArtistsCard, 1, 0, 5);
            PlaceCard(TracksCard, 1, 5, 7);
            PlaceCard(SourcesCard, 2, 0, 12);
        }
        else
        {
            PlaceCard(HeatmapCard, 0, 0, 12);
            PlaceCard(HourlyCard, 1, 0, 12);
            PlaceCard(ArtistsCard, 2, 0, 12);
            PlaceCard(TracksCard, 3, 0, 12);
            PlaceCard(SourcesCard, 4, 0, 12);
        }
    }

    private static void PlaceCard(FrameworkElement card, int row, int column, int columnSpan)
    {
        Grid.SetRow(card, row);
        Grid.SetColumn(card, column);
        Grid.SetColumnSpan(card, columnSpan);
    }

    private void UpdateItemLayouts()
    {
        UpdateArtistsLayout();
        UpdateTracksLayout();
        UpdateSourcesLayout();
    }

    private void UpdateArtistsLayout()
    {
        if (ArtistsRepeater.Layout is not UniformGridLayout layout)
        {
            return;
        }

        var width = ArtistsRepeater.ActualWidth;
        if (width <= 0)
        {
            return;
        }

        var columns = width >= 820 ? 6 : width >= 430 ? 4 : width >= 340 ? 3 : 2;
        if (_isCompactPage == true && width < 560)
        {
            columns = 3;
        }

        var gap = layout.MinColumnSpacing;
        layout.MinItemWidth = Math.Max(48, (width - gap * (columns - 1)) / columns - 0.5);
        ArtistsRepeater.InvalidateMeasure();
    }

    private void UpdateTracksLayout()
    {
        if (TracksRepeater.Layout is not UniformGridLayout layout)
        {
            return;
        }

        var width = TracksRepeater.ActualWidth;
        if (width <= 0)
        {
            return;
        }

        var count = ViewModel.TopSongs?.Count ?? 0;
        if (count <= 0)
        {
            return;
        }

        const double minItemWidth = 220;
        const double gap = 18;
        var fitColumns = Math.Max(1, (int)((width + gap) / (minItemWidth + gap)));
        var columns = Math.Min(count, fitColumns);
        layout.MinColumnSpacing = columns == 1 ? 0 : gap;
        layout.MinItemWidth = columns <= 1
            ? width
            : Math.Max(160, (width - gap * (columns - 1)) / columns - 0.5);
        layout.MinRowSpacing = _isWideLayout == true ? 10 : 8;
        TracksRepeater.InvalidateMeasure();
    }

    private void UpdateSourcesLayout()
    {
        if (SourcesRepeater.Layout is not UniformGridLayout layout)
        {
            return;
        }

        var width = SourcesRepeater.ActualWidth;
        if (width <= 0)
        {
            return;
        }

        if (ViewModel.SourceSeries?.Count <= 0)
        {
            return;
        }

        const double minItemWidth = 260;
        var gap = layout.MinColumnSpacing;
        var columns = Math.Max(1, (int)((width + gap) / (minItemWidth + gap)));
        layout.MinItemWidth = columns <= 1
            ? width
            : Math.Max(160, (width - gap * (columns - 1)) / columns - 0.5);
        SourcesRepeater.InvalidateMeasure();
    }

    private void HeatmapHoverTimer_Tick(object? sender, object e)
    {
        _heatmapHoverTimer.Stop();
        if (_currentWrapGrid != null)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(_currentWrapGrid); i++)
            {
                var child = VisualTreeHelper.GetChild(_currentWrapGrid, i);
                var border = FindVisualChild<Border>(child);
                if (border != null && border.DataContext is HeatmapNode node)
                {
                    AnimateOpacity(border, node.Opacity);
                }
            }
        }
    }

    private void AnimateOpacity(UIElement element, double toOpacity)
    {
        var storyboard = new Storyboard();
        var animation = new DoubleAnimation
        {
            To = toOpacity,
            Duration = new Duration(TimeSpan.FromMilliseconds(200)),
            EasingFunction = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 4 }
        };
        Storyboard.SetTarget(animation, element);
        Storyboard.SetTargetProperty(animation, "Opacity");
        storyboard.Children.Add(animation);
        storyboard.Begin();
    }

    private T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T t)
            {
                return t;
            }

            var result = FindVisualChild<T>(child);
            if (result != null)
            {
                return result;
            }
        }
        return null;
    }

    private void HeatmapNode_PointerEntered(object sender, PointerRoutedEventArgs e)
    {
        if (sender is Border hoveredBorder)
        {
            _heatmapHoverTimer.Stop();
            var wrapGrid = VisualTreeHelper.GetParent(hoveredBorder);
            while (wrapGrid != null && !(wrapGrid is VariableSizedWrapGrid))
            {
                wrapGrid = VisualTreeHelper.GetParent(wrapGrid);
            }
            if (wrapGrid != null)
            {
                _currentWrapGrid = (VariableSizedWrapGrid)wrapGrid;
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(wrapGrid); i++)
                {
                    var child = VisualTreeHelper.GetChild(wrapGrid, i);
                    var border = FindVisualChild<Border>(child);
                    if (border != null && border != hoveredBorder && border.DataContext is BetterLyrics.Core.Models.HeatmapNode node)
                    {
                        AnimateOpacity(border, node.Opacity * 0.3);
                    }
                    else if (border == hoveredBorder && border.DataContext is BetterLyrics.Core.Models.HeatmapNode node2)
                    {
                        AnimateOpacity(border, node2.Opacity);
                    }
                }
            }
        }
    }

    private void HeatmapNode_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        _heatmapHoverTimer.Start();
    }

    private void PlayStoryButton_Click(object sender, RoutedEventArgs e)
    {
        StoryViewer.Visibility = Visibility.Visible;
        StoryViewer.StartStory(ViewModel);
    }

    private void ArtistImageProvidersButton_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.RefreshArtistImageProviderAvailability();
    }

    private void ArtistImageSearchProvidersListView_DragItemsCompleted(ListViewBase sender,
        DragItemsCompletedEventArgs args)
    {
        ViewModel.ArtistImageSearchProviders?.Refresh();
    }

    private void StoryViewer_CloseRequested()
    {
        StoryViewer.Visibility = Visibility.Collapsed;
    }
}
