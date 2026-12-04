using BetterLyrics.WinUI3.Extensions;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;
using System;
using Windows.Foundation;

namespace BetterLyrics.WinUI3.Models.Lyrics;

internal enum TextEffectSlot
{
    Primary = 0,
    Secondary = 1,
    Tertiary = 2
}

/// <summary>
/// 逐帧复用的裁剪/模糊/透明效果链，避免每帧为每行文字新建 Win2D 效果对象。
/// </summary>
internal sealed partial class CachedImageEffects : IDisposable
{
    private readonly CropEffect _crop = new() { BorderMode = EffectBorderMode.Hard };
    private readonly GaussianBlurEffect _blur;
    private readonly OpacityEffect _opacity;

    public CachedImageEffects()
    {
        _blur = new GaussianBlurEffect { BorderMode = EffectBorderMode.Soft, Source = _crop };
        _opacity = new OpacityEffect { Source = _blur };
    }

    public CanvasDevice? Device { get; private set; }

    public bool MatchesDevice(CanvasDevice device) => ReferenceEquals(Device, device);

    public void SetDevice(CanvasDevice device) => Device = device;

    public void Draw(CanvasDrawingSession ds, ICanvasImage source, Rect sourceRect, Rect destinationRect,
        double blur, double opacity)
    {
        _crop.Source = source;
        _crop.SourceRectangle = sourceRect;
        _blur.BlurAmount = (float)blur;
        _opacity.Opacity = (float)opacity;

        var padding = blur * 3;
        ds.DrawImage(_opacity, destinationRect.Extend(padding), sourceRect.Extend(padding));
    }

    public void Dispose()
    {
        _opacity.Dispose();
        _blur.Dispose();
        _crop.Dispose();
    }
}