using BetterLyrics.Core.Enums;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BetterLyrics.Core.Models.Settings;

public partial class LastFMSettings : ObservableObject
{
    /// <summary>
    /// Null on settings written before the credential-mode split; the service migrates it on startup.
    /// </summary>
    [ObservableProperty]
    public partial LastFMCredentialMode? CredentialMode { get; set; }
}
