namespace BetterLyrics.Core.Helpers;

public static class PluginNaming
{
    public const string Pattern = "BetterLyrics.Plugins.<Capability>.<Name>";

    public static readonly IReadOnlyList<string> Capabilities =
    [
        "Source",
        "Translation",
        "Transliteration",
        "PostProcessor",
        "AI"
    ];

    public static bool IsValid(string? pluginId)
    {
        if (string.IsNullOrEmpty(pluginId))
        {
            return false;
        }

        var segments = pluginId.Split('.');
        if (segments.Length < 4)
        {
            return false;
        }

        if (segments[0] != "BetterLyrics" || segments[1] != "Plugins")
        {
            return false;
        }

        if (!Capabilities.Contains(segments[2]))
        {
            return false;
        }

        for (var i = 3; i < segments.Length; i++)
        {
            if (!IsNameSegment(segments[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsNameSegment(string segment)
    {
        if (segment.Length == 0 || !char.IsAsciiLetterUpper(segment[0]))
        {
            return false;
        }

        for (var i = 1; i < segment.Length; i++)
        {
            if (!char.IsAsciiLetterOrDigit(segment[i]))
            {
                return false;
            }
        }

        return true;
    }
}
