using System.ComponentModel;
using BetterLyrics.Core.Implementations.Services;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Models.Lyrics;
using BetterLyrics.Core.Models.Settings;
using BetterLyrics.Sdk.Interfaces.Plugins;
using BetterLyrics.Sdk.Models.Lyrics;
using BetterLyrics.Sdk.Models.SettingsSchema;
using Microsoft.Extensions.Logging.Abstractions;

namespace BetterLyrics.Core.Tests.Sdk;

[TestClass]
public sealed class LyricsPostProcessServiceTests
{
    private sealed class FakeSettingsService : ISettingsService
    {
        public AppSettings AppSettings { get; set; } = new();

        public bool IsSavingSettings => false;

        public bool ShowSavedSettingsIndicator => false;

        public event PropertyChangedEventHandler? PropertyChanged;

        public Task WaitForPendingWritesAsync() => Task.CompletedTask;

        public bool ImportSettings(string importPath) => false;

        public void ExportSettings(string exportPath)
        {
        }

        public void Flush()
        {
        }
    }

    private sealed class TestPostProcessor : IPlugin, ILyricsPostProcessor
    {
        public Func<LyricsPostProcessRequest, LyricsPostProcessResult?> Handler { get; set; } = _ => null;

        public string Title { get; set; } = "Post Processor";
        public string Description => "Test";
        public string Author => "Test";
        public string Id => "BetterLyrics.Plugins.Test.PostProcessor";
        public string Version => "1.0.0";
        public DateTime LastUpdated => DateTime.MinValue;
        public string RepositoryUrl => string.Empty;

        public Task InitializeAsync(IPluginContext context) => Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        public Dictionary<string, SettingDef> GetSettingDefDict() => [];

        public Task<LyricsPostProcessResult?> PostProcessAsync(LyricsPostProcessRequest request,
            CancellationToken token)
        {
            return Task.FromResult(Handler(request));
        }
    }

    private static (LyricsPostProcessService Service, TestPostProcessor Processor) CreateService()
    {
        var processor = new TestPostProcessor();
        var settings = new FakeSettingsService();
        settings.AppSettings.PluginsInfo.Add(new PluginInfo(processor) { IsInitialized = true });

        return (new LyricsPostProcessService(settings, NullLogger<LyricsPostProcessService>.Instance), processor);
    }

    [TestMethod]
    public async Task AppliesChangedTextAndKeepsUnchangedLines()
    {
        var (service, processor) = CreateService();

        var intro = new LyricsLine
        {
            StartMs = 0,
            EndMs = 1000,
            PrimaryText = "intro",
            SecondaryText = "前奏",
            TertiaryText = "intoro"
        };
        var hello = new LyricsLine
        {
            StartMs = 1000,
            EndMs = 2000,
            PrimaryText = "hello",
            SecondaryText = "你好"
        };
        intro.PrimarySyllables.Add(new BaseLyrics
        {
            StartMs = 0,
            EndMs = 1000,
            Text = "intro",
            StartIndex = 0
        });

        var lyrics = new LyricsData([intro, hello]);

        processor.Handler = request => new LyricsPostProcessResult
        {
            Lines = request.Lines
                .Select(line => line.Text == "hello"
                    ? line with { Text = "HELLO" }
                    : line with { TranslationText = "序章" })
                .ToList()
        };

        var changed = await service.PostProcessAsync(lyrics, null, CancellationToken.None);

        Assert.IsTrue(changed);
        Assert.AreEqual(2, lyrics.LyricsLines.Count);

        // Unchanged primary text keeps the original line and its syllables.
        Assert.AreSame(intro, lyrics.LyricsLines[0]);
        Assert.AreEqual("序章", intro.SecondaryText);
        Assert.AreEqual("intoro", intro.TertiaryText);
        Assert.AreEqual(1, intro.PrimarySyllables.Count);

        // Changed text without returned syllables rebuilds the line and drops word-by-word timing.
        Assert.AreNotSame(hello, lyrics.LyricsLines[1]);
        Assert.AreEqual("HELLO", lyrics.LyricsLines[1].PrimaryText);
        Assert.AreEqual("你好", lyrics.LyricsLines[1].SecondaryText);
        Assert.AreEqual(0, lyrics.LyricsLines[1].PrimarySyllables.Count);
        Assert.IsFalse(lyrics.LyricsLines[1].IsPrimaryHasRealSyllableInfo);
    }

