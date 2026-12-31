using BetterLyrics.Core.Models;

namespace BetterLyrics.Core.Helpers;

public sealed record MediaFieldChange(string Field, string? OldValue, string? NewValue)
{
    public override string ToString() => $"{Field}: {OldValue ?? "<null>"} -> {NewValue ?? "<null>"}";
}

public enum MediaUpdateKind
{
    NoChange,
    MetadataPatched,
    SongChanged,
    SessionSwitched,
}

/// <summary>
/// 已经应用到界面与各业务管线的歌曲标识。
/// </summary>
public sealed record AppliedMediaKey(
    string SessionId,
    string? Title,
    string? Artist,
    string? Album,
    string? SongId,
    string? LinkedFileName);

public static class MediaPropsDiff
{
    public static List<MediaFieldChange> Compute(MediaPropsSnapshot? previous, MediaPropsSnapshot current)
    {
        var old = previous ?? MediaPropsSnapshot.Empty(current.SessionId);
        var changes = new List<MediaFieldChange>();

        if (previous != null && previous.SessionId != current.SessionId)
        {
            changes.Add(new(nameof(MediaPropsSnapshot.SessionId), previous.SessionId, current.SessionId));
        }

        AddString(changes, nameof(MediaPropsSnapshot.Title), old.Title, current.Title);
        AddString(changes, nameof(MediaPropsSnapshot.Artist), old.Artist, current.Artist);
        AddString(changes, nameof(MediaPropsSnapshot.Album), old.Album, current.Album);
        AddString(changes, nameof(MediaPropsSnapshot.AlbumArtist), old.AlbumArtist, current.AlbumArtist);
        AddString(changes, nameof(MediaPropsSnapshot.Subtitle), old.Subtitle, current.Subtitle);

        if (old.TrackNumber != current.TrackNumber)
        {
            changes.Add(new(nameof(MediaPropsSnapshot.TrackNumber), old.TrackNumber?.ToString(), current.TrackNumber?.ToString()));
        }

        AddString(changes, nameof(MediaPropsSnapshot.PlaybackType), old.PlaybackType, current.PlaybackType);

        if (!old.Genres.SequenceEqual(current.Genres))
        {
            changes.Add(new(nameof(MediaPropsSnapshot.Genres), FormatList(old.Genres), FormatList(current.Genres)));
        }

        if (!string.Equals(old.ThumbnailHash, current.ThumbnailHash, StringComparison.Ordinal) ||
            (old.Thumbnail?.Length ?? 0) != (current.Thumbnail?.Length ?? 0))
        {
            changes.Add(new(nameof(MediaPropsSnapshot.Thumbnail), FormatThumbnail(old), FormatThumbnail(current)));
        }

        return changes;
    }

    public static bool ContainsIdentityChange(IEnumerable<MediaFieldChange> changes) =>
        changes.Any(x => x.Field is
            nameof(MediaPropsSnapshot.Title) or
            nameof(MediaPropsSnapshot.Artist) or
            nameof(MediaPropsSnapshot.Album));

    private static void AddString(List<MediaFieldChange> changes, string field, string? oldValue, string? newValue)
    {
        if (!string.Equals(oldValue, newValue, StringComparison.Ordinal))
        {
            changes.Add(new(field, FormatString(oldValue), FormatString(newValue)));
        }
    }

    private static string FormatString(string? value) => value == null ? "<null>" : $"\"{value}\"";

    private static string FormatList(IReadOnlyList<string> value) => $"[{string.Join(", ", value)}]";

    private static string FormatThumbnail(MediaPropsSnapshot snapshot)
    {
        if (snapshot.Thumbnail == null)
        {
            return "<null>";
        }

        var hash = snapshot.ThumbnailHash;
        var hashText = string.IsNullOrEmpty(hash) ? "?" : hash[..Math.Min(8, hash.Length)];
        return $"{snapshot.Thumbnail.Length} bytes sha256={hashText}";
    }
}

public static class MediaSyncClassifier
{
    public static MediaUpdateKind Classify(
        AppliedMediaKey? applied,
        AppliedMediaKey current,
        IReadOnlyList<MediaFieldChange> rawChanges)
    {
        if (applied == null)
        {
            return MediaUpdateKind.SongChanged;
        }

        if (!string.Equals(applied.SessionId, current.SessionId, StringComparison.Ordinal))
        {
            return MediaUpdateKind.SessionSwitched;
        }

        var rawIdentityChanged = MediaPropsDiff.ContainsIdentityChange(rawChanges);
        var fixedIdentityChanged =
            !string.Equals(applied.Title, current.Title, StringComparison.Ordinal) ||
            !string.Equals(applied.Artist, current.Artist, StringComparison.Ordinal) ||
            !string.Equals(applied.Album, current.Album, StringComparison.Ordinal);

        // 原始字段变了但经字段纠正规则处理后的曲目信息没变（例如播放器反复微调格式），不视为换歌
        if (rawIdentityChanged && fixedIdentityChanged)
        {
            return MediaUpdateKind.SongChanged;
        }

        var otherFixedChanged =
            !string.Equals(applied.SongId, current.SongId, StringComparison.Ordinal) ||
            !string.Equals(applied.LinkedFileName, current.LinkedFileName, StringComparison.Ordinal);

        if (rawChanges.Count > 0 || fixedIdentityChanged || otherFixedChanged)
        {
            return MediaUpdateKind.MetadataPatched;
        }

        return MediaUpdateKind.NoChange;
    }
}

