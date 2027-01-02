using BetterLyrics.Core.Effects;

namespace BetterLyrics.Core.Tests.Effects;

[TestClass]
public sealed class AlbumArtSnowSimulatorTests
{
    private const float ViewportWidth = 800f;
    private const float ViewportHeight = 600f;
    private const float FrameSeconds = 1f / 60f;

    [TestMethod]
    public void Update_WithAmount_EmitsFallingSnow()
    {
        var simulator = new AlbumArtSnowSimulator(1234);

        Simulate(simulator, seconds: 3f, surface: null, maxSettledCount: 80);

        Assert.IsTrue(simulator.Particles.Count > 0);
        Assert.AreEqual(0, simulator.SettledCount);
    }

    [TestMethod]
    public void Update_WithZeroAmount_DoesNotEmitSnow()
    {
        var simulator = new AlbumArtSnowSimulator(1234);

        Simulate(simulator, seconds: 3f, surface: null, maxSettledCount: 80, intensity: 0f);

        Assert.AreEqual(0, simulator.Particles.Count);
    }

    [TestMethod]
    public void Update_WithCover_SettlesSnowOnFlatTop()
    {
        var simulator = new AlbumArtSnowSimulator(12345);
        var surface = new AlbumArtSnowSurface(250f, 240f, 300f, 30f);

        Simulate(simulator, seconds: 20f, surface, maxSettledCount: 100);

        Assert.IsTrue(simulator.SettledCount > 0);
        foreach (var particle in simulator.Particles.Where(p => p.IsSettled))
        {
            Assert.IsTrue(particle.X >= surface.FlatLeft, "Settled snow must be within the flat top.");
            Assert.IsTrue(particle.X <= surface.FlatRight, "Settled snow must be within the flat top.");
            Assert.IsTrue(particle.Y < surface.Top, "Settled snow must rest above the cover top.");
        }
    }

    [TestMethod]
    public void Update_AccumulatesNewSnowOnTopOfSettledSnow()
    {
        var simulator = new AlbumArtSnowSimulator(2468);
        var surface = new AlbumArtSnowSurface(385f, 240f, 30f, 0f);

        Simulate(simulator, seconds: 100f, surface, maxSettledCount: 35);

        var settled = simulator.Particles.Where(p => p.IsSettled).ToList();
        Assert.AreEqual(35, settled.Count);
        Assert.IsTrue(settled.All(p => p.X >= surface.FlatLeft && p.X <= surface.FlatRight));
        Assert.IsTrue(settled.Min(p => p.Y) < surface.Top - 3f,
            "Snowflakes should stack above earlier snowflakes instead of forming a single row.");
    }

    [TestMethod]
    public void Update_AllowsSettledSnowflakesToCompressIntoClumps()
    {
        var simulator = new AlbumArtSnowSimulator(1357);
        var surface = new AlbumArtSnowSurface(385f, 240f, 30f, 0f);

        Simulate(simulator, seconds: 45f, surface, maxSettledCount: 35);

        var settled = simulator.Particles.Where(p => p.IsSettled).ToList();
        Assert.IsTrue(settled.Count > 1);

        var minimumRatio = float.MaxValue;
        for (var i = 0; i < settled.Count; i++)
        {
            for (var j = i + 1; j < settled.Count; j++)
            {
                var dx = settled[i].X - settled[j].X;
                var dy = settled[i].Y - settled[j].Y;
                var ratio = MathF.Sqrt(dx * dx + dy * dy) / (settled[i].Radius + settled[j].Radius);
                minimumRatio = MathF.Min(minimumRatio, ratio);
            }
        }

        Assert.IsTrue(minimumRatio < 0.98f,
            "Some settled flakes should visibly overlap to form snow clumps.");
        Assert.IsTrue(minimumRatio >= AlbumArtSnowSimulator.SnowflakeContactOverlapFactor - 0.01f,
            "Settled flakes should overlap by at most about 10%.");
    }

