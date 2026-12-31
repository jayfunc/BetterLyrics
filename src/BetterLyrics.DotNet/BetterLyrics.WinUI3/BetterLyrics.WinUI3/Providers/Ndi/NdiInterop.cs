using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace BetterLyrics.WinUI3.Providers.Ndi;

/// <summary>
/// Minimal P/Invoke surface for the NDI® SDK send API. The runtime is loaded from the
/// application folder first, then from the locations registered by NDI Tools/Runtime so
/// the same binary works with NDI 4-6 installations.
/// </summary>
internal static class NdiInterop
{
    private const int FourCcBgra = 0x41475242; // 'B' 'G' 'R' 'A'
    private const int FrameFormatProgressive = 1;
    internal const long SynthesizeTimecode = long.MaxValue;

    private static readonly object Gate = new();
    private static IntPtr _library;
    private static NdiFunctions? _functions;
    private static bool _loadAttempted;
    private static int _initializeRefCount;

    public static bool IsRuntimeAvailable
    {
        get
        {
            TryLoad();
            return _functions != null;
        }
    }

    public static bool TryAcquire(out NdiFunctions functions)
    {
        functions = null!;
        TryLoad();

        lock (Gate)
        {
            if (_functions == null)
            {
                return false;
            }

            if (_initializeRefCount == 0 && _functions.Initialize() == 0)
            {
                return false;
            }

            _initializeRefCount++;
            functions = _functions;
            return true;
        }
    }

    public static void Release()
    {
        lock (Gate)
        {
            if (_initializeRefCount == 0)
            {
                return;
            }

            if (--_initializeRefCount > 0)
            {
                return;
            }

            try
            {
                _functions?.Destroy();
            }
            catch
            {
                // The runtime may already be shutting down with the process.
            }
        }
    }

    public static NdiVideoFrame CreateBgraFrame(
        int width, int height, int frameRate, IntPtr data, int stride) => new()
        {
            Width = width,
            Height = height,
            FourCC = FourCcBgra,
            FrameRateN = frameRate > 0 ? frameRate : 60,
            FrameRateD = 1,
            PictureAspectRatio = 0f,
            FrameFormatType = FrameFormatProgressive,
            Timecode = SynthesizeTimecode,
            Data = data,
            LineStrideInBytes = stride,
            Metadata = IntPtr.Zero,
            Timestamp = 0
        };

    private static void TryLoad()
    {
        lock (Gate)
        {
            if (_loadAttempted)
            {
                return;
            }

            _loadAttempted = true;

            try
            {
                _library = LoadNativeLibrary();
                if (_library == IntPtr.Zero)
                {
                    return;
                }

                _functions = new NdiFunctions(_library);
            }
            catch (Exception ex) when (ex is DllNotFoundException or BadImageFormatException
                or EntryPointNotFoundException or InvalidOperationException)
            {
                _functions = null;
                if (_library != IntPtr.Zero)
                {
                    NativeLibrary.Free(_library);
                    _library = IntPtr.Zero;
                }
            }
        }
    }

    private static IntPtr LoadNativeLibrary()
    {
        var fileName = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.X86 => "Processing.NDI.Lib.x86.dll",
            Architecture.Arm64 => "Processing.NDI.Lib.arm64.dll",
            _ => "Processing.NDI.Lib.x64.dll"
        };

        string?[] directories =
        [
            AppContext.BaseDirectory,
            Environment.GetEnvironmentVariable("NDI_RUNTIME_DIR_V6"),
            Environment.GetEnvironmentVariable("NDI_RUNTIME_DIR_V5"),
            Environment.GetEnvironmentVariable("NDI_RUNTIME_DIR"),
            Path.Combine(ProgramFilesX64, "NDI", "NDI 6 Runtime", "v6"),
            Path.Combine(ProgramFilesX64, "NDI", "NDI 6 Runtime"),
            Path.Combine(ProgramFilesX64, "NDI", "NDI 5 Runtime"),
            Path.Combine(ProgramFilesX86, "NDI", "NDI 6 Runtime", "v6"),
            Path.Combine(ProgramFilesX86, "NDI", "NDI 5 Runtime")
        ];

