using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Models.Domain;
using BetterLyrics.WinUI3.Extensions;
using BetterLyrics.WinUI3.Models;
using BetterLyrics.WinUI3.Views;
using CommunityToolkit.Mvvm.DependencyInjection;
using FlaUI.Core.AutomationElements;
using FlaUI.UIA3;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Vanara.PInvoke;
using WinRT.Interop;

namespace BetterLyrics.WinUI3.Hooks;

public partial class TaskbarHook : IDisposable
{
    private const string PrimaryTaskbarClass = "Shell_TrayWnd";
    private const string SecondaryTaskbarClass = "Shell_SecondaryTrayWnd";
    private const int PositionDebounceMs = 100;
    private const int MinUsableVoidWidth = 120;

    private static readonly TimeSpan UiaTimeout = TimeSpan.FromMilliseconds(2000);

    private readonly IAppUIThreadProvider _appUIThreadProvider =
        Ioc.Default.GetRequiredService<IAppUIThreadProvider>();

    private readonly ILogger<TaskbarHook> _logger = Ioc.Default.GetRequiredService<ILogger<TaskbarHook>>();
    private readonly AsyncPoller _poller = new();

    private readonly Debouncer _positionDebouncer = new();
    private readonly IntPtr _targetHwnd;
    private readonly AppRect _targetMonitorRect;

    private readonly NowPlayingWindow _targetWindow;

    private readonly Dictionary<HWND, TrackedWindowInfo> _trackedThirdPartyWindows = new();
    private readonly object _trackedWindowsLock = new();

    private readonly IWindowManagerProvider _windowManagerProvider =
        Ioc.Default.GetRequiredService<IWindowManagerProvider>();

    // 跨进程 UIA 调用可能被不响应的第三方提供者无限阻塞：只在后台线程执行，且同一时刻只允许一个在途。
    private readonly SemaphoreSlim _uiaGate = new(1, 1);
    private readonly object _taskbarStateLock = new();

    // 以下字段仅由持有 _uiaGate 的线程访问
    private UIA3Automation? _automation;
    private AutomationElement? _taskbarUiaRoot;
    private IntPtr _uiaRootHwnd;

    private TaskbarPlacement _currentPlacement;
    private bool _isDisposed;
    private IntPtr _taskbarHwnd;
    private IntPtr _attachedTaskbarHwnd;
    private bool _taskbarMissingLogged;
    private bool _uiaBusyWarned;

    public TaskbarHook(NowPlayingWindow window, TaskbarPlacement placement, AppRect targetMonitorRect)
    {
        _targetWindow = window;
        _targetHwnd = WindowNative.GetWindowHandle(_targetWindow);

        _currentPlacement = placement;
        _targetMonitorRect = targetMonitorRect;

        SyncTaskbarAttachment();

        _poller.Start(async token => await Task.Run(PollTick, token));

        RequestUpdate();
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;

        _poller.Stop();
        _positionDebouncer.Dispose();

        if (_targetHwnd != IntPtr.Zero)
        {
            var windowBounds = _targetWindow.LyricsWindowStatus.WindowBounds;

            User32.SetParent(_targetHwnd, HWND.NULL);
            _windowManagerProvider.SetIsChildWindow(_targetWindow, false);
            _windowManagerProvider.MoveAndResize(_targetWindow, windowBounds);
        }

        lock (_taskbarStateLock)
        {
            _attachedTaskbarHwnd = IntPtr.Zero;
        }

        _ = Task.Run(() =>
        {
            if (!_uiaGate.Wait(UiaTimeout))
            {
                return;
            }

            try
            {
                _taskbarUiaRoot = null;
                _uiaRootHwnd = IntPtr.Zero;
                _automation?.Dispose();
                _automation = null;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Background Dispose Error for FlaUI Automation.");
            }
            finally
            {
                _uiaGate.Release();
            }
        });

        GC.SuppressFinalize(this);
    }

    public void UpdatePlacement(TaskbarPlacement newPlacement)
    {
        if (_currentPlacement != newPlacement)
        {
            _currentPlacement = newPlacement;
            RequestUpdate();
        }
    }

    // 仅用 Win32：构造函数在 UI 线程调用，不能碰任何跨进程 UIA。
    private void SyncTaskbarAttachment()
    {
        var hwnd = EnsureTaskbarHwnd();
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        AttachToTaskbar(hwnd);
        lock (_taskbarStateLock)
        {
            _attachedTaskbarHwnd = hwnd;
        }
    }

