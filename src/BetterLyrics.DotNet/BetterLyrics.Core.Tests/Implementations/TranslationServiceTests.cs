using System.ComponentModel;
using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Implementations.Services;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Models.Settings;
using BetterLyrics.Sdk.Interfaces.Plugins;
using BetterLyrics.Sdk.Models.SettingsSchema;
using Microsoft.Extensions.Logging.Abstractions;
using NLanguageTag;

namespace BetterLyrics.Core.Tests.Implementations;

[TestClass]
public sealed class TranslationServiceTests
{
    private const string FirstPluginId = "BetterLyrics.Plugins.Translation.First";
    private const string SecondPluginId = "BetterLyrics.Plugins.Translation.Second";
    private const string ThirdPluginId = "BetterLyrics.Plugins.Translation.Third";

    private FakeSettingsService _settings = null!;
    private FakePluginService _pluginService = null!;
    private TranslationService _service = null!;

    [TestInitialize]
    public void Setup()
    {
        _settings = new FakeSettingsService();
        _settings.AppSettings.TranslationSettings.IsLibreTranslateEnabled = false;
        _pluginService = new FakePluginService();
        _service = new TranslationService(_settings, _pluginService, new FakeHttpClientFactory(),
            NullLogger<TranslationService>.Instance);
    }

    [TestMethod]
    public async Task TranslateWithProviderAsync_UsesEnabledTranslatorPlugin()
    {
        var plugin = AddTranslator(FirstPluginId, (_, _, _) => Task.FromResult<string?>("你好世界"));
        LanguageTag.TryParse("zh", out var target);

        var (text, provider) = await _service.TranslateWithProviderAsync("Hello world", target, CancellationToken.None);

        Assert.AreEqual("你好世界", text);
        Assert.AreEqual((LyricsProvider)_pluginService.GetPluginHashedId(FirstPluginId), provider);
        Assert.AreEqual(1, plugin.TranslateCalls);
    }

    [TestMethod]
    public async Task TranslateWithProviderAsync_FallsBackToNextPluginOnFailureOrEmptyResult()
    {
        AddTranslator(FirstPluginId, (_, _, _) => throw new InvalidOperationException("boom"));
        AddTranslator(SecondPluginId, (text, _, _) => Task.FromResult<string?>(text));
        AddTranslator(ThirdPluginId, (_, _, _) => Task.FromResult<string?>("结果"));
        LanguageTag.TryParse("zh", out var target);

        var (text, provider) = await _service.TranslateWithProviderAsync("Hello world", target, CancellationToken.None);

        Assert.AreEqual("结果", text);
        Assert.AreEqual((LyricsProvider)_pluginService.GetPluginHashedId(ThirdPluginId), provider);
    }

    [TestMethod]
    public async Task TranslateWithProviderAsync_SkipsDisabledOrUninitializedPlugins()
    {
        var disabled = AddTranslator(FirstPluginId, (_, _, _) => Task.FromResult<string?>("x"), enabled: false);
        var uninitialized = AddTranslator(SecondPluginId, (_, _, _) => Task.FromResult<string?>("x"), initialized: false);
        LanguageTag.TryParse("zh", out var target);

        var (text, provider) = await _service.TranslateWithProviderAsync("Hello world", target, CancellationToken.None);

        Assert.AreEqual(string.Empty, text);
        Assert.AreEqual(LyricsProvider.BetterLyrics, provider);
        Assert.AreEqual(0, disabled.TranslateCalls);
        Assert.AreEqual(0, uninitialized.TranslateCalls);
    }

    [TestMethod]
    public async Task TranslateWithProviderAsync_SameLanguage_ReturnsOriginalWithoutCallingPlugin()
    {
        var plugin = AddTranslator(FirstPluginId, (_, _, _) => Task.FromResult<string?>("x"));
        var target = LanguageHelper.DetectLanguageTag("Hello world");
        Assert.IsNotNull(target);

        var (text, provider) = await _service.TranslateWithProviderAsync("Hello world", target, CancellationToken.None);

        Assert.AreEqual("Hello world", text);
        Assert.AreEqual(LyricsProvider.BetterLyrics, provider);
        Assert.AreEqual(0, plugin.TranslateCalls);
    }

    [TestMethod]
    public async Task TranslateWithProviderAsync_Cancellation_IsPropagated()
    {
        AddTranslator(FirstPluginId, (_, _, _) => throw new OperationCanceledException());
        LanguageTag.TryParse("zh", out var target);

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() =>
            _service.TranslateWithProviderAsync("Hello world", target, CancellationToken.None));
    }

    [TestMethod]
    public void IsAvailable_ReflectsEnabledInitializedPluginsAndLibreTranslate()
    {
        Assert.IsFalse(_service.IsAvailable);

        AddTranslator(FirstPluginId, (_, _, _) => Task.FromResult<string?>(null), enabled: false);
        Assert.IsFalse(_service.IsAvailable);

        AddTranslator(SecondPluginId, (_, _, _) => Task.FromResult<string?>(null));
        Assert.IsTrue(_service.IsAvailable);
    }

    private FakePlugin AddTranslator(string id,
        Func<string, LanguageTag?, CancellationToken, Task<string?>> translate,
        bool enabled = true, bool initialized = true)
    {
        var plugin = new FakePlugin { Id = id, Translate = translate };
        _settings.AppSettings.PluginsInfo.Add(new PluginInfo(plugin)
        {
            Id = id,
            IsEnabled = enabled,
            IsInitialized = initialized
        });
        return plugin;
    }

    private sealed class FakePlugin : IPlugin, ILyricsTranslator
    {
        public string Id { get; init; } = string.Empty;
        public string Title => "Test";
        public string Description => "";
        public string Author => "";
        public string Version => "1.0.0";
        public DateTime LastUpdated => default;
        public string RepositoryUrl => "";

        public Func<string, LanguageTag?, CancellationToken, Task<string?>>? Translate { get; init; }

        public int TranslateCalls { get; private set; }

        public Task InitializeAsync(IPluginContext context) => Task.CompletedTask;
        public Dictionary<string, SettingDef> GetSettingDefDict() => [];
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        public Task<string?> GetTranslationAsync(string text, LanguageTag? targetLangTag, CancellationToken token)
        {
            TranslateCalls++;
            return Translate != null ? Translate(text, targetLangTag, token) : Task.FromResult<string?>(null);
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
            [SecondPluginId] = 1002,
            [ThirdPluginId] = 1003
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

    private sealed class FakeHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new();
    }
}
