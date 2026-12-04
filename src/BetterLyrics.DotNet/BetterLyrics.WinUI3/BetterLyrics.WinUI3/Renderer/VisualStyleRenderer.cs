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
    private const float MaxAberrationOffsetDip = 4f;

    // Curvature is applied in a circular radius normalized by the short side so wide
    // canvases bend like a round tube instead of an ellipse stretched with the aspect ratio.
    private const float MaxCurvatureCoefficient = 0.04f;
    private const float MaxCurvatureRadiusSq = 4.2f;
    private const float MaxVhsJitterDip = 3f;
    private const int WarpMapLongSide = 192;

    private CanvasRenderTarget? _sceneTarget;
    private CanvasRenderTarget? _aberrationTarget;
    private CanvasRenderTarget? _styleTarget;
    private CanvasRenderTarget? _warpTarget;

    private PixelShaderEffect<SceneStyleEffect>? _styleEffect;
    private ColorMatrixEffect? _redChannelEffect;
    private ColorMatrixEffect? _greenChannelEffect;
    private ColorMatrixEffect? _blueChannelEffect;

    private DisplacementMapEffect? _warpDisplacement;
    private CanvasBitmap? _warpMap;
    private float _warpMapWidth;
    private float _warpMapHeight;
    private bool _warpMapHasJitter;

    private CanvasImageBrush? _sceneMaskBrush;
    private CanvasBitmap? _sceneMaskSource;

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
        _warpDisplacement?.Dispose();
        _warpDisplacement = null;
        _warpMap?.Dispose();
        _warpMap = null;
        _warpMapHasJitter = false;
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
        _warpTarget?.Dispose();
        _warpTarget = null;
    }

    public void Dispose() => ResetDeviceResources();

    /// <summary>
    /// Renders the scene offscreen, applies pixelation, chromatic aberration, the combined
    /// color/quantization/grain/scanline pass and CRT/VHS warping, then draws it back with an
    /// optional vignette. Overlays are masked by the scene alpha so transparent window areas
    /// keep showing the desktop untouched.
    /// </summary>
    public void Draw(ICanvasAnimatedControl sender, CanvasDrawingSession ds, Rect bounds, VisualStyleSettings style,
        Action<CanvasDrawingSession> drawScene)
    {
        var block = style.IsPixelationEnabled ? Math.Clamp(style.PixelationBlockSize, 2, 16) : 1;

        // Without pixelation the scene target must match the canvas DPI, otherwise the whole
        // frame is rendered at 96 DPI and upscaled on high-DPI displays.
        var sceneDpi = block > 1 ? 96f / block : (float)sender.Dpi;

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

        var scanlineAlpha = style.IsScanlineEnabled
            ? Math.Clamp(style.ScanlineStrength, 0, 100) / 100f * 0.45f
            : 0f;
        var vhsAmount = style.IsVhsJitterEnabled
            ? Math.Clamp(style.VhsJitterStrength, 0, 100) / 100f
            : 0f;

        var hasStylePass = style.IsPaletteQuantizationEnabled ||
                           style.IsFilmGrainEnabled ||
                           style.ColorGrade != ColorGradeType.None ||
                           scanlineAlpha > 0f ||
                           vhsAmount > 0f;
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
                GetGrainSeed(),
                scanlineAlpha,
                GetScanlinePhase(style.ScanlineDriftSpeed),
                96f / sceneDpi,
                vhsAmount,
                (float)(Environment.TickCount64 % 8000L) / 8000f,
                (float)bounds.Height);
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

        var hasWarp = (style.IsCrtCurvatureEnabled && style.CrtCurvatureStrength > 0) || vhsAmount > 0f;
        if (hasWarp)
        {
            var warped = EnsureTarget(sender, ref _warpTarget, bounds, sceneDpi);
            DrawSceneWarp(sender, source, warped, bounds, style, vhsAmount);
            source = warped;
        }
        else
        {
            DisposeTarget(ref _warpTarget);
        }

        ds.DrawImage(source, bounds, source.Bounds, 1f, CanvasImageInterpolation.NearestNeighbor);

        if (!style.IsVignetteEnabled)
            return;

        var maskBrush = EnsureSceneMask(sender, source);
        using (ds.CreateLayer(maskBrush))
        {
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

    private static float GetScanlinePhase(int driftSpeed)
    {
        if (driftSpeed <= 0) return 0f;
        return (float)(Environment.TickCount64 / 1000.0 * driftSpeed % 3.0);
    }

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

    private void DrawSceneWarp(ICanvasResourceCreator sender, CanvasBitmap source, CanvasRenderTarget target,
        Rect bounds, VisualStyleSettings style, float vhsAmount)
    {
        var width = (float)bounds.Width;
        var height = (float)bounds.Height;
        if (width <= 0.5f || height <= 0.5f) return;

        var minDim = Math.Min(width, height);
        var halfShort = minDim * 0.5f;
        var cornerRadiusSq = Math.Min((width * width + height * height) / (minDim * minDim),
            MaxCurvatureRadiusSq);
        var curvature = style.IsCrtCurvatureEnabled
            ? Math.Clamp(style.CrtCurvatureStrength, 0, 100) / 100f * MaxCurvatureCoefficient
            : 0f;
        var jitterMax = vhsAmount * MaxVhsJitterDip;

        var maxDisp = UpdateWarpMap(sender, width, height, halfShort, cornerRadiusSq, curvature, jitterMax);
        if (maxDisp <= 0.0001f) return;

        _warpDisplacement ??= new DisplacementMapEffect
        {
            XChannelSelect = EffectChannelSelect.Red,
            YChannelSelect = EffectChannelSelect.Green
        };
        _warpDisplacement.Source = source;
        _warpDisplacement.Displacement = _warpMap;
        _warpDisplacement.Amount = 2f * maxDisp;

        using var tds = target.CreateDrawingSession();
        tds.Clear(Colors.Transparent);

        // Map the effect output 1:1 onto the canvas. The effect's soft border expands its own
        // bounds, so relying on the natural size placement could shift the whole frame.
        var rect = new Rect(0, 0, width, height);
        tds.DrawImage(_warpDisplacement, rect, rect, 1f, CanvasImageInterpolation.Linear);
    }

    /// <summary>
    /// Rebuilds the low-resolution displacement map. The static curvature field only depends on
    /// the canvas size, so it is reused until the size changes; VHS jitter makes the map animate
    /// and therefore refreshes every frame while it is enabled.
    /// </summary>
    private float UpdateWarpMap(ICanvasResourceCreator sender, float width, float height, float halfShort,
        float cornerRadiusSq, float curvature, float jitterMax)
    {
        var maxDim = Math.Max(width, height);
        var maxDisp = curvature * maxDim * 0.5f * cornerRadiusSq + jitterMax;

        var pixelWidth = width >= height
            ? WarpMapLongSide
            : Math.Max(2, (int)Math.Round(WarpMapLongSide * width / height));
        var pixelHeight = height >= width
            ? WarpMapLongSide
            : Math.Max(2, (int)Math.Round(WarpMapLongSide * height / width));

        var needRebuild = _warpMap == null ||
                          Math.Abs(_warpMapWidth - width) > 0.5f ||
                          Math.Abs(_warpMapHeight - height) > 0.5f;
        if (!needRebuild && jitterMax <= 0f && !_warpMapHasJitter) return maxDisp;

        var bytes = new byte[pixelWidth * pixelHeight * 4];
        var seed = GetGrainSeed();
        var seconds = (float)(Environment.TickCount64 % 3600000L) / 1000f;
        var denominator = 2f * maxDisp;

        for (var y = 0; y < pixelHeight; y++)
        {
            var dy0 = ((y + 0.5f) / pixelHeight - 0.5f) * height;

            var jitter = 0f;
            if (jitterMax > 0f)
            {
                var rowNoise = Hash(y * 0.618f + seed * 3.17f) * 2f - 1f;
                var wave = MathF.Sin(dy0 * 0.045f + seconds * 1.7f);
                jitter = (wave * 0.6f + rowNoise * 0.4f) * jitterMax;
            }

            for (var x = 0; x < pixelWidth; x++)
            {
                var dx0 = ((x + 0.5f) / pixelWidth - 0.5f) * width;
                var radiusSq = Math.Min((dx0 * dx0 + dy0 * dy0) / (halfShort * halfShort),
                    MaxCurvatureRadiusSq);
                var curveX = curvature * dx0 * radiusSq;
                var curveY = curvature * dy0 * radiusSq;

                var offset = (y * pixelWidth + x) * 4;
                bytes[offset] = 128;
                bytes[offset + 1] = (byte)Math.Round(
                    Math.Clamp(0.5f + curveY / denominator, 0f, 1f) * 255f);
                bytes[offset + 2] = (byte)Math.Round(
                    Math.Clamp(0.5f + (curveX + jitter) / denominator, 0f, 1f) * 255f);
                bytes[offset + 3] = 255;
            }
        }

        if (needRebuild)
        {
            _warpMap?.Dispose();
            var dpi = 96f * pixelWidth / width;
            _warpMap = CanvasBitmap.CreateFromBytes(sender, bytes, pixelWidth, pixelHeight,
                DirectXPixelFormat.B8G8R8A8UIntNormalized, dpi);
            _warpMapWidth = width;
            _warpMapHeight = height;
        }
        else
        {
            _warpMap!.SetPixelBytes(bytes);
        }

        _warpMapHasJitter = jitterMax > 0f;
        return maxDisp;
    }

    private static float Hash(float value)
    {
        var f = MathF.Sin(value * 12.9898f) * 43758.5453f;
        return f - MathF.Floor(f);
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
