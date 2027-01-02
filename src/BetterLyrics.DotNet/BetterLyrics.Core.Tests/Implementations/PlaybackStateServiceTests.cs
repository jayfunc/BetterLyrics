using System.ComponentModel;
using BetterLyrics.Core.Implementations.Services;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Models.Entities;
using BetterLyrics.Core.Models.Settings;
using Microsoft.Extensions.Logging.Abstractions;

namespace BetterLyrics.Core.Tests.Implementations;

[TestClass]
public sealed class PlaybackStateServiceTests
{
    private string _directory = null!;
    private TestDatabaseService _database = null!;
    private FakeSettingsService _settings = null!;

    [TestInitialize]
    public void Setup()
    {
        _directory = Path.Combine(Path.GetTempPath(), "BetterLyrics.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _database = new TestDatabaseService(Path.Combine(_directory, "playback.db"));
        _settings = new FakeSettingsService();
    }

    [TestCleanup]
    public void Cleanup()
    {
        _database.Dispose();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [TestMethod]
    public void Constructor_CreatesDefaultStateWhenDatabaseIsEmpty()
    {
        using var service = CreateService();

        Assert.AreEqual(1, service.CurrentState.Id);
        Assert.AreEqual(-1, service.CurrentState.PlayQueueIndex);
        Assert.AreEqual(TimeSpan.Zero, service.CurrentState.PlaybackPosition);
        Assert.AreEqual(0, service.CurrentState.PlayQueuePaths.Count);
    }

    [TestMethod]
    public void TryWriteImmediately_PersistsStateForTheNextInstance()
    {
        using (var first = CreateService())
        {
            first.CurrentState.PlayQueueIndex = 2;
            first.CurrentState.PlaybackPosition = TimeSpan.FromSeconds(42);
            first.CurrentState.PlayQueuePaths.Add("file:///a.mp3");
            first.CurrentState.PlayQueuePaths.Add("file:///b.mp3");
            first.TryWriteImmediately();
        }

        using var second = CreateService();

        Assert.AreEqual(2, second.CurrentState.PlayQueueIndex);
        Assert.AreEqual(TimeSpan.FromSeconds(42), second.CurrentState.PlaybackPosition);
        CollectionAssert.AreEqual(
            new[] { "file:///a.mp3", "file:///b.mp3" },
            second.CurrentState.PlayQueuePaths.ToArray());
    }

    [TestMethod]
    public void Constructor_MigratesLegacyQueueFromSettings()
    {
#pragma warning disable CS0612, CS0618
        _settings.AppSettings.MusicGallerySettings.PlayQueuePaths = ["file:///legacy.mp3"];
        _settings.AppSettings.MusicGallerySettings.PlayQueueIndex = 1;
        _settings.AppSettings.MusicGallerySettings.PlaybackPosition = TimeSpan.FromSeconds(7);
#pragma warning restore CS0612, CS0618

        using var service = CreateService();

        Assert.AreEqual(1, service.CurrentState.PlayQueueIndex);
        Assert.AreEqual(TimeSpan.FromSeconds(7), service.CurrentState.PlaybackPosition);
        CollectionAssert.AreEqual(new[] { "file:///legacy.mp3" },
            service.CurrentState.PlayQueuePaths.ToArray());

#pragma warning disable CS0612, CS0618
        Assert.AreEqual(0, _settings.AppSettings.MusicGallerySettings.PlayQueuePaths.Count);
        Assert.AreEqual(-1, _settings.AppSettings.MusicGallerySettings.PlayQueueIndex);
        Assert.AreEqual(TimeSpan.Zero, _settings.AppSettings.MusicGallerySettings.PlaybackPosition);
#pragma warning restore CS0612, CS0618
        Assert.IsTrue(_settings.ImmediateWrites > 0);

        var stored = _database.PlaybackStateDb.GetCollection<PlaybackState>("playbackState").FindById(1);
        Assert.IsNotNull(stored);
    }

    [TestMethod]
    public void ExistingDatabaseState_TakesPrecedenceOverLegacySettings()
    {
        using (var first = CreateService())
        {
            first.CurrentState.PlayQueueIndex = 5;
            first.TryWriteImmediately();
        }

#pragma warning disable CS0612, CS0618
        _settings.AppSettings.MusicGallerySettings.PlayQueuePaths = ["file:///legacy.mp3"];
        _settings.AppSettings.MusicGallerySettings.PlayQueueIndex = 1;
#pragma warning restore CS0612, CS0618

        using var second = CreateService();

        Assert.AreEqual(5, second.CurrentState.PlayQueueIndex);
        Assert.AreEqual(0, second.CurrentState.PlayQueuePaths.Count);
    }

    private PlaybackStateService CreateService()
    {
        return new PlaybackStateService(_database, _settings, NullLogger<PlaybackStateService>.Instance);
    }

    private sealed class FakeSettingsService : ISettingsService
    {
        public AppSettings AppSettings { get; set; } = new();

        public bool IsSavingSettings => false;

        public bool ShowSavedSettingsIndicator => false;

        public event PropertyChangedEventHandler? PropertyChanged;

        public int ImmediateWrites { get; private set; }

        public Task WaitForPendingWritesAsync() => Task.CompletedTask;

        public bool ImportSettings(string importPath) => false;

        public void ExportSettings(string exportPath)
        {
        }

        public void Flush() => ImmediateWrites++;
    }
}