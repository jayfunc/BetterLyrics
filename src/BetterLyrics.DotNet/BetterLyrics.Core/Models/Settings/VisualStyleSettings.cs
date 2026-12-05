using BetterLyrics.Core.Enums;
using CommunityToolkit.Mvvm.ComponentModel;
using System.Text.Json.Serialization;

namespace BetterLyrics.Core.Models.Settings;

public partial class VisualStyleSettings : ObservableObject, ICloneable
{
    [ObservableProperty]
    public partial bool IsPixelationEnabled { get; set; } = false;

    [ObservableProperty]
    public partial int PixelationBlockSize { get; set; } = 6;

    [ObservableProperty]
    public partial bool IsPaletteQuantizationEnabled { get; set; } = false;

    [ObservableProperty]
    public partial int QuantizationLevels { get; set; } = 6;

    [ObservableProperty]
    public partial bool IsQuantizationDitherEnabled { get; set; } = true;

    [ObservableProperty]
    public partial bool IsScanlineEnabled { get; set; } = false;

    [ObservableProperty]
    public partial int ScanlineStrength { get; set; } = 35;

    [ObservableProperty]
    public partial int ScanlineDriftSpeed { get; set; } = 0;

    [ObservableProperty]
    public partial bool IsChromaticAberrationEnabled { get; set; } = false;

    [ObservableProperty]
    public partial int ChromaticAberrationStrength { get; set; } = 50;

    [ObservableProperty]
    public partial bool IsChromaticAberrationRadial { get; set; } = false;

    [ObservableProperty]
    public partial bool IsFilmGrainEnabled { get; set; } = false;

    [ObservableProperty]
    public partial int FilmGrainStrength { get; set; } = 30;

    [ObservableProperty]
    public partial int FilmGrainSize { get; set; } = 1;

    [ObservableProperty]
    public partial bool IsFilmDustEnabled { get; set; } = false;

    [ObservableProperty]
    public partial int FilmDustStrength { get; set; } = 30;

    [ObservableProperty]
    public partial bool IsFilmGateWeaveEnabled { get; set; } = false;

    [ObservableProperty]
    public partial int FilmGateWeaveStrength { get; set; } = 20;

    [ObservableProperty]
    public partial bool IsVhsJitterEnabled { get; set; } = false;

    [ObservableProperty]
    public partial int VhsJitterStrength { get; set; } = 45;

    [ObservableProperty]
    public partial bool IsCrtCurvatureEnabled { get; set; } = false;

    [ObservableProperty]
    public partial int CrtCurvatureStrength { get; set; } = 30;

    [ObservableProperty]
    public partial bool IsPhosphorMaskEnabled { get; set; } = false;

    [ObservableProperty]
    public partial int PhosphorMaskStrength { get; set; } = 25;

    [ObservableProperty]
    public partial bool IsScreenFlickerEnabled { get; set; } = false;

    [ObservableProperty]
    public partial int ScreenFlickerStrength { get; set; } = 8;

    [ObservableProperty]
    public partial int ScreenCornerRadius { get; set; } = 0;

    [ObservableProperty]
    public partial bool IsVignetteEnabled { get; set; } = false;

    [ObservableProperty]
    public partial int VignetteStrength { get; set; } = 30;

    [ObservableProperty]
    public partial ColorGradeType ColorGrade { get; set; } = ColorGradeType.None;

    [ObservableProperty]
    public partial int ColorGradeStrength { get; set; } = 40;

    [ObservableProperty]
    public partial int ColorGradeBrightness { get; set; } = 0;

    [ObservableProperty]
    public partial int ColorGradeContrast { get; set; } = 0;

    [ObservableProperty]
    public partial int ColorGradeSaturation { get; set; } = 100;

    [ObservableProperty]
    public partial int ColorGradeTemperature { get; set; } = 0;

    [ObservableProperty]
    public partial bool IsBloomEnabled { get; set; } = false;

    [ObservableProperty]
    public partial int BloomStrength { get; set; } = 35;

    [JsonIgnore]
    public bool HasAnyEffect =>
        IsPixelationEnabled || IsPaletteQuantizationEnabled || IsScanlineEnabled ||
        IsChromaticAberrationEnabled || IsVhsJitterEnabled || IsCrtCurvatureEnabled ||
        IsFilmGrainEnabled || IsVignetteEnabled || ColorGrade != ColorGradeType.None ||
        IsPhosphorMaskEnabled || IsScreenFlickerEnabled || IsBloomEnabled ||
        IsFilmDustEnabled || IsFilmGateWeaveEnabled || ScreenCornerRadius > 0 ||
        ColorGradeBrightness != 0 || ColorGradeContrast != 0 ||
        ColorGradeSaturation != 100 || ColorGradeTemperature != 0;

    public object Clone()
    {
        return new VisualStyleSettings
        {
            IsPixelationEnabled = IsPixelationEnabled,
            PixelationBlockSize = PixelationBlockSize,
            IsPaletteQuantizationEnabled = IsPaletteQuantizationEnabled,
            QuantizationLevels = QuantizationLevels,
            IsQuantizationDitherEnabled = IsQuantizationDitherEnabled,
            IsScanlineEnabled = IsScanlineEnabled,
            ScanlineStrength = ScanlineStrength,
            ScanlineDriftSpeed = ScanlineDriftSpeed,
            IsChromaticAberrationEnabled = IsChromaticAberrationEnabled,
            ChromaticAberrationStrength = ChromaticAberrationStrength,
            IsChromaticAberrationRadial = IsChromaticAberrationRadial,
            IsVhsJitterEnabled = IsVhsJitterEnabled,
            VhsJitterStrength = VhsJitterStrength,
            IsCrtCurvatureEnabled = IsCrtCurvatureEnabled,
            CrtCurvatureStrength = CrtCurvatureStrength,
            IsPhosphorMaskEnabled = IsPhosphorMaskEnabled,
            PhosphorMaskStrength = PhosphorMaskStrength,
            IsScreenFlickerEnabled = IsScreenFlickerEnabled,
            ScreenFlickerStrength = ScreenFlickerStrength,
            ScreenCornerRadius = ScreenCornerRadius,
            IsFilmGrainEnabled = IsFilmGrainEnabled,
            FilmGrainStrength = FilmGrainStrength,
            FilmGrainSize = FilmGrainSize,
            IsFilmDustEnabled = IsFilmDustEnabled,
            FilmDustStrength = FilmDustStrength,
            IsFilmGateWeaveEnabled = IsFilmGateWeaveEnabled,
            FilmGateWeaveStrength = FilmGateWeaveStrength,
            IsVignetteEnabled = IsVignetteEnabled,
            VignetteStrength = VignetteStrength,
            ColorGrade = ColorGrade,
            ColorGradeStrength = ColorGradeStrength,
            ColorGradeBrightness = ColorGradeBrightness,
            ColorGradeContrast = ColorGradeContrast,
            ColorGradeSaturation = ColorGradeSaturation,
            ColorGradeTemperature = ColorGradeTemperature,
            IsBloomEnabled = IsBloomEnabled,
            BloomStrength = BloomStrength
        };
    }
}
