namespace BetterLyrics.Core.Effects;

/// <summary>
/// A control / element that snow can settle on. The top edge of the element is treated as a flat
/// horizontal ledge. <see cref="Kind"/> identifies the supporting element across frames so the
/// snow on one element survives changes to another element.
/// </summary>
public enum AlbumArtSnowSurfaceKind
{
    AlbumArt = 0,
    ProgressBar = 1
}

/// <summary>
/// The top edge of an element that falling snow can settle on.
/// Coordinates are in DIPs, matching the canvas drawing session.
/// </summary>
public readonly record struct AlbumArtSnowSurface(
    float Left,
    float Top,
    float Width,
    float CornerRadius,
    AlbumArtSnowSurfaceKind Kind = AlbumArtSnowSurfaceKind.AlbumArt,
    float SnowShare = 1f,
    float RevealFraction = 1f)
{
    public float FlatLeft => Left + GetClampedCornerRadius();

    public float FlatRight => Left + Width - GetClampedCornerRadius();

    /// <summary>
    /// How much of the flat span is currently usable (0..1). The progress bar passes its
    /// playback progress here so snow only accumulates on the played part of the bar.
    /// </summary>
    public float ClampedRevealFraction =>
        float.IsFinite(RevealFraction) ? Math.Clamp(RevealFraction, 0f, 1f) : 0f;

    public float ActiveRight => FlatLeft + (FlatRight - FlatLeft) * ClampedRevealFraction;

    public bool IsValid =>
        float.IsFinite(Left) &&
        float.IsFinite(Top) &&
        float.IsFinite(Width) &&
        float.IsFinite(CornerRadius) &&
        float.IsFinite(SnowShare) &&
        float.IsFinite(RevealFraction) &&
        Width > 1f &&
        SnowShare > 0f;

    public bool ContainsFlatTop(float x) =>
        IsValid && ClampedRevealFraction > 0f && x >= FlatLeft && x <= ActiveRight;

    private float GetClampedCornerRadius()
    {
        if (!float.IsFinite(CornerRadius) || CornerRadius <= 0f)
        {
            return 0f;
        }

        // A fully rounded cover has no flat segment. Keep a tiny landing area at the apex
        // instead of letting snow settle on an empty range.
        return MathF.Min(CornerRadius, MathF.Max(0f, Width / 2f - 0.5f));
    }
}

public sealed class AlbumArtSnowParticle
{
    internal AlbumArtSnowParticle(float x, float y, float radius, float opacity, float verticalSpeed,
        float terminalFallSpeed, float gravity, float swayPhase, float swayFrequency, float swayAmplitude,
        AlbumArtSnowSurfaceKind? targetSurfaceKind, bool isLocal)
    {
        X = x;
        Y = y;
        Radius = radius;
        Opacity = opacity;
        VerticalSpeed = verticalSpeed;
        TerminalFallSpeed = terminalFallSpeed;
        Gravity = gravity;
        SwayPhase = swayPhase;
        SwayFrequency = swayFrequency;
        SwayAmplitude = swayAmplitude;
        TargetSurfaceKind = targetSurfaceKind;
        IsLocal = isLocal;
    }

    public float X { get; internal set; }
    public float Y { get; internal set; }
    public float Radius { get; }
    public float Opacity { get; }
    public bool IsSettled { get; internal set; }

    /// <summary>
    /// False once a settled flake loses its support. Such flakes keep falling in front of
    /// the cover but no longer collide with the top until they leave the viewport.
    /// </summary>
    public bool CanSettle { get; internal set; } = true;

    /// <summary>
    /// The kind of surface this falling flake is aiming for. Local flakes (those aimed at
    /// the progress bar) are spawned just above that element and only collide with their
    /// target, so snow can accumulate on the progress bar underneath the album cover as well.
    /// </summary>
    public AlbumArtSnowSurfaceKind? TargetSurfaceKind { get; internal set; }

