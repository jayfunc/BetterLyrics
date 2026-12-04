using ComputeSharp;
using ComputeSharp.D2D1;

namespace BetterLyrics.WinUI3.Shaders;

/// <summary>
/// Combined per-pixel scene styling: color grade, palette quantization with optional ordered
/// dithering, luminance-weighted film grain, CRT scanlines and a rolling VHS tracking band.
/// Colors are unpremultiplied before processing so transparent pixels stay untouched and HDR
/// highlights (values above 1) survive the pass. A zero amount disables each individual stage.
/// </summary>
[D2DInputCount(1)]
[D2DRequiresScenePosition]
[D2DShaderProfile(D2D1ShaderProfile.PixelShader50)]
[D2DGeneratedPixelShaderDescriptor]
public readonly partial struct SceneStyleEffect(
    float levelsMinusOne,
    bool ditherEnabled,
    int gradeMode,
    float gradeAmount,
    float grainAmount,
    float grainSize,
    float grainSeed,
    float scanlineAlpha,
    float scanlinePhase,
    float scanlinePixelSize,
    float vhsAmount,
    float vhsBandCenter,
    float sceneHeight) : ID2D1PixelShader
{
    // Recursive 4x4 Bayer matrix: M2 = [[0,2],[3,1]], M4 = 4 * M2(lo) + M2(hi).
    private float Bayer2(int x, int y)
    {
        var xa = (float)(x & 1);
        var ya = (float)(y & 1);
        return 2f * xa + 3f * ya - 4f * xa * ya;
    }

    private float3 Grade(float3 color)
    {
        if (gradeMode == 1)
            return color * new float3(1.12f, 1f, 0.84f) + new float3(0.02f, 0.005f, 0f);
        if (gradeMode == 2)
            return color * new float3(0.86f, 1f, 1.14f) + new float3(0f, 0f, 0.02f);

        var luma = Hlsl.Dot(color, new float3(0.2126f, 0.7152f, 0.0722f));
        if (gradeMode == 3)
            return new float3(luma * 1.07f, luma * 0.94f, luma * 0.74f);
        return new float3(luma, luma, luma);
    }

    private float Hash(float2 p)
    {
        p = Hlsl.Frac(p * new float2(123.34f, 456.21f));
        p += Hlsl.Dot(p, p + 45.32f);
        return Hlsl.Frac(p.X * p.Y);
    }

    public float4 Execute()
    {
        var color = D2D.GetInput(0);
        var alpha = color.A;
        if (alpha <= 1e-5f)
            return color;

        var rgb = color.RGB / alpha;
        var scene = D2D.GetScenePosition().XY;

        if (gradeMode != 0 && gradeAmount > 0f)
            rgb = Hlsl.Lerp(rgb, Grade(rgb), Hlsl.Saturate(gradeAmount));

        if (levelsMinusOne >= 1f)
        {
            var dither = 0f;
            if (ditherEnabled)
            {
                var x = (int)Hlsl.Floor(scene.X);
                var y = (int)Hlsl.Floor(scene.Y);
                var bayer = 4f * Bayer2(x, y) + Bayer2(x >> 1, y >> 1);
                dither = ((bayer + 0.5f) / 16f - 0.5f) / levelsMinusOne;
            }

            // Round in the level grid without clamping the upper bound so HDR values keep their headroom.
            rgb = Hlsl.Max(Hlsl.Round((rgb + dither) * levelsMinusOne) / levelsMinusOne, 0f);
        }

        if (grainAmount > 0f)
        {
            var luma = Hlsl.Saturate(Hlsl.Dot(rgb, new float3(0.2126f, 0.7152f, 0.0722f)));
            var weight = Hlsl.Sqrt(Hlsl.Saturate(4f * luma * (1f - luma)));
            var cell = Hlsl.Floor(scene / grainSize);
            var noise = Hash(cell + new float2(grainSeed, grainSeed * 0.618f)) * 2f - 1f;
            rgb += noise * (grainAmount * 0.22f) * weight;
        }

        if (scanlineAlpha > 0f)
        {
            // Lines are authored in target pixels so they stay 1px at any DPI and become
            // block-sized when pixelation is enabled, matching the rest of the frame.
            var yPixels = scene.Y / scanlinePixelSize - scanlinePhase;
            var lineT = yPixels - Hlsl.Floor(yPixels / 3f) * 3f;
            var lineMask = 1f - Hlsl.Step(1f, lineT);
            rgb *= 1f - scanlineAlpha * lineMask;
        }

        if (vhsAmount > 0f && sceneHeight > 0f)
        {
            var t = Hlsl.Saturate(scene.Y / sceneHeight);
            var distance = Hlsl.Abs(t - vhsBandCenter);
            distance = Hlsl.Min(distance, 1f - distance);
            var band = 1f - Hlsl.SmoothStep(0.015f, 0.09f, distance);

            // Slight overall dimming with a brighter rolling band, like a tape tracking error.
            rgb *= 1f - 0.04f * vhsAmount + band * 0.1f * vhsAmount;
        }

        return new float4(Hlsl.Max(rgb, 0f) * alpha, alpha);
    }
}
