using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Graphics.Canvas;
using System;
using System.Buffers;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Vanara.PInvoke;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.MediaFoundation;
using WinRT;

namespace BetterLyrics.WinUI3.Recorders;

/// <summary>
/// Encodes Win2D frames into an H.264 MP4 with an optional AAC loopback audio track.
/// Frames are copied out of a staging texture on the render thread and encoded on a
/// dedicated thread. Only the newest frame is kept, so a slow encoder drops frames
/// instead of stalling the canvas.
/// </summary>
public sealed partial class CanvasVideoRecorder : IDisposable
{
    private const long MediaTicksPerSecond = 10_000_000;
    private const float BitsPerPixelPerFrame = 0.10f;
    private static readonly Guid DxgiInterfaceAccessGuid = new("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1");

    private readonly string _outputPath;
    private readonly int _width;
    private readonly int _height;
    private readonly int _fps;
    private readonly bool _includeAudio;
    private readonly int _stride;
    private readonly int _frameByteCount;
    private readonly long _frameDuration;
    private readonly ILogger<CanvasVideoRecorder> _logger;

    private readonly object _writeGate = new();
    private readonly object _frameGate = new();
    private readonly object _lifecycleGate = new();
    private readonly AutoResetEvent _frameSignal = new(false);
    private readonly Thread _encodeThread;

    private IMFSinkWriter? _writer;
    private LoopbackAudioRecorder? _audio;
    private int _videoStreamIndex = -1;
    private byte[]? _pendingFrame;
    private long _pendingTime;
    private volatile bool _running;
    private bool _started;
    private bool _mfStarted;
    private bool _disposed;
    private bool _coreDisposed;
    private Task<string?>? _stopTask;
    private string? _error;

    private ID3D11Texture2D? _stagingTexture;
    private nint _stagingDevice;
    private int _stagingWidth;
    private int _stagingHeight;

    public CanvasVideoRecorder(string outputPath, int width, int height, int fps, bool includeAudio)
    {
        _outputPath = outputPath;
        _width = width;
        _height = height;
        _fps = fps;
        _includeAudio = includeAudio;
        _stride = width * 4;
        _frameByteCount = _stride * height;
        _frameDuration = MediaTicksPerSecond / fps;
        _logger = Ioc.Default.GetRequiredService<ILogger<CanvasVideoRecorder>>();
        _encodeThread = new Thread(EncodeLoop) { IsBackground = true, Name = "LyricsRecordingVideo" };
    }

    public string? Error => _error;

    public bool HasFailed => _error != null;

    public bool AudioEnabled { get; private set; }

    /// <summary>Called from the render thread when the caller itself hit an error.</summary>
    public void Fail(string message)
    {
        _error ??= message;
        _running = false;
        _frameSignal.Set();
    }

    /// <param name="originTimestamp">录制起点（Stopwatch.GetTimestamp），音画共用的时间原点。</param>
    public void Start(long originTimestamp)
    {
        if (_started)
        {
            throw new InvalidOperationException("The recorder has already been started.");
        }

        _started = true;

        // 启动发生在 Win2D 渲染线程；Media Foundation 与 WASAPI 都要求线程已初始化 COM
        _ = Ole32.CoInitializeEx(IntPtr.Zero, Ole32.COINIT.COINIT_MULTITHREADED);

        MediaFactory.MFStartup(false).CheckError();
        _mfStarted = true;

        using (var attributes = MediaFactory.MFCreateAttributes(2))
        {
            attributes.Set(SinkWriterAttributeKeys.ReadwriteEnableHardwareTransforms, 1u);
            attributes.Set(SinkWriterAttributeKeys.DisableThrottling, 1u);
            _writer = MediaFactory.MFCreateSinkWriterFromURL(_outputPath, null, attributes);
        }

        _videoStreamIndex = AddVideoStream();
        if (_includeAudio)
        {
            TryAddAudioStream(originTimestamp);
        }

        _writer.BeginWriting();
        _audio?.Start();

        _running = true;
        _encodeThread.Start();
    }

