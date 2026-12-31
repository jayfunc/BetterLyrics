using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Models.Settings;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.ComponentModel;

namespace BetterLyrics.WinUI3.Controls;

public sealed partial class VisualStyleSettingsControl : UserControl
{
    private const int PresetOff = 0;
    private const int PresetRetroCrt = 1;
    private const int PresetVhs = 2;
    private const int PresetFilm = 3;
    private const int PresetPoster = 4;
    private const int PresetAmberCrt = 5;

    private bool _isUpdatingPreset;
    private bool _isSubscribed;
    private bool _amberCrtAvailable;

    public static readonly DependencyProperty VisualStyleSettingsProperty =
        DependencyProperty.Register(nameof(VisualStyleSettings), typeof(VisualStyleSettings),
            typeof(VisualStyleSettingsControl), new PropertyMetadata(default, OnVisualStyleSettingsChanged));

    public VisualStyleSettings VisualStyleSettings
    {
        get => (VisualStyleSettings)GetValue(VisualStyleSettingsProperty);
        set => SetValue(VisualStyleSettingsProperty, value);
    }

    public VisualStyleSettingsControl()
    {
        InitializeComponent();
        Loaded += VisualStyleSettingsControl_Loaded;
        Unloaded += VisualStyleSettingsControl_Unloaded;
    }

