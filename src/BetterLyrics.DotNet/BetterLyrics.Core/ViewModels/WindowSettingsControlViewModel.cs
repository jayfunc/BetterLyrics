using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Interfaces.ViewModels;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Settings;
using BetterLyrics.Core.Models.WallpaperEngine;
using CommunityToolkit.Mvvm.ComponentModel;
using System.Collections.ObjectModel;
using System.ComponentModel;

namespace BetterLyrics.Core.ViewModels;

/// <summary>
/// Transient ViewModel
/// </summary>
public partial class WindowSettingsControlViewModel : ObservableObject, ITransientViewModel
{
    private readonly ISettingsService _settingsService;
    private readonly IWallpaperEngineService _wallpaperEngineService;
    private readonly IMonitorProvider _monitorProvider;
    private readonly ILocalizationService _localizationService;
    private readonly IAppUIThreadProvider _appUiThreadProvider;

    private IReadOnlyList<WallpaperEngineWallpaper> _installedWallpapers = [];
    private bool _isLoadingWallpaperOptions;
    private bool _isAttached;
    private LyricsWindowStatus? _boundStatus;
    private bool _isStatusSubscribed;

    public WindowSettingsControlViewModel(ISettingsService settingsService,
        IWallpaperEngineService wallpaperEngineService, IMonitorProvider monitorProvider,
        ILocalizationService localizationService, IAppUIThreadProvider appUiThreadProvider)
    {
        _settingsService = settingsService;
        _wallpaperEngineService = wallpaperEngineService;
        _monitorProvider = monitorProvider;
        _localizationService = localizationService;
        _appUiThreadProvider = appUiThreadProvider;

        ReloadMonitors(force: false);
    }

    [ObservableProperty] public partial LyricsWindowStatus? LyricsWindowStatus { get; set; }

    [ObservableProperty] public partial bool IsManaged { get; set; }

    public ObservableCollection<MonitorOption> Monitors { get; } = [];

    public ObservableCollection<WallpaperEngineBindingOption> WallpaperOptions { get; } = [];

    [ObservableProperty] public partial WallpaperEngineBindingOption? SelectedWallpaperOption { get; set; }

    [ObservableProperty] public partial string StatusMessage { get; set; } = string.Empty;

    [ObservableProperty] public partial MessageSeverity StatusSeverity { get; set; } = MessageSeverity.Informational;

    [ObservableProperty] public partial string CurrentWallpaperNames { get; set; } = string.Empty;

    partial void OnSelectedWallpaperOptionChanged(WallpaperEngineBindingOption? value)
    {
        if (value == null || LyricsWindowStatus == null) return;

        if (PathEquals(value.ProjectPath, LyricsWindowStatus.WallpaperEngineBindingPath)) return;

        LyricsWindowStatus.WallpaperEngineBindingPath = value.ProjectPath ?? string.Empty;
        LyricsWindowStatus.WallpaperEngineBindingName =
            value.ProjectPath == null ? string.Empty : value.CopyName;
    }

    public void Attach()
    {
        if (_isAttached)
        {
            return;
        }

        _wallpaperEngineService.ActiveWallpaperChanged += WallpaperEngineService_ActiveWallpaperChanged;
        _monitorProvider.MonitorsChanged += MonitorProvider_MonitorsChanged;
        SubscribeStatus();
        _isAttached = true;
    }

    public void Detach()
    {
        if (!_isAttached)
        {
            return;
        }

        _wallpaperEngineService.ActiveWallpaperChanged -= WallpaperEngineService_ActiveWallpaperChanged;
        _monitorProvider.MonitorsChanged -= MonitorProvider_MonitorsChanged;
        UnsubscribeStatus();
        _isAttached = false;
    }

    /// <summary>
    /// 绑定窗口配置，并在管理中的窗口上加载或刷新壁纸选项。
    /// </summary>
    public void SetLyricsWindowStatus(LyricsWindowStatus? status)
    {
        UnsubscribeStatus();

        LyricsWindowStatus = status;
        _boundStatus = status;
        SubscribeStatus();

        IsManaged = status != null && _settingsService.AppSettings.WindowBoundsRecords.Contains(status);

        if (!IsManaged)
        {
            return;
        }

        if (WallpaperOptions.Count == 0)
        {
            _ = LoadWallpaperOptionsAsync();
        }
        else
        {
            RefreshSelectedWallpaper();
        }
    }

