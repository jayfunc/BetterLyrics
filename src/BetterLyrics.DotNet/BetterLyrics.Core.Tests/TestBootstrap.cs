using System.ComponentModel;
using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Helpers.Lyrics.ContentParser;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Models.Domain;
using BetterLyrics.Core.Models.Entities;
using BetterLyrics.Core.Models.Lyrics;
using BetterLyrics.Core.Models.Settings;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NLanguageTag;

namespace BetterLyrics.Core.Tests;

[TestClass]
public sealed class TestBootstrap
{
    internal static TestSettingsService Settings { get; private set; } = null!;

    internal static TestTransliterationService Transliteration { get; private set; } = null!;

    internal static TestTranslationService Translation { get; private set; } = null!;

    internal static TestToastProvider Toast { get; private set; } = null!;

    [AssemblyInitialize]
    public static void Initialize(TestContext _)
    {
        Settings = new TestSettingsService();
        Transliteration = new TestTransliterationService();
        Translation = new TestTranslationService();
        Toast = new TestToastProvider();

        var services = new Dictionary<Type, object>
        {
            [typeof(ILocalizationService)] = new TestLocalizationService(),
            [typeof(IStringConverterProvider)] = new TestStringConverterProvider(),
            [typeof(ISettingsService)] = Settings,
            [typeof(ITransliterationService)] = Transliteration,
            [typeof(ITranslationService)] = Translation,
            [typeof(ILyricsPostProcessService)] = new TestLyricsPostProcessService(),
            [typeof(IGlobalToastProvider)] = Toast,
            [typeof(IAppUIThreadProvider)] = new TestAppUIThreadProvider(),
            [typeof(IMonitorProvider)] = new TestMonitorProvider(),
            [typeof(IPlatformProvider)] = new TestPlatformProvider(),
            [typeof(Microsoft.Extensions.Logging.ILogger<LyricsContentParser>)] =
                NullLogger<LyricsContentParser>.Instance
        };

        Ioc.Default.ConfigureServices(new TestServiceProvider(services));

        // AppSettings creates TranslationSettings, which needs the localization
        // services above, so it is constructed only after Ioc is configured.
        Settings.AppSettings = new AppSettings();
    }

    private sealed class TestServiceProvider(Dictionary<Type, object> services) : IServiceProvider
    {
        public object? GetService(Type serviceType) => services.GetValueOrDefault(serviceType);
    }

    private sealed class TestLocalizationService : ILocalizationService
    {
        public string GetLocalizedString(string id) => id;
    }

    private sealed class TestStringConverterProvider : IStringConverterProvider
    {
        public string RomajiToKanji(string romaji) => romaji;
    }

    internal sealed class TestSettingsService : ISettingsService
    {
        public AppSettings AppSettings { get; set; } = null!;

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

    internal sealed class TestTransliterationService : ITransliterationService
    {
        public Func<string, string> Converter { get; set; } = text => "";

        public Task<(string, LyricsProvider)> TransliterateTextAsync(string text, LanguageTag? targetLangTag,
            CancellationToken token)
        {
            return Task.FromResult((Converter(text), LyricsProvider.BetterLyrics));
        }
    }

    internal sealed class TestTranslationService : ITranslationService
    {
        public Func<string, string> Converter { get; set; } = text => $"translated:{text}";

        public bool IsAvailable => true;

        public Task<string> TranslateTextAsync(string text, LanguageTag? targetLangTag, CancellationToken token)
        {
            return Task.FromResult(Converter(text));
        }

        public Task<string> TranslateTextAsync(string text, string? targetLangCode, CancellationToken token)
        {
            return Task.FromResult(Converter(text));
        }

        public Task<(string Text, LyricsProvider Provider)> TranslateWithProviderAsync(string text,
            LanguageTag? targetLangTag, CancellationToken token)
        {
            return Task.FromResult((Converter(text), LyricsProvider.LibreTranslate));
        }
    }

    internal sealed class TestLyricsPostProcessService : ILyricsPostProcessService
    {
        public Task<bool> PostProcessAsync(LyricsData lyricsData, LyricsCacheItem? lyricsSearchResult,
            CancellationToken token)
        {
            return Task.FromResult(false);
        }
    }

    internal sealed class TestToastProvider : IGlobalToastProvider
    {
        public List<(string Title, string? Message)> Messages { get; } = [];

        public void Initialize()
        {
        }

        public void Show(string localizedTitleKey, string? message = null,
            MessageSeverity severity = MessageSeverity.Informational, TimeSpan? duration = null)
        {
            Messages.Add((localizedTitleKey, message));
        }
    }

    private sealed class TestAppUIThreadProvider : IAppUIThreadProvider
    {
        public void Initialize(object? obj)
        {
        }

        public void Execute(Action action) => action();

        public Task RunAsync(Action action)
        {
            action();
            return Task.CompletedTask;
        }
    }

    private sealed class TestPlatformProvider : IPlatformProvider
    {
        public string AppVersion => "test";
    }

    private sealed class TestMonitorProvider : IMonitorProvider
    {
        private const string PrimaryName = "DISPLAY1";
        private static readonly AppRect PrimaryRect = new(0, 0, 1920, 1080);
        private static readonly MonitorInfo PrimaryMonitor =
            new(PrimaryName, "test-device-path", "Test Monitor", "test-edid", true);

        public bool IsDisplayOn => true;

        public event EventHandler<bool>? DisplayStatusChanged
        {
            add { }
            remove { }
        }

        public event EventHandler? MonitorsChanged
        {
            add { }
            remove { }
        }

        public IEnumerable<string> GetAllMonitorDeviceNames() => [PrimaryName];

        public IReadOnlyList<MonitorInfo> GetMonitors() => [PrimaryMonitor];

        public IReadOnlyList<MonitorInfo> GetAllConnectedMonitors() => [PrimaryMonitor];

        public IReadOnlyList<MonitorInfo> RefreshMonitors() => GetMonitors();

        public IReadOnlyList<MonitorInfo> RefreshAllConnectedMonitors() => GetAllConnectedMonitors();

        public MonitorInfo? ResolveMonitor(string? devicePath, string? edidId, string? legacyDeviceName,
            AppRect? savedBounds = null) => PrimaryMonitor;

        public MonitorAvailability GetMonitorAvailability(string? devicePath, string? edidId,
            string? legacyDeviceName, AppRect? savedBounds = null) => MonitorAvailability.Active;

        public bool IsMonitorConnected(string? devicePath, string? edidId, string? legacyDeviceName,
            AppRect? savedBounds = null) => true;

        public AppRect GetMonitorRectFromDeviceName(string deviceName) => PrimaryRect;

        public (string, AppRect) GetPrimaryMonitorInfo() => (PrimaryName, PrimaryRect);

        public string GetPrimaryMonitorDeviceName() => PrimaryName;

        public (string, AppRect) GetMonitorInfoFromWindow(object? window) => GetPrimaryMonitorInfo();

        public void SetKeepScreenOn(bool keepOn)
        {
        }
    }
}