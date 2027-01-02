// https://learn.microsoft.com/en-us/windows/apps/windows-app-sdk/applifecycle/applifecycle-single-instance

using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Implementations.Services;
using BetterLyrics.Core.Implementations.Services.FileSystemService;
using BetterLyrics.Core.Implementations.Services.GsmtcService;
using BetterLyrics.Core.Implementations.Services.LyricsSearchService;
using BetterLyrics.Core.Implementations.Services.PluginService;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Messages.LyricsWindow;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.ViewModels;
using BetterLyrics.Core.ViewModels.MusicGalleryPageViewModel;
using BetterLyrics.WinUI3.Logging;
using BetterLyrics.WinUI3.Providers;
using BetterLyrics.WinUI3.Services;
using BetterLyrics.WinUI3.UITest;
using BetterLyrics.WinUI3.Views;
using BetterLyrics.WinUI3.Widget;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using Serilog;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Vanara.PInvoke;
using Windows.ApplicationModel.Activation;
using Windows.Foundation;
using Windows.Storage;
using WinRT;

namespace BetterLyrics.WinUI3;

public class Program
{
    private static ILogger<Program>? _logger;

    private static ServiceProvider? _serviceProvider;

    private static HEVENT? redirectEventHandle;

    [STAThread]
    private static int Main(string[] args)
    {
        ComWrappersSupport.InitializeComWrappers();

        // The Windows widgets host activates the app as an out-of-process COM server with -Embedding.
        // That instance must only expose the widget provider and never start the UI or singleton redirection.
        if (IsWidgetProviderActivation(args))
        {
            return WidgetProviderHost.Run();
        }

        UiTestSession.Initialize(args);
        var isRedirect = DecideRedirection();

        if (!isRedirect)
        {
            Application.Start(p =>
            {
                var context = new DispatcherQueueSynchronizationContext(
                    DispatcherQueue.GetForCurrentThread());
                SynchronizationContext.SetSynchronizationContext(context);

                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

                PathHelper.EnsureDirectories();

                ConfigureServices();

                _logger = Ioc.Default.GetRequiredService<ILogger<Program>>();

                _logger.LogInformation(
                    "BetterLyrics starting. Version: {Version}; log level: {LogLevel}; process id: {ProcessId}.",
                    MetadataHelper.AppVersion, AppLogging.MinimumLevel, Environment.ProcessId);

                _ = new App();

                var args = AppInstance.GetCurrent().GetActivatedEventArgs();
                HandleActivation(args, true);
            });

            // 正常关闭（非 ExitApp 路径）时释放容器；DisposeServices 可重复调用
            DisposeServices();
        }

        return 0;
    }

