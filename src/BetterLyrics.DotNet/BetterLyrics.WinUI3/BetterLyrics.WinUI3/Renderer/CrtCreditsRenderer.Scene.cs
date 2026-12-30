using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.Text;
using System;
using System.Collections.Generic;
using System.Numerics;
using Windows.Foundation;
using Windows.UI;

namespace BetterLyrics.WinUI3.Renderer;

internal sealed partial class CrtCreditsRenderer
{
    private const float GlassBulge = 0.055f;
    private const float CabinetBulge = 0.014f;
    private const float BezelBulge = 0.022f;

    private float _canvasW;
    private float _canvasH;

    private CanvasLinearGradientBrush? _roomBrush;
    private CanvasLinearGradientBrush? _tableBrush;
    private CanvasLinearGradientBrush? _tableShadeBrush;
    private CanvasLinearGradientBrush? _wallBaseBrush;
    private CanvasLinearGradientBrush? _woodSheenBrush;
    private CanvasRadialGradientBrush? _ambientGlowBrush;
    private CanvasRadialGradientBrush? _tableSpillBrush;
    private CanvasRadialGradientBrush? _spillBrush;
    private CanvasRadialGradientBrush? _floorShadowBrush;
    private CanvasRadialGradientBrush? _roomVignetteBrush;
    private CanvasLinearGradientBrush? _woodBrush;
    private CanvasLinearGradientBrush? _cabinetRimBrush;
    private CanvasLinearGradientBrush? _bezelBrush;
    private CanvasLinearGradientBrush? _trimBrush;
    private CanvasLinearGradientBrush? _panelBrush;
    private CanvasLinearGradientBrush? _glassRimBrush;
    private CanvasRadialGradientBrush? _channelKnobBrush;
    private CanvasRadialGradientBrush? _volumeKnobBrush;
    private CanvasRadialGradientBrush? _powerKnobBrush;
    private CanvasRadialGradientBrush? _ledGlowBrush;
    private CanvasGeometry? _cabinetClipGeometry;
    private CanvasGeometry? _cabinetBodyGeometry;
    private CanvasGeometry? _bezelGeometry;
    private CanvasGeometry? _woodGrainDark;
    private CanvasGeometry? _woodGrainLight;

    private CanvasTextFormat? _fmtBrand;
    private CanvasTextFormat? _fmtBrandSub;
    private CanvasTextFormat? _fmtControlLabel;
    private CanvasTextFormat? _fmtControlTick;

    private Vector2 _floorCenter;
    private float _floorRx;
    private float _floorRy;
    private float _tableBackY;
    private float _wallBaseHeight;

    private float _brandY;
    private float _brandSubY;
    private float _labelGap;

    private void DisposeLayoutResources()
    {
        _roomBrush?.Dispose();
        _roomBrush = null;
        _tableBrush?.Dispose();
        _tableBrush = null;
        _tableShadeBrush?.Dispose();
        _tableShadeBrush = null;
        _wallBaseBrush?.Dispose();
        _wallBaseBrush = null;
        _woodSheenBrush?.Dispose();
        _woodSheenBrush = null;
        _ambientGlowBrush?.Dispose();
        _ambientGlowBrush = null;
        _tableSpillBrush?.Dispose();
        _tableSpillBrush = null;
        _spillBrush?.Dispose();
        _spillBrush = null;
        _floorShadowBrush?.Dispose();
        _floorShadowBrush = null;
        _roomVignetteBrush?.Dispose();
        _roomVignetteBrush = null;
        _woodBrush?.Dispose();
        _woodBrush = null;
        _cabinetRimBrush?.Dispose();
        _cabinetRimBrush = null;
        _bezelBrush?.Dispose();
        _bezelBrush = null;
        _trimBrush?.Dispose();
        _trimBrush = null;
        _panelBrush?.Dispose();
        _panelBrush = null;
        _glassRimBrush?.Dispose();
        _glassRimBrush = null;
        _channelKnobBrush?.Dispose();
        _channelKnobBrush = null;
        _volumeKnobBrush?.Dispose();
        _volumeKnobBrush = null;
        _powerKnobBrush?.Dispose();
        _powerKnobBrush = null;
        _ledGlowBrush?.Dispose();
        _ledGlowBrush = null;
        _cabinetClipGeometry?.Dispose();
        _cabinetClipGeometry = null;
        _cabinetBodyGeometry?.Dispose();
        _cabinetBodyGeometry = null;
        _bezelGeometry?.Dispose();
        _bezelGeometry = null;
        _woodGrainDark?.Dispose();
        _woodGrainDark = null;
        _woodGrainLight?.Dispose();
        _woodGrainLight = null;
        _glassEdgeTop?.Dispose();
        _glassEdgeTop = null;
        _glassEdgeBottom?.Dispose();
        _glassEdgeBottom = null;
        _glassEdgeLeft?.Dispose();
        _glassEdgeLeft = null;
        _glassEdgeRight?.Dispose();
        _glassEdgeRight = null;
        DisposeMaterialTextures();
        _glassGeometry?.Dispose();
        _glassGeometry = null;
        _fmtBrand?.Dispose();
        _fmtBrand = null;
        _fmtBrandSub?.Dispose();
        _fmtBrandSub = null;
        _fmtControlLabel?.Dispose();
        _fmtControlLabel = null;
        _fmtControlTick?.Dispose();
        _fmtControlTick = null;
        _layoutResourcesReady = false;
    }

