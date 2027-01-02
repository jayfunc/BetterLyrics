using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Models.Settings;
using BetterLyrics.Sdk.Interfaces.Plugins;
using BetterLyrics.WinUI3.Helpers;
using BetterLyrics.WinUI3.UITest;
using BetterLyrics.WinUI3.Views;
using CommunityToolkit.Mvvm.DependencyInjection;
using LiteDB;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using WinUIEx;
using UnhandledExceptionEventArgs = Microsoft.UI.Xaml.UnhandledExceptionEventArgs;

namespace BetterLyrics.WinUI3;

public partial class App : Application
{
    private readonly ILogger<App> _logger;
    private SimpleSplashScreen? _splashScreen;
    private Window? m_window;
    private static int _unhandledExceptionToastShown;

    public App()
    {
        InitializeComponent();

        ATL.Settings.NullAbsentValues = true;
        BsonMapper.Global.EmptyStringToNull = false;

        _logger = Ioc.Default.GetRequiredService<ILogger<App>>();

        _logger.LogInformation("App started");

        try
        {
            var xamlAssemblyPath = typeof(Microsoft.UI.Xaml.Application).Assembly.Location;
            _logger.LogInformation("WinUI runtime: {FileVersion} ({Path})",
                System.Diagnostics.FileVersionInfo.GetVersionInfo(xamlAssemblyPath).FileVersion,
                xamlAssemblyPath);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to log the WinUI runtime version.");
        }

        // 注册全局异常捕获
        UnhandledException += App_UnhandledException;
        AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
        AppDomain.CurrentDomain.FirstChanceException += CurrentDomain_FirstChanceException;
        TaskScheduler.UnobservedTaskException += TaskScheduler_UnobservedTaskException;
    }

    public new static App Current => (App)Application.Current;

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            // 应用增强动效/全局字体设置项
            var settingsService = Ioc.Default.GetRequiredService<ISettingsService>();
            _logger.LogDebug("Applying global appearance settings. Animations: {Animations}; font: {FontFamily}.",
                settingsService.AppSettings.GeneralSettings.EnhanceControlInteractiveAnimations,
                settingsService.AppSettings.GeneralSettings.GlobalFontFamily);
            UpdateGlobalStyles(settingsService.AppSettings.GeneralSettings.EnhanceControlInteractiveAnimations);
            UpdateGlobalFontFamily(settingsService.AppSettings.GeneralSettings.GlobalFontFamily);

            var windowManagerProvider = Ioc.Default.GetRequiredService<IWindowManagerProvider>();
            var appUiThreadProvider = Ioc.Default.GetRequiredService<IAppUIThreadProvider>();

            // 初始化 IAppUIThreadProvider
            m_window = windowManagerProvider.OpenOrShowWindow<SystemTrayWindow>();
            appUiThreadProvider.Initialize(m_window.DispatcherQueue);

            if (!UiTestSession.IsEnabled && settingsService.AppSettings.GeneralSettings.ShowSplashScreen)
            {
                _splashScreen = SimpleSplashScreen.ShowDefaultSplashScreen();
            }

            var globalToastProvider = Ioc.Default.GetRequiredService<IGlobalToastProvider>();
            globalToastProvider.Initialize();

            // 初始化 IScreenKeeperService
            _ = Ioc.Default.GetRequiredService<IScreenKeeperService>();

            // 初始化 IMonitorBindingService：把旧版保存的 \\.\DISPLAYn 迁移为稳定的显示器 device path
            _ = Ioc.Default.GetRequiredService<IMonitorBindingService>();

