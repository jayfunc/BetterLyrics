using BetterLyrics.Core.Constants;
using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Extensions;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Entities;
using CommunityToolkit.Mvvm.ComponentModel;
using FFmpegInteropX;
using Microsoft.Extensions.Logging;
using MimeMapping;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Timers;
using Windows.Media;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Storage;
using Windows.Storage.Streams;
using Timer = System.Timers.Timer;

namespace BetterLyrics.WinUI3.Services;

/// <summary>
/// Singleton Service
/// </summary>
public partial class SmtcService : ObservableObject, ISmtcService
{
    private readonly IAppUIThreadProvider _appUIThreadProvider;
    private readonly IFileSystemService _fileSystemService;
    private readonly IGlobalToastProvider _globalToastProvider;
    private readonly ISettingsService _settingsService;
    private readonly IAudioMixerService _audioMixerService;
    private readonly IPlaybackStateService _playbackStateService;
    private readonly ILogger<SmtcService> _logger;

    private MediaPlayer? _mediaPlayer;
    private readonly Timer _positionTimer;
    private bool _isLoopingEnabled;

    private int _currentIndex = -1;
    private bool _isQueueReordering;
    private PlayQueueItem? _queueReorderPlayingItem;
    private readonly List<int> _shuffleOrder = [];
    private int _shufflePointer = -1;
    private MediaPlaybackItem? _currentPlaybackItem;
    private bool _currentItemUsesFFmpeg;
    private FFmpegPlaybackSource? _ffmpegPlaybackSource;
    private readonly object _sourceGate = new();
    private PendingPlaybackSource? _pendingPreviousSource;
    private int _loadGeneration;
    private int _pendingLoadIndex = -1;
    private bool _nativeFallbackAttempted;
    private TimeSpan? _positionToRestoreOnMediaOpened;

    public bool IsVolumeRestored { get; set; }
    public bool IsPlaying => _mediaPlayer?.PlaybackSession.PlaybackState == MediaPlaybackState.Playing;
    private bool _isApplyingVolume;
    private int _positionSaveTicks;

    [ObservableProperty] public partial ObservableCollection<PlayQueueItem> TrackPlayingQueue { get; set; } = [];
    [ObservableProperty] public partial ExtendedTrack? PlayingTrack { get; set; }
    [ObservableProperty] public partial PlaybackState PlaybackState { get; set; }

    public SmtcService(ISettingsService settingsService, IFileSystemService fileSystemService,
        IAppUIThreadProvider appUiThreadProvider, IGlobalToastProvider globalToastProvider,
        IAudioMixerService audioMixerService, IPlaybackStateService playbackStateService,
        ILogger<SmtcService> logger)
    {
        _settingsService = settingsService;
        _fileSystemService = fileSystemService;
        _appUIThreadProvider = appUiThreadProvider;
        _globalToastProvider = globalToastProvider;
        _audioMixerService = audioMixerService;
        _playbackStateService = playbackStateService;
        _logger = logger;

        PlaybackState = _playbackStateService.CurrentState;

        _positionTimer = new Timer(1000);
        _positionTimer.Elapsed += PositionTimer_Elapsed;
    }

    /// <summary>
    /// 懒加载 <see cref="MediaPlayer"/>：只有真正要播放时才创建实例。
    /// </summary>
    private MediaPlayer GetOrCreateMediaPlayer()
    {
        if (_mediaPlayer != null)
        {
            return _mediaPlayer;
        }

        _logger.LogDebug("Creating the media player on demand.");

        _mediaPlayer = CreateMediaPlayer();
        return _mediaPlayer;
    }

    private MediaPlayer CreateMediaPlayer()
    {
        var mediaPlayer = new MediaPlayer();

        mediaPlayer.IsLoopingEnabled = _isLoopingEnabled;

        mediaPlayer.CommandManager.NextBehavior.EnablingRule = MediaCommandEnablingRule.Always;
        mediaPlayer.CommandManager.PreviousBehavior.EnablingRule = MediaCommandEnablingRule.Always;
        mediaPlayer.CommandManager.NextReceived += CommandManager_NextReceived;
        mediaPlayer.CommandManager.PreviousReceived += CommandManager_PreviousReceived;

        mediaPlayer.SystemMediaTransportControls.IsEnabled = false;
        mediaPlayer.SystemMediaTransportControls.IsStopEnabled = true;
        mediaPlayer.SystemMediaTransportControls.ButtonPressed += SystemMediaTransportControls_ButtonPressed;

        mediaPlayer.MediaOpened += MediaPlayer_MediaOpened;
        mediaPlayer.MediaFailed += MediaPlayer_MediaFailed;
        mediaPlayer.MediaEnded += MediaPlayer_MediaEnded;

        mediaPlayer.PlaybackSession.PlaybackStateChanged += PlaybackSession_PlaybackStateChanged;

        return mediaPlayer;
    }

    private void ReleaseMediaPlayer()
    {
        var mediaPlayer = _mediaPlayer;
        if (mediaPlayer == null)
        {
            return;
        }

        // 先置空，避免计时器、事件回调读到正在销毁的对象；下次播放时再按需重建
        _mediaPlayer = null;

        try
        {
            mediaPlayer.MediaOpened -= MediaPlayer_MediaOpened;
            mediaPlayer.MediaFailed -= MediaPlayer_MediaFailed;
            mediaPlayer.MediaEnded -= MediaPlayer_MediaEnded;
            mediaPlayer.CommandManager.NextReceived -= CommandManager_NextReceived;
            mediaPlayer.CommandManager.PreviousReceived -= CommandManager_PreviousReceived;
            mediaPlayer.SystemMediaTransportControls.ButtonPressed -= SystemMediaTransportControls_ButtonPressed;
            mediaPlayer.PlaybackSession.PlaybackStateChanged -= PlaybackSession_PlaybackStateChanged;

            mediaPlayer.Pause();
            mediaPlayer.Source = null;
            mediaPlayer.SystemMediaTransportControls.IsEnabled = false;
            mediaPlayer.Dispose();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to release the media player.");
        }
    }