        HashSet<string> tried = new(StringComparer.OrdinalIgnoreCase);
        foreach (var directory in directories)
        {
            if (string.IsNullOrWhiteSpace(directory))
            {
                continue;
            }

            var path = Path.Combine(directory, fileName);
            if (!tried.Add(path) || !File.Exists(path))
            {
                continue;
            }

            if (NativeLibrary.TryLoad(path, out var handle))
            {
                return handle;
            }
        }

        // Falls back to the OS search order (application folder, system directories, PATH).
        return NativeLibrary.TryLoad(fileName, out var fallbackHandle) ? fallbackHandle : IntPtr.Zero;
    }

    private static string ProgramFilesX64 =>
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

    private static string ProgramFilesX86 =>
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);

    internal sealed class NdiFunctions
    {
        private readonly InitializeDelegate _initialize;
        private readonly DestroyDelegate _destroy;
        private readonly SendCreateDelegate _sendCreate;
        private readonly SendDestroyDelegate _sendDestroy;
        private readonly SendVideoDelegate _sendVideo;
        private readonly SendVideoAsyncDelegate _sendVideoAsync;
        private readonly GetNoConnectionsDelegate _getNoConnections;

        public NdiFunctions(IntPtr library)
        {
            _initialize = Load<InitializeDelegate>(library, "NDIlib_initialize");
            _destroy = Load<DestroyDelegate>(library, "NDIlib_destroy");
            _sendCreate = Load<SendCreateDelegate>(library, "NDIlib_send_create");
            _sendDestroy = Load<SendDestroyDelegate>(library, "NDIlib_send_destroy");
            _sendVideo = Load<SendVideoDelegate>(library, "NDIlib_send_send_video_v2");
            _sendVideoAsync = Load<SendVideoAsyncDelegate>(library, "NDIlib_send_send_video_async_v2");
            _getNoConnections = Load<GetNoConnectionsDelegate>(library, "NDIlib_send_get_no_connections");
        }

        public byte Initialize() => _initialize();

        public void Destroy() => _destroy();

        public IntPtr SendCreate(ref NdiSendCreate settings) => _sendCreate(ref settings);

        public void SendDestroy(IntPtr instance) => _sendDestroy(instance);

        public void SendVideo(IntPtr instance, IntPtr frame) => _sendVideo(instance, frame);

        public void SendVideoAsync(IntPtr instance, ref NdiVideoFrame frame) =>
            _sendVideoAsync(instance, ref frame);

        public int GetNoConnections(IntPtr instance) => _getNoConnections(instance, 0);

        private static T Load<T>(IntPtr library, string name) where T : Delegate =>
            Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(library, name));
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct NdiSendCreate
    {
        public IntPtr Name;
        public IntPtr Groups;

        [MarshalAs(UnmanagedType.U1)]
        public bool ClockVideo;

        [MarshalAs(UnmanagedType.U1)]
        public bool ClockAudio;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct NdiVideoFrame
    {
        public int Width;
        public int Height;
        public int FourCC;
        public int FrameRateN;
        public int FrameRateD;
        public float PictureAspectRatio;
        public int FrameFormatType;
        public long Timecode;
        public IntPtr Data;
        public int LineStrideInBytes;
        public IntPtr Metadata;
        public long Timestamp;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate byte InitializeDelegate();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void DestroyDelegate();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr SendCreateDelegate(ref NdiSendCreate settings);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SendDestroyDelegate(IntPtr instance);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SendVideoDelegate(IntPtr instance, IntPtr frame);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SendVideoAsyncDelegate(IntPtr instance, ref NdiVideoFrame frame);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int GetNoConnectionsDelegate(IntPtr instance, uint timeoutInMs);
}
