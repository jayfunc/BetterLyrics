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
    public partial bool IsScanlineEnabled { get; set; } = false;

    [ObservableProperty]
    public partial int ScanlineStrength { get; set; } = 35;

    [ObservableProperty]
    public partial bool IsFilmLookEnabled { get; set; } = false;

    [ObservableProperty]
    public partial int FilmStrength { get; set; } = 30;

    [JsonIgnore]
    public bool HasAnyEffect =>
        IsPixelationEnabled || IsPaletteQuantizationEnabled || IsScanlineEnabled || IsFilmLookEnabled;

    public object Clone()
    {
        return new VisualStyleSettings
        {
            IsPixelationEnabled = IsPixelationEnabled,
            PixelationBlockSize = PixelationBlockSize,
            IsPaletteQuantizationEnabled = IsPaletteQuantizationEnabled,
            QuantizationLevels = QuantizationLevels,
            IsScanlineEnabled = IsScanlineEnabled,
            ScanlineStrength = ScanlineStrength,
            IsFilmLookEnabled = IsFilmLookEnabled,
            FilmStrength = FilmStrength
        };
    }
}
