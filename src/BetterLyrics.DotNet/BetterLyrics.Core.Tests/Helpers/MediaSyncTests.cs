using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Models;

namespace BetterLyrics.Core.Tests.Helpers;

[TestClass]
public sealed class MediaSyncTests
{
    private const string Session = "Tencent.QQMusic";

    private static MediaPropsSnapshot Snapshot(
        string sessionId = Session,
        string? title = "别害怕",
        string? artist = "罗震环",
        string? album = "爱情公寓4 电视剧原声带",
        string? albumArtist = "",
        string? subtitle = "",
        int? trackNumber = 0,
        string? playbackType = "Music",
        string[]? genres = null,
        string? thumbnailHash = "F3DC4BB8",
        int thumbnailLength = 30695)
    {
        return new MediaPropsSnapshot
        {
            SessionId = sessionId,
            Title = title,
            Artist = artist,
            Album = album,
            AlbumArtist = albumArtist,
            Subtitle = subtitle,
            TrackNumber = trackNumber,
            PlaybackType = playbackType,
            Genres = genres ?? [],
            Thumbnail = thumbnailLength > 0 ? new byte[thumbnailLength] : null,
            ThumbnailHash = thumbnailHash,
        };
    }

    private static AppliedMediaKey Key(MediaPropsSnapshot snapshot, string? songId = null, string? linkedFileName = null) =>
        new(snapshot.SessionId, snapshot.Title, snapshot.Artist, snapshot.Album, songId, linkedFileName);

    [TestMethod]
    public void Diff_IdenticalSnapshots_ReturnsEmpty()
    {
        var previous = Snapshot();
        var current = Snapshot();

        var changes = MediaPropsDiff.Compute(previous, current);

        Assert.AreEqual(0, changes.Count);
    }

    [TestMethod]
    public void Classify_RepeatedIdenticalEvent_IsNoChange()
    {
        var applied = Snapshot();

        var changes = MediaPropsDiff.Compute(applied, Snapshot());
        var kind = MediaSyncClassifier.Classify(Key(applied), Key(applied), changes);

        Assert.AreEqual(MediaUpdateKind.NoChange, kind);
    }

    [TestMethod]
    public void Diff_RawTitleAndArtistChanged_ReportsBoth()
    {
        var previous = Snapshot();
        var current = Snapshot(title: "手心手背", artist: "陶钰玉", album: "深夜地下铁");

        var changes = MediaPropsDiff.Compute(previous, current);

        CollectionAssert.AreEquivalent(
            new[] { "Title", "Artist", "Album" },
            changes.Select(x => x.Field).ToArray());
    }

    [TestMethod]
    public void Classify_FixedIdentityChanged_IsSongChanged()
    {
        var applied = Snapshot();
        var current = Snapshot(title: "手心手背", artist: "陶钰玉", album: "深夜地下铁");
        var changes = MediaPropsDiff.Compute(applied, current);

        var kind = MediaSyncClassifier.Classify(Key(applied), Key(current), changes);

        Assert.AreEqual(MediaUpdateKind.SongChanged, kind);
    }

    [TestMethod]
    public void Classify_CoverOnlyChanged_IsMetadataPatched()
    {
        var applied = Snapshot();
        var current = Snapshot(thumbnailHash: "A1B2C3D4", thumbnailLength: 27431);
        var changes = MediaPropsDiff.Compute(applied, current);

        Assert.AreEqual(1, changes.Count);
        Assert.AreEqual("Thumbnail", changes[0].Field);
        Assert.AreEqual(MediaUpdateKind.MetadataPatched, MediaSyncClassifier.Classify(Key(applied), Key(current), changes));
    }

    [TestMethod]
    public void Classify_SubtitleChanged_IsMetadataPatched()
    {
        var applied = Snapshot();
        var current = Snapshot(subtitle: "Live");
        var changes = MediaPropsDiff.Compute(applied, current);

        Assert.AreEqual(MediaUpdateKind.MetadataPatched, MediaSyncClassifier.Classify(Key(applied), Key(current), changes));
    }

    [TestMethod]
    public void Classify_SessionChanged_IsSessionSwitched()
    {
        var applied = Snapshot();
        var current = Snapshot(sessionId: "SaltPlayer");
        var changes = MediaPropsDiff.Compute(applied, current);

        Assert.AreEqual(MediaUpdateKind.SessionSwitched, MediaSyncClassifier.Classify(Key(applied), Key(current), changes));
    }

    [TestMethod]
    public void Classify_FieldRuleChangeWithoutRawChange_IsMetadataPatched()
    {
        var applied = Snapshot();
        var currentKey = Key(applied) with { Title = "别害怕 (Cover)" };
        var changes = MediaPropsDiff.Compute(applied, applied);

        Assert.AreEqual(MediaUpdateKind.MetadataPatched, MediaSyncClassifier.Classify(Key(applied), currentKey, changes));
    }

