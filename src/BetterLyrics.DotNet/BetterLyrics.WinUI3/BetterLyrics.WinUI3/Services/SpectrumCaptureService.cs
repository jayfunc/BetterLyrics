using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.WinUI3.Helpers;
using Microsoft.Extensions.Logging;
using NAudio.CoreAudioApi;
using NAudio.Dsp;
using NAudio.Wave;
using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace BetterLyrics.WinUI3.Services;

/// <summary>
/// Singleton service that owns spectrum audio capture. It keeps at most one capture channel per
/// <see cref="SpectrumAudioSource"/>; channels start on demand via reference-counted subscriptions
/// and all WASAPI work happens on pooled threads, never on the audio notification callback thread
/// or the UI thread.
/// </summary>
public sealed partial class SpectrumCaptureService : ISpectrumCaptureService
{
    private const int DeviceSettleDelayMs = 400;
    private const int WatchdogIntervalMs = 1000;

    private readonly ILogger<SpectrumCaptureService> _logger;
    private readonly CaptureChannel _systemChannel;
    private readonly CaptureChannel _playbackSourceChannel;
    private readonly MMDeviceEnumerator? _deviceEnumerator;
    private readonly MMDeviceNotificationClient? _notificationClient;
    private readonly System.Threading.Timer? _watchdogTimer;

    private readonly object _playbackSourceLock = new();
    private string? _playbackSourceId;
    private volatile bool _playbackActive;
    private volatile bool _disposed;

    public SpectrumCaptureService(ILogger<SpectrumCaptureService> logger)
    {
        _logger = logger;
        _systemChannel = new CaptureChannel(this, SpectrumAudioSource.SystemAudio, logger);
        _playbackSourceChannel = new CaptureChannel(this, SpectrumAudioSource.CurrentPlaybackSource, logger);

        try
        {
            _deviceEnumerator = new MMDeviceEnumerator();
            // useSynchronizationContext: false -> callbacks arrive on the Windows audio worker thread.
            // Handlers below only enqueue work; they must never call back into the audio stack.
            _notificationClient = _deviceEnumerator.CreateNotificationClient(false);
            _notificationClient.DefaultDeviceChanged += OnDefaultDeviceChanged;
            _notificationClient.DeviceStateChanged += OnDeviceStateChanged;
            _notificationClient.DeviceRemoved += OnDeviceRemoved;
            _notificationClient.DeviceAdded += OnDeviceAdded;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to initialize MMDeviceEnumerator, audio device hot-plugging will not be tracked.");
        }

        _watchdogTimer = new System.Threading.Timer(_ => RunWatchdog(), null, WatchdogIntervalMs, WatchdogIntervalMs);
    }

    internal string? PlaybackSourceId
    {
        get
        {
            lock (_playbackSourceLock)
            {
                return _playbackSourceId;
            }
        }
    }

    internal bool PlaybackActive => _playbackActive;

    public ISpectrumCaptureSubscription Subscribe(SpectrumAudioSource source)
    {
        var channel = source == SpectrumAudioSource.SystemAudio ? _systemChannel : _playbackSourceChannel;
        channel.AddSubscriber();
        return new Subscription(channel);
    }

    public void UpdatePlaybackSourceId(string? playbackSourceId)
    {
        var normalized = string.IsNullOrWhiteSpace(playbackSourceId) ? null : playbackSourceId.Trim();
        bool changed;
        lock (_playbackSourceLock)
        {
            changed = !string.Equals(_playbackSourceId, normalized, StringComparison.Ordinal);
            if (changed)
            {
                _playbackSourceId = normalized;
            }
        }

        if (changed && _playbackSourceChannel.HasSubscribers)
        {
            _playbackSourceChannel.RequestReconcile("playback-source-changed", 0);
        }
    }

    public void SetPlaybackActive(bool isActive) => _playbackActive = isActive;

    private void OnDefaultDeviceChanged(object? sender, DefaultDeviceChangedEventArgs e)
    {
        if (e.Flow != DataFlow.Render)
        {
            return;
        }

        QueueDeviceRestart(null);
    }