    private void EnsureLayoutResources(ICanvasResourceCreator rc, CrtLayout layout, float dpi)
    {
        if (_layoutResourcesReady && MathF.Abs(_layoutDpi - dpi) < 0.001f &&
            _layout.Cabinet.Equals(layout.Cabinet) && _layout.Glass.Equals(layout.Glass))
            return;

        DisposeLayoutResources();
        _layout = layout;
        _layoutDpi = dpi;
        _layoutResourcesReady = true;

        var g = _glassDipRect;
        var cab = layout.Cabinet;
        var glass = layout.Glass;
        var scale = MathF.Max(0.5f, layout.Scale);

        Color C(byte r, byte g2, byte b, byte a = 255) => Color.FromArgb(a, r, g2, b);

        EnsureMaterialTextures(rc);

        // ---------- room ----------
        _tableBackY = (float)(cab.Y + cab.Height * 0.765f);
        _wallBaseHeight = MathF.Max(18f, 34f * scale);
        var tableH = MathF.Max(24f, _canvasH - _tableBackY);

        _roomBrush = new CanvasLinearGradientBrush(rc, [
            new CanvasGradientStop { Position = 0f, Color = C(38, 29, 22) },
            new CanvasGradientStop { Position = 0.55f, Color = C(25, 19, 15) },
            new CanvasGradientStop { Position = 1f, Color = C(20, 15, 12) }
        ])
        {
            StartPoint = new Vector2(_canvasW * 0.5f, 0f),
            EndPoint = new Vector2(_canvasW * 0.5f, _tableBackY)
        };

        _tableBrush = new CanvasLinearGradientBrush(rc, [
            new CanvasGradientStop { Position = 0f, Color = C(34, 24, 16) },
            new CanvasGradientStop { Position = 0.4f, Color = C(26, 18, 12) },
            new CanvasGradientStop { Position = 1f, Color = C(12, 9, 7) }
        ])
        {
            StartPoint = new Vector2(_canvasW * 0.5f, _tableBackY),
            EndPoint = new Vector2(_canvasW * 0.5f, _canvasH)
        };

        _tableShadeBrush = new CanvasLinearGradientBrush(rc, [
            new CanvasGradientStop { Position = 0f, Color = C(0, 0, 0, 130) },
            new CanvasGradientStop { Position = 0.09f, Color = C(0, 0, 0, 36) },
            new CanvasGradientStop { Position = 0.3f, Color = C(0, 0, 0, 0) },
            new CanvasGradientStop { Position = 0.72f, Color = C(0, 0, 0, 46) },
            new CanvasGradientStop { Position = 1f, Color = C(0, 0, 0, 150) }
        ])
        {
            StartPoint = new Vector2(_canvasW * 0.5f, _tableBackY),
            EndPoint = new Vector2(_canvasW * 0.5f, _canvasH)
        };

        _wallBaseBrush = new CanvasLinearGradientBrush(rc, [
            new CanvasGradientStop { Position = 0f, Color = C(0, 0, 0, 0) },
            new CanvasGradientStop { Position = 1f, Color = C(6, 4, 3, 110) }
        ])
        {
            StartPoint = new Vector2(_canvasW * 0.5f, _tableBackY - _wallBaseHeight),
            EndPoint = new Vector2(_canvasW * 0.5f, _tableBackY)
        };

        _woodSheenBrush = new CanvasLinearGradientBrush(rc, [
            new CanvasGradientStop { Position = 0f, Color = C(255, 236, 204, 26) },
            new CanvasGradientStop { Position = 0.32f, Color = C(255, 236, 204, 0) },
            new CanvasGradientStop { Position = 1f, Color = C(0, 0, 0, 14) }
        ])
        {
            StartPoint = new Vector2((float)cab.X, (float)cab.Y),
            EndPoint = new Vector2((float)cab.X + (float)cab.Width * 0.55f, (float)cab.Bottom)
        };

        var glassCenter = new Vector2((float)(g.X + g.Width * 0.5), (float)(g.Y + g.Height * 0.5));

        _ambientGlowBrush = new CanvasRadialGradientBrush(rc, [
            new CanvasGradientStop { Position = 0f, Color = C(255, 224, 180, 74) },
            new CanvasGradientStop { Position = 0.55f, Color = C(255, 206, 160, 30) },
            new CanvasGradientStop { Position = 1f, Color = C(255, 190, 140, 0) }
        ])
        {
            Center = glassCenter,
            RadiusX = MathF.Max(80f, (float)cab.Width * 0.66f),
            RadiusY = MathF.Max(80f, (float)cab.Height * 0.76f)
        };

        _tableSpillBrush = new CanvasRadialGradientBrush(rc, [
            new CanvasGradientStop { Position = 0f, Color = C(255, 200, 145, 58) },
            new CanvasGradientStop { Position = 0.45f, Color = C(255, 185, 130, 22) },
            new CanvasGradientStop { Position = 1f, Color = C(255, 170, 110, 0) }
        ])
        {
            Center = new Vector2((float)(cab.X + cab.Width * 0.5), (float)cab.Bottom),
            RadiusX = MathF.Max(80f, (float)cab.Width * 0.52f),
            RadiusY = MathF.Max(40f, tableH * 0.95f)
        };

        _spillBrush = new CanvasRadialGradientBrush(rc, [
            new CanvasGradientStop { Position = 0f, Color = C(190, 215, 255, 10) },
            new CanvasGradientStop { Position = 0.55f, Color = C(180, 205, 235, 22) },
            new CanvasGradientStop { Position = 1f, Color = C(170, 190, 220, 0) }
        ])
        {
            Center = glassCenter,
            RadiusX = MathF.Max(60f, (float)g.Width * 0.78f),
            RadiusY = MathF.Max(60f, (float)g.Height * 0.94f)
        };

        _floorCenter = new Vector2((float)(cab.X + cab.Width * 0.5), (float)(cab.Bottom + 6f * scale));
        _floorRx = MathF.Max(40f, (float)cab.Width * 0.5f);
        _floorRy = MathF.Max(10f, (float)cab.Height * 0.075f);
        _floorShadowBrush = new CanvasRadialGradientBrush(rc, [
            new CanvasGradientStop { Position = 0f, Color = C(0, 0, 0, 150) },
            new CanvasGradientStop { Position = 0.7f, Color = C(0, 0, 0, 62) },
            new CanvasGradientStop { Position = 1f, Color = C(0, 0, 0, 0) }
        ])
        {
            Center = _floorCenter,
            RadiusX = _floorRx,
            RadiusY = _floorRy
        };

        var diag = MathF.Sqrt(_canvasW * _canvasW + _canvasH * _canvasH) * 0.56f;
        _roomVignetteBrush = new CanvasRadialGradientBrush(rc, [
            new CanvasGradientStop { Position = 0f, Color = C(0, 0, 0, 0) },
            new CanvasGradientStop { Position = 0.6f, Color = C(0, 0, 0, 20) },
            new CanvasGradientStop { Position = 1f, Color = C(0, 0, 0, 128) }
        ])
        {
            Center = new Vector2(_canvasW * 0.5f, _canvasH * 0.5f),
            RadiusX = diag,
            RadiusY = diag
        };

        // ---------- cabinet ----------
        _woodBrush = new CanvasLinearGradientBrush(rc, [
            new CanvasGradientStop { Position = 0f, Color = C(128, 87, 51) },
            new CanvasGradientStop { Position = 0.42f, Color = C(95, 62, 33) },
            new CanvasGradientStop { Position = 1f, Color = C(52, 30, 14) }
        ])
        {
            StartPoint = new Vector2((float)cab.X, (float)cab.Y),
            EndPoint = new Vector2((float)cab.Right, (float)cab.Bottom)
        };

        _cabinetRimBrush = new CanvasLinearGradientBrush(rc, [
            new CanvasGradientStop { Position = 0f, Color = C(240, 208, 168, 120) },
            new CanvasGradientStop { Position = 0.45f, Color = C(200, 160, 120, 18) },
            new CanvasGradientStop { Position = 1f, Color = C(20, 10, 4, 150) }
        ])
        {
            StartPoint = new Vector2((float)cab.X, (float)cab.Y),
            EndPoint = new Vector2((float)cab.Right, (float)cab.Bottom)
        };

        var woodPad = (float)cab.Width * 0.014f;
        var bezelRect = new Rect(cab.X + woodPad, cab.Y + woodPad,
            (float)layout.Panel.X - (float)cab.X - woodPad * 2f, (float)cab.Height - woodPad * 2f);
        var bezelRadius = (float)layout.GlassRadius + woodPad * 1.4f;
        _bezelBrush = new CanvasLinearGradientBrush(rc, [
            new CanvasGradientStop { Position = 0f, Color = C(58, 53, 47) },
            new CanvasGradientStop { Position = 0.5f, Color = C(35, 32, 28) },
            new CanvasGradientStop { Position = 1f, Color = C(17, 15, 13) }
        ])
        {
            StartPoint = new Vector2((float)bezelRect.X, (float)bezelRect.Y),
            EndPoint = new Vector2((float)bezelRect.Right, (float)bezelRect.Bottom)
        };

        _trimBrush = new CanvasLinearGradientBrush(rc, [
            new CanvasGradientStop { Position = 0f, Color = C(228, 216, 198, 130) },
            new CanvasGradientStop { Position = 0.5f, Color = C(140, 128, 110, 70) },
            new CanvasGradientStop { Position = 1f, Color = C(46, 40, 34, 150) }
        ])
        {
            StartPoint = new Vector2((float)bezelRect.X, (float)bezelRect.Y),
            EndPoint = new Vector2((float)bezelRect.Right, (float)bezelRect.Bottom)
        };

        var plate = layout.PanelPlate;
        _panelBrush = new CanvasLinearGradientBrush(rc, [
            new CanvasGradientStop { Position = 0f, Color = C(52, 47, 41) },
            new CanvasGradientStop { Position = 0.5f, Color = C(33, 29, 25) },
            new CanvasGradientStop { Position = 1f, Color = C(19, 16, 14) }
        ])
        {
            StartPoint = new Vector2((float)plate.X, (float)plate.Y),
            EndPoint = new Vector2((float)plate.Right, (float)plate.Bottom)
        };

        // wood grain: cached wavy horizontal polylines
        {
            var cabRadius = MathF.Max(3f, (float)cab.Width * 0.022f);
            _cabinetBodyGeometry = BuildCurvedRectGeometry(rc, cab, cabRadius, CabinetBulge);
            _cabinetClipGeometry = BuildCurvedRectGeometry(rc, new Rect(cab.X + 1.5, cab.Y + 1.5, cab.Width - 3, cab.Height - 3), cabRadius, CabinetBulge);
            _bezelGeometry = BuildCurvedRectGeometry(rc, bezelRect, bezelRadius, BezelBulge);
            _woodGrainDark = BuildWoodGrain(rc, cab, dark: true);
            _woodGrainLight = BuildWoodGrain(rc, cab, dark: false);
        }

        // glass geometry + rim/edge brushes
        _glassGeometry = BuildCurvedRectGeometry(rc, g, (float)layout.GlassRadius, GlassBulge);
        _glassRimBrush = new CanvasLinearGradientBrush(rc, [
            new CanvasGradientStop { Position = 0f, Color = C(255, 255, 255, 70) },
            new CanvasGradientStop { Position = 0.45f, Color = C(255, 255, 255, 6) },
            new CanvasGradientStop { Position = 1f, Color = C(0, 0, 0, 120) }
        ])
        {
            StartPoint = new Vector2((float)g.X, (float)g.Y),
            EndPoint = new Vector2((float)g.Right, (float)g.Bottom)
        };

        BuildGlassEdgeBrushes(rc, ExpandRect(g, GlassBulge));

        // knobs
        _channelKnobBrush = CreateKnobBrush(rc, layout.ChannelKnobCenter, layout.ChannelKnobRadius * 0.72f);
        _volumeKnobBrush = CreateKnobBrush(rc, layout.VolumeKnobCenter, layout.VolumeKnobRadius * 0.72f);
        _powerKnobBrush = CreateKnobBrush(rc, layout.PowerCenter, layout.PowerRadius * 0.74f);

        _ledGlowBrush = new CanvasRadialGradientBrush(rc, [
            new CanvasGradientStop { Position = 0f, Color = C(170, 255, 150, 220) },
            new CanvasGradientStop { Position = 0.35f, Color = C(150, 255, 130, 90) },
            new CanvasGradientStop { Position = 1f, Color = C(140, 255, 120, 0) }
        ])
        {
            Center = layout.LedCenter,
            RadiusX = layout.LedRadius * 6.5f,
            RadiusY = layout.LedRadius * 6.5f
        };

        // bottom brand strip (offset accounts for the downward glass bulge)
        var bottomSpace = (float)bezelRect.Bottom - (float)glass.Bottom;
        _brandY = (float)glass.Bottom + bottomSpace * 0.34f;
        _brandSubY = (float)glass.Bottom + bottomSpace * 0.64f;
        _labelGap = MathF.Max(14f, 22f * scale);

        _fmtBrand = CreateDeviceFormat(rc, 16f * scale, dpi, CanvasHorizontalAlignment.Center);
        _fmtBrandSub = CreateDeviceFormat(rc, 10f * scale, dpi, CanvasHorizontalAlignment.Center);
        _fmtControlLabel = CreateDeviceFormat(rc, 10f * scale, dpi, CanvasHorizontalAlignment.Center);
        _fmtControlTick = CreateDeviceFormat(rc, 9f * scale, dpi, CanvasHorizontalAlignment.Center);
    }