    [TestMethod]
    public void Classify_RawTitleJitterNormalizedByRules_IsNotSongChanged()
    {
        var applied = Snapshot(title: "别害怕");
        var current = Snapshot(title: "别害怕 ");
        var changes = MediaPropsDiff.Compute(applied, current);

        // 原始 Title 变了，但字段纠正规则后仍是同一首
        var kind = MediaSyncClassifier.Classify(Key(applied), Key(applied) with { Title = "别害怕" }, changes);

        Assert.AreEqual(MediaUpdateKind.MetadataPatched, kind);
    }

    [TestMethod]
    public void Classify_SongIdArrivesLater_IsMetadataPatched()
    {
        var applied = Snapshot();
        var current = Snapshot();
        var changes = MediaPropsDiff.Compute(applied, current);

        var kind = MediaSyncClassifier.Classify(Key(applied, songId: null), Key(current, songId: "123456"), changes);

        Assert.AreEqual(MediaUpdateKind.MetadataPatched, kind);
    }

    [TestMethod]
    public void Classify_FirstApply_IsSongChanged()
    {
        var current = Snapshot();
        var changes = MediaPropsDiff.Compute(null, current);

        Assert.AreEqual(MediaUpdateKind.SongChanged, MediaSyncClassifier.Classify(null, Key(current), changes));
    }

    [TestMethod]
    public void Diff_GenresChanged_ReportsGenres()
    {
        var previous = Snapshot(genres: ["QQMusicTrackID:1"]);
        var current = Snapshot(genres: ["QQMusicTrackID:2"]);

        var changes = MediaPropsDiff.Compute(previous, current);

        Assert.AreEqual(1, changes.Count);
        Assert.AreEqual("Genres", changes[0].Field);
    }

    [TestMethod]
    public void Classify_CoverOnlyChanged_MarksOnlyAlbumArtAffected()
    {
        var applied = Snapshot();
        var current = Snapshot(thumbnailHash: "A1B2C3D4", thumbnailLength: 27431);
        var changes = MediaPropsDiff.Compute(applied, current);

        Assert.AreEqual(MediaUpdateKind.MetadataPatched, MediaSyncClassifier.Classify(Key(applied), Key(current), changes));
        Assert.AreEqual("Thumbnail", changes.Single().Field);
    }

    [TestMethod]
    public void PlaybackPositionTracker_DetectsLoopWrapForLongSong()
    {
        var tracker = new PlaybackPositionTracker();
        var song = TimeSpan.FromSeconds(251);

        Assert.IsFalse(tracker.Update(TimeSpan.Zero, song));
        Assert.IsFalse(tracker.Update(TimeSpan.FromSeconds(0.5), song));
        Assert.IsFalse(tracker.Update(TimeSpan.FromSeconds(125), song));
        Assert.IsFalse(tracker.Update(TimeSpan.FromSeconds(250), song));
        Assert.IsTrue(tracker.Update(TimeSpan.FromSeconds(0.3), song));

        // 第二遍循环
        Assert.IsFalse(tracker.Update(TimeSpan.FromSeconds(125), song));
        Assert.IsFalse(tracker.Update(TimeSpan.FromSeconds(250), song));
        Assert.IsTrue(tracker.Update(TimeSpan.FromSeconds(3.5), song));
    }

    [TestMethod]
    public void PlaybackPositionTracker_DetectsLoopWithSparseTimelineSampling()
    {
        var tracker = new PlaybackPositionTracker();
        var song = TimeSpan.FromSeconds(251);

        Assert.IsFalse(tracker.Update(TimeSpan.FromSeconds(250), song));
        Assert.IsTrue(tracker.Update(TimeSpan.FromSeconds(4.5), song));
    }

    [TestMethod]
    public void PlaybackPositionTracker_DetectsLoopForShortSong()
    {
        var tracker = new PlaybackPositionTracker();
        var song = TimeSpan.FromSeconds(4);

        Assert.IsFalse(tracker.Update(TimeSpan.FromSeconds(3.9), song));
        Assert.IsTrue(tracker.Update(TimeSpan.FromSeconds(0.2), song));
    }

    [TestMethod]
    public void PlaybackPositionTracker_IgnoresStartProgressAndBackwardJitter()
    {
        var tracker = new PlaybackPositionTracker();
        var song = TimeSpan.FromSeconds(251);

        Assert.IsFalse(tracker.Update(TimeSpan.Zero, song));
        Assert.IsFalse(tracker.Update(TimeSpan.FromSeconds(0.5), song));
        Assert.IsFalse(tracker.Update(TimeSpan.FromSeconds(1), song));
        Assert.IsFalse(tracker.Update(TimeSpan.FromSeconds(4), song));
        Assert.IsFalse(tracker.Update(TimeSpan.FromSeconds(6), song));
        Assert.IsFalse(tracker.Update(TimeSpan.FromSeconds(5.2), song));
        Assert.IsFalse(tracker.Update(TimeSpan.FromSeconds(4.9), song));
    }

    [TestMethod]
    public void PlaybackPositionTracker_ResetClearsReplayState()
    {
        var tracker = new PlaybackPositionTracker();
        var song = TimeSpan.FromSeconds(251);

        Assert.IsFalse(tracker.Update(TimeSpan.FromSeconds(60), song));
        tracker.Reset();
        Assert.IsFalse(tracker.Update(TimeSpan.Zero, song));
    }
}