    [TestMethod]
    public void Update_NeverExceedsSettledLimit()
    {
        var simulator = new AlbumArtSnowSimulator(4321);
        var surface = new AlbumArtSnowSurface(0f, 200f, 800f, 0f);

        for (var second = 0; second < 40; second++)
        {
            Simulate(simulator, seconds: 1f, surface, maxSettledCount: 5);
            Assert.IsTrue(simulator.SettledCount <= 5);
        }

        Assert.AreEqual(5, simulator.SettledCount);
    }

    [TestMethod]
    public void Update_WhenCoverMoves_ClearsSettledSnow()
    {
        var simulator = new AlbumArtSnowSimulator(5678);
        var surface = new AlbumArtSnowSurface(250f, 240f, 300f, 30f);
        Simulate(simulator, seconds: 20f, surface, maxSettledCount: 100);
        Assert.IsTrue(simulator.SettledCount > 0);

        var movedSurface = surface with { Left = 300f, Top = 260f };
        simulator.Update(FrameSeconds, ViewportWidth, ViewportHeight, intensity: 1f, speed: 1f, movedSurface, 100);

        Assert.AreEqual(0, simulator.SettledCount);
    }

    [TestMethod]
    public void Update_WithMultipleSurfaces_AccumulatesSnowOnEachSupportedElement()
    {
        var simulator = new AlbumArtSnowSimulator(112233);
        var cover = new AlbumArtSnowSurface(250f, 150f, 300f, 20f, AlbumArtSnowSurfaceKind.AlbumArt, 0.90f);
        var progress = new AlbumArtSnowSurface(100f, 330f, 260f, 0f, AlbumArtSnowSurfaceKind.ProgressBar, 0.10f);
        var surfaces = new[] { cover, progress };

        SimulateMulti(simulator, seconds: 40f, surfaces, maxSettledCount: 300);

        var settled = simulator.Particles.Where(p => p.IsSettled).ToList();
        Assert.IsTrue(settled.Any(p => p.SurfaceKind == AlbumArtSnowSurfaceKind.AlbumArt),
            "Snow should accumulate on the album cover.");
        Assert.IsTrue(settled.Any(p => p.SurfaceKind == AlbumArtSnowSurfaceKind.ProgressBar),
            "Snow should also accumulate on the progress bar.");
        Assert.IsTrue(settled.Where(p => p.SurfaceKind == AlbumArtSnowSurfaceKind.AlbumArt)
            .All(p => p.X >= cover.FlatLeft && p.X <= cover.FlatRight && p.Y < cover.Top));
        Assert.IsTrue(settled.Where(p => p.SurfaceKind == AlbumArtSnowSurfaceKind.ProgressBar)
            .All(p => p.X >= progress.FlatLeft && p.X <= progress.FlatRight && p.Y < progress.Top));
    }

    [TestMethod]
    public void Update_WhenOneSurfaceMoves_ReleasesOnlySnowOnThatSurface()
    {
        var simulator = new AlbumArtSnowSimulator(4455);
        var cover = new AlbumArtSnowSurface(250f, 150f, 300f, 20f, AlbumArtSnowSurfaceKind.AlbumArt, 0.85f);
        var progress = new AlbumArtSnowSurface(100f, 330f, 260f, 0f, AlbumArtSnowSurfaceKind.ProgressBar, 0.15f);
        SimulateMulti(simulator, seconds: 30f, new[] { cover, progress }, maxSettledCount: 250);

        var progressBefore = simulator.Particles
            .Where(p => p.IsSettled && p.SurfaceKind == AlbumArtSnowSurfaceKind.ProgressBar).ToList();
        var coverSettledBefore = simulator.Particles
            .Count(p => p.IsSettled && p.SurfaceKind == AlbumArtSnowSurfaceKind.AlbumArt);
        Assert.IsTrue(progressBefore.Count > 0);
        Assert.IsTrue(coverSettledBefore > 0);

        var movedProgress = progress with { Left = progress.Left + 24f };
        simulator.Update(FrameSeconds, ViewportWidth, ViewportHeight, intensity: 1f, speed: 1f,
            new[] { cover, movedProgress }, 250);

        Assert.IsFalse(simulator.Particles.Any(p =>
            p.IsSettled && p.SurfaceKind == AlbumArtSnowSurfaceKind.ProgressBar),
            "Snow on the moved progress bar should lose support instead of staying at the old position.");
        Assert.IsTrue(progressBefore.All(p => simulator.Particles.Contains(p) && !p.IsSettled && !p.CanSettle),
            "Released snow on the moved progress bar should keep falling.");
        Assert.IsTrue(simulator.SettledCount >= coverSettledBefore,
            "Snow on the unchanged album cover should stay in place.");
    }

