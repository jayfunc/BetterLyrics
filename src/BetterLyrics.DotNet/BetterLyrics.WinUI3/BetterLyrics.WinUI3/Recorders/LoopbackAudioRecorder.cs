using BetterLyrics.WinUI3.Helpers;
using NAudio.Wave;
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Vortice.MediaFoundation;

namespace BetterLyrics.WinUI3.Recorders;

/// <summary>
/// Captures the default render endpoint through a WASAPI loopback and feeds the
/// device mix format straight into the AAC stream of the shared sink writer, which
/// performs any rate/channel/format conversion. Packet arrival drives the writes, so
/// audio can never run ahead of real time.
/// </summary>
internal sealed partial class LoopbackAudioRecorder : IDisposable
{
    private const long MediaTicksPerSecond = 10_000_000;

    /// <summary>Output stream format of the encoded AAC track.</summary>
    public const int OutputSampleRate = 48000;
    public const int OutputChannels = 2;
    public const int OutputBitsPerSample = 16;
    public const int OutputAverageBytesPerSecond = 24_000; // 192 kbps

    private readonly SafeWasapiLoopbackCapture _capture;
    private readonly object _writeGate;
    private readonly long _originTimestamp;
    private volatile bool _running;
    private bool _disposed;
    private long _nextSampleTime = -1;
    private readonly bool? _floatInput;

    private IMFSinkWriter? _writer;
    private int _streamIndex = -1;

    /// <summary>
    /// Opens the capture device. Throws when no render endpoint is available, which the
    /// caller treats as "record video without sound".
    /// </summary>
    public LoopbackAudioRecorder(object writeGate, long originTimestamp)
    {
        _writeGate = writeGate;
        _originTimestamp = originTimestamp;
        _capture = new SafeWasapiLoopbackCapture();
        _floatInput = ResolveFloatInput(_capture.WaveFormat);
    }

    /// <summary>Capture mix format, used to declare the sink writer input type.</summary>
    public WaveFormat Format => _capture.WaveFormat;

    public bool IsFormatSupported => _floatInput.HasValue;

    public bool IsFloatFormat => _floatInput == true;

    /// <summary>
    /// 现代端点几乎都上报 WAVE_FORMAT_EXTENSIBLE，真实编码藏在 SubFormat 里，
    /// 只看 Encoding 会把这类设备全部误判为不可用（表现为“没有回环设备”）。
    /// </summary>
    private static bool? ResolveFloatInput(WaveFormat format) => format switch
    {
        WaveFormatExtensible ext when ext.SubFormat == AudioFormatGuids.Float => true,
        WaveFormatExtensible ext when ext.SubFormat == AudioFormatGuids.Pcm => false,
        { Encoding: WaveFormatEncoding.IeeeFloat } => true,
        { Encoding: WaveFormatEncoding.Pcm } => false,
        _ => null
    };

    public void Attach(IMFSinkWriter writer, int streamIndex)
    {
        _writer = writer;
        _streamIndex = streamIndex;
        _capture.DataAvailable += OnDataAvailable;
    }

    public void Start()
    {
        if (_writer == null)
        {
            throw new InvalidOperationException("The audio stream is not attached.");
        }

        _running = true;
        _capture.StartRecording();
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        if (!_running || _writer == null || e.BytesRecorded <= 0)
        {
            return;
        }

        var duration = (long)((double)e.BytesRecorded / Format.AverageBytesPerSecond
                              * MediaTicksPerSecond);

        long time;
        if (_nextSampleTime < 0)
        {
            // 首个数据块可能比录制起点晚到，用到达时间回推该块的起点，保证音画同一条时间轴
            var elapsed = (long)((double)(Stopwatch.GetTimestamp() - _originTimestamp)
                                 / Stopwatch.Frequency * MediaTicksPerSecond);
            time = Math.Max(0, elapsed - duration);
        }
        else
        {
            time = _nextSampleTime;
        }

        var buffer = MediaFactory.MFCreateMemoryBuffer(e.BytesRecorded);
        buffer.Lock(out var pointer, out _, out _);
        Marshal.Copy(e.Buffer, 0, pointer, e.BytesRecorded);
        buffer.Unlock();
        buffer.CurrentLength = e.BytesRecorded;

        var sample = MediaFactory.MFCreateSample();
        sample.AddBuffer(buffer);
        sample.SampleTime = time;
        sample.SampleDuration = duration;

        lock (_writeGate)
        {
            _writer.WriteSample(_streamIndex, sample);
        }

        sample.Dispose();
        buffer.Dispose();

        _nextSampleTime = time + duration;
    }

    public void Stop()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        _running = false;
        _capture.DataAvailable -= OnDataAvailable;

        try
        {
            _capture.StopRecording();
        }
        catch
        {
            // 设备已被移除时停止会抛 COM 异常
        }

        _capture.Dispose();
    }

    public void Dispose() => Stop();
}
