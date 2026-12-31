using ComputeSharp;
using ComputeSharp.D2D1;

namespace BetterLyrics.WinUI3.Shaders;

/// <summary>
/// Extracts the part of the scene above a luminance threshold so the renderer can blur it into a
/// bloom halo. Works on unpremultiplied color so HDR values above 1 keep their extra intensity,
/// and keeps the source alpha so the halo stays clipped to painted areas.
/// </summary>
[D2DInputCount(1)]
[D2DRequiresScenePosition]
[D2DShaderProfile(D2D1ShaderProfile.PixelShader50)]
[D2DGeneratedPixelShaderDescriptor]
public readonly partial struct BloomThresholdEffect(float threshold, float knee) : ID2D1PixelShader
{
    public float4 Execute()
    {
        var color = D2D.GetInput(0);
        var alpha = color.A;
        if (alpha <= 1e-5f)
        {
            return new float4(0f, 0f, 0f, 0f);
        }

        var rgb = color.RGB / alpha;
        var luma = Hlsl.Dot(rgb, new float3(0.2126f, 0.7152f, 0.0722f));
        var weight = Hlsl.Max((luma - threshold) / Hlsl.Max(knee, 1e-4f), 0f);
        var bright = rgb * weight;

        return new float4(bright * alpha, alpha);
    }
}
