using BetterLyrics.Core.Models.Settings;

namespace BetterLyrics.Core.Messages.LyricsWindow;

public sealed class LyricsWindowRecordingRequestedMessage(
    LyricsWindowStatus target, bool isStarting, string? filePath, bool includeAudio)
{
    public LyricsWindowStatus Target { get; } = target;

    /// <summary>true 表示开始录制，false 表示停止录制。</summary>
    public bool IsStarting { get; } = isStarting;

    /// <summary>开始录制时的目标文件路径；null 表示自动保存到视频库。停止时为 null。</summary>
    public string? FilePath { get; } = filePath;

    /// <summary>开始录制时是否混入系统回环音频。</summary>
    public bool IncludeAudio { get; } = includeAudio;
}
