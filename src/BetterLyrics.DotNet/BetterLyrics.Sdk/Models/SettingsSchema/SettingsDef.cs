namespace BetterLyrics.Sdk.Models.SettingsSchema;

public abstract class SettingDef
{
    public string Key { get; set; } = string.Empty;
    public string Header { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public object? Value { get; set; }
}
