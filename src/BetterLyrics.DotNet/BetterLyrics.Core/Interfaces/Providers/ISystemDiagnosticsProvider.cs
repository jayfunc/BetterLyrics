using BetterLyrics.Core.Models;

namespace BetterLyrics.Core.Interfaces.Providers;

public interface ISystemDiagnosticsProvider
{
    bool IsCrashDumpCollectionEnabled { get; }

    /// <summary>
    /// 请求管理员权限写入或移除 WER LocalDumps 规则，使后续崩溃自动生成转储文件。
    /// </summary>
    Task<bool> SetCrashDumpCollectionEnabledAsync(bool enabled);

    /// <summary>
    /// 收集 Windows 事件日志、WER 报告、显卡/驱动信息、设置文件和最近的崩溃转储。
    /// 可在后台线程调用。
    /// </summary>
    SystemDiagnosticsSnapshot Collect();
}
