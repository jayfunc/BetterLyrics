using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Interfaces.Services;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using System;
using System.Numerics;

namespace BetterLyrics.WinUI3.Views;

public sealed partial class GuideWindow
{
    private const int TrayItemCount = 6;
    private const int ModeItemCount = 7;
    private const int FeatureItemCount = 6;
    private const int PlaybackExampleItemCount = 4;
    private const int LibraryExampleItemCount = 4;
    private const double TrayRowPitch = 34;
    private const double ModeChipRowPitch = 39;
    private const double ModeChipColumnPitch = 169;
    private const double FeatureChipRowPitch = 39;
    private const double FeatureChipColumnPitch = 112.67;

    private static readonly SystemTrayClickCallback[] TrayPreviewOrder =
    [
        SystemTrayClickCallback.LyricsWindowSwitchWindow,
        SystemTrayClickCallback.LyricsSearchWindow,
        SystemTrayClickCallback.MusicGalleryWindow,
        SystemTrayClickCallback.StatsWindow,
        SystemTrayClickCallback.LyricsCardWindow,
        SystemTrayClickCallback.SettingsWindow,
    ];

    private static readonly LyricsWindowMode[] ModePreviewOrder =
    [
        LyricsWindowMode.Standard,
        LyricsWindowMode.Narrow,
        LyricsWindowMode.Fullscreen,
        LyricsWindowMode.Desktop,
        LyricsWindowMode.Docked,
        LyricsWindowMode.Taskbar,
        LyricsWindowMode.Wallpaper,
    ];

    private static readonly GuideFeature[] FeaturePreviewOrder =
    [
        GuideFeature.LyricsCard,
        GuideFeature.Stats,
        GuideFeature.Translation,
        GuideFeature.Shortcut,
        GuideFeature.Spectrum,
        GuideFeature.Plugins,
    ];

    private Storyboard? _step1Storyboard;
    private Storyboard? _step2AmbientStoryboard;
    private Storyboard? _step4Storyboard;
    private Storyboard? _step5ShortcutStoryboard;

    private DispatcherQueueTimer? _cycleTimer;
    private int _activeCycleStep;
    private int _trayFocusIndex;
    private int _modeFocusIndex;
    private int _featureFocusIndex;
    private int _playbackExampleIndex;
    private int _libraryExampleIndex;
    private bool _s4AdvancePlaybackNext = true;
    private bool _step2Hovered;
    private bool _step3Hovered;
    private bool _step5Hovered;

    private Grid[] _modeChipFocuses = [];
    private Grid[] _featureChipFocuses = [];
    private string[] _playbackExampleTexts = [];
    private string[] _libraryExampleTexts = [];

    private void InitializeGuideAnimations()
    {
        _modeChipFocuses = [S3ChipFocus0, S3ChipFocus1, S3ChipFocus2, S3ChipFocus3, S3ChipFocus4, S3ChipFocus5, S3ChipFocus6];
        _featureChipFocuses = [S5ChipFocus0, S5ChipFocus1, S5ChipFocus2, S5ChipFocus3, S5ChipFocus4, S5ChipFocus5];

        var localizationService = Ioc.Default.GetRequiredService<ILocalizationService>();
        _playbackExampleTexts =
        [
            localizationService.GetLocalizedString("GuideSourceExampleNetEase/Text"),
            localizationService.GetLocalizedString("GuideSourceExampleQQMusic/Text"),
            localizationService.GetLocalizedString("GuideSourceExampleSpotify/Text"),
            localizationService.GetLocalizedString("GuideSourceExampleAppleMusic/Text"),
        ];
        _libraryExampleTexts =
        [
            localizationService.GetLocalizedString("GuideSourceExampleLocal/Text"),
            "SMB",
            "FTP",
            localizationService.GetLocalizedString("GuideSourceExamplePlugins/Text"),
        ];

        ApplyTrayFocus(0);
        ApplyModeFocus(0);
        ApplyFeatureFocus(0);
        SetExampleText(S4PlaybackExampleText, S4PlaybackExampleTransform, _playbackExampleTexts[0]);
        SetExampleText(S4LibraryExampleText, S4LibraryExampleTransform, _libraryExampleTexts[0]);

        if (!_animationsEnabled)
        {
            return;
        }

        foreach (var element in new FrameworkElement[] { S4Chip1, S4Chip2, S4CenterCard })
        {
            element.ScaleTransition = new Vector3Transition { Duration = TimeSpan.FromMilliseconds(160) };
            element.PointerEntered += HoverScale_PointerEntered;
            element.PointerExited += HoverScale_PointerExited;
        }

        _cycleTimer = DispatcherQueue.CreateTimer();
        _cycleTimer.IsRepeating = true;
        _cycleTimer.Tick += CycleTimer_Tick;
    }

