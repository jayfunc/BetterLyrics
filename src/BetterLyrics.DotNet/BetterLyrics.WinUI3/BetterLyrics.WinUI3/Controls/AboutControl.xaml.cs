using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.ViewModels;
using BetterLyrics.WinUI3.Helpers;
using BetterLyrics.WinUI3.Models;
using BetterLyrics.WinUI3.Providers;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Rectangle = Microsoft.UI.Xaml.Shapes.Rectangle;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.System;
using Windows.UI;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace BetterLyrics.WinUI3.Controls;

public sealed partial class AboutControl : BaseUserControl
{
    private const double CreditsBaseSpeed = 48.0; // pixels per second at 1x
    private const double RewindSpeed = 3.0;
    private const int SpectrumBarCount = 48;
    private const int DirectorCutWatchThreshold = 2;

    private enum CreditsOverlayState
    {
        Hidden,
        Intro,
        Rolling,
        NoSignal
    }

    private enum CreditsRewindSource
    {
        None,
        EntryLongPress,
        HoldLeft,
        RKey
    }

    private sealed class CreditsItemVisual
    {
        public FrameworkElement Element { get; init; } = null!;
        public ScaleTransform Scale { get; init; } = null!;
        public double CenterY { get; set; }
    }

    private sealed class CrtWhinePlayer : IDisposable
    {
        private readonly WaveOut _output;
        private readonly WhineSampleProvider _provider;

        public CrtWhinePlayer()
        {
            _provider = new WhineSampleProvider(48000, 5200);
            _output = new WaveOut();
            _output.Init(new SampleToWaveProvider(_provider));
            _output.Play();
        }

        public void Dispose()
        {
            try { _output.Stop(); } catch { }
            try { _output.Dispose(); } catch { }
        }

        private sealed class WhineSampleProvider : ISampleProvider
        {
            private const float MaxGain = 0.04f;
            private readonly double _increment;
            private double _phase;
            private float _gain;

            public WhineSampleProvider(int sampleRate, double frequency)
            {
                WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 1);
                _increment = 2 * Math.PI * frequency / sampleRate;
            }

            public WaveFormat WaveFormat { get; }