    private static void OnVisualStyleSettingsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not VisualStyleSettingsControl control)
        {
            return;
        }

        control.Unsubscribe();
        control.Subscribe();
        control.UpdatePresetSelection();
    }

    private void VisualStyleSettingsControl_Loaded(object sender, RoutedEventArgs e)
    {
        EnsureHiddenPresets();
        Subscribe();
        UpdatePresetSelection();
    }

    private void EnsureHiddenPresets()
    {
        if (_amberCrtAvailable)
        {
            return;
        }

        var unlocked = Ioc.Default.GetRequiredService<ISettingsService>()
            .AppSettings.GeneralSettings.CreditsWatchCount > 0;
        if (!unlocked)
        {
            return;
        }

        var item = new ComboBoxItem
        {
            Content = Ioc.Default.GetRequiredService<ILocalizationService>()
                .GetLocalizedString("SettingsPageVisualStylePresetAmberCrt/Content")
        };
        var customIndex = PresetComboBox.Items.IndexOf(PresetCustomItem);

        _isUpdatingPreset = true;
        PresetComboBox.Items.Insert(customIndex, item);
        _amberCrtAvailable = true;
        _isUpdatingPreset = false;
    }

    private void VisualStyleSettingsControl_Unloaded(object sender, RoutedEventArgs e)
    {
        Unsubscribe();
    }

    private void Subscribe()
    {
        if (_isSubscribed || VisualStyleSettings == null)
        {
            return;
        }

        VisualStyleSettings.PropertyChanged += VisualStyleSettings_PropertyChanged;
        _isSubscribed = true;
    }

    private void Unsubscribe()
    {
        if (!_isSubscribed || VisualStyleSettings == null)
        {
            return;
        }

        VisualStyleSettings.PropertyChanged -= VisualStyleSettings_PropertyChanged;
        _isSubscribed = false;
    }

    private void VisualStyleSettings_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        UpdatePresetSelection();
    }

    private void UpdatePresetSelection()
    {
        if (_isUpdatingPreset || VisualStyleSettings == null)
        {
            return;
        }

        _isUpdatingPreset = true;
        PresetComboBox.SelectedIndex = GetMatchingPresetIndex(
            VisualStyleSettings,
            _amberCrtAvailable,
            PresetComboBox.Items.IndexOf(PresetCustomItem));
        _isUpdatingPreset = false;
    }

    private void PresetComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingPreset || VisualStyleSettings == null)
        {
            return;
        }

        var index = PresetComboBox.SelectedIndex;
        var customIndex = PresetComboBox.Items.IndexOf(PresetCustomItem);

        // 自定义 is display-only: the index is derived from the current settings, so snap back.
        if (index == customIndex)
        {
            UpdatePresetSelection();
            return;
        }

        if (index == PresetAmberCrt && _amberCrtAvailable)
        {
            _isUpdatingPreset = true;
            ApplyPreset(VisualStyleSettings, PresetAmberCrt);
            _isUpdatingPreset = false;

            UpdatePresetSelection();
            return;
        }

        if (index < PresetOff || index > PresetPoster)
        {
            return;
        }

        _isUpdatingPreset = true;
        ApplyPreset(VisualStyleSettings, index);
        _isUpdatingPreset = false;

        UpdatePresetSelection();
    }

    private static void ApplyPreset(VisualStyleSettings s, int preset)
    {
        s.IsPixelationEnabled = false;
        s.IsPaletteQuantizationEnabled = false;
        s.IsScanlineEnabled = false;
        s.IsChromaticAberrationEnabled = false;
        s.IsChromaticAberrationRadial = false;
        s.IsVhsJitterEnabled = false;
        s.IsCrtCurvatureEnabled = false;
        s.IsPhosphorMaskEnabled = false;
        s.PhosphorMaskStrength = 25;
        s.IsScreenFlickerEnabled = false;
        s.ScreenFlickerStrength = 8;
        s.ScreenCornerRadius = 0;
        s.IsFilmGrainEnabled = false;
        s.IsFilmDustEnabled = false;
        s.FilmDustStrength = 30;
        s.IsFilmGateWeaveEnabled = false;
        s.FilmGateWeaveStrength = 20;
        s.IsVignetteEnabled = false;
        s.IsBloomEnabled = false;
        s.BloomStrength = 35;
        s.ColorGrade = ColorGradeType.None;
        s.ColorGradeBrightness = 0;
        s.ColorGradeContrast = 0;
        s.ColorGradeSaturation = 100;
        s.ColorGradeTemperature = 0;

        switch (preset)
        {
            case PresetRetroCrt:
                s.IsScanlineEnabled = true;
                s.ScanlineStrength = 45;
                s.ScanlineDriftSpeed = 3;
                s.IsCrtCurvatureEnabled = true;
                s.CrtCurvatureStrength = 30;
                s.ScreenCornerRadius = 25;
                s.IsChromaticAberrationEnabled = true;
                s.ChromaticAberrationStrength = 35;
                s.IsChromaticAberrationRadial = true;
                s.IsPhosphorMaskEnabled = true;
                s.PhosphorMaskStrength = 10;
                s.IsScreenFlickerEnabled = true;
                s.ScreenFlickerStrength = 7;
                s.IsBloomEnabled = true;
                s.BloomStrength = 12;
                s.IsVignetteEnabled = true;
                s.VignetteStrength = 22;
                break;

            case PresetVhs:
                s.IsScanlineEnabled = true;
                s.ScanlineStrength = 30;
                s.ScanlineDriftSpeed = 6;
                s.IsVhsJitterEnabled = true;
                s.VhsJitterStrength = 45;
                s.IsCrtCurvatureEnabled = true;
                s.CrtCurvatureStrength = 20;
                s.IsChromaticAberrationEnabled = true;
                s.ChromaticAberrationStrength = 85;
                s.IsScreenFlickerEnabled = true;
                s.ScreenFlickerStrength = 6;
                s.IsFilmGrainEnabled = true;
                s.FilmGrainStrength = 35;
                s.FilmGrainSize = 2;
                s.IsVignetteEnabled = true;
                s.VignetteStrength = 40;
                break;

            case PresetFilm:
                s.IsFilmGrainEnabled = true;
                s.FilmGrainStrength = 40;
                s.FilmGrainSize = 1;
                s.IsFilmDustEnabled = true;
                s.FilmDustStrength = 30;
                s.IsFilmGateWeaveEnabled = true;
                s.FilmGateWeaveStrength = 20;
                s.IsVignetteEnabled = true;
                s.VignetteStrength = 35;
                s.ColorGrade = ColorGradeType.Warm;
                s.ColorGradeStrength = 35;
                break;

            case PresetPoster:
                s.IsPaletteQuantizationEnabled = true;
                s.QuantizationLevels = 4;
                s.IsQuantizationDitherEnabled = true;
                s.IsVignetteEnabled = true;
                s.VignetteStrength = 20;
                break;

            case PresetAmberCrt:
                s.IsScanlineEnabled = true;
                s.ScanlineStrength = 40;
                s.ScanlineDriftSpeed = 2;
                s.IsCrtCurvatureEnabled = true;
                s.CrtCurvatureStrength = 20;
                s.ScreenCornerRadius = 20;
                s.IsChromaticAberrationEnabled = true;
                s.ChromaticAberrationStrength = 30;
                s.IsChromaticAberrationRadial = true;
                s.IsPhosphorMaskEnabled = true;
                s.PhosphorMaskStrength = 14;
                s.IsScreenFlickerEnabled = true;
                s.ScreenFlickerStrength = 5;
                s.IsBloomEnabled = true;
                s.BloomStrength = 10;
                s.IsVignetteEnabled = true;
                s.VignetteStrength = 28;
                s.ColorGrade = ColorGradeType.Mono;
                s.ColorGradeStrength = 60;
                s.ColorGradeBrightness = 2;
                s.ColorGradeContrast = 8;
                s.ColorGradeSaturation = 100;
                s.ColorGradeTemperature = 45;
                break;
        }
    }

    private static bool AreColorAdjustNeutral(VisualStyleSettings s) =>
        s.ColorGradeBrightness == 0 &&
        s.ColorGradeContrast == 0 &&
        s.ColorGradeSaturation == 100 &&
        s.ColorGradeTemperature == 0;

    private static bool AreExtraEffectsOff(VisualStyleSettings s) =>
        !s.IsPhosphorMaskEnabled &&
        !s.IsScreenFlickerEnabled &&
        !s.IsBloomEnabled &&
        !s.IsFilmDustEnabled &&
        !s.IsFilmGateWeaveEnabled &&
        s.ScreenCornerRadius == 0 &&
        AreColorAdjustNeutral(s);

    private static int GetMatchingPresetIndex(VisualStyleSettings s, bool amberCrtAvailable, int customIndex)
    {
        if (amberCrtAvailable &&
            !s.IsPixelationEnabled &&
            !s.IsPaletteQuantizationEnabled &&
            s.IsScanlineEnabled && s.ScanlineStrength == 40 && s.ScanlineDriftSpeed == 2 &&
            !s.IsVhsJitterEnabled &&
            s.IsCrtCurvatureEnabled && s.CrtCurvatureStrength == 20 &&
            s.ScreenCornerRadius == 20 &&
            s.IsChromaticAberrationEnabled && s.ChromaticAberrationStrength == 30 &&
            s.IsChromaticAberrationRadial &&
            s.IsPhosphorMaskEnabled && s.PhosphorMaskStrength == 14 &&
            s.IsScreenFlickerEnabled && s.ScreenFlickerStrength == 5 &&
            !s.IsFilmGrainEnabled &&
            s.IsBloomEnabled && s.BloomStrength == 10 &&
            !s.IsFilmDustEnabled &&
            !s.IsFilmGateWeaveEnabled &&
            s.IsVignetteEnabled && s.VignetteStrength == 28 &&
            s.ColorGrade == ColorGradeType.Mono && s.ColorGradeStrength == 60 &&
            s.ColorGradeBrightness == 2 && s.ColorGradeContrast == 8 &&
            s.ColorGradeSaturation == 100 && s.ColorGradeTemperature == 45)
        {
            return PresetAmberCrt;
        }

        if (!s.IsPixelationEnabled &&
            !s.IsPaletteQuantizationEnabled &&
            !s.IsScanlineEnabled &&
            !s.IsChromaticAberrationEnabled &&
            !s.IsChromaticAberrationRadial &&
            !s.IsVhsJitterEnabled &&
            !s.IsCrtCurvatureEnabled &&
            !s.IsFilmGrainEnabled &&
            !s.IsVignetteEnabled &&
            s.ColorGrade == ColorGradeType.None &&
            AreExtraEffectsOff(s))
        {
            return PresetOff;
        }

        if (!s.IsPixelationEnabled &&
            !s.IsPaletteQuantizationEnabled &&
            s.IsScanlineEnabled && s.ScanlineStrength == 45 && s.ScanlineDriftSpeed == 3 &&
            !s.IsVhsJitterEnabled &&
            s.IsCrtCurvatureEnabled && s.CrtCurvatureStrength == 30 &&
            s.ScreenCornerRadius == 25 &&
            s.IsChromaticAberrationEnabled && s.ChromaticAberrationStrength == 35 &&
            s.IsChromaticAberrationRadial &&
            s.IsPhosphorMaskEnabled && s.PhosphorMaskStrength == 10 &&
            s.IsScreenFlickerEnabled && s.ScreenFlickerStrength == 7 &&
            !s.IsFilmGrainEnabled &&
            s.IsBloomEnabled && s.BloomStrength == 12 &&
            !s.IsFilmDustEnabled &&
            !s.IsFilmGateWeaveEnabled &&
            s.IsVignetteEnabled && s.VignetteStrength == 22 &&
            s.ColorGrade == ColorGradeType.None &&
            AreColorAdjustNeutral(s))
        {
            return PresetRetroCrt;
        }

        if (!s.IsPixelationEnabled &&
            !s.IsPaletteQuantizationEnabled &&
            s.IsScanlineEnabled && s.ScanlineStrength == 30 && s.ScanlineDriftSpeed == 6 &&
            s.IsVhsJitterEnabled && s.VhsJitterStrength == 45 &&
            s.IsCrtCurvatureEnabled && s.CrtCurvatureStrength == 20 &&
            s.ScreenCornerRadius == 0 &&
            s.IsChromaticAberrationEnabled && s.ChromaticAberrationStrength == 85 &&
            !s.IsChromaticAberrationRadial &&
            !s.IsPhosphorMaskEnabled &&
            s.IsScreenFlickerEnabled && s.ScreenFlickerStrength == 6 &&
            s.IsFilmGrainEnabled && s.FilmGrainStrength == 35 && s.FilmGrainSize == 2 &&
            !s.IsBloomEnabled &&
            !s.IsFilmDustEnabled &&
            !s.IsFilmGateWeaveEnabled &&
            s.IsVignetteEnabled && s.VignetteStrength == 40 &&
            s.ColorGrade == ColorGradeType.None &&
            AreColorAdjustNeutral(s))
        {
            return PresetVhs;
        }

        if (!s.IsPixelationEnabled &&
            !s.IsPaletteQuantizationEnabled &&
            !s.IsScanlineEnabled &&
            !s.IsChromaticAberrationEnabled &&
            !s.IsChromaticAberrationRadial &&
            !s.IsVhsJitterEnabled &&
            !s.IsCrtCurvatureEnabled &&
            !s.IsPhosphorMaskEnabled &&
            !s.IsScreenFlickerEnabled &&
            s.ScreenCornerRadius == 0 &&
            s.IsFilmGrainEnabled && s.FilmGrainStrength == 40 && s.FilmGrainSize == 1 &&
            s.IsFilmDustEnabled && s.FilmDustStrength == 30 &&
            s.IsFilmGateWeaveEnabled && s.FilmGateWeaveStrength == 20 &&
            !s.IsBloomEnabled &&
            s.IsVignetteEnabled && s.VignetteStrength == 35 &&
            s.ColorGrade == ColorGradeType.Warm && s.ColorGradeStrength == 35 &&
            AreColorAdjustNeutral(s))
        {
            return PresetFilm;
        }

        if (!s.IsPixelationEnabled &&
            s.IsPaletteQuantizationEnabled && s.QuantizationLevels == 4 && s.IsQuantizationDitherEnabled &&
            !s.IsScanlineEnabled &&
            !s.IsChromaticAberrationEnabled &&
            !s.IsChromaticAberrationRadial &&
            !s.IsVhsJitterEnabled &&
            !s.IsCrtCurvatureEnabled &&
            !s.IsFilmGrainEnabled &&
            s.IsVignetteEnabled && s.VignetteStrength == 20 &&
            s.ColorGrade == ColorGradeType.None &&
            AreExtraEffectsOff(s))
        {
            return PresetPoster;
        }

        return customIndex;
    }
}