    private void StopGuideAnimations()
    {
        _step1Storyboard?.Stop();
        _step2AmbientStoryboard?.Stop();
        _step4Storyboard?.Stop();
        _step5ShortcutStoryboard?.Stop();

        if (_cycleTimer != null)
        {
            _cycleTimer.Stop();
            _cycleTimer.Tick -= CycleTimer_Tick;
            _cycleTimer = null;
        }

        _activeCycleStep = 0;
    }

    private void HoverScale_PointerEntered(object sender, PointerRoutedEventArgs e)
    {
        if (sender is UIElement element)
        {
            ApplyScale(element, 1.035f);
        }
    }

    private void HoverScale_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        if (sender is UIElement element)
        {
            ApplyScale(element, 1f);
        }
    }

    private void S5ShortcutRoot_Loaded(object sender, RoutedEventArgs e)
    {
        if (!_animationsEnabled)
        {
            return;
        }

        _step5ShortcutStoryboard ??= BuildStep5ShortcutStoryboard();
        _step5ShortcutStoryboard.Begin();
    }

    private void S5ShortcutRoot_Unloaded(object sender, RoutedEventArgs e)
    {
        _step5ShortcutStoryboard?.Stop();
    }

    private void StepRoot_Loaded(object sender, RoutedEventArgs e)
    {
        if (!_animationsEnabled || sender is not FrameworkElement root)
        {
            return;
        }

        if (root == Step1Root)
        {
            _step1Storyboard ??= BuildStep1Storyboard();
            _step1Storyboard.Begin();
        }
        else if (root == Step2Root)
        {
            _step2Hovered = false;
            ApplyTrayFocus(0);
            _step2AmbientStoryboard ??= BuildStep2AmbientStoryboard();
            _step2AmbientStoryboard.Begin();
            StartCycleTimer(2, TimeSpan.FromSeconds(1.5));
        }
        else if (root == Step3Root)
        {
            _step3Hovered = false;
            ApplyModeFocus(0);
            StartCycleTimer(3, TimeSpan.FromSeconds(1.7));
        }
        else if (root == Step4Root)
        {
            _s4AdvancePlaybackNext = true;
            _playbackExampleIndex = 0;
            _libraryExampleIndex = 0;
            SetExampleText(S4PlaybackExampleText, S4PlaybackExampleTransform, _playbackExampleTexts[0]);
            SetExampleText(S4LibraryExampleText, S4LibraryExampleTransform, _libraryExampleTexts[0]);
            _step4Storyboard ??= BuildStep4Storyboard();
            _step4Storyboard.Begin();
            StartCycleTimer(4, TimeSpan.FromSeconds(1.4));
        }
        else if (root == Step5Root)
        {
            _step5Hovered = false;
            ApplyFeatureFocus(0);
            StartCycleTimer(5, TimeSpan.FromSeconds(1.7));
        }
    }

    private void StepRoot_Unloaded(object sender, RoutedEventArgs e)
    {
        if (sender == Step1Root)
        {
            _step1Storyboard?.Stop();
        }
        else if (sender == Step2Root)
        {
            StopCycleTimer(2);
            _step2Hovered = false;
            _step2AmbientStoryboard?.Stop();
        }
        else if (sender == Step3Root)
        {
            StopCycleTimer(3);
            _step3Hovered = false;
        }
        else if (sender == Step4Root)
        {
            StopCycleTimer(4);
            _step4Storyboard?.Stop();
        }
        else if (sender == Step5Root)
        {
            StopCycleTimer(5);
            _step5Hovered = false;
        }
    }

    private void StartCycleTimer(int step, TimeSpan interval)
    {
        if (!_animationsEnabled || _cycleTimer == null)
        {
            return;
        }

        _activeCycleStep = step;
        _cycleTimer.Interval = interval;
        _cycleTimer.Stop();
        _cycleTimer.Start();
    }

    private void StopCycleTimer(int step)
    {
        if (_activeCycleStep != step)
        {
            return;
        }

        _cycleTimer?.Stop();
        _activeCycleStep = 0;
    }

    private void RestartCycleTimer()
    {
        if (!_animationsEnabled || _cycleTimer == null || _activeCycleStep == 0)
        {
            return;
        }

        _cycleTimer.Stop();
        _cycleTimer.Start();
    }

    private void CycleTimer_Tick(DispatcherQueueTimer sender, object args)
    {
        switch (_activeCycleStep)
        {
            case 2 when !_step2Hovered:
                ApplyTrayFocus((_trayFocusIndex + 1) % TrayItemCount);
                break;
            case 3 when !_step3Hovered:
                ApplyModeFocus((_modeFocusIndex + 1) % ModeItemCount);
                break;
            case 4:
                if (_s4AdvancePlaybackNext)
                {
                    _playbackExampleIndex = (_playbackExampleIndex + 1) % PlaybackExampleItemCount;
                    SwapExampleText(S4PlaybackExampleText, S4PlaybackExampleTransform, _playbackExampleTexts[_playbackExampleIndex]);
                }
                else
                {
                    _libraryExampleIndex = (_libraryExampleIndex + 1) % LibraryExampleItemCount;
                    SwapExampleText(S4LibraryExampleText, S4LibraryExampleTransform, _libraryExampleTexts[_libraryExampleIndex]);
                }

                _s4AdvancePlaybackNext = !_s4AdvancePlaybackNext;
                break;
            case 5 when !_step5Hovered:
                ApplyFeatureFocus((_featureFocusIndex + 1) % FeatureItemCount);
                break;
        }
    }

    private void ApplyTrayFocus(int index)
    {
        _trayFocusIndex = Math.Clamp(index, 0, TrayItemCount - 1);
        S2Highlight.Translation = new Vector3(0, (float)(_trayFocusIndex * TrayRowPitch), 0);
        S2PreviewSwitch.Value = TrayPreviewOrder[_trayFocusIndex];
    }

    private void ApplyModeFocus(int index)
    {
        _modeFocusIndex = Math.Clamp(index, 0, ModeItemCount - 1);

        for (var i = 0; i < _modeChipFocuses.Length; i++)
        {
            _modeChipFocuses[i].Opacity = i == _modeFocusIndex ? 1 : 0;
        }

        S3PreviewSwitch.Value = ModePreviewOrder[_modeFocusIndex];
    }

    private void ApplyFeatureFocus(int index)
    {
        _featureFocusIndex = Math.Clamp(index, 0, FeatureItemCount - 1);

        for (var i = 0; i < _featureChipFocuses.Length; i++)
        {
            _featureChipFocuses[i].Opacity = i == _featureFocusIndex ? 1 : 0;
        }

        S5PreviewSwitch.Value = FeaturePreviewOrder[_featureFocusIndex];
    }

    private static void SetExampleText(TextBlock textBlock, TranslateTransform transform, string text)
    {
        textBlock.Text = text;
        textBlock.Opacity = 1;
        transform.Y = 0;
    }

    private static void SwapExampleText(TextBlock textBlock, TranslateTransform transform, string newText)
    {
        var outY = new DoubleAnimation
        {
            From = 0,
            To = -7,
            Duration = TimeSpan.FromMilliseconds(120),
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn }
        };
        Storyboard.SetTarget(outY, transform);
        Storyboard.SetTargetProperty(outY, "Y");

        var outOpacity = new DoubleAnimation
        {
            From = 1,
            To = 0,
            Duration = TimeSpan.FromMilliseconds(120)
        };
        Storyboard.SetTarget(outOpacity, textBlock);
        Storyboard.SetTargetProperty(outOpacity, "Opacity");

        var outStoryboard = new Storyboard();
        outStoryboard.Children.Add(outY);
        outStoryboard.Children.Add(outOpacity);
        outStoryboard.Completed += (_, _) =>
        {
            textBlock.Text = newText;
            transform.Y = 7;
            textBlock.Opacity = 0;

            var inY = new DoubleAnimation
            {
                From = 7,
                To = 0,
                Duration = TimeSpan.FromMilliseconds(180),
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            Storyboard.SetTarget(inY, transform);
            Storyboard.SetTargetProperty(inY, "Y");

            var inOpacity = new DoubleAnimation
            {
                From = 0,
                To = 1,
                Duration = TimeSpan.FromMilliseconds(180)
            };
            Storyboard.SetTarget(inOpacity, textBlock);
            Storyboard.SetTargetProperty(inOpacity, "Opacity");

            var inStoryboard = new Storyboard();
            inStoryboard.Children.Add(inY);
            inStoryboard.Children.Add(inOpacity);
            inStoryboard.Begin();
        };
        outStoryboard.Begin();
    }

    private void S2MenuGrid_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_animationsEnabled)
        {
            return;
        }

        _step2Hovered = true;
        var y = e.GetCurrentPoint(S2MenuGrid).Position.Y;
        ApplyTrayFocus((int)(y / TrayRowPitch));
    }

    private void S2MenuGrid_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        if (!_animationsEnabled)
        {
            return;
        }

        _step2Hovered = false;
        RestartCycleTimer();
    }

    private void S3ChipsGrid_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_animationsEnabled)
        {
            return;
        }

        _step3Hovered = true;
        var point = e.GetCurrentPoint(S3ChipsGrid).Position;
        var row = Math.Clamp((int)(point.Y / ModeChipRowPitch), 0, 3);
        var index = row == 3 ? 6 : row * 2 + (point.X >= ModeChipColumnPitch ? 1 : 0);
        ApplyModeFocus(index);
    }

    private void S3ChipsGrid_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        if (!_animationsEnabled)
        {
            return;
        }

        _step3Hovered = false;
        RestartCycleTimer();
    }

    private void S5ChipsGrid_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_animationsEnabled)
        {
            return;
        }

        _step5Hovered = true;
        var point = e.GetCurrentPoint(S5ChipsGrid).Position;
        var row = Math.Clamp((int)(point.Y / FeatureChipRowPitch), 0, 1);
        var column = Math.Clamp((int)(point.X / FeatureChipColumnPitch), 0, 2);
        ApplyFeatureFocus(row * 3 + column);
    }

    private void S5ChipsGrid_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        if (!_animationsEnabled)
        {
            return;
        }

        _step5Hovered = false;
        RestartCycleTimer();
    }

    private static void ApplyScale(UIElement element, float scale)
    {
        if (element is FrameworkElement frameworkElement &&
            frameworkElement.ActualWidth > 0 &&
            frameworkElement.ActualHeight > 0)
        {
            element.CenterPoint = new Vector3(
                (float)(frameworkElement.ActualWidth / 2),
                (float)(frameworkElement.ActualHeight / 2),
                0);
        }

        element.Scale = new Vector3(scale, scale, 1);
    }

    private Storyboard BuildStep1Storyboard()
    {
        var lyricProgress = CreateKeyFrameAnimation(S1LyricProgress, "ScaleX");
        AddKey(lyricProgress, 0, 0);
        AddKey(lyricProgress, 3.4, 1);
        lyricProgress.KeyFrames.Add(new DiscreteDoubleKeyFrame { KeyTime = TimeSpan.FromSeconds(4.3), Value = 0 });

        var bars = new[] { S1Eq1, S1Eq2, S1Eq3, S1Eq4, S1Eq5, S1Eq6, S1Eq7 };
        var fromScales = new[] { 0.35, 0.45, 0.25, 0.5, 0.35, 0.55, 0.3 };
        var durationsMs = new[] { 430, 330, 520, 360, 470, 350, 290 };

        var storyboard = CreateStoryboard(
            lyricProgress,
            CreateDoubleAnimation(S1AlbumArtTransform, "Y", 0, -5, TimeSpan.FromSeconds(2.2)));

        for (var i = 0; i < bars.Length; i++)
        {
            storyboard.Children.Add(CreateDoubleAnimation(bars[i], "ScaleY", fromScales[i], 1, TimeSpan.FromMilliseconds(durationsMs[i])));
        }

        return storyboard;
    }

    private Storyboard BuildStep2AmbientStoryboard()
    {
        var scaleX = CreateKeyFrameAnimation(S2PingScale, "ScaleX");
        AddKey(scaleX, 0, 1);
        scaleX.KeyFrames.Add(new EasingDoubleKeyFrame
        {
            KeyTime = TimeSpan.FromSeconds(1.8),
            Value = 1.75,
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        });

        var scaleY = CreateKeyFrameAnimation(S2PingScale, "ScaleY");
        AddKey(scaleY, 0, 1);
        scaleY.KeyFrames.Add(new EasingDoubleKeyFrame
        {
            KeyTime = TimeSpan.FromSeconds(1.8),
            Value = 1.75,
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        });

        var opacity = CreateKeyFrameAnimation(S2Ping, "Opacity");
        AddKey(opacity, 0, 0);
        AddKey(opacity, 0.15, 0.7);
        AddKey(opacity, 1.8, 0);

        return CreateStoryboard(scaleX, scaleY, opacity);
    }

    private Storyboard BuildStep4Storyboard()
    {
        var lyricProgress = CreateKeyFrameAnimation(S4LyricProgress, "ScaleX");
        AddKey(lyricProgress, 0, 0);
        AddKey(lyricProgress, 3.2, 1);
        lyricProgress.KeyFrames.Add(new DiscreteDoubleKeyFrame { KeyTime = TimeSpan.FromSeconds(4.0), Value = 0 });

        var pulse1Y = CreateKeyFrameAnimation(S4Pulse1Transform, "Y");
        AddKey(pulse1Y, 0, -2);
        AddKey(pulse1Y, 1.0, 10);
        pulse1Y.KeyFrames.Add(new DiscreteDoubleKeyFrame { KeyTime = TimeSpan.FromSeconds(1.2), Value = -2 });

        var pulse1Opacity = CreateKeyFrameAnimation(S4Pulse1, "Opacity");
        AddKey(pulse1Opacity, 0, 0);
        AddKey(pulse1Opacity, 0.12, 0.9);
        AddKey(pulse1Opacity, 0.95, 0);
        pulse1Opacity.KeyFrames.Add(new DiscreteDoubleKeyFrame { KeyTime = TimeSpan.FromSeconds(1.2), Value = 0 });

        var pulse2Y = CreateKeyFrameAnimation(S4Pulse2Transform, "Y");
        AddKey(pulse2Y, 0, -2);
        AddKey(pulse2Y, 1.15, 10);
        pulse2Y.KeyFrames.Add(new DiscreteDoubleKeyFrame { KeyTime = TimeSpan.FromSeconds(1.4), Value = -2 });

        var pulse2Opacity = CreateKeyFrameAnimation(S4Pulse2, "Opacity");
        AddKey(pulse2Opacity, 0, 0);
        AddKey(pulse2Opacity, 0.15, 0.9);
        AddKey(pulse2Opacity, 1.1, 0);
        pulse2Opacity.KeyFrames.Add(new DiscreteDoubleKeyFrame { KeyTime = TimeSpan.FromSeconds(1.4), Value = 0 });

        var bars = new[] { S4Eq1, S4Eq2, S4Eq3, S4Eq4, S4Eq5 };
        var fromScales = new[] { 0.4, 0.3, 0.5, 0.35, 0.45 };
        var durationsMs = new[] { 390, 520, 310, 450, 360 };

        var storyboard = CreateStoryboard(
            lyricProgress,
            pulse1Y,
            pulse1Opacity,
            pulse2Y,
            pulse2Opacity,
            CreateDoubleAnimation(S4Arrow1Transform, "Y", 0, 4.5, TimeSpan.FromSeconds(1.1)),
            CreateDoubleAnimation(S4Arrow1, "Opacity", 0.45, 1, TimeSpan.FromSeconds(1.1)),
            CreateDoubleAnimation(S4Arrow2Transform, "Y", 0, 4.5, TimeSpan.FromSeconds(1.4)),
            CreateDoubleAnimation(S4Arrow2, "Opacity", 0.45, 1, TimeSpan.FromSeconds(1.4)));

        for (var i = 0; i < bars.Length; i++)
        {
            storyboard.Children.Add(CreateDoubleAnimation(bars[i], "ScaleY", fromScales[i], 1, TimeSpan.FromMilliseconds(durationsMs[i])));
        }

        return storyboard;
    }

    private Storyboard BuildStep5ShortcutStoryboard()
    {
        const double cycle = 2.0;
        const double slot = 0.38;
        const double pressOffset = 0.08;
        const double holdOffset = 0.24;
        const double releaseOffset = 0.38;

        var storyboard = new Storyboard();
        var keys = new[] { S5KeyCtrlTransform, S5KeyAltTransform, S5KeySTransform };

        for (var i = 0; i < keys.Length; i++)
        {
            var transform = keys[i];
            var start = i * slot;

            var translateY = CreateKeyFrameAnimation(transform, "TranslateY");
            AddKey(translateY, 0, 0);
            if (start > 0)
            {
                AddKey(translateY, start, 0);
            }

            AddKey(translateY, start + pressOffset, 3);
            AddKey(translateY, start + holdOffset, 3);
            AddKey(translateY, start + releaseOffset, 0);
            AddKey(translateY, cycle, 0);
            storyboard.Children.Add(translateY);

            var scaleY = CreateKeyFrameAnimation(transform, "ScaleY");
            AddKey(scaleY, 0, 1);
            if (start > 0)
            {
                AddKey(scaleY, start, 1);
            }

            AddKey(scaleY, start + pressOffset, 0.92);
            AddKey(scaleY, start + holdOffset, 0.92);
            AddKey(scaleY, start + releaseOffset, 1);
            AddKey(scaleY, cycle, 1);
            storyboard.Children.Add(scaleY);
        }

        return storyboard;
    }

    private static Storyboard CreateStoryboard(params Timeline[] animations)
    {
        var storyboard = new Storyboard();
        foreach (var animation in animations)
        {
            storyboard.Children.Add(animation);
        }

        return storyboard;
    }

    private static DoubleAnimation CreateDoubleAnimation(
        DependencyObject target,
        string propertyPath,
        double from,
        double to,
        TimeSpan duration)
    {
        var animation = new DoubleAnimation
        {
            From = from,
            To = to,
            Duration = new Duration(duration),
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        Storyboard.SetTarget(animation, target);
        Storyboard.SetTargetProperty(animation, propertyPath);
        return animation;
    }

    private static DoubleAnimationUsingKeyFrames CreateKeyFrameAnimation(DependencyObject target, string propertyPath)
    {
        var animation = new DoubleAnimationUsingKeyFrames
        {
            RepeatBehavior = RepeatBehavior.Forever
        };
        Storyboard.SetTarget(animation, target);
        Storyboard.SetTargetProperty(animation, propertyPath);
        return animation;
    }

    private static void AddKey(DoubleAnimationUsingKeyFrames animation, double seconds, double value)
    {
        animation.KeyFrames.Add(new LinearDoubleKeyFrame
        {
            KeyTime = TimeSpan.FromSeconds(seconds),
            Value = value
        });
    }
}