    private void SubscribeStatus()
    {
        if (_isStatusSubscribed || _boundStatus is null)
        {
            return;
        }

        _boundStatus.PropertyChanged += BoundStatus_PropertyChanged;
        _isStatusSubscribed = true;
    }

    private void UnsubscribeStatus()
    {
        if (!_isStatusSubscribed || _boundStatus is null)
        {
            return;
        }

        _boundStatus.PropertyChanged -= BoundStatus_PropertyChanged;
        _isStatusSubscribed = false;
    }

    private void BoundStatus_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(LyricsWindowStatus.MonitorDeviceName))
        {
            return;
        }

        var status = _boundStatus;
        if (status is null)
        {
            return;
        }

        // The combo box stores the GDI name because it is what the Win32 window APIs use.
        // Keep the persisted identity in sync with the selected monitor.
        var monitor = _monitorProvider.ResolveMonitor(null, null, status.MonitorDeviceName);
        if (monitor is null)
        {
            return;
        }

        if (!string.IsNullOrEmpty(monitor.DevicePath))
        {
            status.MonitorDevicePath = monitor.DevicePath;
        }

        if (!string.IsNullOrEmpty(monitor.EdidId))
        {
            status.MonitorEdid = monitor.EdidId;
        }

        status.MonitorBounds = _monitorProvider.GetMonitorRectFromDeviceName(monitor.GdiDeviceName);
    }

    public async Task InitializeAsync()
    {
        if (!IsManaged)
        {
            return;
        }

        if (WallpaperOptions.Count == 0)
        {
            await LoadWallpaperOptionsAsync();
        }
        else
        {
            UpdateWallpaperEngineStatus();
        }
    }

    public async Task LoadWallpaperOptionsAsync(bool forceRefresh = false)
    {
        if (!IsManaged || LyricsWindowStatus == null || _isLoadingWallpaperOptions)
        {
            return;
        }

        _isLoadingWallpaperOptions = true;
        try
        {
            _installedWallpapers = await _wallpaperEngineService.GetInstalledWallpapersAsync(forceRefresh);

            var status = LyricsWindowStatus;
            if (status == null)
            {
                return;
            }

            var notLinkedName = _localizationService.GetLocalizedString("WallpaperEngineNotLinked");
            var options = new List<WallpaperEngineBindingOption>
            {
                new()
                {
                    ProjectPath = null,
                    DisplayName = notLinkedName,
                    CopyName = notLinkedName
                }
            };

            options.AddRange(_installedWallpapers.Select(wallpaper => new WallpaperEngineBindingOption
            {
                ProjectPath = wallpaper.ProjectPath,
                DisplayName = wallpaper.DisplayName,
                CopyName = wallpaper.Title,
                PreviewImagePath = wallpaper.PreviewImagePath
            }));

            var currentPath = status.WallpaperEngineBindingPath;
            if (!string.IsNullOrWhiteSpace(currentPath) &&
                !options.Any(option => PathEquals(option.ProjectPath, currentPath)))
            {
                var name = string.IsNullOrWhiteSpace(status.WallpaperEngineBindingName)
                    ? GetFallbackWallpaperName(currentPath)
                    : status.WallpaperEngineBindingName;

                options.Add(new WallpaperEngineBindingOption
                {
                    ProjectPath = currentPath,
                    DisplayName =
                        $"{name} ({_localizationService.GetLocalizedString("WallpaperEngineMissing")})",
                    CopyName = name
                });
            }

            WallpaperOptions.Clear();
            foreach (var option in options)
            {
                WallpaperOptions.Add(option);
            }

            SelectedWallpaperOption = GetSelectedWallpaperOption(currentPath);

            UpdateWallpaperEngineStatus();
        }
        finally
        {
            _isLoadingWallpaperOptions = false;
        }
    }

    private void RefreshSelectedWallpaper()
    {
        if (LyricsWindowStatus == null || WallpaperOptions.Count == 0)
        {
            return;
        }

        SelectedWallpaperOption = GetSelectedWallpaperOption(LyricsWindowStatus.WallpaperEngineBindingPath);
    }

    private WallpaperEngineBindingOption GetSelectedWallpaperOption(string currentPath) =>
        WallpaperOptions.FirstOrDefault(option => PathEquals(option.ProjectPath, currentPath)) ??
        WallpaperOptions[0];

    private void WallpaperEngineService_ActiveWallpaperChanged(object? sender,
        WallpaperEngineActiveWallpaperChangedEventArgs e)
    {
        _appUiThreadProvider.Execute(UpdateWallpaperEngineStatus);
    }

    private void MonitorProvider_MonitorsChanged(object? sender, EventArgs e)
    {
        // 等待系统显示拓扑更新完成
        _ = Task.Run(async () =>
        {
            await Task.Delay(500);
            _appUiThreadProvider.Execute(() => ReloadMonitors(force: true));
        });
    }

    public void RefreshMonitors() => ReloadMonitors(force: true);

    private void ReloadMonitors(bool force)
    {
        // List every connected display, including ones that are currently disabled, so a window
        // can be bound to a display that is temporarily not part of the active desktop (for
        // example "PC screen only"); the binding takes effect when the display is enabled again.
        var monitors = force
            ? _monitorProvider.RefreshAllConnectedMonitors()
            : _monitorProvider.GetAllConnectedMonitors();

        // Avoid clearing the collection when nothing changed: clearing it makes the ComboBox
        // drop its selection even though the underlying binding is still valid.
        if (Monitors.Count == monitors.Count)
        {
            var isSame = true;
            for (var i = 0; i < monitors.Count; i++)
            {
                if (!string.Equals(Monitors[i].DevicePath, monitors[i].DevicePath,
                        StringComparison.OrdinalIgnoreCase) ||
                    Monitors[i].IsActive != monitors[i].IsActive)
                {
                    isSame = false;
                    break;
                }
            }

            if (isSame)
            {
                return;
            }
        }

        var inactiveBadge = _localizationService.GetLocalizedString("MonitorInactiveBadge");

        Monitors.Clear();
        foreach (var monitor in monitors)
        {
            var displayName = monitor.DisplayName;
            if (monitor.IsInactive && !string.IsNullOrWhiteSpace(inactiveBadge))
            {
                displayName = $"{displayName} ({inactiveBadge})";
            }

            Monitors.Add(new MonitorOption(monitor, displayName));
        }

        // Do not rewrite the binding here. A monitor can be temporarily unavailable (for
        // example when the user switches to "PC screen only"), and silently rebinding the
        // window to the first monitor would destroy the user's configuration.
    }

    private void UpdateWallpaperEngineStatus()
    {
        if (!_wallpaperEngineService.IsAvailable)
        {
            CurrentWallpaperNames = string.Empty;
            StatusMessage = _localizationService.GetLocalizedString("WallpaperEngineNotInstalled");
            StatusSeverity = MessageSeverity.Warning;
            return;
        }

        var activeProjectPaths = _wallpaperEngineService.GetActiveWallpaperProjectPaths();
        if (activeProjectPaths == null || activeProjectPaths.Count == 0)
        {
            CurrentWallpaperNames = string.Empty;
            StatusMessage = _localizationService.GetLocalizedString("WallpaperEngineNoActiveWallpaper");
            StatusSeverity = MessageSeverity.Warning;
            return;
        }

        var names = activeProjectPaths
            .Select(GetWallpaperName)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.CurrentCultureIgnoreCase);

        var listSeparator = _localizationService.GetLocalizedString("ListSeparator");
        CurrentWallpaperNames = string.Join(string.IsNullOrEmpty(listSeparator) ? ", " : listSeparator, names);

        var label = _localizationService.GetLocalizedString("WallpaperEngineCurrentWallpaper");
        StatusMessage = label.EndsWith('：')
            ? $"{label}{CurrentWallpaperNames}"
            : $"{label} {CurrentWallpaperNames}";
        StatusSeverity = MessageSeverity.Informational;
    }

    private string GetWallpaperName(string projectPath)
    {
        var installed = _installedWallpapers.FirstOrDefault(wallpaper => PathEquals(wallpaper.ProjectPath, projectPath));

        return installed?.Title ?? GetFallbackWallpaperName(projectPath);
    }

    private static string GetFallbackWallpaperName(string projectPath)
    {
        try
        {
            return Path.GetFileName(Path.GetDirectoryName(projectPath)) ?? projectPath;
        }
        catch
        {
            return projectPath;
        }
    }

    private static bool PathEquals(string? left, string? right)
    {
        if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right))
        {
            return string.IsNullOrWhiteSpace(left) && string.IsNullOrWhiteSpace(right);
        }

        return string.Equals(left.Replace('/', '\\'), right.Replace('/', '\\'), StringComparison.OrdinalIgnoreCase);
    }
}
