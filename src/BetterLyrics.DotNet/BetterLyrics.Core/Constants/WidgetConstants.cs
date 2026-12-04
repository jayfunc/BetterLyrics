namespace BetterLyrics.Core.Constants;

public static class WidgetConstants
{
    public const string StateFileName = "widget-state.json";
    public const string AlbumArtFileName = "widget-album-art.jpg";
    public const string CommandPipeName = "BetterLyrics.WidgetBridge";

    /// <summary>
    /// Longest edge of the cover copy published to the widget. The card embeds it as a data URI,
    /// so it must stay small enough for the widget update payload.
    /// </summary>
    public const int AlbumArtMaxEdge = 320;

    public const string WidgetDefinitionId = "BetterLyrics_NowPlaying";

    public const string PlayPauseVerb = "toggle";
    public const string NextVerb = "next";
    public const string PreviousVerb = "prev";
    public const string OpenVerb = "open";
    public const string OpenUri = "betterlyrics://player";

    /// <summary>
    /// The main app rewrites the snapshot on this interval so the provider can distinguish
    /// a running app from a crashed or closed one.
    /// </summary>
    public const int SnapshotHeartbeatMilliseconds = 15_000;

    /// <summary>
    /// Snapshots older than this are treated as stale and replaced with the idle card.
    /// </summary>
    public const int SnapshotStaleMilliseconds = 60_000;
}
