using BetterLyrics.Core.Models.Settings;
using BetterLyrics.WinUI3.Shaders;
using ComputeSharp.D2D1.WinUI;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI;
using System;
using System.Numerics;
using Windows.Foundation;
using Windows.Graphics.DirectX;

namespace BetterLyrics.WinUI3.Renderer;

public sealed partial class VisualStyleRenderer : IDisposable
{
    private const int GrainTextureSize = 256;

    private CanvasRenderTarget? _sceneTarget;
    private CanvasRenderTarget? _quantizeTarget;
    private PixelShaderEffect<PaletteQuantizationEffect>? _quantizeEffect;
    private CanvasBitmap? _grainTexture;
    private CanvasImageBrush? _grainBrush;
    private CanvasImageBrush? _sceneMaskBrush;
    private CanvasBitmap? _sceneMaskSource;
    private CanvasRadialGradientBrush? _vignetteBrush;
    private float _vignetteWidth;
    private float _vignetteHeight;
    private float _vignetteAmount;
    private readonly Random _random = new();

    public void ResetDeviceResources()
    {
        _quantizeEffect?.Dispose();
        _quantizeEffect = null;
        _grainTexture?.Dispose();
        _grainTexture = null;
        _grainBrush?.Dispose();
        _grainBrush = null;
        _sceneMaskBrush?.Dispose();
        _sceneMaskBrush = null;
        _sceneMaskSource = null;
        _vignetteBrush?.Dispose();
        _vignetteBrush = null;
        _sceneTarget?.Dispose();
        _sceneTarget = null;
        _quantizeTarget?.Dispose();
        _quantizeTarget = null;
    }

    public void Dispose() => ResetDeviceResources();

    /// <summary>
    /// Renders the scene offscreen, applies pixelation/quantization, then draws it back with
    /// optional scanline, film grain and vignette overlays. Overlays are masked by the scene
    /// alpha so transparent window areas keep showing the desktop untouched.
    /// </summary>
    public void Draw(ICanvasAnimatedControl sender, CanvasDrawingSession ds, Rect bounds, VisualStyleSettings style,
        Action<CanvasDrawingSession> drawScene)
    {
        var block = style.IsPixelationEnabled ? Math.Clamp(style.PixelationBlockSize, 2, 16) : 1;
        var sceneDpi = 96f / block;

        var scene = EnsureTarget(sender, ref _sceneTarget, bounds, sceneDpi);
        using (var sceneDs = scene.CreateDrawingSession())
        {
            sceneDs.Clear(Colors.Transparent);
            drawScene(sceneDs);
        }

        CanvasBitmap source = scene;
        if (style.IsPaletteQuantizationEnabled)
        {
            var quantized = EnsureTarget(sender, ref _quantizeTarget, bounds, sceneDpi);
            _quantizeEffect ??= new PixelShaderEffect<PaletteQuantizationEffect>();
            _quantizeEffect.ConstantBuffer = new PaletteQuantizationEffect(
                Math.Clamp(style.QuantizationLevels, 2, 16) - 1);
            _quantizeEffect.Sources[0] = scene;

            using (var quantizeDs = quantized.CreateDrawingSession())
            {
                quantizeDs.Clear(Colors.Transparent);
                quantizeDs.DrawImage(_quantizeEffect);
            }

            source = quantized;
        }

        ds.DrawImage(source, bounds, source.Bounds, 1f, CanvasImageInterpolation.NearestNeighbor);

        if (!style.IsScanlineEnabled && !style.IsFilmLookEnabled)
            return;

        var maskBrush = EnsureSceneMask(sender, source);
        using (ds.CreateLayer(maskBrush))
        {
            if (style.IsScanlineEnabled)
                DrawScanlines(sender, ds, bounds, style.ScanlineStrength);

            if (style.IsFilmLookEnabled)
            {
                DrawFilmGrain(sender, ds, bounds, style.FilmStrength);
                DrawVignette(sender, ds, bounds, style.FilmStrength);
            }
        }
    }

    private static CanvasRenderTarget EnsureTarget(ICanvasAnimatedControl sender, ref CanvasRenderTarget? target,
        Rect bounds, float dpi)
    {
        if (target == null ||
            target.Dpi != dpi ||
            Math.Abs(target.Size.Width - bounds.Width) > 0.5 ||
            Math.Abs(target.Size.Height - bounds.Height) > 0.5)
        {
            target?.Dispose();
            // FP16 keeps HDR highlight values intact when the HDR lyrics presenter feeds us its scene.
            target = new CanvasRenderTarget(sender, (float)bounds.Width, (float)bounds.Height, dpi,
                DirectXPixelFormat.R16G16B16A16Float, CanvasAlphaMode.Premultiplied);
        }

        return target;
    }