    /// <summary>
    /// The kind of surface this flake actually settled on; null while it is still falling.
    /// </summary>
    public AlbumArtSnowSurfaceKind? SurfaceKind { get; internal set; }

    internal bool IsLocal { get; set; }
    internal float VerticalSpeed { get; set; }
    internal float TerminalFallSpeed { get; }
    internal float Gravity { get; }
    internal float SwayPhase { get; }
    internal float SwayFrequency { get; }
    internal float SwayAmplitude { get; }
}

/// <summary>
/// A small physical snow simulation used by the lyric snowflake layer. Snowflakes drift
/// with gravity, wind and sway; those reaching the top edge of a supported element (the
/// album cover or the progress bar) settle there and later flakes stack on top of them.
/// The settled count is capped by the caller.
/// </summary>
public sealed class AlbumArtSnowSimulator
{
    public const int MaxFallingParticles = 380;
    public const float SnowflakeContactOverlapFactor = 0.9f;
    /// <summary>
    /// Maximum rise / run of a snow pile near an exposed edge. Snow cannot form a vertical
    /// wall at the left / right end of a control; it tapers down over this slope instead.
    /// </summary>
    public const float SnowEdgeSlopeFactor = 0.6f;

    private const float EmissionRatePerSecond = 32f;
    private const float MaxFrameDeltaSeconds = 0.05f;
    private const int MaxSupportedSettledParticles = 2400;
    private const float MinSnowflakeRadius = 0.55f;
    private const float MaxSnowflakeRadiusVariation = 1.55f;
    private const float MinSnowflakeOpacity = 0.22f;
    private const float MaxSnowflakeOpacityVariation = 0.36f;
    private const float LocalSpawnMinHeight = 18f;
    private const float LocalSpawnHeightVariation = 85f;
    private const float RollStepFactor = 0.55f;
    private const int MaxRollSteps = 6;

    private readonly Random _random;
    private readonly List<AlbumArtSnowParticle> _particles = [];
    private readonly Dictionary<AlbumArtSnowSurfaceKind, AlbumArtSnowSurface> _surfaces = new();
    private readonly Dictionary<AlbumArtSnowSurfaceKind, AlbumArtSnowSurface> _incomingSurfaces = new();
    private readonly AlbumArtSnowSurface[] _singleSurfaceBuffer = new AlbumArtSnowSurface[1];
    private float _spawnAccumulator;
    private float _simulationTime;

    public AlbumArtSnowSimulator(int? randomSeed = null)
    {
        _random = randomSeed.HasValue ? new Random(randomSeed.Value) : new Random();
    }

    public IReadOnlyList<AlbumArtSnowParticle> Particles => _particles;

    public int SettledCount
    {
        get
        {
            var count = 0;
            foreach (var particle in _particles)
            {
                if (particle.IsSettled)
                {
                    count++;
                }
            }

            return count;
        }
    }

    public void Reset()
    {
        _particles.Clear();
        _surfaces.Clear();
        _incomingSurfaces.Clear();
        _spawnAccumulator = 0f;
        _simulationTime = 0f;
    }

    /// <summary>
    /// Releases settled snow when the album cover changes. The flakes keep their positions
    /// and become ordinary falling flakes that pass in front of the new cover.
    /// </summary>
    public void ReleaseSettledParticles()
    {
        foreach (var particle in _particles)
        {
            if (particle.IsSettled)
            {
                ReleaseParticle(particle);
            }
        }
    }

    /// <param name="intensity">Normalized snow amount, 0..1.</param>
    /// <param name="speed">Snowflake layer speed, normally 1..10.</param>
    /// <param name="maxSettledCount">Maximum number of snowflakes allowed to stay on all supported elements.</param>
    public void Update(float deltaSeconds, float viewportWidth, float viewportHeight, float intensity, float speed,
        AlbumArtSnowSurface? surface, int maxSettledCount)
    {
        if (surface.HasValue)
        {
            _singleSurfaceBuffer[0] = surface.Value;
            Update(deltaSeconds, viewportWidth, viewportHeight, intensity, speed, _singleSurfaceBuffer, maxSettledCount);
        }
        else
        {
            Update(deltaSeconds, viewportWidth, viewportHeight, intensity, speed,
                (IReadOnlyList<AlbumArtSnowSurface>?)null, maxSettledCount);
        }
    }

