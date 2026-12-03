using BetterLyrics.WinUI3.Logging;
using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace BetterLyrics.WinUI3.Widget;

/// <summary>
/// Registers the COM class factory when the widget host launches the app with -Embedding.
/// Keep <see cref="Clsid"/> in sync with Package.appxmanifest.
/// </summary>
internal static class WidgetProviderHost
{
    public static readonly Guid Clsid = new("9C1F2E7A-6B4D-4E8A-9F52-3D7C1A8B5E64");

    private const uint ClsctxLocalServer = 0x4;
    private const uint RegclsMultipleUse = 0x1;
    private const uint CoInitMultithreaded = 0x0;

    public static int Run()
    {
        var loggingInitialized = false;
        try
        {
            AppLogging.Initialize();
            loggingInitialized = true;
        }
        catch
        {
            // The provider only matters for packaged activation; keep it alive without logging otherwise.
        }

        var exitCode = 1;

        // COM callbacks must not depend on the UI message pump of the main thread.
        var providerThread = new Thread(() =>
        {
            try
            {
                exitCode = RunServer();
            }
            catch (Exception ex)
            {
                Serilog.Log.Error(ex, "The BetterLyrics widget provider failed.");
                exitCode = 1;
            }
        })
        {
            IsBackground = false,
            Name = "BetterLyrics.WidgetProvider",
        };

        providerThread.SetApartmentState(ApartmentState.MTA);
        providerThread.Start();
        providerThread.Join();

        if (loggingInitialized) AppLogging.Shutdown();

        return exitCode;
    }

    private static int RunServer()
    {
        var initResult = CoInitializeEx(IntPtr.Zero, CoInitMultithreaded);
        if (initResult < 0) Marshal.ThrowExceptionForHR(initResult);

        try
        {
            Serilog.Log.Information("Starting the BetterLyrics widget provider (COM activation).");

            var factory = new WidgetProviderFactory<WidgetProvider>();
            var hr = CoRegisterClassObject(Clsid, factory, ClsctxLocalServer, RegclsMultipleUse, out var cookie);
            if (hr < 0) Marshal.ThrowExceptionForHR(hr);

            try
            {
                WidgetProvider.RunUntilNoWidgets();
            }
            finally
            {
                CoRevokeClassObject(cookie);
                GC.KeepAlive(factory);
            }

            Serilog.Log.Information("The BetterLyrics widget provider stopped.");
            return 0;
        }
        finally
        {
            CoUninitialize();
        }
    }

    [DllImport("ole32.dll")]
    private static extern int CoInitializeEx(IntPtr pvReserved, uint dwCoInit);

    [DllImport("ole32.dll")]
    private static extern void CoUninitialize();

    [DllImport("ole32.dll")]
    private static extern int CoRegisterClassObject(
        [MarshalAs(UnmanagedType.LPStruct)] Guid rclsid,
        [MarshalAs(UnmanagedType.IUnknown)] object pUnk,
        uint dwClsContext,
        uint flags,
        out uint lpdwRegister);

    [DllImport("ole32.dll")]
    private static extern int CoRevokeClassObject(uint dwRegister);
}