    private void OnDeviceStateChanged(object? sender, DeviceStateChangedEventArgs e)
    {
        if (e.NewState == DeviceState.Active)
        {
            return;
        }

        QueueDeviceRestart(e.DeviceId);
    }

    private void OnDeviceRemoved(object? sender, DeviceNotificationEventArgs e) => QueueDeviceRestart(e.DeviceId);

    private void OnDeviceAdded(object? sender, DeviceNotificationEventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        ThreadPool.QueueUserWorkItem(_ =>
        {
            if (_disposed)
            {
                return;
            }

            _systemChannel.RequestReconcileIfStopped("device-added", 0);
            _playbackSourceChannel.RequestReconcileIfStopped("device-added", 0);
        });
    }

    private void QueueDeviceRestart(string? deviceId)
    {
        if (_disposed)
        {
            return;
        }

        ThreadPool.QueueUserWorkItem(_ =>
        {
            if (_disposed)
            {
                return;
            }

            if (deviceId == null)
            {
                _logger.LogInformation("Default audio output device changed, restarting spectrum capture...");
                _systemChannel.RequestReconcile("default-device-changed", DeviceSettleDelayMs);
                _playbackSourceChannel.RequestReconcile("default-device-changed", DeviceSettleDelayMs);
            }
            else if (_systemChannel.IsBoundTo(deviceId))
            {
                _logger.LogInformation("Bound audio output device changed state, restarting spectrum capture...");
                _systemChannel.RequestReconcile("bound-device-changed", DeviceSettleDelayMs);
            }
        });
    }

    private void RunWatchdog()
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            _systemChannel.WatchdogTick();
            _playbackSourceChannel.WatchdogTick();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Spectrum capture watchdog failed.");
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        try
        {
            _watchdogTimer?.Dispose();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error occurred during spectrum watchdog disposal");
        }

        try
        {
            if (_notificationClient != null)
            {
                _notificationClient.DefaultDeviceChanged -= OnDefaultDeviceChanged;
                _notificationClient.DeviceStateChanged -= OnDeviceStateChanged;
                _notificationClient.DeviceRemoved -= OnDeviceRemoved;
                _notificationClient.DeviceAdded -= OnDeviceAdded;
                _notificationClient.Dispose();
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error occurred during notification client disposal");
        }

        try
        {
            _deviceEnumerator?.Dispose();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error occurred during device enumerator disposal");
        }

        _systemChannel.Dispose();
        _playbackSourceChannel.Dispose();
    }

    private sealed partial class Subscription(CaptureChannel channel) : ISpectrumCaptureSubscription
    {
        private CaptureChannel? _channel = channel;

        public bool IsCapturing => _channel?.IsCapturing ?? false;

        public bool TryReadLatest(
            ref long lastSequence,
            Span<float> destinationBars,
            int barCount,
            float sensitivity,
            out float bassEnergy,
            out DateTime frameTimeUtc)
        {
            var current = _channel;
            if (current == null)
            {
                bassEnergy = 0;
                frameTimeUtc = default;
                return false;
            }

            return current.TryReadLatest(ref lastSequence, destinationBars, barCount, sensitivity, out bassEnergy,
                out frameTimeUtc);
        }

        public void Dispose()
        {
            var current = Interlocked.Exchange(ref _channel, null);
            current?.RemoveSubscriber();
        }
    }

