using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Extensions;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Settings;
using System.Collections.ObjectModel;
using System.Net;

namespace BetterLyrics.Core.ViewModels.MusicGalleryPageViewModel;

public partial class MusicGalleryPageViewModel
{
    public void CancelRefreshSongs()
    {
    }

    public void RefreshSongs(bool recoverPlaybackPosition = false, bool allowAutoPlay = false)
    {
        _ = _refreshSongsDebouncer.RunAsync(() =>
        {
            _ = Task.Run(async () =>
            {
                var enabledFolderIds = _settingsService.AppSettings.LocalMediaFolders
                    .Where(f => f.IsEnabled)
                    .Select(f => f.Id)
                    .ToList();
                var cachedFiles = await _fileSystemService.GetParsedFilesAsync(enabledFolderIds);
                cachedFiles = cachedFiles.Where(x =>
                    FileHelper.MusicExtensions.Contains(Path.GetExtension(x.FileName).ToLower())).ToList();

                var newTrackList = cachedFiles
                    .Select(x => new ExtendedTrack(x))
                    .ToList();
                var sourceDict = newTrackList.DistinctBy(s => s.Uri).ToDictionary(s => s.Uri, s => s);

                var savedPaths = _playbackStateService.CurrentState.PlayQueuePaths;
                var playQueue = savedPaths
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(x =>
                    {
                        if (sourceDict.TryGetValue(x, out var directFound))
                        {
                            return new PlayQueueItem(directFound);
                        }

                        try
                        {
                            var encodedUri = new Uri(x).AbsoluteUri;
                            if (sourceDict.TryGetValue(encodedUri, out var found))
                            {
                                return new PlayQueueItem(found);
                            }
                        }
                        catch { }
                        return null;
                    })
                    .Where(x => x != null)
                    .ToList();

                _appUIThreadProvider.Execute(async () =>
                {
                    _allTracks = newTrackList;

                    // 更新文件夹树
                    RefreshTreeView();

                    // 应用过滤器
                    ApplyPlaylist();
                    ApplySongSearchQuery();

                    IsLocalMediaNotFound = !_filteredTracks.Any();

                    ApplySongOrderType();

                    var shouldAutoPlay = (allowAutoPlay || _shouldAutoPlayOnSongsLoaded) && !_gsmtcService.IsExternalSourceActive;
                    _shouldAutoPlayOnSongsLoaded = false;

                    await SMTCService.UpdatePlaybackListAsync(playQueue, recoverPlaybackPosition, shouldAutoPlay);
                });
            });
        });
    }

    public void ApplyPlaylist()
    {
        CurrentView = MusicLibraryViewType.Songs;
        _m3uEntries = null;
        _m3uPath = null;
        IsPlaylistOrderMode = false;

        if (SelectedSongsTabInfo?.FilterValue == string.Empty)
        {
            _middleTracks = _allTracks;
        }
        else if (SelectedSongsTabInfo != null)
        {
            if (SelectedSongsTabInfo.FilterProperty == CommonSongProperty.M3UFilePath)
            {
                if (SelectedSongsTabInfo.FilterValue is string path)
                {
                    if (File.Exists(path))
                    {
                        try
                        {
                            _m3uEntries = M3uPlaylistFile.Read(path);
                            _m3uPath = path;
                            _middleTracks = M3uPlaylistFile.GetTracks(_m3uEntries, _allTracks);
                            if (SongOrderType != CommonSongProperty.PlaylistOrder)
                            {
                                _lastSongOrderType = SongOrderType;
                                _lastIsSortDescending = IsSortDescending;
                            }
                            IsPlaylistOrderMode = true;
                            SongOrderType = CommonSongProperty.PlaylistOrder;
                        }
                        catch (Exception)
                        {
                            _middleTracks = [];
                            _globalToastProvider.Show("PlaylistViewFailed", path, MessageSeverity.Error);
                        }
                    }
                    else
                    {
                        _middleTracks = [];
                        _globalToastProvider.Show("PlaylistViewFailed", path, MessageSeverity.Error);
                    }
                }
            }
            else
            {
                _middleTracks = _allTracks.Where(t =>
                {
                    var propValue = GetTrackPropertyValue(t, SelectedSongsTabInfo.FilterProperty);
                    return string.Equals(propValue, SelectedSongsTabInfo.FilterValue?.ToString(), StringComparison.OrdinalIgnoreCase);
                }).ToList();
            }
        }

        ApplySongSearchQuery();
        IsLocalMediaNotFound = !_filteredTracks.Any();
        ApplySongOrderType();
        RestoreLastSortIfNeeded();
    }