    private CanvasTextFormat CreateDeviceFormat(ICanvasResourceCreator rc, float targetDip, float dpi, CanvasHorizontalAlignment align)
    {
        var devicePx = MathF.Max(12f, 12f * MathF.Round(MathF.Max(1f, targetDip * dpi / 12f)));
        return new CanvasTextFormat
        {
            FontFamily = _pixelFamily,
            FontSize = devicePx / dpi,
            HorizontalAlignment = align,
            WordWrapping = CanvasWordWrapping.NoWrap
        };
    }

    private CanvasRadialGradientBrush CreateKnobBrush(ICanvasResourceCreator rc, Vector2 center, float radius)
    {
        return new CanvasRadialGradientBrush(rc, [
            new CanvasGradientStop { Position = 0f, Color = Color.FromArgb(255, 128, 116, 98) },
            new CanvasGradientStop { Position = 0.55f, Color = Color.FromArgb(255, 64, 56, 47) },
            new CanvasGradientStop { Position = 1f, Color = Color.FromArgb(255, 24, 21, 17) }
        ])
        {
            Center = center,
            RadiusX = radius,
            RadiusY = radius,
            OriginOffset = new Vector2(-radius * 0.26f, -radius * 0.30f)
        };
    }

    private void BuildGlassEdgeBrushes(ICanvasResourceCreator rc, Rect g)
    {
        var topBand = (float)g.Height * 0.10f;
        var bottomBand = (float)g.Height * 0.12f;
        var leftBand = (float)g.Width * 0.06f;
        var rightBand = (float)g.Width * 0.07f;

        _glassEdgeTop = new CanvasLinearGradientBrush(rc, [
            new CanvasGradientStop { Position = 0f, Color = Color.FromArgb(150, 0, 0, 0) },
            new CanvasGradientStop { Position = 1f, Color = Color.FromArgb(0, 0, 0, 0) }
        ])
        {
            StartPoint = new Vector2((float)g.X, (float)g.Y),
            EndPoint = new Vector2((float)g.X, (float)g.Y + topBand)
        };

        _glassEdgeBottom = new CanvasLinearGradientBrush(rc, [
            new CanvasGradientStop { Position = 0f, Color = Color.FromArgb(160, 0, 0, 0) },
            new CanvasGradientStop { Position = 1f, Color = Color.FromArgb(0, 0, 0, 0) }
        ])
        {
            StartPoint = new Vector2((float)g.X, (float)g.Bottom),
            EndPoint = new Vector2((float)g.X, (float)g.Bottom - bottomBand)
        };

        _glassEdgeLeft = new CanvasLinearGradientBrush(rc, [
            new CanvasGradientStop { Position = 0f, Color = Color.FromArgb(130, 0, 0, 0) },
            new CanvasGradientStop { Position = 1f, Color = Color.FromArgb(0, 0, 0, 0) }
        ])
        {
            StartPoint = new Vector2((float)g.X, (float)g.Y),
            EndPoint = new Vector2((float)g.X + leftBand, (float)g.Y)
        };

        _glassEdgeRight = new CanvasLinearGradientBrush(rc, [
            new CanvasGradientStop { Position = 0f, Color = Color.FromArgb(140, 0, 0, 0) },
            new CanvasGradientStop { Position = 1f, Color = Color.FromArgb(0, 0, 0, 0) }
        ])
        {
            StartPoint = new Vector2((float)g.Right, (float)g.Y),
            EndPoint = new Vector2((float)g.Right - rightBand, (float)g.Y)
        };
    }

