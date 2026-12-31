using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Extensions;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Interfaces.Services;
using Microsoft.Extensions.Logging;
using System.Text.Json.Nodes;

namespace BetterLyrics.Core.Implementations.Services;

/// <summary>
/// Singleton Service
/// </summary>
public class ArtistImageService : IArtistImageService
{
    private readonly ISettingsService _settingsService;
    private readonly ILastFmService _lastFmService;
    private readonly ILogger<ArtistImageService> _logger;
    private readonly HttpClient _client;

    public ArtistImageService(ISettingsService settingsService, ILastFmService lastFmService,
        ILogger<ArtistImageService> logger, IHttpClientFactory httpClientFactory)
    {
        _settingsService = settingsService;
        _lastFmService = lastFmService;
        _logger = logger;
        _client = httpClientFactory.CreateClient();
        _client.DefaultRequestHeaders.Add("User-Agent",
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/91.0.4472.124 Safari/537.36");
    }

    public async Task<string?> GetArtistImageUrlAsync(string artist, int size, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(artist))
        {
            return null;
        }

        try
        {
            var providers = _settingsService.AppSettings.ArtistImageSearchProvidersInfo;

            foreach (var providerInfo in providers)
            {
                if (!providerInfo.IsEnabled)
                {
                    continue;
                }

                try
                {
                    token.ThrowIfCancellationRequested();

                    var cachedUrl = GetCachedImageUrl(providerInfo.Provider, artist, size);
                    if (cachedUrl != null)
                    {
                        _logger.LogDebug("Artist image cache hit for provider {Provider}: {Artist}.",
                            providerInfo.Provider, artist);
                        return cachedUrl;
                    }

                    if (providerInfo.Provider == ArtistImageProvider.LastFm && !_lastFmService.SupportsProReads)
                    {
                        continue;
                    }

                    var imageUrl = providerInfo.Provider switch
                    {
                        ArtistImageProvider.Netease => await SearchNeteaseAsync(artist, size, token),
                        ArtistImageProvider.LastFm => await SearchLastFmAsync(artist, token),
                        _ => null
                    };

                    if (string.IsNullOrEmpty(imageUrl))
                    {
                        continue;
                    }

                    var localUrl = await CacheImageAsync(providerInfo.Provider, artist, size, imageUrl, token);
                    return localUrl ?? imageUrl;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex,
                        "Provider {Provider} failed to search artist image for {Artist}.",
                        providerInfo.Provider, artist);
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in GetArtistImageUrlAsync.");
        }

        _logger.LogDebug("No artist image found for {Artist}.", artist);
        return null;
    }

    private static string? GetCachedImageUrl(ArtistImageProvider provider, string artist, int size)
    {
        try
        {
            var path = GetCacheFilePath(provider, artist, size);
            if (!File.Exists(path))
            {
                return null;
            }

            return new Uri(path).AbsoluteUri;
        }
        catch
        {
            return null;
        }
    }

    private async Task<string?> CacheImageAsync(ArtistImageProvider provider, string artist, int size,
        string imageUrl, CancellationToken token)
    {
        try
        {
            using var response = await _client.GetAsync(imageUrl, token);
            response.EnsureSuccessStatusCode();
            var bytes = await response.Content.ReadAsByteArrayAsync(token);
            if (bytes.Length == 0)
            {
                return null;
            }

            var path = GetCacheFilePath(provider, artist, size);
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            await File.WriteAllBytesAsync(path, bytes, token);

            _logger.LogDebug("Cached artist image from provider {Provider} for {Artist}.", provider, artist);
            return new Uri(path).AbsoluteUri;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to cache artist image from {Url}.", imageUrl);
            return null;
        }
    }

    private static string GetCacheFilePath(ArtistImageProvider provider, string artist, int size)
    {
        var fileName = FileHelper.SanitizeFileName($"{artist.Trim().ToLowerInvariant()}_{size}") + ".jpg";
        return Path.Combine(provider.GetCacheDirectory(), fileName);
    }

    private async Task<string?> SearchNeteaseAsync(string artist, int size, CancellationToken token)
    {
        try
        {
            var searchUrl =
                $"https://music.163.com/api/search/get/web?s={Uri.EscapeDataString(artist.Trim())}&type=100&limit=3";
            using var request = new HttpRequestMessage(HttpMethod.Get, searchUrl);
            request.Headers.Referrer = new Uri("https://music.163.com/");

            using var response = await _client.SendAsync(request, token);
            response.EnsureSuccessStatusCode();
            var body = await response.Content.ReadAsStringAsync(token);

            var json = JsonNode.Parse(body);
            var artists = json?["result"]?["artists"]?.AsArray();
            if (artists != null)
            {
                var normalized = NormalizeArtistName(artist);
                foreach (var node in artists)
                {
                    var name = node?["name"]?.ToString();
                    var picUrl = node?["picUrl"]?.ToString();
                    if (string.IsNullOrEmpty(picUrl))
                    {
                        continue;
                    }

                    if (!string.Equals(NormalizeArtistName(name), normalized, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    return $"{picUrl}?param={size}y{size}";
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to fetch artist image from Netease for {Artist}.", artist);
        }

        return null;
    }

    private async Task<string?> SearchLastFmAsync(string artist, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();

            var artistInfo = await _lastFmService.GetArtistInfoAsync(artist);
            token.ThrowIfCancellationRequested();

            var images = artistInfo?.Images;
            if (images != null && images.Count > 0)
            {
                var imgUrl = images[images.Count - 1].Url;
                if (!string.IsNullOrEmpty(imgUrl) && imgUrl.Contains("http") &&
                    !imgUrl.Contains("2a96cbd8b46e442fc41c2b86b821562f"))
                {
                    return imgUrl;
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to fetch artist image from Last.fm for {Artist}.", artist);
        }

        return null;
    }

    private static string NormalizeArtistName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        return string.Concat(value.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .ToLowerInvariant();
    }
}
