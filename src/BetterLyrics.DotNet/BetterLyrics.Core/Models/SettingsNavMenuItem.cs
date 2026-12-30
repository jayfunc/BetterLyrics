using BetterLyrics.Core.Enums;
using IconType = FluentIcons.Common.Symbol;

namespace BetterLyrics.Core.Models;

public class SettingsNavMenuItem
{
    public string Label { get; set; }
    public IconType Icon { get; set; }
    public SettingsSection Section { get; set; }
}