    private static CanvasGeometry BuildWoodGrain(ICanvasResourceCreator rc, Rect cab, bool dark)
    {
        using var builder = new CanvasPathBuilder(rc);
        var count = dark ? 26 : 22;
        var rows = dark ? 34 : 28;
        var index = 0;
        for (var i = 0; i < rows; i++)
        {
            if ((i % 2 == 0) != dark) continue;
            var y0 = (float)cab.Y + ((i + 0.5f) / rows) * (float)cab.Height;
            var phase = i * 1.37f + (dark ? 0.9f : 2.4f);
            var amp = (1.0f + (i % 5) * 0.45f) * (float)cab.Height / 300f;
            var freq = 0.011f + (i % 3) * 0.004f;
            var steps = 22;
            var startX = (float)cab.X - 4f;
            var width = (float)cab.Width + 8f;
            var prev = new Vector2(startX,
                y0 + MathF.Sin(startX * freq + phase) * amp + MathF.Sin(startX * freq * 2.3f + phase * 0.7f) * amp * 0.4f);
            builder.BeginFigure(prev);
            for (var k = 1; k <= steps; k++)
            {
                var x = startX + width * k / steps;
                var y = y0 + MathF.Sin(x * freq + phase) * amp + MathF.Sin(x * freq * 2.3f + phase * 0.7f) * amp * 0.4f;
                var pt = new Vector2(x, y);
                builder.AddLine(pt);
                prev = pt;
            }
            builder.EndFigure(CanvasFigureLoop.Open);
            index++;
            if (index >= count) break;
        }

        return CanvasGeometry.CreatePath(builder);
    }

    // -------------------- Room / cabinet drawing --------------------

    private void DrawRoom(CanvasDrawingSession ds, CrtDrawState st, CrtLayout layout, float dpi, float t)
    {
        var tableBackY = _tableBackY;

        // wall
        ds.FillRectangle(new Rect(0, 0, _canvasW, tableBackY + 1f), _roomBrush!);

        if (st.PowerOffProgress < 1f && st.PowerOnProgress > 0f && _ambientGlowBrush != null)
        {
            var glow = st.MotionEnabled ? 0.86f + 0.14f * MathF.Sin(t * 8.3f) + 0.06f * (Hash01(t * 21f) - 0.5f) : 1f;
            var power = st.PowerOffProgress > 0f ? 1f - Math.Clamp(st.PowerOffProgress * 1.5f, 0f, 1f) : 1f;
            _ambientGlowBrush.Opacity = Math.Clamp(glow * power, 0f, 1f);
            ds.FillRectangle(new Rect(0, 0, _canvasW, tableBackY), _ambientGlowBrush);
        }

        // softening shadow where the wall meets the table
        if (_wallBaseBrush != null)
            ds.FillRectangle(new Rect(0, tableBackY - _wallBaseHeight, _canvasW, _wallBaseHeight + 1f), _wallBaseBrush);

        // table top: base tint, wood grain, plank seams, then lighting
        var tableRect = new Rect(0, tableBackY, _canvasW, _canvasH - tableBackY);
        ds.FillRectangle(tableRect, _tableBrush!);
        if (_woodTexture != null)
            ds.DrawImage(_woodTexture, tableRect,
                new Rect(0, 0, _woodTexture.SizeInPixels.Width, _woodTexture.SizeInPixels.Height),
                0.52f, CanvasImageInterpolation.Linear);
        var tableH = (float)tableRect.Height;
        foreach (var f in new[] { 0.34f, 0.70f })
        {
            var sy = Snap(tableBackY + tableH * f, dpi);
            ds.FillRectangle(new Rect(0, sy, _canvasW, 1f), Color.FromArgb(58, 6, 4, 3));
            ds.FillRectangle(new Rect(0, sy + 1f, _canvasW, 1f), Color.FromArgb(12, 255, 220, 180));
        }
        if (_tableShadeBrush != null)
            ds.FillRectangle(tableRect, _tableShadeBrush);
        if (_tableSpillBrush != null)
        {
            _tableSpillBrush.Opacity = _ambientGlowBrush?.Opacity ?? 1f;
            ds.FillRectangle(tableRect, _tableSpillBrush);
        }

        // table back edge
        var edgeY = Snap(tableBackY, dpi);
        ds.FillRectangle(new Rect(0, edgeY, _canvasW, 1f), Color.FromArgb(96, 5, 4, 3));
        ds.FillRectangle(new Rect(0, edgeY + 1f, _canvasW, 1f), Color.FromArgb(18, 255, 214, 170));

        // contact shadow under the set
        if (_floorShadowBrush != null)
            ds.FillEllipse(_floorCenter, _floorRx, _floorRy, _floorShadowBrush);
    }

