using CommunityToolkit.Mvvm.ComponentModel;

namespace BetterLyrics.Core.Models.Stats;

public partial class ArtistPlayCount : ObservableObject
{
    public string Artist { get; set; }
    public int PlayCount { get; set; }
    public double TotalDurationSeconds { get; set; }
    public int Rank { get; set; }
    [ObservableProperty] public partial string? AvatarUrl { get; set; }

    public string Initial => string.IsNullOrWhiteSpace(Artist) ? "?" : Artist.Trim()[..1];

    public double RankBadgeOpacity => Rank switch
    {
        1 => 1.0,
        2 => 0.8,
        _ => 0.62
    };
}
