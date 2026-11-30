using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Models;

namespace BetterLyrics.Core.Interfaces.Services;

public interface IAlbumArtSearchService
{
    Task<AlbumArtSearchResult?> SearchAsync(SongInfo songInfo, byte[]? bufferFromSMTC, bool ignoreCache,
        CancellationToken token);
    Task<string?> GetAlbumArtUrlAsync(SongInfo songInfo, OnlineAlbumArtProvider source, int size, CancellationToken token);
}