    private void DrawCabinetBody(CanvasDrawingSession ds, CrtDrawState st, CrtLayout layout, float dpi, float t)
    {
        var cab = layout.Cabinet;
        var scale = layout.Scale;
        var radius = MathF.Max(3f, (float)cab.Width * 0.022f);

        // feet
        var feetW = MathF.Max(10f, (float)cab.Width * 0.075f);
        var feetH = MathF.Max(4f, (float)cab.Height * 0.018f);
        var feetY = (float)cab.Bottom - 2f;
        var leftFoot = new Rect(cab.X + cab.Width * 0.10, feetY, feetW, feetH);
        var rightFoot = new Rect(cab.Right - cab.Width * 0.10 - feetW, feetY, feetW, feetH);
        ds.FillRoundedRectangle(leftFoot, 2f, 2f, Color.FromArgb(255, 22, 15, 10));
        ds.FillRoundedRectangle(rightFoot, 2f, 2f, Color.FromArgb(255, 22, 15, 10));

        // soft drop shadow
        ds.FillRoundedRectangle(new Rect(cab.X + 2f, cab.Y + 6f * scale, cab.Width, cab.Height), radius, radius,
            Color.FromArgb(110, 0, 0, 0));

        // wood body
        if (_cabinetBodyGeometry != null)
            ds.FillGeometry(_cabinetBodyGeometry, _woodBrush!);
        else
            ds.FillRoundedRectangle(cab, radius, radius, _woodBrush!);
        using (ds.CreateLayer(1f, _cabinetClipGeometry!))
        {
            if (_woodTexture != null)
                ds.DrawImage(_woodTexture, cab,
                    new Rect(0, 0, _woodTexture.SizeInPixels.Width, _woodTexture.SizeInPixels.Height),
                    0.6f, CanvasImageInterpolation.Linear);
            if (_woodGrainDark != null)
                ds.DrawGeometry(_woodGrainDark, Color.FromArgb(30, 24, 12, 4), MathF.Max(1.2f, 1.8f * scale));
            if (_woodGrainLight != null)
                ds.DrawGeometry(_woodGrainLight, Color.FromArgb(20, 232, 186, 128), MathF.Max(0.9f, 1.15f * scale));
            // specular sheen from the upper-left plus a faint vertical light falloff
            if (_woodSheenBrush != null)
                ds.FillRectangle(cab, _woodSheenBrush);
            ds.FillRectangle(cab, Color.FromArgb(14, 255, 220, 180));
            // inner edge occlusion so the rounded silhouette sits into the wood
            if (_cabinetBodyGeometry != null)
                ds.DrawGeometry(_cabinetBodyGeometry, Color.FromArgb(64, 0, 0, 0), MathF.Max(3f, 6f * scale));
        }
        if (_cabinetBodyGeometry != null)
            ds.DrawGeometry(_cabinetBodyGeometry, _cabinetRimBrush!, MathF.Max(1.2f, 1.8f * scale));

        // tube bezel
        var woodPad = (float)cab.Width * 0.014f;
        var bezelRect = new Rect(cab.X + woodPad, cab.Y + woodPad,
            (float)layout.Panel.X - (float)cab.X - woodPad * 2f, (float)cab.Height - woodPad * 2f);
        var bezelRadius = (float)layout.GlassRadius + woodPad * 1.4f;

        ds.FillRoundedRectangle(new Rect(bezelRect.X + 1f, bezelRect.Y + 2f, bezelRect.Width, bezelRect.Height),
            bezelRadius, bezelRadius, Color.FromArgb(90, 0, 0, 0));
        if (_bezelGeometry != null)
        {
            ds.FillGeometry(_bezelGeometry, _bezelBrush!);
            ds.DrawGeometry(_bezelGeometry, _trimBrush!, MathF.Max(1f, 1.6f * scale));
        }
        else
        {
            ds.FillRoundedRectangle(bezelRect, bezelRadius, bezelRadius, _bezelBrush!);
            ds.DrawRoundedRectangle(new Rect(bezelRect.X + 1f, bezelRect.Y + 1f, bezelRect.Width - 2f, bezelRect.Height - 2f),
                bezelRadius, bezelRadius, _trimBrush!, MathF.Max(1f, 1.6f * scale));
        }

        // recessed shadow ring where the curved glass sinks into the bezel
        if (_glassGeometry != null)
        {
            ds.DrawGeometry(_glassGeometry, Color.FromArgb(120, 4, 3, 2), MathF.Max(3f, 7f * scale));
            ds.DrawGeometry(_glassGeometry, Color.FromArgb(56, 4, 3, 2), MathF.Max(9f, 18f * scale));
        }

        // brand strip under the glass
        if (_fmtBrand != null)
        {
            ds.DrawText("BETTERLYRICS", new Rect(bezelRect.X, _brandY + 1f, bezelRect.Width, 24f),
                Color.FromArgb(110, 0, 0, 0), _fmtBrand);
            ds.DrawText("BETTERLYRICS", new Rect(bezelRect.X, _brandY, bezelRect.Width, 24f),
                Color.FromArgb(188, 208, 192, 162), _fmtBrand);
        }
        if (_fmtBrandSub != null)
        {
            ds.DrawText("COLOR TV · MODEL BL-2025", new Rect(bezelRect.X, _brandSubY, bezelRect.Width, 18f),
                Color.FromArgb(122, 176, 162, 136), _fmtBrandSub);
        }

        // control panel plate
        var plate = layout.PanelPlate;
        var plateRadius = MathF.Max(3f, (float)plate.Width * 0.10f);
        ds.FillRoundedRectangle(plate, plateRadius, plateRadius, _panelBrush!);
        ds.DrawRoundedRectangle(new Rect(plate.X + 1f, plate.Y + 1f, plate.Width - 2f, plate.Height - 2f),
            plateRadius, plateRadius, Color.FromArgb(120, 228, 216, 198), MathF.Max(0.8f, 1.1f * scale));
        ds.DrawRoundedRectangle(new Rect(plate.X - 1f, plate.Y - 1f, plate.Width + 2f, plate.Height + 2f),
            plateRadius + 1f, plateRadius + 1f, Color.FromArgb(120, 10, 8, 6), MathF.Max(1f, 1.5f * scale));

        // speaker louvre
        var speaker = layout.Speaker;
        const int slats = 9;
        var pitch = (float)speaker.Height / slats;
        var slotH = MathF.Max(1.5f, pitch * 0.44f);
        for (var i = 0; i < slats; i++)
        {
            var y = (float)speaker.Y + i * pitch + (pitch - slotH) * 0.5f;
            var slot = new Rect(speaker.X, y, speaker.Width, slotH);
            ds.FillRoundedRectangle(slot, slotH * 0.5f, slotH * 0.5f, Color.FromArgb(255, 10, 9, 8));
            ds.DrawLine(new Vector2((float)speaker.X + 2f, (float)(y + slotH + 0.5f)),
                new Vector2((float)speaker.Right - 2f, (float)(y + slotH + 0.5f)),
                Color.FromArgb(55, 230, 214, 190), 1f);
        }
    }

