using BetterLyrics.Core.Helpers;
using System.IO.Compression;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class PluginMetadataHelperTests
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
    public void IdentifyPluginIdFromPackage_ArchiveWithoutPluginAssembly_ReturnsNull()
    {
        var packagePath = Path.Combine(_directory, "invalid.blp");
        using (var archive = ZipFile.Open(packagePath, ZipArchiveMode.Create))
        {
            using var writer = new StreamWriter(archive.CreateEntry("readme.txt").Open());
            writer.Write("not a plugin");
        }

        Assert.IsNull(PluginMetadataHelper.IdentifyPluginIdFromPackage(packagePath));
    }
}