    private static bool IsWidgetProviderActivation(string[] args)
    {
        foreach (var arg in args)
        {
            if (arg.Equals("-Embedding", StringComparison.OrdinalIgnoreCase) ||
                arg.Equals("/Embedding", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool DecideRedirection()
    {
        var isRedirect = false;
        var args = AppInstance.GetCurrent().GetActivatedEventArgs();
        var kind = args.Kind;

        // Run the UI test host as an independent instance so it does not get
        // redirected into a user instance that cannot accept test arguments.
        var instanceKey = UiTestSession.IsEnabled
            ? $"BetterLyrics.UiTest.{Environment.ProcessId}"
            : "MySingleInstanceApp";

        var keyInstance = AppInstance.FindOrRegisterForKey(instanceKey);

        if (keyInstance.IsCurrent)
        {
            keyInstance.Activated += OnActivated;
        }
        else
        {
            isRedirect = true;
            RedirectActivationTo(args, keyInstance);
        }

        return isRedirect;
    }

    private static void OnActivated(object? sender, AppActivationArguments args)
    {
        var appUiThreadProvider = Ioc.Default.GetRequiredService<IAppUIThreadProvider>();
        appUiThreadProvider.Execute(() =>
        {
            HandleActivation(args);
        });
    }

    private static void HandleActivation(AppActivationArguments args, bool init = false)
    {
        var kind = args.Kind;
        _logger?.LogDebug("Activation received. Kind: {Kind}; initial: {IsInitial}.", kind, init);

        if (kind == ExtendedActivationKind.File)
        {
            _ = HandleFileActivationAsync(args);
        }
        else if (kind == ExtendedActivationKind.Protocol)
        {
            _ = HandleProtocolActivationAsync(args);
        }
        else if (kind == ExtendedActivationKind.Launch && !init)
        {
            _logger?.LogDebug("App launched by the user without a specific activation target.");
        }
        else if (!init)
        {
            var windowManagerProvider = Ioc.Default.GetRequiredService<IWindowManagerProvider>();
            windowManagerProvider.OpenOrShowWindow<LyricsWindowSwitchWindow>();
        }
    }

    private static async Task HandleFileActivationAsync(AppActivationArguments args)
    {
        if (args.Data is IFileActivatedEventArgs fileArgs)
        {
            var item = fileArgs.Files.FirstOrDefault();
            if (item is StorageFile file)
            {
                _logger?.LogInformation("App activated via file: {Path}", file.Path);

                var windowManagerProvider = Ioc.Default.GetRequiredService<IWindowManagerProvider>();

                if (Path.GetExtension(file.Path).Equals(ModeBundleHelper.FileExtension, StringComparison.OrdinalIgnoreCase))
                {
                    var settingsWindow = windowManagerProvider.OpenOrShowWindow<SettingsWindow>();
                    await settingsWindow.NavigateToSettingAsync(new SettingSearchItem
                    {
                        Section = SettingsSection.LyricsWindowMgr
                    });
                    WeakReferenceMessenger.Default.Send(new LyricsWindowImportRequestedMessage(file.Path));
                    return;
                }

                windowManagerProvider.OpenOrShowWindow<SettingsWindow>();

                var pluginManagerControlViewModel = Ioc.Default.GetRequiredService<PluginManagerControlViewModel>();
                await pluginManagerControlViewModel.InstallPluginAsync(file.Path);
            }
            else
            {
                _logger?.LogWarning("File activation ignored: only storage files are supported.");
            }
        }
    }

    private static async Task HandleProtocolActivationAsync(AppActivationArguments args)
    {
        var windowManagerProvider = Ioc.Default.GetRequiredService<IWindowManagerProvider>();

        if (args.Data is IProtocolActivatedEventArgs protocolArgs)
        {
            _logger?.LogDebug("Protocol activation received: {Uri}.", protocolArgs.Uri);

            if (protocolArgs.Uri.Host == "settings")
            {
                var segments = protocolArgs.Uri.Segments.Select(s => s.Trim('/')).Where(s => !string.IsNullOrEmpty(s)).ToArray();
                if (segments.Length > 0 && Enum.TryParse<SettingsSection>(segments[0], true, out var section))
                {
                    var settingsWindow = windowManagerProvider.OpenOrShowWindow<SettingsWindow>();
                    var searchItem = new SettingSearchItem { Section = section };

                    string? subsectionString = segments.Length > 1 ? segments[1] : null;
                    string? param = segments.Length > 2 ? segments[2] : null;

                    // Support both Tag/Param and Param/Tag formats
                    if (segments.Length > 2 && !TryParseSettingsSubsection(subsectionString, out _) && TryParseSettingsSubsection(param, out _))
                    {
                        (subsectionString, param) = (param, subsectionString);
                    }

                    if (!string.IsNullOrEmpty(subsectionString) && TryParseSettingsSubsection(subsectionString, out var subsection))
                    {
                        searchItem.Subsection = subsection;
                        searchItem.TargetParameter = param;

                        // Parse guid if possible
                        if (!string.IsNullOrEmpty(param) && Guid.TryParse(param, out var guidParam))
                        {
                            searchItem.TargetParameter = guidParam;
                        }

                        if (segments.Length > 3 && Enum.TryParse<PlaybackSourceConfigPage>(segments[3], true, out var configPage))
                        {
                            searchItem.TargetPage = configPage;
                        }
                    }

                    await settingsWindow.NavigateToSettingAsync(searchItem);
                }
            }
            else if (protocolArgs.Uri.Host == "lyrics")
            {
                var segments = protocolArgs.Uri.Segments
                    .Select(s => s.Trim('/'))
                    .Where(s => !string.IsNullOrEmpty(s))
                    .ToArray();

                var targetSegment = segments.FirstOrDefault();
                if (targetSegment == "card")
                {
                    windowManagerProvider.OpenOrShowWindow<LyricsShareWindow>();
                }
                else if (targetSegment == "search")
                {
                    windowManagerProvider.OpenOrShowWindow<LyricsSearchWindow>();

                    // CopySearchLink writes "…/lyrics/search/title=…&artist=…", while
                    // "…/lyrics/search?title=…" is also accepted.
                    var parameterString = string.Join("&", segments.Skip(1));
                    var query = protocolArgs.Uri.Query.TrimStart('?');
                    if (!string.IsNullOrEmpty(query))
                    {
                        parameterString = string.IsNullOrEmpty(parameterString) ? query : $"{parameterString}&{query}";
                    }

                    var title = "";
                    var artist = "";
                    var album = "";
                    if (!string.IsNullOrEmpty(parameterString))
                    {
                        var decoder = new WwwFormUrlDecoder(parameterString);
                        title = decoder.FirstOrDefault(p => p.Name == "title")?.Value ?? "";
                        artist = decoder.FirstOrDefault(p => p.Name == "artist")?.Value ?? "";
                        album = decoder.FirstOrDefault(p => p.Name == "album")?.Value ?? "";
                    }

                    var lyricsSearchControlViewModel =
                        Ioc.Default.GetRequiredService<LyricsSearchControlViewModel>();
                    await lyricsSearchControlViewModel.ApplySearchLinkAsync(title, artist, album);
                }
            }
            else if (protocolArgs.Uri.Host == "player")
            {
                windowManagerProvider.OpenOrShowWindow<MusicGalleryWindow>();
            }
            else if (protocolArgs.Uri.Host == "stats")
            {
                windowManagerProvider.OpenOrShowWindow<StatsDashboardWindow>();
            }
        }
    }

    private static void ConfigureServices()
    {
        AppLogging.Initialize();

        Log.Information("Logging initialized. File: {LogFile}; minimum level: {MinimumLevel}.", PathHelper.LogFilePattern, AppLogging.MinimumLevel);

        var services = new ServiceCollection()
            // HTTP Client
            .AddHttpClient()
            .ConfigureHttpClientDefaults(builder => builder.ConfigurePrimaryHttpMessageHandler(() =>
                new SocketsHttpHandler
                {
                    PooledConnectionLifetime = TimeSpan.FromMinutes(5)
                }))

            // 数据库服务和迁移
            .AddSingleton<IDatabaseService, DatabaseService>()
            .AddSingleton<IDatabaseMigrationService, DatabaseMigrationService>()
            .AddSingleton<IPlayHistoryService, PlayHistoryService>()
            .AddSingleton<IFileSystemService, FileSystemService>()
            .AddSingleton<ISongSearchMapService, SongSearchMapService>()
            .AddSingleton<IDeferredPersistenceService>(sp => sp.GetRequiredService<ISongSearchMapService>())
            .AddSingleton<ILyricsOffsetService, LyricsOffsetService>()
            .AddSingleton<IDeferredPersistenceService>(sp => sp.GetRequiredService<ILyricsOffsetService>())
            .AddSingleton<IPlaybackStateService, PlaybackStateService>()

            // 日志
            .AddLogging(loggingBuilder =>
            {
                loggingBuilder.ClearProviders();
                loggingBuilder.AddSerilog();
            })

            // Services
            .AddSingleton<ISettingsService, SettingsService>()
            .AddSingleton<IDeferredPersistenceService>(sp => sp.GetRequiredService<ISettingsService>())
            .AddSingleton<ISmtcService, SmtcService>()
            .AddSingleton<IGsmtcService, GsmtcService>()
            .AddSingleton<IBuiltInGsmtcService, BuiltInGsmtcService>()
            .AddSingleton<IAlbumArtSearchService, AlbumArtSearchService>()
            .AddSingleton<IArtistImageService, ArtistImageService>()
            .AddSingleton<ILyricsSearchService, LyricsSearchService>()
            .AddSingleton<ITranslationService, TranslationService>()
            .AddSingleton<ITransliterationService, TransliterationService>()
            .AddSingleton<ILyricsPostProcessService, LyricsPostProcessService>()
            .AddSingleton<ILastFmService, LastFmService>()
            .AddSingleton<IListenBrainzService, ListenBrainzService>()
            .AddSingleton<IDiscordService, DiscordService>()
            .AddSingleton<ILocalizationService, LocalizationService>()
            .AddSingleton<ILyricsCacheService, LyricsCacheService>()
            .AddSingleton<IPluginService, PluginService>()
            .AddSingleton<IFileWatchService, FileWatchService>()
            .AddSingleton<IAppUpdateService, AppUpdateService>()
            .AddSingleton<INavigationService, NavigationService>()
            .AddSingleton<IAppLifecycleService, AppLifecycleService>()
            .AddSingleton<IAudioMixerService, AudioMixerService>()
            .AddSingleton<ISpectrumCaptureService, SpectrumCaptureService>()
            .AddSingleton<IGlobalShortcutService, GlobalShortcutService>()
            .AddSingleton<IScreenKeeperService, ScreenKeeperService>()
            .AddSingleton<IMonitorBindingService, MonitorBindingService>()
            .AddSingleton<IWallpaperEngineService, WallpaperEngineService>()
            .AddSingleton<ILyricsWindowVisibilityService, LyricsWindowVisibilityService>()
            .AddSingleton<ILyricsWindowRecordingService, LyricsWindowRecordingService>()
            .AddSingleton<ILyricsWindowScreenshotService, LyricsWindowScreenshotService>()
            .AddSingleton<IWallpaperEngineLyricsWindowService, WallpaperEngineLyricsWindowService>()
            .AddSingleton<IWidgetLiveStateService, WidgetLiveStateService>()

            // Providers
            .AddSingleton<IPasswordVaultProvider, PasswordVaultProvider>()
            .AddSingleton<IPlatformProvider, PlatformProvider>()
            .AddSingleton<IStringConverterProvider, StringConverterProvider>()
            .AddSingleton<ISystemUIProvider, SystemUIProvider>()
            .AddSingleton<ISystemDiagnosticsProvider, SystemDiagnosticsProvider>()
            .AddSingleton<IUniversalMemoryReaderProvider, UniversalMemoryReaderProvider>()
            .AddSingleton<IAppUIThreadProvider, AppUIThreadProvider>()
            .AddSingleton<IGlobalToastProvider, GlobalToastProvider>()
            .AddSingleton<IConfirmDialogProvider, ConfirmDialogProvider>()
            .AddSingleton<INowPlayingToastProvider, NowPlayingToastProvider>()
            .AddSingleton<INowPlayingNotificationService, NowPlayingNotificationService>()
            .AddSingleton<IWindowManagerProvider, WindowManagerProvider>()
            .AddSingleton<IAddMediaSourceDialogProvider, MediaSourceDialogProvider>()
            .AddSingleton<ILastFmDialogProvider, LastFmDialogProvider>()
            .AddSingleton<IAssetReaderProvider, AssetReaderProvider>()
            .AddSingleton<IMediaManagerProvider, MediaManagerProvider>()
            .AddSingleton<ILauncherProvider, LauncherProvider>()
            .AddSingleton<IFilePickerProvider, FilePickerProvider>()
            .AddSingleton<IProgramProvider, ProgramProvider>()
            .AddSingleton<IMonitorProvider, MonitorProvider>()
            .AddTransient<ISpoutTextureProvider, SpoutTextureProvider>()
            .AddTransient<INdiOutputProvider, NdiOutputProvider>()
            .AddSingleton<ITaskbarThumbnailProvider, TaskbarThumbnailProvider>()
            .AddSingleton<IGlobalShortcutProvider, GlobalShortcutProvider>()

            // ViewModels
            // 应用级单例：需要被视图之外的代码解析，或在窗口重建后保留状态
            .AddSingleton<SettingsPageViewModel>()
            .AddSingleton<MusicGalleryPageViewModel>()
            .AddSingleton<LyricsSearchControlViewModel>()
            .AddSingleton<SystemTrayViewModel>()

            // 视图级实例：每个 Window/Page/Control 生命周期内独立，随视图创建与释放
            .AddTransient<AppSettingsControlViewModel>()
            .AddTransient<PlaybackSettingsControlViewModel>()
            .AddTransient<MediaSettingsControlViewModel>()
            .AddTransient<LyricsWindowManagerControlViewModel>()
            .AddTransient<WindowSettingsControlViewModel>()
            .AddTransient<LyricsWindowSwitchControlViewModel>()
            .AddTransient<LyricsWindowSwitchWindowViewModel>()
            .AddTransient<AboutControlViewModel>()
            .AddTransient<StatsDashboardControlViewModel>()
            .AddTransient<PlayQueueViewModel>()
            .AddTransient<PluginManagerControlViewModel>()
            .AddTransient<LyricsSharePageViewModel>()
            .AddTransient<MusicGalleryWindowViewModel>()
            .AddTransient<NowPlayingPageViewModel>()
            .AddTransient<NowPlayingBarViewModel>();

        _serviceProvider = services.BuildServiceProvider();
        Ioc.Default.ConfigureServices(_serviceProvider);

        var settingsService = _serviceProvider.GetRequiredService<ISettingsService>();
        AppLogging.ApplyLogLevel(settingsService.AppSettings.AdvancedSettings.WriteDebugLogs);
    }

    /// <summary>
    /// 释放 Ioc 容器及其持有的单例资源（数据库、文件监视器、全局快捷键、托盘等）。
    /// </summary>
    public static void DisposeServices()
    {
        var serviceProvider = _serviceProvider;
        _serviceProvider = null;

        try
        {
            if (serviceProvider != null)
            {
                foreach (var persistenceService in serviceProvider.GetServices<IDeferredPersistenceService>())
                {
                    persistenceService.Flush();
                }
            }
        }
        catch
        {
        }

        serviceProvider?.Dispose();
        AppLogging.Shutdown();
    }

    // Do the redirection on another thread, and use a non-blocking
    // wait method to wait for the redirection to complete.
    public static void RedirectActivationTo(AppActivationArguments args, AppInstance keyInstance)
    {
        redirectEventHandle = Kernel32.CreateEvent(null, true, false, null);
        _ = Task.Run(() =>
        {
            keyInstance.RedirectActivationToAsync(args).AsTask().Wait();
            Kernel32.SetEvent(redirectEventHandle.Value);
        });

        _ = Ole32.CoWaitForMultipleObjects(
            Ole32.CWMO_FLAGS.CWMO_DEFAULT, uint.MaxValue, 1,
            [redirectEventHandle.Value.DangerousGetHandle()], out var handleIndex);

        // Bring the window to the foreground
        var process = Process.GetProcessById((int)keyInstance.ProcessId);
        _ = User32.SetForegroundWindow(process.MainWindowHandle);
    }

    private static bool TryParseSettingsSubsection(string? value, out Enum? parsedSubsection)
    {
        if (value == null) { parsedSubsection = null; return false; }
        if (Enum.TryParse<AppSettingsSection>(value, true, out var appSubsection)) { parsedSubsection = appSubsection; return true; }
        if (Enum.TryParse<PlaybackLibSettingsSection>(value, true, out var playSubsection)) { parsedSubsection = playSubsection; return true; }
        if (Enum.TryParse<LyricsWindowManagerSettingsSection>(value, true, out var mgrSubsection)) { parsedSubsection = mgrSubsection; return true; }
        parsedSubsection = null;
        return false;
    }
}