    private sealed partial class CaptureChannel(SpectrumCaptureService owner, SpectrumAudioSource source,
        ILogger<SpectrumCaptureService> logger)
    {
        private const int FftLength = 2048;
        private const int RetryWindowMs = 12000;
        private const int RetryBaseDelayMs = 250;
        private const int RetryMaxDelayMs = 2000;
        private const int StallThresholdMs = 4000;

        private readonly int _m = (int)Math.Log(FftLength, 2);
        private readonly Complex[] _fftLeftData = new Complex[FftLength];
        private readonly Complex[] _fftRightData = new Complex[FftLength];
        private readonly double[] _hammingWindow = CreateHammingWindow();
        private readonly float[] _fullSpectrumData = new float[FftLength];
        private readonly object _frameLock = new();
        private readonly object _instanceLock = new();
        private readonly object _pipelineGate = new();
        private readonly SemaphoreSlim _opLock = new(1, 1);

        private float[]? _compensationMap;
        private int _sampleRate = 48000;
        private float _maxDetectedVolume = 0.1f;

        private float _bassEnergy;
        private DateTime _frameTimeUtc;
        private long _frameSequence;
        private long _lastDataTick;
        private long _lastReconcileRequestTick;
        private long _lastStallRestartTick;

        private int _subscriberCount;
        private bool _disposed;
        private volatile bool _isCapturing;
        private volatile bool _pipelineActive;
        private IWaveIn? _capture;
        private string? _boundDeviceId;
        private CancellationTokenSource? _currentPipeline;

        private static double[] CreateHammingWindow()
        {
            var window = new double[FftLength];
            for (var i = 0; i < FftLength; i++)
            {
                window[i] = 0.54 - 0.46 * Math.Cos(2 * Math.PI * i / (FftLength - 1));
            }

            return window;
        }

        internal bool IsCapturing => _isCapturing;

        internal bool HasSubscribers => Volatile.Read(ref _subscriberCount) > 0;

        private bool IsWanted => HasSubscribers && !_disposed;

        internal void AddSubscriber()
        {
            var count = Interlocked.Increment(ref _subscriberCount);
            if (count == 1)
            {
                RequestReconcile("subscribed", 0);
            }
        }

        internal void RemoveSubscriber()
        {
            var count = Interlocked.Decrement(ref _subscriberCount);
            if (count <= 0)
            {
                RequestReconcile("unsubscribed", 0);
            }
        }

        internal bool IsBoundTo(string deviceId)
        {
            lock (_instanceLock)
            {
                return _isCapturing && string.Equals(_boundDeviceId, deviceId, StringComparison.OrdinalIgnoreCase);
            }
        }

        internal void RequestReconcile(string reason, int settleDelayMs)
        {
            if (_disposed)
            {
                return;
            }

            CancellationTokenSource cts;
            lock (_pipelineGate)
            {
                if (_disposed)
                {
                    return;
                }

                _currentPipeline?.Cancel();
                cts = new CancellationTokenSource();
                _currentPipeline = cts;
                _pipelineActive = true;
            }

            _lastReconcileRequestTick = Environment.TickCount64;
            _ = Task.Run(() => RunPipelineAsync(reason, settleDelayMs, cts));
        }

        internal void RequestReconcileIfStopped(string reason, int settleDelayMs)
        {
            if (!IsWanted || _isCapturing || _pipelineActive)
            {
                return;
            }

            RequestReconcile(reason, settleDelayMs);
        }

        internal void WatchdogTick()
        {
            if (_disposed || !IsWanted)
            {
                return;
            }

            var now = Environment.TickCount64;

            if (!_isCapturing)
            {
                if (_pipelineActive)
                {
                    return;
                }

                if (now - _lastReconcileRequestTick < RetryWindowMs)
                {
                    return;
                }

                RequestReconcile("watchdog-retry", 0);
                return;
            }

            if (!owner.PlaybackActive)
            {
                return;
            }

            if (now - Volatile.Read(ref _lastDataTick) < StallThresholdMs)
            {
                return;
            }

            if (now - _lastStallRestartTick < StallThresholdMs)
            {
                return;
            }

            _lastStallRestartTick = now;
            logger.LogWarning("Spectrum capture ({Source}) stalled while playback is active, restarting...", source);
            RequestReconcile("stalled", 0);
        }

        private async Task RunPipelineAsync(string reason, int settleDelayMs, CancellationTokenSource cts)
        {
            var ct = cts.Token;
            try
            {
                await _opLock.WaitAsync(ct).ConfigureAwait(false);
                try
                {
                    StopCaptureInstance();

                    if (!IsWanted || ct.IsCancellationRequested)
                    {
                        return;
                    }

                    if (settleDelayMs > 0)
                    {
                        await Task.Delay(settleDelayMs, ct).ConfigureAwait(false);
                    }

                    var startedAt = Environment.TickCount64;
                    var attempts = 0;
                    while (!ct.IsCancellationRequested && IsWanted)
                    {
                        attempts++;
                        if (await TryStartOnceAsync(ct).ConfigureAwait(false))
                        {
                            logger.LogDebug("Spectrum capture started for {Source} ({Reason}).", source, reason);
                            return;
                        }

                        if (Environment.TickCount64 - startedAt >= RetryWindowMs)
                        {
                            logger.LogWarning(
                                "Spectrum capture for {Source} failed to start after {Attempts} attempts; will retry on next trigger.",
                                source, attempts);
                            return;
                        }

                        var delay = Math.Min(RetryMaxDelayMs, RetryBaseDelayMs * (1 << Math.Min(attempts - 1, 4)));
                        await Task.Delay(delay, ct).ConfigureAwait(false);
                    }
                }
                finally
                {
                    _opLock.Release();
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Unexpected error while managing spectrum capture for {Source}.", source);
            }
            finally
            {
                lock (_pipelineGate)
                {
                    if (ReferenceEquals(_currentPipeline, cts))
                    {
                        _currentPipeline = null;
                        _pipelineActive = false;
                    }
                }

                cts.Dispose();

                if (_disposed)
                {
                    StopCaptureInstance();
                }
            }
        }

        private async Task<bool> TryStartOnceAsync(CancellationToken ct)
        {
            if (source == SpectrumAudioSource.CurrentPlaybackSource)
            {
                var playbackSourceId = owner.PlaybackSourceId;
                if (!string.IsNullOrWhiteSpace(playbackSourceId))
                {
                    try
                    {
                        var processId = await Task.Run(
                            () => AudioSourceProcessResolver.TryResolveProcessId(playbackSourceId), ct)
                            .ConfigureAwait(false);

                        if (processId is int pid)
                        {
                            try
                            {
                                var capture = await ProcessLoopbackCapture.CreateAsync(pid).ConfigureAwait(false);
                                if (ct.IsCancellationRequested || !IsWanted)
                                {
                                    capture.Dispose();
                                    return false;
                                }

                                if (TryInstallCapture(capture, null))
                                {
                                    logger.LogDebug(
                                        "Capturing spectrum from process {ProcessId} for playback source {PlaybackSourceId}.",
                                        pid, playbackSourceId);
                                    return true;
                                }

                                capture.Dispose();
                            }
                            catch (Exception ex)
                            {
                                logger.LogWarning(ex,
                                    "Failed to activate process loopback capture for process {ProcessId}, falling back to system loopback.",
                                    pid);
                            }
                        }
                        else
                        {
                            logger.LogDebug(
                                "Unable to resolve playback source {PlaybackSourceId} to a process, falling back to system loopback.",
                                playbackSourceId);
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        logger.LogWarning(ex,
                            "Failed to resolve process for playback source {PlaybackSourceId}, falling back to system loopback.",
                            playbackSourceId);
                    }
                }
            }

            return TryStartSystemLoopback();
        }

        private bool TryStartSystemLoopback()
        {
            try
            {
                var capture = new SafeWasapiLoopbackCapture();
                if (TryInstallCapture(capture, capture.DeviceId))
                {
                    return true;
                }

                capture.Dispose();
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to create system loopback spectrum capture.");
            }

            return false;
        }

        private bool TryInstallCapture(IWaveIn capture, string? boundDeviceId)
        {
            lock (_instanceLock)
            {
                _capture = capture;
                _boundDeviceId = boundDeviceId;
                _isCapturing = true;
            }

            try
            {
                _sampleRate = capture.WaveFormat.SampleRate;
                PrepareFftState();

                capture.DataAvailable += OnDataAvailable;
                capture.RecordingStopped += OnRecordingStopped;
                capture.StartRecording();

                Volatile.Write(ref _lastDataTick, Environment.TickCount64);
                return true;
            }
            catch (Exception ex)
            {
                capture.DataAvailable -= OnDataAvailable;
                capture.RecordingStopped -= OnRecordingStopped;
                lock (_instanceLock)
                {
                    if (ReferenceEquals(_capture, capture))
                    {
                        _capture = null;
                        _boundDeviceId = null;
                        _isCapturing = false;
                    }
                }

                logger.LogWarning(ex, "Failed to start spectrum capture.");
                return false;
            }
        }

        private void StopCaptureInstance()
        {
            IWaveIn? capture;
            lock (_instanceLock)
            {
                capture = _capture;
                _capture = null;
                _boundDeviceId = null;
                _isCapturing = false;
            }

            if (capture == null)
            {
                return;
            }

            try
            {
                capture.DataAvailable -= OnDataAvailable;
                capture.RecordingStopped -= OnRecordingStopped;
                capture.StopRecording();
                capture.Dispose();
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Error occurred while stopping spectrum capture ({Source}).", source);
            }
        }

        private void PrepareFftState()
        {
            _maxDetectedVolume = 0.1f;

            var effectiveLength = FftLength / 2;
            var compensation = new float[effectiveLength];
            for (var i = 0; i < effectiveLength; i++)
            {
                var freq = (float)i * _sampleRate / FftLength;
                compensation[i] = CalculateCompensationFactor(freq);
            }
            _compensationMap = compensation;

            lock (_frameLock)
            {
                Array.Clear(_fullSpectrumData);
                _bassEnergy = 0f;
                _frameTimeUtc = DateTime.UtcNow;
                _frameSequence++;
            }
        }

        private static float CalculateCompensationFactor(float freq)
        {
            float[] frequencies = { 20, 50, 100, 200, 500, 1000, 2000, 4000, 8000, 16000, 20000 };
            float[] gains =
            {
                1.0f, // 20Hz 基频
                1.1f, // 50Hz 超低音
                1.1f, // 100Hz 鼓点核心
                1.2f, // 200Hz 军鼓基频
                1.4f, // 500Hz 人声厚度区 
                1.6f, // 1k 人声核心区 
                2.0f, // 2k 人声齿音   
                3.5f, // 4k 乐器临场感
                6.0f, // 8k 高频细节
                10.0f, // 16k 空气感   
                12.0f // 20k 极高频     
            };

            if (freq <= frequencies[0])
            {
                return gains[0];
            }

            if (freq >= frequencies[frequencies.Length - 1])
            {
                return gains[gains.Length - 1];
            }

            var i = 0;
            while (freq > frequencies[i + 1])
            {
                i++;
            }

            var x1 = frequencies[i];
            var y1 = gains[i];
            var x2 = frequencies[i + 1];
            var y2 = gains[i + 1];

            return y1 + (freq - x1) * ((y2 - y1) / (x2 - x1));
        }

        private void OnDataAvailable(object? sender, WaveInEventArgs e)
        {
            if (e.BytesRecorded == 0)
            {
                return;
            }

            var bufferSpan = e.Buffer.AsSpan(0, e.BytesRecorded);
            var floatSpan = MemoryMarshal.Cast<byte, float>(bufferSpan);

            // 音量归一化
            var currentFramePeak = 0f;
            for (var i = 0; i < floatSpan.Length; i++)
            {
                var abs = Math.Abs(floatSpan[i]);
                if (abs > currentFramePeak)
                {
                    currentFramePeak = abs;
                }
            }

            if (currentFramePeak > _maxDetectedVolume)
            {
                _maxDetectedVolume = currentFramePeak;
            }
            else
            {
                var ratio = currentFramePeak / _maxDetectedVolume;

                float decayRate;

                if (ratio < 0.2f)
                {
                    decayRate = 0.95f;
                }
                else if (ratio < 0.5f)
                {
                    decayRate = 0.99f;
                }
                else
                {
                    decayRate = 0.9995f;
                }

                _maxDetectedVolume *= decayRate;
            }

            _maxDetectedVolume = Math.Max(0.02f, _maxDetectedVolume);

            var autoGainMultiplier = 1.0f / _maxDetectedVolume;

            // 填充 FFT
            var frameCount = floatSpan.Length / 2;
            if (frameCount < FftLength)
            {
                return;
            }

            var offset = (frameCount - FftLength) * 2;

            for (var i = 0; i < FftLength; i++)
            {
                var sampleL = floatSpan[offset + i * 2] * autoGainMultiplier;
                var sampleR = floatSpan[offset + i * 2 + 1] * autoGainMultiplier;

                var window = _hammingWindow[i];

                _fftLeftData[i].X = sampleL * (float)window;
                _fftLeftData[i].Y = 0;

                _fftRightData[i].X = sampleR * (float)window;
                _fftRightData[i].Y = 0;
            }

            FastFourierTransform.FFT(true, _m, _fftLeftData);
            FastFourierTransform.FFT(true, _m, _fftRightData);

            var compensationMap = _compensationMap;
            if (compensationMap == null)
            {
                return;
            }

            var halfLen = FftLength / 2;

            lock (_frameLock)
            {
                for (var i = 0; i < halfLen; i++)
                {
                    var realL = _fftLeftData[i].X;
                    var imgL = _fftLeftData[i].Y;
                    var magL = MathF.Sqrt(realL * realL + imgL * imgL);

                    var realR = _fftRightData[i].X;
                    var imgR = _fftRightData[i].Y;
                    var magR = MathF.Sqrt(realR * realR + imgR * imgR);

                    var compensation = compensationMap[i];
                    magL *= compensation;
                    magR *= compensation;

                    _fullSpectrumData[halfLen - 1 - i] = magL;
                    _fullSpectrumData[halfLen + i] = magR;
                }

                // Bass
                var bassSum = 0f;

                const int bassBinCount = 5;

                for (var k = 0; k < bassBinCount; k++)
                {
                    if (halfLen + k < _fullSpectrumData.Length && halfLen - 1 - k >= 0)
                    {
                        bassSum += _fullSpectrumData[halfLen + k];
                        bassSum += _fullSpectrumData[halfLen - 1 - k];
                    }
                }

                // 归一化
                _bassEnergy = Math.Clamp(bassSum / 1.0f, 0f, 1f);
                _frameTimeUtc = DateTime.UtcNow;
                _frameSequence++;
            }

            Volatile.Write(ref _lastDataTick, Environment.TickCount64);
        }

        private void OnRecordingStopped(object? sender, StoppedEventArgs e)
        {
            lock (_instanceLock)
            {
                if (!ReferenceEquals(sender, _capture))
                {
                    return;
                }

                _isCapturing = false;
            }

            if (!IsWanted)
            {
                return;
            }

            logger.LogWarning(e.Exception, "Spectrum capture ({Source}) stopped unexpectedly, scheduling restart...",
                source);

            // May be raised on the capture thread: hand off to the pool so the handler returns immediately.
            ThreadPool.QueueUserWorkItem(_ => RequestReconcile("recording-stopped", 0));
        }

        internal bool TryReadLatest(
            ref long lastSequence,
            Span<float> destinationBars,
            int barCount,
            float sensitivity,
            out float bassEnergy,
            out DateTime frameTimeUtc)
        {
            lock (_frameLock)
            {
                if (_frameSequence == lastSequence)
                {
                    bassEnergy = 0;
                    frameTimeUtc = default;
                    return false;
                }

                lastSequence = _frameSequence;

                var dataLen = _fullSpectrumData.Length;
                var count = Math.Min(barCount, destinationBars.Length);
                for (var i = 0; i < count; i++)
                {
                    var index = Math.Min(dataLen - 1, i * dataLen / barCount);
                    destinationBars[i] = _fullSpectrumData[index] * sensitivity;
                }

                bassEnergy = _bassEnergy;
                frameTimeUtc = _frameTimeUtc;
                return true;
            }
        }

        internal void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            lock (_pipelineGate)
            {
                _currentPipeline?.Cancel();
                _currentPipeline = null;
                _pipelineActive = false;
            }

            // Stopping disposes WASAPI objects; keep it off the caller's thread (may be the UI thread).
            ThreadPool.QueueUserWorkItem(_ => StopCaptureInstance());
        }
    }
}
