using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Models.Settings;
using BetterLyrics.WinUI3.Shaders;
using ComputeSharp.D2D1.WinUI;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.Graphics.Canvas.Geometry;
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
    private const float MaxGateWeaveDip = 2f;
    private const float MaxCornerRadiusDip = 48f;
    private const float BloomThreshold = 0.8f;
    private const float BloomKnee = 0.4f;
    private const int WarpMapLongSide = 192;

    private CanvasRenderTarget? _sceneTarget;
    private CanvasRenderTarget? _aberrationTarget;
    private CanvasRenderTarget? _styleTarget;
    private CanvasRenderTarget? _warpTarget;
    private CanvasRenderTarget? _cornerTarget;

    private CanvasRenderTarget? _bloomBrightTarget;
    private CanvasRenderTarget? _bloomBlurTarget;
    private CanvasRenderTarget? _bloomTarget;
    private PixelShaderEffect<BloomThresholdEffect>? _bloomEffect;
    private GaussianBlurEffect? _bloomBlur;
    private AlphaMaskEffect? _bloomAlphaMask;

    private PixelShaderEffect<SceneStyleEffect>? _styleEffect;
    private ColorMatrixEffect? _redChannelEffect;
    private ColorMatrixEffect? _greenChannelEffect;
    private ColorMatrixEffect? _blueChannelEffect;

    private DisplacementMapEffect? _warpDisplacement;
    private CanvasBitmap? _warpMap;
    private float _warpMapWidth;
    private float _warpMapHeight;

    // The curvature part of the displacement map only changes with the canvas size and effect
    // strengths, so it is baked into this buffer and only the animated jitter is folded in per frame.
    private byte[]? _warpBasePixels;
    private byte[]? _warpFramePixels;
    private int _warpPixelWidth;
    private int _warpPixelHeight;
    private float _warpBaseWidth;
    private float _warpBaseHeight;
    private float _warpBaseCurvature;
    private float _warpBaseMaxDisp;

    private CanvasImageBrush? _sceneMaskBrush;
    private CanvasBitmap? _sceneMaskSource;

    private CanvasRadialGradientBrush? _vignetteBrush;
    private float _vignetteWidth;
    private float _vignetteHeight;
    private float _vignetteAmount;

    private CanvasGeometry? _cornerGeometry;
    private float _cornerGeometryWidth;
    private float _cornerGeometryHeight;
    private float _cornerGeometryRadius;

    private CanvasLinearGradientBrush? _edgeTopBrush;
    private CanvasLinearGradientBrush? _edgeBottomBrush;
    private CanvasLinearGradientBrush? _edgeLeftBrush;
    private CanvasLinearGradientBrush? _edgeRightBrush;
    private float _edgeWidth;
    private float _edgeHeight;
    private float _edgeAmount;
    private float _edgeBand;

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
        _warpBasePixels = null;
        _warpFramePixels = null;
        _warpPixelWidth = 0;
        _warpPixelHeight = 0;
        _warpBaseWidth = 0f;
        _warpBaseHeight = 0f;
        _warpBaseCurvature = 0f;
        _warpBaseMaxDisp = 0f;
        _bloomEffect?.Dispose();
        _bloomEffect = null;
        _bloomBlur?.Dispose();
        _bloomBlur = null;
        _bloomAlphaMask?.Dispose();
        _bloomAlphaMask = null;
        _sceneMaskBrush?.Dispose();
        _sceneMaskBrush = null;
        _sceneMaskSource = null;
        _vignetteBrush?.Dispose();
        _vignetteBrush = null;
        DisposeEdgeBrushes();
        _cornerGeometry?.Dispose();
        _cornerGeometry = null;
        _cornerGeometryWidth = 0f;
        _cornerGeometryHeight = 0f;
        _cornerGeometryRadius = 0f;
        _sceneTarget?.Dispose();
        _sceneTarget = null;
        _aberrationTarget?.Dispose();
        _aberrationTarget = null;
        _styleTarget?.Dispose();
        _styleTarget = null;
        _warpTarget?.Dispose();
        _warpTarget = null;
        _cornerTarget?.Dispose();
        _cornerTarget = null;
        _bloomBrightTarget?.Dispose();
        _bloomBrightTarget = null;
        _bloomBlurTarget?.Dispose();
        _bloomBlurTarget = null;
        _bloomTarget?.Dispose();
        _bloomTarget = null;
    }

    public void Dispose() => ResetDeviceResources();

    /// <summary>
    /// Renders the scene offscreen, applies pixelation, chromatic aberration, the combined
    /// color/quantization/grain/scanline pass, bloom and CRT/VHS warping, then draws it back with
    /// optional corner rounding, a vignette and screen-edge shading. Overlays are masked by the
    /// scene alpha so transparent window areas keep showing the desktop untouched.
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
            DrawChromaticAberration(source, aberration, bounds,
                Math.Clamp(style.ChromaticAberrationStrength, 0, 100) / 100f * MaxAberrationOffsetDip,
                style.IsChromaticAberrationRadial);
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
        var flickerAmount = style.IsScreenFlickerEnabled
            ? Math.Clamp(style.ScreenFlickerStrength, 0, 100) / 100f
            : 0f;
        var phosphorAmount = style.IsPhosphorMaskEnabled
            ? Math.Clamp(style.PhosphorMaskStrength, 0, 100) / 100f
            : 0f;
        var dustAmount = style.IsFilmDustEnabled
            ? Math.Clamp(style.FilmDustStrength, 0, 100) / 100f
            : 0f;
        var brightness = Math.Clamp(style.ColorGradeBrightness, -100, 100) / 100f;
        var contrast = Math.Clamp(style.ColorGradeContrast, -100, 100) / 100f;
        var saturation = Math.Clamp(style.ColorGradeSaturation, 0, 200) / 100f;
        var temperature = Math.Clamp(style.ColorGradeTemperature, -100, 100) / 100f;
        var hasColorAdjust = brightness != 0f || contrast != 0f || saturation != 1f || temperature != 0f;
        var vhsBandCenter = (float)(Environment.TickCount64 % 8000L) / 8000f;

        var hasStylePass = style.IsPaletteQuantizationEnabled ||
                           style.IsFilmGrainEnabled ||
                           style.ColorGrade != ColorGradeType.None ||
                           scanlineAlpha > 0f ||
                           vhsAmount > 0f ||
                           flickerAmount > 0f ||
                           phosphorAmount > 0f ||
                           dustAmount > 0f ||
                           hasColorAdjust;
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
                vhsBandCenter,
                (float)bounds.Height,
                brightness,
                contrast,
                saturation,
                temperature,
                flickerAmount,
                GetFlickerSeed(),
                phosphorAmount,
                dustAmount,
                GetDustSeed(),
                (float)bounds.Width);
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

        var bloomAmount = style.IsBloomEnabled
            ? Math.Clamp(style.BloomStrength, 0, 100) / 100f
            : 0f;
        if (bloomAmount > 0f)
        {
            source = ApplyBloom(sender, source, bounds, sceneDpi, bloomAmount);
        }
        else
        {
            DisposeTarget(ref _bloomBrightTarget);
            DisposeTarget(ref _bloomBlurTarget);
            DisposeTarget(ref _bloomTarget);
        }

        var weaveAmount = style.IsFilmGateWeaveEnabled
            ? Math.Clamp(style.FilmGateWeaveStrength, 0, 100) / 100f
            : 0f;
        var hasWarp = (style.IsCrtCurvatureEnabled && style.CrtCurvatureStrength > 0) ||
                      vhsAmount > 0f ||
                      weaveAmount > 0f;
        if (hasWarp)
        {
            var warped = EnsureTarget(sender, ref _warpTarget, bounds, sceneDpi);
            DrawSceneWarp(sender, source, warped, bounds, style, vhsAmount, weaveAmount, vhsBandCenter);
            source = warped;
        }
        else
        {
            DisposeTarget(ref _warpTarget);
        }

        var cornerDip = Math.Clamp(style.ScreenCornerRadius, 0, 100) / 100f * MaxCornerRadiusDip;
        if (cornerDip > 0.5f)
        {
            var rounded = EnsureTarget(sender, ref _cornerTarget, bounds, sceneDpi);
            using (var cornerDs = rounded.CreateDrawingSession())
            {
                cornerDs.Clear(Colors.Transparent);
                cornerDs.DrawImage(source);
                // The XOR of the frame and its rounded copy is exactly the four corner pieces;
                // copying transparent color over them clears the scene alpha there.
                cornerDs.Blend = CanvasBlend.Copy;
                cornerDs.FillGeometry(
                    EnsureCornerGeometry(sender, (float)bounds.Width, (float)bounds.Height, cornerDip),
                    Colors.Transparent);
            }

            source = rounded;
        }
        else
        {
            DisposeTarget(ref _cornerTarget);
        }

        ds.DrawImage(source, bounds, source.Bounds, 1f, CanvasImageInterpolation.NearestNeighbor);

        var edgeAmount = Math.Max(
            style.IsCrtCurvatureEnabled ? Math.Clamp(style.CrtCurvatureStrength, 0, 100) / 100f : 0f,
            cornerDip / MaxCornerRadiusDip) * 0.18f;

        if (!style.IsVignetteEnabled && edgeAmount <= 0.001f)
        {
            return;
        }

        var maskBrush = EnsureSceneMask(sender, source);
        using (ds.CreateLayer(maskBrush))
        {
            if (style.IsVignetteEnabled)
            {
                DrawVignette(sender, ds, bounds, style.VignetteStrength);
            }

            if (edgeAmount > 0.001f)
            {
                DrawScreenEdge(sender, ds, bounds, edgeAmount);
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

    private static void DisposeTarget(ref CanvasRenderTarget? target)
    {
        target?.Dispose();
        target = null;
    }

    // Grain should move at a film-like cadence instead of changing every frame at the canvas refresh rate.
    private static float GetGrainSeed() => Environment.TickCount64 / 41;

    // Dust refreshes at roughly 12 fps, scratches at roughly 3 fps.
    private static float GetDustSeed() => Environment.TickCount64 / 83;

    private static float GetFlickerSeed() => (float)(Environment.TickCount64 % 3600000L) / 1000f;

    private static float GetScanlinePhase(int driftSpeed)
    {
        if (driftSpeed <= 0)
        {
            return 0f;
        }

        return (float)(Environment.TickCount64 / 1000.0 * driftSpeed % 3.0);
    }

    /// <summary>
    /// Extracts bright pixels at half resolution, blurs them and adds the halo back over the
    /// scene inside the scene alpha mask. Half resolution keeps the blur cost at a quarter.
    /// </summary>
    private CanvasBitmap ApplyBloom(ICanvasAnimatedControl sender, CanvasBitmap source, Rect bounds,
        float sceneDpi, float amount)
    {
        var halfDpi = Math.Max(24f, sceneDpi * 0.5f);
        var bright = EnsureTarget(sender, ref _bloomBrightTarget, bounds, halfDpi);

        _bloomEffect ??= new PixelShaderEffect<BloomThresholdEffect>();
        _bloomEffect.ConstantBuffer = new BloomThresholdEffect(BloomThreshold, BloomKnee);
        _bloomEffect.Sources[0] = source;

        using (var brightDs = bright.CreateDrawingSession())
        {
            brightDs.Clear(Colors.Transparent);
            brightDs.DrawImage(_bloomEffect);
        }

        _bloomBlur ??= new GaussianBlurEffect
        {
            BorderMode = EffectBorderMode.Hard,
            Optimization = EffectOptimization.Balanced
        };
        _bloomBlur.Source = bright;
        _bloomBlur.BlurAmount = 6f + amount * 14f;

        // Realize the blur at half DPI so the blur pass itself covers a quarter of the pixels.
        var blurred = EnsureTarget(sender, ref _bloomBlurTarget, bounds, halfDpi);
        using (var blurDs = blurred.CreateDrawingSession())
        {
            blurDs.Clear(Colors.Transparent);
            blurDs.DrawImage(_bloomBlur);
        }

        _bloomAlphaMask ??= new AlphaMaskEffect();
        _bloomAlphaMask.Source = blurred;
        _bloomAlphaMask.AlphaMask = source;

        var combined = EnsureTarget(sender, ref _bloomTarget, bounds, sceneDpi);
        using (var combinedDs = combined.CreateDrawingSession())
        {
            combinedDs.Clear(Colors.Transparent);
            combinedDs.DrawImage(source);
            // Masked by the scene alpha so the halo never spills onto transparent desktop areas.
            combinedDs.Blend = CanvasBlend.Add;
            combinedDs.DrawImage(_bloomAlphaMask, new Rect(0, 0, bounds.Width, bounds.Height), bright.Bounds,
                amount * 0.9f, CanvasImageInterpolation.Linear);
        }

        return combined;
    }

    private void DrawChromaticAberration(CanvasBitmap source, CanvasRenderTarget target, Rect bounds,
        float offsetDip, bool radial)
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

        if (radial)
        {
            // Scale the red and blue copies around the center so the fringe grows toward the
            // edges and stays sharp in the middle.
            var center = new Vector2((float)bounds.Width * 0.5f, (float)bounds.Height * 0.5f);
            var halfShort = Math.Max(1f, (float)Math.Min(bounds.Width, bounds.Height) * 0.5f);
            var scale = Math.Clamp(offsetDip / halfShort, 0f, 0.05f);

            tds.Transform = Matrix3x2.CreateTranslation(-center) *
                            Matrix3x2.CreateScale(1f + scale) *
                            Matrix3x2.CreateTranslation(center);
            tds.DrawImage(_redChannelEffect);
            tds.Transform = Matrix3x2.Identity;
            tds.DrawImage(_greenChannelEffect);
            tds.Transform = Matrix3x2.CreateTranslation(-center) *
                            Matrix3x2.CreateScale(1f - scale) *
                            Matrix3x2.CreateTranslation(center);
            tds.DrawImage(_blueChannelEffect);
        }
        else
        {
            tds.Transform = Matrix3x2.CreateTranslation(-offsetDip, 0f);
            tds.DrawImage(_redChannelEffect);
            tds.Transform = Matrix3x2.Identity;
            tds.DrawImage(_greenChannelEffect);
            tds.Transform = Matrix3x2.CreateTranslation(offsetDip, 0f);
            tds.DrawImage(_blueChannelEffect);
        }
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
        Rect bounds, VisualStyleSettings style, float vhsAmount, float weaveAmount, float bandCenter)
    {
        var width = (float)bounds.Width;
        var height = (float)bounds.Height;
        if (width <= 0.5f || height <= 0.5f)
        {
            return;
        }

        var minDim = Math.Min(width, height);
        var halfShort = minDim * 0.5f;
        var cornerRadiusSq = Math.Min((width * width + height * height) / (minDim * minDim),
            MaxCurvatureRadiusSq);
        var curvature = style.IsCrtCurvatureEnabled
            ? Math.Clamp(style.CrtCurvatureStrength, 0, 100) / 100f * MaxCurvatureCoefficient
            : 0f;
        var jitterMax = vhsAmount * MaxVhsJitterDip;
        var weaveMax = weaveAmount * MaxGateWeaveDip;

        var maxDisp = UpdateWarpMap(sender, width, height, halfShort, cornerRadiusSq, curvature,
            jitterMax, weaveMax, bandCenter);
        if (maxDisp <= 0.0001f)
        {
            return;
        }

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
    /// Rebuilds the low-resolution displacement map. The curvature field only depends on the
    /// canvas size and strengths, so it is baked once; VHS jitter and film gate weave are folded
    /// into a reused frame buffer instead of recomputing the field and allocating every frame.
    /// </summary>
    private float UpdateWarpMap(ICanvasResourceCreator sender, float width, float height, float halfShort,
        float cornerRadiusSq, float curvature, float jitterMax, float weaveMax, float bandCenter)
    {
        var maxDim = Math.Max(width, height);
        var maxDisp = curvature * maxDim * 0.5f * cornerRadiusSq + jitterMax + weaveMax;
        if (maxDisp <= 0.0001f)
        {
            return maxDisp;
        }

        var pixelWidth = width >= height
            ? WarpMapLongSide
            : Math.Max(2, (int)Math.Round(WarpMapLongSide * width / height));
        var pixelHeight = height >= width
            ? WarpMapLongSide
            : Math.Max(2, (int)Math.Round(WarpMapLongSide * height / width));

        var sizeChanged = _warpMap == null ||
                          Math.Abs(_warpMapWidth - width) > 0.5f ||
                          Math.Abs(_warpMapHeight - height) > 0.5f;
        var baseChanged = sizeChanged ||
                          _warpBasePixels == null ||
                          _warpPixelWidth != pixelWidth ||
                          _warpPixelHeight != pixelHeight ||
                          Math.Abs(_warpBaseWidth - width) > 0.5f ||
                          Math.Abs(_warpBaseHeight - height) > 0.5f ||
                          Math.Abs(_warpBaseCurvature - curvature) > 1e-6f ||
                          Math.Abs(_warpBaseMaxDisp - maxDisp) > 1e-6f;

        if (baseChanged)
        {
            RebuildWarpBase(pixelWidth, pixelHeight, width, height, halfShort, curvature, maxDisp);
            _warpBaseWidth = width;
            _warpBaseHeight = height;
            _warpBaseCurvature = curvature;
            _warpBaseMaxDisp = maxDisp;
        }

        var animated = jitterMax > 0f || weaveMax > 0f;
        if (!baseChanged && !animated)
        {
            return maxDisp;
        }

        BuildWarpFrame(width, height, pixelWidth, pixelHeight, jitterMax, weaveMax, bandCenter);

        if (sizeChanged)
        {
            _warpMap?.Dispose();
            var dpi = 96f * pixelWidth / width;
            _warpMap = CanvasBitmap.CreateFromBytes(sender, _warpFramePixels!, pixelWidth, pixelHeight,
                DirectXPixelFormat.B8G8R8A8UIntNormalized, dpi);
            _warpMapWidth = width;
            _warpMapHeight = height;
        }
        else
        {
            _warpMap!.SetPixelBytes(_warpFramePixels!);
        }

        return maxDisp;
    }

    private void RebuildWarpBase(int pixelWidth, int pixelHeight, float width, float height,
        float halfShort, float curvature, float maxDisp)
    {
        var length = pixelWidth * pixelHeight * 4;
        if (_warpBasePixels == null || _warpBasePixels.Length != length)
        {
            _warpBasePixels = new byte[length];
        }

        if (_warpFramePixels == null || _warpFramePixels.Length != length)
        {
            _warpFramePixels = new byte[length];
        }

        var denominator = 2f * maxDisp;
        for (var y = 0; y < pixelHeight; y++)
        {
            var dy0 = ((y + 0.5f) / pixelHeight - 0.5f) * height;
            for (var x = 0; x < pixelWidth; x++)
            {
                var dx0 = ((x + 0.5f) / pixelWidth - 0.5f) * width;
                var radiusSq = Math.Min((dx0 * dx0 + dy0 * dy0) / (halfShort * halfShort),
                    MaxCurvatureRadiusSq);
                var curveX = curvature * dx0 * radiusSq;
                var curveY = curvature * dy0 * radiusSq;

                var offset = (y * pixelWidth + x) * 4;
                _warpBasePixels[offset] = 128;
                _warpBasePixels[offset + 1] = ToByte(0.5f + curveY / denominator);
                _warpBasePixels[offset + 2] = ToByte(0.5f + curveX / denominator);
                _warpBasePixels[offset + 3] = 255;
            }
        }

        _warpPixelWidth = pixelWidth;
        _warpPixelHeight = pixelHeight;
    }

    private void BuildWarpFrame(float width, float height, int pixelWidth, int pixelHeight,
        float jitterMax, float weaveMax, float bandCenter)
    {
        var length = pixelWidth * pixelHeight * 4;
        Buffer.BlockCopy(_warpBasePixels!, 0, _warpFramePixels!, 0, length);

        if (jitterMax <= 0f && weaveMax <= 0f)
        {
            return;
        }

        var seconds = (float)(Environment.TickCount64 % 3600000L) / 1000f;
        var seed = GetGrainSeed();
        var denominator = 2f * _warpBaseMaxDisp;

        // Gate weave is a slow, smooth displacement of the whole frame.
        var weaveY = weaveMax > 0f
            ? (MathF.Sin(seconds * 0.9f) * 0.7f + MathF.Sin(seconds * 2.3f + 1.1f) * 0.3f) * weaveMax
            : 0f;
        var weaveX = weaveMax > 0f
            ? (MathF.Sin(seconds * 0.37f + 0.6f) * 0.6f + MathF.Sin(seconds * 1.7f) * 0.4f) * weaveMax * 0.5f
            : 0f;
        var weaveYByte = (int)Math.Round(weaveY / denominator * 255f);
        var weaveXByte = (int)Math.Round(weaveX / denominator * 255f);

        for (var y = 0; y < pixelHeight; y++)
        {
            var dy0 = ((y + 0.5f) / pixelHeight - 0.5f) * height;

            var jitterByte = 0;
            if (jitterMax > 0f)
            {
                // Tape wobble is strongest near the rolling tracking band.
                var t = Math.Clamp(dy0 / height + 0.5f, 0f, 1f);
                var distance = Math.Abs(t - bandCenter);
                distance = Math.Min(distance, 1f - distance);
                var band = 1f - SmoothStep(0.015f, 0.09f, distance);
                var weight = 0.3f + 0.7f * band;

                var rowNoise = Hash(y * 0.618f + seed * 3.17f) * 2f - 1f;
                var wave = MathF.Sin(dy0 * 0.045f + seconds * 1.7f);
                var jitter = (wave * 0.6f + rowNoise * 0.4f) * jitterMax * weight;
                jitterByte = (int)Math.Round(jitter / denominator * 255f);
            }

            var rowOffset = y * pixelWidth * 4;
            for (var x = 0; x < pixelWidth; x++)
            {
                var offset = rowOffset + x * 4;
                _warpFramePixels![offset + 1] = ClampByte(_warpFramePixels[offset + 1] + weaveYByte);
                _warpFramePixels[offset + 2] = ClampByte(_warpFramePixels[offset + 2] + jitterByte + weaveXByte);
            }
        }
    }

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        var t = Math.Clamp((x - edge0) / (edge1 - edge0), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private static byte ToByte(float normalized) =>
        (byte)Math.Round(Math.Clamp(normalized, 0f, 1f) * 255f);

    private static byte ClampByte(int value) =>
        (byte)(value < 0 ? 0 : value > 255 ? 255 : value);

    private static float Hash(float value)
    {
        var f = MathF.Sin(value * 12.9898f) * 43758.5453f;
        return f - MathF.Floor(f);
    }

    private void DrawVignette(ICanvasAnimatedControl sender, CanvasDrawingSession ds, Rect bounds, int strength)
    {
        var amount = Math.Clamp(strength, 0, 100) / 100f;
        if (amount <= 0)
        {
            return;
        }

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

    private void DrawScreenEdge(ICanvasAnimatedControl sender, CanvasDrawingSession ds, Rect bounds, float amount)
    {
        var width = (float)bounds.Width;
        var height = (float)bounds.Height;
        if (width <= 0.5f || height <= 0.5f)
        {
            return;
        }

        var band = Math.Max(4f, Math.Min(Math.Min(width, height) * 0.12f, 72f));
        if (_edgeTopBrush == null || _edgeWidth != width || _edgeHeight != height ||
            _edgeAmount != amount || _edgeBand != band)
        {
            DisposeEdgeBrushes();

            var color = ColorHelper.FromArgb((byte)Math.Round(Math.Clamp(amount, 0f, 1f) * 255f), 0, 0, 0);
            var clear = ColorHelper.FromArgb(0, 0, 0, 0);

            _edgeTopBrush = CreateEdgeBrush(sender, new Vector2(0f, 0f), new Vector2(0f, band), color, clear);
            _edgeBottomBrush = CreateEdgeBrush(sender, new Vector2(0f, height), new Vector2(0f, height - band), color, clear);
            _edgeLeftBrush = CreateEdgeBrush(sender, new Vector2(0f, 0f), new Vector2(band, 0f), color, clear);
            _edgeRightBrush = CreateEdgeBrush(sender, new Vector2(width, 0f), new Vector2(width - band, 0f), color, clear);

            _edgeWidth = width;
            _edgeHeight = height;
            _edgeAmount = amount;
            _edgeBand = band;
        }

        ds.FillRectangle(new Rect(0, 0, width, band), _edgeTopBrush!);
        ds.FillRectangle(new Rect(0, height - band, width, band), _edgeBottomBrush!);
        ds.FillRectangle(new Rect(0, 0, band, height), _edgeLeftBrush!);
        ds.FillRectangle(new Rect(width - band, 0, band, height), _edgeRightBrush!);
    }

    private CanvasGeometry EnsureCornerGeometry(ICanvasResourceCreator sender, float width, float height,
        float radius)
    {
        if (_cornerGeometry == null ||
            Math.Abs(_cornerGeometryWidth - width) > 0.5f ||
            Math.Abs(_cornerGeometryHeight - height) > 0.5f ||
            Math.Abs(_cornerGeometryRadius - radius) > 0.5f)
        {
            _cornerGeometry?.Dispose();

            using var outer = CanvasGeometry.CreateRectangle(sender, 0f, 0f, width, height);
            using var rounded = CanvasGeometry.CreateRoundedRectangle(sender, 0f, 0f, width, height,
                radius, radius);
            _cornerGeometry = outer.CombineWith(rounded, Matrix3x2.Identity, CanvasGeometryCombine.Xor);

            _cornerGeometryWidth = width;
            _cornerGeometryHeight = height;
            _cornerGeometryRadius = radius;
        }

        return _cornerGeometry;
    }

    private static CanvasLinearGradientBrush CreateEdgeBrush(ICanvasResourceCreator sender,
        Vector2 start, Vector2 end, Windows.UI.Color color, Windows.UI.Color clear)
    {
        return new CanvasLinearGradientBrush(sender, new[]
            {
                new CanvasGradientStop { Position = 0f, Color = color },
                new CanvasGradientStop { Position = 1f, Color = clear }
            })
        {
            StartPoint = start,
            EndPoint = end
        };
    }

    private void DisposeEdgeBrushes()
    {
        _edgeTopBrush?.Dispose();
        _edgeTopBrush = null;
        _edgeBottomBrush?.Dispose();
        _edgeBottomBrush = null;
        _edgeLeftBrush?.Dispose();
        _edgeLeftBrush = null;
        _edgeRightBrush?.Dispose();
        _edgeRightBrush = null;
        _edgeWidth = 0f;
        _edgeHeight = 0f;
        _edgeAmount = 0f;
        _edgeBand = 0f;
    }
}
