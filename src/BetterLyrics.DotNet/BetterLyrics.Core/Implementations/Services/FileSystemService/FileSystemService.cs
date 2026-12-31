using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Extensions;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Messages.MediaLibrary;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Entities;
using BetterLyrics.Core.Models.Settings;
using CommunityToolkit.Mvvm.Messaging;
using LiteDB;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using LyricsMetadataParser = BetterLyrics.Core.Helpers.Lyrics.MetadataParser.LyricsMetadataParser;

namespace BetterLyrics.Core.Implementations.Services.FileSystemService;

/// <summary>
/// Singleton Service
/// </summary>
public class FileSystemService : IFileSystemService,
    IRecipient<MediaFolderScanIntervalChangedMessage>,
    IRecipient<MediaFolderEnabledChangedMessage>,
    IRecipient<MediaFolderScanSubDirectoriesChangedMessage>
{
    private static readonly SemaphoreSlim _folderScanLock = new(1, 1);

    private readonly ConcurrentDictionary<string, CancellationTokenSource> _activeScanTokens = new();
    private readonly IAppUIThreadProvider _appUIThreadProvider;

    private readonly IDatabaseService _databaseService;

    private readonly ConcurrentDictionary<string, CancellationTokenSource> _folderTimerTokens = new();
    private readonly ILocalizationService _localizationService;
    private readonly ILogger<FileSystemService> _logger;
    private readonly ISettingsService _settingsService;

    public FileSystemService(
        ISettingsService settingsService,
        ILocalizationService localizationService,
        ILogger<FileSystemService> logger,
        IDatabaseService databaseService, IAppUIThreadProvider appUiThreadProvider)
    {
        _logger = logger;
        _localizationService = localizationService;
        _settingsService = settingsService;
        _databaseService = databaseService;
        _appUIThreadProvider = appUiThreadProvider;

        var col = _databaseService.FilesIndexDb.GetCollection<FilesIndexItem>("filesIndex");

        try
        {
            col.EnsureIndex(x => x.MediaFolderId);
            col.EnsureIndex(x => x.ParentUri);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "EnsureIndex failed for FilesIndexItem (MediaFolderId/ParentUri)");
        }

        // 主动扫描去重 Uri
        var duplicates = col.FindAll()
            .GroupBy(x => x.Uri)
            .Where(g => g.Count() > 1)
            .ToList();

        foreach (var group in duplicates)
        {
            var keepId = group.First().Id;
            var toDeleteIds = group.Where(x => x.Id != keepId).Select(x => new BsonValue(x.Id)).ToList();
            foreach (var id in toDeleteIds)
            {
                col.Delete(id);
            }
        }

        try
        {
            col.EnsureIndex(x => x.Uri, true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "EnsureIndex failed for FilesIndexItem (Uri)");
        }

        WeakReferenceMessenger.Default.RegisterAll(this);
    }

    private ILiteCollection<FilesIndexItem> GetCollection()
    {
        return _databaseService.FilesIndexDb.GetCollection<FilesIndexItem>("filesIndex");
    }

    public async Task<List<FilesIndexItem>> GetFilesAsync(IUnifiedFileSystem provider, FilesIndexItem? parentFolder,
        string configId, bool forceSync = false)
    {
        var cachedEntities = await SyncAsync(provider, parentFolder, configId, forceSync);

        return cachedEntities;
    }

    public Task UpdateMetadataAsync(FilesIndexItem entity)
    {
        var col = GetCollection();
        // To be safe, we fetch the item by Id or Uri, and update the whole object
        var dbItem = col.FindById(entity.Id);
        if (dbItem != null)
        {
            dbItem.Title = entity.Title;
            dbItem.Artists = entity.Artists;
            dbItem.Album = entity.Album;
            dbItem.Year = entity.Year;
            dbItem.Bitrate = entity.Bitrate;
            dbItem.SampleRate = entity.SampleRate;
            dbItem.BitDepth = entity.BitDepth;
            dbItem.Duration = entity.Duration;
            dbItem.AudioFormatName = entity.AudioFormatName;
            dbItem.AudioFormatShortName = entity.AudioFormatShortName;
            dbItem.Encoder = entity.Encoder;
            dbItem.EmbeddedLyrics = entity.EmbeddedLyrics;
            dbItem.LocalAlbumArtPath = entity.LocalAlbumArtPath;
            dbItem.IsMetadataParsed = true;

            col.Update(dbItem);
        }

        return Task.CompletedTask;
    }

    public async Task<Stream?> OpenFileAsync(IUnifiedFileSystem provider, FilesIndexItem entity)
    {
        return await provider.OpenReadAsync(entity);
    }

    public async Task DeleteCacheForMediaFolderAsync(MediaFolder folder)
    {
        _appUIThreadProvider.Execute(() =>
        {
            folder.IndexingProgress = 0;
            folder.StatusSeverity = MessageSeverity.Informational;
            folder.StatusText = _localizationService.GetLocalizedString("FileSystemServicePrepareToClean");
            folder.IsProcessing = true;
        });

        if (_folderTimerTokens.TryRemove(folder.Id, out var timerCts))
        {
            timerCts.Cancel();
            timerCts.Dispose();
            _logger.LogInformation("DeleteCacheForMediaFolderAsync: {}", "cts.Dispose();");
        }

        if (_activeScanTokens.TryGetValue(folder.Id, out var activeScanCts))
        {
            activeScanCts.Cancel();
        }

        try
        {
            await _folderScanLock.WaitAsync();

            try
            {
                _appUIThreadProvider.Execute(() =>
                {
                    folder.StatusText =
                        _localizationService.GetLocalizedString("FileSystemServiceCleaningCache");
                });

                var col = GetCollection();
                col.DeleteMany(x => x.MediaFolderId == folder.Id);
                _databaseService.FilesIndexDb.Rebuild();

                _logger.LogInformation("Cleared file index cache for media folder \"{Folder}\".", folder.Name);
            }
            finally
            {
                _folderScanLock.Release();
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "DeleteCacheForMediaFolderAsync");
        }
        finally
        {
            _appUIThreadProvider.Execute(() =>
            {
                folder.IsProcessing = false;
                folder.LastSyncTime = null;
            });
        }
    }

    public async Task ScanMediaFolderAsync(MediaFolder folder, bool forceSync = false,
        CancellationToken token = default)
    {
        if (folder == null || !folder.IsEnabled)
        {
            return;
        }

        using var scanCts = CancellationTokenSource.CreateLinkedTokenSource(token);
        _activeScanTokens[folder.Id] = scanCts;

        _logger.LogDebug("Scanning media folder \"{Folder}\" at {Path}.", folder.Name, folder.UriPath);

        _appUIThreadProvider.Execute(() =>
        {
            folder.StatusSeverity = MessageSeverity.Informational;
            folder.IsProcessing = true;
            folder.IndexingProgress = 0;
            folder.StatusText = _localizationService.GetLocalizedString("FileSystemServiceWaitingForScan");
        });

        var lockAcquired = false;
        try
        {
            await _folderScanLock.WaitAsync(scanCts.Token);
            lockAcquired = true;

            _appUIThreadProvider.Execute(() =>
                folder.StatusText = _localizationService.GetLocalizedString("FileSystemServiceConnecting"));

            using var fs = folder.CreateFileSystem();
            if (fs == null || !await fs.ConnectAsync())
            {
                _logger.LogWarning("Failed to connect to media folder \"{Folder}\" at {Path}.", folder.Name,
                    folder.UriPath);
                _appUIThreadProvider.Execute(() =>
                {
                    folder.StatusSeverity = MessageSeverity.Error;
                    folder.StatusText = _localizationService.GetLocalizedString("FileSystemServiceConnectFailed");
                });
                return;
            }

            _appUIThreadProvider.Execute(() =>
                folder.StatusText = _localizationService.GetLocalizedString("FileSystemServiceFetchingFileList"));

            var filesToProcess = new List<FilesIndexItem>();
            var foldersToScan = new Queue<FilesIndexItem?>();
            foldersToScan.Enqueue(null); // 根目录

            while (foldersToScan.Count > 0)
            {
                if (scanCts.Token.IsCancellationRequested)
                {
                    return;
                }

                var currentParent = foldersToScan.Dequeue();
                var items = await GetFilesAsync(fs, currentParent, folder.Id, forceSync);

                foreach (var item in items)
                {
                    if (item.IsDirectory)
                    {
                        if (folder.ScanSubDirectories)
                        {
                            // 检查当前目录是否已经被配置为另外一个独立的媒体库
                            // 如果是，则跳过扫描，让那个独立的媒体库自己负责，避免重复扫描和配置冲突
                            var isConfiguredSeparately = _settingsService.AppSettings.LocalMediaFolders
                                .Any(x => x.Id != folder.Id && x.UriString.TrimEnd('/').Equals(item.Uri.TrimEnd('/'), StringComparison.OrdinalIgnoreCase));

                            if (!isConfiguredSeparately)
                            {
                                foldersToScan.Enqueue(item);
                            }
                        }
                    }
                    else
                    {
                        var ext = Path.GetExtension(item.FileName).ToLower();
                        if (FileHelper.AllSupportedExtensions.Contains(ext))
                        {
                            filesToProcess.Add(item);
                        }
                    }
                }
            }

            var total = filesToProcess.Count;
            var current = 0;

            foreach (var item in filesToProcess)
            {
                if (scanCts.Token.IsCancellationRequested)
                {
                    return;
                }

                current++;

                if (current % 10 == 0 || current == total)
                {
                    var progress = (double)current / total * 100;
                    _appUIThreadProvider.Execute(() =>
                    {
                        folder.IndexingProgress = progress;
                        folder.StatusText =
                            $"{_localizationService.GetLocalizedString("FileSystemServiceParsing")} {current}/{total}";
                    });
                }

                if (item.IsMetadataParsed)
                {
                    if (string.IsNullOrEmpty(item.LocalAlbumArtPath) || File.Exists(item.LocalAlbumArtPath))
                    {
                        continue;
                    }

                    _logger.LogInformation("Album art cache for \"{File}\" is missing, re-parsing metadata.",
                        item.FileName);

                    item.LocalAlbumArtPath = null;
                    item.IsMetadataParsed = false;
                }

                var ext = Path.GetExtension(item.FileName).ToLower();

                try
                {
                    if (FileHelper.MusicExtensions.Contains(ext))
                    {
                        using var originalStream = await OpenFileAsync(fs, item);
                        if (originalStream == null)
                        {
                            continue;
                        }

                        ExtendedTrack track;
                        if (originalStream.CanSeek)
                        {
                            track = new ExtendedTrack(item, originalStream);
                        }
                        else
                        {
                            // 针对不支持 Seek 的流，仅读取前 3MB 以避免下载整个庞大的音频文件
                            using var memStream = new MemoryStream();
                            var buffer = new byte[81920];
                            long maxBytesToRead = 3 * 1024 * 1024; // 3MB
                            long totalRead = 0;
                            int bytesRead;

                            while (totalRead < maxBytesToRead && (bytesRead = await originalStream.ReadAsync(buffer, 0, (int)Math.Min(buffer.Length, maxBytesToRead - totalRead), scanCts.Token)) > 0)
                            {
                                await memStream.WriteAsync(buffer.AsMemory(0, bytesRead), scanCts.Token);
                                totalRead += bytesRead;
                            }

                            memStream.Position = 0;
                            track = new ExtendedTrack(item, memStream);
                        }

                        if (track.Duration > 0)
                        {
                            var artPath = await SaveAlbumArtToDiskAsync(track);

                            item.Title = track.Title;
                            item.Artists = track.Artist;
                            item.Album = track.Album;

                            if (string.IsNullOrEmpty(item.Title) || string.IsNullOrEmpty(item.Artists))
                            {
                                var fileNameWithoutExt = Path.GetFileNameWithoutExtension(item.FileName);
                                var pattern = folder.LocalMusicFilePattern;
                                var parsed = MediaFileNamePatternParser.Parse(fileNameWithoutExt, pattern);

                                if (!string.IsNullOrEmpty(parsed.Title))
                                {
                                    item.Title = parsed.Title;
                                }

                                if (!string.IsNullOrEmpty(parsed.Artist))
                                {
                                    item.Artists = parsed.Artist;
                                }

                                if (!string.IsNullOrEmpty(parsed.Album))
                                {
                                    item.Album = parsed.Album;
                                }
                            }

                            item.Year = track.Year;
                            item.Genre = track.Genre;
                            item.TrackNumber = track.TrackNumber;
                            item.DiscNumber = track.DiscNumber;
                            item.Bitrate = track.Bitrate;
                            item.SampleRate = track.SampleRate;
                            item.BitDepth = track.BitDepth;
                            item.Duration = track.Duration;
                            item.AudioFormatName = track.AudioFormatName;
                            item.AudioFormatShortName = track.AudioFormatShortName;
                            item.Encoder = track.Encoder;
                            item.EmbeddedLyrics = track.RawLyrics;
                            item.LocalAlbumArtPath = artPath;
                            item.IsMetadataParsed = true;
                        }
                    }
                    else if (FileHelper.LyricExtensions.Contains(ext))
                    {
                        using var stream = await OpenFileAsync(fs, item);
                        if (stream != null)
                        {
                            using (var reader = new StreamReader(stream))
                            {
                                var content = await reader.ReadToEndAsync(token);
                                item.EmbeddedLyrics = content;

                                var metadata = LyricsMetadataParser.Parse(content, ext);

                                var title = metadata.Title;
                                var artists = metadata.Artist;
                                var album = metadata.Album;

                                if (string.IsNullOrEmpty(title) || string.IsNullOrEmpty(artists))
                                {
                                    var fileNameWithoutExt = Path.GetFileNameWithoutExtension(item.FileName);
                                    var pattern = folder.LocalLyricsFilePattern;
                                    var parsed = MediaFileNamePatternParser.Parse(fileNameWithoutExt, pattern);

                                    if (!string.IsNullOrEmpty(parsed.Title))
                                    {
                                        title = parsed.Title;
                                    }

                                    if (!string.IsNullOrEmpty(parsed.Artist))
                                    {
                                        artists = parsed.Artist;
                                    }

                                    if (!string.IsNullOrEmpty(parsed.Album))
                                    {
                                        album = parsed.Album;
                                    }
                                }

                                item.Title = title;
                                item.Artists = artists;
                                item.Album = album;
                                item.Duration = (int)metadata.TotalSeconds;
                            }

                            item.IsMetadataParsed = true;
                        }
                    }

                    if (item.IsMetadataParsed)
                    {
                        await UpdateMetadataAsync(item);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to parse metadata for \"{File}\" in folder \"{Folder}\".",
                        item.FileName, folder.Name);
                }
            }

            _appUIThreadProvider.Execute(() =>
            {
                folder.StatusSeverity = MessageSeverity.Success;
                folder.StatusText = _localizationService.GetLocalizedString("FileSystemServiceReady");
                folder.LastSyncTime = DateTime.Now;
            });

            _logger.LogInformation("Media folder \"{Folder}\" scanned. Files processed: {FileCount}.",
                folder.Name, total);
        }
        catch (OperationCanceledException)
        {
            _logger.LogDebug("Scanning media folder \"{Folder}\" was cancelled.", folder.Name);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to scan media folder \"{Folder}\" at {Path}.", folder.Name,
                folder.UriPath);
            _appUIThreadProvider.Execute(() =>
            {
                folder.StatusText = ex.Message;
                folder.StatusSeverity = MessageSeverity.Error;
            });
        }
        finally
        {
            if (lockAcquired)
            {
                _folderScanLock.Release();
            }

            _activeScanTokens.TryRemove(folder.Id, out _);

            _appUIThreadProvider.Execute(() =>
            {
                folder.IsProcessing = false;
                folder.IndexingProgress = 0;
            });
        }
    }

    public Task<List<FilesIndexItem>> GetParsedFilesAsync()
    {
        var col = GetCollection();
        var list = col.Find(x => x.IsMetadataParsed).ToList();
        return Task.FromResult(list);
    }

    public Task<List<FilesIndexItem>> GetParsedFilesAsync(IEnumerable<string> enabledConfigIds,
        CancellationToken token = default)
    {
        if (enabledConfigIds == null || !enabledConfigIds.Any())
        {
            return Task.FromResult(new List<FilesIndexItem>());
        }

        var idList = enabledConfigIds.ToList();
        var col = GetCollection();

        var list = col.Find(x => x.IsMetadataParsed && idList.Contains(x.MediaFolderId)).ToList();

        return Task.FromResult(list);
    }

    public void StartAllFolderTimers()
    {
        foreach (var folder in _settingsService.AppSettings.LocalMediaFolders)
        {
            if (folder.IsEnabled)
            {
                UpdateFolderTimer(folder);
            }
        }
    }

    public void Receive(MediaFolderScanIntervalChangedMessage message)
    {
        UpdateFolderTimer(message.Folder);
    }

    public void Receive(MediaFolderEnabledChangedMessage message)
    {
        UpdateFolderTimer(message.Folder);
    }

    public void Receive(MediaFolderScanSubDirectoriesChangedMessage message)
    {
        foreach (var folder in _settingsService.AppSettings.LocalMediaFolders)
        {
            _ = Task.Run(async () => await ScanMediaFolderAsync(folder));
        }
    }

    private async Task<List<FilesIndexItem>> SyncAsync(IUnifiedFileSystem provider, FilesIndexItem? parentFolder,
        string configId, bool forceSync = false)
    {
        List<FilesIndexItem> remoteItems;
        try
        {
            remoteItems = await provider.GetFilesAsync(parentFolder);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to fetch the remote file list for media folder {FolderId}.", configId);
            return [];
        }

        if (remoteItems == null)
        {
            return [];
        }

        var targetParentUri = "";
        if (remoteItems.Count > 0)
        {
            targetParentUri = remoteItems[0].ParentUri ?? "";
        }
        else if (parentFolder != null)
        {
            targetParentUri = parentFolder.Uri;
        }
        else
        {
            return [];
        }

        try
        {
            var col = GetCollection();

            var dbItems = col.Find(x => x.MediaFolderId == configId && x.ParentUri == targetParentUri).ToList();

            var remoteDistinct = remoteItems
                .GroupBy(x => x.Uri)
                .Select(g => g.First())
                .ToList();

            var remoteUris = new HashSet<string>();
            foreach (var remote in remoteDistinct)
            {
                remoteUris.Add(remote.Uri);
            }

            var globalDbItems = col.Find(LiteDB.Query.In(nameof(FilesIndexItem.Uri), remoteUris.Select(u => new LiteDB.BsonValue(u)))).ToList();
            var dbMap = globalDbItems.ToDictionary(x => x.Uri, x => x);

            foreach (var remote in remoteDistinct)
            {
                if (dbMap.TryGetValue(remote.Uri, out var existing))
                {
                    bool lastModifiedTimeChanged = existing.LastModified != remote.LastModified;
                    if (existing.LastModified.HasValue && remote.LastModified.HasValue)
                    {
                        lastModifiedTimeChanged = Math.Abs((existing.LastModified.Value - remote.LastModified.Value).TotalSeconds) > 1;
                    }

                    bool createTimeChanged = existing.DateCreated != remote.DateCreated;
                    if (existing.DateCreated.HasValue && remote.DateCreated.HasValue)
                    {
                        createTimeChanged = Math.Abs((existing.DateCreated.Value - remote.DateCreated.Value).TotalSeconds) > 1;
                    }

                    bool folderOwnershipChanged = existing.MediaFolderId != configId;

                    var isChanged = existing.FileSize != remote.FileSize ||
                        createTimeChanged ||
                        lastModifiedTimeChanged ||
                        folderOwnershipChanged ||
                        forceSync;

                    if (isChanged)
                    {
                        existing.MediaFolderId = configId;
                        existing.ParentUri = targetParentUri;
                        existing.FileSize = remote.FileSize;
                        existing.LastModified = remote.LastModified;
                        existing.DateCreated = remote.DateCreated;

                        // 当文件发生改变、强制同步，或归属的媒体库发生改变（可能需要应用新的匹配规则）时，重置解析状态
                        if (existing.FileSize != remote.FileSize || createTimeChanged || lastModifiedTimeChanged || forceSync || folderOwnershipChanged)
                        {
                            existing.IsMetadataParsed = false;
                        }

                        col.Update(existing);
                    }
                }
                else
                {
                    col.Insert(remote);
                }
            }

            foreach (var dbItem in dbItems)
            {
                if (!remoteUris.Contains(dbItem.Uri))
                {
                    col.Delete(dbItem.Id);
                }
            }

            var finalItems = col.Find(x => x.MediaFolderId == configId && x.ParentUri == targetParentUri).ToList();

            FolderUpdated?.Invoke(this, targetParentUri);

            return finalItems;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to synchronize file index for media folder {FolderId}.", configId);
            return [];
        }
    }

    private void UpdateFolderTimer(MediaFolder folder)
    {
        if (_folderTimerTokens.TryRemove(folder.Id, out var oldCts))
        {
            oldCts.Cancel();
            oldCts.Dispose();
        }

        if (!folder.IsEnabled || folder.ScanInterval == AutoScanInterval.Disabled)
        {
            return;
        }

        var newCts = new CancellationTokenSource();
        _folderTimerTokens[folder.Id] = newCts;

        var period = folder.ScanInterval switch
        {
            AutoScanInterval.Every15Minutes => TimeSpan.FromMinutes(15),
            AutoScanInterval.EveryHour => TimeSpan.FromHours(1),
            AutoScanInterval.Every6Hours => TimeSpan.FromHours(6),
            AutoScanInterval.Daily => TimeSpan.FromDays(1),
            _ => TimeSpan.FromHours(1)
        };

        _ = Task.Run(async () =>
        {
            try
            {
                using var timer = new PeriodicTimer(period);

                while (await timer.WaitForNextTickAsync(newCts.Token))
                {
                    await ScanMediaFolderAsync(folder, token: newCts.Token);
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Periodic scan timer failed for media folder \"{Folder}\".", folder.Name);
            }
        }, newCts.Token);
    }

    public event EventHandler<string>? FolderUpdated;

    private async Task<string?> SaveAlbumArtToDiskAsync(ExtendedTrack track)
    {
        var picData = track.AlbumArtByteArray;
        if (picData == null || picData.Length == 0)
        {
            return null;
        }

        try
        {
            var hash = ComputeHashForBytes(picData);
            var safeName = hash + ".jpg";

            var localPath = Path.Combine(PathHelper.LocalAlbumArtCacheDirectory, safeName);

            if (File.Exists(localPath))
            {
                return localPath;
            }

            await File.WriteAllBytesAsync(localPath, picData);

            return localPath;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to save album art to disk for track \"{Title}\".", track.Title);
            return null;
        }
    }

    private string ComputeHashForBytes(byte[] data)
    {
        using (var md5 = MD5.Create())
        {
            var hashBytes = md5.ComputeHash(data);
            return BitConverter.ToString(hashBytes).Replace("-", "").ToLowerInvariant();
        }
    }
}
