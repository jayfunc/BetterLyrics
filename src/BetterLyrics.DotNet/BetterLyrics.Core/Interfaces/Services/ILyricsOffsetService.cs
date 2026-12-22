using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Models;

namespace BetterLyrics.Core.Interfaces.Services;

public interface ILyricsOffsetService
{
    int GetOffset(SongInfo songInfo, LyricsProvider? provider);

    int SetOffset(SongInfo songInfo, LyricsProvider? provider, int offsetMs);

    void ResetOffset(SongInfo songInfo, LyricsProvider? provider);
}
