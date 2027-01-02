using BetterLyrics.Core.Effects;
using BetterLyrics.WinUI3.Shaders;
using ComputeSharp.D2D1.WinUI;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.Graphics.Canvas.UI.Xaml;
using System;
using System.Collections.Generic;
using System.Numerics;
using Windows.UI;

namespace BetterLyrics.WinUI3.Renderer;

public partial class SnowRenderer : EffectRendererBase, IDisposable
{
    private enum ParticleLayer
    {
        Falling,
        SettledOnAlbumArt,
        SettledOnOther
    }

    private PixelShaderEffect<SnowEffect>? _snowEffect;
    private readonly AlbumArtSnowSimulator _albumArtSnowSimulator = new();
    private float _timeAccumulator;
    private bool _isAlbumArtSnowActive;

    public bool IsEnabled { get; set; } = false;
    public float Amount { get; set; } = 0.5f;
    public float Speed { get; set; } = 1.0f;

    public void Dispose()
    {
        StopAlbumArtSnow();
        _snowEffect?.Dispose();
        _snowEffect = null;
    }

    public void LoadResources()
    {
        Dispose();
        _snowEffect = new PixelShaderEffect<SnowEffect>();
    }

    public void ResetAlbumArtSnow()
    {
        _albumArtSnowSimulator.Reset();
    }

    public void ReleaseAlbumArtSnow()
    {
        _albumArtSnowSimulator.ReleaseSettledParticles();
    }

    public void Update(ICanvasAnimatedControl control, TimeSpan deltaTime, float bassEnergy, int breathingIntensity,
        bool is3DEnabled, bool isAlbumArtSnowEnabled, IReadOnlyList<AlbumArtSnowSurface>? surfaces,
        int maxAccumulatedSnowflakes)
    {
        if (_snowEffect == null || !IsEnabled)
        {
            StopAlbumArtSnow();
            return;
        }

        UpdateBreathing(bassEnergy, breathingIntensity);
        _timeAccumulator += (float)deltaTime.TotalSeconds;

        if (is3DEnabled)
        {
            var center = new Vector3((float)control.Size.Width / 2, (float)control.Size.Height / 2, 0);
            UpdateParallaxMatrix(center, true);
        }
        else
        {
            ResetParallaxMatrix();
        }

        if (isAlbumArtSnowEnabled)
        {
            _isAlbumArtSnowActive = true;
            _albumArtSnowSimulator.Update(
                (float)deltaTime.TotalSeconds,
                (float)control.Size.Width,
                (float)control.Size.Height,
                Math.Clamp(Amount * 10f, 0f, 1f),
                Speed,
                surfaces,
                maxAccumulatedSnowflakes);
        }
        else
        {
            StopAlbumArtSnow();
        }
    }