    private void DrawSpill(CanvasDrawingSession ds, CrtDrawState st, CrtLayout layout, float dpi, float t)
    {
        if (_spillBrush == null) return;
        if (st.PowerOffProgress > 0f)
        {
            _spillBrush.Opacity = Math.Clamp(1f - st.PowerOffProgress * 1.6f, 0f, 1f);
            if (_spillBrush.Opacity <= 0.01f) return;
        }
        else
        {
            _spillBrush.Opacity = st.MotionEnabled ? 0.85f + 0.15f * MathF.Sin(t * 7.1f) : 0.9f;
        }

        ds.Blend = CanvasBlend.Add;
        ds.FillRectangle(new Rect(0, 0, _canvasW, _canvasH), _spillBrush);
        ds.Blend = CanvasBlend.SourceOver;
    }

    private void DrawScreen(CanvasDrawingSession ds, CrtDrawState st, CrtLayout layout, float dpi, float t)
    {
        if (_postTarget == null || _glassGeometry == null) return;
        var g = _glassDipRect;
        var pxW = _targetW;
        var pxH = _targetH;
        if (pxW <= 0 || pxH <= 0) return;

        var src = new Rect(0, 0, pxW, pxH);
        var gEx = ExpandRect(g, GlassBulge);
        var center = new Vector2((float)(g.X + g.Width * 0.5), (float)(g.Y + g.Height * 0.5));

        var dest = gEx;
        var collapsing = false;
        var flash = 0f;

        if (st.PowerOffProgress > 0f)
        {
            collapsing = true;
            var p = Math.Clamp(st.PowerOffProgress, 0f, 1f);
            const float phaseA = 0.62f;
            if (p < phaseA)
            {
                var k = p / phaseA;
                dest = SqueezeVertical(gEx, MathF.Max(0.008f, 1f - EaseInQuad(k)));
                flash = 0.5f + 0.5f * k;
            }
            else
            {
                var k = (p - phaseA) / (1f - phaseA);
                dest = SqueezeBoth(gEx, 0.008f, MathF.Max(0.004f, 1f - EaseInQuad(k)));
                flash = 1f;
            }
        }
        else if (st.PowerOnProgress < 1f)
        {
            collapsing = true;
            var p = Math.Clamp(st.PowerOnProgress, 0f, 1f);
            const float phaseA = 0.38f;
            if (p < phaseA)
            {
                var k = p / phaseA;
                dest = SqueezeBoth(gEx, 0.008f, MathF.Max(0.03f, EaseOutCubic(k)));
                flash = 1f;
            }
            else
            {
                var k = (p - phaseA) / (1f - phaseA);
                dest = SqueezeVertical(gEx, MathF.Max(0.008f, EaseOutCubic(k)));
                flash = 0.55f * (1f - k);
            }
        }

        using (ds.CreateLayer(1f, _glassGeometry))
        {
            // dark tube surface behind the picture
            ds.FillRectangle(gEx, Color.FromArgb(255, 3, 3, 4));

            if (dest.Width > 0.5f && dest.Height > 0.5f)
                ds.DrawImage(_postTarget, dest, src, 1f, CanvasImageInterpolation.Linear);

            if (!collapsing)
            {
                ds.Blend = CanvasBlend.Add;
                ds.DrawImage(_bloomBlur!, gEx, src, 0.5f, CanvasImageInterpolation.Linear);
                ds.Blend = CanvasBlend.SourceOver;
            }
            else if (flash > 0.01f)
            {
                var squeeze = MathF.Max((float)dest.Height / (float)gEx.Height, (float)dest.Width / (float)gEx.Width);
                ds.Blend = CanvasBlend.Add;
                if (squeeze < 0.4f)
                {
                    var line = new Rect(dest.X - 5f, center.Y - 1.5f, dest.Width + 10f, 3f);
                    ds.FillRectangle(line, Color.FromArgb((byte)(flash * 210f), 255, 250, 235));
                }
                else
                {
                    ds.FillRectangle(dest, Color.FromArgb((byte)(flash * 26f), 255, 250, 235));
                }
                ds.Blend = CanvasBlend.SourceOver;
            }
        }
    }

    private void DrawGlassOverlay(CanvasDrawingSession ds, CrtDrawState st, CrtLayout layout, float dpi, float t)
    {
        if (_glassGeometry == null) return;
        var g = ExpandRect(_glassDipRect, GlassBulge);
        var topBand = (float)g.Height * 0.10f;
        var bottomBand = (float)g.Height * 0.12f;
        var leftBand = (float)g.Width * 0.06f;
        var rightBand = (float)g.Width * 0.07f;

        using (ds.CreateLayer(1f, _glassGeometry))
        {
            if (_glassEdgeTop != null)
                ds.FillRectangle(new Rect(g.X, g.Y, g.Width, topBand), _glassEdgeTop);
            if (_glassEdgeBottom != null)
                ds.FillRectangle(new Rect(g.X, g.Bottom - bottomBand, g.Width, bottomBand), _glassEdgeBottom);
            if (_glassEdgeLeft != null)
                ds.FillRectangle(new Rect(g.X, g.Y, leftBand, g.Height), _glassEdgeLeft);
            if (_glassEdgeRight != null)
                ds.FillRectangle(new Rect(g.Right - rightBand, g.Y, rightBand, g.Height), _glassEdgeRight);

            if (_glassRimBrush != null)
                ds.DrawGeometry(_glassGeometry, _glassRimBrush, 1.8f);

            // static dust specks
            if (_dustSpecks == null)
            {
                var rnd = new Random(20250513);
                _dustSpecks = new (float, float, float)[16];
                for (var i = 0; i < _dustSpecks.Length; i++)
                    _dustSpecks[i] = (rnd.NextSingle(), rnd.NextSingle(), 0.6f + rnd.NextSingle() * 1.4f);
            }
            foreach (var (fx, fy, size) in _dustSpecks)
            {
                ds.FillRectangle(new Rect(g.X + fx * g.Width, g.Y + fy * g.Height, size, size),
                    Color.FromArgb(28, 235, 230, 220));
            }
        }
    }

