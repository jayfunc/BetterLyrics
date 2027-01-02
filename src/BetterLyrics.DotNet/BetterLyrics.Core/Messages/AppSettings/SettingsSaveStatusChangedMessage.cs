namespace BetterLyrics.Core.Messages.AppSettings;

public sealed class SettingsSaveStatusChangedMessage(bool isSaving, bool showSaved)
{
    public bool IsSaving { get; } = isSaving;

    public bool ShowSaved { get; } = showSaved;
}