    /// <summary>
    /// Advance the simulation using all currently visible supporting surfaces. Surfaces are
    /// identified by <see cref="AlbumArtSnowSurface.Kind"/>; when a surface disappears or
    /// moves, the snow resting on that surface loses support and falls instead of popping out.
    /// </summary>
    public void Update(float deltaSeconds, float viewportWidth, float viewportHeight, float intensity, float speed,
        IReadOnlyList<AlbumArtSnowSurface>? surfaces, int maxSettledCount)
    {
        if (!IsFinitePositive(deltaSeconds) ||
            !IsFinitePositive(viewportWidth) ||
            !IsFinitePositive(viewportHeight))
        {
            return;
        }

        maxSettledCount = Math.Clamp(maxSettledCount, 0, MaxSupportedSettledParticles);

        UpdateSurfaceTopology(surfaces);
        TrimSettledParticles(maxSettledCount);

        var dt = MathF.Min(deltaSeconds, MaxFrameDeltaSeconds);
        _simulationTime += dt;

        var normalizedIntensity = Math.Clamp(intensity, 0f, 1f);
        var speedMultiplier = 0.8f + Math.Clamp(speed, 0.1f, 10f) * 0.2f;
        var wind = (MathF.Sin(_simulationTime * 0.37f) * 0.6f +
                    MathF.Sin(_simulationTime * 0.13f + 1.7f) * 0.4f) * 14f;

        if (normalizedIntensity > 0f)
        {
            _spawnAccumulator += EmissionRatePerSecond * normalizedIntensity * dt;
            while (_spawnAccumulator >= 1f)
            {
                _spawnAccumulator -= 1f;
                if (CountFallingParticles() < MaxFallingParticles)
                {
                    SpawnParticle(viewportWidth, viewportHeight);
                }
            }
        }
        else
        {
            _spawnAccumulator = 0f;
        }

        var settledCount = SettledCount;
        var horizontalMargin = viewportWidth * 0.1f;

        for (var i = _particles.Count - 1; i >= 0; i--)
        {
            var particle = _particles[i];
            if (particle.IsSettled)
            {
                continue;
            }

            var sway = MathF.Sin(_simulationTime * particle.SwayFrequency + particle.SwayPhase) *
                       particle.SwayAmplitude;
            var windScale = particle.IsLocal ? 0.28f : 1f;
            var swayScale = particle.IsLocal ? 0.45f : 1f;

            var previousY = particle.Y;
            particle.X += (wind * windScale + sway * swayScale) * speedMultiplier * dt;

            var terminalSpeed = particle.TerminalFallSpeed * speedMultiplier;
            particle.VerticalSpeed = MathF.Min(terminalSpeed,
                particle.VerticalSpeed + particle.Gravity * speedMultiplier * dt);
            var nextY = particle.Y + particle.VerticalSpeed * dt;

            if (particle.CanSettle &&
                particle.TargetSurfaceKind is { } targetKind &&
                _surfaces.TryGetValue(targetKind, out var surface) &&
                TryGetRestingY(particle.X, particle.Radius, surface, targetKind, out var restingY) &&
                previousY <= restingY &&
                nextY >= restingY)
            {
                if (!IsWithinEdgeSlope(particle.X, particle.Radius, surface, restingY))
                {
                    // The pile at this position is too high for the exposed edge slope. Slide
                    // the flake towards the nearest end instead of letting it stick outwards
                    // and build a vertical wall; if it slides past the end it falls away.
                    var leftDistance = particle.X - surface.FlatLeft;
                    var rightDistance = surface.ActiveRight - particle.X;
                    var slideStep = MathF.Max(0.6f, particle.Radius * 1.2f);
                    particle.X += leftDistance <= rightDistance ? -slideStep : slideStep;
                    if (!surface.ContainsFlatTop(particle.X))
                    {
                        _particles.RemoveAt(i);
                    }
                    else
                    {
                        particle.Y = nextY;
                    }

                    continue;
                }

                if (settledCount < maxSettledCount)
                {
                    RollToStablePosition(particle, surface, targetKind, ref restingY);
                    particle.Y = restingY;
                    particle.VerticalSpeed = 0f;
                    particle.IsSettled = true;
                    particle.SurfaceKind = targetKind;
                    particle.TargetSurfaceKind = null;
                    settledCount++;
                }
                else
                {
                    // The accumulation is full. Let newly arriving flakes melt on contact
                    // instead of growing the pile past the configured limit.
                    _particles.RemoveAt(i);
                }

                continue;
            }

            particle.Y = nextY;

            if (particle.Y - particle.Radius > viewportHeight ||
                particle.X + particle.Radius < -horizontalMargin ||
                particle.X - particle.Radius > viewportWidth + horizontalMargin)
            {
                _particles.RemoveAt(i);
            }
        }
    }

