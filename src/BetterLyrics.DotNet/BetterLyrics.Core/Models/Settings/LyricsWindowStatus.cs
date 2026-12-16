using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Extensions;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Messages.LyricsWindow;
using BetterLyrics.Core.Models.Domain;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Messaging;
using System.ComponentModel;
using System.Text.Json.Serialization;

namespace BetterLyrics.Core.Models.Settings;

public partial class LyricsWindowStatus : ObservableObject, ICloneable
{
    private readonly IMonitorProvider _monitorProvider = Ioc.Default.GetRequiredService<IMonitorProvider>();

    public LyricsWindowStatus()
    {
        LyricsStyleSettings.PropertyChanged += LyricsStyleSettings_PropertyChanged;
        LyricsEffectSettings.PropertyChanged += LyricsEffectSettings_PropertyChanged;
        LyricsBackgroundSettings.PropertyChanged += LyricsBackgroundSettings_PropertyChanged;
        AlbumArtLayoutSettings.PropertyChanged += AlbumArtLayoutSettings_PropertyChanged;
        AlbumArtAreaEffectSettings.PropertyChanged += AlbumArtAreaEffectSettings_PropertyChanged;
        VisualStyleSettings.PropertyChanged += VisualStyleSettings_PropertyChanged;

        (MonitorDeviceName, MonitorBounds) = _monitorProvider.GetPrimaryMonitorInfo();
    }

    public LyricsWindowStatus(LyricsWindowMode mode) : this()
    {
        var localizationService = Ioc.Default.GetRequiredService<ILocalizationService>();

        switch (mode)
        {
            case LyricsWindowMode.Standard:
                InitStandardMode(localizationService);
                break;
            case LyricsWindowMode.Narrow:
                InitNarrowMode(localizationService);
                break;
            case LyricsWindowMode.Fullscreen:
                InitFullscreenMode(localizationService);
                break;
            case LyricsWindowMode.Desktop:
                InitDesktopMode(localizationService);
                break;
            case LyricsWindowMode.Docked:
                InitDockedMode(localizationService);
                break;
            case LyricsWindowMode.Taskbar:
                InitTaskbarMode(localizationService);
                break;
            case LyricsWindowMode.Wallpaper:
                InitWallpaperMode(localizationService);
                break;
        }
    }

    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    public Guid Id { get; set; } = Guid.NewGuid();

    [ObservableProperty] public partial bool IsDefault { get; set; } = false;

    /// <summary>
    /// Runtime GDI source name (for example <c>\\.\DISPLAY1</c>) resolved from
    /// <see cref="MonitorDevicePath"/> on the current display topology. Do not use it as the
    /// persisted identity.
    /// </summary>
    [ObservableProperty]
    public partial string MonitorDeviceName { get; set; } = string.Empty;

    /// <summary>
    /// Stable monitor device interface path persisted as the primary monitor binding.
    /// </summary>
    [ObservableProperty]
    public partial string MonitorDevicePath { get; set; } = string.Empty;