    [TestMethod]
    public void Update_SettledSnowNeverExceedsTheEdgeSlope()
    {
        var simulator = new AlbumArtSnowSimulator(24680);
        var cover = new AlbumArtSnowSurface(250f, 120f, 300f, 20f, AlbumArtSnowSurfaceKind.AlbumArt, 0.90f);
        var progress = new AlbumArtSnowSurface(250f, 330f, 300f, 0f, AlbumArtSnowSurfaceKind.ProgressBar, 0.10f);
        var surfaces = new[] { cover, progress };
        SimulateMulti(simulator, seconds: 45f, surfaces, maxSettledCount: 500);

        var settled = simulator.Particles.Where(p => p.IsSettled).ToList();
        Assert.IsTrue(settled.Count > 20);
        foreach (var particle in settled)
        {
            var surface = particle.SurfaceKind == AlbumArtSnowSurfaceKind.ProgressBar ? progress : cover;
            var edgeDistance = MathF.Min(particle.X - surface.FlatLeft, surface.ActiveRight - particle.X);
            var bottomHeight = surface.Top - (particle.Y + particle.Radius);
            Assert.IsTrue(edgeDistance >= -0.01f);
            Assert.IsTrue(bottomHeight <= edgeDistance * AlbumArtSnowSimulator.SnowEdgeSlopeFactor + 0.06f,
                "Snow near an exposed edge must taper down along the slope instead of forming a vertical wall.");
        }
    }

    [TestMethod]
    public void Update_ProgressBarSnowOnlyExistsOnPlayedPortion_AndSeekBackReleasesIt()
    {
        var simulator = new AlbumArtSnowSimulator(13579);
        var progress = new AlbumArtSnowSurface(100f, 300f, 400f, 0f,
            AlbumArtSnowSurfaceKind.ProgressBar, 1f, RevealFraction: 0.6f);

        SimulateMulti(simulator, seconds: 30f, new[] { progress }, maxSettledCount: 200);
        var settled = simulator.Particles.Where(p => p.IsSettled).ToList();
        Assert.IsTrue(settled.Count > 5);
        Assert.IsTrue(settled.All(p =>
            p.SurfaceKind == AlbumArtSnowSurfaceKind.ProgressBar &&
            p.X >= progress.FlatLeft && p.X <= progress.ActiveRight + 0.01f),
            "Snow must stay within the played prefix of the progress bar.");

        var shrunk = progress with { RevealFraction = 0.2f };
        var beforeSeekBack = simulator.Particles.Where(p => p.IsSettled).ToList();
        simulator.Update(FrameSeconds, ViewportWidth, ViewportHeight, intensity: 1f, speed: 1f,
            new[] { shrunk }, 200);

        Assert.IsFalse(simulator.Particles.Any(p =>
            p.IsSettled && p.SurfaceKind == AlbumArtSnowSurfaceKind.ProgressBar && p.X > shrunk.ActiveRight + 0.01f),
            "Snow on the part of the progress bar that is no longer played must lose support.");
        Assert.IsTrue(beforeSeekBack.Where(p => p.X > shrunk.ActiveRight + 0.01f)
            .All(p => simulator.Particles.Contains(p) && !p.IsSettled && !p.CanSettle),
            "Retreated progress-bar snow should fall instead of vanishing.");

        var grown = progress with { RevealFraction = 0.8f };
        SimulateMulti(simulator, seconds: 20f, new[] { grown }, maxSettledCount: 200);
        Assert.IsTrue(simulator.Particles.Any(p =>
            p.IsSettled && p.SurfaceKind == AlbumArtSnowSurfaceKind.ProgressBar && p.X > shrunk.ActiveRight),
            "Newly played progress-bar area should start accumulating snow.");
        Assert.IsTrue(simulator.Particles.Where(p => p.IsSettled)
            .All(p => p.X <= grown.ActiveRight + 0.01f));
    }