    private void ResetPlayback()
    {
        _positionTimer.Stop();
        _positionToRestoreOnMediaOpened = null;
        DisposePendingPreviousSource();

        // 取消尚未完成的 FFmpeg 异步加载
        _loadGeneration++;
        _pendingLoadIndex = -1;
        _nativeFallbackAttempted = false;

        var mediaPlayer = _mediaPlayer;

        // 空闲的 MediaPlayer 不持有音轨，也就不会注册 SMTC 会话，此时无需重建实例
        if (_currentPlaybackItem == null && (mediaPlayer == null || mediaPlayer.Source == null))
        {
            return;
        }

        if (mediaPlayer != null)
        {
            try
            {
                mediaPlayer.Pause();
                mediaPlayer.Source = null;
                mediaPlayer.SystemMediaTransportControls.IsEnabled = false;
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Failed to reset the media player.");
            }
        }

        CleanupCurrentPlaybackItem();
        ReleaseMediaPlayer();
    }

    private void LoadAndPlayTrack(int index, bool recoverPlaybackPosition)
    {
        var queueItem = TrackPlayingQueue[index];
        PlayingTrack = queueItem.Track;

        _nativeFallbackAttempted = false;
        _pendingLoadIndex = index;

        var targetPosition = recoverPlaybackPosition ? PlaybackState.PlaybackPosition : (TimeSpan?)null;
        var generation = ++_loadGeneration;

        _ = LoadAndPlayTrackWithFFmpegAsync(index, generation, targetPosition);
    }

    /// <summary>
    /// 内置引擎默认使用 FFmpegInteropX 解码（覆盖面比系统解码器广得多）；
    /// 只有 FFmpeg 无法打开/解码时才回退到 Media Foundation。
    /// </summary>
    private async Task LoadAndPlayTrackWithFFmpegAsync(int index, int generation, TimeSpan? targetPosition)
    {
        FFmpegPlaybackSource? ffmpegSource = null;
        var adopted = false;

        try
        {
            var queueItem = TrackPlayingQueue[index];

            ffmpegSource = await Task.Run(() => CreateFFmpegPlaybackSourceAsync(queueItem.Track));

            if (IsStaleLoad(generation))
            {
                return;
            }

            var item = ffmpegSource.PlaybackItem;
            var source = ffmpegSource;

            await _appUIThreadProvider.RunAsync(() =>
            {
                if (IsStaleLoad(generation))
                {
                    return;
                }

                _pendingLoadIndex = -1;
                UpdateItemDisplayProperties(item, queueItem.Track);
                SetMediaPlayerSource(item, source, targetPosition);

                _mediaPlayer!.Play();
                EnsureVolumeApplied();
                adopted = true;
            });

            if (adopted)
            {
                ffmpegSource = null;
            }
        }
        catch (Exception ex)
        {
            if (!IsStaleLoad(generation))
            {
                _logger.LogWarning(ex, "FFmpeg playback failed for {Title}; falling back to the system decoder.",
                    PlayingTrack?.Title);

                await _appUIThreadProvider.RunAsync(() =>
                {
                    if (IsStaleLoad(generation))
                    {
                        return;
                    }

                    _pendingLoadIndex = -1;
                    PlayNativeFallback(index, targetPosition);
                });
            }
        }
        finally
        {
            ffmpegSource?.Dispose();
        }
    }

    private async Task<FFmpegPlaybackSource> CreateFFmpegPlaybackSourceAsync(ExtendedTrack track)
    {
        Stream? stream = null;
        IUnifiedFileSystem? provider = null;
        IRandomAccessStream? randomAccessStream = null;
        FFmpegMediaSource? mediaSource = null;

        try
        {
            (stream, provider) = await OpenTrackStreamAsync(track);

            randomAccessStream = stream.AsRandomAccessStream();
            mediaSource = await FFmpegMediaSource.CreateFromStreamAsync(randomAccessStream);

            var item = mediaSource.CreateMediaPlaybackItem();
            LogFFmpegStreamInfo(mediaSource, track);

            var result = new FFmpegPlaybackSource(mediaSource, item, stream, provider, randomAccessStream);

            // 所有权移交给 FFmpegPlaybackSource
            mediaSource = null;
            randomAccessStream = null;
            stream = null;
            provider = null;

            return result;
        }
        finally
        {
            if (mediaSource != null) { try { mediaSource.Dispose(); } catch { } }
            if (randomAccessStream != null) { try { randomAccessStream.Dispose(); } catch { } }
            if (stream != null) { try { stream.Dispose(); } catch { } }
            if (provider != null) { try { provider.Dispose(); } catch { } }
        }
    }

