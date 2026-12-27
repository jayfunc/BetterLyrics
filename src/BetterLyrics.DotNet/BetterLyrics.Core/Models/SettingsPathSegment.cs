namespace BetterLyrics.Core.Models;

public sealed class SettingsPathSegment
{
    public string Label { get; init; } = string.Empty;
    public SettingSearchItem Target { get; init; } = new();
}
