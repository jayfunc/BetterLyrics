using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.ViewModels;
using BetterLyrics.WinUI3.Helpers;
using BetterLyrics.WinUI3.Models;
using BetterLyrics.WinUI3.Renderer;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.Graphics.Canvas.UI;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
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
    private const double CreditsBaseSpeed = 40.0; // virtual pixels per second at 1x
    private const double RewindSpeed = 3.0;
    private const int DirectorCutWatchThreshold = 2;
    private const double CloseAnimationSeconds = 0.55;
    private const double PowerOnSeconds = 0.42;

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
                    if (_phase > Math.PI * 2)
                    {
                        _phase -= Math.PI * 2;
                    }

                    buffer[i] = (float)Math.Sin(_phase) * _gain;
                }
                return buffer.Length;
            }
        }
    }

    // -------------------- Overlay state --------------------

    private readonly CrtCreditsRenderer _crtRenderer = new();
    private readonly CrtDrawState _crtState = new();

    private CreditsOverlayState _overlayState = CreditsOverlayState.Hidden;
    private bool _motionEnabled = true;
    private bool _closing;
    private DateTime _openAt;
    private DateTime _closeStartedAt;

    private double _creditsOffset;
    private bool _creditsInitialized;
    private double _creditsStartOffset;
    private double _creditsEndOffset;
    private DateTime _lastRenderTime = DateTime.UtcNow;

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
    private DateTime _glitchStart;
    private DateTime _glitchUntil;
    private float _glitchSeed;
    private float _glitchDepth = 1f;
    private DateTime _osdFlashUntil;
    private DateTime _chapterOsdUntil;
    private DateTime _infoCardUntil;
    private DateTime _dvdPerfectUntil;
    private string _chapterOsdText = "";
    private float _scrubProgress;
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

    private bool _dvdModeActive;
    private double _dvdX;
    private double _dvdY;
    private double _dvdVx;
    private double _dvdVy;
    private int _dvdColorIndex;
    private bool _dvdCornerCelebration;
    private DateTime _dvdCornerCelebrationStart;
    private DateTime _dvdLastCornerHit;

    private CrtControlHover _hoverControl = CrtControlHover.None;
    private int _hoveredCreditIndex = -1;

    private string _contributorsHeader = "";
    private string _patronsHeader = "";
    private string _directorHeader = "";
    private string _directorBody = "";
    private string _secretLine = "";
    private string _psLine = "";
    private string _controlsHintText = "";
    private string _controlsHintTitle = "";
    private string _exitHintText = "";
    private string _noSignalTitle = "";
    private string _noSignalUnlockText = "";
    private bool _noSignalUnlockVisible;
    private string _dvdPerfectText = "";
    private string _seasonalGreeting = "";
    private string _osdPlayState = "PLAY";
    private string _osdSpeed = "SP";
    private string _osdNowPlaying = "";
    private string _infoCardTitle = "";
    private string _infoCardBody = "";
    private bool _infoCardVisible;
    private string _timeText = "00:00 / 00:00";

    private readonly DispatcherTimer _longPressTimer = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private readonly DispatcherTimer _clockTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _leftHoldTimer = new() { Interval = TimeSpan.FromMilliseconds(450) };
    private readonly DispatcherTimer _rightHoldTimer = new() { Interval = TimeSpan.FromMilliseconds(450) };
    private readonly DispatcherTimer _dvdIdleTimer = new() { Interval = TimeSpan.FromSeconds(3) };

    private CrtWhinePlayer? _whine;
    private bool _whineActive;
    private bool _collectionsSubscribed;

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
        ? "ms-appx:///Assets/Logos/Logo.Dev.png"
        : "ms-appx:///Assets/Logos/Logo.png");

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
        CrtCanvas.IsTabStop = true;
        CrtCanvas.UseSystemFocusVisuals = false;
        CrtCanvas.LostFocus += CrtCanvas_LostFocus;

        _longPressTimer.Tick += LongPressTimer_Tick;
        _clockTimer.Tick += ClockTimer_Tick;
        _leftHoldTimer.Tick += LeftHoldTimer_Tick;
        _rightHoldTimer.Tick += RightHoldTimer_Tick;
        _dvdIdleTimer.Tick += DvdIdleTimer_Tick;

        PlayCreditsButton.PointerPressed += PlayCreditsButton_PointerPressed;
        PlayCreditsButton.PointerReleased += PlayCreditsButton_PointerReleased;
        PlayCreditsButton.PointerCaptureLost += PlayCreditsButton_PointerReleased;
        PlayCreditsButton.PointerExited += PlayCreditsButton_PointerReleased;

        ApplyCreditsLocalization();
    }

    private void CrtCanvas_LostFocus(object sender, RoutedEventArgs e)
    {
        if (CrtOverlay.Visibility != Visibility.Visible || _closing)
        {
            return;
        }

        // Pointer taps on the canvas hand keyboard focus to the page's ScrollViewer;
        // pull it straight back so the credits shortcuts keep working.
        DispatcherQueue?.TryEnqueue(() =>
        {
            if (CrtOverlay.Visibility != Visibility.Visible || _closing)
            {
                return;
            }

            if (!ReferenceEquals(FocusManager.GetFocusedElement(XamlRoot), CrtCanvas))
            {
                CrtCanvas.Focus(FocusState.Programmatic);
            }
        });
    }

    protected override void BindGeneratedControls()
    {
        Bindings?.Update();
        SubscribeCreditsCollections();
        _seasonalGreeting = ComputeSeasonalGreeting();
        ApplyCreditsLocalization();
    }

    protected override void UnbindGeneratedControls()
    {
        Bindings?.StopTracking();
    }

    protected override void OnUnloaded()
    {
        UnsubscribeCreditsCollections();
        CleanupCreditsOverlay(forceHide: true);
        _whine?.Dispose();
        _whine = null;
        _whineActive = false;
    }

    private string L(string key) => _localizationService.GetLocalizedString(key);

    private void ApplyCreditsLocalization()
    {
        _exitHintText = L("AboutControlCreditsExitHint");
        _noSignalTitle = L("AboutControlCreditsNoSignal");
        _psLine = L("AboutControlCreditsPs");
        _secretLine = L("AboutControlCreditsSecretLine");
        _directorHeader = L("AboutControlCreditsDirectorHeader");
        _directorBody = L("AboutControlCreditsDirectorBody");
        _controlsHintText = L("AboutControlCreditsControlsHint");
        _controlsHintTitle = L("LayoutEditorControlHelpButton/Content");
        _dvdPerfectText = L("AboutControlCreditsDvdPerfect");
        _contributorsHeader = L("SetingsPageContributors/Text");
        _patronsHeader = L("SettingsPagePatrons/Text");
        PushRendererContent();
    }

    private void PushRendererContent()
    {
        var vm = DataContext is AboutControlViewModel viewModel ? viewModel : null;
        var general = _settingsService.AppSettings.GeneralSettings;
        var rewardUnlocked = general.CreditsWatchCount > 0;
        _crtRenderer.SetContent(
            vm?.Contributors?.ToList() ?? [],
            vm?.Donors?.ToList() ?? [],
            vm?.PurchasedUsersText ?? "",
            _contributorsHeader,
            _patronsHeader,
            general.CreditsWatchCount >= DirectorCutWatchThreshold,
            _directorHeader,
            _directorBody,
            BetterLyrics.Core.Constants.App.AppName,
            "曲拨心弦，词落云笺",
            "Thunder Bay × 武汉",
            _seasonalGreeting,
            "© 2025-2026 The BetterLyrics Contributors. All rights reserved.",
            "Licensed under GPL-3.0",
            "Thank you for using and supporting BetterLyrics.",
            _secretLine,
            rewardUnlocked ? _psLine : "");
    }

    private void SubscribeCreditsCollections()
    {
        if (_collectionsSubscribed)
        {
            return;
        }

        ViewModel.Contributors.CollectionChanged += CreditsCollectionChanged;
        ViewModel.Donors.CollectionChanged += CreditsCollectionChanged;
        _collectionsSubscribed = true;
    }

    private void UnsubscribeCreditsCollections()
    {
        if (!_collectionsSubscribed)
        {
            return;
        }

        ViewModel.Contributors.CollectionChanged -= CreditsCollectionChanged;
        ViewModel.Donors.CollectionChanged -= CreditsCollectionChanged;
        _collectionsSubscribed = false;
    }

    private void CreditsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => PushRendererContent();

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
        if (CrtOverlay.Visibility == Visibility.Visible)
        {
            return;
        }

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
        if (!_playButtonPressed || CrtOverlay.Visibility == Visibility.Visible)
        {
            return;
        }

        _suppressCreditsClickUntil = DateTime.UtcNow.AddMilliseconds(900);
        OpenCredits(rewind: true);
    }

    private void PlayCreditsButton_Click(object sender, RoutedEventArgs e)
    {
        if (DateTime.UtcNow <= _suppressCreditsClickUntil)
        {
            return;
        }

        OpenCredits(rewind: false);
    }

    private void OpenCredits(bool rewind)
    {
        if (CrtOverlay.Visibility == Visibility.Visible)
        {
            return;
        }

        var now = DateTime.UtcNow;
        _motionEnabled = ResolveMotionEnabled();
        _creditsInitialized = false;
        _creditsOffset = CurrentVirtualHeight();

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
        _hoveredCreditIndex = -1;
        _hoverControl = CrtControlHover.None;
        _noSignalBlinkOn = true;
        _leftHoldFired = false;
        _rightHoldFired = false;
        _playButtonPressed = false;
        _shakeAccumulated = 0;
        _lastPointerMoveTime = default;
        _dvdModeActive = false;
        _dvdCornerCelebration = false;
        _dvdPerfectUntil = default;
        _infoCardVisible = false;
        _infoCardUntil = default;
        _noSignalUnlockVisible = false;
        _noSignalUnlockText = "";
        _chapterOsdText = "";
        _chapterOsdUntil = default;
        _osdFlashUntil = default;
        _glitchStart = default;
        _glitchUntil = default;
        _scrubProgress = 0f;
        _timeText = "00:00 / 00:00";

        _openAt = now;
        _lastRenderTime = now;
        _overlayState = _motionEnabled ? CreditsOverlayState.Intro : CreditsOverlayState.Rolling;
        _nextRandomGlitchAt = now.AddSeconds(Random.Shared.Next(12, 24));

        _seasonalGreeting = ComputeSeasonalGreeting();
        UpdateNowPlayingOsd(flash: false);
        UpdateOsdSpeedUi();
        ApplyCreditsLocalization();

        _gsmtcService.PropertyChanged -= GsmtcService_PropertyChanged;
        _gsmtcService.PropertyChanged += GsmtcService_PropertyChanged;
        _clockTimer.Stop();
        _clockTimer.Start();
        _dvdIdleTimer.Stop();

        CrtOverlay.Visibility = Visibility.Visible;
        CrtCanvas.Focus(FocusState.Programmatic);

        CompositionTarget.Rendering -= CompositionTarget_Rendering;
        CompositionTarget.Rendering += CompositionTarget_Rendering;

        PopulateCrtState(now);
        CrtCanvas.Invalidate();
    }

    private void CloseCredits()
    {
        if (_overlayState == CreditsOverlayState.Hidden || _closing)
        {
            return;
        }

        var now = DateTime.UtcNow;
        _closing = true;
        _closeStartedAt = now;

        _leftHoldTimer.Stop();
        _rightHoldTimer.Stop();
        _isRewinding = false;
        _rewindSource = CreditsRewindSource.None;
        _isFastForwardHeld = false;
        _isScrubbing = false;
        _dvdIdleTimer.Stop();
        _infoCardVisible = false;
        _hoverControl = CrtControlHover.None;
        _hoveredCreditIndex = -1;

        if (!_motionEnabled)
        {
            FinishCloseCredits();
            return;
        }

        PopulateCrtState(now);
        CrtCanvas.Invalidate();
    }

    private void FinishCloseCredits()
    {
        _closing = false;
        _creditsInitialized = false;
        _overlayState = CreditsOverlayState.Hidden;
        CleanupCreditsOverlay(forceHide: true);
    }

    private void CleanupCreditsOverlay(bool forceHide)
    {
        _longPressTimer.Stop();
        _clockTimer.Stop();
        _leftHoldTimer.Stop();
        _rightHoldTimer.Stop();
        _dvdIdleTimer.Stop();

        CompositionTarget.Rendering -= CompositionTarget_Rendering;
        _gsmtcService.PropertyChanged -= GsmtcService_PropertyChanged;

        _overlayState = CreditsOverlayState.Hidden;
        _closing = false;
        _isScrubbing = false;
        _isScrubberHovered = false;
        _isRewinding = false;
        _rewindSource = CreditsRewindSource.None;
        _isFastForwardHeld = false;
        _isPaused = false;
        _hoveredCreditIndex = -1;
        _hoverControl = CrtControlHover.None;
        _glitchUntil = default;
        _dvdModeActive = false;
        _dvdCornerCelebration = false;
        _infoCardVisible = false;
        _noSignalUnlockVisible = false;

        _whine?.Dispose();
        _whine = null;
        _whineActive = false;

        if (forceHide)
        {
            CrtOverlay.Visibility = Visibility.Collapsed;
        }
    }

    // -------------------- Canvas draw --------------------

    private void CrtCanvas_CreateResources(CanvasControl sender, CanvasCreateResourcesEventArgs args)
    {
        args.TrackAsyncAction(_crtRenderer.LoadResourcesAsync(sender).AsAsyncAction());
    }

    private void CrtCanvas_Draw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        if (CrtOverlay.Visibility != Visibility.Visible)
        {
            return;
        }

        _crtRenderer.Draw(sender, args.DrawingSession, _crtState);
    }

    // -------------------- Render loop --------------------

    private void CompositionTarget_Rendering(object? sender, object e)
    {
        var now = DateTime.UtcNow;
        var dt = Math.Clamp((now - _lastRenderTime).TotalSeconds, 0.0, 0.05);
        _lastRenderTime = now;

        if (_closing)
        {
            if (now >= _closeStartedAt.AddSeconds(CloseAnimationSeconds))
            {
                FinishCloseCredits();
                return;
            }
            PopulateCrtState(now);
            CrtCanvas.Invalidate();
            return;
        }

        if (_overlayState == CreditsOverlayState.Intro &&
            now >= _openAt.AddSeconds(CrtCreditsRenderer.IntroDurationSeconds))
        {
            _overlayState = CreditsOverlayState.Rolling;
            _creditsInitialized = false;
            _reachedEndAt = default;
        }

        GetScrollBounds(out var startOffset, out var endOffset);

        if (_overlayState == CreditsOverlayState.Rolling)
        {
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
                    UpdateOsdSpeedUi();
                }
            }
            UpdateCreditsScroll(now, dt, startOffset, endOffset);
            UpdateRandomGlitch(now);
            UpdateTransport();
        }

        UpdateDvdScreensaver(now, dt);
        UpdateWhineState();
        PopulateCrtState(now);
        CrtCanvas.Invalidate();
    }

    private float CurrentVirtualHeight() =>
        CrtCreditsRenderer.VirtualHeightFor((float)CrtCanvas.ActualWidth, (float)CrtCanvas.ActualHeight);

    private void GetScrollBounds(out double startOffset, out double endOffset)
    {
        var containerHeight = (double)CurrentVirtualHeight();
        startOffset = containerHeight;
        var panelHeight = (double)_crtRenderer.ContentHeight;
        if (panelHeight <= 0)
        {
            endOffset = startOffset;
        }
        else
        {
            endOffset = containerHeight * 0.86 - panelHeight;
            if (endOffset > startOffset)
            {
                endOffset = startOffset;
            }
        }
        _creditsStartOffset = startOffset;
        _creditsEndOffset = endOffset;
    }

    private void UpdateCreditsScroll(DateTime now, double dt, double startOffset, double endOffset)
    {
        if (_isScrubbing)
        {
            return;
        }

        if (_isPaused)
        {
            if (_creditsOffset > endOffset + 0.5)
            {
                _reachedEndAt = default;
            }

            return;
        }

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

        var speed = _speedMultiplier * (_isFastForwardHeld ? 2.0 : 1.0);
        _creditsOffset -= CreditsBaseSpeed * speed * dt;

        if (_creditsOffset <= endOffset)
        {
            _creditsOffset = endOffset;
            if (_reachedEndAt == default)
            {
                _reachedEndAt = now;
            }
            else if ((now - _reachedEndAt).TotalSeconds >= 3.0)
            {
                ShowNoSignal();
            }
        }
        else
        {
            _reachedEndAt = default;
        }
    }

    private void UpdateTransport()
    {
        var start = _creditsStartOffset;
        var end = _creditsEndOffset;
        var travel = start - end;
        var progress = travel > 1 ? Math.Clamp((start - _creditsOffset) / travel, 0, 1) : 1;
        var totalSeconds = travel > 1 ? travel / CreditsBaseSpeed : 0;
        var currentSeconds = progress * totalSeconds;
        _timeText = $"{FormatTime(currentSeconds)} / {FormatTime(totalSeconds)}";
        _scrubProgress = (float)progress;
    }

    private static string FormatTime(double seconds)
    {
        var time = TimeSpan.FromSeconds(Math.Max(0, Math.Round(seconds)));
        return $"{(int)time.TotalMinutes:00}:{time.Seconds:00}";
    }

    private void ShowNoSignal()
    {
        if (_overlayState != CreditsOverlayState.Rolling)
        {
            return;
        }

        _overlayState = CreditsOverlayState.NoSignal;
        _isPaused = true;
        _isRewinding = false;
        _rewindSource = CreditsRewindSource.None;
        _isFastForwardHeld = false;
        _isScrubbing = false;
        _reachedEndAt = default;

        _infoCardVisible = false;
        _hoveredCreditIndex = -1;
        _hoverControl = CrtControlHover.None;

        var general = _settingsService.AppSettings.GeneralSettings;
        var firstUnlock = general.CreditsWatchCount == 0;
        general.CreditsWatchCount += 1;

        if (firstUnlock)
        {
            var presetName = L("SettingsPageVisualStylePresetAmberCrt/Content");
            var template = L("AboutControlCreditsUnlocked");
            _noSignalUnlockText = string.IsNullOrEmpty(template) ? presetName : string.Format(template, presetName);
            _noSignalUnlockVisible = true;
        }
        else
        {
            _noSignalUnlockText = "";
            _noSignalUnlockVisible = false;
        }

        _noSignalBlinkOn = true;
        _dvdIdleTimer.Stop();
        if (_motionEnabled)
        {
            _dvdIdleTimer.Start();
        }

        UpdateOsdSpeedUi();
    }

    // -------------------- Chapters --------------------

    private double[] GetChapterOffsets()
    {
        if (_crtRenderer.ContentHeight <= 0)
        {
            return [];
        }

        var containerHeight = (double)CurrentVirtualHeight();
        var anchor = containerHeight * 0.2;
        var start = _creditsStartOffset;
        var end = _creditsEndOffset;

        double OffsetFor(float contentY) => Math.Clamp(anchor - contentY, end, start);

        return
        [
            start,
            OffsetFor(_crtRenderer.ContributorsHeaderTop),
            OffsetFor(_crtRenderer.PatronsHeaderTop),
            OffsetFor(_crtRenderer.EpilogueTop)
        ];
    }

    private void ApplyChapter(int index)
    {
        var offsets = GetChapterOffsets();
        if (offsets.Length == 0)
        {
            return;
        }

        index = Math.Clamp(index, 0, offsets.Length - 1);
        _creditsOffset = Math.Clamp(offsets[index], _creditsEndOffset, _creditsStartOffset);
        _reachedEndAt = default;
        _isRewinding = false;
        _rewindSource = CreditsRewindSource.None;

        _chapterOsdText = $"CH {index + 1}";
        _chapterOsdUntil = DateTime.UtcNow.AddMilliseconds(1200);
        UpdateOsdSpeedUi();
    }

    private void JumpChapter(int delta)
    {
        if (_overlayState != CreditsOverlayState.Rolling || !_creditsInitialized)
        {
            return;
        }

        var offsets = GetChapterOffsets();
        if (offsets.Length == 0)
        {
            return;
        }

        var current = 0;
        for (var i = 0; i < offsets.Length; i++)
        {
            if (_creditsOffset <= offsets[i] + 1)
            {
                current = i;
            }
            else
            {
                break;
            }
        }

        ApplyChapter(Math.Clamp(current + delta, 0, offsets.Length - 1));
    }

    // -------------------- Input: keyboard, wheel, scrubber, shake --------------------

    private void AboutControl_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (CrtOverlay.Visibility != Visibility.Visible)
        {
            return;
        }

        if (_closing)
        {
            e.Handled = true;
            return;
        }

        if (_overlayState == CreditsOverlayState.NoSignal)
        {
            if (!e.KeyStatus.WasKeyDown && !_dvdModeActive && e.Key == VirtualKey.D)
            {
                EnterDvdMode();
                e.Handled = true;
                return;
            }
            if (!e.KeyStatus.WasKeyDown)
            {
                CloseCredits();
            }

            e.Handled = true;
            return;
        }

        if (_overlayState == CreditsOverlayState.Intro)
        {
            if (!e.KeyStatus.WasKeyDown && e.Key == VirtualKey.Escape)
            {
                CloseCredits();
            }

            e.Handled = e.Key == VirtualKey.Escape;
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
        if (CrtOverlay.Visibility != Visibility.Visible || _overlayState != CreditsOverlayState.Rolling)
        {
            return;
        }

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
        if (_overlayState != CreditsOverlayState.Rolling)
        {
            return;
        }

        _leftHoldFired = true;
        _isRewinding = true;
        _rewindSource = CreditsRewindSource.HoldLeft;
        _reachedEndAt = default;
        UpdateOsdSpeedUi();
    }

    private void RightHoldTimer_Tick(object? sender, object e)
    {
        _rightHoldTimer.Stop();
        if (_overlayState != CreditsOverlayState.Rolling)
        {
            return;
        }

        _rightHoldFired = true;
        _isFastForwardHeld = true;
        UpdateOsdSpeedUi();
    }

    private void ToggleRewind()
    {
        if (_overlayState != CreditsOverlayState.Rolling)
        {
            return;
        }

        if (_isRewinding)
        {
            _isRewinding = false;
            _rewindSource = CreditsRewindSource.None;
        }
        else
        {
            _isRewinding = true;
            _rewindSource = CreditsRewindSource.RKey;
            _reachedEndAt = default;
        }
        UpdateOsdSpeedUi();
    }

    private Point GetCanvasPoint(PointerRoutedEventArgs e) => e.GetCurrentPoint(CrtCanvas).Position;

    private bool TryMapToVirtual(Point canvasPoint, out Point virtualPoint)
    {
        var width = CrtCanvas.ActualWidth;
        var height = CrtCanvas.ActualHeight;
        if (width <= 1 || height <= 1)
        {
            virtualPoint = default;
            return false;
        }

        var scale = CrtCreditsRenderer.VirtualWidth / width;
        virtualPoint = new Point(canvasPoint.X * scale, canvasPoint.Y * scale);
        return true;
    }

    private CrtControlHover HitTestControls(Point p)
    {
        if (_overlayState != CreditsOverlayState.Rolling || !TryMapToVirtual(p, out var vp))
        {
            return CrtControlHover.None;
        }

        if (CrtCreditsRenderer.HitTestCloseButton((float)vp.X, (float)vp.Y))
        {
            return CrtControlHover.CloseButton;
        }

        if (CrtCreditsRenderer.HitTestHelpButton((float)vp.X, (float)vp.Y, CurrentVirtualHeight()))
        {
            return CrtControlHover.HelpButton;
        }

        return CrtControlHover.None;
    }

    private void CrtCanvas_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (CrtOverlay.Visibility != Visibility.Visible)
        {
            return;
        }

        var now = DateTime.UtcNow;

        if (!_closing)
        {
            var p = GetCanvasPoint(e);
            _hoverControl = _overlayState == CreditsOverlayState.Rolling ? HitTestControls(p) : CrtControlHover.None;

            var overGlass = TryMapToVirtual(p, out var vp);
            var overScrubber = overGlass && _overlayState == CreditsOverlayState.Rolling &&
                               CrtCreditsRenderer.HitTestScrubber((float)vp.X, (float)vp.Y, CurrentVirtualHeight());
            var overClose = _hoverControl == CrtControlHover.CloseButton;
            var overHelp = _hoverControl == CrtControlHover.HelpButton;

            _isScrubberHovered = overScrubber;

            if (_overlayState == CreditsOverlayState.Rolling)
            {
                var overCredits = overGlass && !overScrubber && !overClose && !overHelp;
                if (overCredits)
                {
                    var hit = _crtRenderer.HitTestCredits((float)vp.X, (float)vp.Y, (float)_creditsOffset);
                    _hoveredCreditIndex = hit?.NameIndex ?? -1;
                }
                else
                {
                    _hoveredCreditIndex = -1;
                }

                if (_isScrubbing && overGlass)
                {
                    SeekFromScrubberPointer(vp);
                }
            }
            else
            {
                _hoveredCreditIndex = -1;
                if (_isScrubbing)
                {
                    _isScrubbing = false;
                    CrtCanvas.ReleasePointerCaptures();
                }
            }

            var dt = (now - _lastPointerMoveTime).TotalSeconds;
            if (dt > 0.001 && dt < 0.25)
            {
                _shakeAccumulated *= Math.Max(0.0, 1.0 - dt * 3.0);
                var dx = p.X - _lastPointerX;
                var dy = p.Y - _lastPointerY;
                _shakeAccumulated += Math.Sqrt(dx * dx + dy * dy);

                if (_shakeAccumulated > 160 && (now - _lastShakeTrigger).TotalSeconds > 1.5)
                {
                    _shakeAccumulated = 0;
                    _lastShakeTrigger = now;
                    if (_motionEnabled && !_isScrubbing && _overlayState == CreditsOverlayState.Rolling)
                    {
                        ShowGlitch(TimeSpan.FromMilliseconds(170), 0.85f);
                    }
                }
            }
            else if (dt > 0.3)
            {
                _shakeAccumulated = 0;
            }
            _lastPointerX = p.X;
            _lastPointerY = p.Y;
            _lastPointerMoveTime = now;
        }
    }

    private void CrtCanvas_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (CrtOverlay.Visibility != Visibility.Visible || _closing)
        {
            return;
        }

        CrtCanvas.Focus(FocusState.Programmatic);
        if (_overlayState != CreditsOverlayState.Rolling)
        {
            return;
        }

        var p = GetCanvasPoint(e);
        var control = HitTestControls(p);
        switch (control)
        {
            case CrtControlHover.CloseButton:
                e.Handled = true;
                CloseCredits();
                return;
        }

        if (TryMapToVirtual(p, out var vp) &&
            CrtCreditsRenderer.HitTestScrubber((float)vp.X, (float)vp.Y, CurrentVirtualHeight()))
        {
            _isScrubbing = true;
            _isRewinding = false;
            _rewindSource = CreditsRewindSource.None;
            CrtCanvas.CapturePointer(e.Pointer);
            SeekFromScrubberPointer(vp);
            UpdateOsdSpeedUi();
            e.Handled = true;
        }
    }

    private void CrtCanvas_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_isScrubbing)
        {
            return;
        }

        _isScrubbing = false;
        CrtCanvas.ReleasePointerCapture(e.Pointer);
        _reachedEndAt = default;
        UpdateOsdSpeedUi();
        e.Handled = true;
    }

    private void CrtCanvas_PointerCaptureLost(object sender, PointerRoutedEventArgs e)
    {
        if (!_isScrubbing)
        {
            return;
        }

        _isScrubbing = false;
        _reachedEndAt = default;
        UpdateOsdSpeedUi();
    }

    private void CrtCanvas_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        if (_isScrubbing)
        {
            return;
        }

        _hoverControl = CrtControlHover.None;
        _hoveredCreditIndex = -1;
        _isScrubberHovered = false;
    }

    private void CrtCanvas_PointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        if (CrtOverlay.Visibility != Visibility.Visible)
        {
            return;
        }

        e.Handled = true;
        if (_overlayState != CreditsOverlayState.Rolling || _closing)
        {
            return;
        }

        var delta = e.GetCurrentPoint(CrtCanvas).Properties.MouseWheelDelta;
        if (delta == 0)
        {
            return;
        }

        if (_creditsInitialized)
        {
            _creditsOffset = Math.Clamp(_creditsOffset + delta * 0.7, _creditsEndOffset, _creditsStartOffset);
            _reachedEndAt = default;
            _isRewinding = false;
            _rewindSource = CreditsRewindSource.None;
            UpdateOsdSpeedUi();
        }
    }

    private void CrtCanvas_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (_overlayState != CreditsOverlayState.Rolling || _closing)
        {
            return;
        }

        if (!TryMapToVirtual(e.GetPosition(CrtCanvas), out _))
        {
            return;
        }

        _speedMultiplier = _speedMultiplier >= 2 ? 1 : 2;
        UpdateOsdSpeedUi();
        e.Handled = true;
    }

    private void CrtCanvas_Tapped(object sender, TappedRoutedEventArgs e)
    {
        if (CrtOverlay.Visibility != Visibility.Visible || _closing)
        {
            return;
        }

        if (_overlayState == CreditsOverlayState.NoSignal)
        {
            e.Handled = true;
            CloseCredits();
            return;
        }

        if (_overlayState != CreditsOverlayState.Rolling)
        {
            return;
        }

        if (_infoCardVisible && DateTime.UtcNow < _infoCardUntil)
        {
            _infoCardVisible = false;
            _infoCardUntil = default;
            e.Handled = true;
            return;
        }

        if (!TryMapToVirtual(e.GetPosition(CrtCanvas), out var vp))
        {
            return;
        }

        if (CrtCreditsRenderer.HitTestCloseButton((float)vp.X, (float)vp.Y))
        {
            return;
        }

        if (CrtCreditsRenderer.HitTestScrubber((float)vp.X, (float)vp.Y, CurrentVirtualHeight()))
        {
            return;
        }

        if (CrtCreditsRenderer.HitTestHelpButton((float)vp.X, (float)vp.Y, CurrentVirtualHeight()))
        {
            ShowInfoCard(_controlsHintTitle, _controlsHintText);
            e.Handled = true;
            return;
        }

        var hit = _crtRenderer.HitTestCredits((float)vp.X, (float)vp.Y, (float)_creditsOffset);
        if (hit is not { } h)
        {
            return;
        }

        if (h.IsContributor)
        {
            if (h.SourceIndex >= 0 && h.SourceIndex < ViewModel.Contributors.Count)
            {
                ShowContributorCard(ViewModel.Contributors[h.SourceIndex]);
            }
        }
        else if (h.SourceIndex >= 0 && h.SourceIndex < ViewModel.Donors.Count)
        {
            ShowDonorCard(ViewModel.Donors[h.SourceIndex]);
        }
        e.Handled = true;
    }

    private void SeekFromScrubberPointer(Point virtualPoint)
    {
        if (!_creditsInitialized)
        {
            return;
        }

        var bar = CrtCreditsRenderer.GetScrubberBarRect(CurrentVirtualHeight());
        var ratio = Math.Clamp((virtualPoint.X - bar.X) / bar.Width, 0.0, 1.0);
        _creditsOffset = _creditsStartOffset - ratio * (_creditsStartOffset - _creditsEndOffset);
        _reachedEndAt = default;
    }

    // -------------------- Glitch / whine --------------------

    private void UpdateRandomGlitch(DateTime now)
    {
        if (!_motionEnabled || now < _glitchUntil.AddSeconds(0.4))
        {
            return;
        }

        if (now < _nextRandomGlitchAt)
        {
            return;
        }

        _nextRandomGlitchAt = now.AddSeconds(Random.Shared.Next(9, 20));
        if (Random.Shared.NextDouble() < 0.35)
        {
            ShowGlitch(TimeSpan.FromMilliseconds(Random.Shared.Next(90, 190)), 0.5f);
        }
        else
        {
            ShowGlitch(TimeSpan.FromMilliseconds(Random.Shared.Next(280, 560)), 1f);
        }
    }

    private void ShowGlitch(TimeSpan duration, float depth)
    {
        if (!_motionEnabled)
        {
            return;
        }

        var now = DateTime.UtcNow;
        if (now < _glitchUntil)
        {
            return;
        }

        _glitchStart = now;
        _glitchUntil = now + duration;
        _glitchSeed = (float)(Random.Shared.NextDouble() * 100.0);
        _glitchDepth = depth;
    }

    private void UpdateWhineState()
    {
        var shouldPlay = _overlayState == CreditsOverlayState.Rolling &&
                         _motionEnabled &&
                         !_isPaused &&
                         !_isRewinding &&
                         !_isScrubbing &&
                         (_speedMultiplier >= 2 || _isFastForwardHeld);

        if (shouldPlay == _whineActive)
        {
            return;
        }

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
        if (_overlayState == CreditsOverlayState.NoSignal)
        {
            return;
        }

        _osdPlayState = _isPaused ? "PAUSE"
            : _isRewinding ? "REW"
            : _isFastForwardHeld ? "FF"
            : _gsmtcService.CurrentIsPlaying ? "PLAY" : "PAUSE";

        if (_speedMultiplier == 1)
        {
            _osdSpeed = "SP";
        }
        else
        {
            _osdSpeed = $"×{_speedMultiplier:0.#}";
        }

        UpdateWhineState();
    }

    // -------------------- OSD / clocks / seasonal greeting --------------------

    private void GsmtcService_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(IGsmtcService.CurrentSongInfo) or nameof(IGsmtcService.CurrentIsPlaying)))
        {
            return;
        }

        var flash = e.PropertyName == nameof(IGsmtcService.CurrentSongInfo);
        var dispatcher = DispatcherQueue;
        if (dispatcher == null || dispatcher.HasThreadAccess)
        {
            UpdateNowPlayingOsd(flash);
        }
        else
        {
            dispatcher.TryEnqueue(() => UpdateNowPlayingOsd(flash));
        }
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
        _osdNowPlaying = string.IsNullOrEmpty(template) ? nowPlaying : string.Format(template, nowPlaying);

        if (flash && _motionEnabled && CrtOverlay.Visibility == Visibility.Visible)
        {
            _osdFlashUntil = DateTime.UtcNow.AddMilliseconds(220);
        }

        UpdateOsdSpeedUi();
    }

    private void ClockTimer_Tick(object? sender, object e)
    {
        var greeting = ComputeSeasonalGreeting();
        if (greeting != _seasonalGreeting)
        {
            _seasonalGreeting = greeting;
            PushRendererContent();
        }

        if (_overlayState == CreditsOverlayState.NoSignal && _motionEnabled && !_dvdModeActive)
        {
            _noSignalBlinkOn = !_noSignalBlinkOn;
        }
    }

    private string ComputeSeasonalGreeting()
    {
        var today = DateTime.Now;
        var regionCode = GetRegionCode();
        string? text = null;

        if (today.Month == 5 && today.Day == 13)
        {
            var years = Math.Max(1, today.Year - 2025);
            var template = L("AboutControlCreditsGreetingAnniversary");
            text = string.IsNullOrEmpty(template) ? null : string.Format(template, years);
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            var holiday = RegionalHolidayHelper.GetHoliday(regionCode, today);
            var holidayKey = GetHolidayResourceKey(holiday);
            if (!string.IsNullOrEmpty(holidayKey))
            {
                text = L(holidayKey);
            }
        }

        if (string.IsNullOrWhiteSpace(text) &&
            ((today.Month == 12 && today.Day == 31) || (today.Month == 1 && today.Day == 1)))
        {
            text = L("AboutControlCreditsGreetingNewYear");
        }

        return text ?? "";
    }

    private static string GetRegionCode()
    {
        try
        {
            var name = RegionInfo.CurrentRegion.Name;
            if (!string.IsNullOrWhiteSpace(name) && !string.Equals(name, "ZZ", StringComparison.OrdinalIgnoreCase))
            {
                return name;
            }
        }
        catch
        {
        }

        try
        {
            return new RegionInfo(CultureInfo.CurrentUICulture.Name).Name;
        }
        catch
        {
        }

        try
        {
            return new RegionInfo(CultureInfo.CurrentCulture.Name).Name;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static string GetHolidayResourceKey(RegionalHoliday holiday) => holiday switch
    {
        RegionalHoliday.LunarNewYear => "AboutControlCreditsGreetingHolidayLunarNewYear",
        RegionalHoliday.MidAutumn => "AboutControlCreditsGreetingHolidayMidAutumn",
        RegionalHoliday.Christmas => "AboutControlCreditsGreetingHolidayChristmas",
        RegionalHoliday.Easter => "AboutControlCreditsGreetingHolidayEaster",
        RegionalHoliday.Thanksgiving => "AboutControlCreditsGreetingHolidayThanksgiving",
        RegionalHoliday.NationalDay => "AboutControlCreditsGreetingHolidayNationalDay",
        RegionalHoliday.Tanabata => "AboutControlCreditsGreetingHolidayTanabata",
        RegionalHoliday.Songkran => "AboutControlCreditsGreetingHolidaySongkran",
        _ => string.Empty
    };

    // -------------------- DVD screensaver end scene --------------------

    private void DvdIdleTimer_Tick(object? sender, object e)
    {
        _dvdIdleTimer.Stop();
        EnterDvdMode();
    }

    private void EnterDvdMode()
    {
        if (_overlayState != CreditsOverlayState.NoSignal || _dvdModeActive)
        {
            return;
        }

        _dvdModeActive = true;
        _dvdIdleTimer.Stop();
        _dvdPerfectUntil = default;
        _dvdCornerCelebration = false;
        _dvdColorIndex = 0;

        _dvdX = Math.Max(0, (CrtCreditsRenderer.VirtualWidth - CrtCreditsRenderer.DvdLogoWidth) * 0.5);
        _dvdY = Math.Max(0, (CurrentVirtualHeight() - CrtCreditsRenderer.DvdLogoHeight) * 0.5);
        _dvdVx = Random.Shared.Next(2) == 0 ? 88 : -88;
        _dvdVy = Random.Shared.Next(2) == 0 ? 70 : -70;
    }

    private void UpdateDvdScreensaver(DateTime now, double dt)
    {
        if (!_dvdModeActive)
        {
            return;
        }

        var maxX = Math.Max(0, CrtCreditsRenderer.VirtualWidth - CrtCreditsRenderer.DvdLogoWidth);
        var maxY = Math.Max(0, CurrentVirtualHeight() - CrtCreditsRenderer.DvdLogoHeight);
        if (maxX <= 0 || maxY <= 0)
        {
            return;
        }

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

            const double cornerTolerance = 18;
            var nearCorner = (bouncedX && (_dvdY <= cornerTolerance || _dvdY >= maxY - cornerTolerance)) ||
                             (bouncedY && (_dvdX <= cornerTolerance || _dvdX >= maxX - cornerTolerance));
            if (nearCorner && (now - _dvdLastCornerHit).TotalSeconds > 2.5)
            {
                _dvdLastCornerHit = now;
                _dvdCornerCelebration = true;
                _dvdCornerCelebrationStart = now;
                _dvdPerfectUntil = now.AddSeconds(1.8);
            }
        }

        if (_dvdCornerCelebration && now >= _dvdPerfectUntil)
        {
            _dvdCornerCelebration = false;
        }
    }

    private Color GetDvdColor(DateTime now)
    {
        var index = _dvdColorIndex;
        if (_dvdCornerCelebration)
        {
            index = (int)((now - _dvdCornerCelebrationStart).TotalMilliseconds / 90) % DvdLogoColors.Length;
        }

        return DvdLogoColors[index];
    }

    // -------------------- Contributor / donor cards --------------------

    private void ShowContributorCard(Contributor contributor)
    {
        if (CrtOverlay.Visibility != Visibility.Visible || _overlayState != CreditsOverlayState.Rolling)
        {
            return;
        }

        var badges = contributor.Badges ?? string.Empty;
        var roles = new List<string>();
        if (badges.Contains("💻", StringComparison.Ordinal))
        {
            roles.Add($"[{L("AboutControlCreditsRoleCode")}]");
        }

        if (badges.Contains("🌐", StringComparison.Ordinal))
        {
            roles.Add($"[{L("AboutControlCreditsRoleI18n")}]");
        }

        if (badges.Contains("🧪", StringComparison.Ordinal))
        {
            roles.Add($"[{L("AboutControlCreditsRoleQa")}]");
        }

        if (badges.Contains("📝", StringComparison.Ordinal))
        {
            roles.Add($"[{L("AboutControlCreditsRoleDocs")}]");
        }

        var builder = new StringBuilder();
        if (roles.Count > 0)
        {
            builder.Append(string.Join("  ", roles));
        }

        if (builder.Length > 0)
        {
            builder.Append('\n');
        }

        builder.Append(L("AboutControlCreditsContributorThanks"));
        if (badges.Contains("🌐", StringComparison.Ordinal))
        {
            builder.Append('\n').Append(L("AboutControlCreditsSecretLine"));
        }

        ShowInfoCard(string.IsNullOrWhiteSpace(contributor.Header) ? "?" : contributor.Header, builder.ToString());
    }

    private void ShowDonorCard(Donor donor)
    {
        if (CrtOverlay.Visibility != Visibility.Visible || _overlayState != CreditsOverlayState.Rolling)
        {
            return;
        }

        var name = donor.PatronName ?? "?";
        var anonymous = name.Contains('*');
        var body = anonymous ? L("AboutControlCreditsAnonymousDonor") : L("AboutControlCreditsDonorThanks");
        if (!string.IsNullOrWhiteSpace(donor.Date))
        {
            body += $"\n{donor.Date}";
        }

        ShowInfoCard(name, body);
    }

    private void ShowInfoCard(string title, string body)
    {
        _infoCardTitle = title;
        _infoCardBody = body;
        _infoCardVisible = true;
        _infoCardUntil = DateTime.UtcNow.AddSeconds(4.2);
    }

    private void PopulateCrtState(DateTime now)
    {
        var s = _crtState;
        var t = Environment.TickCount64 / 1000.0;
        s.MotionEnabled = _motionEnabled;
        s.TimeSeconds = t;

        if (_dvdModeActive && _overlayState == CreditsOverlayState.NoSignal)
        {
            s.Mode = CrtScreenMode.Dvd;
        }
        else
        {
            s.Mode = _overlayState switch
            {
                CreditsOverlayState.Intro => CrtScreenMode.Intro,
                CreditsOverlayState.NoSignal => CrtScreenMode.NoSignal,
                _ => CrtScreenMode.Rolling
            };
        }

        s.IntroElapsed = _overlayState == CreditsOverlayState.Intro
            ? (float)(now - _openAt).TotalSeconds
            : 99f;

        if (_closing && _motionEnabled)
        {
            s.PowerOffProgress = (float)Math.Clamp((now - _closeStartedAt).TotalSeconds / CloseAnimationSeconds, 0.001, 1.0);
            s.PowerOnProgress = 1f;
        }
        else
        {
            s.PowerOffProgress = 0f;
            s.PowerOnProgress = _motionEnabled && _overlayState != CreditsOverlayState.Hidden
                ? Math.Clamp((float)(now - _openAt).TotalSeconds / (float)PowerOnSeconds, 0f, 1f)
                : 1f;
        }

        if (_motionEnabled && now >= _glitchStart && now < _glitchUntil)
        {
            var total = (_glitchUntil - _glitchStart).TotalSeconds;
            var elapsed = (now - _glitchStart).TotalSeconds;
            var remaining = total - elapsed;
            var ramp = (float)Math.Min(1.0, elapsed / 0.05);
            var fall = (float)Math.Min(1.0, remaining / 0.07);
            s.GlitchIntensity = _glitchDepth * ramp * fall;
            s.GlitchSeed = _glitchSeed;
            s.TearY = (float)((t * 1.37 + _glitchSeed) % 1.0);
        }
        else
        {
            s.GlitchIntensity = 0f;
            s.TearY = (float)((t * 0.085 + 0.31) % 1.0);
        }

        s.CreditsOffset = (float)_creditsOffset;
        s.StartOffset = (float)_creditsStartOffset;
        s.EndOffset = (float)_creditsEndOffset;
        s.HoveredCreditIndex = _hoveredCreditIndex;
        s.IsPaused = _isPaused;
        s.PlayStateText = _osdPlayState;
        s.SpeedText = _osdSpeed;
        s.ChannelOsdText = now < _chapterOsdUntil ? _chapterOsdText : "";
        s.NowPlayingText = _osdNowPlaying;
        s.OsdOpacity = now < _osdFlashUntil ? 0.35f : 1f;
        s.ScrubProgress = _scrubProgress;
        s.TimeText = _timeText;
        s.ScrubberHovered = _isScrubberHovered || _isScrubbing;
        s.InfoCardVisible = _infoCardVisible && now < _infoCardUntil;
        s.InfoCardTitle = _infoCardTitle;
        s.InfoCardBody = _infoCardBody;

        s.NoSignalBlinkOn = _noSignalBlinkOn;
        s.NoSignalTitle = _noSignalTitle;
        s.NoSignalUnlockText = _noSignalUnlockText;
        s.NoSignalUnlockVisible = _noSignalUnlockVisible;
        s.ExitHint = _exitHintText;

        s.DvdMode = _dvdModeActive;
        s.DvdLogoX = (float)_dvdX;
        s.DvdLogoY = (float)_dvdY;
        s.DvdLogoColor = GetDvdColor(now);
        s.DvdPerfectVisible = now < _dvdPerfectUntil;
        s.DvdPerfectText = _dvdPerfectText;

        s.HoverControl = _hoverControl;
    }

    // -------------------- Existing About page handlers --------------------

    private async void CrashDumpActionButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag } button)
        {
            return;
        }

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
        {
            picker.Items.Add(new ComboBoxItem { Content = section.Title, Tag = section });
        }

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
            if (!File.Exists(path))
            {
                return null;
            }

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
        {
            return _localizationService.GetLocalizedString("AboutControlOpenSourceMissing");
        }

        var builder = new StringBuilder();
        if (license is not null)
        {
            builder.AppendLine(license.TrimEnd());
        }

        if (notices is not null)
        {
            if (builder.Length > 0)
            {
                builder.AppendLine().AppendLine(new string('-', 60)).AppendLine();
            }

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
        if (!confirmed)
        {
            return;
        }

        ViewModel.ImportSettingsCommand.Execute(null);
    }

    private async void ClearCacheButton_Click(object sender, RoutedEventArgs e)
    {
        var localizationService = Ioc.Default.GetRequiredService<ILocalizationService>();
        var confirmed = await ConfirmDialogHelper.ShowConfirmAsync(
            XamlRoot,
            localizationService.GetLocalizedString("ClearCacheConfirmTitle"),
            localizationService.GetLocalizedString("ClearCacheConfirmDescription"));
        if (!confirmed)
        {
            return;
        }

        ViewModel.ClearCacheFilesCommand.Execute(null);
    }
}
