using ComputeSharp;
using ComputeSharp.D2D1;

namespace BetterLyrics.WinUI3.Shaders;

/// <summary>
/// Quantizes every pixel to a limited number of levels per channel and adds an ordered
/// Bayer 4x4 dither so gradients turn into dot patterns instead of hard bands.
/// </summary>
[D2DInputCount(1)]
[D2DRequiresScenePosition]
[D2DShaderProfile(D2D1ShaderProfile.PixelShader50)]
[D2DGeneratedPixelShaderDescriptor]
public readonly partial struct PaletteQuantizationEffect(float levelsMinusOne) : ID2D1PixelShader
{
    // Recursive 4x4 Bayer matrix: M2 = [[0,2],[3,1]], M4 = 4 * M2(lo) + M2(hi).
    private float Bayer2(int x, int y)
    {
        var xa = (float)(x & 1);
        var ya = (float)(y & 1);
        return 2f * xa + 3f * ya - 4f * xa * ya;
    }

    public float4 Execute()
    {
        var color = D2D.GetInput(0);
        var alpha = color.A;
        if (alpha <= 1e-5f)
            return color;

        var scene = D2D.GetScenePosition().XY;
        var x = (int)Hlsl.Floor(scene.X);
        var y = (int)Hlsl.Floor(scene.Y);

        var bayer = 4f * Bayer2(x, y) + Bayer2(x >> 1, y >> 1);
        var dither = (bayer + 0.5f) / 16f - 0.5f;

        var rgb = Hlsl.Saturate(color.RGB / alpha);
        rgb = Hlsl.Saturate(rgb + dither / levelsMinusOne);
        rgb = Hlsl.Round(rgb * levelsMinusOne) / levelsMinusOne;

        return new float4(rgb * alpha, alpha);
    }
}