    private int AddVideoStream()
    {
        var writer = _writer!;
        var bitrate = (uint)Math.Clamp(
            (long)(_width * _height * (double)_fps * BitsPerPixelPerFrame),
            8_000_000L,
            50_000_000L);

        int streamIndex;
        using (var outputType = MediaFactory.MFCreateMediaType())
        {
            outputType.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video);
            outputType.Set(MediaTypeAttributeKeys.Subtype, VideoFormatGuids.H264);
            MediaFactory.MFSetAttributeSize(outputType, MediaTypeAttributeKeys.FrameSize, (uint)_width, (uint)_height);
            MediaFactory.MFSetAttributeRatio(outputType, MediaTypeAttributeKeys.FrameRate, (uint)_fps, 1);
            outputType.Set(MediaTypeAttributeKeys.InterlaceMode, 2u); // progressive
            outputType.Set(MediaTypeAttributeKeys.AvgBitrate, bitrate);
            outputType.Set(MediaTypeAttributeKeys.Mpeg2Profile, 100u); // H.264 High
            streamIndex = writer.AddStream(outputType);
        }

        using (var inputType = MediaFactory.MFCreateMediaType())
        {
            inputType.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video);
            inputType.Set(MediaTypeAttributeKeys.Subtype, VideoFormatGuids.Rgb32);
            MediaFactory.MFSetAttributeSize(inputType, MediaTypeAttributeKeys.FrameSize, (uint)_width, (uint)_height);
            MediaFactory.MFSetAttributeRatio(inputType, MediaTypeAttributeKeys.FrameRate, (uint)_fps, 1);
            inputType.Set(MediaTypeAttributeKeys.InterlaceMode, 2u);
            // 正 stride 表示自上而下的行布局，与 D2D 渲染目标的像素顺序一致
            inputType.Set(MediaTypeAttributeKeys.DefaultStride, (uint)_stride);
            writer.SetInputMediaType(streamIndex, inputType, null);
        }

        return streamIndex;
    }

    private void TryAddAudioStream(long originTimestamp)
    {
        LoopbackAudioRecorder? audio = null;
        try
        {
            // 先验证设备与格式，失败时不向 sink writer 添加音频流
            audio = new LoopbackAudioRecorder(_writeGate, originTimestamp);
            if (!audio.IsFormatSupported)
            {
                _logger.LogInformation("Loopback mix format {Format} is not supported; recording without audio.",
                    audio.Format);
                audio.Dispose();
                return;
            }

            var format = audio.Format;
            var writer = _writer!;

            int streamIndex;
            using (var outputType = MediaFactory.MFCreateMediaType())
            {
                outputType.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Audio);
                outputType.Set(MediaTypeAttributeKeys.Subtype, AudioFormatGuids.Aac);
                outputType.Set(MediaTypeAttributeKeys.AudioNumChannels, (uint)LoopbackAudioRecorder.OutputChannels);
                outputType.Set(MediaTypeAttributeKeys.AudioSamplesPerSecond, (uint)LoopbackAudioRecorder.OutputSampleRate);
                outputType.Set(MediaTypeAttributeKeys.AudioBitsPerSample, (uint)LoopbackAudioRecorder.OutputBitsPerSample);
                outputType.Set(MediaTypeAttributeKeys.AudioAvgBytesPerSecond, (uint)LoopbackAudioRecorder.OutputAverageBytesPerSecond);
                streamIndex = writer.AddStream(outputType);
            }

            using (var inputType = MediaFactory.MFCreateMediaType())
            {
                // 直接以设备混音格式作为输入，采样率/声道/格式转换交给 Media Foundation
                inputType.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Audio);
                inputType.Set(MediaTypeAttributeKeys.Subtype,
                    audio.IsFloatFormat ? AudioFormatGuids.Float : AudioFormatGuids.Pcm);
                inputType.Set(MediaTypeAttributeKeys.AudioNumChannels, (uint)format.Channels);
                inputType.Set(MediaTypeAttributeKeys.AudioSamplesPerSecond, (uint)format.SampleRate);
                inputType.Set(MediaTypeAttributeKeys.AudioBitsPerSample, (uint)format.BitsPerSample);
                inputType.Set(MediaTypeAttributeKeys.AudioBlockAlignment, (uint)format.BlockAlign);
                inputType.Set(MediaTypeAttributeKeys.AudioAvgBytesPerSecond, (uint)format.AverageBytesPerSecond);
                writer.SetInputMediaType(streamIndex, inputType, null);
            }

            audio.Attach(writer, streamIndex);
            _audio = audio;
            AudioEnabled = true;
        }
        catch (Exception ex)
        {
            // 没有可用的回环设备或 MF 配置失败时降级为无声录像
            _logger.LogWarning(ex, "Failed to add the loopback audio stream; recording without audio.");
            audio?.Dispose();
            AudioEnabled = false;
        }
    }

    /// <summary>
    /// Reads the frame back on the calling render thread. Returns false when the
    /// recorder stopped accepting frames.
    /// </summary>
    public bool SubmitFrame(CanvasRenderTarget target, long time)
    {
        if (!_running)
        {
            return false;
        }

        var frame = ArrayPool<byte>.Shared.Rent(_frameByteCount);
        try
        {
            ReadbackFrame(target, frame);
        }
        catch (Exception ex)
        {
            ArrayPool<byte>.Shared.Return(frame);
            _error ??= ex.Message;
            _running = false;
            _frameSignal.Set();
            return false;
        }

        lock (_frameGate)
        {
            var previous = _pendingFrame;
            _pendingFrame = frame;
            _pendingTime = time;
            if (previous != null)
            {
                ArrayPool<byte>.Shared.Return(previous);
            }
        }

        _frameSignal.Set();
        return true;
    }

    private void ReadbackFrame(CanvasRenderTarget target, byte[] destination)
    {
        var result = WinRT.CastExtensions.As<IWinRTObject>(target).NativeObject.TryAs(DxgiInterfaceAccessGuid, out var pointer);
        if (result != HRESULT.S_OK || pointer == 0)
        {
            throw new InvalidOperationException("The recording render target does not expose a D3D11 texture.");
        }

        using var access = new IDirect3DDxgiInterfaceAccess(pointer);
        using var texture = access.GetInterface<ID3D11Texture2D>();

        if (texture.Description.Format != Format.B8G8R8A8_UNorm)
        {
            throw new InvalidOperationException(
                $"Unexpected recording texture format: {texture.Description.Format}.");
        }

        var device = texture.Device
            ?? throw new InvalidOperationException("The recording texture has no D3D11 device.");
        var context = device.ImmediateContext
            ?? throw new InvalidOperationException("The recording device has no immediate context.");

        var staging = GetOrCreateStaging(device);
        context.CopyResource(staging, texture);

        var mapped = context.Map(staging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
        try
        {
            var rowPitch = (int)mapped.RowPitch;
            var source = (nint)mapped.DataPointer;

            if (rowPitch == _stride)
            {
                Marshal.Copy(source, destination, 0, _frameByteCount);
            }
            else
            {
                for (var y = 0; y < _height; y++)
                {
                    Marshal.Copy(source + y * rowPitch, destination, y * _stride, _stride);
                }
            }
        }
        finally
        {
            context.Unmap(staging, 0);
        }
    }

    private ID3D11Texture2D GetOrCreateStaging(ID3D11Device device)
    {
        if (_stagingTexture != null &&
            _stagingDevice == device.NativePointer &&
            _stagingWidth == _width &&
            _stagingHeight == _height)
        {
            return _stagingTexture;
        }

        _stagingTexture?.Dispose();
        _stagingTexture = null;

        var description = new Texture2DDescription
        {
            Width = (uint)_width,
            Height = (uint)_height,
            MipLevels = 1,
            ArraySize = 1,
            Format = Format.B8G8R8A8_UNorm,
            SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Staging,
            BindFlags = BindFlags.None,
            CPUAccessFlags = CpuAccessFlags.Read,
            MiscFlags = ResourceOptionFlags.None
        };

        _stagingTexture = device.CreateTexture2D(description)
            ?? throw new InvalidOperationException("Failed to create the recording staging texture.");
        _stagingDevice = device.NativePointer;
        _stagingWidth = _width;
        _stagingHeight = _height;
        return _stagingTexture;
    }

    private void EncodeLoop()
    {
        while (true)
        {
            try
            {
                _frameSignal.WaitOne(100);
            }
            catch (ObjectDisposedException)
            {
                break;
            }

            byte[]? frame;
            long time;
            lock (_frameGate)
            {
                frame = _pendingFrame;
                time = _pendingTime;
                _pendingFrame = null;
            }

            if (frame != null)
            {
                try
                {
                    WriteVideoSample(frame, time);
                }
                catch (Exception ex)
                {
                    _error ??= ex.Message;
                    _running = false;
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(frame);
                }

                continue;
            }

            if (!_running)
            {
                break;
            }
        }
    }

    private void WriteVideoSample(byte[] frame, long time)
    {
        var writer = _writer ?? throw new InvalidOperationException("The sink writer is not available.");

        var buffer = MediaFactory.MFCreateMemoryBuffer(_frameByteCount);
        buffer.Lock(out var pointer, out _, out _);
        Marshal.Copy(frame, 0, pointer, _frameByteCount);
        buffer.Unlock();
        buffer.CurrentLength = _frameByteCount;

        var sample = MediaFactory.MFCreateSample();
        sample.AddBuffer(buffer);
        sample.SampleTime = time;
        sample.SampleDuration = _frameDuration;

        lock (_writeGate)
        {
            writer.WriteSample(_videoStreamIndex, sample);
        }

        sample.Dispose();
        buffer.Dispose();
    }

    public Task<string?> StopAsync()
    {
        lock (_lifecycleGate)
        {
            return _stopTask ??= StopCoreAsync();
        }
    }

    private async Task<string?> StopCoreAsync()
    {
        _running = false;
        _frameSignal.Set();

        if (_encodeThread.IsAlive)
        {
            await Task.Run(() => _encodeThread.Join(5000));
        }

        _audio?.Stop();
        _audio?.Dispose();
        _audio = null;

        string? result = null;
        try
        {
            _writer?.Finalize();
            if (_error == null)
            {
                result = _outputPath;
            }
        }
        catch (Exception ex)
        {
            _error ??= ex.Message;
        }

        return result;
    }

    private void StopSynchronouslyForDispose()
    {
        _running = false;
        _frameSignal.Set();

        if (_encodeThread.IsAlive)
        {
            _encodeThread.Join(2000);
        }

        try
        {
            _audio?.Stop();
            _audio?.Dispose();
            _audio = null;
            _writer?.Finalize();
        }
        catch
        {
            // 清理路径尽力而为
        }
    }

    private void DisposeCore()
    {
        lock (_lifecycleGate)
        {
            if (_coreDisposed)
            {
                return;
            }

            _coreDisposed = true;
        }

        _writer?.Dispose();
        _writer = null;

        _stagingTexture?.Dispose();
        _stagingTexture = null;
        _stagingDevice = 0;

        if (_mfStarted)
        {
            _mfStarted = false;
            MediaFactory.MFShutdown();
        }

        _frameSignal.Dispose();
    }

    public void Dispose()
    {
        Task<string?>? stopping;

        lock (_lifecycleGate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            stopping = _stopTask;
        }

        if (stopping is { IsCompleted: false })
        {
            // 停止流程尚未走完时，等它在后台结束后再释放设备资源，避免与 Finalize 竞争
            stopping.ContinueWith(_ => DisposeCore(), CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            return;
        }

        if (stopping == null)
        {
            StopSynchronouslyForDispose();
        }

        DisposeCore();
    }
}
