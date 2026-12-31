using BetterLyrics.Core.Helpers;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class CacheMaintenanceHelperTests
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
    public void PruneDirectory_DeletesExpiredFilesAndKeepsFreshOnes()
    {
        var oldFile = Path.Combine(_directory, "old.png");
        var newFile = Path.Combine(_directory, "new.png");
        File.WriteAllText(oldFile, "old");
        File.WriteAllText(newFile, "new");
        File.SetLastWriteTimeUtc(oldFile, DateTime.UtcNow.AddDays(-40));
        File.SetLastWriteTimeUtc(newFile, DateTime.UtcNow);

        var removed = CacheMaintenanceHelper.PruneDirectory(_directory, DateTime.UtcNow - TimeSpan.FromDays(30));

        Assert.AreEqual(1, removed);
        Assert.IsFalse(File.Exists(oldFile));
        Assert.IsTrue(File.Exists(newFile));
    }

    [TestMethod]
    public void PruneDirectory_MissingDirectory_ReturnsZero()
    {
        Assert.AreEqual(0, CacheMaintenanceHelper.PruneDirectory(Path.Combine(_directory, "missing"), DateTime.UtcNow));
    }
}
