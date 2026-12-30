using BetterLyrics.Core.Enums;

namespace BetterLyrics.Core.Interfaces.Providers;

public interface ISpectrumAnalyzerProvider : IDisposable
{
    float[]? SmoothSpectrum { get; }
    float CurrentBassEnergy { get; }
    SpectrumAudioSource AudioSource { get; set; }
    string? PlaybackSourceId { get; set; }
    int BarCount { get; set; }
    int Sensitivity { get; set; }
    int DelayMs { get; set; }
    float SmoothingFactor { get; set; }
    bool IsCapturing { get; }
    void UpdateActivity(bool isNeeded, bool isPlaying);
    void UpdateSmoothSpectrum();
}
