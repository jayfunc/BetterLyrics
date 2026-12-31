using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Models.Entities;
using LiteDB;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class DatabaseSchemaHelperTests
{
    private string _directory = null!;

    [TestInitialize]
    public void Setup()
    {
        _directory = Path.Combine(Path.GetTempPath(), "BetterLyrics.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
    }

    [TestCleanup]
    public void Cleanup()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [TestMethod]
    public void EnsureVersion_NewDatabase_WritesCurrentVersion()
    {
        using var db = new LiteDatabase(Path.Combine(_directory, "new.litedb"));

        DatabaseSchemaHelper.EnsureVersion(db);

        Assert.AreEqual(DatabaseSchemaHelper.CurrentVersion, ReadVersion(db));
    }

    [TestMethod]
    public void EnsureVersion_OlderVersion_UpgradesToCurrent()
    {
        using var db = new LiteDatabase(Path.Combine(_directory, "old.litedb"));
        MetaCollection(db).Upsert(new DatabaseMetaItem
        {
            Id = DatabaseSchemaHelper.SchemaRecordId,
            Version = DatabaseSchemaHelper.CurrentVersion - 1
        });

        DatabaseSchemaHelper.EnsureVersion(db);

        Assert.AreEqual(DatabaseSchemaHelper.CurrentVersion, ReadVersion(db));
    }

    [TestMethod]
    public void EnsureVersion_NewerVersion_IsNotDowngraded()
    {
        using var db = new LiteDatabase(Path.Combine(_directory, "future.litedb"));
        MetaCollection(db).Upsert(new DatabaseMetaItem
        {
            Id = DatabaseSchemaHelper.SchemaRecordId,
            Version = DatabaseSchemaHelper.CurrentVersion + 1
        });

        DatabaseSchemaHelper.EnsureVersion(db);

        Assert.AreEqual(DatabaseSchemaHelper.CurrentVersion + 1, ReadVersion(db));
    }

    private static ILiteCollection<DatabaseMetaItem> MetaCollection(LiteDatabase db) =>
        db.GetCollection<DatabaseMetaItem>(DatabaseSchemaHelper.MetaCollectionName);

    private static int ReadVersion(LiteDatabase db)
    {
        var record = MetaCollection(db).FindById(DatabaseSchemaHelper.SchemaRecordId);
        Assert.IsNotNull(record);
        return record.Version;
    }
}
