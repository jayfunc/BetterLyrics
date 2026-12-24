using BetterLyrics.Core.Models.Entities;
using LiteDB;
using Microsoft.Extensions.Logging;

namespace BetterLyrics.Core.Helpers;

/// <summary>
/// LiteDB 库结构版本基线；后续结构变更时在 <see cref="EnsureVersion"/> 中按版本逐级迁移。
/// </summary>
public static class DatabaseSchemaHelper
{
    public const int CurrentVersion = 1;
    public const string MetaCollectionName = "_meta";
    public const string SchemaRecordId = "schema";

    public static void EnsureVersion(LiteDatabase database, ILogger? logger = null)
    {
        var meta = database.GetCollection<DatabaseMetaItem>(MetaCollectionName);
        var record = meta.FindById(SchemaRecordId);

        if (record == null)
        {
            meta.Upsert(new DatabaseMetaItem { Id = SchemaRecordId, Version = CurrentVersion });
            return;
        }

        if (record.Version < CurrentVersion)
        {
            var previous = record.Version;
            record.Version = CurrentVersion;
            meta.Update(record);
            logger?.LogInformation("Database schema upgraded from version {From} to {To}.", previous, CurrentVersion);
        }
        else if (record.Version > CurrentVersion)
        {
            logger?.LogWarning("Database schema version {Found} is newer than supported version {Supported}.",
                record.Version, CurrentVersion);
        }
    }
}
