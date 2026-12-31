using BetterLyrics.Core.Constants;
using BetterLyrics.Core.Helpers.Widget;
using BetterLyrics.Core.Models.Widget;
using Microsoft.Windows.Widgets;
using Microsoft.Windows.Widgets.Providers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace BetterLyrics.WinUI3.Widget;

/// <summary>
/// Widget provider activated by the Windows widgets host in a separate app process (see -Embedding).
/// The process reads the playback snapshot published by the main app and pushes it to the widget board.
/// </summary>
public sealed partial class WidgetProvider : IWidgetProvider
{
    private sealed class RunningWidget
    {
        public required string Id { get; init; }
        public string DefinitionId { get; init; } = "";
        public WidgetSize Size { get; set; }
        public bool IsActive { get; set; }
        public string Template { get; set; } = "";
    }

    private static readonly object Gate = new();
    private static readonly Dictionary<string, RunningWidget> Widgets = new();
    private static readonly ManualResetEventSlim StopEvent = new(false);
    private static readonly Timer PollTimer = new(Poll, null, Timeout.Infinite, Timeout.Infinite);
    private static readonly Timer EmptyTimer = new(OnEmptyTimeout, null, Timeout.Infinite, Timeout.Infinite);

    private static WidgetSnapshot? _lastPushedSnapshot;
    private static int _polling;

    public WidgetProvider()
    {
        RestoreRunningWidgets();
    }

    public static void RunUntilNoWidgets()
    {
        lock (Gate)
        {
            if (Widgets.Count == 0)
            {
                EmptyTimer.Change(TimeSpan.FromSeconds(60), Timeout.InfiniteTimeSpan);
            }
            else
            {
                PollTimer.Change(TimeSpan.Zero, TimeSpan.FromSeconds(1));
            }
        }

        StopEvent.Wait();

        PollTimer.Dispose();
        EmptyTimer.Dispose();
    }

    public void CreateWidget(WidgetContext widgetContext)
    {
        lock (Gate)
        {
            Widgets[widgetContext.Id] = new RunningWidget
            {
                Id = widgetContext.Id,
                DefinitionId = widgetContext.DefinitionId,
                Size = widgetContext.Size,
                IsActive = true,
            };

            EmptyTimer.Change(Timeout.Infinite, Timeout.Infinite);
            PollTimer.Change(TimeSpan.Zero, TimeSpan.FromSeconds(1));
        }

        PushWidget(widgetContext.Id);
    }

    public void DeleteWidget(string widgetId, string customState)
    {
        lock (Gate)
        {
            Widgets.Remove(widgetId);

            if (Widgets.Count == 0)
            {
                EmptyTimer.Change(TimeSpan.FromSeconds(45), Timeout.InfiniteTimeSpan);
            }
        }
    }

    public void OnActionInvoked(WidgetActionInvokedArgs actionInvokedArgs)
    {
        var verb = actionInvokedArgs.Verb;

        if (verb is not (WidgetConstants.PlayPauseVerb or WidgetConstants.NextVerb or WidgetConstants.PreviousVerb))
        {
            return;
        }

        Serilog.Log.Debug("Widget action requested: {Verb}.", verb);
        WidgetCommandClient.Send(verb);

        _ = System.Threading.Tasks.Task.Delay(400)
            .ContinueWith(_ => Poll(null), System.Threading.Tasks.TaskScheduler.Default);
    }

    public void OnWidgetContextChanged(WidgetContextChangedArgs contextChangedArgs)
    {
        var context = contextChangedArgs.WidgetContext;

        lock (Gate)
        {
            if (Widgets.TryGetValue(context.Id, out var widget))
            {
                widget.Size = context.Size;
            }
            else
            {
                Widgets[context.Id] = new RunningWidget
                {
                    Id = context.Id,
                    DefinitionId = context.DefinitionId,
                    Size = context.Size,
                    IsActive = true,
                };
            }
        }

        PushWidget(context.Id);
    }