public sealed record MediaUpdatePlan(
    MediaUpdateKind Kind,
    IReadOnlyList<MediaFieldChange> RawChanges,
    bool ResetPlaybackState,
    bool UpdateLyrics,
    bool UpdateAlbumArt,
    bool UpdatePresence,
    bool UpdateNowPlaying,
    bool RawDisplayChanged,
    bool FixedIdentityChanged,
    bool SongIdChanged,
    bool CoverChanged)
{
    public bool HasVisibleChanges =>
        ResetPlaybackState || RawDisplayChanged || FixedIdentityChanged || SongIdChanged || CoverChanged;

    public string ChangesText => RawChanges.Count == 0
        ? (FixedIdentityChanged || SongIdChanged ? "corrected metadata changed" : "none")
        : string.Join("; ", RawChanges);
}

public static class MediaUpdatePlanner
{
    public static MediaUpdatePlan Plan(
        MediaPropsSnapshot? appliedSnapshot,
        AppliedMediaKey? appliedKey,
        MediaPropsSnapshot? currentSnapshot,
        AppliedMediaKey? currentKey)
    {
        if (currentSnapshot == null || currentKey == null)
        {
            var hasApplied = appliedKey != null || appliedSnapshot != null;
            return hasApplied
                ? ResetPlan(MediaUpdateKind.SessionSwitched, [])
                : EmptyPlan(MediaUpdateKind.NoChange, []);
        }

        var rawChanges = MediaPropsDiff.Compute(appliedSnapshot, currentSnapshot);
        var kind = MediaSyncClassifier.Classify(appliedKey, currentKey, rawChanges);

        if (kind == MediaUpdateKind.NoChange)
        {
            return EmptyPlan(kind, rawChanges);
        }

        if (kind is MediaUpdateKind.SongChanged or MediaUpdateKind.SessionSwitched)
        {
            return ResetPlan(kind, rawChanges);
        }

        var rawDisplayChanged = MediaPropsDiff.ContainsIdentityChange(rawChanges);
        var fixedIdentityChanged = appliedKey == null ||
            !string.Equals(appliedKey.Title, currentKey.Title, StringComparison.Ordinal) ||
            !string.Equals(appliedKey.Artist, currentKey.Artist, StringComparison.Ordinal) ||
            !string.Equals(appliedKey.Album, currentKey.Album, StringComparison.Ordinal);
        var songIdChanged = appliedKey == null ||
            !string.Equals(appliedKey.SongId, currentKey.SongId, StringComparison.Ordinal) ||
            !string.Equals(appliedKey.LinkedFileName, currentKey.LinkedFileName, StringComparison.Ordinal);
        var coverChanged = rawChanges.Any(x => x.Field == nameof(MediaPropsSnapshot.Thumbnail));

        return new MediaUpdatePlan(
            kind,
            rawChanges,
            ResetPlaybackState: false,
            UpdateLyrics: fixedIdentityChanged || songIdChanged,
            UpdateAlbumArt: fixedIdentityChanged || coverChanged,
            UpdatePresence: fixedIdentityChanged || songIdChanged || coverChanged,
            UpdateNowPlaying: fixedIdentityChanged,
            RawDisplayChanged: rawDisplayChanged,
            FixedIdentityChanged: fixedIdentityChanged,
            SongIdChanged: songIdChanged,
            CoverChanged: coverChanged);
    }

    private static MediaUpdatePlan EmptyPlan(MediaUpdateKind kind, IReadOnlyList<MediaFieldChange> rawChanges) =>
        new(kind, rawChanges,
            ResetPlaybackState: false,
            UpdateLyrics: false,
            UpdateAlbumArt: false,
            UpdatePresence: false,
            UpdateNowPlaying: false,
            RawDisplayChanged: false,
            FixedIdentityChanged: false,
            SongIdChanged: false,
            CoverChanged: false);

    private static MediaUpdatePlan ResetPlan(MediaUpdateKind kind, IReadOnlyList<MediaFieldChange> rawChanges) =>
        new(kind, rawChanges,
            ResetPlaybackState: true,
            UpdateLyrics: true,
            UpdateAlbumArt: true,
            UpdatePresence: true,
            UpdateNowPlaying: true,
            RawDisplayChanged: true,
            FixedIdentityChanged: true,
            SongIdChanged: true,
            CoverChanged: true);
}

/// <summary>
/// 追踪播放位置，只在同一首歌真正从非起点回到起点时判定为重播。
/// </summary>
public sealed class PlaybackPositionTracker
{
    private static readonly TimeSpan MinBackwardJump = TimeSpan.FromSeconds(1);

    private TimeSpan _lastPosition;

    public bool Update(TimeSpan position, TimeSpan duration)
    {
        // 歌曲结尾回到开头时，时间轴首次采样可能已经落在开头后 1~5 秒，窗口按时长自适应
        var replayWindowSeconds = duration > TimeSpan.Zero
            ? Math.Clamp(duration.TotalSeconds * 0.1, 1, 5)
            : 5;
        var replayWindow = TimeSpan.FromSeconds(replayWindowSeconds);

        var isReplay = position <= replayWindow &&
                       _lastPosition > replayWindow &&
                       _lastPosition - position >= MinBackwardJump;

        _lastPosition = position;
        return isReplay;
    }

    public void Reset() => _lastPosition = TimeSpan.Zero;
}
