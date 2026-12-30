using Microsoft.Graphics.Canvas;
using System;
using Windows.Graphics.DirectX;

namespace BetterLyrics.WinUI3.Renderer;

internal sealed partial class CrtCreditsRenderer
{
    private CanvasBitmap? _woodTexture;
    private CanvasBitmap? _grainTexture;

    private void EnsureMaterialTextures(ICanvasResourceCreator rc)
    {
        if (_woodTexture != null && _grainTexture != null) return;

        _woodTexture?.Dispose();
        _woodTexture = null;
        _grainTexture?.Dispose();
        _grainTexture = null;

        _woodTexture = BuildWoodTexture(rc, 512, 384);
        _grainTexture = BuildGrainTexture(rc, 512, 512);
    }

    private void DisposeMaterialTextures()
    {
        _woodTexture?.Dispose();
        _woodTexture = null;
        _grainTexture?.Dispose();
        _grainTexture = null;
    }

    private static float Hash2(int x, int y, int seed)
    {
        unchecked
        {
            var h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777215f;
        }
    }

    private static float ValueNoise(float x, float y, int seed)
    {
        var xi = (int)MathF.Floor(x);
        var yi = (int)MathF.Floor(y);
        var fx = x - xi;
        var fy = y - yi;
        fx = fx * fx * (3f - 2f * fx);
        fy = fy * fy * (3f - 2f * fy);
        var a = Hash2(xi, yi, seed);
        var b = Hash2(xi + 1, yi, seed);
        var c = Hash2(xi, yi + 1, seed);
        var d = Hash2(xi + 1, yi + 1, seed);
        return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
    }

    private static float Fbm(float x, float y, int seed, int octaves)
    {
        var sum = 0f;
        var amp = 0.5f;
        var norm = 0f;
        for (var i = 0; i < octaves; i++)
        {
            sum += ValueNoise(x, y, seed + i * 31) * amp;
            norm += amp;
            x *= 2.03f;
            y *= 2.03f;
            amp *= 0.5f;
        }
        return sum / norm;
    }

    private static float LerpF(float a, float b, float t) => a + (b - a) * t;

    private static CanvasBitmap BuildWoodTexture(ICanvasResourceCreator rc, int w, int h)
    {
        var pixels = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
        {
            var fy = y / (float)h;
            for (var x = 0; x < w; x++)
            {
                var fx = x / (float)w;

                // slow flow warp so the streaks undulate along the board
                var warp = (Fbm(fx * 2.4f, fy * 4.6f, 11, 3) - 0.5f) * 1.4f;
                var streak = Fbm(fx * 1.3f, fy * 15f + warp * 5.5f, 23, 4);
                var rings = MathF.Sin((fy * 8.5f + warp * 4.2f + streak * 2.1f) * MathF.Tau);
                var pore = Fbm(fx * 3.4f, fy * 96f, 41, 2);
                var patch = Fbm(fx * 1.6f, fy * 2.2f, 57, 3);

                var v = 0.50f + rings * 0.5f * 0.12f + (streak - 0.5f) * 0.32f + (patch - 0.5f) * 0.22f;
                v -= SmoothStep(0.62f, 0.86f, pore) * 0.09f;
                v = Math.Clamp(v, 0f, 1f);

                // dark walnut -> warm oak ramp
                var r = LerpF(44f, 172f, v);
                var g = LerpF(27f, 118f, v);
                var b = LerpF(13f, 66f, v);

                var o = (y * w + x) * 4;
                pixels[o] = (byte)b;
                pixels[o + 1] = (byte)g;
                pixels[o + 2] = (byte)r;
                pixels[o + 3] = 255;
            }
        }

        return CanvasBitmap.CreateFromBytes(rc, pixels, w, h, DirectXPixelFormat.B8G8R8A8UIntNormalized, 96f);
    }

    private static CanvasBitmap BuildGrainTexture(ICanvasResourceCreator rc, int w, int h)
    {
        var pixels = new byte[w * h * 4];
        var rnd = new Random(20260214);
        for (var i = 0; i < w * h; i++)
        {
            var g = rnd.NextSingle();
            var amp = (byte)MathF.Round(MathF.Abs(g - 0.5f) * 2f * 9f);
            var o = i * 4;
            if (g > 0.5f)
            {
                pixels[o] = amp;
                pixels[o + 1] = amp;
                pixels[o + 2] = amp;
            }
            pixels[o + 3] = amp;
        }

        return CanvasBitmap.CreateFromBytes(rc, pixels, w, h, DirectXPixelFormat.B8G8R8A8UIntNormalized, 96f);
    }
}
