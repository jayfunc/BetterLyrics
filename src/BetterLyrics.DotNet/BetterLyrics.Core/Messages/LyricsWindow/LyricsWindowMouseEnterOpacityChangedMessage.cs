using BetterLyrics.Core.Models.Settings;

namespace BetterLyrics.Core.Messages.LyricsWindow;

public sealed class LyricsWindowMouseEnterOpacityChangedMessage(LyricsWindowStatus sender)
{
    public LyricsWindowStatus Sender { get; } = sender;
}