    /// <summary>
    /// EDID based monitor identity (manufacturer, product and serial number) used as a fallback
    /// when the device path changes.
    /// </summary>
    [ObservableProperty]
    public partial string MonitorEdid { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsWorkArea { get; set; } = false;

    [ObservableProperty]
    public partial bool IsAlwaysOnTop { get; set; } = false;

    [ObservableProperty]
    public partial bool IsAlwaysOnTopPolling { get; set; } = false;

    [ObservableProperty]
    public partial bool IsShownInSwitchers { get; set; } = true;

    [ObservableProperty]
    public partial bool IsWallpaper { get; set; } = false;

    /// <summary>
    /// project.json path of the Wallpaper Engine wallpaper this lyrics window is bound to.
    /// Empty means the window is not bound and is ignored by the wallpaper integration.
    /// </summary>
    [ObservableProperty]
    public partial string WallpaperEngineBindingPath { get; set; } = string.Empty;

    /// <summary>
    /// Cached display name of the bound wallpaper, used when it is no longer installed.
    /// </summary>
    [ObservableProperty]
    public partial string WallpaperEngineBindingName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsLocked { get; set; } = false;

    [ObservableProperty]
    public partial bool IsBorderlessWhenLocked { get; set; } = true;

    [ObservableProperty]
    public partial bool IsAlwaysHideUnlockButton { get; set; } = false;

    [ObservableProperty]
    public partial bool KeepNowPlayingBarInteractiveWhenLocked { get; set; } = false;

    [ObservableProperty]
    public partial bool IsTimelineLyricsPreviewEnabled { get; set; } = true;

    [ObservableProperty]
    public partial bool IsAlwaysHidePlayingBar { get; set; } = false;

    [ObservableProperty]
    public partial bool IsNowPlayingBarAutoAdaptive { get; set; } = true;

    [ObservableProperty]
    public partial bool NowPlayingBarShowTimeArea { get; set; } = true;

    [ObservableProperty]
    public partial bool NowPlayingBarShowProgressBar { get; set; } = true;

    [ObservableProperty]
    public partial bool NowPlayingBarShowMoreButton { get; set; } = true;

    [ObservableProperty]
    public partial bool IsNowPlayingBarResident { get; set; } = false;

    [ObservableProperty]
    public partial NowPlayingBarBackgroundStyle NowPlayingBarBackgroundStyle { get; set; } = NowPlayingBarBackgroundStyle.Transparent;

    [ObservableProperty]
    public partial bool IsPinToTaskbar { get; set; } = false;

    [ObservableProperty]
    public partial TaskbarPlacement TaskbarPlacement { get; set; } = TaskbarPlacement.Left;

    [ObservableProperty]
    public partial bool IsMaximized { get; set; } = false;

    [ObservableProperty]
    public partial bool IsFullscreen { get; set; } = false;

    [ObservableProperty]
    public partial Guid LayoutProfileId { get; set; } = Guid.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DemoWindowMargin))]
    public partial AppRect WindowBounds { get; set; } = new(100, 100, 800, 500);

    [ObservableProperty]
    public partial double DockHeight { get; set; } = 64;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DemoWindowMargin))]
    public partial AppRect MonitorBounds { get; set; }

    [ObservableProperty]
    public partial DockPlacement DockPlacement { get; set; } = DockPlacement.Top;

    [ObservableProperty] public partial LyricsStyleSettings LyricsStyleSettings { get; set; } = new();
    [ObservableProperty] public partial LyricsEffectSettings LyricsEffectSettings { get; set; } = new();

    [ObservableProperty]
    public partial LyricsBackgroundSettings LyricsBackgroundSettings { get; set; } = new();

    [ObservableProperty]
    public partial AlbumArtAreaStyleSettings AlbumArtLayoutSettings { get; set; } = new();

    [ObservableProperty] public partial AlbumArtAreaEffectSettings AlbumArtAreaEffectSettings { get; set; } = new();

    [ObservableProperty] public partial VisualStyleSettings VisualStyleSettings { get; set; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAdaptToAlbumArtAdjustable))]
    [NotifyPropertyChangedFor(nameof(IsWindowThemeAdjustable))]
    public partial bool IsAdaptToEnvironment { get; set; } = false;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAdaptToEnvironmentAdjustable))]
    [NotifyPropertyChangedFor(nameof(IsWindowThemeAdjustable))]
    public partial bool IsAdaptToAlbumArt { get; set; } = false;

    [ObservableProperty]
    public partial WindowPixelSampleMode EnvironmentSampleMode { get; set; } = WindowPixelSampleMode.WindowEdge;

    [ObservableProperty]
    public partial AppTheme WindowTheme { get; set; } = AppTheme.Dark;

    [ObservableProperty]
    public partial PaletteGeneratorType PaletteGeneratorType { get; set; } = PaletteGeneratorType.WuQuantizer;

    [ObservableProperty]
    public partial double PaletteChromaWeight { get; set; } = 1.0;

    [ObservableProperty]
    public partial double PaletteToneWeight { get; set; } = -0.75;

    [ObservableProperty]
    public partial double PalettePopulationWeight { get; set; } = 3.0;

    [ObservableProperty]
    public partial double PaletteDarkToneThreshold { get; set; } = 75.0;

    [ObservableProperty]
    public partial double PaletteLightToneThreshold { get; set; } = 25.0;

    [ObservableProperty]
    public partial NowPlayingPalette WindowPalette { get; set; } = new();

    [JsonPropertyName("AutoShowOrHideWindow")]
    [ObservableProperty]
    public partial bool HideWindowWhenPaused { get; set; } = false;

    [ObservableProperty]
    public partial bool HideWindowWhenNullSession { get; set; } = false;

    [ObservableProperty]
    public partial int AutoShowOrHideWindowDelay { get; set; } = 250; // 250ms

    [ObservableProperty]
    public partial TitleBarArea TitleBarArea { get; set; } = TitleBarArea.Top;

    [ObservableProperty]
    public partial bool IsKeepScreenOpen { get; set; } = false;

    /// <summary>
    /// Runtime state reported by the window. Minimized windows are still
    /// <see cref="LyricsWindowState.Opened"/>, so services that depend on the
    /// window actually being displayed must check this separately.
    /// </summary>
    [JsonIgnore]
    [ObservableProperty]
    public partial bool IsMinimized { get; set; } = false;

    [ObservableProperty]
    public partial bool IsEdgeFeatheringEnabled { get; set; } = false;

    [ObservableProperty]
    public partial bool IsMouseEnterOpacityEnabled { get; set; } = false;

    [ObservableProperty]
    public partial int MouseEnterOpacity { get; set; } = 50; // 50 %

    [ObservableProperty]
    public partial int EdgeFeatheringLeft { get; set; } = 0;

    [ObservableProperty]
    public partial int EdgeFeatheringTop { get; set; } = 0;

    [ObservableProperty]
    public partial int EdgeFeatheringRight { get; set; } = 0;

    [ObservableProperty]
    public partial int EdgeFeatheringBottom { get; set; } = 0;

    [ObservableProperty]
    public partial string LyricsCardStyleKey { get; set; } = "LyricsCardStickyNoteStyle";

    [ObservableProperty]
    public partial bool IsSpoutOutputEnabled { get; set; } = false;

    [ObservableProperty]
    public partial bool IsNdiOutputEnabled { get; set; } = false;

    [ObservableProperty]
    public partial FPS FPS { get; set; } = FPS.Hz60;

    [ObservableProperty]
    public partial bool ShowDebugOverlay { get; set; } = false;

    [JsonIgnore][ObservableProperty] public partial bool IsAlwaysOnTopPollingTimerRunning { get; set; } = false;
    [JsonIgnore][ObservableProperty] public partial bool IsUnderlayColorTimerRunning { get; set; } = false;

    [JsonIgnore]
    [ObservableProperty]
    public partial bool IsCursorHoverPollTimerRunning { get; set; } = false;

    [JsonIgnore]
    [ObservableProperty]
    public partial LyricsWindowState WindowState { get; set; } = LyricsWindowState.Closed;

    /// <summary>
    /// Current reasons why the window is hidden. Multiple reasons can be active
    /// at the same time. This is runtime/diagnostic state.
    /// </summary>
    [JsonIgnore]
    public LyricsWindowHideReason HideReasons { get; set; } = LyricsWindowHideReason.None;

    /// <summary>
    /// Sticky user override. Set when the user explicitly hides or closes the
    /// window, cleared when the user shows it again.
    /// </summary>
    [JsonIgnore]
    public bool IsUserHidden { get; set; }

    /// <summary>
    /// Set while the window is being closed by application code (for example
    /// when switching a single-window setup), so the visibility policy does not
    /// treat that close as a sticky manual hide.
    /// </summary>
    [JsonIgnore]
    public bool IsClosingProgrammatically { get; set; }

    [JsonIgnore]
    public AppThickness DemoWindowMargin =>
        new(WindowBounds.Left - MonitorBounds.Left, WindowBounds.Top - MonitorBounds.Top, 0, 0);

    /// <summary>
    /// Runtime: the current lyrics actually contain an enabled translation.
    /// Recomputed when the lyrics data changes; the fixed-row layout reserves a translation
    /// zone and falls back to <see cref="LyricsStyleSettings.FixedRowCountWithAuxiliary"/> only
    /// when this is true.
    /// </summary>
    [JsonIgnore]
    public bool HasTranslationLyrics { get; set; }

    /// <summary>
    /// Runtime: the current lyrics actually contain an enabled transliteration.
    /// </summary>
    [JsonIgnore]
    public bool HasPhoneticLyrics { get; set; }

    [JsonIgnore] public bool HasAuxiliaryLyrics => HasTranslationLyrics || HasPhoneticLyrics;

    [JsonIgnore]
    public int EffectiveFixedRowCount => LyricsStyleSettings.GetEffectiveFixedRowCount(HasAuxiliaryLyrics);

    [JsonIgnore]
    public int EffectiveFixedRowPlayingPosition =>
        LyricsStyleSettings.GetEffectiveFixedRowPlayingPosition(HasAuxiliaryLyrics);

    [JsonIgnore]
    public double EffectivePlayingLineTopOffsetFactor =>
        LyricsStyleSettings.GetEffectivePlayingLineTopOffsetFactor(HasAuxiliaryLyrics);

    [JsonIgnore] public bool IsWindowThemeAdjustable => !IsAdaptToEnvironment && !IsAdaptToAlbumArt;
    [JsonIgnore] public bool IsAdaptToEnvironmentAdjustable => !IsAdaptToAlbumArt;
    [JsonIgnore] public bool IsAdaptToAlbumArtAdjustable => !IsAdaptToEnvironment;

    partial void OnNameChanged(string value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowNameChangedMessage(this, value));

    partial void OnMonitorDeviceNameChanged(string value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowWorkAreaConfigChangedMessage(this));

    partial void OnMonitorDevicePathChanged(string value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowWorkAreaConfigChangedMessage(this));

    partial void OnDockHeightChanged(double value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowWorkAreaConfigChangedMessage(this));

    partial void OnDockPlacementChanged(DockPlacement value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowWorkAreaConfigChangedMessage(this));

    partial void OnIsShownInSwitchersChanged(bool value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowShownInSwitchersChangedMessage(this, value));

    partial void OnIsAlwaysOnTopChanged(bool value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowAlwaysOnTopChangedMessage(this, value));

    partial void OnIsAlwaysOnTopPollingChanged(bool value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowAlwaysOnTopPollingChangedMessage(this, value));

    partial void OnIsLockedChanged(bool value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowLockConfigChangedMessage(this));

    partial void OnIsAlwaysHideUnlockButtonChanged(bool value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowLockConfigChangedMessage(this));

    partial void OnKeepNowPlayingBarInteractiveWhenLockedChanged(bool value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowLockConfigChangedMessage(this));

    partial void OnIsAlwaysHidePlayingBarChanged(bool value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowPlayingBarConfigChangedMessage(this));

    partial void OnIsNowPlayingBarAutoAdaptiveChanged(bool value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowPlayingBarConfigChangedMessage(this));

    partial void OnNowPlayingBarShowTimeAreaChanged(bool value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowPlayingBarConfigChangedMessage(this));

    partial void OnNowPlayingBarShowProgressBarChanged(bool value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowPlayingBarConfigChangedMessage(this));

    partial void OnNowPlayingBarShowMoreButtonChanged(bool value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowPlayingBarConfigChangedMessage(this));

    partial void OnIsNowPlayingBarResidentChanged(bool value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowPlayingBarConfigChangedMessage(this));

    partial void OnTaskbarPlacementChanged(TaskbarPlacement value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowTaskbarPlacementChangedMessage(this, value));

    partial void OnLayoutProfileIdChanged(Guid value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowLayoutProfileIdChangedMessage(this, value));

    partial void OnWallpaperEngineBindingPathChanged(string value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowWallpaperEngineBindingChangedMessage(this));

    partial void OnIsAdaptToEnvironmentChanged(bool value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowAdaptToEnvironmentChangedMessage(this, value));

    partial void OnIsAdaptToAlbumArtChanged(bool value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowPaletteConfigChangedMessage(this));

    partial void OnWindowThemeChanged(AppTheme value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowPaletteConfigChangedMessage(this));

    partial void OnPaletteGeneratorTypeChanged(PaletteGeneratorType value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowPaletteConfigChangedMessage(this));

    partial void OnPaletteChromaWeightChanged(double value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowPaletteConfigChangedMessage(this));

    partial void OnPaletteToneWeightChanged(double value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowPaletteConfigChangedMessage(this));

    partial void OnPalettePopulationWeightChanged(double value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowPaletteConfigChangedMessage(this));

    partial void OnPaletteDarkToneThresholdChanged(double value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowPaletteConfigChangedMessage(this));

    partial void OnPaletteLightToneThresholdChanged(double value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowPaletteConfigChangedMessage(this));

    partial void OnWindowPaletteChanged(NowPlayingPalette value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowPaletteChangedMessage(this, value));

    partial void OnHideWindowWhenPausedChanged(bool value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowAutoHideConfigChangedMessage(this));

    partial void OnHideWindowWhenNullSessionChanged(bool value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowAutoHideConfigChangedMessage(this));

    partial void OnTitleBarAreaChanged(TitleBarArea value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowTitleBarAreaChangedMessage(this, value));

    partial void OnIsKeepScreenOpenChanged(bool value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowKeepScreenOpenChangedMessage(this, value));

    partial void OnIsMouseEnterOpacityEnabledChanged(bool value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowMouseEnterOpacityChangedMessage(this));

    partial void OnMouseEnterOpacityChanged(int value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowMouseEnterOpacityChangedMessage(this));

    partial void OnIsMinimizedChanged(bool value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowDisplayStateChangedMessage(this, value));

    partial void OnWindowStateChanged(LyricsWindowState value) =>
        WeakReferenceMessenger.Default.Send(new LyricsWindowStateChangedMessage(this, value));

    public object Clone()
    {
        return new LyricsWindowStatus
        {
            Id = Id,
            Name = Name,
            IsDefault = IsDefault,
            MonitorDeviceName = MonitorDeviceName,
            MonitorDevicePath = MonitorDevicePath,
            MonitorEdid = MonitorEdid,
            IsWorkArea = IsWorkArea,
            IsAlwaysOnTop = IsAlwaysOnTop,
            IsAlwaysOnTopPolling = IsAlwaysOnTopPolling,
            IsShownInSwitchers = IsShownInSwitchers,
            IsWallpaper = IsWallpaper,
            WallpaperEngineBindingPath = WallpaperEngineBindingPath,
            WallpaperEngineBindingName = WallpaperEngineBindingName,
            IsLocked = IsLocked,
            IsBorderlessWhenLocked = IsBorderlessWhenLocked,
            IsAlwaysHideUnlockButton = IsAlwaysHideUnlockButton,

            IsPinToTaskbar = IsPinToTaskbar,
            TaskbarPlacement = TaskbarPlacement,

            IsMaximized = IsMaximized,
            IsFullscreen = IsFullscreen,

            LayoutProfileId = LayoutProfileId,

            WindowBounds = WindowBounds,
            DockHeight = DockHeight,
            MonitorBounds = MonitorBounds,
            DockPlacement = DockPlacement,

            LyricsStyleSettings = (LyricsStyleSettings)LyricsStyleSettings.Clone(),
            LyricsEffectSettings = (LyricsEffectSettings)LyricsEffectSettings.Clone(),
            LyricsBackgroundSettings = (LyricsBackgroundSettings)LyricsBackgroundSettings.Clone(),
            AlbumArtLayoutSettings = (AlbumArtAreaStyleSettings)AlbumArtLayoutSettings.Clone(),
            AlbumArtAreaEffectSettings = (AlbumArtAreaEffectSettings)AlbumArtAreaEffectSettings.Clone(),
            VisualStyleSettings = (VisualStyleSettings)VisualStyleSettings.Clone(),

            IsAdaptToAlbumArt = IsAdaptToAlbumArt,
            IsAdaptToEnvironment = IsAdaptToEnvironment,
            EnvironmentSampleMode = EnvironmentSampleMode,
            WindowTheme = WindowTheme,
            PaletteGeneratorType = PaletteGeneratorType,
            PaletteChromaWeight = PaletteChromaWeight,
            PaletteToneWeight = PaletteToneWeight,
            PalettePopulationWeight = PalettePopulationWeight,
            PaletteDarkToneThreshold = PaletteDarkToneThreshold,
            PaletteLightToneThreshold = PaletteLightToneThreshold,
            WindowPalette = WindowPalette,

            HideWindowWhenPaused = HideWindowWhenPaused,
            HideWindowWhenNullSession = HideWindowWhenNullSession,
            AutoShowOrHideWindowDelay = AutoShowOrHideWindowDelay,
            TitleBarArea = TitleBarArea,
            IsKeepScreenOpen = IsKeepScreenOpen,

            IsEdgeFeatheringEnabled = IsEdgeFeatheringEnabled,
            EdgeFeatheringLeft = EdgeFeatheringLeft,
            EdgeFeatheringTop = EdgeFeatheringTop,
            EdgeFeatheringRight = EdgeFeatheringRight,
            EdgeFeatheringBottom = EdgeFeatheringBottom,

            IsMouseEnterOpacityEnabled = IsMouseEnterOpacityEnabled,
            MouseEnterOpacity = MouseEnterOpacity,

            LyricsCardStyleKey = LyricsCardStyleKey,

            IsSpoutOutputEnabled = IsSpoutOutputEnabled,
            IsNdiOutputEnabled = IsNdiOutputEnabled,

            FPS = FPS,
            ShowDebugOverlay = ShowDebugOverlay,

            IsTimelineLyricsPreviewEnabled = IsTimelineLyricsPreviewEnabled,
            KeepNowPlayingBarInteractiveWhenLocked = KeepNowPlayingBarInteractiveWhenLocked,
            IsAlwaysHidePlayingBar = IsAlwaysHidePlayingBar,
            IsNowPlayingBarAutoAdaptive = IsNowPlayingBarAutoAdaptive,
            NowPlayingBarShowTimeArea = NowPlayingBarShowTimeArea,
            NowPlayingBarShowProgressBar = NowPlayingBarShowProgressBar,
            NowPlayingBarShowMoreButton = NowPlayingBarShowMoreButton,
            IsNowPlayingBarResident = IsNowPlayingBarResident,
            NowPlayingBarBackgroundStyle = NowPlayingBarBackgroundStyle
        };
    }

    private void InitDesktopMode(ILocalizationService localizationService)
    {
        Name = localizationService.GetLocalizedString("DesktopMode");
        IsLocked = true;
        IsAlwaysOnTop = true;
        IsAlwaysOnTopPolling = true;
        IsAdaptToEnvironment = true;
        IsShownInSwitchers = false;
        EnvironmentSampleMode = WindowPixelSampleMode.WindowEdge;
        LyricsStyleSettings = new LyricsStyleSettings
        {
            LyricsAlignmentType = TextAlignmentType.Center
        };
        LyricsBackgroundSettings = new LyricsBackgroundSettings
        {
            IsFluidOverlayEnabled = false
        };
        WindowBounds = MonitorBounds.ToCenterPart(3);
    }

    private void InitDockedMode(ILocalizationService localizationService)
    {
        Name = localizationService.GetLocalizedString("DockedMode");
        IsWorkArea = true;
        IsAlwaysOnTop = true;
        IsAlwaysOnTopPolling = true;
        IsAdaptToEnvironment = true;
        IsShownInSwitchers = false;
        EnvironmentSampleMode = WindowPixelSampleMode.BelowWindow;
        IsAlwaysHideUnlockButton = true;
        KeepNowPlayingBarInteractiveWhenLocked = true;
        LyricsStyleSettings = new LyricsStyleSettings
        {
            LyricsAlignmentType = TextAlignmentType.Center
        };
        LyricsEffectSettings = new LyricsEffectSettings
        {
            IsLyricsEdgeFeatheringEffectEnabled = false
        };
        LyricsBackgroundSettings = new LyricsBackgroundSettings
        {
            IsFluidOverlayEnabled = false,
            IsPureColorOverlayEnabled = true
        };
        WindowBounds = this.GetAppBarBounds();
    }

    private void InitFullscreenMode(ILocalizationService localizationService)
    {
        Name = localizationService.GetLocalizedString("FullscreenMode");
        LyricsStyleSettings = new LyricsStyleSettings
        {
            LyricsAlignmentType = TextAlignmentType.Center
        };
        IsFullscreen = true;
        WindowBounds = MonitorBounds;
    }

    private void InitStandardMode(ILocalizationService localizationService)
    {
        Name = localizationService.GetLocalizedString("StandardMode");
        WindowBounds = MonitorBounds.ToCenterPart(2);
    }

    private void InitNarrowMode(ILocalizationService localizationService)
    {
        Name = localizationService.GetLocalizedString("NarrowMode");
        WindowBounds = MonitorBounds.ToCenterPart(4, 1.5);
    }

    private void InitTaskbarMode(ILocalizationService localizationService)
    {
        Name = localizationService.GetLocalizedString("TaskbarMode");
        IsPinToTaskbar = true;
        IsLocked = true;
        IsAdaptToEnvironment = true;
        IsShownInSwitchers = false;
        EnvironmentSampleMode = WindowPixelSampleMode.BelowWindow;
        IsAlwaysHideUnlockButton = true;
        KeepNowPlayingBarInteractiveWhenLocked = true;
        LyricsStyleSettings = new LyricsStyleSettings
        {
            LyricsAlignmentType = TextAlignmentType.Left,
            AutoWrap = false
        };
        LyricsEffectSettings = new LyricsEffectSettings
        {
            IsLyricsEdgeFeatheringEffectEnabled = false
        };
        LyricsBackgroundSettings = new LyricsBackgroundSettings
        {
            IsFluidOverlayEnabled = false
        };
        WindowBounds = this.GetTaskbarDemoBounds();
    }

    private void InitWallpaperMode(ILocalizationService localizationService)
    {
        Name = localizationService.GetLocalizedString("WallpaperMode");
        IsWallpaper = true;
        IsLocked = true;
        IsAlwaysOnTop = true;
        IsAlwaysOnTopPolling = true;
        IsAdaptToEnvironment = true;
        IsShownInSwitchers = false;
        EnvironmentSampleMode = WindowPixelSampleMode.Wallpaper;
        LyricsStyleSettings = new LyricsStyleSettings
        {
            LyricsAlignmentType = TextAlignmentType.Center
        };
        LyricsBackgroundSettings = new LyricsBackgroundSettings
        {
            IsFluidOverlayEnabled = false
        };
        WindowBounds = MonitorBounds.ToCenterPart(3);
    }

    partial void OnLyricsStyleSettingsChanged(LyricsStyleSettings oldValue, LyricsStyleSettings newValue)
    {
        oldValue.PropertyChanged -= LyricsStyleSettings_PropertyChanged;
        newValue.PropertyChanged += LyricsStyleSettings_PropertyChanged;
    }

    private void LyricsStyleSettings_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(LyricsStyleSettings));
    }

    partial void OnLyricsEffectSettingsChanged(LyricsEffectSettings oldValue, LyricsEffectSettings newValue)
    {
        oldValue.PropertyChanged -= LyricsEffectSettings_PropertyChanged;
        newValue.PropertyChanged += LyricsEffectSettings_PropertyChanged;
    }

    private void LyricsEffectSettings_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(LyricsEffectSettings));
    }

    partial void OnLyricsBackgroundSettingsChanged(LyricsBackgroundSettings oldValue, LyricsBackgroundSettings newValue)
    {
        oldValue.PropertyChanged -= LyricsBackgroundSettings_PropertyChanged;
        newValue.PropertyChanged += LyricsBackgroundSettings_PropertyChanged;
    }

    private void LyricsBackgroundSettings_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(LyricsBackgroundSettings));
    }

    partial void OnAlbumArtLayoutSettingsChanged(AlbumArtAreaStyleSettings oldValue, AlbumArtAreaStyleSettings newValue)
    {
        oldValue.PropertyChanged -= AlbumArtLayoutSettings_PropertyChanged;
        newValue.PropertyChanged += AlbumArtLayoutSettings_PropertyChanged;
    }

    private void AlbumArtLayoutSettings_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(AlbumArtLayoutSettings));
    }

    partial void OnAlbumArtAreaEffectSettingsChanged(AlbumArtAreaEffectSettings oldValue,
        AlbumArtAreaEffectSettings newValue)
    {
        oldValue.PropertyChanged -= AlbumArtAreaEffectSettings_PropertyChanged;
        newValue.PropertyChanged += AlbumArtAreaEffectSettings_PropertyChanged;
    }

    private void AlbumArtAreaEffectSettings_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(AlbumArtAreaEffectSettings));
    }

    partial void OnVisualStyleSettingsChanged(VisualStyleSettings oldValue, VisualStyleSettings newValue)
    {
        oldValue.PropertyChanged -= VisualStyleSettings_PropertyChanged;
        newValue.PropertyChanged += VisualStyleSettings_PropertyChanged;
    }

    private void VisualStyleSettings_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(VisualStyleSettings));
    }
}