    private static bool IsFinitePositive(float value) => float.IsFinite(value) && value > 0f;

    private void UpdateSurfaceTopology(IReadOnlyList<AlbumArtSnowSurface>? surfaces)
    {
        _incomingSurfaces.Clear();
        if (surfaces != null)
        {
            foreach (var surface in surfaces)
            {
                if (surface.IsValid && surface.ClampedRevealFraction > 0f)
                {
                    _incomingSurfaces.TryAdd(surface.Kind, surface);
                }
            }
        }

        foreach (var existing in _surfaces)
        {
            if (!_incomingSurfaces.TryGetValue(existing.Key, out var updated) ||
                !IsSameGeometry(existing.Value, updated))
            {
                ReleaseSettledOnSurface(existing.Key);
            }
        }

        // A particle could only be settled on a surface that was active before this update;
        // release anything whose surface vanished even if the topology loop missed it.
        _surfaces.Clear();
        foreach (var entry in _incomingSurfaces)
        {
            _surfaces.Add(entry.Key, entry.Value);
        }

        ReleaseUnsupportedSnow();
    }

    /// <summary>
    /// Releases snow that is no longer supported: the progress bar may have shrunk after a
    /// seek, or a flake may now sit above the permitted edge slope.
    /// </summary>
    private void ReleaseUnsupportedSnow()
    {
        foreach (var particle in _particles)
        {
            if (!particle.IsSettled)
            {
                continue;
            }

            if (!particle.SurfaceKind.HasValue ||
                !_surfaces.TryGetValue(particle.SurfaceKind.Value, out var surface) ||
                !surface.ContainsFlatTop(particle.X))
            {
                ReleaseParticle(particle);
                continue;
            }

            var edgeDistance = MathF.Min(particle.X - surface.FlatLeft, surface.ActiveRight - particle.X);
            var bottomHeight = surface.Top - (particle.Y + particle.Radius);
            if (edgeDistance < 0f || bottomHeight > edgeDistance * SnowEdgeSlopeFactor + 0.05f)
            {
                ReleaseParticle(particle);
            }
        }
    }

    private void ReleaseSettledOnSurface(AlbumArtSnowSurfaceKind kind)
    {
        foreach (var particle in _particles)
        {
            if (particle.IsSettled && particle.SurfaceKind == kind)
            {
                ReleaseParticle(particle);
            }
        }
    }

    private static void ReleaseParticle(AlbumArtSnowParticle particle)
    {
        particle.IsSettled = false;
        particle.CanSettle = false;
        particle.SurfaceKind = null;
        particle.TargetSurfaceKind = null;
        particle.IsLocal = false;
        particle.VerticalSpeed = 0f;
    }

