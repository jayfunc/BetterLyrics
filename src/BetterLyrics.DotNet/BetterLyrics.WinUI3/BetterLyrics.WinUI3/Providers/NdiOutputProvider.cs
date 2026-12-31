using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.WinUI3.Providers.Ndi;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Graphics.Canvas;
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Vanara.PInvoke;
using Vortice.Direct3D11;
using Vortice.DXGI;
using WinRT;

namespace BetterLyrics.WinUI3.Providers;

/// <summary>
/// Transient provider (one NDI source per lyrics window).
/// The canvas is rendered into a BGRA render target, copied back from the GPU,
/// converted to straight alpha and submitted asynchronously to the NDI SDK.
/// </summary>
public partial class NdiOutputProvider : INdiOutputProvider
{
    private static readonly Guid DxgiInterfaceAccessGuid = new("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1");

    // NDI SpeedHQ sending is much heavier than a Spout texture share; broadcast
    // software expects 60 fps, so higher canvas refresh rates are decimated.
    private const int MaxSendFrameRate = 60;

    private readonly object _gate = new();
    private readonly ILogger<NdiOutputProvider> _logger =
        Ioc.Default.GetRequiredService<ILogger<NdiOutputProvider>>();

    private NdiInterop.NdiFunctions? _functions;
    private IntPtr _sender;
    private string _sourceName = string.Empty;
    private bool _initializeFailureLogged;

    private IntPtr[] _buffers = [];
    private int _bufferIndex;
    private int _bufferWidth;
    private int _bufferHeight;
    private int _stride;
    private int _frameRate = 60;
    private long _sendIntervalTicks = 1;
    private long _lastSendTimestamp;
    private long _lastConnectionCheckTimestamp;
    private bool _hasReceivers;

    private ID3D11Texture2D? _stagingTexture;
    private nint _stagingDevice;
    private uint _stagingWidth;
    private uint _stagingHeight;

    public bool IsRuntimeAvailable => NdiInterop.IsRuntimeAvailable;

    public bool IsActive => _sender != IntPtr.Zero;

    public string SourceName => _sourceName;

    public bool TryInitialize(string sourceName, int frameRate)
    {
        lock (_gate)
        {
            if (_sender != IntPtr.Zero)
            {
                SetFrameRate(frameRate);
                return true;
            }

            // A missing runtime cannot appear while the process is running; avoid retrying every frame.
            if (_initializeFailureLogged)
            {
                return false;
            }

            if (!NdiInterop.TryAcquire(out var functions))
            {
                if (!_initializeFailureLogged)
                {
                    _initializeFailureLogged = true;
                    _logger.LogWarning("NDI output is enabled but the NDI runtime is not available.");
                }

                return false;
            }

            var normalizedName = string.IsNullOrWhiteSpace(sourceName) ? "BetterLyrics" : sourceName.Trim();
            if (normalizedName.Length > 63)
            {
                normalizedName = normalizedName[..63];
            }

            var namePointer = Marshal.StringToCoTaskMemUTF8(normalizedName);
            try
            {
                var settings = new NdiInterop.NdiSendCreate
                {
                    Name = namePointer,
                    Groups = IntPtr.Zero,
                    ClockVideo = false,
                    ClockAudio = false
                };

                _sender = functions.SendCreate(ref settings);
            }
            finally
            {
                Marshal.FreeCoTaskMem(namePointer);
            }

            if (_sender == IntPtr.Zero)
            {
                NdiInterop.Release();
                if (!_initializeFailureLogged)
                {
                    _initializeFailureLogged = true;
                    _logger.LogWarning("The NDI runtime refused to create a sender named {SourceName}.", normalizedName);
                }

                return false;
            }

            _functions = functions;
            _sourceName = normalizedName;
            SetFrameRate(frameRate);
            _initializeFailureLogged = false;
            return true;
        }
    }

    public void SendTexture(object renderTarget)
    {
        if (renderTarget is not CanvasRenderTarget target)
        {
            return;
        }

        lock (_gate)
        {
            if (_sender == IntPtr.Zero || _functions == null)
            {
                return;
            }

            var now = Stopwatch.GetTimestamp();
            var tolerance = Math.Max(1, _sendIntervalTicks / 10);
            if (_lastSendTimestamp != 0 && now - _lastSendTimestamp < _sendIntervalTicks - tolerance)
            {
                return;
            }

            // Nobody is watching: skip the GPU readback and the SpeedHQ encoding entirely.
            if (_lastConnectionCheckTimestamp == 0 ||
                now - _lastConnectionCheckTimestamp >= Stopwatch.Frequency / 2)
            {
                _lastConnectionCheckTimestamp = now;
                _hasReceivers = _functions.GetNoConnections(_sender) > 0;
            }

            if (!_hasReceivers)
            {
                return;
            }

            try
            {
                SendFrame(target);
                _lastSendTimestamp = now;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Dropping an NDI output frame.");
            }
        }
    }

    public void Close()
    {
        lock (_gate)
        {
            if (_sender != IntPtr.Zero)
            {
                try
                {
                    _functions?.SendDestroy(_sender);
                }
                catch
                {
                    // The runtime may be shutting down together with the application.
                }

                _sender = IntPtr.Zero;
                NdiInterop.Release();
            }

            _functions = null;
            _sourceName = string.Empty;
            _initializeFailureLogged = false;
            _lastSendTimestamp = 0;
            _lastConnectionCheckTimestamp = 0;
            _hasReceivers = false;

            _stagingTexture?.Dispose();
            _stagingTexture = null;
            _stagingDevice = 0;
            _stagingWidth = 0;
            _stagingHeight = 0;

            FreeBuffers();
        }
    }

