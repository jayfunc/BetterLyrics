// 2025/6/23 by Zhe Fang

using BetterLyrics.Core.Collections;
using BetterLyrics.Core.Constants;
using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Extensions;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Helpers.MediaFieldCorrection;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Messages.AppSettings;
using BetterLyrics.Core.Messages.MediaLibrary;
using BetterLyrics.Core.Messages.Playback;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Lyrics;
using BetterLyrics.Core.Models.Settings;
using BetterLyrics.Core.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Messaging;
using EvtSource;
using Microsoft.Extensions.Logging;
using System.Collections.Specialized;
using System.Text.Json;

namespace BetterLyrics.Core.Implementations.Services.GsmtcService;

public abstract partial class GsmtcServiceBase : ObservableObject, IGsmtcService,
    IRecipient<TranslationSettingsChangedMessage>,
    IRecipient<MediaFolderEnabledChangedMessage>,
    IRecipient<MediaFolderLastSyncTimeChangedMessage>,
    IRecipient<MediaSourceTargetAlbumArtSizeChangedMessage>,
    IRecipient<PluginToggleCompletedMessage>
{
    protected readonly IAlbumArtSearchService _albumArtSearchService;
    protected readonly IAppUIThreadProvider _appUIThreadProvider;
    private readonly IGlobalToastProvider _globalToastProvider;
    protected readonly ILogger _logger;
    private readonly ILyricsSearchService _lyrcsSearchService;

    protected readonly IMediaManagerProvider _mediaManagerProvider =
        Ioc.Default.GetRequiredService<IMediaManagerProvider>();

    protected readonly IMonitorProvider _monitorProvider =
        Ioc.Default.GetRequiredService<IMonitorProvider>();

    private readonly Debouncer _onFieldCorrectionChangedDebouncer = new();
    private readonly Debouncer _onMediaPropsChangedDebouncer = new();
    protected readonly ISettingsService _settingsService;
    private readonly ITranslationService _translationService;
    private readonly ITransliterationService _transliterationService;
    protected readonly IWindowManagerProvider _windowManagerProvider;

    protected IMediaSessionProvider? _currentDesiredSession;
    private byte[]? _lxMusicAlbumArtBytes;

    private double _lxMusicPositionSeconds;
    private EventSourceReader? _lxMusicSse;
    private byte[]? _smtcAlbumArtBuffer;

    /// <summary>
    /// 上一次成功应用到 UI 的媒体信息快照与歌曲标识，作为所有变更判定的唯一事实来源。
    /// </summary>
    private MediaPropsSnapshot? _appliedMediaSnapshot;
    private AppliedMediaKey? _appliedMediaKey;
    private readonly PlaybackPositionTracker _playbackPositionTracker = new();

    protected enum MediaPropsUpdateTrigger
    {
        DesiredSessionChanged,
        Initialized,
        SmtcMediaPropertiesChanged,
        FocusedSessionChanged,
        SessionOpened,
        SessionClosed,
        PlaybackStateChanged,
        MediaSourceEnabledChanged,
        LyricsWindowStateChanged,
        FieldMappingRulesChanged,
        DisplayResumed,
    }

    private sealed record ResolvedMediaProps(
        string? RawTitle, string? RawArtist, string? RawAlbum,
        string? FixedTitle, string? FixedArtist, string? FixedAlbum,
        string? SongId, string? LinkedFileName);

    private bool _isRefreshingAfterDisplayResume;

    [ObservableProperty]
    public partial bool IsScrobbled { get; set; } = false;

    [ObservableProperty] public partial TimeSpan ScrobbledDuration { get; set; } = TimeSpan.Zero;
    [ObservableProperty] public partial TimeSpan TargetScrobbledDuration { get; set; } = TimeSpan.Zero;

    [ObservableProperty]
    public partial bool CurrentIsPlaying { get; private set; } = false;

    [ObservableProperty]
    public partial TimeSpan CurrentPosition { get; private set; } = TimeSpan.Zero;

    [ObservableProperty]
    public partial SongInfo CurrentSongInfo { get; private set; } = SongInfoExtensions.Placeholder;

    /// <summary>
    /// 播放器上报的原始歌曲信息（未经字段纠正规则处理），用于设置界面的效果预览。
    /// </summary>
    [ObservableProperty]
    public partial SongInfo? CurrentRawSongInfo { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsExternalSourceActive))]
    public partial MediaSourceProviderInfo? CurrentMediaSourceProviderInfo { get; set; }

    public bool IsExternalSourceActive => CurrentMediaSourceProviderInfo != null && !CurrentMediaSourceProviderInfo.IsBetterLyrics;

    /// <summary>
    /// 消息通道标识；为 null 时发送到默认通道。
    /// </summary>
    protected virtual string? MessageToken => null;

    protected GsmtcServiceBase(
    ISettingsService settingsService,
    IAlbumArtSearchService albumArtSearchService,
    ILyricsSearchService lyricsSearchService,
    ITranslationService libreTranslateService,
    ITransliterationService transliterationService,
    IAppUIThreadProvider appUiThreadProvider,
    ILogger logger, IGlobalToastProvider globalToastProvider,
    IWindowManagerProvider windowManagerProvider)
    {
        _settingsService = settingsService;
        _albumArtSearchService = albumArtSearchService;
        _lyrcsSearchService = lyricsSearchService;
        _translationService = libreTranslateService;
        _transliterationService = transliterationService;
        _appUIThreadProvider = appUiThreadProvider;
        _logger = logger;
        _globalToastProvider = globalToastProvider;
        _windowManagerProvider = windowManagerProvider;

        // For dev only
        //var memoryReaderConfig = new MemoryReaderConfig
        //{
        //    ProcessName = "",
        //    Is64Bit = true,
        //    CurrentTime = new MemoryAddressDefinition
        //    {
        //        ModuleName = "",
        //        BaseOffset = 0x,
        //        PointerOffsets = [0x],
        //        ValueType = MemoryValueType.Int32,
        //        UnitScale = 0.001
        //    },
        //    TotalDuration = new MemoryAddressDefinition
        //    {
        //        ModuleName = "",
        //        BaseOffset = 0x,
        //        PointerOffsets = [0x],
        //        ValueType = MemoryValueType.Int32,
        //        UnitScale = 0.001
        //    }
        //};
        //var test = JsonSerializer.Serialize(memoryReaderConfig, Serialization.SourceGenerationContext.Default.MemoryReaderConfig);

        _settingsService.AppSettings.MediaSourceProvidersInfo.ItemPropertyChanged +=
            MediaSourceProvidersInfo_ItemPropertyChanged;

        _settingsService.AppSettings.LocalMediaFolders.CollectionChanged += LocalMediaFolders_CollectionChanged;
    }

    private void SendMessage<TMessage>(TMessage message) where TMessage : class
    {
        var token = MessageToken;
        if (token == null)
        {
            WeakReferenceMessenger.Default.Send(message);
        }
        else
        {
            WeakReferenceMessenger.Default.Send(message, token);
        }
    }

    protected virtual void OnPlaybackStateApplied(bool isPlaying) { }
    protected virtual void OnPresenceUpdateRequested() { }
    protected virtual void OnSongInfoApplied() { }
    protected virtual void OnMediaPropertiesRefreshing(MediaSourceProviderInfo? providerInfo) { }
    protected virtual void OnCurrentIsPlayingChangedCore(bool value) { }
    protected virtual void OnCurrentPositionChangedCore(TimeSpan value) { }
    protected virtual void OnCurrentMediaSourceProviderInfoChangedCore(MediaSourceProviderInfo? value) { }

    protected abstract IMediaSessionProvider? GetCurrentDesiredSession();

    /// <summary>
    /// 必须在子类构造函数末尾调用，确保子类字段初始化完成后才开始触发钩子。
    /// </summary>
    protected void Initialize()
    {
        InitMediaManager();

        // 系统自动息屏后（Modern Standby 下桌面应用会被挂起），期间的部分 SMTC 事件会丢失；
        // 亮屏后必须主动补齐当前会话状态，否则歌曲信息与封面会一直停留在旧值。
        _monitorProvider.DisplayStatusChanged += MonitorProvider_DisplayStatusChanged;

        WeakReferenceMessenger.Default.RegisterAll(this);
    }

    private void MonitorProvider_DisplayStatusChanged(object? sender, bool isDisplayOn)
    {
        if (!isDisplayOn)
        {
            return;
        }

        _ = RefreshCurrentSessionAfterDisplayResumeAsync();
    }

    private async Task RefreshCurrentSessionAfterDisplayResumeAsync()
    {
        if (_isRefreshingAfterDisplayResume)
        {
            return;
        }

        _isRefreshingAfterDisplayResume = true;

        try
        {
            // 息屏期间可能发生了会话切换（事件在系统挂起时丢失），先重新选取一次当前会话
            OnDesiredSessionChanged(MediaPropsUpdateTrigger.DisplayResumed);

            var mediaSession = _currentDesiredSession;
            if (mediaSession == null)
            {
                return;
            }

            await mediaSession.TryRefreshPlaybackStateAsync();
            await mediaSession.TryRefreshMediaPropsAsync();
            await mediaSession.TryRefreshTimelinePropsAsync();

            if (!IsCurrentDesiredSession(mediaSession))
            {
                return;
            }

            var plan = EvaluateMediaUpdate(mediaSession);
            if (plan.Kind != MediaUpdateKind.NoChange)
            {
                // 息屏期间切歌但 SMTC 事件丢失：走一次完整的应用流程
                _logger.LogDebug("Media properties changed while the display was off; refreshing the current song ({Kind}).", plan.Kind);
                await ApplyMediaStateAsync(mediaSession, MediaPropsUpdateTrigger.DisplayResumed);
            }

            if (plan.Kind == MediaUpdateKind.NoChange || !plan.HasVisibleChanges)
            {
                // 歌曲未变化（或只变了不展示的字段），UI 在息屏/挂起期间错过了刷新（例如 Win2D 画布被暂停）
                RefreshCurrentMediaPresentation(mediaSession);
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to refresh the media session after the display was turned on.");
        }
        finally
        {
            _isRefreshingAfterDisplayResume = false;
        }
    }

    private void RefreshCurrentMediaPresentation(IMediaSessionProvider mediaSession)
    {
        // 同一首歌的封面也可能在息屏期间被更新，此时需要重新检索
        var thumbnail = mediaSession.Thumbnail;
        var isThumbnailChanged = thumbnail is { Length: > 0 } && !ReferenceEquals(thumbnail, _smtcAlbumArtBuffer);
        if (isThumbnailChanged)
        {
            _smtcAlbumArtBuffer = thumbnail;
        }

        _appUIThreadProvider.Execute(() =>
        {
            if (!IsCurrentDesiredSession(mediaSession))
            {
                return;
            }

            if (CurrentSongInfo != SongInfoExtensions.Placeholder)
            {
                CurrentSongInfo.DurationMs = mediaSession.EndTime.TotalMilliseconds;
                UpdateTargetScrobbledDuration();
            }

            UpdatePlaybackPosition(mediaSession.CurrentTime, mediaSession.EndTime);

            if (isThumbnailChanged)
            {
                UpdateAlbumArt();
            }
            else
            {
                // 图片字节没有变化时属性不会触发变更通知，这里强制通知一次，让 UI 重新加载封面
                NotifyAlbumArtChanged();
            }

            _logger.LogDebug("Refreshed media presentation after the display was turned on: {Title}.",
                CurrentSongInfo.Title);
        });
    }

    partial void OnIsScrobbledChanged(bool value) =>
        SendMessage(new SongScrobbledMessage(value));

    partial void OnCurrentSongInfoChanged(SongInfo value) =>
        SendMessage(new CurrentSongInfoChangedMessage(value));

    public async Task PlayAsync()
    {
        await (_currentDesiredSession?.TryPlayAsync() ?? Task.CompletedTask);
    }

    public async Task PauseAsync()
    {
        await (_currentDesiredSession?.TryPauseAsync() ?? Task.CompletedTask);
    }

    public async Task StopAsync()
    {
        try
        {
            await (_currentDesiredSession?.TryStopAsync() ?? Task.CompletedTask);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to stop the current media session.");
        }
    }

    public async Task PreviousAsync()
    {
        await (_currentDesiredSession?.TrySkipPreviousAsync() ?? Task.CompletedTask);
    }

    public async Task NextAsync()
    {
        await (_currentDesiredSession?.TrySkipNextAsync() ?? Task.CompletedTask);
    }

    public async Task ChangePositionAsync(double seconds)
    {
        await (_currentDesiredSession?.TryChangePlaybackPositionAsync(TimeSpan.FromSeconds(seconds)) ?? Task.CompletedTask);
    }

    public async Task ChangeLyricsLineAsync(int index)
    {
        if (CurrentLyricsData?.LyricsLines?.ElementAtOrDefault(index)?.StartMs is int startMs)
        {
            await ChangePositionAsync(startMs / 1000.0);
        }
    }

    public void Receive(TranslationSettingsChangedMessage message)
    {
        if (message.PropertyName == nameof(TranslationSettings.SelectedTargetLanguageCode))
        {
            _logger.LogInformation("Target LibreTranslate language code changed: {code}",
                _settingsService.AppSettings.TranslationSettings.SelectedTargetLanguageCode);
        }

        if (IsPresentationTranslationProperty(message.PropertyName))
        {
            UpdateLyricsPresentation();
        }
        else
        {
            // Only do a full refresh when the lyrics content changed
            UpdateLyrics();
        }
    }

    private static bool IsPresentationTranslationProperty(string propertyName) =>
        propertyName is
            nameof(TranslationSettings.IsTranslationEnabled) or
            nameof(TranslationSettings.SelectedTargetLanguageCode) or
            nameof(TranslationSettings.IsMandarinRomanizationEnabled) or
            nameof(TranslationSettings.IsCantoneseRomanizationEnabled) or
            nameof(TranslationSettings.IsJapaneseRomanizationEnabled) or
            nameof(TranslationSettings.IsKoreanRomanizationEnabled) or
            nameof(TranslationSettings.IsLibreTranslateEnabled) or
            nameof(TranslationSettings.LibreTranslateServer);

    public void Receive(MediaFolderEnabledChangedMessage message)
    {
        UpdateAlbumArt();
        UpdateLyrics();
    }

    public void Receive(MediaFolderLastSyncTimeChangedMessage message)
    {
        UpdateAlbumArt();
        UpdateLyrics();
    }

    public void Receive(MediaSourceTargetAlbumArtSizeChangedMessage message)
    {
        UpdateAlbumArt(true);
    }

    private void LocalMediaFolders_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        UpdateAlbumArt();
        UpdateLyrics();
    }

    private void MediaSourceProvidersInfo_ItemPropertyChanged(object? sender, ItemPropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MediaSourceProviderInfo.AlbumArtSearchProvidersInfo):
                UpdateAlbumArt();
                break;
            case nameof(MediaSourceProviderInfo.LyricsSearchProvidersInfo):
                UpdateLyrics();
                break;
            case nameof(MediaSourceProviderInfo.LyricsSearchType):
                UpdateLyrics();
                break;
            case nameof(MediaSourceProviderInfo.MatchingThreshold):
                UpdateLyrics();
                break;
            case nameof(MediaSourceProviderInfo.FieldMappingRules):
                // 字段纠正规则变化后需要重新纠正当前歌曲（歌名/歌手/专辑都会变）
                var changedProvider = _settingsService.AppSettings.MediaSourceProvidersInfo
                    .ElementAtOrDefault(e.CollectionIndex);
                if (changedProvider == null || changedProvider.Provider != _currentDesiredSession?.SessionId)
                {
                    break;
                }

                _ = _onFieldCorrectionChangedDebouncer.RunAsync(
                    () =>
                    {
                        _ = ReconcileAndScheduleApplyAsync(
                            _currentDesiredSession, MediaPropsUpdateTrigger.FieldMappingRulesChanged, 0, showPlaceholder: false);
                    }, 300);
                break;
            case nameof(MediaSourceProviderInfo.IsMemoryReaderEnabled):
            case nameof(MediaSourceProviderInfo.MemoryReaderConfig):
                // 内存读取器配置不属于媒体属性快照，无法依赖差异对账生效，这里直接应用
                var memoryProvider = _settingsService.AppSettings.MediaSourceProvidersInfo
                    .ElementAtOrDefault(e.CollectionIndex);
                if (memoryProvider == null || memoryProvider.Provider != _currentDesiredSession?.SessionId)
                {
                    break;
                }

                OnMediaPropertiesRefreshing(memoryProvider);
                break;
        }
    }

    private MediaSourceProviderInfo? GetCurrentDesiredMediaSourceProviderInfo()
    {
        return _settingsService.AppSettings.MediaSourceProvidersInfo.FirstOrDefault(x =>
            x.Provider == _currentDesiredSession?.SessionId);
    }

    protected bool IsMediaSourceEnabled(string id)
    {
        var found = _settingsService.AppSettings.MediaSourceProvidersInfo.FirstOrDefault(s => s.Provider == id);
        return found?.IsEnabled ?? true;
    }

    protected bool IsMediaSourceTimelineSyncEnabled(string? id)
    {
        return _settingsService.AppSettings.MediaSourceProvidersInfo.FirstOrDefault(s => s.Provider == id)
            ?.IsTimelineSyncEnabled ?? true;
    }

    private void InitMediaManager()
    {
        // 经反馈，某些用户环境下 MediaManager.Start() 会抛出异常，暂时捕获并提示，避免程序崩溃
        try
        {
            _mediaManagerProvider.OnAnySessionOpened += MediaManager_OnAnySessionOpened;
            _mediaManagerProvider.OnAnySessionClosed += MediaManager_OnAnySessionClosed;
            _mediaManagerProvider.OnFocusedSessionChanged += MediaManager_OnFocusedSessionChanged;
            _mediaManagerProvider.OnAnyMediaPropertyChanged += MediaManager_OnAnyMediaPropertyChanged;
            _mediaManagerProvider.OnAnyPlaybackStateChanged += MediaManager_OnAnyPlaybackStateChanged;
            _mediaManagerProvider.OnAnyTimelinePropertyChanged += MediaManager_OnAnyTimelinePropertyChanged;

            _mediaManagerProvider.Init();

            _logger.LogInformation("Media manager initialized, sessions: {sessions}",
                string.Join(", ", _mediaManagerProvider.CurrentMediaSessions.Select(x => $"{x.SessionId} ({x.PlaybackStatus})")));

            _mediaManagerProvider.CurrentMediaSessions.ToList().ForEach(x => RecordMediaSession(x.SessionId));

            OnDesiredSessionChanged(MediaPropsUpdateTrigger.Initialized, firstTime: true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to initialize the Windows media manager.");
            _globalToastProvider.Show("MediaManagerInitFailed", ex.Message, MessageSeverity.Error);
            return;
        }
    }

    protected void OnDesiredSessionChanged(MediaPropsUpdateTrigger trigger = MediaPropsUpdateTrigger.DesiredSessionChanged, bool firstTime = false)
    {
        var desiredSession = GetCurrentDesiredSession();
        var isSameSession = string.Equals(desiredSession?.SessionId, _currentDesiredSession?.SessionId, StringComparison.Ordinal);

        if (!firstTime && isSameSession)
        {
            if (!ReferenceEquals(desiredSession, _currentDesiredSession))
            {
                _currentDesiredSession = desiredSession;
                _logger.LogDebug("Active media session provider rebound to {SessionId}.", desiredSession?.SessionId);
                if (desiredSession != null)
                {
                    MediaManager_OnAnyTimelinePropertyChanged(desiredSession);
                    ScheduleMediaReconcile(desiredSession, trigger, 1000, showPlaceholder: true);
                    // 绑定重建时旧实例的播放状态事件可能已丢失，这里补刷新一次
                    MediaManager_OnAnyPlaybackStateChanged(desiredSession);
                }
            }
            return;
        }

        _currentDesiredSession = desiredSession;
        _logger.LogDebug("Active media session changed to {SessionId}.", desiredSession?.SessionId);
        SendFocusedMessages(trigger);
    }

    private void OnAnyTimelineChangedCore(IMediaSessionProvider? mediaSession)
    {
        _appUIThreadProvider.Execute(() =>
        {
            if (!IsCurrentDesiredSession(mediaSession))
            {
                return;
            }

            mediaSession?.TryRefreshTimelinePropsAsync();

            UpdatePlaybackPosition(
                mediaSession?.CurrentTime ?? TimeSpan.Zero,
                mediaSession?.EndTime ?? TimeSpan.Zero);
            if (mediaSession != null)
            {
                UpdatePlaybackDuration(mediaSession.EndTime.TotalMilliseconds);
            }
        });
    }

    private void UpdatePlaybackPosition(TimeSpan position, TimeSpan duration)
    {
        if (CurrentPosition != position)
        {
            CurrentPosition = position;
        }

        if (_playbackPositionTracker.Update(position, duration))
        {
            ResetScrobbleProgress();
            RefreshPlaybackStartedAt();
            _logger.LogDebug("Playback restarted: {Title} at {Position}.", CurrentSongInfo.Title, position);
        }
    }

    private void RefreshPlaybackStartedAt()
    {
        if (CurrentSongInfo == SongInfoExtensions.Placeholder)
        {
            return;
        }

        var startedAt = DateTime.Now.ToBinary();
        CurrentSongInfo.StartedAt = startedAt;
        if (CurrentRawSongInfo != null)
        {
            CurrentRawSongInfo.StartedAt = startedAt;
        }
    }

    private void ResetScrobbleProgress()
    {
        IsScrobbled = false;
        ScrobbledDuration = TimeSpan.Zero;
    }

    private void MediaManager_OnFocusedSessionChanged(IMediaSessionProvider? mediaSession)
    {
        OnDesiredSessionChanged(MediaPropsUpdateTrigger.FocusedSessionChanged);
    }

    private void MediaManager_OnAnyTimelinePropertyChanged(IMediaSessionProvider? mediaSession)
    {
        OnAnyTimelineChangedCore(mediaSession);
    }

    private async void MediaManager_OnAnyPlaybackStateChanged(IMediaSessionProvider? mediaSession)
    {
        if (mediaSession != null)
        {
            await mediaSession.TryRefreshPlaybackStateAsync();
        }

        OnDesiredSessionChanged(MediaPropsUpdateTrigger.PlaybackStateChanged);

        if (!IsCurrentDesiredSession(mediaSession))
        {
            return;
        }

        var isPlaying = mediaSession?.PlaybackStatus switch
        {
            SessionPlaybackStatus.Playing => true,
            _ => false
        };

        OnPlaybackStateApplied(isPlaying);

        _appUIThreadProvider.Execute(async () =>
        {
            CurrentIsPlaying = isPlaying;
            OnPresenceUpdateRequested();
        });
    }

    private void MediaManager_OnAnyMediaPropertyChanged(IMediaSessionProvider? mediaSession)
    {
        ScheduleMediaReconcile(mediaSession, MediaPropsUpdateTrigger.SmtcMediaPropertiesChanged, 1000, showPlaceholder: true);
    }

    private void MediaManager_OnAnySessionClosed(IMediaSessionProvider? mediaSession)
    {
        OnDesiredSessionChanged(MediaPropsUpdateTrigger.SessionClosed);
    }

    private void MediaManager_OnAnySessionOpened(IMediaSessionProvider? mediaSession)
    {
        if (mediaSession == null)
        {
            return;
        }

        var id = mediaSession.SessionId;

        _appUIThreadProvider.Execute(() =>
        {
            RecordMediaSession(id);
            OnDesiredSessionChanged(MediaPropsUpdateTrigger.SessionOpened);
        });
    }

    private void ScheduleMediaReconcile(IMediaSessionProvider? mediaSession, MediaPropsUpdateTrigger trigger, int applyDelayMs, bool showPlaceholder)
    {
        _ = ReconcileAndScheduleApplyAsync(mediaSession, trigger, applyDelayMs, showPlaceholder);
    }

    private async Task ReconcileAndScheduleApplyAsync(IMediaSessionProvider? mediaSession, MediaPropsUpdateTrigger trigger, int applyDelayMs, bool showPlaceholder)
    {
        try
        {
            // 避免其他播放源的媒体信息变化影响当前播放源
            if (!IsCurrentDesiredSession(mediaSession))
            {
                return;
            }

            if (mediaSession != null)
            {
                await mediaSession.TryRefreshMediaPropsAsync();
                if (!IsCurrentDesiredSession(mediaSession))
                {
                    return;
                }
            }

            var plan = EvaluateMediaUpdate(mediaSession);
            if (plan.Kind == MediaUpdateKind.NoChange)
            {
                _logger.LogDebug("Ignored {Trigger} for {SessionId}: no property changed.", trigger, mediaSession?.SessionId);
                return;
            }

            // 歌词刷新有 1s 去抖，期间播放位置归零会让旧歌词先滚回第一行再被替换。
            // 只有确认真正换歌/切源时才立即切到加载占位。
            if (showPlaceholder && plan.ResetPlaybackState)
            {
                _appUIThreadProvider.Execute(() =>
                {
                    if (!IsCurrentDesiredSession(mediaSession))
                    {
                        return;
                    }

                    CurrentLyricsDataArr = null;
                    CurrentLyricsData = LyricsData.GetLoadingPlaceholder(showStatus: false);
                });
            }

            if (applyDelayMs <= 0)
            {
                await ApplyMediaStateAsync(mediaSession, trigger);
                return;
            }

            await _onMediaPropsChangedDebouncer.RunAsync(
                () => ApplyMediaStateAsync(mediaSession, trigger), applyDelayMs);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to reconcile media properties ({Trigger}).", trigger);
        }
    }

    private MediaUpdatePlan EvaluateMediaUpdate(IMediaSessionProvider? mediaSession)
    {
        if (mediaSession == null)
        {
            return MediaUpdatePlanner.Plan(_appliedMediaSnapshot, _appliedMediaKey, null, null);
        }

        var providerInfo = GetCurrentDesiredMediaSourceProviderInfo();
        var snapshot = mediaSession.Snapshot;
        var resolved = ResolveMediaProps(providerInfo, snapshot);
        var currentKey = new AppliedMediaKey(
            mediaSession.SessionId,
            resolved.FixedTitle,
            resolved.FixedArtist,
            resolved.FixedAlbum,
            resolved.SongId,
            resolved.LinkedFileName);
        return MediaUpdatePlanner.Plan(_appliedMediaSnapshot, _appliedMediaKey, snapshot, currentKey);
    }

    private static ResolvedMediaProps ResolveMediaProps(MediaSourceProviderInfo? providerInfo, MediaPropsSnapshot? snapshot)
    {
        var rawTitle = snapshot?.Title;
        var rawArtist = snapshot?.Artist;
        var rawAlbum = snapshot?.Album;
        var sessionId = snapshot?.SessionId;

        // 用规则纠正播放器上报的字段（Apple Music 的「歌手 — 专辑」等特性也由规则表达）
        IEnumerable<MediaFieldMappingRule>? correctionRules = providerInfo?.FieldMappingRules;

        // 配置项尚未写入时（极少见）仍然套用内置默认规则，避免与旧版本行为不一致
        if (correctionRules == null && PlayerIdHelper.IsAppleMusic(sessionId))
        {
            correctionRules = MediaFieldCorrectionPresets.CreateAppleMusicRules();
        }

        var corrected = MediaFieldCorrectionEngine.Apply(correctionRules, rawTitle, rawArtist, rawAlbum);

        string? songId = null;
        if (PlayerIdHelper.IsNeteaseFamily(sessionId))
        {
            songId = snapshot?.Genres
                .FirstOrDefault(x => x.StartsWith(ExtendedGenreFiled.NetEaseCloudMusicTrackID))?
                .Replace(ExtendedGenreFiled.NetEaseCloudMusicTrackID, "");
        }
        else if (PlayerIdHelper.IsQQFamily(sessionId))
        {
            songId = snapshot?.Genres
                .FirstOrDefault(x => x.StartsWith(ExtendedGenreFiled.QQMusicTrackID))?
                .Replace(ExtendedGenreFiled.QQMusicTrackID, "");
        }

        var linkedFileName = snapshot?.Genres
            .FirstOrDefault(x => x.StartsWith(ExtendedGenreFiled.FileName))?
            .Replace(ExtendedGenreFiled.FileName, "");

        return new ResolvedMediaProps(rawTitle, rawArtist, rawAlbum,
            corrected.Title, corrected.Artist, corrected.Album, songId, linkedFileName);
    }

    private async Task ApplyMediaStateAsync(IMediaSessionProvider? mediaSession, MediaPropsUpdateTrigger trigger)
    {
        try
        {
            if (!IsCurrentDesiredSession(mediaSession))
            {
                return;
            }

            if (mediaSession != null)
            {
                // 暂停状态下切歌通常不会产生时间轴变化事件，EndTime 会停留在上一首；
                // 时长取自 EndTime，这里主动刷新一次，避免时长为上一首的数值。
                await mediaSession.TryRefreshTimelinePropsAsync();
                if (!IsCurrentDesiredSession(mediaSession))
                {
                    return;
                }
            }

            var providerInfo = GetCurrentDesiredMediaSourceProviderInfo();
            var snapshot = mediaSession?.Snapshot;
            var plan = EvaluateMediaUpdate(mediaSession);

            if (plan.Kind == MediaUpdateKind.NoChange)
            {
                _logger.LogDebug("Ignored {Trigger} for {SessionId}: no property changed when applying.", trigger, mediaSession?.SessionId);
                return;
            }

            var resolved = ResolveMediaProps(providerInfo, snapshot);
            var sessionId = mediaSession?.SessionId;
            var durationMs = mediaSession?.EndTime.TotalMilliseconds ?? 0;

            var isReset = plan.ResetPlaybackState;

            if (isReset && providerInfo?.ResetPositionOffsetOnSongChanged == true)
            {
                providerInfo.PositionOffset = 0;
            }

            var changesText = plan.ChangesText;

            HandleLXMusicIfDetected(sessionId);

            // 外部上报相关的资源（如全局内存读取器）由子类按需处理
            if (plan.HasVisibleChanges)
            {
                OnMediaPropertiesRefreshing(providerInfo);
            }

            // 处理专辑图片
            if (isReset || plan.CoverChanged)
            {
                if (PlayerIdHelper.IsLXMusic(sessionId) && _lxMusicAlbumArtBytes != null)
                {
                    _smtcAlbumArtBuffer = _lxMusicAlbumArtBytes;
                }
                else
                {
                    _smtcAlbumArtBuffer = snapshot?.Thumbnail;
                }
            }

            _appUIThreadProvider.Execute(() =>
            {
                if (!IsCurrentDesiredSession(mediaSession))
                {
                    return;
                }

                _appliedMediaSnapshot = mediaSession == null ? null : snapshot;
                _appliedMediaKey = mediaSession == null
                    ? null
                    : new AppliedMediaKey(
                        sessionId ?? string.Empty,
                        resolved.FixedTitle, resolved.FixedArtist, resolved.FixedAlbum,
                        resolved.SongId, resolved.LinkedFileName);

                if (!isReset && !plan.HasVisibleChanges)
                {
                    // 只有应用不关心的原始字段变化（如 Subtitle/AlbumArtist），只推进已应用快照
                    _logger.LogDebug(
                        "Ignored {Trigger} for {SessionId}: only unused metadata changed ({ChangedProperties}).",
                        trigger, sessionId, changesText);
                    return;
                }

                if (isReset)
                {
                    var startedAt = DateTime.Now.ToBinary();

                    // 换歌/换会话时上一首的封面已失效，先清空，避免通知或界面在搜索完成前拿到陈旧封面
                    ResetAlbumArt();

                    CurrentRawSongInfo =
                        string.IsNullOrEmpty(resolved.RawTitle) && string.IsNullOrEmpty(resolved.RawArtist) && string.IsNullOrEmpty(resolved.RawAlbum)
                            ? null
                            : new SongInfo
                            {
                                Title = resolved.RawTitle ?? "N/A",
                                Artist = resolved.RawArtist ?? "N/A",
                                Album = resolved.RawAlbum ?? "N/A",
                                DurationMs = durationMs,
                                PlayerId = sessionId,
                                StartedAt = startedAt
                            };

                    if (string.IsNullOrEmpty(resolved.FixedTitle) && string.IsNullOrEmpty(resolved.FixedArtist) && string.IsNullOrEmpty(resolved.FixedAlbum))
                    {
                        CurrentSongInfo = SongInfoExtensions.Placeholder;
                    }
                    else
                    {
                        CurrentSongInfo = new SongInfo
                        {
                            Title = resolved.FixedTitle ?? "N/A",
                            Artist = resolved.FixedArtist ?? "N/A",
                            Album = resolved.FixedAlbum ?? "N/A",
                            DurationMs = durationMs,
                            PlayerId = sessionId,
                            SongId = resolved.SongId,
                            LinkedFileName = resolved.LinkedFileName,
                            StartedAt = startedAt
                        };
                    }

                    UpdateTargetScrobbledDuration();
                    ResetScrobbleProgress();
                    _playbackPositionTracker.Reset();

                    CurrentMediaSourceProviderInfo = providerInfo;
                    UpdateCurrentMediaSourceProviderInfoPositionOffset();
                    OnPresenceUpdateRequested();
                    OnSongInfoApplied();
                    UpdateLyrics();
                    UpdateAlbumArt(notifyEvenIfUnchanged: true);
                }
                else
                {
                    // 同一首歌的元数据补全/纠正：保留 StartedAt 与 scrobble 进度，不替换 SongInfo 实例，
                    // 避免触发 CurrentSongInfoChangedMessage 导致播放画布重置。
                    if (plan.RawDisplayChanged)
                    {
                        if (string.IsNullOrEmpty(resolved.RawTitle) && string.IsNullOrEmpty(resolved.RawArtist) && string.IsNullOrEmpty(resolved.RawAlbum))
                        {
                            CurrentRawSongInfo = null;
                        }
                        else if (CurrentRawSongInfo == null)
                        {
                            CurrentRawSongInfo = new SongInfo
                            {
                                Title = resolved.RawTitle ?? "N/A",
                                Artist = resolved.RawArtist ?? "N/A",
                                Album = resolved.RawAlbum ?? "N/A",
                                DurationMs = durationMs,
                                PlayerId = sessionId,
                                StartedAt = CurrentSongInfo != SongInfoExtensions.Placeholder
                                    ? CurrentSongInfo.StartedAt
                                    : DateTime.Now.ToBinary()
                            };
                        }
                        else
                        {
                            CurrentRawSongInfo.Title = resolved.RawTitle ?? "N/A";
                            CurrentRawSongInfo.Artist = resolved.RawArtist ?? "N/A";
                            CurrentRawSongInfo.Album = resolved.RawAlbum ?? "N/A";
                            CurrentRawSongInfo.DurationMs = durationMs;
                            CurrentRawSongInfo.PlayerId = sessionId;
                            OnPropertyChanged(nameof(CurrentRawSongInfo));
                        }
                    }

                    if (plan.FixedIdentityChanged || plan.SongIdChanged)
                    {
                        if (CurrentSongInfo == SongInfoExtensions.Placeholder)
                        {
                            CurrentSongInfo = new SongInfo
                            {
                                Title = resolved.FixedTitle ?? "N/A",
                                Artist = resolved.FixedArtist ?? "N/A",
                                Album = resolved.FixedAlbum ?? "N/A",
                                DurationMs = durationMs,
                                PlayerId = sessionId,
                                SongId = resolved.SongId,
                                LinkedFileName = resolved.LinkedFileName,
                                StartedAt = DateTime.Now.ToBinary()
                            };
                        }
                        else
                        {
                            if (plan.FixedIdentityChanged)
                            {
                                CurrentSongInfo.Title = resolved.FixedTitle ?? "N/A";
                                CurrentSongInfo.Artist = resolved.FixedArtist ?? "N/A";
                                CurrentSongInfo.Album = resolved.FixedAlbum ?? "N/A";
                            }
                            if (plan.SongIdChanged)
                            {
                                CurrentSongInfo.SongId = resolved.SongId;
                                CurrentSongInfo.LinkedFileName = resolved.LinkedFileName;
                            }

                            if (plan.FixedIdentityChanged)
                            {
                                SendMessage(new CurrentSongInfoMetadataChangedMessage(CurrentSongInfo));
                            }
                        }
                    }

                    if (CurrentSongInfo != SongInfoExtensions.Placeholder &&
                        (plan.FixedIdentityChanged || plan.CoverChanged))
                    {
                        // 歌曲身份或封面变化后旧的在线封面地址已失效，让 Discord 状态重新解析
                        CurrentSongInfo.AlbumArtUrl = null;
                    }

                    if (CurrentSongInfo != SongInfoExtensions.Placeholder &&
                        durationMs > 0 && CurrentSongInfo.DurationMs != durationMs)
                    {
                        CurrentSongInfo.DurationMs = durationMs;
                        UpdateTargetScrobbledDuration();
                    }

                    CurrentMediaSourceProviderInfo = providerInfo;
                    if (plan.UpdatePresence)
                    {
                        OnPresenceUpdateRequested();
                    }

                    if (plan.UpdateNowPlaying)
                    {
                        OnSongInfoApplied();
                    }

                    if (plan.UpdateLyrics)
                    {
                        UpdateLyrics();
                    }

                    if (plan.UpdateAlbumArt)
                    {
                        UpdateAlbumArt();
                    }
                }

                _logger.LogInformation(
                    "Media properties applied ({Trigger}/{Kind}): {SongInfo} Changed: {ChangedProperties}",
                    trigger, plan.Kind, CurrentSongInfo, changesText);
            });
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to apply media state ({Trigger}).", trigger);
        }
    }

    private void RecordMediaSession(string id)
    {
        var found = _settingsService.AppSettings.MediaSourceProvidersInfo.FirstOrDefault(x => x.Provider == id);
        if (found == null)
        {
            _settingsService.AppSettings.MediaSourceProvidersInfo.Add(new MediaSourceProviderInfo(id,
                _settingsService.AppSettings.GeneralSettings.ListenOnNewPlaybackSource));
        }
    }

    /// <summary>
    /// 判断给定会话是否就是当前播放源。
    /// 按 <see cref="IMediaSessionProvider.SessionId"/> 比较，避免 provider 实例被重建（同一会话产生新实例）后
    /// 引用比较静默失效、导致事件被丢弃且歌曲信息/歌词不再更新；null 与 null 视为一致（用于清空歌曲信息的场景）。
    /// </summary>
    private bool IsCurrentDesiredSession(IMediaSessionProvider? mediaSession)
    {
        if (mediaSession is null || _currentDesiredSession is null)
        {
            return mediaSession is null && _currentDesiredSession is null;
        }

        return mediaSession.SessionId == _currentDesiredSession.SessionId;
    }

    private void UpdateCurrentMediaSourceProviderInfoPositionOffset()
    {
        if (CurrentPosition.TotalSeconds <= 1 &&
            CurrentMediaSourceProviderInfo?.ResetPositionOffsetOnSongChanged == true)
        {
            CurrentMediaSourceProviderInfo?.PositionOffset = 0;
        }
    }

    private void UpdateTargetScrobbledDuration()
    {
        TargetScrobbledDuration =
            TimeSpan.FromSeconds(CurrentSongInfo.Duration == 0 ? 30 : CurrentSongInfo.Duration / 2);
    }

    private void UpdatePlaybackDuration(double durationMs, bool notifyPresence = false)
    {
        if (CurrentSongInfo == SongInfoExtensions.Placeholder || durationMs <= 0)
        {
            return;
        }

        if (CurrentSongInfo.DurationMs == durationMs)
        {
            return;
        }

        CurrentSongInfo.DurationMs = durationMs;
        UpdateTargetScrobbledDuration();
        if (notifyPresence)
        {
            OnPresenceUpdateRequested();
        }
    }

    private void ApplyExternalAlbumArt(byte[]? bytes)
    {
        _lxMusicAlbumArtBytes = bytes;
        _smtcAlbumArtBuffer = bytes;
        UpdateAlbumArt();
    }

    private void SendFocusedMessages(MediaPropsUpdateTrigger trigger)
    {
        try
        {
            MediaManager_OnAnyTimelinePropertyChanged(_currentDesiredSession);
            ScheduleMediaReconcile(_currentDesiredSession, trigger, 1000, showPlaceholder: true);
            MediaManager_OnAnyPlaybackStateChanged(_currentDesiredSession);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to refresh the focused media session; clearing the current song.");
            MediaManager_OnAnyTimelinePropertyChanged(null);
            ScheduleMediaReconcile(null, trigger, 1000, showPlaceholder: true);
            MediaManager_OnAnyPlaybackStateChanged(null);
        }
    }

    // LX Music
    private void HandleLXMusicIfDetected(string? sessionId)
    {
        if (PlayerIdHelper.IsLXMusic(sessionId))
        {
            StartLXMusicSSE();
        }
        else
        {
            StopLXMusicSSE();
        }
    }

    private void StartLXMusicSSE()
    {
        if (_lxMusicSse != null)
        {
            return;
        }

        try
        {
            _lxMusicSse =
                new EventSourceReader(new Uri(
                    $"{_settingsService.AppSettings.GeneralSettings.LXMusicServer}{LXMusic.QuerySuffix}")).Start();
            _lxMusicSse.MessageReceived += LXMusicSse_MessageReceived;
            _lxMusicSse.Disconnected += LXMusicSse_Disconnected;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "StartLXMusicSSE");
            _appUIThreadProvider.Execute(() =>
            {
                _globalToastProvider.Show("FailToStartLXMusicServer", ex.Message, MessageSeverity.Error);
            });
            StopLXMusicSSE();
        }
    }

    private void StopLXMusicSSE()
    {
        if (_lxMusicSse != null)
        {
            _lxMusicSse.MessageReceived -= LXMusicSse_MessageReceived;
            _lxMusicSse.Disconnected -= LXMusicSse_Disconnected;
            _lxMusicSse.Dispose();
            _lxMusicSse = null;
        }
    }

    private void LXMusicSse_Disconnected(object sender, DisconnectEventArgs e)
    {
        _logger.LogDebug("LX Music SSE disconnected. Reconnecting in {Delay}.", e.ReconnectDelay);
        _appUIThreadProvider.RunAsync(async () =>
        {
            await Task.Delay(e.ReconnectDelay);
            if (_lxMusicSse != null && !_lxMusicSse.IsDisposed)
            {
                _lxMusicSse.Start();
            }
        });
    }

    private void LXMusicSse_MessageReceived(object sender, EventSourceMessageEventArgs e)
    {
        _appUIThreadProvider.RunAsync(async () =>
        {
            if (PlayerIdHelper.IsLXMusic(CurrentSongInfo.PlayerId))
            {
                var data = JsonSerializer.Deserialize(e.Message,
                    SourceGenerationContext.Default.JsonElement);
                if (data.ValueKind == JsonValueKind.Number)
                {
                    if (e.Event == "progress")
                    {
                        _lxMusicPositionSeconds = data.GetDouble();
                    }
                    else if (e.Event == "duration")
                    {
                        UpdatePlaybackDuration(data.GetDouble() * 1000, notifyPresence: true);
                    }

                    if (IsMediaSourceTimelineSyncEnabled(CurrentSongInfo.PlayerId))
                    {
                        UpdatePlaybackPosition(
                            TimeSpan.FromSeconds(_lxMusicPositionSeconds),
                            TimeSpan.FromMilliseconds(CurrentSongInfo.DurationMs));
                    }
                }
                else if (data.ValueKind == JsonValueKind.String)
                {
                    if (e.Event == "picUrl")
                    {
                        var picUrl = data.GetString();
                        if (picUrl != null)
                        {
                            //_logger.LogInformation("LX Music Album Art URL: {url}", picUrl);
                            ApplyExternalAlbumArt(await ImageHelper.GetImageByteArrayFromUrlAsync(picUrl));
                        }
                    }
                }
            }
        });
    }

    protected void UniversalMemoryReader_OnProgressChanged(double time, double total)
    {
        _appUIThreadProvider.Execute(() =>
        {
            if (total > 0)
            {
                UpdatePlaybackDuration(total * 1000);
            }

            if (IsMediaSourceTimelineSyncEnabled(CurrentSongInfo.PlayerId))
            {
                UpdatePlaybackPosition(
                    TimeSpan.FromSeconds(time),
                    total > 0 ? TimeSpan.FromSeconds(total) : TimeSpan.FromMilliseconds(CurrentSongInfo.DurationMs));
            }
        });
    }

    partial void OnCurrentIsPlayingChanged(bool value)
    {
        OnCurrentIsPlayingChangedCore(value);
        SendMessage(new CurrentIsPlayingChangedMessage(value));
    }

    partial void OnCurrentPositionChanged(TimeSpan value)
    {
        OnCurrentPositionChangedCore(value);
        SendMessage(new CurrentPositionChangedMessage(value));
    }

    partial void OnCurrentMediaSourceProviderInfoChanged(MediaSourceProviderInfo? value)
    {
        OnCurrentMediaSourceProviderInfoChangedCore(value);
        SendMessage(new CurrentMediaSourceProviderChangedMessage(value));
    }
}