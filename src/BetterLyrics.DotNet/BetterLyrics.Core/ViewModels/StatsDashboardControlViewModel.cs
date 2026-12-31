using BetterLyrics.Core.Collections;
using BetterLyrics.Core.Constants;
using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Extensions;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Interfaces.ViewModels;
using BetterLyrics.Core.Messages.Playback;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Entities;
using BetterLyrics.Core.Models.Settings;
using BetterLyrics.Core.Models.Stats;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;

namespace BetterLyrics.Core.ViewModels;

/// <summary>
/// Transient ViewModel
/// </summary>
public partial class StatsDashboardControlViewModel : ObservableRecipient, ITransientViewModel,
    IRecipient<CurrentSongInfoChangedMessage>,
    IRecipient<SongScrobbledMessage>
{
    private readonly IAlbumArtSearchService _albumArtSearchService;
    private readonly IArtistImageService _artistImageService;
    private readonly ISettingsService _settingsService;
    private readonly ILastFmService _lastFmService;

    private readonly Debouncer _debouncer = new();
    private readonly ILocalizationService _localizationService;

    private readonly string _localizedTimesValue;
    private readonly string _streakSummaryFormat;
    private readonly string _mostActiveDaySummaryFormat;
    private readonly string _totalPlaysSummaryFormat;
    private readonly ILogger<StatsDashboardControlViewModel> _logger;
    private readonly IPlayHistoryService _playHistoryService;
    private readonly IProgramProvider _programProvider;
    private readonly IAppUIThreadProvider _appUIThreadProvider;

    [ObservableProperty] public partial IGsmtcService GSMTCService { get; set; }

    [ObservableProperty] public partial bool IsLoading { get; set; } = false;

    // 时间筛选
    [ObservableProperty] public partial StatsRange SelectedTimeRange { get; set; } = StatsRange.Today;
    [ObservableProperty] public partial bool IsCustomRangeSelected { get; set; } = false;
    [ObservableProperty] public partial DateTimeOffset? CustomStartDate { get; set; } = DateTime.Now;
    [ObservableProperty] public partial DateTimeOffset? CustomEndDate { get; set; } = DateTime.Now;
    [ObservableProperty] public partial TimeSpan CustomStartTime { get; set; } = TimeSpan.Zero;
    [ObservableProperty] public partial TimeSpan CustomEndTime { get; set; } = TimeSpan.Zero;

    // 顶部基础数据
    [ObservableProperty] public partial TimeSpan TotalDuration { get; set; }
    [ObservableProperty] public partial int TotalTracksPlayed { get; set; }
    [ObservableProperty] public partial string TopPlayerName { get; set; } = "N/A";
    [ObservableProperty] public partial string TopPlayerId { get; set; } = "";

    // GitHub 热度图
    [ObservableProperty] public partial ObservableCollection<HeatmapNode> HeatmapData { get; set; } = new();
    [ObservableProperty] public partial ObservableCollection<MonthLabel> MonthLabels { get; set; } = new();
    [ObservableProperty] public partial string HeatmapLabel1 { get; set; } = "";
    [ObservableProperty] public partial string HeatmapLabel3 { get; set; } = "";
    [ObservableProperty] public partial string HeatmapLabel5 { get; set; } = "";

    // 时段分布
    [ObservableProperty] public partial ObservableCollection<HourlyActivityItem> HourlySeriesValues { get; set; } = new();

    [ObservableProperty] public partial string PeakHourText { get; set; } = "--:--";
    [ObservableProperty] public partial string QuietHourText { get; set; } = "--:--";

    [ObservableProperty] public partial ObservableCollection<ArtistPlayCount> TopArtists { get; set; } = new();
    [ObservableProperty] public partial ObservableCollection<PlayerSourceItem> SourceSeries { get; set; } = new();
    [ObservableProperty] public partial ObservableCollection<SongPlayCount> TopSongs { get; set; } = new();

    // 数据状态与热力图摘要
    [ObservableProperty] public partial bool HasData { get; set; }
    [ObservableProperty] public partial bool ShowRecordingPill { get; set; }
    public bool ShowEmptyState => _hasLoadedOnce && !HasData && !IsLoading;
    private bool _hasLoadedOnce;
    [ObservableProperty] public partial string StreakSummaryText { get; set; } = "";
    [ObservableProperty] public partial string MostActiveDaySummaryText { get; set; } = "";
    [ObservableProperty] public partial string TotalPlaysSummaryText { get; set; } = "";

    // 新增维度数据
    [ObservableProperty] public partial DateTime? MaxListeningDay { get; set; }
    [ObservableProperty] public partial int MaxListeningDayCount { get; set; }
    [ObservableProperty] public partial int LongestStreakDays { get; set; }
    [ObservableProperty] public partial string PersonaTitle { get; set; } = "";
    [ObservableProperty] public partial string PersonaDescription { get; set; } = "";
    [ObservableProperty] public partial string FirstSongName { get; set; } = "";
    [ObservableProperty] public partial DateTime? FirstSongDate { get; set; }
    [ObservableProperty] public partial string LateNightSongName { get; set; } = "";
    [ObservableProperty] public partial DateTime? LateNightSongDate { get; set; }

    // 歌手头像来源配置
    public FullyObservableCollection<ArtistImageSearchProviderInfo> ArtistImageSearchProviders =>
        _settingsService.AppSettings.ArtistImageSearchProvidersInfo;

    [ObservableProperty] public partial bool IsLastFmArtistImageUnavailable { get; set; }

    public void RefreshArtistImageProviderAvailability()
    {
        var lastFmReadsAvailable = _lastFmService.SupportsProReads;
        var providers = _settingsService.AppSettings.ArtistImageSearchProvidersInfo;
        foreach (var provider in providers)
        {
            provider.IsReadAvailable = lastFmReadsAvailable || provider.Provider != ArtistImageProvider.LastFm;
        }

        IsLastFmArtistImageUnavailable = providers
            .FirstOrDefault(x => x.Provider == ArtistImageProvider.LastFm) is { IsReadAvailable: false };
    }

    public StatsDashboardControlViewModel(
    IPlayHistoryService playHistoryService,
    ILocalizationService localizationService,
    IAlbumArtSearchService albumArtSearchService,
    IArtistImageService artistImageService,
    ISettingsService settingsService,
    ILastFmService lastFmService,
    IGsmtcService gsmtcService,
    IProgramProvider programProvider,
    IAppUIThreadProvider appUIThreadProvider)
    {
        _playHistoryService = playHistoryService;
        _localizationService = localizationService;
        _albumArtSearchService = albumArtSearchService;
        _artistImageService = artistImageService;
        _settingsService = settingsService;
        _lastFmService = lastFmService;
        _programProvider = programProvider;
        _appUIThreadProvider = appUIThreadProvider;
        GSMTCService = gsmtcService;

        _logger = Ioc.Default.GetRequiredService<ILogger<StatsDashboardControlViewModel>>();

        _localizedTimesValue = _localizationService.GetLocalizedString("StatsDashboardControlTimes");
        _streakSummaryFormat = _localizationService.GetLocalizedString("StatsDashboardControlStreakSummary");
        _mostActiveDaySummaryFormat = _localizationService.GetLocalizedString("StatsDashboardControlMostActiveDaySummary");
        _totalPlaysSummaryFormat = _localizationService.GetLocalizedString("StatsDashboardControlTotalPlaysSummary");

        UpdateDateRange();
        UpdateRecordingPill();
        RefreshArtistImageProviderAvailability();
    }

    partial void OnSelectedTimeRangeChanged(StatsRange value)
    {
        IsCustomRangeSelected = value == StatsRange.Custom;
        UpdateDateRange();
    }

    partial void OnHasDataChanged(bool value) => OnPropertyChanged(nameof(ShowEmptyState));

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(ShowEmptyState));

    partial void OnCustomEndDateChanged(DateTimeOffset? value)
    {
        LoadData();
    }

    partial void OnCustomStartDateChanged(DateTimeOffset? value)
    {
        LoadData();
    }

    partial void OnCustomStartTimeChanged(TimeSpan value)
    {
        LoadData();
    }

    partial void OnCustomEndTimeChanged(TimeSpan value)
    {
        LoadData();
    }

    private void ProcessHeatmapStats(List<PlayHistoryItem> logs, DateTime start, DateTime end, CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentUICulture;

        if (logs == null || !logs.Any())
        {
            _appUIThreadProvider.Execute(() =>
            {
                HeatmapData = new ObservableCollection<HeatmapNode>();
                MonthLabels = new ObservableCollection<MonthLabel>();
                HasData = false;
                StreakSummaryText = "";
                MostActiveDaySummaryText = "";
                TotalPlaysSummaryText = "";
            });
            return;
        }

        var startDate = start.ToLocalTime().Date;
        var endDate = end.ToLocalTime().Date;

        var dailyCounts = logs
            .GroupBy(x => x.StartedAt.ToLocalTime().Date)
            .ToDictionary(g => g.Key, g => g.Count());

        var maxCount = dailyCounts.Values.DefaultIfEmpty(0).Max();
        var nodes = new List<HeatmapNode>();
        var monthLabels = new List<MonthLabel>();

        var firstDayOfWeek = (int)culture.DateTimeFormat.FirstDayOfWeek;
        var startDayOfWeek = (int)startDate.DayOfWeek;

        _appUIThreadProvider.Execute(() =>
        {
            HeatmapLabel1 = culture.DateTimeFormat.GetAbbreviatedDayName((DayOfWeek)((startDayOfWeek + 1) % 7));
            HeatmapLabel3 = culture.DateTimeFormat.GetAbbreviatedDayName((DayOfWeek)((startDayOfWeek + 3) % 7));
            HeatmapLabel5 = culture.DateTimeFormat.GetAbbreviatedDayName((DayOfWeek)((startDayOfWeek + 5) % 7));
        });

        var currentMonth = startDate.Month;
        var currentYear = startDate.Year;

        if (DateTime.DaysInMonth(startDate.Year, startDate.Month) - startDate.Day >= 15)
        {
            monthLabels.Add(new MonthLabel
            {
                Name = startDate.ToString("MMM", culture),
                Offset = 0
            });
        }

        var days = (int)(endDate - startDate).TotalDays + 1;

        for (var i = 0; i < days; i++)
        {
            var currentDate = startDate.AddDays(i);

            if (currentDate.Month != currentMonth)
            {
                currentMonth = currentDate.Month;

                var colIndex = nodes.Count / 7;
                double offset = colIndex * 15 + 1;

                string labelName;

                if (currentDate.Year != currentYear)
                {
                    currentYear = currentDate.Year;
                    labelName = currentDate.ToString("y", culture);
                }
                else
                {
                    labelName = currentDate.ToString("MMM", culture);
                }

                monthLabels.Add(new MonthLabel
                {
                    Name = labelName,
                    Offset = offset
                });
            }

            var count = dailyCounts.TryGetValue(currentDate, out var c) ? c : 0;
            var level = 0;
            if (count > 0)
            {
                if (maxCount <= 4)
                {
                    level = count;
                }
                else
                {
                    var ratio = (double)count / maxCount;
                    if (ratio <= 0.25)
                    {
                        level = 1;
                    }
                    else if (ratio <= 0.5)
                    {
                        level = 2;
                    }
                    else if (ratio <= 0.75)
                    {
                        level = 3;
                    }
                    else
                    {
                        level = 4;
                    }
                }
            }

            nodes.Add(new HeatmapNode
            {
                Date = currentDate,
                PlayCount = count,
                Level = level,
                IsEmpty = false
            });
        }

        _appUIThreadProvider.Execute(() =>
        {
            HeatmapData = new ObservableCollection<HeatmapNode>(nodes);
            MonthLabels = new ObservableCollection<MonthLabel>(monthLabels);
        });

        if (dailyCounts.Any())
        {
            var maxDay = dailyCounts.OrderByDescending(x => x.Value).First();

            int currentStreak = 0;
            int maxStreak = 0;
            var orderedDays = dailyCounts.Keys.OrderBy(d => d).ToList();
            if (orderedDays.Count > 0)
            {
                currentStreak = 1;
                maxStreak = 1;
                for (int i = 1; i < orderedDays.Count; i++)
                {
                    if ((orderedDays[i] - orderedDays[i - 1]).TotalDays == 1)
                    {
                        currentStreak++;
                        if (currentStreak > maxStreak)
                        {
                            maxStreak = currentStreak;
                        }
                    }
                    else
                    {
                        currentStreak = 1;
                    }
                }
            }

            _appUIThreadProvider.Execute(() =>
            {
                MaxListeningDay = maxDay.Key;
                MaxListeningDayCount = maxDay.Value;
                LongestStreakDays = maxStreak;
                StreakSummaryText = string.Format(_streakSummaryFormat, maxStreak.ToString(culture));
                MostActiveDaySummaryText = string.Format(_mostActiveDaySummaryFormat,
                    maxDay.Key.ToString("M", culture), maxDay.Value.ToString("N0", culture));
                TotalPlaysSummaryText = string.Format(_totalPlaysSummaryFormat, logs.Count.ToString("N0", culture));
                HasData = true;
            });
        }
    }

    private void ProcessHourlyStats(List<PlayHistoryItem> logs)
    {
        if (logs == null || !logs.Any())
        {
            _appUIThreadProvider.Execute(() =>
            {
                PeakHourText = "--:--";
                QuietHourText = "--:--";
                HourlySeriesValues = new ObservableCollection<HourlyActivityItem>();
            });
            return;
        }

        var hourCounts = new int[24];
        foreach (var log in logs)
        {
            hourCounts[log.StartedAt.ToLocalTime().Hour]++;
        }

        var maxHourCount = hourCounts.Max();
        var peakHour = Array.IndexOf(hourCounts, maxHourCount);
        var peakHourStr = $"{peakHour:D2}:00 - {peakHour + 1:D2}:00";

        var quietHour = Array.IndexOf(hourCounts, hourCounts.Min());
        var quietHourStr = $"{quietHour:D2}:00 - {quietHour + 1:D2}:00";

        var items = new List<HourlyActivityItem>();
        for (int i = 0; i < 24; i++)
        {
            items.Add(new HourlyActivityItem
            {
                TimeLabel = $"{i:D2}:00",
                Count = hourCounts[i],
                HeightPercentage = maxHourCount == 0 ? 0 : (double)hourCounts[i] / maxHourCount,
                TooltipText = $"{hourCounts[i]} {_localizedTimesValue}"
            });
        }

        _appUIThreadProvider.Execute(() =>
        {
            PeakHourText = peakHourStr;
            QuietHourText = quietHourStr;
            HourlySeriesValues = [.. items];
        });
    }

    private async Task<string?> GetAlbumArtUrlWithFallbackAsync(SongInfo song, int size, CancellationToken token)
    {
        foreach (var provider in new[]
                 {
                     OnlineAlbumArtProvider.iTunes,
                     OnlineAlbumArtProvider.Kugou,
                     OnlineAlbumArtProvider.LastFm
                 })
        {
            token.ThrowIfCancellationRequested();
            var url = await _albumArtSearchService.GetAlbumArtUrlAsync(song, provider, size, token);
            if (!string.IsNullOrEmpty(url))
            {
                return url;
            }
        }

        return null;
    }

    private async Task UpdatePlayerStatsAsync(List<PlayerStats> stats)
    {
        if (stats == null || stats.Count == 0)
        {
            _appUIThreadProvider.Execute(() =>
            {
                SourceSeries = new ObservableCollection<PlayerSourceItem>();
                TopPlayerName = "N/A";
                TopPlayerId = "";
            });
            return;
        }

        var topPlayer = stats.OrderByDescending(x => x.Count).FirstOrDefault();
        var topPlayerName = await _programProvider.GetDisplayNameByAumidAsync(topPlayer?.PlayerId) ?? "N/A";

        double totalCount = stats.Sum(x => x.Count);

        var tasks = stats.OrderByDescending(x => x.Count)
            .Select(async x =>
            {
                var name = await _programProvider.GetDisplayNameByAumidAsync(x.PlayerId) ?? "N/A";
                return new PlayerSourceItem
                {
                    Name = name,
                    PlayerId = x.PlayerId ?? "",
                    Count = x.Count,
                    Percentage = totalCount == 0 ? 0 : (double)x.Count / totalCount
                };
            });

        var resultSeries = (await Task.WhenAll(tasks)).ToList();
        var maxCount = resultSeries.Count > 0 ? resultSeries.Max(x => x.Count) : 0;
        foreach (var item in resultSeries)
        {
            item.MaxCount = maxCount;
        }

        _appUIThreadProvider.Execute(() =>
        {
            SourceSeries = [.. resultSeries];
            TopPlayerName = topPlayerName;
            TopPlayerId = topPlayer?.PlayerId ?? "";
        });
    }

    private (DateTime? Start, DateTime? End) CalculateDateRange()
    {
        if (CustomStartDate == null || CustomEndDate == null)
        {
            return (null, null);
        }

        return (
            new DateTime(
                    DateOnly.FromDateTime(CustomStartDate.Value.LocalDateTime),
                    TimeOnly.FromTimeSpan(CustomStartTime),
                    DateTimeKind.Local)
                .ToUniversalTime(),
            new DateTime(
                    DateOnly.FromDateTime(CustomEndDate.Value.LocalDateTime),
                    TimeOnly.FromTimeSpan(CustomEndTime),
                    DateTimeKind.Local)
                .ToUniversalTime()
        );
    }

    private void UpdateDateRange()
    {
        var nowLocal = DateTime.Now;
        var startLocal = nowLocal.Date;

        switch (SelectedTimeRange)
        {
            case StatsRange.Today:
                startLocal = new DateTime(nowLocal.Year, nowLocal.Month, nowLocal.Day);
                break;
            case StatsRange.ThisWeek:
                var dayOfWeek = (int)nowLocal.DayOfWeek;
                if (dayOfWeek == 0)
                {
                    dayOfWeek = 7;
                }

                startLocal = nowLocal.Date.AddDays(-(dayOfWeek - 1));
                startLocal = new DateTime(startLocal.Year, startLocal.Month, startLocal.Day);
                break;
            case StatsRange.ThisMonth:
                startLocal = new DateTime(nowLocal.Year, nowLocal.Month, 1);
                break;
            case StatsRange.ThisQuarter:
                var quarterStartMonth = (nowLocal.Month - 1) / 3 * 3 + 1;
                startLocal = new DateTime(nowLocal.Year, quarterStartMonth, 1);
                break;
            case StatsRange.ThisYear:
                startLocal = new DateTime(nowLocal.Year, 1, 1);
                break;
            case StatsRange.AllTime:
                startLocal = new DateTime(2025, 5, 13, 2, 53, 2, DateTimeKind.Utc).ToLocalTime();
                break;
        }

        _appUIThreadProvider.Execute(() =>
        {
            CustomStartDate = startLocal.Date;
            CustomEndDate = nowLocal.Date;
            CustomStartTime = startLocal.TimeOfDay;
            CustomEndTime = nowLocal.TimeOfDay;
        });
    }

    private async Task LoadDataCoreAsync(CancellationToken token)
    {
        if (IsLoading)
        {
            return;
        }

        _appUIThreadProvider.Execute(() =>
        {
            IsLoading = true;
        });

        try
        {
            await Task.Delay(Time.WaitingDuration, token);

            token.ThrowIfCancellationRequested();

            var (start, end) = CalculateDateRange();

            if (start == null || end == null)
            {
                start = end = DateTime.Now.ToUniversalTime();
            }

            var durationTask = _playHistoryService.GetTotalListeningDurationAsync(start.Value, end.Value);
            var logsTask = _playHistoryService.GetLogsByDateRangeAsync(start.Value, end.Value);
            var topSongsTask = _playHistoryService.GetTopSongsAsync(start.Value, end.Value);
            var topArtistsTask = _playHistoryService.GetTopArtistsAsync(start.Value, end.Value, 12);
            var playersTask = _playHistoryService.GetPlayerDistributionAsync(start.Value, end.Value);

            await Task.WhenAll(durationTask, logsTask, topSongsTask, topArtistsTask, playersTask);

            var duration = await durationTask;
            var logs = await logsTask;
            var topSongs = await topSongsTask;
            var topArtists = await topArtistsTask;
            var pStats = await playersTask;

            for (var i = 0; i < topArtists.Count; i++)
            {
                topArtists[i].Rank = i + 1;
            }

            await UpdatePlayerStatsAsync(pStats);

            token.ThrowIfCancellationRequested();

            _appUIThreadProvider.Execute(() =>
            {
                TotalDuration = duration;
                TotalTracksPlayed = logs.Count;
                TopSongs = [.. topSongs];
                TopArtists = [.. topArtists];
            });

            _ = Task.Run(async () =>
            {
                foreach (var song in topSongs)
                {
                    if (token.IsCancellationRequested)
                    {
                        break;
                    }

                    try
                    {
                        var url = await GetAlbumArtUrlWithFallbackAsync(
                            new Models.SongInfo { Artist = song.Artist, Title = song.Title },
                            100,
                            token);

                        if (!string.IsNullOrEmpty(url) && !token.IsCancellationRequested)
                        {
                            _appUIThreadProvider.Execute(() =>
                            {
                                song.AlbumArtUrl = url;
                            });
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                }
            }, token);

            _ = Task.Run(async () =>
            {
                foreach (var artist in topArtists)
                {
                    if (token.IsCancellationRequested)
                    {
                        break;
                    }

                    try
                    {
                        var url = await _artistImageService.GetArtistImageUrlAsync(artist.Artist, 96, token);

                        if (string.IsNullOrEmpty(url))
                        {
                            var topSong = topSongs.FirstOrDefault(s =>
                                string.Equals(s.Artist?.Trim(), artist.Artist?.Trim(), StringComparison.OrdinalIgnoreCase));
                            if (topSong != null)
                            {
                                url = await GetAlbumArtUrlWithFallbackAsync(
                                    new Models.SongInfo { Artist = artist.Artist, Title = topSong.Title },
                                    100,
                                    token);
                            }
                        }

                        if (!string.IsNullOrEmpty(url) && !token.IsCancellationRequested)
                        {
                            _appUIThreadProvider.Execute(() =>
                            {
                                artist.AvatarUrl = url;
                            });
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    catch (Exception ex)
                    {
                        _logger.LogDebug(ex, "Failed to load artist image for {Artist}.", artist.Artist);
                    }
                }
            }, token);

            token.ThrowIfCancellationRequested();

            ProcessHeatmapStats(logs, start.Value, end.Value);
            ProcessHourlyStats(logs);

            var firstLog = logs.OrderBy(x => x.StartedAt).FirstOrDefault();
            var lateNightLogs = logs.Where(x => x.StartedAt.ToLocalTime().Hour >= 0 && x.StartedAt.ToLocalTime().Hour < 5).ToList();
            var topLateNight = lateNightLogs.OrderByDescending(x => x.StartedAt.ToLocalTime().TimeOfDay).FirstOrDefault();

            var hourCounts = new int[24];
            foreach (var log in logs)
            {
                hourCounts[log.StartedAt.ToLocalTime().Hour]++;
            }

            var maxHourCount = hourCounts.Any() ? hourCounts.Max() : 0;
            var peakHour = maxHourCount > 0 ? Array.IndexOf(hourCounts, maxHourCount) : -1;

            string personaTitleKey = "PersonaDefaultTitle";
            string personaDescKey = "PersonaDefaultDescription";

            if (peakHour >= 23 || (peakHour >= 0 && peakHour < 5))
            {
                personaTitleKey = "PersonaNightOwlTitle";
                personaDescKey = "PersonaNightOwlDescription";
            }
            else if (LongestStreakDays >= 7)
            {
                personaTitleKey = "PersonaStreakTitle";
                personaDescKey = "PersonaStreakDescription";
            }
            else if (topArtists.Any() && logs.Count > 0 && ((double)topArtists.First().PlayCount / logs.Count) > 0.4)
            {
                personaTitleKey = "PersonaLoyalTitle";
                personaDescKey = "PersonaLoyalDescription";
            }
            else if (topArtists.Count > 15)
            {
                personaTitleKey = "PersonaExplorerTitle";
                personaDescKey = "PersonaExplorerDescription";
            }

            _appUIThreadProvider.Execute(() =>
            {
                if (firstLog != null)
                {
                    FirstSongName = firstLog.Title;
                    FirstSongDate = firstLog.StartedAt.ToLocalTime();
                }
                if (topLateNight != null)
                {
                    LateNightSongName = topLateNight.Title;
                    LateNightSongDate = topLateNight.StartedAt.ToLocalTime();
                }

                PersonaTitle = _localizationService.GetLocalizedString(personaTitleKey);
                PersonaDescription = _localizationService.GetLocalizedString(personaDescKey);
            });
        }
        catch (OperationCanceledException)
        {
            // The load was superseded or the view was closed; nothing to update.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "StatsDashboardControlViewModel: LoadDataCoreAsync");
            Debug.WriteLine($"Error loading stats: {ex.Message}");
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                _appUIThreadProvider.Execute(() =>
                {
                    _hasLoadedOnce = true;
                    IsLoading = false;
                });
            }
        }
    }

    // UpdatePaints removed

    [RelayCommand]
    private void RefreshData()
    {
        if (IsCustomRangeSelected)
        {
            LoadData();
        }
        else
        {
            UpdateDateRange();
        }
    }

    [RelayCommand]
    public void LoadData()
    {
        _ = _debouncer.RunAsync(LoadDataCoreAsync);
    }

    /// <summary>
    /// 视图关闭时取消仍在进行的加载，避免异步任务继续持有 ViewModel。
    /// </summary>
    public void CancelLoading()
    {
        _debouncer.Cancel();
    }

    [RelayCommand]
    private async Task GenerateTestDataAsync()
    {
        await _playHistoryService.GenerateTestDataAsync(1000);
        LoadData(); // Refresh data after generating test data
    }

    public void Receive(SongScrobbledMessage message)
    {
        UpdateRecordingPill();
        if (message.Value)
        {
            RefreshData();
        }
    }

    public void Receive(CurrentSongInfoChangedMessage message)
    {
        UpdateRecordingPill();
    }

    private void UpdateRecordingPill()
    {
        ShowRecordingPill = !GSMTCService.IsScrobbled
            && GSMTCService.CurrentSongInfo != null
            && GSMTCService.CurrentSongInfo != SongInfoExtensions.Placeholder;
    }
}