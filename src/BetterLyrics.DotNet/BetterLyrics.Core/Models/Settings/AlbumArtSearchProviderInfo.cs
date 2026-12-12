// 2025/6/23 by Zhe Fang

using BetterLyrics.Core.Enums;
using CommunityToolkit.Mvvm.ComponentModel;
using System.Text.Json.Serialization;

namespace BetterLyrics.Core.Models.Settings;

public partial class AlbumArtSearchProviderInfo : ObservableObject
{
    public AlbumArtSearchProviderInfo()
    {
    }

    public AlbumArtSearchProviderInfo(AlbumArtProvider provider, bool isEnabled)
    {
        Provider = provider;
        IsEnabled = isEnabled;
    }

    [ObservableProperty]
    public partial bool IsEnabled { get; set; }

    [ObservableProperty]
    public partial AlbumArtProvider Provider { get; set; }

    /// <summary>
    /// Runtime availability, not persisted. The Last.fm provider is disabled while
    /// the built-in upload-only key is active because reads require a Pro key.
    /// </summary>
    [ObservableProperty]
    [JsonIgnore]
    public partial bool IsReadAvailable { get; set; } = true;
}