using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Helpers;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class EasingHelperTests
{
    [TestMethod]
    public void Ease_ClampsProgressToUnitRange()
    {
        Assert.AreEqual(0.0, EasingHelper.Ease<double>(-0.5, EaseMode.In, EasingHelper.Linear<double>), 1e-9);
        Assert.AreEqual(1.0, EasingHelper.Ease<double>(1.5, EaseMode.In, EasingHelper.Linear<double>), 1e-9);
        Assert.AreEqual(0.25, EasingHelper.Ease<double>(0.25, EaseMode.In, EasingHelper.Linear<double>), 1e-9);
    }

    [TestMethod]
    public void Ease_OutMirrorsIn()
    {
        var inValue = EasingHelper.Ease<double>(0.25, EaseMode.In, EasingHelper.EaseInQuad<double>);
        var outValue = EasingHelper.Ease<double>(0.75, EaseMode.Out, EasingHelper.EaseInQuad<double>);

        Assert.AreEqual(0.0625, inValue, 1e-9);
        Assert.AreEqual(1 - 0.0625, outValue, 1e-9);
    }

    [TestMethod]
    public void Ease_InOutSplitsAtMidpoint()
    {
        Assert.AreEqual(0.125, EasingHelper.Ease<double>(0.25, EaseMode.InOut, EasingHelper.EaseInQuad<double>), 1e-9);
        Assert.AreEqual(0.875, EasingHelper.Ease<double>(0.75, EaseMode.InOut, EasingHelper.EaseInQuad<double>), 1e-9);
    }

    [TestMethod]
    public void EasingCurves_HitExpectedEndpoints()
    {
        foreach (var curve in new Func<double, double>[]
                 {
                     EasingHelper.EaseInSine, EasingHelper.EaseInQuad, EasingHelper.EaseInCubic,
                     EasingHelper.EaseInQuart, EasingHelper.EaseInQuint, EasingHelper.EaseInExpo,
                     EasingHelper.EaseInCircle, EasingHelper.EaseInBack, EasingHelper.EaseInElastic,
                     EasingHelper.EaseInBounce, EasingHelper.SmoothStep, EasingHelper.Linear
                 })
        {
            Assert.AreEqual(0.0, curve(0.0), 1e-9);
            Assert.AreEqual(1.0, curve(1.0), 1e-9);
        }
    }

    [TestMethod]
    public void Interpolator_UsesEasingCurveBetweenStartAndEnd()
    {
        var linear = EasingHelper.GetInterpolatorByEasingType<double>(EasingType.Linear);
        var quad = EasingHelper.GetInterpolatorByEasingType<double>(EasingType.Quad);

        Assert.AreEqual(15.0, linear(10, 20, 0.5), 1e-9);
        // The default mode is EaseMode.Out, so 10 + 10 * (1 - 0.5^2).
        Assert.AreEqual(17.5, quad(10, 20, 0.5), 1e-9);
        Assert.AreEqual(10.0, quad(10, 20, 0), 1e-9);
        Assert.AreEqual(20.0, quad(10, 20, 1), 1e-9);
    }

    [TestMethod]
    public void NullEasingType_FallsBackToQuadWithDefaultOutMode()
    {
        var interpolator = EasingHelper.GetInterpolatorByEasingType<double>(null);

        Assert.AreEqual(0.75, interpolator(0, 1, 0.5), 1e-9);
    }

    [TestMethod]
    public void CubicBezier_IsSymmetricForSymmetricControlPoints()
    {
        Assert.AreEqual(0.5, EasingHelper.CubicBezier(0.5, 0.0, 0.1, 0.9, 1.0), 1e-9);
        Assert.AreEqual(0.0, EasingHelper.CubicBezier(0.0, 0.0, 0.1, 0.9, 1.0), 1e-9);
        Assert.AreEqual(1.0, EasingHelper.CubicBezier(1.0, 0.0, 0.1, 0.9, 1.0), 1e-9);
    }
}