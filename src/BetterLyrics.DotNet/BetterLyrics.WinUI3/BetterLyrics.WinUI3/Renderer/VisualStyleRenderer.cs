using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Models.Settings;
using BetterLyrics.WinUI3.Shaders;
using ComputeSharp.D2D1.WinUI;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI;
using System;
using System.Numerics;
using Windows.Foundation;
using Windows.Graphics.DirectX;

namespace BetterLyrics.WinUI3.Renderer;

public sealed partial class VisualStyleRenderer : IDisposable
{
    private const int ScanlinePeriodPixels = 3;
    private const float MaxAberrationOffsetDip = 4f;
    private const float MaxCurvatureCoefficient = 0.08f;
    private const int CurvatureMapLongSide = 192;

    private CanvasRenderTarget? _sceneTarget;
    private CanvasRenderTarget? _aberrationTarget;
    private CanvasRenderTarget? _styleTarget;
    private CanvasRenderTarget? _curvatureTarget;

    private PixelShaderEffect<SceneStyleEffect>? _styleEffect;
    private ColorMatrixEffect? _redChannelEffect;
    private ColorMatrixEffect? _greenChannelEffect;
    private ColorMatrixEffect? _blueChannelEffect;

    private DisplacementMapEffect? _curvatureEffect;
    private CanvasBitmap? _curvatureMap;
    private float _curvatureMapWidth;
    private float _curvatureMapHeight;

    private CanvasImageBrush? _sceneMaskBrush;
    private CanvasBitmap? _sceneMaskSource;

    private CanvasBitmap? _scanlineTexture;
    private CanvasImageBrush? _scanlineBrush;
    private float _scanlineScale;

    private CanvasRadialGradientBrush? _vignetteBrush;
    private float _vignetteWidth;
    private float _vignetteHeight;
    private float _vignetteAmount;

    public void ResetDeviceResources()
    {
        _styleEffect?.Dispose();
        _styleEffect = null;
        _redChannelEffect?.Dispose();
        _redChannelEffect = null;
        _greenChannelEffect?.Dispose();
        _greenChannelEffect = null;
        _blueChannelEffect?.Dispose();
        _blueChannelEffect = null;
        _curvatureEffect?.Dispose();
        _curvatureEffect = null;
        _curvatureMap?.Dispose();
        _curvatureMap = null;
        _scanlineTexture?.Dispose();
        _scanlineTexture = null;
        _scanlineBrush?.Dispose();
        _scanlineBrush = null;
        _scanlineScale = 0f;
        _sceneMaskBrush?.Dispose();
        _sceneMaskBrush = null;
        _sceneMaskSource = null;
        _vignetteBrush?.Dispose();
        _vignetteBrush = null;
        _sceneTarget?.Dispose();
        _sceneTarget = null;
        _aberrationTarget?.Dispose();
        _aberrationTarget = null;
        _styleTarget?.Dispose();
        _styleTarget = null;
        _curvatureTarget?.Dispose();
        _curvatureTarget = null;
    }

    public void Dispose() => ResetDeviceResources();

    /// <summary>
    /// Renders the scene offscreen, applies pixelation, chromatic aberration and the combined
    /// color/quantization/grain pass, then draws it back with optional scanline and vignette
    /// overlays. Overlays are masked by the scene alpha so transparent window areas keep
    /// showing the desktop untouched.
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

        if (style.IsChromaticAberrationEnabled && style.ChromaticAberrationStrength > 0)
        {
            var aberration = EnsureTarget(sender, ref _aberrationTarget, bounds, sceneDpi);
            DrawChromaticAberration(source, aberration,
                Math.Clamp(style.ChromaticAberrationStrength, 0, 100) / 100f * MaxAberrationOffsetDip);
            source = aberration;
        }
        else
        {
            DisposeTarget(ref _aberrationTarget);
        }

        var hasStylePass = style.IsPaletteQuantizationEnabled ||
                           style.IsFilmGrainEnabled ||
                           style.ColorGrade != ColorGradeType.None;
        if (hasStylePass)
        {
            var styled = EnsureTarget(sender, ref _styleTarget, bounds, sceneDpi);
            _styleEffect ??= new PixelShaderEffect<SceneStyleEffect>();
            _styleEffect.ConstantBuffer = new SceneStyleEffect(
                style.IsPaletteQuantizationEnabled ? Math.Clamp(style.QuantizationLevels, 2, 16) - 1 : 0f,
                style.IsQuantizationDitherEnabled,
                (int)style.ColorGrade,
                Math.Clamp(style.ColorGradeStrength, 0, 100) / 100f,
                style.IsFilmGrainEnabled ? Math.Clamp(style.FilmGrainStrength, 0, 100) / 100f : 0f,
                Math.Clamp(style.FilmGrainSize, 1, 8),
                GetGrainSeed());
            _styleEffect.Sources[0] = source;

            using (var styleDs = styled.CreateDrawingSession())
            {
                styleDs.Clear(Colors.Transparent);
                styleDs.DrawImage(_styleEffect);
            }

            source = styled;
        }
        else
        {
            DisposeTarget(ref _styleTarget);
        }

