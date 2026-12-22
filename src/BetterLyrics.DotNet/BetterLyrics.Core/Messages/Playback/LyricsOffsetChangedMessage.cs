using BetterLyrics.Core.Enums;

namespace BetterLyrics.Core.Messages.Playback;

public sealed class LyricsOffsetChangedMessage(string songKey, LyricsProvider? provider, int offsetMs)
{
    public string SongKey { get; } = songKey;

    public LyricsProvider? Provider { get; } = provider;

    public int OffsetMs { get; } = offsetMs;
}