    private (float, float, float)[]? _dustSpecks;

    private void DrawCabinetControls(CanvasDrawingSession ds, CrtDrawState st, CrtLayout layout, float dpi, float t)
    {
        var scale = layout.Scale;
        var plate = layout.PanelPlate;

        // labels
        if (_fmtControlLabel != null)
        {
            var labelH = 18f;
            void Label(string text, Vector2 center, float offset)
            {
                var y = Snap(center.Y - offset - _labelGap, dpi) - labelH;
                ds.DrawText(text, new Rect(plate.X, y, plate.Width, labelH),
                    Color.FromArgb(210, 226, 214, 190), _fmtControlLabel);
            }

            Label("CHANNEL", layout.ChannelKnobCenter, layout.ChannelKnobRadius);
            Label("VOLUME", layout.VolumeKnobCenter, layout.VolumeKnobRadius);
            Label("POWER", layout.PowerCenter, layout.PowerRadius);
        }

        // channel numbers around the dial
        if (_fmtControlTick != null)
        {
            for (var i = 0; i < 4; i++)
            {
                var angle = (-135f + i * 90f) * MathF.PI / 180f;
                var dir = new Vector2(MathF.Sin(angle), -MathF.Cos(angle));
                var p = layout.ChannelKnobCenter + dir * (layout.ChannelKnobRadius * 1.24f);
                var rect = new Rect(Snap(p.X - 9f, dpi), Snap(p.Y - 8f, dpi), 18f, 16f);
                var active = MathF.Abs(st.ChannelKnobAngle - (-135f + i * 90f)) < 20f;
                ds.DrawText((i + 1).ToString(), rect,
                    active ? Amber : Color.FromArgb(170, 196, 184, 162), _fmtControlTick);
            }
        }

        // volume ticks
        {
            var ticks = 9;
            for (var i = 0; i < ticks; i++)
            {
                var angle = (-120f + i * 30f) * MathF.PI / 180f;
                var dir = new Vector2(MathF.Sin(angle), -MathF.Cos(angle));
                var p1 = layout.VolumeKnobCenter + dir * (layout.VolumeKnobRadius * 1.18f);
                var p2 = layout.VolumeKnobCenter + dir * (layout.VolumeKnobRadius * 1.34f);
                ds.DrawLine(p1, p2, Color.FromArgb(170, 198, 186, 164), MathF.Max(1f, 1.3f * scale));
            }
        }

        DrawKnob(ds, layout.ChannelKnobCenter, layout.ChannelKnobRadius, st.ChannelKnobAngle,
            st.HoverControl == CrtControlHover.ChannelKnob, false, _channelKnobBrush!, Amber, scale);

        DrawKnob(ds, layout.VolumeKnobCenter, layout.VolumeKnobRadius, st.VolumeKnobAngle,
            st.HoverControl == CrtControlHover.VolumeKnob, false, _volumeKnobBrush!, Color.FromArgb(255, 240, 232, 222), scale);

        // power button + LED
        DrawPowerButton(ds, layout, st, scale, dpi);

        if (_ledGlowBrush != null)
        {
            var led = layout.LedCenter;
            var r = layout.LedRadius;
            var glow = Math.Clamp(st.LedGlow, 0f, 1f);
            ds.FillCircle(led, r * 1.5f, Color.FromArgb(255, 16, 14, 12));
            if (glow > 0.01f)
            {
                _ledGlowBrush.Opacity = glow;
                ds.Blend = CanvasBlend.Add;
                ds.FillCircle(led, r * 6.5f, _ledGlowBrush);
                ds.Blend = CanvasBlend.SourceOver;
                var red = (byte)(90 + 80 * glow);
                var green = (byte)(150 + 90 * glow);
                ds.FillCircle(led, r, Color.FromArgb(255, red, green, 140));
                ds.FillCircle(led, r * 0.45f, Color.FromArgb((byte)(200 * glow), 235, 255, 225));
            }
            else
            {
                ds.FillCircle(led, r, Color.FromArgb(255, 28, 48, 30));
            }
        }
    }

    private void DrawKnob(CanvasDrawingSession ds, Vector2 c, float r, float angleDeg, bool hovered, bool pressed,
        CanvasRadialGradientBrush faceBrush, Color pointerColor, float scale)
    {
        // shadow
        ds.FillCircle(new Vector2(c.X + r * 0.06f, c.Y + r * 0.10f), r * 1.03f, Color.FromArgb(120, 0, 0, 0));

        // knurled skirt
        ds.FillCircle(c, r, Color.FromArgb(255, 46, 40, 34));
        ds.DrawCircle(c, r, Color.FromArgb(170, 138, 122, 100), MathF.Max(1f, 1.2f * scale));
        const int knurls = 36;
        for (var i = 0; i < knurls; i++)
        {
            var a = MathF.Tau * i / knurls;
            var dir = new Vector2(MathF.Sin(a), MathF.Cos(a));
            var p1 = c + dir * (r * 0.82f);
            var p2 = c + dir * (r * 0.97f);
            ds.DrawLine(p1, p2, i % 2 == 0 ? Color.FromArgb(120, 190, 176, 156) : Color.FromArgb(140, 8, 7, 6),
                MathF.Max(1f, r * 0.045f));
        }

        // face
        ds.FillCircle(c, r * 0.72f, faceBrush);
        ds.DrawCircle(c, r * 0.72f, Color.FromArgb(95, 236, 226, 206), MathF.Max(0.8f, 1.1f * scale));

        // pointer
        ds.Transform = Matrix3x2.CreateRotation(angleDeg * MathF.PI / 180f, c);
        var pointerW = MathF.Max(1.6f, r * 0.085f);
        ds.DrawLine(new Vector2(c.X, c.Y - r * 0.20f), new Vector2(c.X, c.Y - r * 0.64f),
            Color.FromArgb(160, 0, 0, 0), pointerW + 1.5f);
        ds.DrawLine(new Vector2(c.X, c.Y - r * 0.20f), new Vector2(c.X, c.Y - r * 0.64f),
            pointerColor, pointerW);
        ds.FillCircle(new Vector2(c.X, c.Y - r * 0.64f), MathF.Max(1.2f, r * 0.05f), pointerColor);
        ds.Transform = Matrix3x2.Identity;

        // center cap
        ds.FillCircle(c, r * 0.23f, Color.FromArgb(255, 78, 70, 60));
        ds.DrawCircle(c, r * 0.23f, Color.FromArgb(110, 224, 210, 186), MathF.Max(0.8f, 1f * scale));

        if (hovered)
        {
            ds.DrawCircle(c, r + 2.5f, Color.FromArgb(205, 255, 204, 102), 2f);
        }
        if (pressed)
        {
            ds.FillCircle(c, r, Color.FromArgb(60, 0, 0, 0));
        }
    }

