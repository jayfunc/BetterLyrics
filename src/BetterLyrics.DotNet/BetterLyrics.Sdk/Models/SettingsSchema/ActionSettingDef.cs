namespace BetterLyrics.Sdk.Models.SettingsSchema;

public class ActionSettingDef : SettingDef
{
    public string ButtonText { get; set; } = string.Empty;

    /// <summary>
    /// Invoked with the setting key. The host awaits the returned task and keeps the button
    /// disabled meanwhile.
    /// </summary>
    public Func<string, Task> Action { get; set; } = _ => Task.CompletedTask;
}