    public void Activate(WidgetContext widgetContext)
    {
        lock (Gate)
        {
            if (Widgets.TryGetValue(widgetContext.Id, out var widget))
            {
                widget.IsActive = true;
                widget.Size = widgetContext.Size;
            }
            else
            {
                Widgets[widgetContext.Id] = new RunningWidget
                {
                    Id = widgetContext.Id,
                    DefinitionId = widgetContext.DefinitionId,
                    Size = widgetContext.Size,
                    IsActive = true,
                };
            }

            PollTimer.Change(TimeSpan.Zero, TimeSpan.FromSeconds(1));
        }

        PushWidget(widgetContext.Id);
    }

    public void Deactivate(string widgetId)
    {
        lock (Gate)
        {
            if (Widgets.TryGetValue(widgetId, out var widget))
            {
                widget.IsActive = false;
            }
        }
    }

    private static void RestoreRunningWidgets()
    {
        try
        {
            foreach (var info in WidgetManager.GetDefault().GetWidgetInfos())
            {
                var context = info.WidgetContext;

                lock (Gate)
                {
                    Widgets[context.Id] = new RunningWidget
                    {
                        Id = context.Id,
                        DefinitionId = context.DefinitionId,
                        Size = context.Size,
                    };
                }
            }
        }
        catch (Exception ex)
        {
            Serilog.Log.Debug(ex, "Failed to restore running widgets.");
        }
    }

    private static void Poll(object? state)
    {
        if (Interlocked.Exchange(ref _polling, 1) == 1)
        {
            return;
        }

        try
        {
            List<RunningWidget> activeWidgets;
            lock (Gate)
            {
                activeWidgets = Widgets.Values.Where(widget => widget.IsActive).ToList();
            }

            if (activeWidgets.Count == 0)
            {
                return;
            }

            var snapshot = ReadLiveSnapshot() ?? BuildFallbackSnapshot();
            if (snapshot.ContentEquals(_lastPushedSnapshot))
            {
                return;
            }

            _lastPushedSnapshot = snapshot;

            foreach (var widget in activeWidgets)
            {
                Push(widget, snapshot);
            }
        }
        catch (Exception ex)
        {
            Serilog.Log.Debug(ex, "Failed to poll the widget snapshot.");
        }
        finally
        {
            Interlocked.Exchange(ref _polling, 0);
        }
    }

    private static void PushWidget(string widgetId)
    {
        RunningWidget? widget;
        lock (Gate)
        {
            Widgets.TryGetValue(widgetId, out widget);
        }

        if (widget == null)
        {
            return;
        }

        var snapshot = ReadLiveSnapshot() ?? BuildFallbackSnapshot();
        _lastPushedSnapshot = snapshot;

        Push(widget, snapshot);
    }

    private static WidgetSnapshot? ReadLiveSnapshot()
    {
        var snapshot = WidgetSnapshotStore.TryRead();
        if (snapshot == null)
        {
            return null;
        }

        return snapshot.IsStale(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) ? null : snapshot;
    }

    private static void Push(RunningWidget widget, WidgetSnapshot snapshot)
    {
        try
        {
            var (template, data) = WidgetCardBuilder.Build(snapshot, widget.Size);
            var templateChanged = template != widget.Template;

            var updateOptions = new WidgetUpdateRequestOptions(widget.Id)
            {
                Data = data,
            };

            // The host re-renders the whole card on every update and still flashes the embedded
            // album art (WindowsAppSDK#5574); skipping unchanged templates at least keeps the
            // per-line update payload down to the data only.
            if (templateChanged)
            {
                updateOptions.Template = template;
            }

            WidgetManager.GetDefault().UpdateWidget(updateOptions);

            if (templateChanged)
            {
                widget.Template = template;
            }
        }
        catch (Exception ex)
        {
            Serilog.Log.Debug(ex, "Failed to update widget {WidgetId}.", widget.Id);
        }
    }

    private static WidgetSnapshot BuildFallbackSnapshot()
    {
        return new WidgetSnapshot
        {
            HasSong = false,
            HasLyrics = false,
            ShowLyrics = true,
            ShowControls = false,
            StatusText = WidgetProviderLocalization.NothingPlaying,
        };
    }

    private static void OnEmptyTimeout(object? state)
    {
        lock (Gate)
        {
            if (Widgets.Count != 0)
            {
                return;
            }
        }

        StopEvent.Set();
    }
}