    private void DrawPowerButton(CanvasDrawingSession ds, CrtLayout layout, CrtDrawState st, float scale, float dpi)
    {
        var c = layout.PowerCenter;
        var r = layout.PowerRadius;
        var hovered = st.HoverControl == CrtControlHover.PowerButton;
        var pressed = st.PowerDepressed;

        ds.FillCircle(new Vector2(c.X + r * 0.08f, c.Y + r * 0.12f), r * 1.05f, Color.FromArgb(110, 0, 0, 0));
        ds.FillCircle(c, r, Color.FromArgb(255, 40, 35, 30));
        ds.DrawCircle(c, r, Color.FromArgb(170, 138, 122, 100), MathF.Max(1f, 1.2f * scale));
        ds.FillCircle(c, r * 0.74f, _powerKnobBrush!);
        ds.DrawCircle(c, r * 0.74f, Color.FromArgb(90, 236, 226, 206), MathF.Max(0.8f, 1f * scale));

        // power glyph
        var glyph = pressed ? Color.FromArgb(255, 255, 214, 130) : Color.FromArgb(230, 236, 230, 214);
        ds.DrawCircle(c, r * 0.34f, glyph, MathF.Max(1.4f, 1.8f * scale));
        ds.FillRectangle(new Rect(Snap(c.X - 1f, dpi), Snap(c.Y - r * 0.46f, dpi), 2f, r * 0.36f),
            Color.FromArgb(255, 40, 35, 30));
        ds.DrawLine(new Vector2(c.X, c.Y - r * 0.44f), new Vector2(c.X, c.Y - r * 0.10f), glyph,
            MathF.Max(1.4f, 1.8f * scale));

        if (hovered)
            ds.DrawCircle(c, r + 2.5f, Color.FromArgb(205, 255, 204, 102), 2f);
        if (pressed)
            ds.FillCircle(c, r, Color.FromArgb(70, 0, 0, 0));
    }

    private void DrawRoomVignette(CanvasDrawingSession ds, CrtLayout layout)
    {
        if (_roomVignetteBrush != null)
            ds.FillRectangle(new Rect(0, 0, _canvasW, _canvasH), _roomVignetteBrush);
    }

    private void DrawFilmGrain(CanvasDrawingSession ds)
    {
        if (_grainTexture == null) return;
        ds.DrawImage(_grainTexture, new Rect(0, 0, _canvasW, _canvasH),
            new Rect(0, 0, _grainTexture.SizeInPixels.Width, _grainTexture.SizeInPixels.Height),
            1f, CanvasImageInterpolation.Linear);
    }

    private static Rect ExpandRect(Rect r, float bulge)
    {
        var w = (float)r.Width * (1f + bulge);
        var h = (float)r.Height * (1f + bulge);
        return new Rect((float)r.X - (w - (float)r.Width) * 0.5f, (float)r.Y - (h - (float)r.Height) * 0.5f, w, h);
    }

    // Rounded rect with convex CRT-style edges: each side bows outward toward its midpoint
    // while the corners stay pinned, matching the barrel curvature of the screen picture.
    private static CanvasGeometry BuildCurvedRectGeometry(ICanvasResourceCreator rc, Rect r, float radius, float bulge)
    {
        var cx = (float)(r.X + r.Width * 0.5);
        var cy = (float)(r.Y + r.Height * 0.5);
        var halfW = (float)r.Width * 0.5f;
        var halfH = (float)r.Height * 0.5f;
        var rr = Math.Clamp(radius, 0.5f, MathF.Min(halfW, halfH));
        var left = (float)r.X;
        var top = (float)r.Y;
        var right = (float)r.Right;
        var bottom = (float)r.Bottom;

        Vector2 Warp(float x, float y)
        {
            var u = (x - cx) / halfW;
            var v = (y - cy) / halfH;
            var sx = 1f + bulge * MathF.Max(0f, 1f - v * v);
            var sy = 1f + bulge * MathF.Max(0f, 1f - u * u);
            return new Vector2(cx + (x - cx) * sx, cy + (y - cy) * sy);
        }

        const int edgeSteps = 10;
        const int cornerSteps = 8;
        var pts = new List<Vector2>((edgeSteps + cornerSteps) * 4);

        void Edge(Vector2 a, Vector2 b)
        {
            for (var i = 0; i < edgeSteps; i++)
            {
                var t = i / (float)edgeSteps;
                pts.Add(Warp(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t));
            }
        }

        void Arc(Vector2 center, float startDeg, float endDeg)
        {
            for (var i = 0; i < cornerSteps; i++)
            {
                var deg = startDeg + (endDeg - startDeg) * (i / (float)cornerSteps);
                var a = deg * MathF.PI / 180f;
                pts.Add(Warp(center.X + MathF.Cos(a) * rr, center.Y + MathF.Sin(a) * rr));
            }
        }

        Edge(new Vector2(left + rr, top), new Vector2(right - rr, top));
        Arc(new Vector2(right - rr, top + rr), -90f, 0f);
        Edge(new Vector2(right, top + rr), new Vector2(right, bottom - rr));
        Arc(new Vector2(right - rr, bottom - rr), 0f, 90f);
        Edge(new Vector2(right - rr, bottom), new Vector2(left + rr, bottom));
        Arc(new Vector2(left + rr, bottom - rr), 90f, 180f);
        Edge(new Vector2(left, bottom - rr), new Vector2(left, top + rr));
        Arc(new Vector2(left + rr, top + rr), 180f, 270f);

        using var builder = new CanvasPathBuilder(rc);
        builder.BeginFigure(pts[0]);
        for (var i = 1; i < pts.Count; i++)
            builder.AddLine(pts[i]);
        builder.EndFigure(CanvasFigureLoop.Closed);
        return CanvasGeometry.CreatePath(builder);
    }

    private static Rect SqueezeVertical(Rect g, float sy)
    {
        var h = (float)g.Height * sy;
        return new Rect(g.X, g.Y + ((float)g.Height - h) * 0.5, g.Width, h);
    }

    private static Rect SqueezeBoth(Rect g, float sy, float sx)
    {
        var h = (float)g.Height * sy;
        var w = (float)g.Width * sx;
        return new Rect(g.X + ((float)g.Width - w) * 0.5, g.Y + ((float)g.Height - h) * 0.5, w, h);
    }

    private static float Snap(float dip, float dpi) => MathF.Round(dip * dpi) / dpi;
}
