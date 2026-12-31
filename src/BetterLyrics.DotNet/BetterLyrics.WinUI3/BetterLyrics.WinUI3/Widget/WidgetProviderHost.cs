using BetterLyrics.WinUI3.Logging;
using System;
using System.Threading;
using Vanara.PInvoke;

namespace BetterLyrics.WinUI3.Widget;

/// <summary>
/// Registers the COM class factory when the widget host launches the app with -Embedding.
/// Keep <see cref="Clsid"/> in sync with Package.appxmanifest.
/// </summary>
internal static class WidgetProviderHost
{
    public static readonly Guid Clsid = new("9C1F2E7A-6B4D-4E8A-9F52-3D7C1A8B5E64");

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

        if (loggingInitialized)
        {
            AppLogging.Shutdown();
        }

        return exitCode;
    }

    private static int RunServer()
    {
        var initResult = Ole32.CoInitializeEx(IntPtr.Zero, Ole32.COINIT.COINIT_MULTITHREADED);
        initResult.ThrowIfFailed();

        try
        {
            Serilog.Log.Information("Starting the BetterLyrics widget provider (COM activation).");

            var factory = new WidgetProviderFactory<WidgetProvider>();
            var hr = Ole32.CoRegisterClassObject(Clsid, factory,
                Ole32.CLSCTX.CLSCTX_LOCAL_SERVER, Ole32.REGCLS.REGCLS_MULTIPLEUSE, out var cookie);
            hr.ThrowIfFailed();

            try
            {
                WidgetProvider.RunUntilNoWidgets();
            }
            finally
            {
                _ = Ole32.CoRevokeClassObject(cookie);
                GC.KeepAlive(factory);
            }

            Serilog.Log.Information("The BetterLyrics widget provider stopped.");
            return 0;
        }
        finally
        {
            Ole32.CoUninitialize();
        }
    }
}
