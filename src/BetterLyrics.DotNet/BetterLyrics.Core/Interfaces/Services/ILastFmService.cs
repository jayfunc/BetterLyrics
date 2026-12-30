using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Events;
using BetterLyrics.Core.Models;
using Hqub.Lastfm.Entities;

namespace BetterLyrics.Core.Interfaces.Services;

public interface ILastFmService
{
    User? User { get; }
    bool IsAuthenticated { get; }

    /// <summary>
    /// Whether an API key pair is available, either built in or user provided.
    /// </summary>
    bool IsConfigured { get; }

    /// <summary>
    /// Where the active API credentials come from.
    /// </summary>
    LastFMCredentialMode CredentialMode { get; }

    /// <summary>
    /// Whether the active credentials can call read APIs such as user info and album art.
    /// The built-in key can only upload scrobbles.
    /// </summary>
    bool SupportsProReads { get; }

    /// <summary>
    /// The active Last.fm API key.
    /// </summary>
    string? ApiKey { get; }

    /// <summary>
    /// The active Last.fm shared secret.
    /// </summary>
    string? SharedSecret { get; }

    event EventHandler<LastFMUserChangedEventArgs>? UserChanged;
    event EventHandler<LastFMIsAuthenticatedChangedEventArgs>? IsAuthenticatedChanged;

    /// <summary>
    /// Stores the user provided API credentials and switches to custom mode.
    /// Passing empty values removes them.
    /// </summary>
    Task ConfigureAsync(string? apiKey, string? sharedSecret);

    /// <summary>
    /// Switches between the built-in upload-only key and user provided credentials.
    /// </summary>
    Task SetCredentialModeAsync(LastFMCredentialMode mode);

    Task AuthAsync();
    Task ConfirmAuthAsync();
    Task UnAuthAsync();
    Task ConfirmUnAuthAsync();
    Task TrackAsync(SongInfo songInfo);
    Task UpdateNowPlayingAsync(SongInfo songInfo);
    Task RefreshAsync();
    Task<string?> GetAlbumArtUrlAsync(SongInfo songInfo);

    Task<Artist?> GetArtistInfoAsync(string artist);
}