    private void PollTick()
    {
        if (_isDisposed)
        {
            return;
        }

        try
        {
            var hwnd = EnsureTaskbarHwnd();
            if (hwnd != IntPtr.Zero)
            {
                bool needsAttach;
                lock (_taskbarStateLock)
                {
                    needsAttach = _attachedTaskbarHwnd != hwnd;
                }

                if (needsAttach)
                {
                    _appUIThreadProvider.Execute(() =>
                    {
                        if (_isDisposed || !IsTaskbarHwnd(hwnd))
                        {
                            return;
                        }

                        AttachToTaskbar(hwnd);
                        lock (_taskbarStateLock)
                        {
                            _attachedTaskbarHwnd = hwnd;
                        }
                    });
                }
            }

            RequestUpdate();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Taskbar hook poll tick failed.");
        }
    }

    private IntPtr EnsureTaskbarHwnd()
    {
        IntPtr cached;
        lock (_taskbarStateLock)
        {
            cached = _taskbarHwnd;
        }

        if (IsTaskbarHwnd(cached))
        {
            return cached;
        }

        var found = FindTargetTaskbarHwnd();

        lock (_taskbarStateLock)
        {
            _taskbarHwnd = found;
        }

        if (found == IntPtr.Zero)
        {
            if (!_taskbarMissingLogged)
            {
                _taskbarMissingLogged = true;
                _logger.LogDebug("Taskbar window is not available yet; retrying in background.");
            }
        }
        else if (_taskbarMissingLogged)
        {
            _taskbarMissingLogged = false;
            _logger.LogDebug("Taskbar window is available again (hwnd=0x{Hwnd:X}).", found.ToInt64());
        }

        return found;
    }

    private static bool IsTaskbarHwnd(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !User32.IsWindow(hwnd))
        {
            return false;
        }