    private AlbumArtSnowSurfaceKind? ChooseFreeSurfaceKind()
    {
        if (_surfaces.ContainsKey(AlbumArtSnowSurfaceKind.AlbumArt))
        {
            return AlbumArtSnowSurfaceKind.AlbumArt;
        }

        AlbumArtSnowSurfaceKind? best = null;
        var bestShare = float.MinValue;
        foreach (var surface in _surfaces.Values)
        {
            if (surface.SnowShare > bestShare)
            {
                bestShare = surface.SnowShare;
                best = surface.Kind;
            }
        }

        return best;
    }

    private void SpawnParticle(float viewportWidth, float viewportHeight)
    {
        var sizeBias = NextUnitFloat();
        var radius = MinSnowflakeRadius + sizeBias * sizeBias * MaxSnowflakeRadiusVariation;
        var terminalFallSpeed = 34f + NextUnitFloat() * 52f;

        AlbumArtSnowSurfaceKind? targetKind = null;
        var isLocal = false;
        var x = 0f;
        var y = 0f;

        if (_surfaces.Count > 0)
        {
            var totalShare = 0f;
            foreach (var surface in _surfaces.Values)
            {
                totalShare += surface.SnowShare;
            }

            if (totalShare > 0f)
            {
                var pick = NextUnitFloat() * totalShare;
                var chosen = default(AlbumArtSnowSurface);
                var found = false;
                foreach (var surface in _surfaces.Values)
                {
                    pick -= surface.SnowShare;
                    if (pick <= 0f)
                    {
                        chosen = surface;
                        found = true;
                        break;
                    }
                }

                if (!found)
                {
                    chosen = _surfaces.Values.Last();
                }

                targetKind = chosen.Kind;
                isLocal = chosen.Kind != ChooseFreeSurfaceKind();

                if (isLocal)
                {
                    // Local flakes are emitted just above the target surface, so even the
                    // narrow played segment of the progress bar receives a steady dusting.
                    var flatWidth = chosen.ActiveRight - chosen.FlatLeft;
                    var inset = MathF.Min(radius * 1.5f + 3f, flatWidth * 0.25f);
                    var span = MathF.Max(0f, flatWidth - inset * 2f);
                    x = chosen.FlatLeft + inset + NextUnitFloat() * span;
                    y = chosen.Top - radius -
                        (LocalSpawnMinHeight + NextUnitFloat() * LocalSpawnHeightVariation);
                    y = MathF.Min(y, chosen.Top - radius - 4f);
                }
            }
        }

        if (targetKind == null || !isLocal)
        {
            // Free snow covers the whole viewport, keeping the familiar snowfall everywhere;
            // only flakes drifting over the primary surface settle on it.
            var horizontalMargin = viewportWidth * 0.08f;
            x = -horizontalMargin + NextUnitFloat() * (viewportWidth + horizontalMargin * 2f);
            y = -radius - NextUnitFloat() * viewportHeight * 0.05f;
        }

        _particles.Add(new AlbumArtSnowParticle(
            x,
            y,
            radius,
            MinSnowflakeOpacity + sizeBias * MaxSnowflakeOpacityVariation,
            terminalFallSpeed * (0.3f + NextUnitFloat() * 0.35f),
            terminalFallSpeed,
            55f + NextUnitFloat() * 50f,
            NextUnitFloat() * MathF.Tau,
            0.35f + NextUnitFloat() * 0.6f,
            4f + NextUnitFloat() * 12f,
            targetKind,
            isLocal));
    }

    private float NextUnitFloat() => _random.NextSingle();

    private int CountFallingParticles()
    {
        var count = 0;
        foreach (var particle in _particles)
        {
            if (!particle.IsSettled && particle.CanSettle)
            {
                count++;
            }
        }

        return count;
    }

