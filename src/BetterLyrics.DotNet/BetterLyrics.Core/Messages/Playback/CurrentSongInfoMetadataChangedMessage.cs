using BetterLyrics.Core.Models;
using CommunityToolkit.Mvvm.Messaging.Messages;

namespace BetterLyrics.Core.Messages.Playback;

/// <summary>
/// 当前歌曲的标题/歌手/专辑被原地补全或纠正（如字段修正规则变更）时发出。
/// 与 <see cref="CurrentSongInfoChangedMessage"/> 不同，不表示换歌，播放画布不应重置。
/// </summary>
public sealed class CurrentSongInfoMetadataChangedMessage(SongInfo value) : ValueChangedMessage<SongInfo>(value);
