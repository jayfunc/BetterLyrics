using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using Microsoft.Graphics.Canvas.Effects;
using System;
using Windows.UI;

namespace BetterLyrics.WinUI3.Models.Lyrics;

public partial class RenderLyricsRegion : IDisposable
{
    public RenderLyricsRegion(ICanvasImage cachedFill, ICanvasImage? cachedStroke)
    {
        FinalFillEffect = new AlphaMaskEffect { AlphaMask = cachedFill };

        if (cachedStroke != null)
        {
            FinalStrokeEffect = new AlphaMaskEffect { AlphaMask = cachedStroke };
            CombinedEffect = new CompositeEffect
            {
                Sources = { FinalStrokeEffect, FinalFillEffect },
                Mode = CanvasComposite.SourceOver
            };
        }
    }

    public AlphaMaskEffect FinalFillEffect { get; }
    public AlphaMaskEffect? FinalStrokeEffect { get; }
    public CompositeEffect? CombinedEffect { get; }

    private CanvasDevice? _fadeBrushDevice;
    private CanvasLinearGradientBrush? _fillFadeBrush;
    private CanvasLinearGradientBrush? _strokeFadeBrush;
    private Color _fillFadeStart;
    private Color _fillFadeEnd;
    private Color _strokeFadeStart;
    private Color _strokeFadeEnd;

    public CanvasLinearGradientBrush GetFillFadeBrush(ICanvasResourceCreator resourceCreator, CanvasDevice device,
        Color start, Color end)
    {
        EnsureFadeBrushDevice(device);

        if (_fillFadeBrush == null || !_fillFadeStart.Equals(start) || !_fillFadeEnd.Equals(end))
        {
            _fillFadeBrush?.Dispose();
            _fillFadeBrush = CreateFadeBrush(resourceCreator, start, end);
            _fillFadeStart = start;
            _fillFadeEnd = end;
        }

        return _fillFadeBrush;
    }

    public CanvasLinearGradientBrush GetStrokeFadeBrush(ICanvasResourceCreator resourceCreator, CanvasDevice device,
        Color start, Color end)
    {
        EnsureFadeBrushDevice(device);

        if (_strokeFadeBrush == null || !_strokeFadeStart.Equals(start) || !_strokeFadeEnd.Equals(end))
        {
            _strokeFadeBrush?.Dispose();
            _strokeFadeBrush = CreateFadeBrush(resourceCreator, start, end);
            _strokeFadeStart = start;
            _strokeFadeEnd = end;
        }

        return _strokeFadeBrush;
    }

    private void EnsureFadeBrushDevice(CanvasDevice device)
    {
        if (ReferenceEquals(_fadeBrushDevice, device))
        {
            return;
        }

        ReleaseFadeBrushes();
        _fadeBrushDevice = device;
    }

    public void ReleaseFadeBrushes()
    {
        _fillFadeBrush?.Dispose();
        _fillFadeBrush = null;
        _strokeFadeBrush?.Dispose();
        _strokeFadeBrush = null;
        _fadeBrushDevice = null;
    }

    private static CanvasLinearGradientBrush CreateFadeBrush(ICanvasResourceCreator resourceCreator, Color start,
        Color end) =>
        new(resourceCreator, new[]
        {
            new CanvasGradientStop { Position = 0f, Color = start },
            new CanvasGradientStop { Position = 1f, Color = end }
        });

    public void Dispose()
    {
        FinalFillEffect?.Dispose();
        FinalStrokeEffect?.Dispose();
        CombinedEffect?.Dispose();
        ReleaseFadeBrushes();
    }
}