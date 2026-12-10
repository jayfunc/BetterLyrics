namespace BetterLyrics.Sdk.Models.SettingsSchema;

public class ChoiceSettingDef : SettingDef
{
    public IReadOnlyList<string> Options { get; set; } = [];
}
