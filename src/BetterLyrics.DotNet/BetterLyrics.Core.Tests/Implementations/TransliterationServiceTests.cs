using System.ComponentModel;
using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Implementations.Services;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Models.Settings;
using BetterLyrics.Sdk.Interfaces.Plugins;
using BetterLyrics.Sdk.Models.SettingsSchema;
using Microsoft.Extensions.Logging.Abstractions;
using NLanguageTag;

namespace BetterLyrics.Core.Tests.Implementations;

[TestClass]
public sealed class TransliterationServiceTests
{
    private const string FirstPluginId = "BetterLyrics.Plugins.Transliteration.First";
    private const string SecondPluginId = "BetterLyrics.Plugins.Transliteration.Second";

    private FakeSettingsService _settings = null!;
    private FakePluginService _pluginService = null!;
    private TransliterationService _service = null!;

    [TestInitialize]
    public void Setup()
    {
        _settings = new FakeSettingsService();
        _pluginService = new FakePluginService();
        _service = new TransliterationService(_settings, _pluginService, NullLogger<TransliterationService>.Instance);
    }

    [TestMethod]
    public async Task TransliterateTextAsync_UsesFirstPluginReturningResult()
    {
        AddTransliterator(FirstPluginId, (_, _, _) => Task.FromResult<string?>(null));
        AddTransliterator(SecondPluginId, (_, _, _) => Task.FromResult<string?>("Kon'nichiwa"));
        LanguageTag.TryParse("ja-Latn", out var target);

        var (text, provider) = await _service.TransliterateTextAsync("こんにちは", target, CancellationToken.None);

        Assert.AreEqual("Kon'nichiwa", text);
        Assert.AreEqual((LyricsProvider)_pluginService.GetPluginHashedId(SecondPluginId), provider);
    }

    [TestMethod]
    public async Task TransliterateTextAsync_NoPluginResult_ReturnsEmptyWithFallbackProvider()
    {
        AddTransliterator(FirstPluginId, (_, _, _) => Task.FromResult<string?>(""));

        var (text, provider) = await _service.TransliterateTextAsync("こんにちは", null, CancellationToken.None);

        Assert.AreEqual(string.Empty, text);
        Assert.AreEqual((LyricsProvider)_pluginService.GetPluginHashedId(""), provider);
    }

    [TestMethod]
    public async Task TransliterateTextAsync_SkipsDisabledPlugins()
    {
        var disabled = AddTransliterator(FirstPluginId, (_, _, _) => Task.FromResult<string?>("x"), enabled: false);

        var (text, _) = await _service.TransliterateTextAsync("こんにちは", null, CancellationToken.None);

        Assert.AreEqual(string.Empty, text);
        Assert.AreEqual(0, disabled.Calls);
    }

    private FakePlugin AddTransliterator(string id,
        Func<string, LanguageTag?, CancellationToken, Task<string?>> transliterate,
        bool enabled = true)
    {
        var plugin = new FakePlugin { Id = id, Transliterate = transliterate };
        _settings.AppSettings.PluginsInfo.Add(new PluginInfo(plugin)
        {
            Id = id,
            IsEnabled = enabled,
            IsInitialized = true
        });
        return plugin;
    }

    private sealed class FakePlugin : IPlugin, ILyricsTransliterator
    {
        public string Id { get; init; } = string.Empty;
        public string Title => "Test";
        public string Description => "";
        public string Author => "";
        public string Version => "1.0.0";
        public DateTime LastUpdated => default;
        public string RepositoryUrl => "";

        public Func<string, LanguageTag?, CancellationToken, Task<string?>>? Transliterate { get; init; }

        public int Calls { get; private set; }

        public Task InitializeAsync(IPluginContext context) => Task.CompletedTask;
        public Dictionary<string, SettingDef> GetSettingDefDict() => [];
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        public Task<string?> GetTransliterationAsync(string text, LanguageTag? targetLangTag, CancellationToken token)
        {
            Calls++;
            return Transliterate != null ? Transliterate(text, targetLangTag, token) : Task.FromResult<string?>(null);
        }
    }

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

    private sealed class FakePluginService : IPluginService
    {
        private readonly Dictionary<string, int> _ids = new()
        {
            [FirstPluginId] = 1001,
            [SecondPluginId] = 1002
        };

        public T? GetPlugin<T>() where T : class => null;
        public Task LoadPluginsAsync() => Task.CompletedTask;
        public void InstallPlugin(string zipPath)
        {
        }
        public void UninstallPlugin(string pluginId)
        {
        }
        public Task TogglePluginAsync(string pluginId) => Task.CompletedTask;
        public void SetSettingItem(string pluginId, string key, object value)
        {
        }
        public object GetSettingItem(string pluginId, string key, object defaultValue) => defaultValue;

        public int GetPluginHashedId(string pluginId) => _ids.TryGetValue(pluginId, out var id) ? id : 1999;

        public string GetPluginId(int hashedId) =>
            _ids.FirstOrDefault(x => x.Value == hashedId).Key ?? string.Empty;
    }
}
