using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Entities;

namespace BetterLyrics.Core.Interfaces.Services;

public interface ILyricsOffsetService : IDeferredPersistenceService
{
    int GetOffset(SongInfo songInfo, LyricsProvider? provider);

    IReadOnlyList<LyricsOffsetItem> GetOffsets(SongInfo songInfo);

    int SetOffset(SongInfo songInfo, LyricsProvider? provider, int offsetMs);

    void ResetOffset(SongInfo songInfo, LyricsProvider? provider);
}
