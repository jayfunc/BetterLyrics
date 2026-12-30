namespace BetterLyrics.Core.Interfaces.Services;

public interface IArtistImageService
{
    Task<string?> GetArtistImageUrlAsync(string artist, int size, CancellationToken token);
}
