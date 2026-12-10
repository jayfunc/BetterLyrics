namespace BetterLyrics.Sdk.Models.SettingsSchema;

public class NumberSettingDef : SettingDef
{
    public double Min { get; set; } = DefaultMin;
    public double Max { get; set; } = DefaultMax;
    public double Step { get; set; } = 1;

    public const double DefaultMin = -1_000_000_000;
    public const double DefaultMax = 1_000_000_000;
}
