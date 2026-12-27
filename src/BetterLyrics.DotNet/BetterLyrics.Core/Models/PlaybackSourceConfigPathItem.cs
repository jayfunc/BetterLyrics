using CommunityToolkit.Mvvm.ComponentModel;

namespace BetterLyrics.Core.Models;

public partial class PlaybackSourceConfigPathItem : ObservableObject
{
    public string? Aumid { get; init; }

    public string? Label { get; init; }

    public bool IsProvider => !string.IsNullOrEmpty(Aumid);

    public bool IsPage => !IsProvider;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowPlayingIndicator))]
    public partial bool IsFocused { get; set; }

    public bool ShowPlayingIndicator => IsProvider && IsFocused;

    [ObservableProperty] public partial bool IsPlaying { get; set; }
}
