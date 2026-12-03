using CommunityToolkit.Mvvm.ComponentModel;

namespace BetterLyrics.Core.Models.Settings;

public partial class WidgetSettings : ObservableObject
{
    [ObservableProperty]
    public partial bool ShowLyrics { get; set; } = true;

    [ObservableProperty]
    public partial bool ShowPlaybackControls { get; set; } = true;
}