            public int Read(Span<float> buffer)
            {
                for (var i = 0; i < buffer.Length; i++)
                {
                    _gain += (MaxGain - _gain) * 0.00012f;
                    _phase += _increment;
                    if (_phase > Math.PI * 2) _phase -= Math.PI * 2;
                    buffer[i] = (float)Math.Sin(_phase) * _gain;
                }
                return buffer.Length;
            }
        }
    }

    private double _creditsOffset = 0;
    private bool _isCreditsHovered = false;
    private bool _creditsInitialized = false;
    private double _creditsStartOffset;
    private double _creditsEndOffset;
    private DateTime _lastRenderTime = DateTime.UtcNow;

    private CreditsOverlayState _overlayState = CreditsOverlayState.Hidden;
    private bool _motionEnabled = true;
    private bool _closing;
    private bool _isPaused;
    private double _speedMultiplier = 1;
    private bool _isRewinding;
    private CreditsRewindSource _rewindSource = CreditsRewindSource.None;
    private bool _isFastForwardHeld;
    private bool _isScrubbing;
    private bool _isScrubberHovered;
    private bool _openInRewind;
    private DateTime _reachedEndAt;
    private DateTime _nextRandomGlitchAt;
    private DateTime _jitterUntil;
    private bool _glitchActive;
    private bool _dvdModeActive;
    private double _dvdX;
    private double _dvdY;
    private double _dvdVx;
    private double _dvdVy;
    private int _dvdColorIndex;
    private bool _dvdCornerCelebration;
    private DateTime _dvdCornerCelebrationStart;
    private DateTime _dvdLastCornerHit;
    private bool _noSignalBlinkOn = true;
    private bool _playButtonPressed;
    private DateTime _suppressCreditsClickUntil;
    private bool _leftHoldFired;
    private bool _rightHoldFired;
    private double _lastPointerX;
    private double _lastPointerY;
    private DateTime _lastPointerMoveTime;
    private double _shakeAccumulated;
    private DateTime _lastShakeTrigger;

    private readonly DispatcherTimer _longPressTimer = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private readonly DispatcherTimer _introTimer = new() { Interval = TimeSpan.FromMilliseconds(650) };
    private readonly DispatcherTimer _glitchTimer = new() { Interval = TimeSpan.FromMilliseconds(240) };
    private readonly DispatcherTimer _osdFlashTimer = new() { Interval = TimeSpan.FromMilliseconds(220) };
    private readonly DispatcherTimer _infoCardTimer = new() { Interval = TimeSpan.FromMilliseconds(4200) };
    private readonly DispatcherTimer _clockTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _leftHoldTimer = new() { Interval = TimeSpan.FromMilliseconds(450) };
    private readonly DispatcherTimer _rightHoldTimer = new() { Interval = TimeSpan.FromMilliseconds(450) };
    private readonly DispatcherTimer _chapterOsdTimer = new() { Interval = TimeSpan.FromMilliseconds(1200) };
    private readonly DispatcherTimer _dvdIdleTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly DispatcherTimer _dvdPerfectTimer = new() { Interval = TimeSpan.FromMilliseconds(1800) };

    private ISpectrumAnalyzerProvider? _spectrumAnalyzer;
    private Border[]? _spectrumBars;
    private CrtWhinePlayer? _whine;
    private bool _whineActive;

    private readonly List<CreditsItemVisual> _creditsVisuals = [];
    private readonly HashSet<FrameworkElement> _hookedCreditsElements = [];
    private readonly Dictionary<FrameworkElement, Contributor> _contributorByElement = [];
    private readonly Dictionary<FrameworkElement, Donor> _donorByElement = [];
    private bool _visualsDirty = true;
    private FrameworkElement? _hoveredCreditsItem;
    private bool _collectionsSubscribed;

    private static readonly TimeZoneInfo? ThunderBayTimeZone = FindTimeZone("America/Toronto", "Eastern Standard Time");
    private static readonly TimeZoneInfo? WuhanTimeZone = FindTimeZone("Asia/Shanghai", "China Standard Time");

    private static readonly Color[] DvdLogoColors =
    [
        Color.FromArgb(255, 233, 223, 255),
        Color.FromArgb(255, 120, 220, 255),
        Color.FromArgb(255, 255, 140, 220),
        Color.FromArgb(255, 160, 150, 255),
        Color.FromArgb(255, 130, 255, 180),
        Color.FromArgb(255, 255, 220, 130),
        Color.FromArgb(255, 255, 150, 120)
    ];

    private readonly ILocalizationService _localizationService =
        Ioc.Default.GetRequiredService<ILocalizationService>();

    private readonly ISettingsService _settingsService =
        Ioc.Default.GetRequiredService<ISettingsService>();

    private readonly IGsmtcService _gsmtcService =
        Ioc.Default.GetRequiredService<IGsmtcService>();

    private static readonly Uri AppLogoUri = new(PackageHelper.IsDevPackage
        ? "ms-appx:///Assets/Logo.Dev.png"
        : "ms-appx:///Assets/Logo.png");

    public ImageSource AppLogoSource { get; } = new BitmapImage(AppLogoUri);

    public IconElement AppLogoIcon { get; } = new BitmapIcon
    {
        UriSource = AppLogoUri,
        ShowAsMonochrome = false,
    };

    public AboutControlViewModel ViewModel => (AboutControlViewModel)DataContext;

    public AboutControl()
    {
        InitializeComponent();
        DataContext = Ioc.Default.GetRequiredService<AboutControlViewModel>();

        InitializeCreditsOverlay();
    }

    private void InitializeCreditsOverlay()
    {
        CrtChannelIntroHost.Children.Add(CreateColorBarsGrid());
        CrtGlitchBarsHost.Children.Add(CreateColorBarsGrid());

        _longPressTimer.Tick += LongPressTimer_Tick;
        _introTimer.Tick += IntroTimer_Tick;
        _glitchTimer.Tick += GlitchTimer_Tick;
        _osdFlashTimer.Tick += OsdFlashTimer_Tick;
        _infoCardTimer.Tick += InfoCardTimer_Tick;
        _clockTimer.Tick += ClockTimer_Tick;
        _leftHoldTimer.Tick += LeftHoldTimer_Tick;
        _rightHoldTimer.Tick += RightHoldTimer_Tick;
        _chapterOsdTimer.Tick += ChapterOsdTimer_Tick;
        _dvdIdleTimer.Tick += DvdIdleTimer_Tick;
        _dvdPerfectTimer.Tick += DvdPerfectTimer_Tick;

        PlayCreditsButton.PointerPressed += PlayCreditsButton_PointerPressed;
        PlayCreditsButton.PointerReleased += PlayCreditsButton_PointerReleased;
        PlayCreditsButton.PointerCaptureLost += PlayCreditsButton_PointerReleased;
        PlayCreditsButton.PointerExited += PlayCreditsButton_PointerReleased;

        ApplyCreditsLocalization();
        UpdateCreditsRewardVisuals();
        UpdateCityClocks();
    }

    protected override void BindGeneratedControls()
    {
        Bindings?.Update();
        SubscribeCreditsCollections();
        ApplyCreditsLocalization();
        UpdateCreditsRewardVisuals();
    }

    protected override void UnbindGeneratedControls()
    {
        Bindings?.StopTracking();
    }

    protected override void OnUnloaded()
    {
        UnsubscribeCreditsCollections();
        CleanupCreditsOverlay(forceHide: true);
        DisposeSpectrumAnalyzer();
        _whine?.Dispose();
        _whine = null;
        _whineActive = false;
    }

    private string L(string key) => _localizationService.GetLocalizedString(key);

    private void ApplyCreditsLocalization()
    {
        CrtExitHint.Text = L("AboutControlCreditsExitHint");
        CrtNoSignalTitle.Text = L("AboutControlCreditsNoSignal");
        CrtPsLine.Text = L("AboutControlCreditsPs");
        CrtSecretLine.Text = L("AboutControlCreditsSecretLine");
        CrtDirectorHeader.Text = L("AboutControlCreditsDirectorHeader");
        CrtDirectorBody.Text = L("AboutControlCreditsDirectorBody");
        CrtControlsHint.Text = L("AboutControlCreditsControlsHint");
        CrtDvdPerfectText.Text = L("AboutControlCreditsDvdPerfect");
        CrtDvdHint.Text = L("AboutControlCreditsExitHint");
        if (CrtCityTitle.Text != L("AboutControlCreditsCityBetween"))
            CrtCityTitle.Text = "Thunder Bay × 武汉";
    }

    private void SubscribeCreditsCollections()
    {
        if (_collectionsSubscribed) return;
        ViewModel.Contributors.CollectionChanged += CreditsCollectionChanged;
        ViewModel.Donors.CollectionChanged += CreditsCollectionChanged;
        _collectionsSubscribed = true;
    }

    private void UnsubscribeCreditsCollections()
    {
        if (!_collectionsSubscribed) return;
        ViewModel.Contributors.CollectionChanged -= CreditsCollectionChanged;
        ViewModel.Donors.CollectionChanged -= CreditsCollectionChanged;
        _collectionsSubscribed = false;
    }

    private void CreditsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => _visualsDirty = true;

    private void UpdateCreditsRewardVisuals()
    {
        var unlocked = _settingsService.AppSettings.GeneralSettings.CreditsWatchCount > 0;
        var visibility = unlocked ? Visibility.Visible : Visibility.Collapsed;
        AboutLogoStar.Visibility = visibility;
        CreditsLogoStar.Visibility = visibility;
    }

    private bool ResolveMotionEnabled()
    {
        var settingEnabled = _settingsService.AppSettings.GeneralSettings.EnhanceControlInteractiveAnimations;
        try
        {
            return settingEnabled && new Windows.UI.ViewManagement.UISettings().AnimationsEnabled;
        }
        catch
        {
            return settingEnabled;
        }
    }

    // -------------------- Credits entry & lifecycle --------------------

    private void PlayCreditsButton_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (CrtOverlay.Visibility == Visibility.Visible) return;
        _playButtonPressed = true;
        _longPressTimer.Stop();
        _longPressTimer.Start();
    }

    private void PlayCreditsButton_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        _playButtonPressed = false;
        _longPressTimer.Stop();
    }

    private void LongPressTimer_Tick(object? sender, object e)
    {
        _longPressTimer.Stop();
        if (!_playButtonPressed || CrtOverlay.Visibility == Visibility.Visible) return;
        _suppressCreditsClickUntil = DateTime.UtcNow.AddMilliseconds(900);
        OpenCredits(rewind: true);
    }

    private void PlayCreditsButton_Click(object sender, RoutedEventArgs e)
    {
        if (DateTime.UtcNow <= _suppressCreditsClickUntil) return;
        OpenCredits(rewind: false);
    }

    private void OpenCredits(bool rewind)
    {
        if (CrtOverlay.Visibility == Visibility.Visible) return;

        _motionEnabled = ResolveMotionEnabled();
        _creditsInitialized = false;
        _creditsOffset = 8000;
        CreditsTransform.Y = 8000;

        _overlayState = CreditsOverlayState.Intro;
        _closing = false;
        _isPaused = false;
        _isScrubbing = false;
        _isScrubberHovered = false;
        _speedMultiplier = 1;
        _isRewinding = false;
        _isFastForwardHeld = false;
        _rewindSource = CreditsRewindSource.None;
        _openInRewind = rewind;
        _reachedEndAt = default;
        _hoveredCreditsItem = null;
        _visualsDirty = true;
        _glitchActive = false;
        _noSignalBlinkOn = true;
        _leftHoldFired = false;
        _rightHoldFired = false;
        _playButtonPressed = false;
        _shakeAccumulated = 0;
        _lastPointerMoveTime = default;

        CrtInfoCard.Visibility = Visibility.Collapsed;
        CrtGlitchLayer.Visibility = Visibility.Collapsed;
        CrtNoSignal.Visibility = Visibility.Collapsed;
        CrtNoSignalUnlock.Visibility = Visibility.Collapsed;
        CrtDvdScreen.Visibility = Visibility.Collapsed;
        CrtDvdPerfectText.Visibility = Visibility.Collapsed;
        _dvdModeActive = false;
        _dvdCornerCelebration = false;
        _dvdIdleTimer.Stop();
        _dvdPerfectTimer.Stop();
        CrtNoSignalTitle.Opacity = 1;
        CrtCollapseLine.Visibility = Visibility.Collapsed;
        CrtCollapseLine.Opacity = 0;
        CrtCollapseLineScale.ScaleX = 1;
        CrtOsd.Opacity = 1;
        CrtOsd.Visibility = Visibility.Visible;
        CrtTransport.Visibility = Visibility.Visible;
        CrtControlsHint.Visibility = Visibility.Visible;
        CrtStageTransform.X = 0;
        CrtStageTransform.Y = 0;
        UpdateScrubberThumbVisual();

        var watchCount = _settingsService.AppSettings.GeneralSettings.CreditsWatchCount;
        CrtDirectorPanel.Visibility = watchCount >= DirectorCutWatchThreshold ? Visibility.Visible : Visibility.Collapsed;

        ApplyCreditsLocalization();
        UpdateCreditsRewardVisuals();
        UpdateSeasonalGreeting();
        UpdateCityClocks();

        CrtChannelIntro.Visibility = _motionEnabled ? Visibility.Visible : Visibility.Collapsed;
        CrtOverlay.Visibility = Visibility.Visible;
        CloseCreditsButton.Focus(FocusState.Programmatic);

        _gsmtcService.PropertyChanged -= GsmtcService_PropertyChanged;
        _gsmtcService.PropertyChanged += GsmtcService_PropertyChanged;
        UpdateNowPlayingOsd(flash: false);

        _clockTimer.Stop();
        _clockTimer.Start();
        StartSpectrum();
        _nextRandomGlitchAt = DateTime.UtcNow.AddSeconds(Random.Shared.Next(12, 24));

        if (_motionEnabled)
        {
            CrtTurnOnStoryboard.Begin();
        }
        else
        {
            CrtScaleTransform.ScaleX = 1;
            CrtScaleTransform.ScaleY = 1;
            BeginCreditsPlayback();
        }
    }

    private void BeginCreditsPlayback()
    {
        _creditsInitialized = false;
        _lastRenderTime = DateTime.UtcNow;
        CompositionTarget.Rendering -= CompositionTarget_Rendering;
        CompositionTarget.Rendering += CompositionTarget_Rendering;

        if (_motionEnabled)
        {
            _introTimer.Stop();
            _introTimer.Start();
        }
        else
        {
            CrtChannelIntro.Visibility = Visibility.Collapsed;
            _overlayState = CreditsOverlayState.Rolling;
        }
        CloseCreditsButton.Focus(FocusState.Programmatic);
    }

    private void IntroTimer_Tick(object? sender, object e)
    {
        _introTimer.Stop();
        CrtChannelIntro.Visibility = Visibility.Collapsed;
        if (_overlayState == CreditsOverlayState.Intro)
            _overlayState = CreditsOverlayState.Rolling;
        CloseCreditsButton.Focus(FocusState.Programmatic);
    }

    private void CloseCreditsButton_Click(object sender, RoutedEventArgs e) => CloseCredits();

    private void CloseCredits()
    {
        if (_overlayState == CreditsOverlayState.Hidden || _closing) return;
        _closing = true;

        _introTimer.Stop();
        _glitchTimer.Stop();
        _leftHoldTimer.Stop();
        _rightHoldTimer.Stop();
        _chapterOsdTimer.Stop();
        _isRewinding = false;
        _rewindSource = CreditsRewindSource.None;
        _isFastForwardHeld = false;
        _isScrubbing = false;

        CrtChannelIntro.Visibility = Visibility.Collapsed;
        CrtGlitchLayer.Visibility = Visibility.Collapsed;
        CrtInfoCard.Visibility = Visibility.Collapsed;
        CrtNoSignal.Visibility = Visibility.Collapsed;

        if (_motionEnabled)
        {
            CrtTurnOffStoryboard.Begin();
        }
        else
        {
            CrtScaleTransform.ScaleX = 0;
            CrtScaleTransform.ScaleY = 0;
            CrtTurnOffStoryboard_Completed(this, null!);
        }
    }

    private void CleanupCreditsOverlay(bool forceHide)
    {
        _introTimer.Stop();
        _glitchTimer.Stop();
        _osdFlashTimer.Stop();
        _infoCardTimer.Stop();
        _clockTimer.Stop();
        _leftHoldTimer.Stop();
        _rightHoldTimer.Stop();
        _longPressTimer.Stop();
        _chapterOsdTimer.Stop();
        _dvdIdleTimer.Stop();
        _dvdPerfectTimer.Stop();

        CompositionTarget.Rendering -= CompositionTarget_Rendering;
        _gsmtcService.PropertyChanged -= GsmtcService_PropertyChanged;
        StopSpectrumCapture();

        _overlayState = CreditsOverlayState.Hidden;
        _closing = false;
        _isScrubbing = false;
        _isScrubberHovered = false;
        _isRewinding = false;
        _rewindSource = CreditsRewindSource.None;
        _isFastForwardHeld = false;
        _isPaused = false;
        _hoveredCreditsItem = null;
        _glitchActive = false;
        _dvdModeActive = false;
        _dvdCornerCelebration = false;

        _whine?.Dispose();
        _whine = null;
        _whineActive = false;

        if (forceHide)
        {
            CrtTurnOnStoryboard.Stop();
            CrtTurnOffStoryboard.Stop();
            CrtCollapseStoryboard.Stop();
            CrtOverlay.Visibility = Visibility.Collapsed;
            CrtCollapseLine.Visibility = Visibility.Collapsed;
        }
    }

    private void CrtTurnOnStoryboard_Completed(object sender, object e) => BeginCreditsPlayback();

    private void CrtTurnOffStoryboard_Completed(object sender, object e)
    {
        CleanupCreditsOverlay(forceHide: false);

        if (_motionEnabled)
        {
            CrtCollapseLineScale.ScaleX = 1;
            CrtCollapseLine.Opacity = 1;
            CrtCollapseLine.Visibility = Visibility.Visible;
            CrtCollapseStoryboard.Begin();
        }
        else
        {
            FinishCloseCredits();
        }
    }

    private void CrtCollapseStoryboard_Completed(object sender, object e) => FinishCloseCredits();

    private void FinishCloseCredits()
    {
        CrtCollapseLine.Visibility = Visibility.Collapsed;
        CrtCollapseLine.Opacity = 0;
        CrtOverlay.Visibility = Visibility.Collapsed;
        _closing = false;
        _creditsInitialized = false;
        _overlayState = CreditsOverlayState.Hidden;
    }

    // -------------------- Render loop --------------------

    private void CompositionTarget_Rendering(object? sender, object e)
    {
        if (CreditsScrollViewer == null || CreditsPanel == null) return;

        var containerHeight = CreditsScrollViewer.ActualHeight;
        var panelHeight = CreditsPanel.ActualHeight;
        if (containerHeight == 0 || panelHeight == 0) return;

        var now = DateTime.UtcNow;
        var dt = Math.Clamp((now - _lastRenderTime).TotalSeconds, 0.0, 0.05);
        _lastRenderTime = now;

        var startOffset = containerHeight;
        var endOffset = (containerHeight / 2) - panelHeight + 250;
        if (endOffset > startOffset) endOffset = startOffset;
        _creditsStartOffset = startOffset;
        _creditsEndOffset = endOffset;

        if (!_creditsInitialized)
        {
            _creditsOffset = startOffset;
            _creditsInitialized = true;
            if (_openInRewind)
            {
                _openInRewind = false;
                _creditsOffset = endOffset;
                _isRewinding = true;
                _rewindSource = CreditsRewindSource.EntryLongPress;
            }
            EnsureSpectrumBars(CrtOverlay.ActualWidth);
            _visualsDirty = true;
        }

        if (_overlayState == CreditsOverlayState.Rolling)
        {
            UpdateCreditsScroll(now, dt, startOffset, endOffset);
            UpdateRandomGlitch(now);
        }

        CreditsTransform.Y = _creditsOffset;
        UpdateTransport(startOffset, endOffset);
        UpdateCreditsBackdropAndKaraoke(now);
        UpdateStageJitter(now);
        UpdateDvdScreensaver(now, dt);
        UpdateWhineState();
    }

    private void UpdateCreditsScroll(DateTime now, double dt, double startOffset, double endOffset)
    {
        if (_isScrubbing) return;

        if (_isRewinding)
        {
            _reachedEndAt = default;
            _creditsOffset += CreditsBaseSpeed * RewindSpeed * dt;
            if (_creditsOffset >= startOffset)
            {
                _creditsOffset = startOffset;
                _isRewinding = false;
                _rewindSource = CreditsRewindSource.None;
                UpdateOsdSpeedUi();
            }
            return;
        }

        var paused = _isPaused || _isCreditsHovered;
        if (paused)
        {
            if (_creditsOffset > endOffset + 0.5) _reachedEndAt = default;
            return;
        }

        var speed = _speedMultiplier * (_isFastForwardHeld ? 2.0 : 1.0);
        _creditsOffset -= CreditsBaseSpeed * speed * dt;

        if (_creditsOffset <= endOffset)
        {
            _creditsOffset = endOffset;
            if (_reachedEndAt == default) _reachedEndAt = now;
            else if ((now - _reachedEndAt).TotalSeconds >= 3.0) ShowNoSignal();
        }
        else
        {
            _reachedEndAt = default;
        }
    }

    private void ShowNoSignal()
    {
        if (_overlayState != CreditsOverlayState.Rolling) return;
        _overlayState = CreditsOverlayState.NoSignal;
        _isPaused = true;
        _isRewinding = false;
        _rewindSource = CreditsRewindSource.None;
        _isFastForwardHeld = false;
        _isScrubbing = false;
        _reachedEndAt = default;

        CrtInfoCard.Visibility = Visibility.Collapsed;
        CrtGlitchLayer.Visibility = Visibility.Collapsed;
        CrtOsd.Visibility = Visibility.Collapsed;
        CrtTransport.Visibility = Visibility.Collapsed;
        CrtControlsHint.Visibility = Visibility.Collapsed;
        _glitchTimer.Stop();
        _introTimer.Stop();
        _infoCardTimer.Stop();
        _chapterOsdTimer.Stop();

        var general = _settingsService.AppSettings.GeneralSettings;
        var firstUnlock = general.CreditsWatchCount == 0;
        general.CreditsWatchCount += 1;
        UpdateCreditsRewardVisuals();

        if (firstUnlock)
        {
            var presetName = L("SettingsPageVisualStylePresetAmberCrt/Content");
            var template = L("AboutControlCreditsUnlocked");
            CrtNoSignalUnlock.Text = string.IsNullOrEmpty(template) ? presetName : string.Format(template, presetName);
            CrtNoSignalUnlock.Visibility = Visibility.Visible;
        }
        else
        {
            CrtNoSignalUnlock.Visibility = Visibility.Collapsed;
        }

        _noSignalBlinkOn = true;
        CrtNoSignalTitle.Opacity = 1;
        CrtNoSignal.Visibility = Visibility.Visible;
        _dvdIdleTimer.Stop();
        if (_motionEnabled) _dvdIdleTimer.Start();
        UpdateOsdSpeedUi();
    }

    private void UpdateTransport(double startOffset, double endOffset)
    {
        var travel = startOffset - endOffset;
        var progress = travel > 1 ? Math.Clamp((startOffset - _creditsOffset) / travel, 0, 1) : 1;
        var totalSeconds = travel > 1 ? travel / CreditsBaseSpeed : 0;
        var currentSeconds = progress * totalSeconds;

        var timeText = $"{FormatTime(currentSeconds)} / {FormatTime(totalSeconds)}";
        if (CrtTimeText.Text != timeText) CrtTimeText.Text = timeText;

        var width = CrtScrubber.ActualWidth;
        if (width > 0)
        {
            var fill = progress * width;
            CrtScrubFill.Width = fill;
            CrtScrubThumbTransform.X = fill - 4;
        }
    }

    private static string FormatTime(double seconds)
    {
        var time = TimeSpan.FromSeconds(Math.Max(0, Math.Round(seconds)));
        return $"{(int)time.TotalMinutes:00}:{time.Seconds:00}";
    }

    // -------------------- Karaoke highlight & spectrum backdrop --------------------

    private void EnsureCreditsVisuals()
    {
        if (!_visualsDirty) return;
        if (CreditsPanel.ActualHeight <= 0) return;

        var contributorTexts = CollectItemTextBlocks(CreditsContributorsItems);
        var donorTexts = CollectItemTextBlocks(CreditsDonorsItems);

        if (contributorTexts.Count != ViewModel.Contributors.Count ||
            donorTexts.Count != ViewModel.Donors.Count)
            return;

        _visualsDirty = false;
        _creditsVisuals.Clear();

        MapCreditsItems(contributorTexts, ViewModel.Contributors, isContributor: true);
        MapCreditsItems(donorTexts, ViewModel.Donors, isContributor: false);
    }

    private void MapCreditsItems<T>(List<TextBlock> texts, IList<T> items, bool isContributor)
    {
        for (var i = 0; i < texts.Count; i++)
        {
            var tb = texts[i];
            if (!_hookedCreditsElements.Contains(tb))
            {
                tb.PointerEntered += (_, _) => _hoveredCreditsItem = tb;
                tb.PointerExited += (_, _) =>
                {
                    if (ReferenceEquals(_hoveredCreditsItem, tb)) _hoveredCreditsItem = null;
                };
                tb.Tapped += (_, args) =>
                {
                    args.Handled = true;
                    CloseCreditsButton.Focus(FocusState.Programmatic);
                    if (isContributor)
                    {
                        if (_contributorByElement.TryGetValue(tb, out var contributor))
                            ShowContributorCard(contributor);
                    }
                    else if (_donorByElement.TryGetValue(tb, out var donor))
                    {
                        ShowDonorCard(donor);
                    }
                };
                _hookedCreditsElements.Add(tb);
            }

            var item = items[i];
            if (isContributor && item is Contributor contributor)
            {
                _contributorByElement[tb] = contributor;
                _donorByElement.Remove(tb);
            }
            else if (!isContributor && item is Donor donor)
            {
                _donorByElement[tb] = donor;
                _contributorByElement.Remove(tb);
            }

            var scale = new ScaleTransform();
            tb.RenderTransformOrigin = new Point(0.5, 0.5);
            tb.RenderTransform = scale;

            var center = tb.TransformToVisual(CreditsPanel)
                .TransformPoint(new Point(tb.ActualWidth / 2, tb.ActualHeight / 2));
            _creditsVisuals.Add(new CreditsItemVisual
            {
                Element = tb,
                Scale = scale,
                CenterY = center.Y
            });
        }
    }

    private static List<TextBlock> CollectItemTextBlocks(DependencyObject root)
    {
        var result = new List<TextBlock>();
        Collect(root, result);
        return result;

        static void Collect(DependencyObject node, List<TextBlock> list)
        {
            var count = VisualTreeHelper.GetChildrenCount(node);
            for (var i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(node, i);
                if (child is TextBlock { Text.Length: > 0 } tb) list.Add(tb);
                Collect(child, list);
            }
        }
    }

    private void UpdateCreditsBackdropAndKaraoke(DateTime now)
    {
        if (_overlayState == CreditsOverlayState.NoSignal) return;

        EnsureCreditsVisuals();

        var containerHeight = CreditsScrollViewer.ActualHeight;
        if (containerHeight > 0)
        {
            var focusY = containerHeight * 0.5;
            var falloff = Math.Max(containerHeight * 0.34, 120);
            var anyHover = _hoveredCreditsItem != null;

            foreach (var item in _creditsVisuals)
            {
                var screenCenter = _creditsOffset + item.CenterY;
                var proximity = Math.Clamp(1.0 - Math.Abs(screenCenter - focusY) / falloff, 0, 1);
                var hovered = ReferenceEquals(item.Element, _hoveredCreditsItem);

                double opacity, scale;
                if (anyHover)
                {
                    if (hovered)
                    {
                        opacity = 1;
                        scale = 1.16;
                    }
                    else
                    {
                        opacity = 0.14 + 0.30 * proximity;
                        scale = 1.0;
                    }
                }
                else
                {
                    opacity = 0.24 + 0.76 * proximity;
                    scale = 1.0 + 0.10 * proximity;
                }

                item.Element.Opacity = opacity;
                item.Scale.ScaleX = scale;
                item.Scale.ScaleY = scale;
            }
        }

        UpdateSpectrumBars(now);
    }

    private void UpdateSpectrumBars(DateTime now)
    {
        if (_spectrumBars == null || _spectrumBars.Length == 0) return;

        float[]? data = null;
        if (_spectrumAnalyzer is { IsCapturing: true })
        {
            _spectrumAnalyzer.UpdateSmoothSpectrum();
            data = _spectrumAnalyzer.SmoothSpectrum;
        }

        var maxHeight = CreditsSpectrumPanel.ActualHeight;
        if (maxHeight <= 0) maxHeight = 260.0;

        if (data != null && data.Length > 0)
        {
            for (var i = 0; i < _spectrumBars.Length; i++)
            {
                var index = (int)((long)i * data.Length / _spectrumBars.Length);
                var value = Math.Clamp(data[index] * 4.0, 0.02, 1.0);
                _spectrumBars[i].Height = maxHeight * value;
            }
        }
        else
        {
            var t = _motionEnabled ? now.TimeOfDay.TotalMilliseconds / 1000.0 : 0.0;
            for (var i = 0; i < _spectrumBars.Length; i++)
            {
                var value = 0.10
                            + 0.08 * Math.Sin(t * 1.7 + i * 0.55)
                            + 0.05 * Math.Sin(t * 3.1 + i * 1.9)
                            + 0.03 * Math.Sin(t * 0.6 + i * 0.21);
                _spectrumBars[i].Height = maxHeight * Math.Clamp(value, 0.04, 1.0);
            }
        }
    }

    private void CrtStage_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        _visualsDirty = true;
        EnsureSpectrumBars(e.NewSize.Width);
    }

    private void EnsureSpectrumBars(double width)
    {
        if (width <= 0) return;

        if (_spectrumBars == null)
        {
            var brush = new SolidColorBrush(Color.FromArgb(255, 0xFF, 0xCC, 0x66));

            _spectrumBars = new Border[SpectrumBarCount];
            for (var i = 0; i < SpectrumBarCount; i++)
            {
                var bar = new Border
                {
                    Height = 2,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Background = brush,
                    CornerRadius = new CornerRadius(1, 1, 0, 0),
                    Margin = new Thickness(0, 0, 2, 0)
                };
                _spectrumBars[i] = bar;
                CreditsSpectrumPanel.Children.Add(bar);
            }
        }

        var barWidth = Math.Max(1, width / SpectrumBarCount - 2);
        foreach (var bar in _spectrumBars) bar.Width = barWidth;
    }

    private void StartSpectrum()
    {
        try
        {
            _spectrumAnalyzer ??= new SpectrumAnalyzerProvider();
            _spectrumAnalyzer.BarCount = SpectrumBarCount;
            _spectrumAnalyzer.Sensitivity = 100;
            _spectrumAnalyzer.DelayMs = 0;
            _spectrumAnalyzer.AudioSource = SpectrumAudioSource.SystemAudio;
            _spectrumAnalyzer.StartCapture();
        }
        catch
        {
            // Fall back to the animated static noise bars.
        }
    }

    private void StopSpectrumCapture()
    {
        try
        {
            if (_spectrumAnalyzer is { IsCapturing: true }) _spectrumAnalyzer.StopCapture();
        }
        catch
        {
        }
    }

    private void DisposeSpectrumAnalyzer()
    {
        StopSpectrumCapture();
        try { _spectrumAnalyzer?.Dispose(); } catch { }
        _spectrumAnalyzer = null;
    }

    // -------------------- Input: keyboard, wheel, scrubber, shake --------------------

    private void AboutControl_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (CrtOverlay.Visibility != Visibility.Visible) return;

        if (_overlayState == CreditsOverlayState.NoSignal)
        {
            if (!_dvdModeActive && e.Key == VirtualKey.D)
            {
                EnterDvdMode();
                e.Handled = true;
                return;
            }
            CloseCredits();
            e.Handled = true;
            return;
        }

        switch (e.Key)
        {
            case VirtualKey.Escape:
                CloseCredits();
                e.Handled = true;
                break;
            case VirtualKey.Space:
                if (!e.KeyStatus.WasKeyDown && _overlayState == CreditsOverlayState.Rolling)
                {
                    _isPaused = !_isPaused;
                    UpdateOsdSpeedUi();
                }
                e.Handled = true;
                break;
            case VirtualKey.Up:
                if (!e.KeyStatus.WasKeyDown && _overlayState == CreditsOverlayState.Rolling)
                {
                    _speedMultiplier = _speedMultiplier >= 4 ? 4 :
                        _speedMultiplier >= 2 ? 4 :
                        _speedMultiplier >= 1 ? 2 : 1;
                    _isPaused = false;
                    UpdateOsdSpeedUi();
                }
                e.Handled = true;
                break;
            case VirtualKey.Down:
                if (!e.KeyStatus.WasKeyDown && _overlayState == CreditsOverlayState.Rolling)
                {
                    _speedMultiplier = _speedMultiplier <= 0.5 ? 0.5 :
                        _speedMultiplier <= 1 ? 0.5 :
                        _speedMultiplier <= 2 ? 1 : 2;
                    _isPaused = false;
                    UpdateOsdSpeedUi();
                }
                e.Handled = true;
                break;
            case VirtualKey.Left:
                if (!e.KeyStatus.WasKeyDown && _overlayState == CreditsOverlayState.Rolling)
                {
                    _leftHoldFired = false;
                    _leftHoldTimer.Stop();
                    _leftHoldTimer.Start();
                }
                e.Handled = true;
                break;
            case VirtualKey.Right:
                if (!e.KeyStatus.WasKeyDown && _overlayState == CreditsOverlayState.Rolling)
                {
                    _rightHoldFired = false;
                    _rightHoldTimer.Stop();
                    _rightHoldTimer.Start();
                }
                e.Handled = true;
                break;
            case VirtualKey.R:
                if (!e.KeyStatus.WasKeyDown && _overlayState == CreditsOverlayState.Rolling)
                {
                    ToggleRewind();
                    e.Handled = true;
                }
                break;
        }
    }

    private void AboutControl_PreviewKeyUp(object sender, KeyRoutedEventArgs e)
    {
        if (CrtOverlay.Visibility != Visibility.Visible || _overlayState != CreditsOverlayState.Rolling) return;

        switch (e.Key)
        {
            case VirtualKey.Left:
                _leftHoldTimer.Stop();
                if (!_leftHoldFired)
                {
                    JumpChapter(-1);
                }
                else if (_rewindSource == CreditsRewindSource.HoldLeft)
                {
                    _isRewinding = false;
                    _rewindSource = CreditsRewindSource.None;
                    UpdateOsdSpeedUi();
                }
                e.Handled = true;
                break;
            case VirtualKey.Right:
                _rightHoldTimer.Stop();
                if (!_rightHoldFired)
                {
                    JumpChapter(1);
                }
                else
                {
                    _isFastForwardHeld = false;
                    UpdateOsdSpeedUi();
                }
                e.Handled = true;
                break;
        }
    }

    private void LeftHoldTimer_Tick(object? sender, object e)
    {
        _leftHoldTimer.Stop();
        if (_overlayState != CreditsOverlayState.Rolling) return;
        _leftHoldFired = true;
        _isPaused = false;
        _isRewinding = true;
        _rewindSource = CreditsRewindSource.HoldLeft;
        _reachedEndAt = default;
        UpdateOsdSpeedUi();
    }

    private void RightHoldTimer_Tick(object? sender, object e)
    {
        _rightHoldTimer.Stop();
        if (_overlayState != CreditsOverlayState.Rolling) return;
        _rightHoldFired = true;
        _isPaused = false;
        _isFastForwardHeld = true;
        UpdateOsdSpeedUi();
    }

    private void ToggleRewind()
    {
        if (_overlayState != CreditsOverlayState.Rolling) return;

        if (_isRewinding)
        {
            _isRewinding = false;
            _rewindSource = CreditsRewindSource.None;
        }
        else
        {
            _isPaused = false;
            _isRewinding = true;
            _rewindSource = CreditsRewindSource.RKey;
            _reachedEndAt = default;
        }
        UpdateOsdSpeedUi();
    }

    private void JumpChapter(int delta)
    {
        if (_overlayState != CreditsOverlayState.Rolling || !_creditsInitialized) return;

        var offsets = GetChapterOffsets();
        if (offsets.Length == 0) return;

        var current = 0;
        for (var i = 0; i < offsets.Length; i++)
        {
            if (_creditsOffset <= offsets[i] + 1) current = i;
            else break;
        }

        var targetIndex = Math.Clamp(current + delta, 0, offsets.Length - 1);
        _creditsOffset = Math.Clamp(offsets[targetIndex], _creditsEndOffset, _creditsStartOffset);
        _reachedEndAt = default;
        _isRewinding = false;
        _rewindSource = CreditsRewindSource.None;
        _isPaused = false;

        CrtOsdSpeed.Text = $"CH {targetIndex + 1}";
        _chapterOsdTimer.Stop();
        _chapterOsdTimer.Start();
        UpdateWhineState();
    }

    private double[] GetChapterOffsets()
    {
        if (CreditsPanel.ActualHeight <= 0) return [];
        var containerHeight = CreditsScrollViewer.ActualHeight;
        if (containerHeight <= 0) return [];

        var anchor = containerHeight * 0.2;
        var start = Math.Min(_creditsStartOffset, containerHeight);
        var end = _creditsEndOffset;

        double OffsetFor(FrameworkElement element)
        {
            var p = element.TransformToVisual(CreditsPanel).TransformPoint(new Point(0, 0));
            return Math.Clamp(anchor - p.Y, end, start);
        }

        return
        [
            start,
            OffsetFor(CreditsContributorsHeader),
            OffsetFor(CreditsPatronsHeader),
            OffsetFor(CreditsEpiloguePanel)
        ];
    }

    private void ChapterOsdTimer_Tick(object? sender, object e)
    {
        _chapterOsdTimer.Stop();
        UpdateOsdSpeedUi();
    }

    private void CrtOverlay_PointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        if (CrtOverlay.Visibility != Visibility.Visible) return;

        e.Handled = true;
        if (_overlayState != CreditsOverlayState.Rolling) return;

        var delta = e.GetCurrentPoint(CrtOverlay).Properties.MouseWheelDelta;
        if (delta == 0) return;

        if (_creditsInitialized)
        {
            _creditsOffset = Math.Clamp(_creditsOffset + delta * 0.9, _creditsEndOffset, _creditsStartOffset);
            _reachedEndAt = default;
            _isRewinding = false;
            _rewindSource = CreditsRewindSource.None;
            UpdateOsdSpeedUi();
        }
    }

    private void CrtOverlay_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (_overlayState != CreditsOverlayState.Rolling) return;
        _speedMultiplier = _speedMultiplier >= 2 ? 1 : 2;
        _isPaused = false;
        UpdateOsdSpeedUi();
        e.Handled = true;
    }

    private void CrtOverlay_Tapped(object sender, TappedRoutedEventArgs e)
    {
        CloseCreditsButton.Focus(FocusState.Programmatic);
        if (CrtInfoCard.Visibility == Visibility.Visible)
        {
            _infoCardTimer.Stop();
            CrtInfoCard.Visibility = Visibility.Collapsed;
        }
    }

    private void CrtScrubber_PointerEntered(object sender, PointerRoutedEventArgs e)
    {
        _isScrubberHovered = true;
        UpdateScrubberThumbVisual();
    }

    private void CrtScrubber_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        _isScrubberHovered = false;
        UpdateScrubberThumbVisual();
    }

    private void UpdateScrubberThumbVisual()
    {
        var active = _isScrubbing || _isScrubberHovered;
        CrtScrubThumb.Opacity = active ? 0.95 : 0.35;
        var scale = active ? 1.3 : 1.0;
        CrtScrubThumbScale.ScaleX = scale;
        CrtScrubThumbScale.ScaleY = scale;
    }

    private void CrtScrubber_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (_overlayState != CreditsOverlayState.Rolling) return;
        _isScrubbing = true;
        _isRewinding = false;
        _rewindSource = CreditsRewindSource.None;
        CrtScrubber.CapturePointer(e.Pointer);
        SeekFromScrubberPointer(e);
        UpdateScrubberThumbVisual();
        UpdateOsdSpeedUi();
        e.Handled = true;
    }

    private void CrtScrubber_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_isScrubbing) return;
        SeekFromScrubberPointer(e);
        e.Handled = true;
    }

    private void CrtScrubber_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_isScrubbing) return;
        _isScrubbing = false;
        CrtScrubber.ReleasePointerCapture(e.Pointer);
        _reachedEndAt = default;
        UpdateScrubberThumbVisual();
        UpdateOsdSpeedUi();
        e.Handled = true;
    }

    private void CrtScrubber_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!_creditsInitialized) return;
        UpdateTransport(_creditsStartOffset, _creditsEndOffset);
    }

    private void SeekFromScrubberPointer(PointerRoutedEventArgs e)
    {
        var width = CrtScrubber.ActualWidth;
        if (width <= 0 || !_creditsInitialized) return;

        var ratio = Math.Clamp(e.GetCurrentPoint(CrtScrubber).Position.X / width, 0, 1);
        _creditsOffset = _creditsStartOffset - ratio * (_creditsStartOffset - _creditsEndOffset);
        _reachedEndAt = default;
    }

    private void CrtOverlay_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_overlayState == CreditsOverlayState.Hidden || _overlayState == CreditsOverlayState.NoSignal) return;

        var position = e.GetCurrentPoint(CrtOverlay).Position;
        var now = DateTime.UtcNow;
        var dt = (now - _lastPointerMoveTime).TotalSeconds;

        if (dt > 0.001 && dt < 0.25)
        {
            _shakeAccumulated *= Math.Max(0.0, 1.0 - dt * 3.0);
            var dx = position.X - _lastPointerX;
            var dy = position.Y - _lastPointerY;
            _shakeAccumulated += Math.Sqrt(dx * dx + dy * dy);

            if (_shakeAccumulated > 160 && (now - _lastShakeTrigger).TotalSeconds > 1.5)
            {
                _shakeAccumulated = 0;
                _lastShakeTrigger = now;
                if (_motionEnabled && !_isScrubbing)
                {
                    _jitterUntil = now.AddMilliseconds(220);
                    if (Random.Shared.NextDouble() < 0.5)
                        ShowGlitch(TimeSpan.FromMilliseconds(140));
                }
            }
        }
        else if (dt > 0.3)
        {
            _shakeAccumulated = 0;
        }

        _lastPointerX = position.X;
        _lastPointerY = position.Y;
        _lastPointerMoveTime = now;
    }

    private void Credits_PointerEntered(object sender, PointerRoutedEventArgs e) => _isCreditsHovered = true;
    private void Credits_PointerExited(object sender, PointerRoutedEventArgs e) => _isCreditsHovered = false;

    // -------------------- Glitch / jitter / whine --------------------

    private void UpdateRandomGlitch(DateTime now)
    {
        if (!_motionEnabled || _glitchActive) return;
        if (now < _nextRandomGlitchAt) return;
        _nextRandomGlitchAt = now.AddSeconds(Random.Shared.Next(12, 24));
        ShowGlitch(TimeSpan.FromMilliseconds(Random.Shared.Next(350, 800)));
    }

    private void ShowGlitch(TimeSpan duration)
    {
        if (!_motionEnabled || _glitchActive) return;
        _glitchActive = true;

        CrtGlitchNoiseCanvas.Children.Clear();
        var width = CrtOverlay.ActualWidth;
        var height = CrtOverlay.ActualHeight;
        if (width > 0 && height > 0)
        {
            var stripes = Random.Shared.Next(6, 12);
            for (var i = 0; i < stripes; i++)
            {
                var rect = new Rectangle
                {
                    Width = width,
                    Height = Random.Shared.NextDouble() * 18 + 2,
                    Fill = new SolidColorBrush(Color.FromArgb((byte)Random.Shared.Next(30, 110), 255, 255, 255)),
                    Opacity = 0.8
                };
                Canvas.SetTop(rect, Random.Shared.NextDouble() * height);
                CrtGlitchNoiseCanvas.Children.Add(rect);
            }
        }

        CrtGlitchLayer.Visibility = Visibility.Visible;
        _glitchTimer.Stop();
        _glitchTimer.Interval = duration;
        _glitchTimer.Start();
    }

    private void GlitchTimer_Tick(object? sender, object e)
    {
        _glitchTimer.Stop();
        _glitchActive = false;
        CrtGlitchLayer.Visibility = Visibility.Collapsed;
        CrtGlitchNoiseCanvas.Children.Clear();
    }

    private void UpdateStageJitter(DateTime now)
    {
        if (now < _jitterUntil && _motionEnabled)
        {
            CrtStageTransform.X = Random.Shared.NextDouble() * 8 - 4;
            CrtStageTransform.Y = Random.Shared.NextDouble() * 2 - 1;
        }
        else if (CrtStageTransform.X != 0 || CrtStageTransform.Y != 0)
        {
            CrtStageTransform.X = 0;
            CrtStageTransform.Y = 0;
        }
    }

    private void UpdateWhineState()
    {
        var shouldPlay = _overlayState == CreditsOverlayState.Rolling &&
                         _motionEnabled &&
                         !_isPaused &&
                         !_isRewinding &&
                         !_isScrubbing &&
                         !_isCreditsHovered &&
                         (_speedMultiplier >= 2 || _isFastForwardHeld);

        if (shouldPlay == _whineActive) return;
        _whineActive = shouldPlay;

        if (shouldPlay)
        {
            try
            {
                _whine = new CrtWhinePlayer();
            }
            catch
            {
                _whine = null;
            }
        }
        else
        {
            _whine?.Dispose();
            _whine = null;
        }
    }

    private void UpdateOsdSpeedUi()
    {
        if (_overlayState == CreditsOverlayState.NoSignal) return;

        if (_isRewinding) CrtOsdSpeed.Text = "◀◀";
        else if (_isPaused) CrtOsdSpeed.Text = "❚❚";
        else if (_isFastForwardHeld) CrtOsdSpeed.Text = "▶▶";
        else CrtOsdSpeed.Text = _speedMultiplier == 1 ? "1×" : $"{_speedMultiplier:0.#}×";

        UpdateWhineState();
    }

    // -------------------- OSD / clocks / seasonal greeting --------------------

    private void GsmtcService_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(IGsmtcService.CurrentSongInfo) or nameof(IGsmtcService.CurrentIsPlaying)))
            return;

        var flash = e.PropertyName == nameof(IGsmtcService.CurrentSongInfo);
        var dispatcher = DispatcherQueue;
        if (dispatcher == null || dispatcher.HasThreadAccess)
            UpdateNowPlayingOsd(flash);
        else
            dispatcher.TryEnqueue(() => UpdateNowPlayingOsd(flash));
    }

    private void UpdateNowPlayingOsd(bool flash)
    {
        var song = _gsmtcService.CurrentSongInfo;
        string nowPlaying;
        if (song != null && !string.IsNullOrWhiteSpace(song.Title))
        {
            nowPlaying = string.IsNullOrWhiteSpace(song.Artist) ? song.Title : $"{song.Title} — {song.Artist}";
        }
        else
        {
            nowPlaying = "BetterLyrics — Thanks";
        }

        var template = L("AboutControlCreditsOsdNowPlaying");
        var text = string.IsNullOrEmpty(template) ? nowPlaying : string.Format(template, nowPlaying);
        if (CrtOsdNowPlaying.Text != text) CrtOsdNowPlaying.Text = text;
        CrtOsdPlayState.Text = _gsmtcService.CurrentIsPlaying ? "▶" : "❚❚";

        if (flash && _motionEnabled && CrtOverlay.Visibility == Visibility.Visible)
        {
            CrtOsd.Opacity = 0.35;
            _osdFlashTimer.Stop();
            _osdFlashTimer.Start();
        }

        UpdateOsdSpeedUi();
    }

    private void OsdFlashTimer_Tick(object? sender, object e)
    {
        _osdFlashTimer.Stop();
        CrtOsd.Opacity = 1;
    }

    private void ClockTimer_Tick(object? sender, object e)
    {
        UpdateCityClocks();
        UpdateSeasonalGreeting();

        if (_overlayState == CreditsOverlayState.NoSignal && _motionEnabled && !_dvdModeActive)
        {
            _noSignalBlinkOn = !_noSignalBlinkOn;
            CrtNoSignalTitle.Opacity = _noSignalBlinkOn ? 1 : 0.25;
        }
    }

    private void CrtCityBlock_PointerEntered(object sender, PointerRoutedEventArgs e)
        => CrtCityTitle.Text = L("AboutControlCreditsCityBetween");

    private void CrtCityBlock_PointerExited(object sender, PointerRoutedEventArgs e)
        => CrtCityTitle.Text = "Thunder Bay × 武汉";

    private static TimeZoneInfo? FindTimeZone(params string[] ids)
    {
        foreach (var id in ids)
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch
            {
            }
        }
        return null;
    }

    private void UpdateCityClocks()
    {
        if (ThunderBayTimeZone == null || WuhanTimeZone == null)
        {
            CrtCityTimes.Text = string.Empty;
            return;
        }

        var nowUtc = DateTime.UtcNow;
        var tbNow = TimeZoneInfo.ConvertTimeFromUtc(nowUtc, ThunderBayTimeZone);
        var whNow = TimeZoneInfo.ConvertTimeFromUtc(nowUtc, WuhanTimeZone);
        var diffHours = (int)Math.Round((WuhanTimeZone.GetUtcOffset(nowUtc) - ThunderBayTimeZone.GetUtcOffset(nowUtc)).TotalHours);

        var fireworks = IsNewYearSparkle(tbNow) || IsNewYearSparkle(whNow);
        var tbText = tbNow.ToString("HH:mm") + (fireworks ? " ✦" : "");
        var whText = whNow.ToString("HH:mm") + (fireworks ? " ✦" : "");

        var template = L("AboutControlCreditsCityTimes");
        var text = string.IsNullOrEmpty(template)
            ? $"Thunder Bay {tbText} · Wuhan {whText} · {diffHours} h apart"
            : string.Format(template, tbText, whText, diffHours);
        if (CrtCityTimes.Text != text) CrtCityTimes.Text = text;
    }

    private static bool IsNewYearSparkle(DateTime localNow) =>
        (localNow.Month == 12 && localNow.Day == 31 && localNow.Hour == 23 && localNow.Minute >= 59) ||
        (localNow.Month == 1 && localNow.Day == 1 && localNow.Hour == 0 && localNow.Minute == 0);

    private void UpdateSeasonalGreeting()
    {
        var today = DateTime.Now;
        string? text = null;

        if ((today.Month == 12 && today.Day == 31) || (today.Month == 1 && today.Day == 1))
        {
            text = L("AboutControlCreditsGreetingNewYear");
        }
        else if (today.Month == 6 && today.Day == 3)
        {
            var years = Math.Max(1, today.Year - 2025);
            var template = L("AboutControlCreditsGreetingAnniversary");
            text = string.IsNullOrEmpty(template) ? null : string.Format(template, years);
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            CrtSeasonalGreeting.Visibility = Visibility.Collapsed;
            CrtSeasonalGreeting.Text = string.Empty;
        }
        else
        {
            CrtSeasonalGreeting.Text = text;
            CrtSeasonalGreeting.Visibility = Visibility.Visible;
        }
    }

    // -------------------- DVD screensaver end scene --------------------

    private void DvdIdleTimer_Tick(object? sender, object e)
    {
        _dvdIdleTimer.Stop();
        EnterDvdMode();
    }

    private void EnterDvdMode()
    {
        if (_overlayState != CreditsOverlayState.NoSignal || _dvdModeActive) return;

        _dvdModeActive = true;
        _dvdIdleTimer.Stop();
        _dvdPerfectTimer.Stop();
        _dvdCornerCelebration = false;
        CrtDvdPerfectText.Visibility = Visibility.Collapsed;

        _dvdColorIndex = 0;
        ApplyDvdLogoColor();

        var width = CrtDvdScreen.ActualWidth;
        var height = CrtDvdScreen.ActualHeight;
        _dvdX = Math.Max(0, (width - CrtDvdLogo.Width) / 2);
        _dvdY = Math.Max(0, (height - CrtDvdLogo.Height) / 2);
        _dvdVx = Random.Shared.Next(2) == 0 ? 110 : -110;
        _dvdVy = Random.Shared.Next(2) == 0 ? 88 : -88;

        CrtDvdLogoTransform.X = _dvdX;
        CrtDvdLogoTransform.Y = _dvdY;
        CrtDvdScreen.Visibility = Visibility.Visible;
    }

    private void CrtDvdScreen_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!_dvdModeActive) return;
        var maxX = Math.Max(0, e.NewSize.Width - CrtDvdLogo.Width);
        var maxY = Math.Max(0, e.NewSize.Height - CrtDvdLogo.Height);
        _dvdX = Math.Clamp(_dvdX, 0, maxX);
        _dvdY = Math.Clamp(_dvdY, 0, maxY);
        CrtDvdLogoTransform.X = _dvdX;
        CrtDvdLogoTransform.Y = _dvdY;
    }

    private void UpdateDvdScreensaver(DateTime now, double dt)
    {
        if (!_dvdModeActive) return;

        var maxX = Math.Max(0, CrtDvdScreen.ActualWidth - CrtDvdLogo.Width);
        var maxY = Math.Max(0, CrtDvdScreen.ActualHeight - CrtDvdLogo.Height);
        if (maxX <= 0 || maxY <= 0) return;

        _dvdX += _dvdVx * dt;
        _dvdY += _dvdVy * dt;

        var bouncedX = false;
        var bouncedY = false;
        if (_dvdX <= 0)
        {
            _dvdX = 0;
            _dvdVx = Math.Abs(_dvdVx);
            bouncedX = true;
        }
        else if (_dvdX >= maxX)
        {
            _dvdX = maxX;
            _dvdVx = -Math.Abs(_dvdVx);
            bouncedX = true;
        }

        if (_dvdY <= 0)
        {
            _dvdY = 0;
            _dvdVy = Math.Abs(_dvdVy);
            bouncedY = true;
        }
        else if (_dvdY >= maxY)
        {
            _dvdY = maxY;
            _dvdVy = -Math.Abs(_dvdVy);
            bouncedY = true;
        }

        if (bouncedX || bouncedY)
        {
            _dvdColorIndex = (_dvdColorIndex + 1) % DvdLogoColors.Length;
            ApplyDvdLogoColor();

            const double cornerTolerance = 26;
            var nearCorner = (bouncedX && (_dvdY <= cornerTolerance || _dvdY >= maxY - cornerTolerance)) ||
                             (bouncedY && (_dvdX <= cornerTolerance || _dvdX >= maxX - cornerTolerance));
            if (nearCorner && (now - _dvdLastCornerHit).TotalSeconds > 2.5)
                OnDvdCornerHit(now);
        }

        CrtDvdLogoTransform.X = _dvdX;
        CrtDvdLogoTransform.Y = _dvdY;

        if (_dvdCornerCelebration)
        {
            var index = (int)((now - _dvdCornerCelebrationStart).TotalMilliseconds / 90) % DvdLogoColors.Length;
            ApplyDvdLogoColor(index);
        }
    }

    private void OnDvdCornerHit(DateTime now)
    {
        _dvdLastCornerHit = now;
        _dvdCornerCelebration = true;
        _dvdCornerCelebrationStart = now;

        CrtDvdPerfectText.Visibility = Visibility.Visible;
        _dvdPerfectTimer.Stop();
        _dvdPerfectTimer.Start();
    }

    private void DvdPerfectTimer_Tick(object? sender, object e)
    {
        _dvdPerfectTimer.Stop();
        _dvdCornerCelebration = false;
        CrtDvdPerfectText.Visibility = Visibility.Collapsed;
    }

    private void ApplyDvdLogoColor(int? index = null)
    {
        var color = DvdLogoColors[index ?? _dvdColorIndex];
        var brush = new SolidColorBrush(color);
        CrtDvdLogoText.Foreground = brush;
        CrtDvdLogoBadge.Background = brush;
    }

    // -------------------- Contributor / donor cards --------------------

    private void ShowContributorCard(Contributor contributor)
    {
        if (CrtOverlay.Visibility != Visibility.Visible || _overlayState == CreditsOverlayState.NoSignal) return;

        var badges = contributor.Badges ?? string.Empty;
        var roles = new List<string>();
        if (badges.Contains("💻", StringComparison.Ordinal)) roles.Add($"💻 {L("AboutControlCreditsRoleCode")}");
        if (badges.Contains("🌐", StringComparison.Ordinal)) roles.Add($"🌐 {L("AboutControlCreditsRoleI18n")}");
        if (badges.Contains("🧪", StringComparison.Ordinal)) roles.Add($"🧪 {L("AboutControlCreditsRoleQa")}");
        if (badges.Contains("📝", StringComparison.Ordinal)) roles.Add($"📝 {L("AboutControlCreditsRoleDocs")}");

        var builder = new StringBuilder();
        if (roles.Count > 0) builder.Append(string.Join("  ·  ", roles));
        if (builder.Length > 0) builder.Append('\n');
        builder.Append(L("AboutControlCreditsContributorThanks"));
        if (badges.Contains("🌐", StringComparison.Ordinal))
            builder.Append('\n').Append(L("AboutControlCreditsSecretLine"));

        ShowInfoCard(string.IsNullOrWhiteSpace(contributor.Header) ? "?" : contributor.Header, builder.ToString());
    }

    private void ShowDonorCard(Donor donor)
    {
        if (CrtOverlay.Visibility != Visibility.Visible || _overlayState == CreditsOverlayState.NoSignal) return;

        var name = donor.PatronName ?? "?";
        var anonymous = name.Contains('*');
        var body = anonymous ? L("AboutControlCreditsAnonymousDonor") : L("AboutControlCreditsDonorThanks");
        if (!string.IsNullOrWhiteSpace(donor.Date)) body += $"\n{donor.Date}";
        ShowInfoCard(name, body);
    }

    private void ShowInfoCard(string title, string body)
    {
        CrtInfoTitle.Text = title;
        CrtInfoBody.Text = body;
        CrtInfoCard.Visibility = Visibility.Visible;
        _infoCardTimer.Stop();
        _infoCardTimer.Start();
    }

    private void InfoCardTimer_Tick(object? sender, object e)
    {
        _infoCardTimer.Stop();
        CrtInfoCard.Visibility = Visibility.Collapsed;
    }

    private void CrtNoSignal_Tapped(object sender, TappedRoutedEventArgs e)
    {
        if (_overlayState != CreditsOverlayState.NoSignal) return;
        e.Handled = true;
        CloseCredits();
    }

    private static Grid CreateColorBarsGrid()
    {
        var grid = new Grid();
        Color[] colors =
        [
            Color.FromArgb(255, 255, 255, 255),
            Color.FromArgb(255, 255, 255, 0),
            Color.FromArgb(255, 0, 255, 255),
            Color.FromArgb(255, 0, 255, 0),
            Color.FromArgb(255, 255, 0, 255),
            Color.FromArgb(255, 255, 0, 0),
            Color.FromArgb(255, 0, 0, 255)
        ];

        for (var i = 0; i < colors.Length; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var rect = new Rectangle { Fill = new SolidColorBrush(colors[i]) };
            Grid.SetColumn(rect, i);
            grid.Children.Add(rect);
        }

        return grid;
    }

    // -------------------- Existing About page handlers --------------------

    private async void CrashDumpActionButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag } button) return;
        var enabled = string.Equals(tag, "enable", StringComparison.Ordinal);

        button.IsEnabled = false;
        try
        {
            await ViewModel.SetCrashDumpCollectionEnabledAsync(enabled);
        }
        finally
        {
            button.IsEnabled = true;
        }
    }

    private async void OpenSourceLicensesButton_Click(object sender, RoutedEventArgs e)
    {
        var document = TryLoadThirdPartyNotices();
        if (document is null || document.Packages.Count == 0)
        {
            await ShowPlainTextLicensesAsync();
            return;
        }

        var picker = new ComboBox
        {
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        picker.Items.Add(new ComboBoxItem
        {
            Content = $"{_localizationService.GetLocalizedString("AboutControlLicensesPackages")} ({document.Packages.Count})"
        });
        foreach (var section in document.Sections)
            picker.Items.Add(new ComboBoxItem { Content = section.Title, Tag = section });
        picker.SelectedIndex = 0;

        if (Resources["ThirdPartyPackageTemplate"] is not DataTemplate packageTemplate)
        {
            await ShowPlainTextLicensesAsync();
            return;
        }

        var packagesView = new ListView
        {
            ItemsSource = document.Packages,
            ItemTemplate = packageTemplate,
            SelectionMode = ListViewSelectionMode.None,
            IsItemClickEnabled = false
        };

        var licenseText = new TextBlock
        {
            IsTextSelectionEnabled = true,
            TextWrapping = TextWrapping.Wrap,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 12
        };

        var licenseView = new ScrollViewer
        {
            Padding = new Thickness(8),
            Visibility = Visibility.Collapsed,
            Content = licenseText
        };

        var host = new Grid();
        host.Children.Add(packagesView);
        host.Children.Add(licenseView);

        picker.SelectionChanged += (_, _) =>
        {
            if (picker.SelectedItem is not ComboBoxItem { Tag: ThirdPartyLicenseSection section })
            {
                packagesView.Visibility = Visibility.Visible;
                licenseView.Visibility = Visibility.Collapsed;
                return;
            }

            licenseText.Text = section.Text;
            packagesView.Visibility = Visibility.Collapsed;
            licenseView.Visibility = Visibility.Visible;
            licenseView.ChangeView(null, 0, null);
        };

        var layout = new Grid { Height = 440, RowSpacing = 8 };
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(picker, 0);
        Grid.SetRow(host, 1);
        layout.Children.Add(picker);
        layout.Children.Add(host);

        var dialog = new ContentDialog
        {
            Title = _localizationService.GetLocalizedString("AboutControlOpenSource/Header"),
            Content = layout,
            CloseButtonText = _localizationService.GetLocalizedString("Close") ?? string.Empty,
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };

        await dialog.ShowAsync();
    }

    private async Task ShowPlainTextLicensesAsync()
    {
        var viewer = new ScrollViewer
        {
            Height = 480,
            Padding = new Thickness(8),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollMode = ScrollMode.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollMode = ScrollMode.Auto,
            Content = new TextBlock
            {
                Text = ReadBundledLicenses(),
                IsTextSelectionEnabled = true,
                TextWrapping = TextWrapping.Wrap,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 12
            }
        };

        var dialog = new ContentDialog
        {
            Title = _localizationService.GetLocalizedString("AboutControlOpenSource/Header"),
            Content = viewer,
            CloseButtonText = _localizationService.GetLocalizedString("Close") ?? string.Empty,
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };

        await dialog.ShowAsync();
    }

    private static ThirdPartyNoticesDocument? TryLoadThirdPartyNotices()
    {
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "THIRD-PARTY-NOTICES.json");
            if (!File.Exists(path)) return null;

            return JsonSerializer.Deserialize<ThirdPartyNoticesDocument>(
                File.ReadAllText(path),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private string ReadBundledLicenses()
    {
        var baseDirectory = AppContext.BaseDirectory;
        var license = ReadTextFile(Path.Combine(baseDirectory, "LICENSE"));
        var notices = ReadTextFile(Path.Combine(baseDirectory, "THIRD-PARTY-NOTICES.md"));

        if (license is null && notices is null)
            return _localizationService.GetLocalizedString("AboutControlOpenSourceMissing");

        var builder = new StringBuilder();
        if (license is not null) builder.AppendLine(license.TrimEnd());
        if (notices is not null)
        {
            if (builder.Length > 0) builder.AppendLine().AppendLine(new string('-', 60)).AppendLine();
            builder.Append(notices.TrimEnd());
        }

        return builder.ToString();
    }

    private static string? ReadTextFile(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void AlipayWeChatPayButton_Click(object sender, RoutedEventArgs e)
    {
        AlipayWeChatPayFlyout.ShowAt(AlipayWeChatPayButton);
    }

    private void QQGroupButton_Click(object sender, RoutedEventArgs e)
    {
        QQGroupFlyout.ShowAt(QQGroupButton);
    }

    private async void ImportSettingsButton_Click(object sender, RoutedEventArgs e)
    {
        var localizationService = Ioc.Default.GetRequiredService<ILocalizationService>();
        var confirmed = await ConfirmDialogHelper.ShowConfirmAsync(
            XamlRoot,
            localizationService.GetLocalizedString("ImportSettingsConfirmTitle"),
            localizationService.GetLocalizedString("ImportSettingsConfirmDescription"));
        if (!confirmed) return;

        ViewModel.ImportSettingsCommand.Execute(null);
    }

    private async void ClearCacheButton_Click(object sender, RoutedEventArgs e)
    {
        var localizationService = Ioc.Default.GetRequiredService<ILocalizationService>();
        var confirmed = await ConfirmDialogHelper.ShowConfirmAsync(
            XamlRoot,
            localizationService.GetLocalizedString("ClearCacheConfirmTitle"),
            localizationService.GetLocalizedString("ClearCacheConfirmDescription"));
        if (!confirmed) return;

        ViewModel.ClearCacheFilesCommand.Execute(null);
    }
}