    /// <param name="albumArtParallaxMatrix">
    /// The transform the album art renderer is currently applying to the cover. Snow settled on
    /// the cover is drawn with this exact matrix so it sticks to the tilted cover instead of
    /// following the snow layer's own parallax transform.
    /// </param>
    public void Draw(ICanvasAnimatedControl control, CanvasDrawingSession ds, bool isBreathingEffectEnabled,
        Matrix4x4 albumArtParallaxMatrix)
    {
        if (_snowEffect == null || !IsEnabled)
        {
            return;
        }

        float width = control.ConvertDipsToPixels((float)control.Size.Width, CanvasDpiRounding.Round);
        float height = control.ConvertDipsToPixels((float)control.Size.Height, CanvasDpiRounding.Round);

        var center = new Vector2((float)control.Size.Width / 2, (float)control.Size.Height / 2);

        _snowEffect.ConstantBuffer = new SnowEffect(
            _timeAccumulator,
            new float2(width, height),
            Amount, // 0.0 ~ 1.0
            Speed
        );

        var hasFallingParticles = false;
        var hasSettledOnAlbumArt = false;
        var hasSettledOnOther = false;
        foreach (var particle in _albumArtSnowSimulator.Particles)
        {
            if (!particle.IsSettled)
            {
                hasFallingParticles = true;
            }
            else if (particle.SurfaceKind == AlbumArtSnowSurfaceKind.AlbumArt)
            {
                hasSettledOnAlbumArt = true;
            }
            else
            {
                hasSettledOnOther = true;
            }
        }

        ApplyBreathingTransform(ds, center, isBreathingEffectEnabled);

        // The shader and falling flakes follow the snow layer's own breathing / parallax
        // transform, exactly as before.
        if (_threeDimMatrix.IsIdentity)
        {
            DrawWithParallax(ds, _snowEffect);
            if (hasFallingParticles)
            {
                DrawParticles(ds, ParticleLayer.Falling);
            }
        }
        else
        {
            using var scene = new CanvasCommandList(control);
            using (var sceneDs = scene.CreateDrawingSession())
            {
                sceneDs.DrawImage(_snowEffect);
                if (hasFallingParticles)
                {
                    DrawParticles(sceneDs, ParticleLayer.Falling);
                }
            }

            DrawWithParallax(ds, scene);
        }

        // Settled snow belongs to the element it rests on. Clear the snow layer transform so
        // snow on song info / progress bar / playback controls stays fixed, and draw snow on
        // the cover with the album art renderer's transform.
        ds.Transform = Matrix3x2.Identity;

        if (hasSettledOnOther)
        {
            DrawParticles(ds, ParticleLayer.SettledOnOther);
        }

        if (hasSettledOnAlbumArt)
        {
            if (albumArtParallaxMatrix.IsIdentity)
            {
                DrawParticles(ds, ParticleLayer.SettledOnAlbumArt);
            }
            else
            {
                using var settledScene = new CanvasCommandList(control);
                using (var settledDs = settledScene.CreateDrawingSession())
                {
                    DrawParticles(settledDs, ParticleLayer.SettledOnAlbumArt);
                }

                using var parallax = new Transform3DEffect
                {
                    Source = settledScene,
                    TransformMatrix = albumArtParallaxMatrix
                };
                ds.DrawImage(parallax);
            }
        }
    }

    private void DrawParticles(CanvasDrawingSession ds, ParticleLayer layer)
    {
        const float haloRadiusFactor = 1.65f;
        const float haloOpacityFactor = 0.22f;

        foreach (var particle in _albumArtSnowSimulator.Particles)
        {
            var shouldDraw = layer switch
            {
                ParticleLayer.Falling => !particle.IsSettled,
                ParticleLayer.SettledOnAlbumArt => particle.IsSettled &&
                                                  particle.SurfaceKind == AlbumArtSnowSurfaceKind.AlbumArt,
                ParticleLayer.SettledOnOther => particle.IsSettled &&
                                                particle.SurfaceKind != AlbumArtSnowSurfaceKind.AlbumArt,
                _ => false
            };
            if (!shouldDraw)
            {
                continue;
            }

            var alpha = (byte)Math.Clamp((int)MathF.Round(particle.Opacity * 255f), 0, 255);
            var haloAlpha = (byte)Math.Clamp((int)MathF.Round(particle.Opacity * haloOpacityFactor * 255f), 0, 255);

            // A faint wider disc softens the edge so the physical flakes read like the
            // blurred, semi-transparent flakes generated by the snow shader.
            ds.FillCircle(particle.X, particle.Y, particle.Radius * haloRadiusFactor,
                Color.FromArgb(haloAlpha, 255, 255, 255));
            ds.FillCircle(particle.X, particle.Y, particle.Radius, Color.FromArgb(alpha, 255, 255, 255));
        }
    }

    private void StopAlbumArtSnow()
    {
        if (!_isAlbumArtSnowActive)
        {
            return;
        }

        _albumArtSnowSimulator.Reset();
        _isAlbumArtSnowActive = false;
    }
}