            _ = LaunchAsync();
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "OnLaunched: ");
            System.Windows.Forms.MessageBox.Show(ex.Message, "OnLaunched: Fatal error", System.Windows.Forms.MessageBoxButtons.OK, System.Windows.Forms.MessageBoxIcon.Error);
            Environment.Exit(1);
        }
    }

    private async Task LaunchAsync()
    {
        try
        {
            await InitAppServicesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "LaunchAsync: ");
            System.Windows.Forms.MessageBox.Show(ex.Message, "LaunchAsync: Fatal error", System.Windows.Forms.MessageBoxButtons.OK, System.Windows.Forms.MessageBoxIcon.Error);
            Environment.Exit(1);
        }
        finally
        {
            _splashScreen?.Dispose();
            HandleNormalLaunch();
        }
    }

    private void HandleNormalLaunch()
    {
        try
        {
            if (UiTestSession.IsEnabled)
            {
                _ = WindowGcTestRunner.RunAsync();
                return;
            }

            var settingsService = Ioc.Default.GetRequiredService<ISettingsService>();
            var windowManagerProvider = Ioc.Default.GetRequiredService<IWindowManagerProvider>();
            var wallpaperEngineService = Ioc.Default.GetRequiredService<IWallpaperEngineService>();
            var monitorProvider = Ioc.Default.GetRequiredService<IMonitorProvider>();
            var activeWallpaperProjectPaths = wallpaperEngineService.GetActiveWallpaperProjectPaths();

            // 初始化歌词切换窗口
            _ = windowManagerProvider.OpenOrShowWindow<LyricsWindowSwitchWindow>();

            // 自动打开歌词窗口逻辑
            if (settingsService.AppSettings.GeneralSettings.AutoStartLyricsWindow)
            {
                var defaultStatus = settingsService.AppSettings.WindowBoundsRecords.Where(x => x.IsDefault);
                if (defaultStatus != null)
                {
                    foreach (var item in defaultStatus)
                    {
                        // 已绑定其他壁纸的窗口由 Wallpaper Engine 联动服务决定是否显示
                        if (IsBoundToInactiveWallpaper(item, activeWallpaperProjectPaths))
                        {
                            continue;
                        }

                        // 绑定显示器当前不可用时不要自动打开，否则窗口只会落到错误的屏幕上。
                        // 用户可在歌词窗口切换器中看到提示并先改绑显示器。
                        if ((!string.IsNullOrEmpty(item.MonitorDeviceName) ||
                             !string.IsNullOrEmpty(item.MonitorDevicePath)) &&
                            !monitorProvider.IsMonitorConnected(item.MonitorDevicePath, item.MonitorEdid,
                                item.MonitorDeviceName))
                        {
                            _logger.LogInformation(
                                "Skipped auto-opening lyrics window \"{Name}\": bound monitor is unavailable.",
                                item.Name);
                            continue;
                        }

                        windowManagerProvider.OpenOrShowWindow<NowPlayingWindow>(item);
                        if (!settingsService.AppSettings.GeneralSettings.MultiNowPlayingWindowMode)
                        {
                            break;
                        }
                    }
                }
            }

            // 根据当前 Wallpaper Engine 壁纸同步已绑定窗口
            Ioc.Default.GetRequiredService<IWallpaperEngineLyricsWindowService>().Initialize();

            // 自动打开音乐库逻辑
            if (settingsService.AppSettings.MusicGallerySettings.AutoOpen)
            {
                windowManagerProvider.OpenOrShowWindow<MusicGalleryWindow>();
            }

            // 首次启动时显示使用引导
            if (!settingsService.AppSettings.GeneralSettings.HasCompletedOnboarding)
            {
                windowManagerProvider.OpenOrShowWindow(WindowType.GuideWindow);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "HandleNormalLaunch: ");
            System.Windows.Forms.MessageBox.Show(ex.Message, "HandleNormalLaunch: Fatal error", System.Windows.Forms.MessageBoxButtons.OK, System.Windows.Forms.MessageBoxIcon.Error);
            Environment.Exit(1);
        }
    }

    private static bool IsBoundToInactiveWallpaper(LyricsWindowStatus status,
        IReadOnlySet<string>? activeWallpaperProjectPaths)
    {
        if (activeWallpaperProjectPaths == null || string.IsNullOrWhiteSpace(status.WallpaperEngineBindingPath))
        {
            return false;
        }

        var bindingPath = status.WallpaperEngineBindingPath.Replace('/', '\\');
        return !activeWallpaperProjectPaths.Contains(bindingPath);
    }

    private static async Task InitAppServicesAsync()
    {
        var settingsService = Ioc.Default.GetRequiredService<ISettingsService>();

        // 迁移逻辑
        var migrationService = Ioc.Default.GetRequiredService<IDatabaseMigrationService>();
        await migrationService.MigrateAllAsync();

        // 后台清理过期缓存
        _ = Task.Run(async () =>
        {
            try
            {
                await Ioc.Default.GetRequiredService<ILyricsCacheService>().PruneAsync();
                var prunedAlbumArt = CacheMaintenanceHelper.PruneAlbumArtCaches();
                if (prunedAlbumArt > 0)
                {
                    Ioc.Default.GetRequiredService<ILogger<App>>().LogInformation(
                        "Pruned {Count} expired album art cache files.", prunedAlbumArt);
                }

                var prunedArtistImages = CacheMaintenanceHelper.PruneArtistImageCaches();
                if (prunedArtistImages > 0)
                {
                    Ioc.Default.GetRequiredService<ILogger<App>>().LogInformation(
                        "Pruned {Count} expired artist image cache files.", prunedArtistImages);
                }
            }
            catch (Exception ex)
            {
                Ioc.Default.GetRequiredService<ILogger<App>>().LogWarning(ex, "Failed to prune caches.");
            }
        });

        var songSearchMapService = Ioc.Default.GetRequiredService<ISongSearchMapService>();
        var obsoleteSongSearchMap = settingsService.AppSettings.MappedSongSearchQueries;
        if (obsoleteSongSearchMap.Count > 0)
        {
            foreach (var item in obsoleteSongSearchMap)
            {
                await songSearchMapService.SaveMappingAsync(item);
            }

            songSearchMapService.Flush();
            obsoleteSongSearchMap.Clear();
        }

        // 启动后台扫描
        var fileSystemService = Ioc.Default.GetRequiredService<IFileSystemService>();
        foreach (var item in settingsService.AppSettings.LocalMediaFolders)
        {
            _ = Task.Run(async () => await fileSystemService.ScanMediaFolderAsync(item, token: CancellationToken.None));
        }

        fileSystemService.StartAllFolderTimers();

        // 实时扫描
        _ = Ioc.Default.GetRequiredService<IFileWatchService>();

        // 加载插件
        var pluginService = Ioc.Default.GetRequiredService<IPluginService>();
        await pluginService.LoadPluginsAsync();

        // 确保播放源配置内歌词源与插件保持最新
        EnsureLyricsSearchProvidersInfo();

        // 启动周期更新检测
        var appUpdateService = Ioc.Default.GetRequiredService<IAppUpdateService>();
        appUpdateService.StartDailyCheck();

        // 启动切歌通知服务
        var nowPlayingNotificationService = Ioc.Default.GetRequiredService<INowPlayingNotificationService>();
        nowPlayingNotificationService.Initialize();

        // 向 Windows 小组件提供程序进程发布当前播放状态
        Ioc.Default.GetRequiredService<IWidgetLiveStateService>().Initialize();

        // 启动全局快捷键服务
        _ = Ioc.Default.GetRequiredService<IGlobalShortcutService>();

        // 初始化 Wallpaper Engine 联动所需的配置读取
        await Ioc.Default.GetRequiredService<IWallpaperEngineService>().InitializeAsync();

        Ioc.Default.GetRequiredService<ILogger<App>>().LogInformation(
            "Application services initialized. Media folders: {FolderCount}; plugins: {PluginCount}.",
            settingsService.AppSettings.LocalMediaFolders.Count,
            settingsService.AppSettings.PluginsInfo.Count);

        LogInjectedModules();
    }

    private static void LogInjectedModules()
    {
        var modules = InjectedModuleDetector.Detect();
        if (modules is { Count: > 0 })
        {
            Ioc.Default.GetRequiredService<ILogger<App>>().LogWarning(
                "Third-party hook modules loaded in process: {Modules}",
                string.Join("; ", modules.Select(x => $"{x.Name} ({x.Path})")));
        }
    }

    private static void EnsureLyricsSearchProvidersInfo()
    {
        var settingsService = Ioc.Default.GetRequiredService<ISettingsService>();
        var pluginService = Ioc.Default.GetRequiredService<IPluginService>();

        var validPluginData = settingsService.AppSettings.PluginsInfo
            .Where(x => x.Plugin is ILyricsSource)
            .Select(p => new
            {
                Id = pluginService.GetPluginHashedId(p.Id)
            })
            .ToList();

        var validPluginIds = validPluginData.Select(x => x.Id).ToHashSet();

        foreach (var providerInfo in settingsService.AppSettings.MediaSourceProvidersInfo)
        {
            var targetList = providerInfo.LyricsSearchProvidersInfo;

            var itemsToRemove = targetList
                .Where(item => (int)item.Provider >= 1000 && !validPluginIds.Contains((int)item.Provider))
                .ToList();

            foreach (var item in itemsToRemove)
            {
                targetList.Remove(item);
            }

            var existingIds = targetList.Select(x => (int)x.Provider).ToHashSet();

            foreach (var plugin in validPluginData)
            {
                if (!existingIds.Contains(plugin.Id))
                {
                    targetList.Add(new LyricsSearchProviderInfo
                    {
                        Provider = (LyricsProvider)plugin.Id,
                        IsEnabled = true
                    });
                }
            }
        }
    }

    private static void UpdateGlobalStyles(bool useCustom)
    {
        var mergedDicts = Application.Current.Resources.MergedDictionaries;

        var fluentDict = mergedDicts.FirstOrDefault(d =>
            d.Source != null && d.Source.OriginalString.Contains("FluentStyles.xaml"));
        var defaultDict = mergedDicts.FirstOrDefault(d =>
            d.Source != null && d.Source.OriginalString.Contains("DefaultStyles.xaml"));

        if (useCustom)
        {
            if (fluentDict == null)
            {
                mergedDicts.Add(new ResourceDictionary
                { Source = new Uri("ms-appx:///Themes/FluentStyles.xaml") });
            }

            if (defaultDict != null)
            {
                mergedDicts.Remove(defaultDict);
            }
        }
        else
        {
            if (defaultDict == null)
            {
                mergedDicts.Add(new ResourceDictionary
                { Source = new Uri("ms-appx:///Themes/DefaultStyles.xaml") });
            }

            if (fluentDict != null)
            {
                mergedDicts.Remove(fluentDict);
            }
        }
    }

    private static void UpdateGlobalFontFamily(string fontFamily)
    {
        FontFamily targetFontFamily = FontFamily.XamlAutoFontFamily;
        if (!string.IsNullOrEmpty(fontFamily))
        {
            targetFontFamily = new FontFamily(fontFamily);
        }
        Application.Current.Resources["ContentControlThemeFontFamily"] = targetFontFamily;
        Application.Current.Resources["MTCMediaFontFamily"] = targetFontFamily;
        Application.Current.Resources["PivotHeaderItemFontFamily"] = targetFontFamily;
        Application.Current.Resources["PivotTitleFontFamily"] = targetFontFamily;
        Application.Current.Resources["KeyTipFontFamily"] = targetFontFamily;
    }

    private void App_UnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        _logger.LogError(e.Exception, "App_UnhandledException");
        e.Handled = true;
        ShowUnhandledExceptionToast();
    }

    private static void ShowUnhandledExceptionToast()
    {
        if (Interlocked.Exchange(ref _unhandledExceptionToastShown, 1) == 1)
        {
            return;
        }

        try
        {
            var localizationService = Ioc.Default.GetService<ILocalizationService>();
            var toastProvider = Ioc.Default.GetService<IGlobalToastProvider>();
            if (localizationService == null || toastProvider == null)
            {
                return;
            }

            toastProvider.Show("UnhandledExceptionToastTitle",
                localizationService.GetLocalizedString("UnhandledExceptionToastMessage"),
                MessageSeverity.Warning, TimeSpan.FromSeconds(6));
        }
        catch
        {
            // 诊断提示失败不应影响应用继续运行
        }
    }

    private void CurrentDomain_FirstChanceException(object? sender,
        FirstChanceExceptionEventArgs e)
    {
        // FirstChance 异常非常多（比如内部 try-catch 也会触发），通常建议只在 Debug 模式记录，或者过滤特定类型
        // _logger.LogError(e.Exception, "CurrentDomain_FirstChanceException"); 
    }

    private void CurrentDomain_UnhandledException(object sender, System.UnhandledExceptionEventArgs e)
    {
        _logger.LogError(e.ExceptionObject.ToString(), "CurrentDomain_UnhandledException");
    }

    private void TaskScheduler_UnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        _logger.LogError(e.Exception, "TaskScheduler_UnobservedTaskException");
    }
}