    private void SetFrameRate(int frameRate)
    {
        _frameRate = Math.Clamp(frameRate, 1, MaxSendFrameRate);
        _sendIntervalTicks = Math.Max(1, Stopwatch.Frequency / _frameRate);
    }

    private void SendFrame(CanvasRenderTarget target)
    {
        var result = target.As<IWinRTObject>().NativeObject.TryAs(DxgiInterfaceAccessGuid, out var pointer);
        if (result != HRESULT.S_OK || pointer == 0)
        {
            return;
        }

        using var access = new IDirect3DDxgiInterfaceAccess(pointer);
        using var texture = access.GetInterface<ID3D11Texture2D>();

        var description = texture.Description;
        if (description.Format != Format.B8G8R8A8_UNorm)
        {
            return;
        }

        var width = (int)description.Width;
        var height = (int)description.Height;
        var evenWidth = width & ~1;
        if (evenWidth <= 0 || height <= 0)
        {
            return;
        }

        var device = texture.Device;
        if (device == null)
        {
            return;
        }

        var context = device.ImmediateContext;
        if (context == null)
        {
            return;
        }

        var staging = GetOrCreateStaging(device, description.Width, description.Height);
        context.CopyResource(staging, texture);

        EnsureBuffers(evenWidth, height);
        var buffer = _buffers[_bufferIndex];
        _bufferIndex ^= 1;

        var mapped = context.Map(staging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
        try
        {
            CopyAndUnpremultiply(mapped, buffer, evenWidth, height, _stride);
        }
        finally
        {
            context.Unmap(staging, 0);
        }

        var frame = NdiInterop.CreateBgraFrame(evenWidth, height, _frameRate, buffer, _stride);
        _functions!.SendVideoAsync(_sender, ref frame);
    }

    private ID3D11Texture2D GetOrCreateStaging(ID3D11Device device, uint width, uint height)
    {
        if (_stagingTexture != null &&
            _stagingDevice == device.NativePointer &&
            _stagingWidth == width &&
            _stagingHeight == height)
        {
            return _stagingTexture;
        }

        _stagingTexture?.Dispose();
        _stagingTexture = null;

        var description = new Texture2DDescription
        {
            Width = width,
            Height = height,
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
            ?? throw new InvalidOperationException("Failed to create the NDI staging texture.");
        _stagingDevice = device.NativePointer;
        _stagingWidth = width;
        _stagingHeight = height;
        return _stagingTexture;
    }

    private void EnsureBuffers(int width, int height)
    {
        var stride = width * 4;
        if (_buffers.Length == 2 && _bufferWidth == width && _bufferHeight == height)
        {
            _stride = stride;
            return;
        }

        // A resized window frees the old buffers; wait for any in-flight async send first.
        if (_buffers.Length != 0 && _sender != IntPtr.Zero && _functions != null)
        {
            _functions.SendVideo(_sender, IntPtr.Zero);
        }

        FreeBuffers();

        _buffers = new IntPtr[2];
        for (var index = 0; index < _buffers.Length; index++)
        {
            _buffers[index] = Marshal.AllocHGlobal(stride * height);
        }

        _bufferIndex = 0;
        _bufferWidth = width;
        _bufferHeight = height;
        _stride = stride;
    }

    private void FreeBuffers()
    {
        foreach (var buffer in _buffers)
        {
            if (buffer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        _buffers = [];
        _bufferIndex = 0;
        _bufferWidth = 0;
        _bufferHeight = 0;
        _stride = 0;
    }

    private static void CopyAndUnpremultiply(
        MappedSubresource mapped, IntPtr destination, int copyWidth, int height, int destinationStride)
    {
        var sourceStride = (int)mapped.RowPitch;
        var rowBytes = copyWidth * 4;
        nint sourceBase = (nint)mapped.DataPointer;
        nint destinationBase = destination;

        void ProcessRow(int y) =>
            CopyAndUnpremultiplyRow(
                sourceBase + y * sourceStride,
                destinationBase + y * destinationStride,
                rowBytes);

        // Antialiased text edges carry premultiplied alpha; NDI expects straight alpha.
        if (height >= 64 && rowBytes * height >= 512 * 1024)
        {
            Parallel.For(0, height, ProcessRow);
        }
        else
        {
            for (var y = 0; y < height; y++)
            {
                ProcessRow(y);
            }
        }
    }

    private static readonly uint[] AlphaScale = CreateAlphaScaleTable();

    private static uint[] CreateAlphaScaleTable()
    {
        var table = new uint[256];
        for (uint alpha = 1; alpha < 256; alpha++)
        {
            table[alpha] = ((255u << 16) + alpha / 2) / alpha;
        }

        return table;
    }

    private static unsafe void CopyAndUnpremultiplyRow(IntPtr source, IntPtr destination, int rowBytes)
    {
        var src = (byte*)source;
        var dst = (byte*)destination;

        Buffer.MemoryCopy(src, dst, rowBytes, rowBytes);

        for (var offset = 0; offset < rowBytes; offset += 4)
        {
            var alpha = dst[offset + 3];
            if (alpha == 255)
            {
                continue;
            }

            if (alpha == 0)
            {
                *(uint*)(dst + offset) = 0;
                continue;
            }

            var scale = AlphaScale[alpha];
            dst[offset] = (byte)Math.Min(255u, (dst[offset] * scale) >> 16);
            dst[offset + 1] = (byte)Math.Min(255u, (dst[offset + 1] * scale) >> 16);
            dst[offset + 2] = (byte)Math.Min(255u, (dst[offset + 2] * scale) >> 16);
        }
    }
}
