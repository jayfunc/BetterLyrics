using BetterLyrics.Core.Enums;
using CommunityToolkit.Mvvm.ComponentModel;
using System.Text.Json.Serialization;
using IconType = FluentIcons.Common.Symbol;

namespace BetterLyrics.Core.Models.Settings;

public class SongsTabInfo : ObservableObject
{
    public string? Name { get; set; } = "";

    public string Icon { get; set; } = "";

    public CommonSongProperty FilterProperty { get; set; } = CommonSongProperty.Title;

    public string? FilterValue { get; set; } = "";

    [JsonIgnore]
    public IconType IconValue => Icon switch
    {
        "\uE8A9" => IconType.Grid, // legacy Segoe codepoint (ViewAll)
        "\uE7BC" => IconType.ReadingList, // legacy Segoe codepoint (ReadingList)
        _ => Enum.TryParse<IconType>(Icon, true, out var value) ? value : IconType.Home,
    };

    public bool IsDefault => Icon == nameof(IconType.Grid) || Icon == "\uE8A9";
}
