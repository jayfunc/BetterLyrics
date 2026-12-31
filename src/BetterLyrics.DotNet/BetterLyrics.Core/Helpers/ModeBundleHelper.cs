using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Settings;
using BetterLyrics.Core.Serialization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace BetterLyrics.Core.Helpers;

public enum ModeBundleReadStatus
{
    Success,
    InvalidPackage,
    UnsupportedVersion,
}

public sealed record ModeBundleReadResult(
    ModeBundleReadStatus Status,
    LyricsWindowStatus? Mode,
    LayoutProfile? Layout);

public static class ModeBundleHelper
{
    public const string FileExtension = ".blm";
    public const string Format = "betterlyrics.mode";
    public const int Version = 1;

    private const string ManifestEntryName = "manifest.json";
    private const int MaxEntryCount = 64;
    private const int MaxEntryBytes = 2 * 1024 * 1024;

    public static void Write(Stream destination, LyricsWindowStatus mode, LayoutProfile? layout)
    {
        using var archive = new ZipArchive(destination, ZipArchiveMode.Create, leaveOpen: true);

        WriteEntry(archive, ManifestEntryName, SerializeManifest());
        WriteEntry(archive, "mode.json",
            JsonSerializer.Serialize(mode, SourceGenerationContext.Default.LyricsWindowStatus));

        if (layout != null)
        {
            WriteEntry(archive, "layout.json",
                JsonSerializer.Serialize(layout, SourceGenerationContext.Default.LayoutProfile));
        }
    }

    public static ModeBundleReadResult Read(Stream stream)
    {
        try
        {
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            if (archive.Entries.Count == 0 || archive.Entries.Count > MaxEntryCount)
            {
                return Invalid;
            }

            var manifestEntry = archive.Entries.FirstOrDefault(x =>
                x.Name.Equals(ManifestEntryName, StringComparison.OrdinalIgnoreCase));

            if (manifestEntry != null)
            {
                var manifestJson = TryReadEntry(manifestEntry);
                var manifestStatus = ModeBundleReadStatus.InvalidPackage;
                if (manifestJson == null || !TryValidateManifest(manifestJson, out manifestStatus))
                {
                    return new ModeBundleReadResult(manifestStatus, null, null);
                }
            }

            LyricsWindowStatus? mode = null;
            LayoutProfile? layout = null;

            foreach (var entry in archive.Entries)
            {
                if (string.IsNullOrEmpty(entry.Name))
                {
                    continue;
                }

                if (manifestEntry != null && entry.FullName == manifestEntry.FullName)
                {
                    continue;
                }

                if (!entry.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var json = TryReadEntry(entry);
                if (json == null)
                {
                    continue;
                }

                if (TryDeserializeMode(json, out var parsedMode))
                {
                    if (mode != null)
                    {
                        return Invalid;
                    }

                    mode = parsedMode;
                }
                else if (TryDeserializeLayout(json, out var parsedLayout))
                {
                    if (layout != null)
                    {
                        return Invalid;
                    }

                    layout = parsedLayout;
                }
            }

            return mode == null
                ? Invalid
                : new ModeBundleReadResult(ModeBundleReadStatus.Success, mode, layout);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            return Invalid;
        }
    }

    public static bool TryDeserializeMode(string json, out LyricsWindowStatus? status)
    {
        status = null;

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty(nameof(LyricsWindowStatus.WindowBounds), out _))
            {
                return false;
            }

            status = JsonSerializer.Deserialize(json, SourceGenerationContext.Default.LyricsWindowStatus);
            return status != null;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static bool TryDeserializeLayout(string json, out LayoutProfile? layout)
    {
        layout = null;

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty(nameof(LayoutProfile.RowDefinitions), out _) ||
                !document.RootElement.TryGetProperty(nameof(LayoutProfile.ColumnDefinitions), out _) ||
                !document.RootElement.TryGetProperty(nameof(LayoutProfile.Placements), out _))
            {
                return false;
            }

            layout = JsonSerializer.Deserialize(json, SourceGenerationContext.Default.LayoutProfile);
            return layout != null;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static ModeBundleReadResult Invalid =>
        new(ModeBundleReadStatus.InvalidPackage, null, null);

    private static string SerializeManifest()
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteString("format", Format);
            writer.WriteNumber("version", Version);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteEntry(ZipArchive archive, string entryName, string content)
    {
        var entry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        writer.Write(content);
    }

    private static bool TryValidateManifest(string json, out ModeBundleReadStatus status)
    {
        status = ModeBundleReadStatus.InvalidPackage;

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            if (!root.TryGetProperty("format", out var format) ||
                format.ValueKind != JsonValueKind.String ||
                format.GetString() != Format)
            {
                return false;
            }

            if (!root.TryGetProperty("version", out var version) ||
                version.ValueKind != JsonValueKind.Number ||
                !version.TryGetInt32(out var versionValue) ||
                versionValue < 1)
            {
                return false;
            }

            if (versionValue > Version)
            {
                status = ModeBundleReadStatus.UnsupportedVersion;
                return false;
            }

            status = ModeBundleReadStatus.Success;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string? TryReadEntry(ZipArchiveEntry entry)
    {
        try
        {
            using var stream = entry.Open();
            using var memory = new MemoryStream();
            var buffer = new byte[8192];

            int read;
            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (memory.Length + read > MaxEntryBytes)
                {
                    return null;
                }

                memory.Write(buffer, 0, read);
            }

            return Encoding.UTF8.GetString(memory.ToArray());
        }
        catch (Exception)
        {
            return null;
        }
    }
}
