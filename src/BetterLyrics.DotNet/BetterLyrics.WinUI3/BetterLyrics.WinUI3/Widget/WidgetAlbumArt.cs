using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Models.Widget;
using System;
using System.IO;

namespace BetterLyrics.WinUI3.Widget;

/// <summary>
/// Converts the cover copy published by the main app into a data URI. Adaptive Card images
/// are embedded rather than referenced so the widget host does not need package identity access.
/// </summary>
internal static class WidgetAlbumArt
{
    private static string _cachedVersion = "";
    private static string _cachedDataUri = "";

    public static string GetDataUri(WidgetSnapshot snapshot)
    {
        var version = snapshot.AlbumArtVersion;
        if (string.IsNullOrEmpty(version))
        {
            _cachedVersion = "";
            _cachedDataUri = "";
            return "";
        }

        if (version == _cachedVersion)
        {
            return _cachedDataUri;
        }

        try
        {
            var path = PathHelper.WidgetAlbumArtPath;
            if (!File.Exists(path))
            {
                return Remember(version, "");
            }

            var bytes = File.ReadAllBytes(path);
            if (bytes.Length == 0)
            {
                return Remember(version, "");
            }

            return Remember(version, $"data:{GetMimeType(bytes)};base64,{Convert.ToBase64String(bytes)}");
        }
        catch
        {
            return Remember(version, "");
        }
    }

    private static string Remember(string version, string dataUri)
    {
        _cachedVersion = version;
        _cachedDataUri = dataUri;
        return dataUri;
    }

    private static string GetMimeType(byte[] bytes)
    {
        return FileHelper.GetImageFileExtension(bytes) switch
        {
            ".png" => "image/png",
            ".gif" => "image/gif",
            ".bmp" => "image/bmp",
            ".webp" => "image/webp",
            _ => "image/jpeg"
        };
    }
}
