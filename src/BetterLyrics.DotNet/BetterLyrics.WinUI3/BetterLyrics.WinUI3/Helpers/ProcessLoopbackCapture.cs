using NAudio.CoreAudioApi;
using NAudio.Wave;
using System;
using System.Threading.Tasks;

namespace BetterLyrics.WinUI3.Helpers;

/// <summary>
/// Captures the audio rendered by a single process (and its child processes) via WASAPI process loopback.
/// </summary>
public sealed partial class ProcessLoopbackCapture : IWaveIn
{
    private const int SampleRate = 48000;
    private const int Channels = 2;
    private const int FrameBytes = Channels * sizeof(float);
    private const int FramesPerEvent = 2048;

    private readonly WasapiRecorder _recorder;
    private byte[] _pendingBuffer = new byte[FramesPerEvent * FrameBytes];
    private int _pendingFrames;
    private volatile bool _recording;
    private volatile bool _disposed;

    public event EventHandler<WaveInEventArgs>? DataAvailable;
    public event EventHandler<StoppedEventArgs>? RecordingStopped;

    private ProcessLoopbackCapture(WasapiRecorder recorder)
    {
        _recorder = recorder;
        _recorder.DataAvailable += Recorder_DataAvailable;
        _recorder.RecordingStopped += Recorder_RecordingStopped;
    }

    public static async Task<ProcessLoopbackCapture> CreateAsync(int processId)
    {
        var recorder = await new WasapiRecorderBuilder()
            .WithProcessLoopback((uint)processId, ProcessLoopbackMode.IncludeTargetProcessTree)
            .WithFormat(WaveFormat.CreateIeeeFloatWaveFormat(SampleRate, Channels))
            .WithBufferLength(100)
            .BuildAsync()
            .ConfigureAwait(false);

        return new ProcessLoopbackCapture(recorder);
    }

    public WaveFormat WaveFormat
    {
        get => _recorder.WaveFormat;
        set => throw new InvalidOperationException("WaveFormat cannot be set for WASAPI process loopback capture");
    }

    public void StartRecording()
    {
        if (_recording || _disposed)
        {
            return;
        }

        _pendingFrames = 0;
        _recorder.StartRecording();
        _recording = true;
    }

    public void StopRecording()
    {
        if (!_recording)
        {
            return;
        }

        _recording = false;
        try
        {
            _recorder.StopRecording();
        }
        catch
        {
            // The target process may already have exited.
        }
    }

    private void Recorder_DataAvailable(ReadOnlySpan<byte> buffer, AudioClientBufferFlags flags,
        long devicePosition, long qpcPosition)
    {
        if (_disposed)
        {
            return;
        }

        var frames = buffer.Length / FrameBytes;
        if (frames == 0)
        {
            return;
        }

        var requiredBytes = (_pendingFrames + frames) * FrameBytes;
        if (requiredBytes > _pendingBuffer.Length)
        {
            Array.Resize(ref _pendingBuffer, Math.Max(requiredBytes, _pendingBuffer.Length * 2));
        }

        var bytesToCopy = frames * FrameBytes;
        var destination = _pendingBuffer.AsSpan(_pendingFrames * FrameBytes, bytesToCopy);

        if ((flags & AudioClientBufferFlags.Silent) != 0)
        {
            destination.Clear();
        }
        else
        {
            buffer[..bytesToCopy].CopyTo(destination);
        }

        _pendingFrames += frames;

        // Process loopback delivers small packets (~10 ms); accumulate a full FFT window before forwarding.
        if (_pendingFrames >= FramesPerEvent)
        {
            FlushPending();
        }
    }

    private void FlushPending()
    {
        if (_pendingFrames == 0)
        {
            return;
        }

        var bytes = _pendingFrames * FrameBytes;
        _pendingFrames = 0;
        DataAvailable?.Invoke(this, new WaveInEventArgs(_pendingBuffer, bytes));
    }

    private void Recorder_RecordingStopped(object? sender, StoppedEventArgs e)
    {
        _recording = false;
        RecordingStopped?.Invoke(this, new StoppedEventArgs(e.Exception));
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _recording = false;

        _recorder.DataAvailable -= Recorder_DataAvailable;
        _recorder.RecordingStopped -= Recorder_RecordingStopped;

        try
        {
            _recorder.StopRecording();
        }
        catch
        {
        }

        try
        {
            _recorder.Dispose();
        }
        catch
        {
        }

        GC.SuppressFinalize(this);
    }
}
