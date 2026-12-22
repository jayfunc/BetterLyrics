using BetterLyrics.Core.Interfaces.Services;
using LiteDB;

namespace BetterLyrics.Core.Tests.Implementations;

internal sealed partial class TestDatabaseService : IDatabaseService, IDisposable
{
    private readonly LiteDatabase _database;

    public TestDatabaseService(string path)
    {
        _database = new LiteDatabase(path);
    }

    public LiteDatabase PlayHistoryDb => _database;
    public LiteDatabase FilesIndexDb => _database;
    public LiteDatabase LyricsCacheDb => _database;
    public LiteDatabase SongSearchMapDb => _database;
    public LiteDatabase PlaybackStateDb => _database;
    public LiteDatabase LyricsOffsetDb => _database;

    public void Dispose() => _database.Dispose();
}