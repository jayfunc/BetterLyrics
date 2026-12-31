using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using System;
using System.Numerics;
using Windows.Foundation;
using Windows.UI;

namespace BetterLyrics.WinUI3.Renderer;

internal sealed partial class CrtCreditsRenderer
{
    private float _canvasW;
    private float _canvasH;

    private CanvasLinearGradientBrush? _screenEdgeTop;
    private CanvasLinearGradientBrush? _screenEdgeBottom;
    private CanvasLinearGradientBrush? _screenEdgeLeft;
    private CanvasLinearGradientBrush? _screenEdgeRight;
    private float _screenResW;
    private float _screenResH;
    private (float, float, float)[]? _dustSpecks;

    private void DisposeScreenResources()
    {
        _screenEdgeTop?.Dispose();
        _screenEdgeTop = null;
        _screenEdgeBottom?.Dispose();
        _screenEdgeBottom = null;
        _screenEdgeLeft?.Dispose();
        _screenEdgeLeft = null;
        _screenEdgeRight?.Dispose();
        _screenEdgeRight = null;
        _screenResW = 0f;
        _screenResH = 0f;
    }

    private void EnsureScreenResources(ICanvasResourceCreator rc, float width, float height)
    {
        if (_screenEdgeTop != null &&
            MathF.Abs(_screenResW - width) < 0.5f && MathF.Abs(_screenResH - height) < 0.5f)
        {
            return;
        }

        DisposeScreenResources();
        _screenResW = width;
        _screenResH = height;

        // Soft falloff toward the tube edges so the full-bleed picture reads as curved glass.
        var topBand = height * 0.10f;
        var bottomBand = height * 0.12f;
        var leftBand = width * 0.06f;
        var rightBand = width * 0.07f;

        _screenEdgeTop = new CanvasLinearGradientBrush(rc, [
            new CanvasGradientStop { Position = 0f, Color = Color.FromArgb(70, 0, 0, 0) },
            new CanvasGradientStop { Position = 1f, Color = Color.FromArgb(0, 0, 0, 0) }
        ])
        {
            StartPoint = new Vector2(0f, 0f),
            EndPoint = new Vector2(0f, topBand)
        };

        _screenEdgeBottom = new CanvasLinearGradientBrush(rc, [
            new CanvasGradientStop { Position = 0f, Color = Color.FromArgb(75, 0, 0, 0) },
            new CanvasGradientStop { Position = 1f, Color = Color.FromArgb(0, 0, 0, 0) }
        ])
        {
            StartPoint = new Vector2(0f, height),
            EndPoint = new Vector2(0f, height - bottomBand)
        };

        _screenEdgeLeft = new CanvasLinearGradientBrush(rc, [
            new CanvasGradientStop { Position = 0f, Color = Color.FromArgb(55, 0, 0, 0) },
            new CanvasGradientStop { Position = 1f, Color = Color.FromArgb(0, 0, 0, 0) }
        ])
        {
            StartPoint = new Vector2(0f, 0f),
            EndPoint = new Vector2(leftBand, 0f)
        };

        _screenEdgeRight = new CanvasLinearGradientBrush(rc, [
            new CanvasGradientStop { Position = 0f, Color = Color.FromArgb(60, 0, 0, 0) },
            new CanvasGradientStop { Position = 1f, Color = Color.FromArgb(0, 0, 0, 0) }
        ])
        {
            StartPoint = new Vector2(width, 0f),
            EndPoint = new Vector2(width - rightBand, 0f)
        };
    }

    private void DrawScreen(CanvasDrawingSession ds, CrtDrawState st)
    {
        if (_postTarget == null)
        {
            return;
        }

        var pxW = _targetW;
        var pxH = _targetH;
        if (pxW <= 0 || pxH <= 0)
        {
            return;
        }

        var g = new Rect(0, 0, _canvasW, _canvasH);
        var src = new Rect(0, 0, pxW, pxH);
        var center = new Vector2(_canvasW * 0.5f, _canvasH * 0.5f);

        var dest = g;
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
                dest = SqueezeVertical(g, MathF.Max(0.008f, 1f - EaseInQuad(k)));
                flash = 0.5f + 0.5f * k;
            }
            else
            {
                var k = (p - phaseA) / (1f - phaseA);
                dest = SqueezeBoth(g, 0.008f, MathF.Max(0.004f, 1f - EaseInQuad(k)));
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
                dest = SqueezeBoth(g, 0.008f, MathF.Max(0.03f, EaseOutCubic(k)));
                flash = 1f;
            }
            else
            {
                var k = (p - phaseA) / (1f - phaseA);
                dest = SqueezeVertical(g, MathF.Max(0.008f, EaseOutCubic(k)));
                flash = 0.55f * (1f - k);
            }
        }

        if (dest.Width > 0.5f && dest.Height > 0.5f)
        {
            ds.DrawImage(_postTarget, dest, src, 1f, CanvasImageInterpolation.Linear);
        }

        if (!collapsing)
        {
            ds.Blend = CanvasBlend.Add;
            ds.DrawImage(_bloomBlur!, g, src, 0.62f, CanvasImageInterpolation.Linear);
            ds.Blend = CanvasBlend.SourceOver;
        }
        else if (flash > 0.01f)
        {
            var squeeze = MathF.Max((float)dest.Height / (float)g.Height, (float)dest.Width / (float)g.Width);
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

    private void DrawGlassOverlay(CanvasDrawingSession ds)
    {
        var topBand = _canvasH * 0.10f;
        var bottomBand = _canvasH * 0.12f;
        var leftBand = _canvasW * 0.06f;
        var rightBand = _canvasW * 0.07f;

        if (_screenEdgeTop != null)
        {
            ds.FillRectangle(new Rect(0, 0, _canvasW, topBand), _screenEdgeTop);
        }

        if (_screenEdgeBottom != null)
        {
            ds.FillRectangle(new Rect(0, _canvasH - bottomBand, _canvasW, bottomBand), _screenEdgeBottom);
        }

        if (_screenEdgeLeft != null)
        {
            ds.FillRectangle(new Rect(0, 0, leftBand, _canvasH), _screenEdgeLeft);
        }

        if (_screenEdgeRight != null)
        {
            ds.FillRectangle(new Rect(_canvasW - rightBand, 0, rightBand, _canvasH), _screenEdgeRight);
        }

        // static dust specks
        if (_dustSpecks == null)
        {
            var rnd = new Random(20250513);
            _dustSpecks = new (float, float, float)[16];
            for (var i = 0; i < _dustSpecks.Length; i++)
            {
                _dustSpecks[i] = (rnd.NextSingle(), rnd.NextSingle(), 0.6f + rnd.NextSingle() * 1.4f);
            }
        }
        foreach (var (fx, fy, size) in _dustSpecks)
        {
            ds.FillRectangle(new Rect(fx * _canvasW, fy * _canvasH, size, size),
                Color.FromArgb(28, 235, 230, 220));
        }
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
}
