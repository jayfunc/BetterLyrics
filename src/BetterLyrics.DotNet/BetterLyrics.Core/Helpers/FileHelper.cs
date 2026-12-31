// 2025/6/23 by Zhe Fang

using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Extensions;
using BetterLyrics.Core.Models;
using System.Text;
using Ude;

namespace BetterLyrics.Core.Helpers;

public class FileHelper
{
    public static readonly string[] MusicExtensions =
    {
        ".mp3", ".aac", ".m4a", ".ogg", ".opus", ".wma", ".amr",
        ".flac", ".alac", ".ape", ".wv", ".tak",
        ".wav", ".aiff", ".aif", ".pcm", ".cda", ".dsf", ".dff", ".au", ".snd",
        ".mid", ".midi", ".mod", ".xm", ".it", ".s3m"
    };

    public static readonly string[] LyricExtensions =
        Enum.GetValues(typeof(LyricsProvider)).Cast<LyricsProvider>()
            .Where(x => x.IsLocal())
            .Select(x => x.GetLyricsFormat())
            .Where(x => x != LyricsFormat.NotSpecified)
            .Select(x => x.ToFileExtension())
            .ToArray();

    public static readonly HashSet<string> AllSupportedExtensions = new(MusicExtensions.Union(LyricExtensions));

    public static Encoding GetEncoding(string filename)
    {
        var bytes = File.ReadAllBytes(filename);
        var cdet = new CharsetDetector();
        cdet.Feed(bytes, 0, bytes.Length);
        cdet.DataEnd();
        var encoding = cdet.Charset;
        if (encoding == null)
        {
            return Encoding.UTF8;
        }

        return Encoding.GetEncoding(encoding);
    }

    public static async Task CopyFileAsync(string sourcePath, string destinationPath)
    {
        var dir = Path.GetDirectoryName(destinationPath);
        if (!Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }

        using (var sourceStream = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (var destinationStream =
               new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            await sourceStream.CopyToAsync(destinationStream);
        }
    }

    public static string SanitizeFileName(string fileName, char replacement = '_')
    {
        var invalidChars = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(fileName.Length);
        foreach (var c in fileName)
        {
            sb.Append(Array.IndexOf(invalidChars, c) >= 0 ? replacement : c);
        }

        return sb.ToString();
    }

    /// <summary>Guesses an image file extension from the leading bytes.</summary>
    public static string GetImageFileExtension(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
        {
            return ".jpg";
        }

        if (bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47)
        {
            return ".png";
        }

        if (bytes.Length >= 6 && bytes[0] == (byte)'G' && bytes[1] == (byte)'I' && bytes[2] == (byte)'F')
        {
            return ".gif";
        }

        if (bytes.Length >= 2 && bytes[0] == (byte)'B' && bytes[1] == (byte)'M')
        {
            return ".bmp";
        }

        if (bytes.Length >= 12 &&
            bytes[0] == (byte)'R' && bytes[1] == (byte)'I' && bytes[2] == (byte)'F' && bytes[3] == (byte)'F' &&
            bytes[8] == (byte)'W' && bytes[9] == (byte)'E' && bytes[10] == (byte)'B' && bytes[11] == (byte)'P')
        {
            return ".webp";
        }

        return ".img";
    }

    public static byte[]? ReadAlbumArtCache(SongInfo songInfo, string format, string cacheFolderPath)
    {
        var cacheFilePath = Path.Combine(cacheFolderPath, SanitizeFileName($"{songInfo.ToSearchString()}{format}"));
        if (File.Exists(cacheFilePath))
        {
            return File.ReadAllBytes(cacheFilePath);
        }

        return null;
    }

    public static void WriteAlbumArtCache(SongInfo songInfo, byte[] img, string format, string cacheFolderPath)
    {
        var cacheFilePath = Path.Combine(cacheFolderPath, SanitizeFileName($"{songInfo.ToSearchString()}{format}"));
        File.WriteAllBytes(cacheFilePath, img);
    }
}