using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Models.Settings;

namespace BetterLyrics.Core.Messages.MediaLibrary;

public sealed class MediaSourceLyricsSearchTypeChangedMessage(
    MediaSourceProviderInfo provider,
    LyricsSearchType lyricsSearchType)
{
    public MediaSourceProviderInfo Provider { get; } = provider;
    public LyricsSearchType LyricsSearchType { get; } = lyricsSearchType;
}
