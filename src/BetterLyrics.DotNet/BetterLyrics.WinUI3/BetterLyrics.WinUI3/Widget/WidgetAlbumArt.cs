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
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
        {
            return "image/jpeg";
        }

        if (bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47)
        {
            return "image/png";
        }

        if (bytes.Length >= 6 && bytes[0] == (byte)'G' && bytes[1] == (byte)'I' && bytes[2] == (byte)'F')
        {
            return "image/gif";
        }

        return "image/jpeg";
    }
}
