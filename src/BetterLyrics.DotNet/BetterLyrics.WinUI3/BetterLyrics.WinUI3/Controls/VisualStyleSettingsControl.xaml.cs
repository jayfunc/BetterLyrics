using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Models.Settings;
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
    private const int PresetCustom = 5;

    private bool _isUpdatingPreset;
    private bool _isSubscribed;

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
        if (d is not VisualStyleSettingsControl control) return;

        control.Unsubscribe();
        control.Subscribe();
        control.UpdatePresetSelection();
    }

    private void VisualStyleSettingsControl_Loaded(object sender, RoutedEventArgs e)
    {
        Subscribe();
        UpdatePresetSelection();
    }

    private void VisualStyleSettingsControl_Unloaded(object sender, RoutedEventArgs e)
    {
        Unsubscribe();
    }

    private void Subscribe()
    {
        if (_isSubscribed || VisualStyleSettings == null) return;
        VisualStyleSettings.PropertyChanged += VisualStyleSettings_PropertyChanged;
        _isSubscribed = true;
    }

    private void Unsubscribe()
    {
        if (!_isSubscribed || VisualStyleSettings == null) return;
        VisualStyleSettings.PropertyChanged -= VisualStyleSettings_PropertyChanged;
        _isSubscribed = false;
    }

    private void VisualStyleSettings_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        UpdatePresetSelection();
    }

    private void UpdatePresetSelection()
    {
        if (_isUpdatingPreset || VisualStyleSettings == null) return;

        _isUpdatingPreset = true;
        PresetComboBox.SelectedIndex = GetMatchingPresetIndex(VisualStyleSettings);
        _isUpdatingPreset = false;
    }

    private void PresetComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingPreset || VisualStyleSettings == null) return;

        var index = PresetComboBox.SelectedIndex;

        // 自定义 is display-only: the index is derived from the current settings, so snap back.
        if (index == PresetCustom)
        {
            UpdatePresetSelection();
            return;
        }

        if (index < PresetOff || index > PresetPoster) return;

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
        s.IsVhsJitterEnabled = false;
        s.IsCrtCurvatureEnabled = false;
        s.IsFilmGrainEnabled = false;
        s.IsVignetteEnabled = false;
        s.ColorGrade = ColorGradeType.None;

        switch (preset)
        {
            case PresetRetroCrt:
                s.IsScanlineEnabled = true;
                s.ScanlineStrength = 45;
                s.ScanlineDriftSpeed = 3;
                s.IsCrtCurvatureEnabled = true;
                s.CrtCurvatureStrength = 30;
                s.IsChromaticAberrationEnabled = true;
                s.ChromaticAberrationStrength = 60;
                s.IsVignetteEnabled = true;
                s.VignetteStrength = 35;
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
        }
    }

    private static int GetMatchingPresetIndex(VisualStyleSettings s)
    {
        if (!s.IsPixelationEnabled &&
            !s.IsPaletteQuantizationEnabled &&
            !s.IsScanlineEnabled &&
            !s.IsChromaticAberrationEnabled &&
            !s.IsVhsJitterEnabled &&
            !s.IsCrtCurvatureEnabled &&
            !s.IsFilmGrainEnabled &&
            !s.IsVignetteEnabled &&
            s.ColorGrade == ColorGradeType.None)
            return PresetOff;

        if (!s.IsPixelationEnabled &&
            !s.IsPaletteQuantizationEnabled &&
            s.IsScanlineEnabled && s.ScanlineStrength == 45 && s.ScanlineDriftSpeed == 3 &&
            !s.IsVhsJitterEnabled &&
            s.IsCrtCurvatureEnabled && s.CrtCurvatureStrength == 30 &&
            s.IsChromaticAberrationEnabled && s.ChromaticAberrationStrength == 60 &&
            !s.IsFilmGrainEnabled &&
            s.IsVignetteEnabled && s.VignetteStrength == 35 &&
            s.ColorGrade == ColorGradeType.None)
            return PresetRetroCrt;

        if (!s.IsPixelationEnabled &&
            !s.IsPaletteQuantizationEnabled &&
            s.IsScanlineEnabled && s.ScanlineStrength == 30 && s.ScanlineDriftSpeed == 6 &&
            s.IsVhsJitterEnabled && s.VhsJitterStrength == 45 &&
            s.IsCrtCurvatureEnabled && s.CrtCurvatureStrength == 20 &&
            s.IsChromaticAberrationEnabled && s.ChromaticAberrationStrength == 85 &&
            s.IsFilmGrainEnabled && s.FilmGrainStrength == 35 && s.FilmGrainSize == 2 &&
            s.IsVignetteEnabled && s.VignetteStrength == 40 &&
            s.ColorGrade == ColorGradeType.None)
            return PresetVhs;

        if (!s.IsPixelationEnabled &&
            !s.IsPaletteQuantizationEnabled &&
            !s.IsScanlineEnabled &&
            !s.IsChromaticAberrationEnabled &&
            !s.IsVhsJitterEnabled &&
            !s.IsCrtCurvatureEnabled &&
            s.IsFilmGrainEnabled && s.FilmGrainStrength == 40 && s.FilmGrainSize == 1 &&
            s.IsVignetteEnabled && s.VignetteStrength == 35 &&
            s.ColorGrade == ColorGradeType.Warm && s.ColorGradeStrength == 35)
            return PresetFilm;

        if (!s.IsPixelationEnabled &&
            s.IsPaletteQuantizationEnabled && s.QuantizationLevels == 4 && s.IsQuantizationDitherEnabled &&
            !s.IsScanlineEnabled &&
            !s.IsChromaticAberrationEnabled &&
            !s.IsVhsJitterEnabled &&
            !s.IsCrtCurvatureEnabled &&
            !s.IsFilmGrainEnabled &&
            s.IsVignetteEnabled && s.VignetteStrength == 20 &&
            s.ColorGrade == ColorGradeType.None)
            return PresetPoster;

        return PresetCustom;
    }
}
