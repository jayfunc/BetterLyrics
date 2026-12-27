using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using System;
using System.Diagnostics;
using Windows.Foundation;
using Windows.Graphics;

namespace BetterLyrics.WinUI3.Helpers;

public sealed class TitleBarPassthroughRegion
{
    private readonly FrameworkElement _target;
    private InputNonClientPointerSource? _nonClientPointerSource;
    private RectInt32 _rect;
    private bool _isRegionSet;
    private XamlRoot? _attachedXamlRoot;

    public TitleBarPassthroughRegion(FrameworkElement target)
    {
        _target = target;
        _target.Loaded += Target_Loaded;
        _target.Unloaded += Target_Unloaded;
    }

    private void Target_Loaded(object sender, RoutedEventArgs e)
    {
        _target.LayoutUpdated += Target_LayoutUpdated;
        _attachedXamlRoot = _target.XamlRoot;
        if (_attachedXamlRoot != null)
        {
            _attachedXamlRoot.Changed += XamlRoot_Changed;
        }
        Update();
    }

    private void Target_Unloaded(object sender, RoutedEventArgs e)
    {
        _target.LayoutUpdated -= Target_LayoutUpdated;
        if (_attachedXamlRoot != null)
        {
            _attachedXamlRoot.Changed -= XamlRoot_Changed;
            _attachedXamlRoot = null;
        }
        Clear();
    }

    private void Target_LayoutUpdated(object? sender, object e) => Update();

    private void XamlRoot_Changed(XamlRoot sender, XamlRootChangedEventArgs args) => Update();

    private void Update()
    {
        var xamlRoot = _target.XamlRoot;
        if (xamlRoot == null || !_target.IsLoaded ||
            _target.ActualWidth <= 0 || _target.ActualHeight <= 0)
        {
            return;
        }

        try
        {
            var bounds = _target.TransformToVisual(null).TransformBounds(
                new Rect(0, 0, _target.ActualWidth, _target.ActualHeight));
            var scale = xamlRoot.RasterizationScale;
            var rect = new RectInt32(
                (int)Math.Floor(bounds.X * scale),
                (int)Math.Floor(bounds.Y * scale),
                (int)Math.Ceiling(bounds.Width * scale),
                (int)Math.Ceiling(bounds.Height * scale));

            if (_isRegionSet && rect.Equals(_rect)) return;

            _nonClientPointerSource ??=
                InputNonClientPointerSource.GetForWindowId(xamlRoot.ContentIslandEnvironment.AppWindowId);
            if (_nonClientPointerSource == null) return;

            _nonClientPointerSource.SetRegionRects(NonClientRegionKind.Passthrough, [rect]);
            _rect = rect;
            _isRegionSet = true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"TitleBarPassthroughRegion.Update: {ex}");
        }
    }

    private void Clear()
    {
        if (!_isRegionSet) return;

        try
        {
            _nonClientPointerSource?.ClearRegionRects(NonClientRegionKind.Passthrough);
        }
        catch (Exception)
        {
        }

        _isRegionSet = false;
        _nonClientPointerSource = null;
    }
}
