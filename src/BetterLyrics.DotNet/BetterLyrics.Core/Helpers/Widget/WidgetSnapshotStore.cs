using BetterLyrics.Core.Models.Widget;
using System.Text.Json;

namespace BetterLyrics.Core.Helpers.Widget;

/// <summary>
/// Reads and writes the playback snapshot shared with the widget provider process.
/// All operations are best effort: a missing or locked file must never break playback.
/// </summary>
public static class WidgetSnapshotStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    public static string FilePath => PathHelper.WidgetStatePath;

    public static void Write(WidgetSnapshot snapshot)
    {
        try
        {
            var path = FilePath;
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var tempPath = path + ".tmp";
            File.WriteAllText(tempPath, JsonSerializer.Serialize(snapshot, SerializerOptions));
            File.Move(tempPath, path, true);
        }
        catch
        {
            // Ignored: the widget is a non-critical surface.
        }
    }

    public static WidgetSnapshot? TryRead()
    {
        try
        {
            var path = FilePath;
            if (!File.Exists(path))
            {
                return null;
            }

            return JsonSerializer.Deserialize<WidgetSnapshot>(File.ReadAllText(path), SerializerOptions);
        }
        catch
        {
            return null;
        }
    }
}
