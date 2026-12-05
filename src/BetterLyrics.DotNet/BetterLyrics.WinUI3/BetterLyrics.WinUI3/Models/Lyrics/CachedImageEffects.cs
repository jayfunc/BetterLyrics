using BetterLyrics.WinUI3.Extensions;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;
using System;
using Windows.Foundation;
using Windows.UI;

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
    // 与歌曲信息阴影保持同一换算：强度值映射为模糊半径与下移距离
    internal const float ShadowBlurFactor = 0.8f;
    internal const float ShadowOffsetFactor = 0.45f;
    internal const byte ShadowAlpha = 96;

    private readonly CropEffect _crop = new() { BorderMode = EffectBorderMode.Hard };
    private readonly GaussianBlurEffect _blur;
    private readonly OpacityEffect _opacity;
    private readonly ShadowEffect _shadow;

    public CachedImageEffects()
    {
        _blur = new GaussianBlurEffect { BorderMode = EffectBorderMode.Soft, Source = _crop };
        _opacity = new OpacityEffect { Source = _blur };
        _shadow = new ShadowEffect { Source = _opacity, Optimization = EffectOptimization.Speed };
    }

    public CanvasDevice? Device { get; private set; }

    public bool MatchesDevice(CanvasDevice device) => ReferenceEquals(Device, device);

    public void SetDevice(CanvasDevice device) => Device = device;

    public void Draw(CanvasDrawingSession ds, ICanvasImage source, Rect sourceRect, Rect destinationRect,
        double blur, double opacity, float shadowAmount)
    {
        _crop.Source = source;
        _crop.SourceRectangle = sourceRect;
        _blur.BlurAmount = (float)blur;
        _opacity.Opacity = (float)opacity;

        var padding = blur * 3;

        if (shadowAmount > 0)
        {
            var shadowBlur = shadowAmount * ShadowBlurFactor;
            _shadow.BlurAmount = shadowBlur;
            _shadow.ShadowColor = Color.FromArgb(ShadowAlpha, 0, 0, 0);

            // 阴影需要额外的模糊留白，否则会被源矩形裁掉边缘
            var shadowPadding = padding + shadowBlur * 3;
            var shadowDestination = destinationRect.Extend(shadowPadding)
                .AddY(shadowAmount * ShadowOffsetFactor);
            ds.DrawImage(_shadow, shadowDestination, sourceRect.Extend(shadowPadding));
        }

        ds.DrawImage(_opacity, destinationRect.Extend(padding), sourceRect.Extend(padding));
    }

    public void Dispose()
    {
        _shadow.Dispose();
        _opacity.Dispose();
        _blur.Dispose();
        _crop.Dispose();
    }
}