        var className = GetWindowClass(hwnd);
        return className == PrimaryTaskbarClass || className == SecondaryTaskbarClass;
    }

    private static string GetWindowClass(IntPtr hwnd)
    {
        StringBuilder classNameBuilder = new(256);
        _ = User32.GetClassName(hwnd, classNameBuilder, classNameBuilder.Capacity);
        return classNameBuilder.ToString();
    }

    private IntPtr FindTargetTaskbarHwnd()
    {
        var primaryTaskbar = (IntPtr)User32.FindWindow(PrimaryTaskbarClass);

        // 如果外部还没传入显示器范围，默认使用主任务栏
        if (_targetMonitorRect == AppRect.Empty)
        {
            return primaryTaskbar;
        }

        // 检查主任务栏是否刚好在目标显示器上
        if (primaryTaskbar != IntPtr.Zero && IsTaskbarOnTargetMonitor(primaryTaskbar))
        {
            return primaryTaskbar;
        }

        // 遍历所有的副屏任务栏
        IntPtr secondaryTaskbar = IntPtr.Zero;
        User32.EnumWindows((hwnd, _) =>
        {
            var taskbarHwnd = (IntPtr)hwnd;
            if (GetWindowClass(taskbarHwnd) != SecondaryTaskbarClass)
            {
                return true;
            }

            if (!IsTaskbarOnTargetMonitor(taskbarHwnd))
            {
                return true;
            }

            secondaryTaskbar = taskbarHwnd;
            return false;
        }, IntPtr.Zero);

        // 如果都没匹配上，使用主任务栏
        return secondaryTaskbar != IntPtr.Zero ? secondaryTaskbar : primaryTaskbar;
    }

    private bool IsTaskbarOnTargetMonitor(IntPtr taskbarHwnd)
    {
        if (!User32.GetWindowRect(taskbarHwnd, out var rect))
        {
            return false;
        }
        // 只要任务栏和目标显示器有交集，就认为它属于该显示器
        return rect.ToAppRect().IntersectsWith(_targetMonitorRect);
    }

    private AutomationElement? EnsureTaskbarUiaRoot(IntPtr taskbarHwnd)
    {
        if (_taskbarUiaRoot != null && _uiaRootHwnd == taskbarHwnd)
        {
            return _taskbarUiaRoot;
        }

        _taskbarUiaRoot = null;
        _uiaRootHwnd = IntPtr.Zero;

        try
        {
            _automation ??= new UIA3Automation();
            _taskbarUiaRoot = _automation.FromHandle(taskbarHwnd);
            _uiaRootHwnd = taskbarHwnd;
            return _taskbarUiaRoot;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to obtain taskbar UIA root from hwnd=0x{Hwnd:X}.",
                taskbarHwnd.ToInt64());
            return null;
        }
    }

    private void RequestUpdate()
    {
        if (_isDisposed)
        {
            return;
        }

        _ = _positionDebouncer.RunAsync(() =>
        {
            _ = Task.Run(UpdatePositionAsync);
        }, PositionDebounceMs);
    }

    private async Task UpdatePositionAsync()
    {
        if (_isDisposed)
        {
            return;
        }

        var taskbarHwnd = EnsureTaskbarHwnd();
        if (taskbarHwnd == IntPtr.Zero)
        {
            return;
        }

        bool acquired;
        try
        {
            acquired = await _uiaGate.WaitAsync(UiaTimeout);
        }
        catch (ObjectDisposedException)
        {
            return;
        }

        Rectangle voidRect;
        if (acquired)
        {
            try
            {
                voidRect = _isDisposed
                    ? Rectangle.Empty
                    : CalculateVoidRect(taskbarHwnd, _currentPlacement, useUia: true);
                _uiaBusyWarned = false;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "UIA taskbar layout calculation failed; falling back to Win32-only layout.");
                voidRect = CalculateVoidRectSafely(taskbarHwnd, _currentPlacement, useUia: false);
            }
            finally
            {
                _uiaGate.Release();
            }
        }
        else
        {
            if (!_uiaBusyWarned)
            {
                _uiaBusyWarned = true;
                _logger.LogWarning(
                    "A previous UIA taskbar layout calculation is still blocked; using Win32-only layout until it returns.");
            }

            voidRect = CalculateVoidRectSafely(taskbarHwnd, _currentPlacement, useUia: false);
        }

        if (_isDisposed || voidRect == Rectangle.Empty)
        {
            return;
        }

        if (!User32.GetWindowRect(taskbarHwnd, out var taskbarWindowRect))
        {
            return;
        }

        var taskbarRect = Rectangle.FromLTRB(
            taskbarWindowRect.Left, taskbarWindowRect.Top,
            taskbarWindowRect.Right, taskbarWindowRect.Bottom);

        var relativeX = voidRect.Left - taskbarRect.Left;
        var relativeY = voidRect.Top - taskbarRect.Top;

        _appUIThreadProvider.Execute(() =>
        {
            if (!_isDisposed)
            {
                User32.SetWindowPos(
                    _targetHwnd, HWND.HWND_TOPMOST,
                    relativeX, relativeY, voidRect.Width, voidRect.Height,
                    User32.SetWindowPosFlags.SWP_NOACTIVATE | User32.SetWindowPosFlags.SWP_NOZORDER);
            }
        });
    }

    private Rectangle CalculateVoidRectSafely(IntPtr taskbarHwnd, TaskbarPlacement placement, bool useUia)
    {
        try
        {
            return CalculateVoidRect(taskbarHwnd, placement, useUia);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to calculate taskbar void rect (useUia={UseUia}).", useUia);
            return Rectangle.Empty;
        }
    }

    private Rectangle CalculateVoidRect(IntPtr taskbarHwnd, TaskbarPlacement placement, bool useUia)
    {
        if (taskbarHwnd == IntPtr.Zero)
        {
            return Rectangle.Empty;
        }

        if (!User32.GetWindowRect(taskbarHwnd, out var taskbarWindowRect))
        {
            return Rectangle.Empty;
        }

        var taskbarRect = Rectangle.FromLTRB(
            taskbarWindowRect.Left, taskbarWindowRect.Top,
            taskbarWindowRect.Right, taskbarWindowRect.Bottom);
        if (taskbarRect.Width <= 0)
        {
            return Rectangle.Empty;
        }

        var taskbarTop = taskbarRect.Top;
        var taskbarBottom = taskbarRect.Bottom;

        var taskbarCenter = taskbarRect.Left + taskbarRect.Width / 2;
        List<(int Left, int Right)> occupiedSegments = new();

        // 托盘区域
        var trayHwnd = (IntPtr)User32.FindWindowEx(taskbarHwnd, HWND.NULL, "TrayNotifyWnd", null);
        if (trayHwnd != IntPtr.Zero && User32.GetWindowRect(trayHwnd, out var trayRect))
        {
            occupiedSegments.Add((trayRect.Left, trayRect.Right));
        }

        // 任务栏按钮不是 HWND，只能通过 UIA 读取；此处已在后台线程且由 _uiaGate 串行化
        if (useUia)
        {
            var taskbar = EnsureTaskbarUiaRoot(taskbarHwnd);
            if (taskbar != null)
            {
                // 任务栏固定的按钮
                AutomationElement? pinned = null;
                if (SystemHelper.IsWindows11OrGreater) // Win 11
                {
                    var inputSite =
                        taskbar.FindFirstChild(x => x.ByClassName("Windows.UI.Input.InputSite.WindowClass"));
                    pinned = inputSite?.FindFirstChild(x => x.ByClassName("Taskbar.TaskbarFrameAutomationPeer"));

                    // 系统托盘按钮（时钟、通知图标等）
                    // 副屏任务栏没有 TrayNotifyWnd，托盘按钮是 InputSite 的直接子元素
                    if (inputSite != null)
                    {
                        foreach (var child in inputSite.FindAllChildren())
                        {
                            if (child.Properties.ClassName.TryGetValue(out var className) &&
                                className.StartsWith("SystemTray.", StringComparison.Ordinal))
                            {
                                var rect = child.BoundingRectangle;
                                if (rect.Width > 0 && rect.Height > 0)
                                {
                                    occupiedSegments.Add((rect.Left, rect.Right));
                                }
                            }
                        }
                    }
                }
                else // Win 10
                {
                    pinned = taskbar.FindFirstChild(x => x.ByClassName("MSTaskListWClass"));
                }

                if (pinned != null)
                {
                    var children = pinned.FindAllChildren();
                    foreach (var child in children)
                    {
                        var rect = child.BoundingRectangle;
                        if (rect.Width > 0 && rect.Height > 0)
                        {
                            occupiedSegments.Add((rect.Left, rect.Right));
                        }
                    }
                }

                // 直接子元素（via FlaUI3）
                var directChildrenByFlaUI = taskbar.FindAllChildren();
                foreach (var child in directChildrenByFlaUI)
                {
                    if (child.Properties.ClassName.TryGetValue(out var className))
                    {
                        if ( // Win 10/11
                            className == "TrayNotifyWnd" ||
                            // Win 10
                            className == "MSTaskListWClass" ||
                            // Win 11
                            className == "MSTaskSwWClass" ||
                            className == "Windows.UI.Input.InputSite.WindowClass" ||
                            // 待定
                            className == "Xaml_WindowedPopupClass")
                        {
                            continue; // 跳过系统组件窗口
                        }
                        // 这里不对 ClassName 为 Start 或 TrayButton 的进行拦截
                        // 因为在 Win 10 中，开始按钮、Cortana 等组件为任务栏的直接子元素，不包含在 MsTaskListWClass 中
                        if (child.Properties.NativeWindowHandle.ValueOrDefault == _targetHwnd)
                        {
                            continue; // 跳过自身窗口
                        }

                        var rect = child.BoundingRectangle;
                        if (rect.Width > 0 && rect.Height > 0 && rect.Top >= taskbarTop &&
                            rect.Bottom <= taskbarBottom)
                        {
                            occupiedSegments.Add((rect.Left, rect.Right));
                        }
                    }
                }
            }
        }

        // 直接子元素（via Win32）
        var subWindows = User32.EnumChildWindows(taskbarHwnd);
        HashSet<HWND> currentVisibleHwnds = [];
        foreach (var hwnd in subWindows)
        {
            if (hwnd == _targetHwnd)
            {
                continue; // 跳过自身窗口
            }

            StringBuilder classNameBuilder = new(256);
            _ = User32.GetClassName(hwnd, classNameBuilder, classNameBuilder.Capacity);
            var className = classNameBuilder.ToString();

            if ( // 共有
                className == "InputNonClientPointerSource" ||
                className == "Microsoft.UI.Content.DesktopChildSiteBridge" ||
                className == "InputSiteWindowClass" ||
                className == "Start" ||
                className == "TrayDummySearchControl" ||
                className == "TrayNotifyWnd" ||
                className == "ReBarWindow32" ||
                className == "MSTaskSwWClass" ||
                className == "MSTaskListWClass" ||

                // Win 11
                className == "Windows.UI.Core.CoreWindow" ||
                className == "Windows.UI.Composition.DesktopWindowContentBridge" ||
                className == "Windows.UI.Input.InputSite.WindowClass" ||

                // Win 10
                className == "DynamicContent1" ||
                className == "Button" ||
                className == "Static" ||
                className == "ToolbarWindow32" ||
                className == "TrayButton" ||
                className == "DynamicContent2" ||
                className == "SysPager" ||
                className == "PenWorkspaceButton" ||
                className == "TrayInputIndicatorWClass" ||
                className == "IMEModeButton" ||
                className == "InputIndicatorButton" ||
                className == "TrayClockWClass" ||
                className == "TrayShowDesktopButtonWClass")
            {
                continue; // 跳过系统组件窗口
            }

            if (!User32.IsWindowVisible(hwnd))
            {
                continue; // 跳过不可见窗口
            }

            if (User32.GetWindowRect(hwnd, out var rect))
            {
                var width = rect.Right - rect.Left;
                var height = rect.Bottom - rect.Top;
                if (width > 0 && height > 0 && rect.Top >= taskbarTop && rect.Bottom <= taskbarBottom)
                {
                    occupiedSegments.Add((rect.Left, rect.Right));
                    currentVisibleHwnds.Add(hwnd);
                    lock (_trackedWindowsLock)
                    {
                        _trackedThirdPartyWindows[hwnd] = new TrackedWindowInfo
                        {
                            ClassName = className,
                            LastRect = rect,
                            LastSeen = DateTime.Now
                        };
                    }
                }
            }
        }

        List<HWND> hwndsToRemove = [];
        lock (_trackedWindowsLock)
        {
            foreach (var kvp in _trackedThirdPartyWindows)
            {
                var trackedHwnd = kvp.Key;
                var info = kvp.Value;

                // 如果这个第三方窗口在这个周期里突然不在任务栏的可见子窗口列表里了
                if (!currentVisibleHwnds.Contains(trackedHwnd))
                {
                    var keepTracking = false;

                    // 尝试全局追踪检查（它可能只是被取消了 WS_VISIBLE 或临时剥离了父级）
                    // 只要句柄没被系统彻底销毁，GetWindowRect 通常能拿到它最后一次的物理坐标
                    if (User32.IsWindow(trackedHwnd))
                    {
                        if (User32.GetWindowRect(trackedHwnd, out var globalRect))
                        {
                            var globalWidth = globalRect.Right - globalRect.Left;
                            var globalHeight = globalRect.Bottom - globalRect.Top;

                            // 只要物理坐标还在任务栏的 Y 轴高度范围内，就判定还在占位
                            if (globalWidth > 0 && globalHeight > 0 && globalRect.Top >= taskbarTop &&
                                globalRect.Bottom <= taskbarBottom)
                            {
                                occupiedSegments.Add((globalRect.Left, globalRect.Right));
                                info.LastRect = new Rectangle(globalRect.Left, globalRect.Top, globalWidth,
                                    globalHeight);
                                info.LastSeen = DateTime.Now; // 句柄仍存活着且坐标合理，刷新存活时间
                                keepTracking = true;
                            }
                        }
                    }

                    // 尝试幽灵滞留防抖（纯时间衰减）
                    // 走到这里说明句柄真的被销毁了，或者坐标飞到了屏幕外（比如被移到了极坐标区隐藏）
                    if (!keepTracking)
                    {
                        var timeSinceLost = DateTime.Now - info.LastSeen;

                        // 纯靠时间防抖
                        // 哪怕用户一直开着开始菜单，只要上面的 IsWindow 策略没拦住，这里也能顶 2.5 秒不闪烁
                        if (timeSinceLost.TotalSeconds < 2.5)
                        {
                            occupiedSegments.Add((info.LastRect.Left, info.LastRect.Right));
                            keepTracking = true;
                            // 这里不能更新 LastSeen，直到超时让它自然消亡
                        }
                    }

                    // 超时放弃，彻底清理
                    if (!keepTracking)
                    {
                        hwndsToRemove.Add(trackedHwnd);
                    }
                }
            }
        }

        // 清理那些已经离开超过 2.5 秒的僵尸句柄
        lock (_trackedWindowsLock)
        {
            foreach (var hwnd in hwndsToRemove)
            {
                _trackedThirdPartyWindows.Remove(hwnd);
            }
        }

        // 将所有被占用的区域按左边界排序并合并重叠部分
        occupiedSegments = occupiedSegments.OrderBy(s => s.Left).ToList();
        List<(int Left, int Right)> mergedSegments = [];

        foreach (var seg in occupiedSegments)
        {
            if (mergedSegments.Count == 0)
            {
                mergedSegments.Add(seg);
            }
            else
            {
                var last = mergedSegments[mergedSegments.Count - 1];
                if (seg.Left <= last.Right) // 有重叠或相连
                {
                    mergedSegments[mergedSegments.Count - 1] = (last.Left, Math.Max(last.Right, seg.Right));
                }
                else
                {
                    mergedSegments.Add(seg);
                }
            }
        }

        // 提取所有连续的空白区域
        var voids = new List<Rectangle>();
        var currentX = taskbarRect.Left;
        var padding = 0; // 左右边距

        foreach (var seg in mergedSegments)
        {
            var gapWidth = seg.Left - currentX;
            var actualWidth = gapWidth - 2 * padding;
            if (actualWidth > 20) // 过滤掉太小的缝隙
            {
                voids.Add(new Rectangle(currentX + padding, taskbarRect.Top, actualWidth, taskbarRect.Height));
            }

            currentX = Math.Max(currentX, seg.Right);
        }

        // 检查最后一个占用段到任务栏右边缘的空白
        var finalGapWidth = taskbarRect.Right - currentX;
        if (finalGapWidth - 2 * padding > 20)
        {
            voids.Add(new Rectangle(currentX + padding, taskbarRect.Top, finalGapWidth - 2 * padding,
                taskbarRect.Height));
        }

        if (voids.Count == 0)
        {
            return Rectangle.Empty;
        }

        // 根据用户偏好和空白区域长度进行筛选
        // 将空白区按中心点分类为 Left 和 Right，并按宽度降序排列
        var leftVoids = voids.Where(v => v.Left + v.Width / 2 < taskbarCenter).OrderByDescending(v => v.Width)
            .ToList();
        var rightVoids = voids.Where(v => v.Left + v.Width / 2 >= taskbarCenter)
            .OrderByDescending(v => v.Width).ToList();

        var bestLeft = leftVoids.FirstOrDefault();
        var bestRight = rightVoids.FirstOrDefault();

        // 如果某一侧完全没有空白，则使用另一侧的最优空白
        if (bestLeft == Rectangle.Empty && bestRight != Rectangle.Empty)
        {
            bestLeft = bestRight;
        }

        if (bestRight == Rectangle.Empty && bestLeft != Rectangle.Empty)
        {
            bestRight = bestLeft;
        }

        // 全局最宽的空白（用于 Auto 偏好；平手取更靠近中线的）
        var widestOverall = voids
            .OrderByDescending(v => v.Width)
            .ThenBy(v => DistanceToTaskbarCenter(v, taskbarCenter))
            .First();

        switch (placement)
        {
            case TaskbarPlacement.Left:
                return bestLeft != Rectangle.Empty ? bestLeft : widestOverall;

            case TaskbarPlacement.Right:
                return bestRight != Rectangle.Empty ? bestRight : widestOverall;

            case TaskbarPlacement.Center:
                return SelectCenteredVoid(voids, taskbarCenter, widestOverall);

            case TaskbarPlacement.Auto:
            default:
                return widestOverall;
        }
    }

    private static int DistanceToTaskbarCenter(Rectangle voidRect, int taskbarCenter) =>
        Math.Abs(voidRect.Left + voidRect.Width / 2 - taskbarCenter);

    private static Rectangle SelectCenteredVoid(List<Rectangle> voids, int taskbarCenter, Rectangle widestOverall)
    {
        // 中线附近可能存在按钮间隙之类的细缝，必须达到可用宽度才参与居中候选，
        // 否则窗口会被压成一条几乎不可用的窄条。
        var minWidth = Math.Max(MinUsableVoidWidth, widestOverall.Width / 2);

        // 空白块自身跨过任务栏中线时天然居中
        var straddling = voids.FirstOrDefault(v =>
            v.Left <= taskbarCenter && taskbarCenter <= v.Right && v.Width >= minWidth);
        if (straddling != Rectangle.Empty)
        {
            return straddling;
        }

        var best = voids
            .Where(v => v.Width >= minWidth)
            .OrderBy(v => DistanceToTaskbarCenter(v, taskbarCenter))
            .ThenByDescending(v => v.Width)
            .FirstOrDefault();

        return best != Rectangle.Empty ? best : widestOverall;
    }

    private void AttachToTaskbar(IntPtr taskbarHwnd)
    {
        if (taskbarHwnd == IntPtr.Zero || _targetHwnd == IntPtr.Zero)
        {
            return;
        }

        _windowManagerProvider.SetIsChildWindow(_targetWindow, true);
        User32.SetParent(_targetHwnd, taskbarHwnd);
    }
}
