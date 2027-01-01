using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Models;
using BetterLyrics.WinUI3.Helpers;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security;
using System.Text;
using System.Threading.Tasks;

namespace BetterLyrics.WinUI3.Providers;

/// <summary>
/// Singleton Provider
/// </summary>
public class SystemDiagnosticsProvider : ISystemDiagnosticsProvider
{
    private const string AppExecutableName = "BetterLyrics.WinUI3.exe";
    private const string CrashDumpRegistryPath =
        @"SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps\" + AppExecutableName;
    private const string DisplayClassRegistryPath =
        @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";

    private const int LookbackDays = 30;
    private const int MaxEventLogEntries = 20;
    private const int MaxWerReports = 5;
    private const long MaxDumpBytes = 4L * 1024 * 1024 * 1024;

    private readonly ILogger<SystemDiagnosticsProvider> _logger;

    public SystemDiagnosticsProvider(ILogger<SystemDiagnosticsProvider> logger)
    {
        _logger = logger;
    }

    public bool IsCrashDumpCollectionEnabled
    {
        get
        {
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(CrashDumpRegistryPath);
                if (key == null)
                {
                    return false;
                }

                return key.GetValue("DumpType") != null || key.GetValue("DumpFolder") != null;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    public async Task<bool> SetCrashDumpCollectionEnabledAsync(bool enabled)
    {
        string? regFilePath = null;
        try
        {
            var regExe = Path.Combine(Environment.SystemDirectory, "reg.exe");
            string arguments;
            if (enabled)
            {
                var dumpFolder = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CrashDumps");
                Directory.CreateDirectory(dumpFolder);

                regFilePath = Path.Combine(Path.GetTempPath(), $"BetterLyrics-CrashDump-{Guid.NewGuid():N}.reg");
                var escapedFolder = dumpFolder.Replace("\\", "\\\\").Replace("\"", "\\\"");
                var content =
                    "Windows Registry Editor Version 5.00\r\n\r\n" +
                    $"[HKEY_LOCAL_MACHINE\\{CrashDumpRegistryPath}]\r\n" +
                    $"\"DumpFolder\"=\"{escapedFolder}\"\r\n" +
                    "\"DumpType\"=dword:00000002\r\n" +
                    "\"DumpCount\"=dword:00000003\r\n";
                // regedit 导出的 .reg 为 UTF-16LE（带 BOM），可正确处理含非 ASCII 字符的用户目录
                File.WriteAllText(regFilePath, content, new UnicodeEncoding(false, true));
                arguments = $"import \"{regFilePath}\"";
            }
            else
            {
                arguments = $"delete \"HKLM\\{CrashDumpRegistryPath}\" /f";
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = regExe,
                Arguments = arguments,
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
                CreateNoWindow = true
            };
            using var process = Process.Start(startInfo);
            if (process == null)
            {
                return false;
            }

            try
            {
                await process.WaitForExitAsync();
            }
            catch (InvalidOperationException)
            {
                for (var i = 0; i < 15 && IsCrashDumpCollectionEnabled != enabled; i++)
                {
                    await Task.Delay(200);
                }
            }

            return IsCrashDumpCollectionEnabled == enabled;
        }
        catch (Win32Exception ex)
        {
            _logger.LogWarning(ex, "Changing crash dump collection was cancelled or failed.");
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or SecurityException)
        {
            _logger.LogWarning(ex, "Failed to change crash dump collection.");
            return false;
        }
        finally
        {
            try
            {
                if (regFilePath != null && File.Exists(regFilePath))
                {
                    File.Delete(regFilePath);
                }
            }
            catch (Exception)
            {
            }
        }
    }

    public SystemDiagnosticsSnapshot Collect()
    {
        var summary = new List<(string Key, string Value)>();
        var textEntries = new List<DiagnosticsTextEntry>();
        var attachments = new List<DiagnosticsFileAttachment>();

        summary.Add(("", "== Graphics =="));
        summary.AddRange(GetGraphicsSummaryLines());

        summary.Add(("", "== Injected modules =="));
        summary.AddRange(GetInjectedModuleSummaryLines());

        string? settingsPath = null;
        try
        {
            settingsPath = PathHelper.SettingsFilePath;
        }
        catch (Exception)
        {
        }

        var hasSettings = !string.IsNullOrEmpty(settingsPath) && File.Exists(settingsPath);
        if (hasSettings)
        {
            attachments.Add(new DiagnosticsFileAttachment("settings.json", settingsPath!));
        }

        summary.Add(("", "== Crash diagnostics =="));
        var dumpEnabled = IsCrashDumpCollectionEnabled;
        summary.Add(("Crash dump capture", dumpEnabled ? "enabled" : "disabled"));

        var (eventLogText, eventCount, eventLogStatus) = CollectEventLog();
        if (eventCount > 0 && !string.IsNullOrEmpty(eventLogText))
        {
            textEntries.Add(new DiagnosticsTextEntry("system/event-log.txt", eventLogText));
            summary.Add(("Windows event log", $"{eventCount} event(s) (system/event-log.txt)"));
        }
        else
        {
            summary.Add(("Windows event log", eventLogStatus ?? "no matching events found"));
        }

        var werReports = FindWerReports();
        foreach (var (entryPath, sourcePath) in werReports)
        {
            attachments.Add(new DiagnosticsFileAttachment(entryPath, sourcePath));
        }

        summary.Add(("WER crash reports", werReports.Count > 0 ? $"{werReports.Count} report(s)" : "none found"));

        var dump = FindLatestCrashDump();
        if (dump != null)
        {
            var sizeMb = dump.Length / 1024.0 / 1024.0;
            summary.Add(("Crash dump", $"{dump.Name} ({sizeMb:0.0} MB, {dump.LastWriteTime:yyyy-MM-dd HH:mm:ss})"));
            attachments.Add(new DiagnosticsFileAttachment($"crash/{dump.Name}", dump.FullName, CompressionLevel.Fastest));
        }
        else
        {
            summary.Add(("Crash dump", dumpEnabled
                ? "none recorded yet (reproduce the crash, then export again)"
                : "not collected (crash dump capture disabled)"));
        }

        summary.Add(("App settings", hasSettings ? "settings.json included" : "settings.json not found"));

        return new SystemDiagnosticsSnapshot(summary, textEntries, attachments);
    }

    private IReadOnlyList<(string Key, string Value)> GetInjectedModuleSummaryLines()
    {
        var lines = new List<(string Key, string Value)>();
        var modules = InjectedModuleDetector.Detect();
        if (modules == null)
        {
            lines.Add(("Injected modules", "unavailable"));
            return lines;
        }

        if (modules.Count == 0)
        {
            lines.Add(("Injected modules", "none detected"));
            return lines;
        }

        _logger.LogWarning(
            "Third-party hook modules loaded in process: {Modules}",
            string.Join("; ", modules.Select(x => $"{x.Name} ({x.Path})")));

        lines.Add(("Injected modules", $"{modules.Count} detected (third-party modules loaded from outside OS/app/.NET/framework directories; overlay hooks can crash DXGI/D3D)"));
        lines.AddRange(modules.Select(x => (x.Name, x.Path)));
        return lines;
    }

    private static IReadOnlyList<(string Key, string Value)> GetGraphicsSummaryLines()
    {
        var lines = new List<(string Key, string Value)>();
        try
        {
            using var classKey = Registry.LocalMachine.OpenSubKey(DisplayClassRegistryPath);
            if (classKey == null)
            {
                lines.Add(("Graphics adapters", "display class key not found"));
                return lines;
            }

            foreach (var subKeyName in classKey.GetSubKeyNames()
                         .Where(x => x.Length == 4 && x.All(char.IsDigit))
                         .OrderBy(x => x, StringComparer.Ordinal))
            {
                using var subKey = classKey.OpenSubKey(subKeyName);
                if (subKey == null)
                {
                    continue;
                }

                var description = (subKey.GetValue("DriverDesc") as string)?.Trim();
                if (string.IsNullOrWhiteSpace(description))
                {
                    continue;
                }

                var details = new List<string>();
                if (subKey.GetValue("DriverVersion") is string driverVersion && !string.IsNullOrWhiteSpace(driverVersion))
                {
                    details.Add($"driver {driverVersion}");
                }

                if (subKey.GetValue("DriverDate") is string driverDate && !string.IsNullOrWhiteSpace(driverDate))
                {
                    details.Add($"date {driverDate}");
                }

                if (subKey.GetValue("ProviderName") is string provider && !string.IsNullOrWhiteSpace(provider))
                {
                    details.Add(provider);
                }

                lines.Add((description, details.Count > 0 ? string.Join(", ", details) : "driver info unavailable"));
            }

            if (lines.Count == 0)
            {
                lines.Add(("Graphics adapters", "(not found)"));
            }
        }
        catch (Exception ex)
        {
            lines.Add(("Graphics adapters", $"unavailable ({ex.GetType().Name})"));
        }

        return lines;
    }

    private (string? Text, int Count, string? Status) CollectEventLog()
    {
        try
        {
            var sinceMs = (long)TimeSpan.FromDays(LookbackDays).TotalMilliseconds;
            var xpath =
                "*[System[(Level=2) and TimeCreated[timediff(@SystemTime) <= " + sinceMs + "] and " +
                "(Provider[@Name='Application Error'] or Provider[@Name='Windows Error Reporting'] or " +
                "Provider[@Name='Application Hang'] or Provider[@Name='MoAppCrash'])]]";
            var query = new EventLogQuery("Application", PathType.LogName, xpath);
            using var reader = new EventLogReader(query);

            var entries = new List<(DateTime Time, string Text)>();
            var scanned = 0;
            while (scanned < 500)
            {
                using var record = reader.ReadEvent();
                if (record == null)
                {
                    break;
                }

                scanned++;

                string message;
                try
                {
                    message = record.FormatDescription() ?? string.Empty;
                }
                catch (Exception)
                {
                    message = string.Join(Environment.NewLine,
                        record.Properties?.Select(p => p.Value?.ToString() ?? string.Empty) ?? []);
                }

                if (!message.Contains("BetterLyrics", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var time = record.TimeCreated ?? DateTime.MinValue;
                if (message.Length > 6000)
                {
                    message = message[..6000] + Environment.NewLine + "...";
                }

                entries.Add((time,
                    $"[{time:yyyy-MM-dd HH:mm:ss}] {record.ProviderName} (Event ID {record.Id}){Environment.NewLine}{message.TrimEnd()}"));
            }

            entries.Sort((a, b) => b.Time.CompareTo(a.Time));
            var selected = entries.Take(MaxEventLogEntries).ToList();
            if (selected.Count == 0)
            {
                return (null, 0, null);
            }

            var builder = new StringBuilder();
            builder.AppendLine($"Application log, last {LookbackDays} days, events matching BetterLyrics, newest first:");
            builder.AppendLine();
            foreach (var entry in selected)
            {
                builder.AppendLine(entry.Text);
                builder.AppendLine();
                builder.AppendLine(new string('-', 60));
                builder.AppendLine();
            }

            return (builder.ToString(), selected.Count, null);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to read Windows event log for diagnostics.");
            return (null, 0, $"unavailable ({ex.GetType().Name})");
        }
    }

    private static IReadOnlyList<(string EntryPath, string SourcePath)> FindWerReports()
    {
        var reports = new List<(DateTime Time, string DirName, string ReportPath)>();
        var commonData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        if (string.IsNullOrEmpty(commonData))
        {
            return [];
        }

        var cutoff = DateTime.Now.AddDays(-LookbackDays);
        foreach (var folderName in new[] { "ReportArchive", "ReportQueue" })
        {
            var root = Path.Combine(commonData, "Microsoft", "Windows", "WER", folderName);
            try
            {
                if (!Directory.Exists(root))
                {
                    continue;
                }

                foreach (var dir in Directory.EnumerateDirectories(root))
                {
                    var dirName = Path.GetFileName(dir);
                    if (!dirName.Contains("BetterLyri", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    var reportPath = Path.Combine(dir, "Report.wer");
                    if (!File.Exists(reportPath))
                    {
                        continue;
                    }

                    var info = new FileInfo(reportPath);
                    if (info.LastWriteTime < cutoff)
                    {
                        continue;
                    }

                    reports.Add((info.LastWriteTime, dirName, reportPath));
                }
            }
            catch (Exception)
            {
            }
        }

        return reports.OrderByDescending(x => x.Time).Take(MaxWerReports)
            .Select(x => ($"system/wer/{x.DirName}/Report.wer", x.ReportPath))
            .ToList();
    }

    private static FileInfo? FindLatestCrashDump()
    {
        var cutoff = DateTime.Now.AddDays(-LookbackDays);
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var localCrashDumps = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CrashDumps");
        folders.Add(localCrashDumps);

        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(CrashDumpRegistryPath);
            if (key?.GetValue("DumpFolder") is string configured && !string.IsNullOrWhiteSpace(configured))
            {
                var expanded = Environment.ExpandEnvironmentVariables(configured);
                if (!string.IsNullOrWhiteSpace(expanded))
                {
                    folders.Add(expanded);
                }
            }
        }
        catch (Exception)
        {
        }

        FileInfo? latest = null;

        void Consider(FileInfo info)
        {
            if (info.Length <= 0 || info.Length > MaxDumpBytes)
            {
                return;
            }

            if (info.LastWriteTime < cutoff)
            {
                return;
            }

            if (latest == null || info.LastWriteTime > latest.LastWriteTime)
            {
                latest = info;
            }
        }

        foreach (var folder in folders)
        {
            try
            {
                if (!Directory.Exists(folder))
                {
                    continue;
                }

                foreach (var file in Directory.EnumerateFiles(folder, "*.dmp"))
                {
                    var name = Path.GetFileName(file);
                    if (!name.Contains("BetterLyrics", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    Consider(new FileInfo(file));
                }
            }
            catch (Exception)
            {
            }
        }

        // WER 报告目录里若直接保存了转储（*.dmp / *.hdmp）也纳入候选
        var commonData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        if (!string.IsNullOrEmpty(commonData))
        {
            try
            {
                var root = Path.Combine(commonData, "Microsoft", "Windows", "WER", "ReportArchive");
                if (Directory.Exists(root))
                {
                    foreach (var dir in Directory.EnumerateDirectories(root))
                    {
                        if (!Path.GetFileName(dir).Contains("BetterLyri", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        foreach (var file in Directory.EnumerateFiles(dir))
                        {
                            var extension = Path.GetExtension(file);
                            if (!extension.Equals(".dmp", StringComparison.OrdinalIgnoreCase) &&
                                !extension.Equals(".hdmp", StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }

                            Consider(new FileInfo(file));
                        }
                    }
                }
            }
            catch (Exception)
            {
            }
        }

        return latest;
    }
}