    [TestMethod]
    public void ReleaseSettledParticles_OldSnowFallsAndNewSnowKeepsAccumulating()
    {
        var simulator = new AlbumArtSnowSimulator(9753);
        var surface = new AlbumArtSnowSurface(150f, 220f, 500f, 20f);
        Simulate(simulator, seconds: 25f, surface, maxSettledCount: 160);
        Assert.IsTrue(simulator.SettledCount > 5);

        var released = simulator.Particles.Where(p => p.IsSettled).ToList();
        var yBefore = released.ToDictionary(particle => particle, particle => particle.Y);
        simulator.ReleaseSettledParticles();

        Assert.AreEqual(0, simulator.SettledCount);
        Assert.IsTrue(released.All(particle => !particle.IsSettled));

        simulator.Update(FrameSeconds, ViewportWidth, ViewportHeight, intensity: 1f, speed: 1f, surface, 160);
        var stillVisible = released.Where(simulator.Particles.Contains).ToList();
        Assert.IsTrue(stillVisible.Count > 0);
        Assert.IsTrue(stillVisible.All(particle => particle.Y > yBefore[particle]),
            "Released snow clumps should start falling in front of the cover.");

        Simulate(simulator, seconds: 15f, surface, maxSettledCount: 160);
        Assert.IsTrue(simulator.SettledCount > 0);
        Assert.IsTrue(simulator.Particles.Any(particle => particle.IsSettled && !released.Contains(particle)),
            "New snow should keep accumulating on the new cover.");
        Assert.IsTrue(released.All(particle => !particle.IsSettled),
            "Released clumps should not settle again on the cover.");
    }

    [TestMethod]
    public void Reset_ClearsAllSnow()
    {
        var simulator = new AlbumArtSnowSimulator(6789);
        Simulate(simulator, seconds: 15f, surface: new AlbumArtSnowSurface(250f, 240f, 300f, 30f), maxSettledCount: 100);
        Assert.IsTrue(simulator.Particles.Count > 0);

        simulator.Reset();

        Assert.AreEqual(0, simulator.Particles.Count);
        Assert.AreEqual(0, simulator.SettledCount);
    }

    [TestMethod]
    public void Surface_WithFullCornerRadius_StillHasLandingArea()
    {
        var surface = new AlbumArtSnowSurface(50f, 100f, 200f, 100f);

        Assert.IsTrue(surface.IsValid);
        Assert.IsTrue(surface.FlatLeft < surface.FlatRight);
        Assert.IsTrue(surface.ContainsFlatTop(150f));
    }

    private static void Simulate(AlbumArtSnowSimulator simulator, float seconds, AlbumArtSnowSurface? surface,
        int maxSettledCount, float intensity = 1f, float speed = 1f)
    {
        var steps = (int)MathF.Ceiling(seconds / FrameSeconds);
        for (var i = 0; i < steps; i++)
        {
            simulator.Update(FrameSeconds, ViewportWidth, ViewportHeight, intensity, speed, surface, maxSettledCount);
        }
    }

    private static void SimulateMulti(AlbumArtSnowSimulator simulator, float seconds,
        IReadOnlyList<AlbumArtSnowSurface> surfaces, int maxSettledCount, float intensity = 1f, float speed = 1f)
    {
        var steps = (int)MathF.Ceiling(seconds / FrameSeconds);
        for (var i = 0; i < steps; i++)
        {
            simulator.Update(FrameSeconds, ViewportWidth, ViewportHeight, intensity, speed, surfaces, maxSettledCount);
        }
    }
}
