using BetterLyrics.Core.Helpers.Lyrics.MetadataParser;
using BetterLyrics.Core.Models.Lyrics;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class LyricsMetadataParserTests
{
    [TestMethod]
    public void ParseLrc_ReadsEverySupportedTag()
    {
        const string content = """
            [ti:Title]
            [ar:Artist]
            [al:Album]
            [au:Author]
            [lr:Lyricist]
            [by:Creator]
            [length:03:15]
            [re:Tool]
            [ve:1.2.3]
            [#:first comment]
            [#:second comment]
            [offset:150]
            [00:01.00]First line
            [ti:Ignored after the first timed line]
            """;

        var metadata = LyricsMetadataParser.Parse(content, ".lrc");

        Assert.AreEqual("Title", metadata.Title);
        Assert.AreEqual("Artist", metadata.Artist);
        Assert.AreEqual("Album", metadata.Album);
        Assert.AreEqual("Author", metadata.Author);
        Assert.AreEqual("Lyricist", metadata.Lyricist);
        Assert.AreEqual("Creator", metadata.LrcCreator);
        Assert.AreEqual("03:15", metadata.Length);
        Assert.AreEqual("Tool", metadata.Tool);
        Assert.AreEqual("1.2.3", metadata.Version);
        Assert.AreEqual(150, metadata.Offset);
        CollectionAssert.AreEqual(new[] { "first comment", "second comment" }, metadata.Comments);
        Assert.AreEqual(195, metadata.TotalSeconds, 1e-9);
    }

    [TestMethod]
    public void ParseLrc_IgnoresMalformedTags()
    {
        var metadata = LyricsMetadataParser.Parse("[no colon]\n[offset:not-a-number]", ".lrc");

        Assert.AreEqual(0, metadata.Offset);
        Assert.AreEqual("", metadata.Title);
    }

    [TestMethod]
    public void ParseTtml_ReadsMetadataAndDuration()
    {
        const string content = """
            <tt xmlns="http://www.w3.org/ns/ttml"
                xmlns:ttm="http://www.w3.org/ns/ttml#metadata"
                xmlns:amll="http://www.example.com/ns/amll"
                xml:lang="en">
              <head>
                <metadata>
                  <ttm:title>Song</ttm:title>
                  <ttm:agent type="person" xml:id="v1">
                    <ttm:name type="full">Artist</ttm:name>
                  </ttm:agent>
                  <amll:meta key="album" value="Album" />
                  <amll:meta key="isrc" value="US123" />
                  <amll:meta key="spotifyId" value="spotify-1" />
                </metadata>
              </head>
              <body dur="0:03:15.500">
                <div>
                  <p begin="0:00:01.000" end="0:00:02.000" ttm:agent="v1">Hello</p>
                </div>
              </body>
            </tt>
            """;

        var metadata = LyricsMetadataParser.Parse(content, ".ttml");

        Assert.AreEqual("Song", metadata.Title);
        Assert.AreEqual("Artist", metadata.Artist);
        Assert.AreEqual("Album", metadata.Album);
        Assert.AreEqual("3:15.500", metadata.Length);
        Assert.AreEqual(195.5, metadata.TotalSeconds, 1e-9);
    }

    [TestMethod]
    public void ParseTtml_InvalidXmlReturnsEmptyMetadata()
    {
        var metadata = LyricsMetadataParser.Parse("<tt><unclosed>", ".ttml");

        Assert.AreEqual("", metadata.Title);
        Assert.AreEqual(0, metadata.TotalSeconds);
    }

    [TestMethod]
    public void Parse_DispatchesByExtension()
    {
        var lrc = LyricsMetadataParser.Parse("[ti:Song]", ".lrc");
        Assert.AreEqual("Song", lrc.Title);

        var json = LyricsMetadataParser.Parse("[ti:Song]", ".json");
        Assert.AreEqual("Song", json.Title);
    }
}

[TestClass]
public sealed class LyricsMetadataTests
{
    [TestMethod]
    [DataRow("03:15", 195.0)]
    [DataRow("03:15.5", 195.5)]
    [DataRow("01:02:03", 3723.0)]
    [DataRow("90", 90.0)]
    [DataRow("", 0.0)]
    [DataRow("not-a-time", 0.0)]
    public void TotalSeconds_ParsesSupportedLengthFormats(string length, double expected)
    {
        var metadata = new LyricsMetadata { Length = length };

        Assert.AreEqual(expected, metadata.TotalSeconds, 1e-9);
    }
}