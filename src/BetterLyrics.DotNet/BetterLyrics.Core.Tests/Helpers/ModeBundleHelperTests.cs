using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Settings;
using BetterLyrics.Core.Serialization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class ModeBundleHelperTests
{
    [TestMethod]
    public void RoundTrip_WithCustomLayout()
    {
        var mode = CreateMode("Custom Mode");
        var layout = new LayoutProfile { Name = "Custom Layout" };

        using var stream = new MemoryStream();
        ModeBundleHelper.Write(stream, mode, layout);
        stream.Position = 0;

        var result = ModeBundleHelper.Read(stream);

        Assert.AreEqual(ModeBundleReadStatus.Success, result.Status);
        Assert.IsNotNull(result.Mode);
        Assert.AreEqual("Custom Mode", result.Mode.Name);
        Assert.IsNotNull(result.Layout);
        Assert.AreEqual("Custom Layout", result.Layout.Name);
        Assert.AreEqual(NowPlayingLayoutMode.Custom, result.Layout.Mode);
    }

    [TestMethod]
    public void RoundTrip_WithSystemLayout_PreservesMode()
    {
        var mode = CreateMode("System Mode");
        var layout = new LayoutProfile(NowPlayingLayoutMode.TopAlbumArtBottomLyricsCompact);

        using var stream = new MemoryStream();
        ModeBundleHelper.Write(stream, mode, layout);
        stream.Position = 0;

        var result = ModeBundleHelper.Read(stream);

        Assert.AreEqual(ModeBundleReadStatus.Success, result.Status);
        Assert.IsNotNull(result.Layout);
        Assert.AreEqual(NowPlayingLayoutMode.TopAlbumArtBottomLyricsCompact, result.Layout.Mode);
    }

    [TestMethod]
    public void RoundTrip_WithoutLayout()
    {
        using var stream = new MemoryStream();
        ModeBundleHelper.Write(stream, CreateMode("Mode Only"), null);
        stream.Position = 0;

        var result = ModeBundleHelper.Read(stream);

        Assert.AreEqual(ModeBundleReadStatus.Success, result.Status);
        Assert.IsNotNull(result.Mode);
        Assert.IsNull(result.Layout);
    }

    [TestMethod]
    public void Read_WithoutManifest_InfersFromContent()
    {
        var mode = CreateMode("No Manifest");
        var layout = new LayoutProfile { Name = "Bundled Layout" };
        using var stream = CreateArchive(
            ("mode.json", SerializeMode(mode)),
            ("layout.json", SerializeLayout(layout)));
        stream.Position = 0;

        var result = ModeBundleHelper.Read(stream);

        Assert.AreEqual(ModeBundleReadStatus.Success, result.Status);
        Assert.AreEqual("No Manifest", result.Mode?.Name);
        Assert.AreEqual("Bundled Layout", result.Layout?.Name);
    }

    [TestMethod]
    public void Read_UnsupportedManifestVersion_ReturnsUnsupportedVersion()
    {
        using var stream = CreateArchive(
            ("manifest.json", """{ "format": "betterlyrics.mode", "version": 2 }"""),
            ("mode.json", SerializeMode(CreateMode("Future Mode"))));
        stream.Position = 0;

        var result = ModeBundleHelper.Read(stream);

        Assert.AreEqual(ModeBundleReadStatus.UnsupportedVersion, result.Status);
        Assert.IsNull(result.Mode);
    }

    [TestMethod]
    public void Read_WrongManifestFormat_ReturnsInvalidPackage()
    {
        using var stream = CreateArchive(
            ("manifest.json", """{ "format": "someone.else", "version": 1 }"""),
            ("mode.json", SerializeMode(CreateMode("Wrong Format"))));
        stream.Position = 0;

        var result = ModeBundleHelper.Read(stream);

        Assert.AreEqual(ModeBundleReadStatus.InvalidPackage, result.Status);
    }

    [TestMethod]
    public void Read_MultipleModes_ReturnsInvalidPackage()
    {
        using var stream = CreateArchive(
            ("a.json", SerializeMode(CreateMode("First"))),
            ("b.json", SerializeMode(CreateMode("Second"))));
        stream.Position = 0;

        var result = ModeBundleHelper.Read(stream);

        Assert.AreEqual(ModeBundleReadStatus.InvalidPackage, result.Status);
    }

    [TestMethod]
    public void Read_NoMode_ReturnsInvalidPackage()
    {
        var layout = new LayoutProfile { Name = "Layout Only" };
        using var stream = CreateArchive(("layout.json", SerializeLayout(layout)));
        stream.Position = 0;

        var result = ModeBundleHelper.Read(stream);

        Assert.AreEqual(ModeBundleReadStatus.InvalidPackage, result.Status);
    }

    [TestMethod]
    public void Read_NonZipStream_ReturnsInvalidPackage()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("not a zip"));

        var result = ModeBundleHelper.Read(stream);

        Assert.AreEqual(ModeBundleReadStatus.InvalidPackage, result.Status);
    }

    private static LyricsWindowStatus CreateMode(string name) => new() { Name = name };

    private static string SerializeMode(LyricsWindowStatus mode) =>
        JsonSerializer.Serialize(mode, SourceGenerationContext.Default.LyricsWindowStatus);

    private static string SerializeLayout(LayoutProfile layout) =>
        JsonSerializer.Serialize(layout, SourceGenerationContext.Default.LayoutProfile);

    private static MemoryStream CreateArchive(params (string Name, string Content)[] entries)
    {
        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                var entry = archive.CreateEntry(name);
                using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
                writer.Write(content);
            }
        }

        return stream;
    }
}
