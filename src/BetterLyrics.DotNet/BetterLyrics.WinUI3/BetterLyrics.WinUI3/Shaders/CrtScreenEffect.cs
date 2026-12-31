using ComputeSharp;
using ComputeSharp.D2D1;

namespace BetterLyrics.WinUI3.Shaders;

/// <summary>
/// CRT post-process for the About page credits television: phosphor scanlines and triad mask,
/// animated analog snow, horizontal sync band, rounded tube mask with edge falloff, glass sheen
/// and flicker. Operates on the already upscaled framebuffer at device resolution.
/// </summary>
[D2DInputCount(1)]
[D2DInputSimple(0)]
[D2DRequiresScenePosition]
[D2DShaderProfile(D2D1ShaderProfile.PixelShader50)]
[D2DGeneratedPixelShaderDescriptor]
public readonly partial struct CrtScreenEffect(
    float2 origin,
    float2 size,
    float2 sourceSize,
    float snowTime,
    float flicker,
    float snowUnder,
    float snowOver,
    float scanline,
    float mask,
    float vignette,
    float cornerRadius,
    float brightness,
    float tearY,
    float tearStrength) : ID2D1PixelShader
{
    private static float Hash(float2 p)
    {
        return Hlsl.Frac(Hlsl.Sin(Hlsl.Dot(p, new float2(127.1f, 311.7f))) * 43758.5453f);
    }

    // The band center sweeps from fully off one edge to fully off the other, so the wrap
    // between cycles happens while the band is completely outside the tube.
    private static float LoopBand(float position, float phase, float width)
    {
        var center = -width + Hlsl.Frac(phase) * (1f + 2f * width);
        return Hlsl.Saturate(1f - Hlsl.Abs(position - center) / width);
    }

    public float4 Execute()
    {
        var local = D2D.GetScenePosition().XY - origin;
        var uv = local / size;
        if (uv.X < 0f || uv.X > 1f || uv.Y < 0f || uv.Y > 1f)
        {
            return new float4(0f, 0f, 0f, 0f);
        }

        var vp = uv * sourceSize;
        var content = D2D.GetInput(0);
        var rgb = new float3(content.X, content.Y, content.Z);
        var a = content.W;

        var bandDist = Hlsl.Abs(uv.Y - tearY);
        var band = Hlsl.Saturate(1f - bandDist / 0.04f);
        band = band * band;

        if (snowUnder > 0f || snowOver > 0f)
        {
            var frame = Hlsl.Floor(snowTime * 22f);
            var cell = Hlsl.Floor(vp / 2f);
            var n1 = Hash(cell + new float2(frame * 17.13f, frame * 31.7f));
            var rowCell = new float2(Hlsl.Floor(vp.X / 5f), Hlsl.Floor(vp.Y));
            var n2 = Hash(rowCell + new float2(frame * 5.31f, frame * 11.17f));
            var v = Hlsl.Saturate(0.55f * n1 + 0.30f * n2 + 0.18f * n1 * n1);
            v = Hlsl.Saturate(v + Hlsl.Step(0.93f, n1) * 0.35f);
            var snowRgb = new float3(v * 0.94f + 0.02f, v * 0.97f + 0.02f, v + 0.05f);

            // A sync band reads as a slightly darker rolling stripe in the snow.
            snowRgb = Hlsl.Saturate(snowRgb * (1f - band * tearStrength * 0.45f));

            rgb = rgb + snowRgb * (snowUnder * (1f - a));
            a = a + snowUnder * (1f - a);
            rgb = Hlsl.Lerp(rgb, snowRgb, Hlsl.Saturate(snowOver * 0.8f));
            if (snowOver > 0f)
            {
                a = Hlsl.Max(a, Hlsl.Saturate(snowOver * 1.2f));
            }
        }

        if (tearStrength > 0f)
        {
            var tearGlow = band * tearStrength;
            rgb = rgb * (1f + tearGlow * 0.22f) + new float3(0.85f, 0.88f, 0.92f) * (tearGlow * 0.05f);
        }

        var scan = 0.5f + 0.5f * Hlsl.Cos(vp.Y * 6.2831853f);
        rgb = rgb * (1f - scanline * scan);

        var sub = Hlsl.Frac(vp.X);
        var subS = Hlsl.Floor(sub * 3f);
        var m = new float3(0.84f, 0.84f, 0.84f);
        if (subS < 0.5f)
        {
            m = new float3(1.08f, 0.84f, 0.84f);
        }
        else if (subS < 1.5f)
        {
            m = new float3(0.84f, 1.08f, 0.84f);
        }
        else
        {
            m = new float3(0.84f, 0.84f, 1.08f);
        }

        rgb = rgb * Hlsl.Lerp(new float3(1f, 1f, 1f), m, mask);

        // Curved glass reflections: a broad sheen and a thin highlight loop across the tube diagonally.
        // Phases are offset so both bands sit where the static ones used to be when time stands still.
        var diag = (uv.X * 0.72f + uv.Y * 0.68f) / 1.4f;
        var sheen = LoopBand(diag, 0.20513f + snowTime * 0.09f, 0.05714f);
        rgb = rgb + new float3(0.86f, 0.93f, 1f) * (sheen * sheen * 0.078f);
        var sheen2 = LoopBand(diag, 0.58725f - snowTime * 0.13f, 0.03214f);
        rgb = rgb + new float3(0.86f, 0.93f, 1f) * (sheen2 * sheen2 * 0.04f);

        // Rounded tube aperture with soft edge and edge falloff.
        var p = vp - sourceSize * 0.5f;
        var q = Hlsl.Abs(p) - (sourceSize * 0.5f - cornerRadius);
        var positive = Hlsl.Max(q, new float2(0f, 0f));
        var sdf = Hlsl.Length(positive) + Hlsl.Min(Hlsl.Max(q.X, q.Y), 0f) - cornerRadius;
        var aperture = Hlsl.Saturate(1f - sdf / 1.25f);
        // sdf is negative inside the tube, so the falloff has to grow with depth inward.
        var edge = Hlsl.Saturate(-sdf / 16f);
        edge = edge * edge * (3f - 2f * edge);
        rgb = rgb * Hlsl.Lerp(0.62f, 1f, edge);

        var vc = (uv - 0.5f) * new float2(1.02f, 1.08f);
        var vd = Hlsl.Sqrt(Hlsl.Dot(vc, vc)) * 1.35f;
        var vig = Hlsl.Saturate(1f - vd * vd * vignette);
        rgb = rgb * vig;

        rgb = rgb * (flicker * brightness);
        rgb = Hlsl.Saturate(rgb) * aperture;
        return new float4(rgb, aperture);
    }
}
