using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using Windows.Foundation;
using Windows.Graphics;

namespace BetterLyrics.WinUI3.Helpers;

public sealed class TitleBarPassthroughRegion
{
    private readonly FrameworkElement[] _targets;
    private readonly List<FrameworkElement> _loadedTargets = [];
    private InputNonClientPointerSource? _nonClientPointerSource;
    private RectInt32[] _rects = [];
    private bool _isRegionSet;
    private XamlRoot? _attachedXamlRoot;

    public TitleBarPassthroughRegion(params FrameworkElement[] targets)
    {
        _targets = targets;
        foreach (var target in targets)
        {
            target.Loaded += Target_Loaded;
            target.Unloaded += Target_Unloaded;
        }
    }

    private void Target_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement target || _loadedTargets.Contains(target))
        {
            return;
        }

        _loadedTargets.Add(target);
        target.LayoutUpdated += Target_LayoutUpdated;
        target.SizeChanged += Target_SizeChanged;
        AttachXamlRoot(target.XamlRoot);
        Update();
    }

    private void Target_Unloaded(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement target)
        {
            return;
        }

        target.LayoutUpdated -= Target_LayoutUpdated;
        target.SizeChanged -= Target_SizeChanged;
        _loadedTargets.Remove(target);

        if (_loadedTargets.Count == 0)
        {
            DetachXamlRoot();
            Clear();
        }
        else
        {
            Update();
        }
    }

    private void AttachXamlRoot(XamlRoot? xamlRoot)
    {
        if (_attachedXamlRoot == xamlRoot)
        {
            return;
        }

        DetachXamlRoot();
        _attachedXamlRoot = xamlRoot;

        if (_attachedXamlRoot != null)
        {
            _attachedXamlRoot.Changed += XamlRoot_Changed;
        }
    }

    private void DetachXamlRoot()
    {
        if (_attachedXamlRoot != null)
        {
            _attachedXamlRoot.Changed -= XamlRoot_Changed;
            _attachedXamlRoot = null;
        }
    }

    private void Target_LayoutUpdated(object? sender, object e) => Update();

    private void Target_SizeChanged(object sender, SizeChangedEventArgs e) => Update();

    private void XamlRoot_Changed(XamlRoot sender, XamlRootChangedEventArgs args) => Update();

    public void Refresh() => Update();

    private void Update()
    {
        var xamlRoot = _attachedXamlRoot;
        if (xamlRoot == null)
        {
            return;
        }

        try
        {
            var scale = xamlRoot.RasterizationScale;
            var rects = new List<RectInt32>(_loadedTargets.Count);

            foreach (var target in _loadedTargets)
            {
                // Collapsed elements may keep their last ActualWidth, so Visibility must be checked as well
                if (!target.IsLoaded || target.Visibility != Visibility.Visible ||
                    target.ActualWidth <= 0 || target.ActualHeight <= 0)
                {
                    continue;
                }

                var bounds = target.TransformToVisual(null).TransformBounds(
                    new Rect(0, 0, target.ActualWidth, target.ActualHeight));
                rects.Add(new RectInt32(
                    (int)Math.Floor(bounds.X * scale),
                    (int)Math.Floor(bounds.Y * scale),
                    (int)Math.Ceiling(bounds.Width * scale),
                    (int)Math.Ceiling(bounds.Height * scale)));
            }

            if (rects.Count == 0)
            {
                Clear();
                return;
            }

            var newRects = rects.ToArray();
            if (_isRegionSet && RectsEqual(newRects, _rects))
            {
                return;
            }

            _nonClientPointerSource ??=
                InputNonClientPointerSource.GetForWindowId(xamlRoot.ContentIslandEnvironment.AppWindowId);
            if (_nonClientPointerSource == null)
            {
                return;
            }

            _nonClientPointerSource.SetRegionRects(NonClientRegionKind.Passthrough, newRects);
            _rects = newRects;
            _isRegionSet = true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"TitleBarPassthroughRegion.Update: {ex}");
        }
    }

    private static bool RectsEqual(RectInt32[] a, RectInt32[] b)
    {
        if (a.Length != b.Length)
        {
            return false;
        }

        for (var i = 0; i < a.Length; i++)
        {
            if (!a[i].Equals(b[i]))
            {
                return false;
            }
        }
        return true;
    }

    private void Clear()
    {
        if (!_isRegionSet)
        {
            return;
        }

        try
        {
            _nonClientPointerSource?.ClearRegionRects(NonClientRegionKind.Passthrough);
        }
        catch (Exception)
        {
        }

        _rects = [];
        _isRegionSet = false;
        _nonClientPointerSource = null;
    }
}