    private bool TryGetRestingY(float x, float radius, AlbumArtSnowSurface surface,
        AlbumArtSnowSurfaceKind kind, out float restingY)
    {
        restingY = surface.Top - radius;
        if (!surface.ContainsFlatTop(x))
        {
            return false;
        }

        // Flakes may compress into each other by roughly 10%, forming connected clumps
        // instead of separate circles that merely touch. Taking the highest supporting
        // surface lets later flakes build a natural mound.
        foreach (var settled in _particles)
        {
            if (!settled.IsSettled || settled.SurfaceKind != kind)
            {
                continue;
            }

            var dx = x - settled.X;
            var contactDistance = (radius + settled.Radius) * SnowflakeContactOverlapFactor;
            if (MathF.Abs(dx) >= contactDistance)
            {
                continue;
            }

            var candidateY = settled.Y - MathF.Sqrt(contactDistance * contactDistance - dx * dx);
            if (candidateY < restingY)
            {
                restingY = candidateY;
            }
        }

        return true;
    }

    /// <summary>
    /// Snow banks down towards exposed ends instead of forming a vertical wall. The distance
    /// to the nearest active edge limits how high the bottom of a flake may rest.
    /// </summary>
    private static bool IsWithinEdgeSlope(float x, float radius, AlbumArtSnowSurface surface, float restingY)
    {
        var edgeDistance = MathF.Min(x - surface.FlatLeft, surface.ActiveRight - x);
        if (edgeDistance < 0f)
        {
            return false;
        }

        var bottomHeight = surface.Top - (restingY + radius);
        return bottomHeight <= edgeDistance * SnowEdgeSlopeFactor + 0.001f;
    }

    /// <summary>
    /// Let a freshly landed flake slide a little towards a lower spot on the pile. Ballistic
    /// settling alone produces tall, thin columns; rolling fills the gaps between existing
    /// flakes first, which gives wider, softer snow clumps.
    /// </summary>
    private void RollToStablePosition(AlbumArtSnowParticle particle, AlbumArtSnowSurface surface,
        AlbumArtSnowSurfaceKind kind, ref float restingY)
    {
        var step = MathF.Max(0.5f, particle.Radius * RollStepFactor);
        for (var i = 0; i < MaxRollSteps; i++)
        {
            var currentX = particle.X;
            var bestX = currentX;
            var bestY = restingY;

            if (TryGetRestingY(currentX - step, particle.Radius, surface, kind, out var leftY) &&
                IsWithinEdgeSlope(currentX - step, particle.Radius, surface, leftY) &&
                leftY > bestY + 0.02f)
            {
                bestX = currentX - step;
                bestY = leftY;
            }

            if (TryGetRestingY(currentX + step, particle.Radius, surface, kind, out var rightY) &&
                IsWithinEdgeSlope(currentX + step, particle.Radius, surface, rightY) &&
                rightY > bestY + 0.02f)
            {
                bestX = currentX + step;
                bestY = rightY;
            }

            if (bestX == currentX)
            {
                break;
            }

            particle.X = bestX;
            restingY = bestY;
        }
    }

    private void TrimSettledParticles(int maxSettledCount)
    {
        var excess = SettledCount - maxSettledCount;
        if (excess <= 0)
        {
            return;
        }

        // Remove the newest flakes first so the remaining pile keeps its supporting base.
        for (var i = _particles.Count - 1; i >= 0 && excess > 0; i--)
        {
            if (!_particles[i].IsSettled)
            {
                continue;
            }

            _particles.RemoveAt(i);
            excess--;
        }
    }

    private static bool IsSameGeometry(AlbumArtSnowSurface left, AlbumArtSnowSurface right)
    {
        const float tolerance = 0.01f;
        return MathF.Abs(left.Left - right.Left) < tolerance &&
               MathF.Abs(left.Top - right.Top) < tolerance &&
               MathF.Abs(left.FlatLeft - right.FlatLeft) < tolerance &&
               MathF.Abs(left.FlatRight - right.FlatRight) < tolerance;
    }
}