        if (style.IsCrtCurvatureEnabled && style.CrtCurvatureStrength > 0)
        {
            var curved = EnsureTarget(sender, ref _curvatureTarget, bounds, sceneDpi);
            DrawCrtCurvature(sender, source, curved, (float)bounds.Width, (float)bounds.Height,
                style.CrtCurvatureStrength);
            source = curved;
        }
        else
        {
            DisposeTarget(ref _curvatureTarget);
        }

        ds.DrawImage(source, bounds, source.Bounds, 1f, CanvasImageInterpolation.NearestNeighbor);

        if (!style.IsScanlineEnabled && !style.IsVignetteEnabled)
            return;

        var maskBrush = EnsureSceneMask(sender, source);
        using (ds.CreateLayer(maskBrush))
        {
            if (style.IsScanlineEnabled)
                DrawScanlines(sender, ds, bounds, style.ScanlineStrength, style.ScanlineDriftSpeed);

            if (style.IsVignetteEnabled)
                DrawVignette(sender, ds, bounds, style.VignetteStrength);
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

    private static void DisposeTarget(ref CanvasRenderTarget? target)
    {
        target?.Dispose();
        target = null;
    }

    // Grain should move at a film-like cadence instead of changing every frame at the canvas refresh rate.
    private static float GetGrainSeed() => Environment.TickCount64 / 41;

    private void DrawChromaticAberration(CanvasBitmap source, CanvasRenderTarget target, float offsetDip)
    {
        _redChannelEffect ??= CreateChannelEffect(0);
        _greenChannelEffect ??= CreateChannelEffect(1);
        _blueChannelEffect ??= CreateChannelEffect(2);

        if (!ReferenceEquals(_redChannelEffect.Source, source))
        {
            _redChannelEffect.Source = source;
            _greenChannelEffect!.Source = source;
            _blueChannelEffect!.Source = source;
        }

        using var tds = target.CreateDrawingSession();
        tds.Clear(Colors.Transparent);

        // Each channel contributes a third of the alpha so the additive blend keeps the
        // scene transparency intact while the red/blue copies drift apart.
        tds.Blend = CanvasBlend.Add;
        tds.Transform = Matrix3x2.CreateTranslation(-offsetDip, 0f);
        tds.DrawImage(_redChannelEffect);
        tds.Transform = Matrix3x2.Identity;
        tds.DrawImage(_greenChannelEffect);
        tds.Transform = Matrix3x2.CreateTranslation(offsetDip, 0f);
        tds.DrawImage(_blueChannelEffect);
    }

    private static ColorMatrixEffect CreateChannelEffect(int channel)
    {
        // The color matrix works on straight alpha, so the retained channel must be scaled by 3
        // and each copy keeps a third of the alpha: the additive sum then restores the original
        // premultiplied color and alpha instead of darkening the frame.
        var matrix = new Matrix5x4 { M44 = 1f / 3f };
        switch (channel)
        {
            case 0:
                matrix.M11 = 3f;
                break;
            case 1:
                matrix.M22 = 3f;
                break;
            default:
                matrix.M33 = 3f;
                break;
        }

        return new ColorMatrixEffect
        {
            ColorMatrix = matrix,
            AlphaMode = CanvasAlphaMode.Premultiplied
        };
    }

    private void DrawCrtCurvature(ICanvasResourceCreator sender, CanvasBitmap source, CanvasRenderTarget target,
        float width, float height, int strength)
    {
        if (_curvatureMap == null ||
            Math.Abs(_curvatureMapWidth - width) > 0.5 ||
            Math.Abs(_curvatureMapHeight - height) > 0.5)
        {
            _curvatureMap?.Dispose();
            _curvatureMap = CreateCurvatureMap(sender, width, height);
            _curvatureMapWidth = width;
            _curvatureMapHeight = height;
        }

        _curvatureEffect ??= new DisplacementMapEffect
        {
            XChannelSelect = EffectChannelSelect.Red,
            YChannelSelect = EffectChannelSelect.Green
        };
        _curvatureEffect.Source = source;
        _curvatureEffect.Displacement = _curvatureMap;

        // The map stores normalized offsets for the maximum coefficient, so Amount alone
        // scales the distortion: displaced dot(p, p) * k with k up to MaxCurvatureCoefficient.
        _curvatureEffect.Amount = 2f * (Math.Clamp(strength, 0, 100) / 100f) * MaxCurvatureCoefficient *
                                  Math.Max(width, height);

        using var tds = target.CreateDrawingSession();
        tds.Clear(Colors.Transparent);

        // Map the effect output 1:1 onto the canvas. The effect's soft border expands its own
        // bounds, so relying on the natural size placement could shift the whole frame.
        var rect = new Rect(0, 0, width, height);
        tds.DrawImage(_curvatureEffect, rect, rect, 1f, CanvasImageInterpolation.Linear);
    }

    private static CanvasBitmap CreateCurvatureMap(ICanvasResourceCreator sender, float width, float height)
    {
        var pixelWidth = width >= height
            ? CurvatureMapLongSide
            : Math.Max(2, (int)Math.Round(CurvatureMapLongSide * width / height));
        var pixelHeight = height >= width
            ? CurvatureMapLongSide
            : Math.Max(2, (int)Math.Round(CurvatureMapLongSide * height / width));
        var dpi = 96f * pixelWidth / width;
        var maxDim = Math.Max(width, height);
        var bytes = new byte[pixelWidth * pixelHeight * 4];

        for (var y = 0; y < pixelHeight; y++)
        {
            var py = 2f * (y + 0.5f) / pixelHeight - 1f;
            for (var x = 0; x < pixelWidth; x++)
            {
                var px = 2f * (x + 0.5f) / pixelWidth - 1f;
                var squaredRadius = px * px + py * py;

                var mapX = 0.5f + 0.25f * px * squaredRadius * width / maxDim;
                var mapY = 0.5f + 0.25f * py * squaredRadius * height / maxDim;

                var offset = (y * pixelWidth + x) * 4;
                bytes[offset] = 128;
                bytes[offset + 1] = (byte)Math.Round(Math.Clamp(mapY, 0f, 1f) * 255f);
                bytes[offset + 2] = (byte)Math.Round(Math.Clamp(mapX, 0f, 1f) * 255f);
                bytes[offset + 3] = 255;
            }
        }

        return CanvasBitmap.CreateFromBytes(sender, bytes, pixelWidth, pixelHeight,
            DirectXPixelFormat.B8G8R8A8UIntNormalized, dpi);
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

    private void DrawScanlines(ICanvasAnimatedControl sender, CanvasDrawingSession ds, Rect bounds,
        int strength, int driftSpeed)
    {
        var alpha = Math.Clamp(strength, 0, 100) / 100f * 0.45f;
        if (alpha <= 0) return;

        var scale = Math.Max(1f, sender.Dpi / 96f);
        if (_scanlineBrush == null || Math.Abs(_scanlineScale - scale) > 0.001f)
        {
            _scanlineBrush?.Dispose();
            _scanlineTexture?.Dispose();
            _scanlineTexture = CreateScanlineTexture(sender);
            _scanlineBrush = new CanvasImageBrush(sender, _scanlineTexture)
            {
                ExtendX = CanvasEdgeBehavior.Wrap,
                ExtendY = CanvasEdgeBehavior.Wrap,
                Interpolation = CanvasImageInterpolation.NearestNeighbor
            };
            _scanlineScale = scale;
        }

        _scanlineBrush.Opacity = alpha;

        // Phase is measured in device pixels so the 1px line stays crisp and the wrapped
        // pattern does not jump when it rolls over the 3px period.
        var phase = 0f;
        if (driftSpeed > 0)
        {
            var seconds = Environment.TickCount64 / 1000.0;
            phase = (float)(seconds * driftSpeed % ScanlinePeriodPixels);
        }

        _scanlineBrush.Transform =
            Matrix3x2.CreateScale(1f / scale) *
            Matrix3x2.CreateTranslation(0f, phase / scale);

        ds.FillRectangle(bounds, _scanlineBrush);
    }

    private static CanvasBitmap CreateScanlineTexture(ICanvasResourceCreator sender)
    {
        const int width = 4;
        const int height = ScanlinePeriodPixels;
        var bytes = new byte[width * height * 4];

        // One opaque black row followed by transparent rows; brush opacity controls strength.
        for (var x = 0; x < width; x++)
            bytes[x * 4 + 3] = 255;

        return CanvasBitmap.CreateFromBytes(sender, bytes, width, height,
            DirectXPixelFormat.B8G8R8A8UIntNormalized);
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
                        Position = 1f, Color = ColorHelper.FromArgb((byte)(amount * 0.55f * 255), 0, 0, 0)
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
}