    private void PlayNativeFallback(int index, TimeSpan? targetPosition)
    {
        if (_nativeFallbackAttempted)
        {
            return;
        }

        _nativeFallbackAttempted = true;

        if (index < 0 || index >= TrackPlayingQueue.Count)
        {
            return;
        }

        try
        {
            var queueItem = TrackPlayingQueue[index];
            _logger.LogInformation("Using the system decoder for {Title}.", queueItem.Track.Title);

            var item = CreatePlaybackItem(queueItem);
            UpdateItemDisplayProperties(item, queueItem.Track);
            SetMediaPlayerSource(item, null, targetPosition);

            _mediaPlayer!.Play();
            EnsureVolumeApplied();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "System decoder fallback failed for {Title}.", PlayingTrack?.Title);
        }
    }

    /// <summary>
    /// 直接替换 Source 可以避免出现"Source 为空"的中间态，让 SMTC 会话一直挂着最新音轨。
    /// 切换完成后再释放旧音源，避免正在播放的对象被提前销毁。
    /// </summary>
    private void SetMediaPlayerSource(MediaPlaybackItem item, FFmpegPlaybackSource? ffmpegSource,
        TimeSpan? targetPosition)
    {
        var mediaPlayer = GetOrCreateMediaPlayer();

        // 兜底释放上一次切换遗留的旧音源（例如新音源一直未触发 MediaOpened）
        DisposePendingPreviousSource();

        var previousItem = _currentPlaybackItem;
        var previousUsesFFmpeg = _currentItemUsesFFmpeg;
        var previousFFmpegSource = _ffmpegPlaybackSource;

        _currentPlaybackItem = item;
        _currentItemUsesFFmpeg = ffmpegSource != null;
        _ffmpegPlaybackSource = ffmpegSource;
        _positionToRestoreOnMediaOpened = targetPosition;

        mediaPlayer.SystemMediaTransportControls.IsEnabled = true;
        mediaPlayer.Source = item;

        if (previousItem == null)
        {
            return;
        }

        // 媒体播放器是异步关闭旧管线的：如果在这里立即 Dispose，原生音源可能仍被管线引用，
        // 造成 FFmpeg/Media Foundation 资源滞留到整个播放器被销毁。等到新音源 MediaOpened 再释放。
        SetPendingPreviousSource(new PendingPlaybackSource(previousItem, previousUsesFFmpeg,
            previousFFmpegSource));
    }

    private void SetPendingPreviousSource(PendingPlaybackSource pending)
    {
        PendingPlaybackSource? displaced;
        lock (_sourceGate)
        {
            displaced = _pendingPreviousSource;
            _pendingPreviousSource = pending;
        }

        DisposePlaybackSource(displaced);
    }

    private void DisposePendingPreviousSource()
    {
        PendingPlaybackSource? pending;
        lock (_sourceGate)
        {
            pending = _pendingPreviousSource;
            _pendingPreviousSource = null;
        }

        DisposePlaybackSource(pending);
    }

    private static void DisposePlaybackSource(PendingPlaybackSource? pending)
    {
        if (pending == null)
        {
            return;
        }

        if (pending.UsesFFmpeg)
        {
            pending.FFmpegSource?.Dispose();
        }
        else
        {
            DisposeNativePlaybackItem(pending.Item);
        }
    }

    private bool IsStaleLoad(int generation) => generation != Volatile.Read(ref _loadGeneration);

    private void LogFFmpegStreamInfo(FFmpegMediaSource mediaSource, ExtendedTrack track)
    {
        try
        {
            var audioStream = mediaSource.CurrentAudioStream;
            if (audioStream == null)
            {
                return;
            }

            _logger.LogInformation(
                "Decoding {Title} with FFmpeg: {Codec}, {SampleRate} Hz, {Channels} ch, {Bitrate} bit/s.",
                track.Title, audioStream.CodecName, audioStream.SampleRate, audioStream.Channels,
                audioStream.Bitrate);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to read the FFmpeg stream information.");
        }
    }

    private void MediaPlayer_MediaOpened(MediaPlayer sender, object args)
    {
        // 新音源已经打开，旧音源此时才真正脱离媒体管线，可以安全释放
        DisposePendingPreviousSource();

        if (_positionToRestoreOnMediaOpened.HasValue)
        {
            var targetPos = _positionToRestoreOnMediaOpened.Value;
            _positionToRestoreOnMediaOpened = null;
            try
            {
                if (targetPos > TimeSpan.Zero)
                {
                    sender.Position = targetPos;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to restore the saved playback position.");
            }
        }
    }

    private void MediaPlayer_MediaFailed(MediaPlayer sender, MediaPlayerFailedEventArgs args)
    {
        var error = args.Error;
        var errorMessage = args.ErrorMessage;
        var extendedErrorCode = args.ExtendedErrorCode;
        var failedItem = _currentPlaybackItem;

        _appUIThreadProvider.Execute(() => HandleMediaFailed(sender, failedItem, error, errorMessage,
            extendedErrorCode));
    }

    private void HandleMediaFailed(MediaPlayer sender, MediaPlaybackItem? failedItem, MediaPlayerError error,
        string? errorMessage, Exception? extendedErrorCode)
    {
        _logger.LogError("Media playback failed. Error: {Error}; message: {ErrorMessage}; extended code: {ExtendedErrorCode}.",
            error, errorMessage, extendedErrorCode);

        if (!ReferenceEquals(sender, _mediaPlayer) || failedItem == null ||
            !ReferenceEquals(failedItem, _currentPlaybackItem))
        {
            return;
        }

        _positionToRestoreOnMediaOpened = null;

        // 新的音源仍在加载时，忽略旧音源的失败回调
        if (_pendingLoadIndex >= 0)
        {
            return;
        }

        // 只有 FFmpeg 音源失败时才尝试系统解码器；系统解码器失败则沿用原有的错误处理
        if (!_currentItemUsesFFmpeg)
        {
            return;
        }

        if (_nativeFallbackAttempted || _currentIndex < 0 || _currentIndex >= TrackPlayingQueue.Count)
        {
            return;
        }

        var position = TryGetPlaybackPosition(sender);
        var index = _currentIndex;

        _loadGeneration++;
        _pendingLoadIndex = -1;

        PlayNativeFallback(index, position);
    }

    private static TimeSpan? TryGetPlaybackPosition(MediaPlayer mediaPlayer)
    {
        try
        {
            return mediaPlayer.PlaybackSession.Position;
        }
        catch
        {
            return null;
        }
    }

    private void CommandManager_NextReceived(MediaPlaybackCommandManager sender,
        MediaPlaybackCommandManagerNextReceivedEventArgs args)
    {
        args.Handled = true;
        _appUIThreadProvider.Execute(() =>
        {
            PlayNextTrack();
        });
    }

    private void CommandManager_PreviousReceived(MediaPlaybackCommandManager sender,
        MediaPlaybackCommandManagerPreviousReceivedEventArgs args)
    {
        args.Handled = true;
        _appUIThreadProvider.Execute(() =>
        {
            PlayPreviousTrack();
        });
    }

    private void MediaPlayer_MediaEnded(MediaPlayer sender, object args)
    {
        _appUIThreadProvider.Execute(() =>
        {
            // 播放器可能已被释放/重建（例如用户停止播放），此时忽略这次回调
            if (!ReferenceEquals(sender, _mediaPlayer))
            {
                return;
            }

            var order = _settingsService.AppSettings.MusicGallerySettings.PlaybackOrder;
            if (order == PlaybackOrder.RepeatOne)
            {
                sender.Position = TimeSpan.Zero;
                sender.Play();
                return;
            }

            PlayNextTrack();
        });
    }

    private void CleanupCurrentPlaybackItem()
    {
        if (_currentPlaybackItem == null)
        {
            return;
        }

        var item = _currentPlaybackItem;
        var usesFFmpeg = _currentItemUsesFFmpeg;
        var ffmpegSource = _ffmpegPlaybackSource;

        _currentPlaybackItem = null;
        _currentItemUsesFFmpeg = false;
        _ffmpegPlaybackSource = null;

        if (usesFFmpeg)
        {
            ffmpegSource?.Dispose();
        }
        else
        {
            DisposeNativePlaybackItem(item);
        }
    }

    private static void DisposeNativePlaybackItem(MediaPlaybackItem item)
    {
        try
        {
            var source = item.Source;
            if (source != null)
            {
                source.CustomProperties["IsDisposed"] = true;
                if (source.CustomProperties.TryGetValue("RandomAccessStream", out var r) && r is IDisposable ras)
                {
                    try { ras.Dispose(); } catch { }
                }
                if (source.CustomProperties.TryGetValue("Stream", out var s) && s is IDisposable stream)
                {
                    try { stream.Dispose(); } catch { }
                }
                if (source.CustomProperties.TryGetValue("FileSystem", out var fs) && fs is IDisposable fileSystem)
                {
                    try { fileSystem.Dispose(); } catch { }
                }
                try { source.Dispose(); } catch { }
            }
        }
        catch { }
    }

    public async Task UpdatePlaybackListAsync(IEnumerable<PlayQueueItem> playQueue, bool recoverPlaybackPosition = false, bool allowAutoPlay = false)
    {
        var musicGallerySettings = _settingsService.AppSettings.MusicGallerySettings;

        var savedPlaybackState = _playbackStateService.CurrentState;
        var savedPlaybackIndex = savedPlaybackState.PlayQueueIndex;
        var savedPlaybackPosition = savedPlaybackState.PlaybackPosition;

        var playQueueList = playQueue.ToList();

        _logger.LogDebug("Updating playback queue. Tracks: {TrackCount}; recover position: {RecoverPosition}; auto play: {AutoPlay}.",
            playQueueList.Count, recoverPlaybackPosition, allowAutoPlay);

        TrackPlayingQueue.CollectionChanged -= TrackPlayingQueue_CollectionChanged;
        TrackPlayingQueue = [.. playQueueList];
        TrackPlayingQueue.CollectionChanged += TrackPlayingQueue_CollectionChanged;

        PlaybackState.PlayQueuePaths = [.. TrackPlayingQueue.Select(x => x.Track.Uri.ToDecodedAbsoluteUri())];

        ApplyPlaybackOrder(musicGallerySettings.PlaybackOrder);

        if ((_currentPlaybackItem != null || _pendingLoadIndex >= 0) && PlayingTrack != null)
        {
            var existingItem = TrackPlayingQueue.FirstOrDefault(x => x.Track.Uri == PlayingTrack.Uri);
            if (existingItem != null)
            {
                var existingIndex = TrackPlayingQueue.IndexOf(existingItem);
                _currentIndex = existingIndex;
                PlaybackState.PlayQueueIndex = existingIndex;

                // 队列重建后会生成新的 ExtendedTrack 实例（元数据、封面路径可能已被重新解析），
                // 这里同步给 PlayingTrack，否则界面会一直绑定在旧数据上（例如封面一直是占位图）。
                PlayingTrack = existingItem.Track;

                if (allowAutoPlay && musicGallerySettings.AutoPlay && !IsPlaying && _pendingLoadIndex < 0)
                {
                    _mediaPlayer?.Play();
                    EnsureVolumeApplied();
                }

                await Task.CompletedTask;
                return;
            }
        }

        ResetPlayback();

        if (savedPlaybackIndex >= 0 && savedPlaybackIndex < TrackPlayingQueue.Count)
        {
            _currentIndex = savedPlaybackIndex;
            PlaybackState.PlayQueueIndex = savedPlaybackIndex;
            PlaybackState.PlaybackPosition = savedPlaybackPosition;

            PlayingTrack = TrackPlayingQueue[savedPlaybackIndex].Track;

            if (allowAutoPlay && musicGallerySettings.AutoPlay)
            {
                LoadAndPlayTrack(savedPlaybackIndex, recoverPlaybackPosition);
            }
        }
        else
        {
            _currentIndex = -1;
            PlaybackState.PlayQueueIndex = -1;
            PlayingTrack = null;
        }

        await Task.CompletedTask;
    }

    public void ApplyPlaybackOrder(PlaybackOrder order)
    {
        // 播放器是懒加载的，这里只记录状态，等实例真正创建时再应用
        _isLoopingEnabled = order == PlaybackOrder.RepeatOne;

        if (_mediaPlayer != null)
        {
            _mediaPlayer.IsLoopingEnabled = _isLoopingEnabled;
        }

        if (order == PlaybackOrder.Shuffle)
        {
            GenerateShuffleOrder();
        }
    }

    private void GenerateShuffleOrder()
    {
        _shuffleOrder.Clear();
        var count = TrackPlayingQueue.Count;
        if (count == 0)
        {
            _shufflePointer = -1;
            return;
        }

        var indices = Enumerable.Range(0, count).ToList();
        if (_currentIndex >= 0 && _currentIndex < count)
        {
            indices.Remove(_currentIndex);
            ShuffleList(indices);
            _shuffleOrder.Add(_currentIndex);
            _shuffleOrder.AddRange(indices);
            _shufflePointer = 0;
        }
        else
        {
            ShuffleList(indices);
            _shuffleOrder.AddRange(indices);
            _shufflePointer = -1;
        }
    }

    private static void ShuffleList(IList<int> list)
    {
        for (var i = list.Count - 1; i > 0; i--)
        {
            var j = Random.Shared.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    public void Play()
    {
        // FFmpeg 异步加载期间无需重复挂载，加载完成后会自动开始播放
        if (_pendingLoadIndex >= 0 && _pendingLoadIndex == _currentIndex)
        {
            return;
        }

        // 音轨是懒加载的（见 UpdatePlaybackListAsync），恢复队列后第一次播放时在这里挂上音轨
        if (_currentIndex >= 0 && _currentIndex < TrackPlayingQueue.Count &&
            (_mediaPlayer == null || _mediaPlayer.Source == null))
        {
            LoadAndPlayTrack(_currentIndex, recoverPlaybackPosition: true);
            return;
        }

        _mediaPlayer?.Play();
        EnsureVolumeApplied();
    }

    public void Pause()
    {
        _mediaPlayer?.Pause();
        SaveCurrentPlaybackPosition();
    }

    public void Stop()
    {
        PlayTrackAt(-1);
    }

    public TimeSpan CurrentPosition
    {
        get
        {
            try
            {
                // 新音源还在 FFmpeg 解码中，此时播放器仍挂着上一首（已暂停），不能读取它的位置
                if (_pendingLoadIndex >= 0)
                {
                    return PlaybackState.PlaybackPosition;
                }

                var mediaPlayer = _mediaPlayer;
                return mediaPlayer == null || mediaPlayer.Source == null
                    ? PlaybackState.PlaybackPosition
                    : mediaPlayer.PlaybackSession.Position;
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Failed to read the current playback position.");
                return TimeSpan.Zero;
            }
        }
    }

    public void Seek(TimeSpan position)
    {
        try
        {
            var mediaPlayer = _mediaPlayer;
            if (mediaPlayer == null || mediaPlayer.Source == null)
            {
                return;
            }

            mediaPlayer.PlaybackSession.Position = position;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to seek to {Position}.", position);
        }
    }

    public void PlayNextTrack()
    {
        if (TrackPlayingQueue.Count == 0)
        {
            return;
        }

        var order = _settingsService.AppSettings.MusicGallerySettings.PlaybackOrder;
        if (order == PlaybackOrder.Shuffle)
        {
            if (_shuffleOrder.Count != TrackPlayingQueue.Count)
            {
                GenerateShuffleOrder();
            }

            _shufflePointer++;
            if (_shufflePointer >= _shuffleOrder.Count)
            {
                GenerateShuffleOrder();
                _shufflePointer = 0;
            }

            if (_shufflePointer >= 0 && _shufflePointer < _shuffleOrder.Count)
            {
                PlayTrackAt(_shuffleOrder[_shufflePointer]);
            }
        }
        else
        {
            var nextIndex = (_currentIndex + 1) % TrackPlayingQueue.Count;
            PlayTrackAt(nextIndex);
        }
    }

    public void PlayPreviousTrack()
    {
        if (TrackPlayingQueue.Count == 0)
        {
            return;
        }

        try
        {
            if (_mediaPlayer != null && _mediaPlayer.PlaybackSession.Position > TimeSpan.FromSeconds(3))
            {
                _mediaPlayer.Position = TimeSpan.Zero;
                return;
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to reset the playback position before switching tracks.");
        }

        var order = _settingsService.AppSettings.MusicGallerySettings.PlaybackOrder;
        if (order == PlaybackOrder.Shuffle)
        {
            if (_shuffleOrder.Count != TrackPlayingQueue.Count)
            {
                GenerateShuffleOrder();
            }

            _shufflePointer--;
            if (_shufflePointer < 0)
            {
                _shufflePointer = Math.Max(0, _shuffleOrder.Count - 1);
            }

            if (_shufflePointer >= 0 && _shufflePointer < _shuffleOrder.Count)
            {
                PlayTrackAt(_shuffleOrder[_shufflePointer]);
            }
        }
        else
        {
            var prevIndex = (_currentIndex - 1 + TrackPlayingQueue.Count) % TrackPlayingQueue.Count;
            PlayTrackAt(prevIndex);
        }
    }

    public void PlayTrack(PlayQueueItem? playQueueItem)
    {
        if (playQueueItem == null)
        {
            return;
        }

        var index = TrackPlayingQueue.IndexOf(playQueueItem);
        if (index >= 0)
        {
            PlayTrackAt(index);
        }
    }

    public void PlayTrackAt(int index, bool recoverPlaybackPosition = false)
    {
        if (index >= 0 && index < TrackPlayingQueue.Count)
        {
            _currentIndex = index;
            PlaybackState.PlayQueueIndex = index;

            var queueItem = TrackPlayingQueue[index];

            if (_settingsService.AppSettings.MusicGallerySettings.PlaybackOrder == PlaybackOrder.Shuffle)
            {
                if (_shuffleOrder.Count != TrackPlayingQueue.Count)
                {
                    GenerateShuffleOrder();
                }
                else
                {
                    var pos = _shuffleOrder.IndexOf(index);
                    if (pos != -1)
                    {
                        _shufflePointer = pos;
                    }
                }
            }

            _mediaPlayer?.Pause();

            LoadAndPlayTrack(index, recoverPlaybackPosition);

            _logger.LogInformation("Playing track: {Title} - {Artist} (queue index {Index}).", queueItem.Track.Title,
                queueItem.Track.Artist, index);
        }
        else if (index == -1) // 停止播放
        {
            ResetPlayback();

            _currentIndex = -1;
            PlaybackState.PlayQueueIndex = -1;
            PlaybackState.PlaybackPosition = TimeSpan.Zero;

            PlayingTrack = null;

            _logger.LogInformation("Playback stopped.");
        }
    }

    private void SystemMediaTransportControls_ButtonPressed(SystemMediaTransportControls sender,
        SystemMediaTransportControlsButtonPressedEventArgs args)
    {
        if (args.Button == SystemMediaTransportControlsButton.Stop)
        {
            _appUIThreadProvider.Execute(() =>
            {
                PlayTrackAt(-1);
            });
        }
    }

    private void EnsureVolumeApplied()
    {
        if (_isApplyingVolume)
        {
            return;
        }

        _isApplyingVolume = true;

        var targetVolume = _settingsService.AppSettings.MusicGallerySettings.Volume;
        _ = Task.Run(async () =>
        {
            try
            {
                for (var i = 0; i < 20; i++)
                {
                    var currentVol = _audioMixerService.GetApplicationVolume(Environment.ProcessId);
                    if (currentVol != -1)
                    {
                        if (!IsVolumeRestored || currentVol != targetVolume)
                        {
                            _audioMixerService.SetApplicationVolume(Environment.ProcessId, targetVolume);
                            IsVolumeRestored = true;
                        }
                        break;
                    }
                    await Task.Delay(100);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to apply the configured application volume.");
            }
            finally
            {
                _isApplyingVolume = false;
            }
        });
    }

    private void PlaybackSession_PlaybackStateChanged(MediaPlaybackSession sender, object args)
    {
        _appUIThreadProvider.Execute(() => OnPropertyChanged(nameof(IsPlaying)));

        if (sender.PlaybackState == MediaPlaybackState.Playing)
        {
            _positionTimer.Start();
            EnsureVolumeApplied();
        }
        else
        {
            _positionTimer.Stop();
            SaveCurrentPlaybackPosition();
        }
    }

    public void SaveCurrentPlaybackPosition()
    {
        try
        {
            // 加载新音源期间播放器仍停留在上一首，保存位置会把上一首的进度写到新曲目上
            if (_pendingLoadIndex >= 0)
            {
                return;
            }

            var mediaPlayer = _mediaPlayer;
            if (_currentPlaybackItem == null || PlayingTrack == null || mediaPlayer == null ||
                mediaPlayer.Source == null)
            {
                return;
            }

            var session = mediaPlayer.PlaybackSession;
            if (session != null)
            {
                var pos = session.Position;
                _appUIThreadProvider.Execute(() =>
                {
                    PlaybackState.PlaybackPosition = pos;
                });
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to read the current playback position.");
        }
    }

    private void PositionTimer_Elapsed(object? sender, ElapsedEventArgs e)
    {
        try
        {
            var mediaPlayer = _mediaPlayer;
            if (mediaPlayer == null)
            {
                return;
            }

            var session = mediaPlayer.PlaybackSession;

            mediaPlayer.SystemMediaTransportControls.UpdateTimelineProperties(
                new SystemMediaTransportControlsTimelineProperties
                {
                    Position = session.Position,
                    EndTime = session.NaturalDuration
                });

            if (++_positionSaveTicks >= 5)
            {
                _positionSaveTicks = 0;
                SaveCurrentPlaybackPosition();
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to update the media timeline properties.");
        }
    }

    private void UpdateItemDisplayProperties(MediaPlaybackItem item, ExtendedTrack track)
    {
        try
        {
            var props = item.GetDisplayProperties();
            props.Type = MediaPlaybackType.Music;
            props.MusicProperties.Title = track.Title ?? track.FileName;
            props.MusicProperties.Artist = track.Artist ?? "";
            props.MusicProperties.AlbumTitle = track.Album ?? "";
            props.MusicProperties.Genres.Clear();
            props.MusicProperties.Genres.Add(
                $"{ExtendedGenreFiled.FileName}{Path.GetFileNameWithoutExtension(track.FileName)}");

            item.ApplyDisplayProperties(props);

            if (!string.IsNullOrEmpty(track.LocalAlbumArtPath))
            {
                _ = Task.Run(async () =>
                {
                    try
                    {
                        if (File.Exists(track.LocalAlbumArtPath))
                        {
                            // SMTC 使用原始封面，系统侧展示的也是原图
                            var storageFile = await StorageFile.GetFileFromPathAsync(track.LocalAlbumArtPath);
                            var thumbProps = item.GetDisplayProperties();
                            thumbProps.Thumbnail = RandomAccessStreamReference.CreateFromFile(storageFile);

                            _appUIThreadProvider.Execute(() =>
                            {
                                try
                                {
                                    item.ApplyDisplayProperties(thumbProps);
                                }
                                catch (Exception ex)
                                {
                                    _logger.LogDebug(ex, "Failed to apply album art to media display properties.");
                                }
                            });
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogDebug(ex, "Failed to load album art for media display properties.");
                    }
                });
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to update media display properties for {Title}.", track.Title);
        }
    }

    public void BeginQueueReorder()
    {
        _isQueueReordering = true;
        _queueReorderPlayingItem = _currentIndex >= 0 && _currentIndex < TrackPlayingQueue.Count
            ? TrackPlayingQueue[_currentIndex]
            : null;
    }

    public void EndQueueReorder()
    {
        if (!_isQueueReordering)
        {
            return;
        }

        _isQueueReordering = false;

        if (_queueReorderPlayingItem != null)
        {
            var newIndex = TrackPlayingQueue.IndexOf(_queueReorderPlayingItem);
            if (newIndex >= 0 && newIndex != _currentIndex)
            {
                _currentIndex = newIndex;
                PlaybackState.PlayQueueIndex = newIndex;
            }
            _queueReorderPlayingItem = null;
        }

        if (_settingsService.AppSettings.MusicGallerySettings.PlaybackOrder == PlaybackOrder.Shuffle)
        {
            GenerateShuffleOrder();
        }
    }

    private void TrackPlayingQueue_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        PlaybackState.PlayQueuePaths = [.. TrackPlayingQueue.Select(x => x.Track.Uri.ToDecodedAbsoluteUri())];

        // Item containers reorder the bound collection as a remove/insert pair; playback position is
        // recalculated from the playing item identity when the drag operation ends.
        if (_isQueueReordering)
        {
            return;
        }

        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                if (e.NewStartingIndex <= _currentIndex)
                {
                    _currentIndex += e.NewItems?.Count ?? 0;
                    PlaybackState.PlayQueueIndex = _currentIndex;
                }
                if (_settingsService.AppSettings.MusicGallerySettings.PlaybackOrder == PlaybackOrder.Shuffle)
                {
                    GenerateShuffleOrder();
                }
                break;

            case NotifyCollectionChangedAction.Move:
                {
                    var oldIndex = e.OldStartingIndex;
                    var newIndex = e.NewStartingIndex;
                    if (oldIndex == _currentIndex)
                    {
                        _currentIndex = newIndex;
                        PlaybackState.PlayQueueIndex = _currentIndex;
                    }
                    else if (oldIndex < _currentIndex && newIndex >= _currentIndex)
                    {
                        _currentIndex--;
                        PlaybackState.PlayQueueIndex = _currentIndex;
                    }
                    else if (oldIndex > _currentIndex && newIndex <= _currentIndex)
                    {
                        _currentIndex++;
                        PlaybackState.PlayQueueIndex = _currentIndex;
                    }
                    if (_settingsService.AppSettings.MusicGallerySettings.PlaybackOrder == PlaybackOrder.Shuffle)
                    {
                        GenerateShuffleOrder();
                    }
                    break;
                }

            case NotifyCollectionChangedAction.Remove:
                if (TrackPlayingQueue.Count == 0)
                {
                    PlayTrackAt(-1);
                    _shuffleOrder.Clear();
                    _shufflePointer = -1;
                    return;
                }

                var removedCount = e.OldItems?.Count ?? 0;
                var removedStart = e.OldStartingIndex;
                var removedEnd = removedStart + removedCount - 1;

                if (_currentIndex >= removedStart && _currentIndex <= removedEnd)
                {
                    var newIndex = Math.Clamp(removedStart, 0, TrackPlayingQueue.Count - 1);
                    PlayTrackAt(newIndex);
                }
                else if (_currentIndex > removedEnd)
                {
                    _currentIndex -= removedCount;
                    PlaybackState.PlayQueueIndex = _currentIndex;
                }

                if (_settingsService.AppSettings.MusicGallerySettings.PlaybackOrder == PlaybackOrder.Shuffle)
                {
                    GenerateShuffleOrder();
                }
                break;

            case NotifyCollectionChangedAction.Reset:
                if (TrackPlayingQueue.Count == 0)
                {
                    PlayTrackAt(-1);
                    _shuffleOrder.Clear();
                    _shufflePointer = -1;
                }
                else
                {
                    if (_settingsService.AppSettings.MusicGallerySettings.PlaybackOrder == PlaybackOrder.Shuffle)
                    {
                        GenerateShuffleOrder();
                    }
                }
                break;
        }
    }

    private MediaPlaybackItem CreatePlaybackItem(PlayQueueItem queueItem)
    {
        var track = queueItem.Track;
        var binder = new MediaBinder { Token = track.Uri };
        var source = MediaSource.CreateFromMediaBinder(binder);
        source.CustomProperties["QueueItem"] = queueItem;

        binder.Binding += (s, e) => Binder_Binding(s, e, source, queueItem);

        return new MediaPlaybackItem(source);
    }

    private async void Binder_Binding(MediaBinder sender, MediaBindingEventArgs args, MediaSource source, PlayQueueItem queueItem)
    {
        var deferral = args.GetDeferral();
        IUnifiedFileSystem? provider = null;
        Stream? sourceStream = null;
        try
        {
            if (IsSourceDisposed(source))
            {
                return;
            }

            (sourceStream, provider) = await OpenTrackStreamAsync(queueItem.Track);

            if (IsSourceDisposed(source))
            {
                sourceStream.Dispose();
                provider.Dispose();
                return;
            }

            var ras = sourceStream.AsRandomAccessStream();
            source.CustomProperties["Stream"] = sourceStream;
            source.CustomProperties["FileSystem"] = provider;
            source.CustomProperties["RandomAccessStream"] = ras;

            args.SetStream(ras, MimeUtility.GetMimeMapping(queueItem.Track.FileName));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to open the media stream for {Title} ({Uri}).", queueItem.Track.Title,
                queueItem.Track.Uri);
            if (source.CustomProperties.ContainsKey("Stream") == false)
            {
                sourceStream?.Dispose();
            }
            if (source.CustomProperties.ContainsKey("FileSystem") == false)
            {
                provider?.Dispose();
            }

            _appUIThreadProvider.Execute(() =>
            {
                _globalToastProvider.Show("MediaFileOpenFailed", ex.Message, MessageSeverity.Error);
            });
        }
        finally
        {
            deferral.Complete();
        }
    }

    private static bool IsSourceDisposed(MediaSource source) =>
        source.CustomProperties.TryGetValue("IsDisposed", out var value) && value is true;

    /// <summary>
    /// 通过媒体库打开音轨流；不可定位的远端流会先落到临时文件，保证 FFmpeg 与系统解码器都能正常定位。
    /// </summary>
    private async Task<(Stream Stream, IUnifiedFileSystem FileSystem)> OpenTrackStreamAsync(ExtendedTrack track)
    {
        var targetFolder = _settingsService.AppSettings.LocalMediaFolders.FirstOrDefault(f =>
            track.Uri.StartsWith(f.GetStandardUri().AbsoluteUri, StringComparison.OrdinalIgnoreCase));
        if (targetFolder == null)
        {
            throw new FileNotFoundException(null, track.Uri.ToDecodedAbsoluteUri());
        }

        var provider = targetFolder.CreateFileSystem();
        if (provider == null)
        {
            throw new IOException($"Failed to create file system for '{targetFolder.Name ?? targetFolder.UriPath}'.");
        }

        Stream? stream = null;
        var success = false;
        try
        {
            await provider.ConnectAsync();

            stream = await _fileSystemService.OpenFileAsync(provider, new FilesIndexItem { Uri = track.Uri });
            if (stream == null)
            {
                throw new FileNotFoundException(null, track.Uri);
            }

            if (!stream.CanSeek)
            {
                var tempFile = Path.Combine(Path.GetTempPath(), $"BetterLyrics_stream_{Guid.NewGuid():N}.tmp");
                var tempStream = new FileStream(tempFile, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 4096,
                    FileOptions.DeleteOnClose);
                try
                {
                    await stream.CopyToAsync(tempStream);
                }
                catch
                {
                    tempStream.Dispose();
                    throw;
                }

                tempStream.Position = 0;
                stream.Dispose();
                stream = tempStream;
            }

            success = true;
            return (stream, provider);
        }
        finally
        {
            if (!success)
            {
                stream?.Dispose();
                provider.Dispose();
            }
        }
    }

    /// <summary>
    /// 等待新音源打开后再释放的旧音源，避免与媒体播放器仍在关闭的原生管线竞争。
    /// </summary>
    private sealed record PendingPlaybackSource(MediaPlaybackItem Item, bool UsesFFmpeg,
        FFmpegPlaybackSource? FFmpegSource);

    /// <summary>
    /// 一次 FFmpeg 音源播放所需的全部资源，切歌/停止时统一释放。
    /// </summary>
    private sealed partial class FFmpegPlaybackSource(
        FFmpegMediaSource mediaSource,
        MediaPlaybackItem playbackItem,
        Stream stream,
        IUnifiedFileSystem fileSystem,
        IRandomAccessStream randomAccessStream) : IDisposable
    {
        public MediaPlaybackItem PlaybackItem { get; } = playbackItem;

        public void Dispose()
        {
            try
            {
                var source = PlaybackItem.Source;
                if (source != null)
                {
                    source.CustomProperties["IsDisposed"] = true;
                    source.Dispose();
                }
            }
            catch { }

            try { mediaSource.Dispose(); } catch { }
            try { randomAccessStream.Dispose(); } catch { }
            try { stream.Dispose(); } catch { }
            try { fileSystem.Dispose(); } catch { }
        }
    }
}