    private CanvasImageBrush EnsureSceneMask(ICanvasResourceCreator sender, CanvasBitmap source)
    {
        if (!ReferenceEquals(_sceneMaskSource, source))
        {
            _sceneMaskBrush?.Dispose();
            _sceneMaskBrush = new CanvasImageBrush(sender, source)
            {
                ExtendX = CanvasEdgeBehavior.Clamp,
                ExtendY = CanvasEdgeBehavior.Clamp
            };
            _sceneMaskSource = source;
        }

        return _sceneMaskBrush!;
    }

    private static void DrawScanlines(ICanvasAnimatedControl sender, CanvasDrawingSession ds, Rect bounds,
        int strength)
    {
        var alpha = Math.Clamp(strength, 0, 100) / 100f * 0.45f;
        if (alpha <= 0) return;

        var scale = Math.Max(1f, sender.Dpi / 96f);
        var heightInPixels = (int)Math.Ceiling(bounds.Height * scale);
        var lineHeight = 1f / scale;
        var color = ColorHelper.FromArgb((byte)(alpha * 255), 0, 0, 0);

        var previousAntialiasing = ds.Antialiasing;
        ds.Antialiasing = CanvasAntialiasing.Aliased;
        for (var y = 0; y < heightInPixels; y += 3)
            ds.FillRectangle((float)bounds.X, (float)(bounds.Y + y / scale), (float)bounds.Width, lineHeight, color);
        ds.Antialiasing = previousAntialiasing;
    }

    private void DrawFilmGrain(ICanvasAnimatedControl sender, CanvasDrawingSession ds, Rect bounds, int strength)
    {
        var amount = Math.Clamp(strength, 0, 100) / 100f;
        if (amount <= 0) return;

        _grainTexture ??= CreateGrainTexture(sender);
        _grainBrush ??= new CanvasImageBrush(sender, _grainTexture)
        {
            ExtendX = CanvasEdgeBehavior.Wrap,
            ExtendY = CanvasEdgeBehavior.Wrap
        };

        _grainBrush.Opacity = amount * 0.15f;
        _grainBrush.Transform = Matrix3x2.CreateTranslation(
            (float)_random.NextDouble() * GrainTextureSize,
            (float)_random.NextDouble() * GrainTextureSize);
        ds.FillRectangle(bounds, _grainBrush);
    }

    private void DrawVignette(ICanvasAnimatedControl sender, CanvasDrawingSession ds, Rect bounds, int strength)
    {
        var amount = Math.Clamp(strength, 0, 100) / 100f;
        if (amount <= 0) return;

        var width = (float)bounds.Width;
        var height = (float)bounds.Height;
        if (_vignetteBrush == null || _vignetteWidth != width || _vignetteHeight != height ||
            _vignetteAmount != amount)
        {
            _vignetteBrush?.Dispose();
            _vignetteBrush = new CanvasRadialGradientBrush(sender, new[]
                {
                    new CanvasGradientStop { Position = 0f, Color = ColorHelper.FromArgb(0, 0, 0, 0) },
                    new CanvasGradientStop
                    {
                        Position = 1f, Color = ColorHelper.FromArgb((byte)(amount * 0.85f * 255), 0, 0, 0)
                    }
                })
            {
                Center = new Vector2(width / 2, height / 2),
                RadiusX = width * 0.62f,
                RadiusY = height * 0.62f
            };
            _vignetteWidth = width;
            _vignetteHeight = height;
            _vignetteAmount = amount;
        }

        ds.FillRectangle(bounds, _vignetteBrush);
    }

    private static CanvasBitmap CreateGrainTexture(ICanvasResourceCreator sender)
    {
        const int size = GrainTextureSize;
        var bytes = new byte[size * size * 4];
        var random = new Random(1234);
        for (var i = 0; i < size * size; i++)
        {
            var value = (byte)random.Next(0, 256);
            var offset = i * 4;
            bytes[offset] = value;
            bytes[offset + 1] = value;
            bytes[offset + 2] = value;
            bytes[offset + 3] = 255;
        }

        return CanvasBitmap.CreateFromBytes(sender, bytes, size, size,
            DirectXPixelFormat.B8G8R8A8UIntNormalized);
    }
}
