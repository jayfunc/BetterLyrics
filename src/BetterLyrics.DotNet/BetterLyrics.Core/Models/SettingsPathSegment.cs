namespace BetterLyrics.Core.Models;

public sealed class SettingsPathSegment
{
    public string Label { get; init; } = string.Empty;
    public bool IsLast { get; init; }
    public SettingSearchItem Target { get; init; } = new();
}
