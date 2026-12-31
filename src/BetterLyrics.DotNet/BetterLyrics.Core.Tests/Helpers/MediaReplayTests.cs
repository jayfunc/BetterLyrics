using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Models;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class MediaReplayTests
{
    private const string QqSession = "Tencent.QQMusic";

    private static MediaPropsSnapshot Snapshot(
        string sessionId = QqSession,
        string title = "别害怕",
        string artist = "罗震环",
        string album = "爱情公寓4 电视剧原声带",
        string subtitle = "",
        string thumbnailHash = "F3DC4BB8",
        int thumbnailLength = 30695)
    {
        return new MediaPropsSnapshot
        {
            SessionId = sessionId,
            Title = title,
            Artist = artist,
            Album = album,
            Subtitle = subtitle,
            TrackNumber = 0,
            PlaybackType = "Music",
            Genres = [],
            Thumbnail = thumbnailLength > 0 ? new byte[thumbnailLength] : null,
            ThumbnailHash = thumbnailHash,
        };
    }

    private static AppliedMediaKey DefaultKey(MediaPropsSnapshot snapshot, string? songId = null) =>
        new(snapshot.SessionId, snapshot.Title, snapshot.Artist, snapshot.Album, songId, null);

    private sealed class ReplayHarness
    {
        public MediaPropsSnapshot? AppliedSnapshot { get; private set; }
        public AppliedMediaKey? AppliedKey { get; private set; }

        public int ResetCount { get; private set; }
        public int LyricsCount { get; private set; }
        public int AlbumArtCount { get; private set; }
        public int PresenceCount { get; private set; }
        public int NowPlayingCount { get; private set; }

        public MediaUpdatePlan Handle(
            FakeMediaSessionProvider? provider,
            Func<MediaPropsSnapshot, AppliedMediaKey>? keyFactory = null)
        {
            var current = provider?.Snapshot;
            var makeKey = keyFactory ?? (s => DefaultKey(s));
            var currentKey = current == null
                ? null
                : makeKey(current) with { SessionId = provider!.SessionId };

            var plan = MediaUpdatePlanner.Plan(AppliedSnapshot, AppliedKey, current, currentKey);

            if (plan.Kind != MediaUpdateKind.NoChange)
            {
                if (plan.HasVisibleChanges)
                {
                    if (plan.ResetPlaybackState)
                    {
                        ResetCount++;
                    }

                    if (plan.UpdateLyrics)
                    {
                        LyricsCount++;
                    }

                    if (plan.UpdateAlbumArt)
                    {
                        AlbumArtCount++;
                    }

                    if (plan.UpdatePresence)
                    {
                        PresenceCount++;
                    }

                    if (plan.UpdateNowPlaying)
                    {
                        NowPlayingCount++;
                    }
                }

                AppliedSnapshot = current;
                AppliedKey = currentKey;
            }

            return plan;
        }
    }

    [TestMethod]
    public void Replay_QqHeartbeatEvents_DoNothing()
    {
        var harness = new ReplayHarness();
        var provider = new FakeMediaSessionProvider(QqSession, Snapshot());

        var initial = harness.Handle(provider);
        Assert.AreEqual(MediaUpdateKind.SongChanged, initial.Kind);
        Assert.AreEqual(1, harness.ResetCount);
        Assert.AreEqual(1, harness.LyricsCount);
        Assert.AreEqual(1, harness.AlbumArtCount);

        // QQ 音乐每 ~60s 重复上报完全相同的属性
        for (var i = 0; i < 3; i++)
        {
            provider.Publish(Snapshot());
            var plan = harness.Handle(provider);
            Assert.AreEqual(MediaUpdateKind.NoChange, plan.Kind);
            Assert.IsFalse(plan.HasVisibleChanges);
        }

        Assert.AreEqual(1, harness.ResetCount);
        Assert.AreEqual(1, harness.LyricsCount);
        Assert.AreEqual(1, harness.AlbumArtCount);
        Assert.AreEqual(1, harness.PresenceCount);
        Assert.AreEqual(1, harness.NowPlayingCount);
    }

    [TestMethod]
    public void Replay_RealSongChange_ResetsAndRefreshesEverything()
    {
        var harness = new ReplayHarness();
        var provider = new FakeMediaSessionProvider(QqSession, Snapshot());
        harness.Handle(provider);

        provider.Publish(Snapshot(title: "手心手背", artist: "陶钰玉", album: "深夜地下铁", thumbnailHash: "F0EB879B", thumbnailLength: 27431));
        var plan = harness.Handle(provider);

        Assert.AreEqual(MediaUpdateKind.SongChanged, plan.Kind);
        Assert.IsTrue(plan.ResetPlaybackState);
        Assert.IsTrue(plan.UpdateLyrics);
        Assert.IsTrue(plan.UpdateAlbumArt);
        Assert.IsTrue(plan.UpdateNowPlaying);
        Assert.AreEqual(2, harness.ResetCount);
        Assert.AreEqual(2, harness.LyricsCount);
        Assert.AreEqual(2, harness.AlbumArtCount);
    }

    [TestMethod]
    public void Replay_CoverArrivesLate_OnlyRefreshesAlbumArt()
    {
        var harness = new ReplayHarness();
        var provider = new FakeMediaSessionProvider(QqSession, Snapshot(thumbnailHash: "", thumbnailLength: 0));
        harness.Handle(provider);

        provider.Publish(Snapshot(thumbnailHash: "A1B2C3D4", thumbnailLength: 27431));
        var plan = harness.Handle(provider);

        Assert.AreEqual(MediaUpdateKind.MetadataPatched, plan.Kind);
        Assert.IsFalse(plan.ResetPlaybackState);
        Assert.IsFalse(plan.UpdateLyrics);
        Assert.IsTrue(plan.UpdateAlbumArt);
        Assert.IsTrue(plan.UpdatePresence);
        Assert.IsFalse(plan.UpdateNowPlaying);
        Assert.AreEqual(1, harness.ResetCount);
        Assert.AreEqual(1, harness.LyricsCount);
        Assert.AreEqual(2, harness.AlbumArtCount);
        Assert.AreEqual(2, harness.PresenceCount);
        Assert.AreEqual(1, harness.NowPlayingCount);

        // 下一次相同心跳应被忽略
        var next = harness.Handle(provider);
        Assert.AreEqual(MediaUpdateKind.NoChange, next.Kind);
    }

    [TestMethod]
    public void Replay_UnusedMetadataPatch_DoesNotTriggerSearchesOrResets()
    {
        var harness = new ReplayHarness();
        var provider = new FakeMediaSessionProvider(QqSession, Snapshot());
        harness.Handle(provider);

        provider.Publish(Snapshot(subtitle: "Live"));
        var plan = harness.Handle(provider);

        Assert.AreEqual(MediaUpdateKind.MetadataPatched, plan.Kind);
        Assert.IsFalse(plan.HasVisibleChanges);
        Assert.AreEqual(1, harness.ResetCount);
        Assert.AreEqual(1, harness.LyricsCount);
        Assert.AreEqual(1, harness.AlbumArtCount);

        // 未被应用消费的快照也要推进，否则下一条相同事件会重复判定为变化
        Assert.AreEqual(MediaUpdateKind.NoChange, harness.Handle(provider).Kind);
    }

    [TestMethod]
    public void Replay_FocusUnchanged_DoesNothing()
    {
        var harness = new ReplayHarness();
        var provider = new FakeMediaSessionProvider(QqSession, Snapshot());
        harness.Handle(provider);

        var plan = harness.Handle(provider);

        Assert.AreEqual(MediaUpdateKind.NoChange, plan.Kind);
        Assert.AreEqual(1, harness.ResetCount);
        Assert.AreEqual(1, harness.LyricsCount);
        Assert.AreEqual(1, harness.AlbumArtCount);
    }

    [TestMethod]
    public void Replay_ProviderReboundSameSession_DoesNothing()
    {
        var harness = new ReplayHarness();
        var first = new FakeMediaSessionProvider(QqSession, Snapshot());
        harness.Handle(first);

        // 会话未关闭但 provider 实例重建：同 SessionId、同一首歌
        var rebound = new FakeMediaSessionProvider(QqSession, Snapshot());
        var plan = harness.Handle(rebound);

        Assert.AreEqual(MediaUpdateKind.NoChange, plan.Kind);
        Assert.AreEqual(1, harness.ResetCount);
        Assert.AreEqual(1, harness.LyricsCount);
        Assert.AreEqual(1, harness.AlbumArtCount);
    }

    [TestMethod]
    public void Replay_FocusSwitchedToAnotherSession_ResetsAndRefreshes()
    {
        var harness = new ReplayHarness();
        var first = new FakeMediaSessionProvider(QqSession, Snapshot());
        harness.Handle(first);

        var other = new FakeMediaSessionProvider("SaltPlayer", Snapshot(sessionId: "SaltPlayer"));
        var plan = harness.Handle(other);

        Assert.AreEqual(MediaUpdateKind.SessionSwitched, plan.Kind);
        Assert.IsTrue(plan.ResetPlaybackState);
        Assert.IsTrue(plan.UpdateLyrics);
        Assert.IsTrue(plan.UpdateAlbumArt);
        Assert.AreEqual(2, harness.ResetCount);
        Assert.AreEqual(2, harness.LyricsCount);
        Assert.AreEqual(2, harness.AlbumArtCount);
    }

    [TestMethod]
    public void Replay_FieldRuleCorrection_UpdatesMetadataWithoutResettingPlaybackState()
    {
        var harness = new ReplayHarness();
        var provider = new FakeMediaSessionProvider(QqSession, Snapshot(title: "Artist - Title"));
        harness.Handle(provider);

        // 字段规则把「Artist - Title」纠正为 Title，原始属性不变
        var plan = harness.Handle(provider, s => DefaultKey(s) with { Title = "Title", Artist = "Artist" });

        Assert.AreEqual(MediaUpdateKind.MetadataPatched, plan.Kind);
        Assert.IsFalse(plan.ResetPlaybackState);
        Assert.IsTrue(plan.UpdateLyrics);
        Assert.IsTrue(plan.UpdateAlbumArt);
        Assert.IsTrue(plan.UpdateNowPlaying);
        Assert.AreEqual(1, harness.ResetCount);
        Assert.AreEqual(2, harness.LyricsCount);
    }

    [TestMethod]
    public void Replay_SongIdArrivesLater_RefreshesLyricsWithoutResetting()
    {
        var harness = new ReplayHarness();
        var provider = new FakeMediaSessionProvider(QqSession, Snapshot());
        harness.Handle(provider);

        var plan = harness.Handle(provider, s => DefaultKey(s, songId: "123456"));

        Assert.AreEqual(MediaUpdateKind.MetadataPatched, plan.Kind);
        Assert.IsFalse(plan.ResetPlaybackState);
        Assert.IsTrue(plan.UpdateLyrics);
        Assert.IsFalse(plan.UpdateAlbumArt);
        Assert.AreEqual(1, harness.ResetCount);
        Assert.AreEqual(2, harness.LyricsCount);
        Assert.AreEqual(1, harness.AlbumArtCount);
    }

    private sealed class FakeMediaSessionProvider : IMediaSessionProvider
    {
        private MediaPropsSnapshot _snapshot;

        public FakeMediaSessionProvider(string sessionId, MediaPropsSnapshot snapshot)
        {
            SessionId = sessionId;
            _snapshot = snapshot;
        }

        public string SessionId { get; }

        public MediaPropsSnapshot Snapshot => _snapshot;

        public string? Title => _snapshot.Title;
        public string? Artist => _snapshot.Artist;
        public string? Album => _snapshot.Album;
        public List<string>? Genres => _snapshot.Genres.Count == 0 ? null : _snapshot.Genres.ToList();
        public byte[]? Thumbnail => _snapshot.Thumbnail;

        public SessionPlaybackStatus PlaybackStatus => SessionPlaybackStatus.Playing;
        public TimeSpan CurrentTime => TimeSpan.Zero;
        public TimeSpan EndTime => TimeSpan.Zero;

        public void Publish(MediaPropsSnapshot snapshot) => _snapshot = snapshot;

        public Task TryRefreshMediaPropsAsync() => Task.CompletedTask;
        public Task TryRefreshPlaybackStateAsync() => Task.CompletedTask;
        public Task TryRefreshTimelinePropsAsync() => Task.CompletedTask;
        public Task TryPlayAsync() => Task.CompletedTask;
        public Task TryPauseAsync() => Task.CompletedTask;
        public Task TryStopAsync() => Task.CompletedTask;
        public Task TrySkipPreviousAsync() => Task.CompletedTask;
        public Task TrySkipNextAsync() => Task.CompletedTask;
        public Task TryChangePlaybackPositionAsync(TimeSpan timeSpan) => Task.CompletedTask;
    }
}