    public void ApplySongSearchQuery()
    {
        if (string.IsNullOrWhiteSpace(SongSearchQuery))
        {
            _filteredTracks = _middleTracks;
        }
        else
        {
            _filteredTracks = _middleTracks.Where(t =>
                t.Title.Contains(SongSearchQuery, StringComparison.OrdinalIgnoreCase) ||
                (t.Artist ?? string.Empty).Contains(SongSearchQuery, StringComparison.OrdinalIgnoreCase) ||
                (t.Album ?? string.Empty).Contains(SongSearchQuery, StringComparison.OrdinalIgnoreCase) ||
                t.FileName.Contains(SongSearchQuery, StringComparison.OrdinalIgnoreCase) ||
                t.ParentFolderPath.Contains(SongSearchQuery, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        FilteredTracksCount = _filteredTracks.Count;
    }

    private void ApplySongOrderType()
    {
        if (IsPlaylistOrderMode)
        {
            // Local playlists keep the order stored in the m3u file instead of being grouped and sorted.
            PlaylistOrderTracks = new ObservableCollection<ExtendedTrack>(_filteredTracks);
            _sortedTracks = _filteredTracks.ToList();
            GroupedTracks = [];
        }
        else
        {
            GroupedTracks = _filteredTracks.GetGroupedBy(
                t => LanguageHelper.GetOrderChar(GetTrackSortValue(t, SongOrderType)),
                o => GetTrackDisplayValue((ExtendedTrack)o, SongOrderType),
                IsSortDescending
            );

            _sortedTracks = GroupedTracks.SelectMany(x => x.Cast<ExtendedTrack>()).ToList();
        }

        ApplyAlbumsAndArtists();

        if (CurrentView == MusicLibraryViewType.AlbumDetail && SelectedAlbum != null)
        {
            DetailTracks = new ObservableCollection<ExtendedTrack>(_sortedTracks.Where(t => (t.Album ?? string.Empty).Equals(SelectedAlbum.Title, StringComparison.OrdinalIgnoreCase)));
        }
        else if (CurrentView == MusicLibraryViewType.ArtistDetail && SelectedArtist != null)
        {
            DetailTracks = new ObservableCollection<ExtendedTrack>(_sortedTracks.Where(t => (t.Artist ?? string.Empty).Equals(SelectedArtist.Name, StringComparison.OrdinalIgnoreCase)));
        }
    }

    private void ApplyAlbumsAndArtists()
    {
        var albumsQuery = _filteredTracks
            .GroupBy(t => t.Album)
            .Where(g => !string.IsNullOrWhiteSpace(g.Key))
            .Select(g => new
            {
                Album = new AlbumModel
                {
                    Title = g.Key ?? string.Empty,
                    LocalAlbumArtPath = g.FirstOrDefault(t => !string.IsNullOrEmpty(t.LocalAlbumArtPath))?.LocalAlbumArtPath ?? g.First().LocalAlbumArtPath,
                    SongCount = g.Count()
                },
                FirstTrack = g.First()
            });

        albumsQuery = albumsQuery.OrderBy(a => a.Album.Title);
        var albumsList = albumsQuery.Select(a => a.Album).ToList();
        Albums = new ObservableCollection<AlbumModel>(albumsList);
        GroupedAlbums = albumsList.GetGroupedBy(
            a => LanguageHelper.GetOrderChar(a.Title),
            o => ((AlbumModel)o).Title
        );

        var artistsQuery = _filteredTracks
            .GroupBy(t => t.Artist)
            .Where(g => !string.IsNullOrWhiteSpace(g.Key))
            .Select(g => new
            {
                Artist = new ArtistModel
                {
                    Name = g.Key ?? string.Empty,
                },
                FirstTrack = g.First()
            });

        artistsQuery = artistsQuery.OrderBy(a => a.Artist.Name);
        var artistsList = artistsQuery.Select(a => a.Artist).ToList();
        Artists = new ObservableCollection<ArtistModel>(artistsList);
        GroupedArtists = artistsList.GetGroupedBy(
            a => LanguageHelper.GetOrderChar(a.Name),
            o => ((ArtistModel)o).Name
        );
    }

    private void RefreshTreeView()
    {
        var roots = FolderTreeBuilder.Build(_allTracks, AppSettings.LocalMediaFolders.ToList());

        FolderRoots.Clear();
        foreach (var r in roots)
        {
            FolderRoots.Add(r);
        }
    }

    public void SelectFolder(FolderNode? folder)
    {
        if (folder == null)
        {
            return;
        }

        if (_allTracks == null)
        {
            return;
        }

        CurrentView = MusicLibraryViewType.Songs;
        _m3uEntries = null;
        _m3uPath = null;
        IsPlaylistOrderMode = false;

        var baseUri = folder.FolderPath;
        if (!baseUri.EndsWith("/"))
        {
            baseUri += "/";
        }

        var decodedBaseUri = WebUtility.UrlDecode(baseUri);

        _middleTracks = _allTracks.Where(track =>
        {
            if (track.MediaFolderId != folder.MediaFolderId)
            {
                return false;
            }

            var decodedTrackUri = WebUtility.UrlDecode(track.Uri);

            if (!decodedTrackUri.StartsWith(decodedBaseUri, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var relativePart = decodedTrackUri.Substring(decodedBaseUri.Length);

            return !relativePart.Contains('/');
        }).ToList();

        ApplySongSearchQuery();
        IsLocalMediaNotFound = !_filteredTracks.Any();
        ApplySongOrderType();
        RestoreLastSortIfNeeded();
    }

    public void AddToPlaylists(SongsTabInfo playlist)
    {
        var starredPlaylists = AppSettings.StarredPlaylists;
        var found = starredPlaylists.FirstOrDefault(x =>
            x.FilterProperty == playlist.FilterProperty && x.FilterValue == playlist.FilterValue);
        if (found == null)
        {
            starredPlaylists.Add(playlist);
            SelectedSongsTabInfoIndex = starredPlaylists.Count - 1;
        }
        else
        {
            SelectedSongsTabInfoIndex = starredPlaylists.IndexOf(found);
        }

        ApplyPlaylist();
    }

    partial void OnSongOrderTypeChanged(CommonSongProperty value)
    {
        ApplySongOrderType();
        IsLocalMediaNotFound = !_filteredTracks.Any();
    }

    partial void OnIsPlaylistOrderModeChanged(bool value) =>
        OnPropertyChanged(nameof(IsPlaylistReorderEnabled));

    private void RestoreLastSortIfNeeded()
    {
        if (IsPlaylistOrderMode)
        {
            return;
        }

        if (SongOrderType != CommonSongProperty.PlaylistOrder)
        {
            return;
        }

        IsSortDescending = _lastIsSortDescending;
        SongOrderType = _lastSongOrderType;
    }

    partial void OnSongListViewSelectionModeChanged(AppListViewSelectionMode value) =>
        OnPropertyChanged(nameof(IsPlaylistReorderEnabled));

    partial void OnSongSearchQueryChanged(string value)
    {
        OnPropertyChanged(nameof(IsPlaylistReorderEnabled));
        ApplySongSearchQuery();
        IsLocalMediaNotFound = !_filteredTracks.Any();
        ApplySongOrderType();
    }

    /// <summary>
    /// Persists the order of <see cref="PlaylistOrderTracks"/> to the m3u file after a drag reorder.
    /// </summary>
    public void CommitPlaylistOrder()
    {
        if (!IsPlaylistReorderEnabled || _m3uEntries == null || _m3uPath == null)
        {
            return;
        }

        if (PlaylistOrderTracks.Count == 0)
        {
            return;
        }

        var orderedTracks = PlaylistOrderTracks.ToList();
        _middleTracks = orderedTracks;
        _filteredTracks = orderedTracks;
        _sortedTracks = orderedTracks.ToList();
        FilteredTracksCount = orderedTracks.Count;

        var entries = _m3uEntries;
        var playlistPath = _m3uPath;
        _ = Task.Run(() =>
        {
            try
            {
                if (!M3uPlaylistFile.Reorder(orderedTracks, entries))
                {
                    throw new InvalidOperationException("Playlist order does not match the playlist entries.");
                }

                M3uPlaylistFile.Write(playlistPath, entries);
            }
            catch (Exception)
            {
                _globalToastProvider.Show("PlaylistOrderSaveFailed", playlistPath, MessageSeverity.Error);
                _appUIThreadProvider.Execute(ApplyPlaylist);
            }
        });
    }

    private void AddFileToStarredPlaylists(string fileName, string filePath)
    {
        AppSettings.StarredPlaylists.Add(new SongsTabInfo
        {
            FilterProperty = CommonSongProperty.M3UFilePath,
            FilterValue = filePath,
            Icon = nameof(FluentIcons.Common.Symbol.ReadingList),
            Name = fileName
        });
    }

    private static string? GetTrackPropertyValue(ExtendedTrack track, CommonSongProperty property) => property switch
    {
        CommonSongProperty.Title => track.Title,
        CommonSongProperty.Album => track.Album,
        CommonSongProperty.Artist => track.Artist,
        CommonSongProperty.Folder => track.ParentFolderPath,
        _ => string.Empty
    };

    private static string? GetTrackSortValue(ExtendedTrack track, CommonSongProperty property) => property switch
    {
        CommonSongProperty.Title => track.Title,
        CommonSongProperty.Artist => track.Artist,
        CommonSongProperty.Album => track.Album,
        CommonSongProperty.Folder => track.ParentFolderName,
        CommonSongProperty.Genre => track.Genre,
        CommonSongProperty.Year => track.Year.ToString(),
        CommonSongProperty.TrackNumber => track.TrackNumber.ToString(),
        CommonSongProperty.Bitrate => track.Bitrate.ToString(),
        CommonSongProperty.SampleRate => track.SampleRate.ToString(),
        CommonSongProperty.AudioFormat => track.AudioFormatShortName,
        CommonSongProperty.FileSize => track.FileSize.ToString(),
        CommonSongProperty.DateCreated => track.DateCreated?.ToString(),
        CommonSongProperty.DateModified => track.DateModified?.ToString(),
        CommonSongProperty.Duration => track.Duration.ToString(),
        _ => track.Title
    };

    private static object? GetTrackDisplayValue(ExtendedTrack track, CommonSongProperty property) => property switch
    {
        CommonSongProperty.Title => track.Title,
        CommonSongProperty.Artist => track.Artist,
        CommonSongProperty.Album => track.Album,
        CommonSongProperty.Folder => track.ParentFolderName,
        CommonSongProperty.Genre => track.Genre,
        CommonSongProperty.Year => track.Year,
        CommonSongProperty.TrackNumber => track.TrackNumber,
        CommonSongProperty.Bitrate => track.Bitrate,
        CommonSongProperty.SampleRate => track.SampleRate,
        CommonSongProperty.AudioFormat => track.AudioFormatShortName,
        CommonSongProperty.FileSize => track.FileSize,
        CommonSongProperty.DateCreated => track.DateCreated,
        CommonSongProperty.DateModified => track.DateModified,
        CommonSongProperty.Duration => track.Duration,
        _ => track.Title
    };
}
