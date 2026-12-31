using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using System;
using System.Collections.Generic;

namespace BetterLyrics.WinUI3.Providers;

/// <summary>
/// Per-window spectrum view. Subscribes to the shared <see cref="ISpectrumCaptureService"/> while the
/// window needs audio (spectrum overlay or any bass-breathing effect) and turns the shared canonical
/// spectrum into this window's own bar layout, delay and smoothing.
/// </summary>
public sealed partial class SpectrumAnalyzerProvider : ISpectrumAnalyzerProvider
{
    private readonly ISpectrumCaptureService _captureService;
    private readonly object _lock = new();
    private readonly Queue<(float Bass, float[] Spectrum, DateTime Time)> _delayQueue = new();

    private ISpectrumCaptureSubscription? _subscription;
    private float[]? _currentSpectrum;
    private float[] _mappedBars = [];
    private long _lastSequence;
    private bool _active;
    private bool _disposed;
    private bool _lastPlaybackActive;
    private SpectrumAudioSource _audioSource = SpectrumAudioSource.CurrentPlaybackSource;
    private string? _playbackSourceId;

    public SpectrumAnalyzerProvider(ISpectrumCaptureService captureService)
    {
        _captureService = captureService;
    }

    public float[]? SmoothSpectrum { get; private set; }
    public float CurrentBassEnergy { get; private set; }

    public int BarCount
    {
        get => field;
        set
        {
            if (field == value || value < 2)
            {
                return;
            }

            lock (_lock)
            {
                field = value;

                if (_active)
                {
                    _currentSpectrum = new float[field];
                    SmoothSpectrum = new float[field];
                    _delayQueue.Clear();
                    _lastSequence = -1;
                }
            }
        }
    } = 64;

    public int Sensitivity { get; set; } = 100;
    public int DelayMs { get; set; } = 0;
    public float SmoothingFactor { get; set; } = 0.92f;
    public bool IsCapturing => _subscription?.IsCapturing ?? false;

    public SpectrumAudioSource AudioSource
    {
        get => _audioSource;
        set
        {
            lock (_lock)
            {
                if (_audioSource == value)
                {
                    return;
                }

                _audioSource = value;
                if (_active)
                {
                    ActivateCore();
                }
            }
        }
    }

    public string? PlaybackSourceId
    {
        get => _playbackSourceId;
        set
        {
            var normalized = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            if (string.Equals(_playbackSourceId, normalized, StringComparison.Ordinal))
            {
                return;
            }

            _playbackSourceId = normalized;
            _captureService.UpdatePlaybackSourceId(normalized);
        }
    }

    public void UpdateActivity(bool isNeeded, bool isPlaying)
    {
        if (_lastPlaybackActive != isPlaying)
        {
            _lastPlaybackActive = isPlaying;
            _captureService.SetPlaybackActive(isPlaying);
        }

        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            if (isNeeded && !_active)
            {
                _active = true;
                ActivateCore();
            }
            else if (!isNeeded && _active)
            {
                _active = false;
                var subscription = _subscription;
                _subscription = null;
                subscription?.Dispose();
            }
        }
    }

    private void ActivateCore()
    {
        _currentSpectrum = new float[BarCount];
        SmoothSpectrum = new float[BarCount];
        _delayQueue.Clear();
        CurrentBassEnergy = 0;
        _lastSequence = -1;

        _subscription?.Dispose();
        _subscription = _captureService.Subscribe(_audioSource);
    }

    public void UpdateSmoothSpectrum()
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            if (SmoothSpectrum == null || _currentSpectrum == null)
            {
                return;
            }

            var subscription = _subscription;
            if (subscription != null)
            {
                var barCount = BarCount;
                if (_mappedBars.Length != barCount)
                {
                    _mappedBars = new float[barCount];
                }

                if (subscription.TryReadLatest(ref _lastSequence, _mappedBars, barCount, Sensitivity,
                        out var frameBass, out var frameTime))
                {
                    if (DelayMs > 0)
                    {
                        var frameSpectrum = new float[barCount];
                        Array.Copy(_mappedBars, frameSpectrum, barCount);
                        _delayQueue.Enqueue((frameBass, frameSpectrum, frameTime));
                    }
                    else
                    {
                        CurrentBassEnergy = frameBass;
                        Array.Copy(_mappedBars, _currentSpectrum, barCount);
                    }
                }
            }

            if (DelayMs > 0)
            {
                var threshold = DateTime.UtcNow.AddMilliseconds(-DelayMs);
                while (_delayQueue.TryPeek(out var item) && item.Time <= threshold)
                {
                    _delayQueue.Dequeue();
                    CurrentBassEnergy = item.Bass;
                    for (var i = 0; i < BarCount; i++)
                    {
                        _currentSpectrum[i] = item.Spectrum[i];
                    }
                }
            }
            else
            {
                _delayQueue.Clear();
            }

            for (var i = 0; i < BarCount; i++)
            {
                // 简单的低通滤波
                var target = _currentSpectrum[i];
                var current = SmoothSpectrum[i];

                // 下落减速（上升快，下落慢）
                if (target > current)
                {
                    SmoothSpectrum[i] = current * SmoothingFactor + target * (1 - SmoothingFactor);
                }
                else
                {
                    SmoothSpectrum[i] = current * 0.98f; // 下落慢一点
                }
            }
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            _active = false;
            var subscription = _subscription;
            _subscription = null;
            subscription?.Dispose();
        }
    }
}