    [TestMethod]
    public async Task ReturnedSyllablesKeepWordByWordTiming()
    {
        var (service, processor) = CreateService();

        var line = new LyricsLine
        {
            StartMs = 1_000,
            EndMs = 2_000,
            PrimaryText = "发を",
            IsPrimaryHasRealSyllableInfo = true
        };
        line.PrimarySyllables.Add(new BaseLyrics { StartMs = 1_000, EndMs = 1_200, Text = "发", StartIndex = 0 });
        line.PrimarySyllables.Add(new BaseLyrics { StartMs = 1_200, EndMs = 1_800, Text = "を", StartIndex = 1 });

        var lyrics = new LyricsData([line]);
        LyricsPostProcessRequest? seenRequest = null;

        processor.Handler = request =>
        {
            seenRequest = request;
            return new LyricsPostProcessResult
            {
                Lines = request.Lines
                    .Select(dto => dto with
                    {
                        Text = "髪を",
                        PrimarySyllables =
                        [
                            dto.PrimarySyllables![0] with { Text = "髪" },
                            dto.PrimarySyllables[1]
                        ]
                    })
                    .ToList()
            };
        };

        var changed = await service.PostProcessAsync(lyrics, null, CancellationToken.None);

        Assert.IsTrue(changed);
        Assert.IsNotNull(seenRequest);
        Assert.AreEqual("发", seenRequest.Lines[0].PrimarySyllables![0].Text);
        Assert.AreEqual(1_000, seenRequest.Lines[0].PrimarySyllables![0].StartMs);

        var result = lyrics.LyricsLines[0];
        Assert.AreEqual("髪を", result.PrimaryText);
        Assert.IsTrue(result.IsPrimaryHasRealSyllableInfo);
        Assert.AreEqual(2, result.PrimarySyllables.Count);
        Assert.AreEqual("髪", result.PrimarySyllables[0].Text);
        Assert.AreEqual(0, result.PrimarySyllables[0].StartIndex);
        Assert.AreEqual(1_000, result.PrimarySyllables[0].StartMs);
        Assert.AreEqual(1_200, result.PrimarySyllables[0].EndMs);
        Assert.AreEqual("を", result.PrimarySyllables[1].Text);
        Assert.AreEqual(1, result.PrimarySyllables[1].StartIndex);
        Assert.AreEqual(1_800, result.PrimarySyllables[1].EndMs);
    }

    [TestMethod]
    public async Task MismatchedSyllablesFallBackToEvenTiming()
    {
        var (service, processor) = CreateService();

        var line = new LyricsLine { StartMs = 0, EndMs = 1_000, PrimaryText = "发", IsPrimaryHasRealSyllableInfo = true };
        line.PrimarySyllables.Add(new BaseLyrics { StartMs = 0, EndMs = 1_000, Text = "发", StartIndex = 0 });

        var lyrics = new LyricsData([line]);

        processor.Handler = request => new LyricsPostProcessResult
        {
            Lines = request.Lines
                .Select(dto => dto with
                {
                    Text = "髪飾り",
                    PrimarySyllables =
                    [
                        new LyricsPostProcessSyllable { StartMs = 0, EndMs = 500, Text = "髪" },
                        new LyricsPostProcessSyllable { StartMs = 500, EndMs = 1_000, Text = "飾" }
                    ]
                })
                .ToList()
        };

        await service.PostProcessAsync(lyrics, null, CancellationToken.None);

        var result = lyrics.LyricsLines[0];
        Assert.AreEqual("髪飾り", result.PrimaryText);
        Assert.IsFalse(result.IsPrimaryHasRealSyllableInfo);
        Assert.AreEqual(0, result.PrimarySyllables.Count);
    }

    [TestMethod]
    public async Task UnchangedResultLeavesLinesUntouched()
    {
        var (service, processor) = CreateService();
        var lyrics = new LyricsData([new LyricsLine { StartMs = 0, PrimaryText = "hello" }]);
        var originalLines = lyrics.LyricsLines;

        processor.Handler = _ => LyricsPostProcessResult.Unchanged;

        var changed = await service.PostProcessAsync(lyrics, null, CancellationToken.None);

        Assert.IsFalse(changed);
        Assert.AreSame(originalLines, lyrics.LyricsLines);
    }

    [TestMethod]
    public async Task FailingProcessorDoesNotStopLaterProcessors()
    {
        var processor = new TestPostProcessor();
        var failing = new TestPostProcessor
        {
            Handler = _ => throw new InvalidOperationException("boom")
        };

        var settings = new FakeSettingsService();
        settings.AppSettings.PluginsInfo.Add(new PluginInfo(failing) { IsInitialized = true });
        settings.AppSettings.PluginsInfo.Add(new PluginInfo(processor) { IsInitialized = true });

        var service = new LyricsPostProcessService(settings, NullLogger<LyricsPostProcessService>.Instance);
        var lyrics = new LyricsData([new LyricsLine { StartMs = 0, PrimaryText = "hello" }]);

        processor.Handler = request => new LyricsPostProcessResult
        {
            Lines = request.Lines.Select(line => line with { Text = "HELLO" }).ToList()
        };

        var changed = await service.PostProcessAsync(lyrics, null, CancellationToken.None);

        Assert.IsTrue(changed);
        Assert.AreEqual("HELLO", lyrics.LyricsLines[0].PrimaryText);
    }
}
