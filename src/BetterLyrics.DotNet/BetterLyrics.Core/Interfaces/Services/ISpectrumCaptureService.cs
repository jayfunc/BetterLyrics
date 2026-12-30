using BetterLyrics.Core.Enums;

namespace BetterLyrics.Core.Interfaces.Services;

/// <summary>
/// Singleton service that owns spectrum audio capture. It keeps at most one capture channel per
/// <see cref="SpectrumAudioSource"/>, started on demand by reference-counted subscriptions.
/// </summary>
public interface ISpectrumCaptureService : IDisposable
{
    ISpectrumCaptureSubscription Subscribe(SpectrumAudioSource source);
    void UpdatePlaybackSourceId(string? playbackSourceId);
    void SetPlaybackActive(bool isActive);
}

public interface ISpectrumCaptureSubscription : IDisposable
{
    bool IsCapturing { get; }

    /// <summary>
    /// Maps the latest published spectrum frame into <paramref name="destinationBars"/> using the caller's
    /// bar count and sensitivity. Returns false when no new frame arrived since <paramref name="lastSequence"/>.
    /// </summary>
    bool TryReadLatest(
        ref long lastSequence,
        Span<float> destinationBars,
        int barCount,
        float sensitivity,
        out float bassEnergy,
        out DateTime frameTimeUtc);
}
