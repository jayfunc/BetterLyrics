using BetterLyrics.Core.Helpers;
using NAudio.CoreAudioApi;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Vanara.PInvoke;

namespace BetterLyrics.WinUI3.Helpers;

/// <summary>
/// Maps a GSMTC playback source id (executable name or AUMID) to a process id for process loopback capture.
/// </summary>
public static class AudioSourceProcessResolver
{
    public static int? TryResolveProcessId(string? playbackSourceId)
    {
        if (string.IsNullOrWhiteSpace(playbackSourceId))
        {
            return null;
        }

        var target = playbackSourceId.Trim();

        if (PlayerIdHelper.IsBetterLyrics(target))
        {
            return Environment.ProcessId;
        }

        var targetExeName = GetExecutableName(target);

        foreach (var pid in EnumerateAudioSessionProcessIds())
        {
            if (Matches(pid, target, targetExeName))
            {
                return (int)pid;
            }
        }

        if (targetExeName != null)
        {
            var pid = FindProcessIdByExeName(targetExeName);
            if (pid != null)
            {
                return pid;
            }
        }

        if (PlayerIdHelper.IsLXMusic(target))
        {
            var pid = FindProcessIdByExeName("lx-music-desktop.exe");
            if (pid != null)
            {
                return pid;
            }
        }

        return FindProcessIdByAumid(target);
    }

    internal static string? GetProcessAumid(uint pid)
    {
        Kernel32.SafeHPROCESS? hProcess = null;
        try
        {
            var access = new ACCESS_MASK((uint)Kernel32.ProcessAccess.PROCESS_QUERY_LIMITED_INFORMATION);
            hProcess = Kernel32.OpenProcess(access, false, pid);
            if (hProcess == IntPtr.Zero)
            {
                return null;
            }

            uint length = 0;
            Kernel32.GetApplicationUserModelId(hProcess, ref length);
            if (length == 0)
            {
                return null;
            }

            var sb = new StringBuilder((int)length);
            var result = Kernel32.GetApplicationUserModelId(hProcess, ref length, sb);

            if (result == Win32Error.NO_ERROR)
            {
                return sb.ToString();
            }
        }
        catch
        {
            // Ignore processes that cannot be queried (exited or insufficient access).
        }
        finally
        {
            hProcess?.Close();
        }

        return null;
    }

    private static string? GetExecutableName(string sourceId)
    {
        var fileName = Path.GetFileName(sourceId);
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return null;
        }

        if (fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return fileName;
        }

        // Unpackaged Win32 apps report their executable name as the session id; AUMIDs contain '!'.
        if (!sourceId.Contains('!') && !sourceId.Contains('.'))
        {
            return fileName + ".exe";
        }

        return null;
    }

    private static bool Matches(uint pid, string target, string? targetExeName)
    {
        try
        {
            using var process = Process.GetProcessById((int)pid);
            var exeName = process.ProcessName + ".exe";

            if (string.Equals(exeName, target, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (targetExeName != null && string.Equals(exeName, targetExeName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        catch
        {
        }

        var aumid = GetProcessAumid(pid);
        return !string.IsNullOrEmpty(aumid) && string.Equals(aumid, target, StringComparison.OrdinalIgnoreCase);
    }

    private static List<uint> EnumerateAudioSessionProcessIds()
    {
        var pids = new List<uint>();

        try
        {
            using var enumerator = new MMDeviceEnumerator();

            MMDevice? defaultDevice = null;
            try
            {
                defaultDevice = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            }
            catch
            {
            }

            if (defaultDevice != null)
            {
                CollectSessionProcessIds(defaultDevice, pids);
                defaultDevice.Dispose();
            }

            try
            {
                using var devices = enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
                for (var i = 0; i < devices.Count; i++)
                {
                    using var device = devices[i];
                    CollectSessionProcessIds(device, pids);
                }
            }
            catch
            {
            }
        }
        catch
        {
        }

        return pids;
    }

    private static void CollectSessionProcessIds(MMDevice device, List<uint> pids)
    {
        try
        {
            var sessionManager = device.AudioSessionManager;
            sessionManager.RefreshSessions();

            var sessions = sessionManager.Sessions;
            for (var i = 0; i < sessions.Count; i++)
            {
                try
                {
                    var pid = sessions[i].GetProcessID;
                    if (pid != 0 && !pids.Contains(pid))
                    {
                        pids.Add(pid);
                    }
                }
                catch
                {
                }
            }
        }
        catch
        {
        }
    }

    private static int? FindProcessIdByExeName(string exeName)
    {
        var name = exeName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? exeName[..^4]
            : exeName;

        try
        {
            var processes = Process.GetProcessesByName(name);
            int? result = null;

            foreach (var process in processes)
            {
                result ??= process.Id;
                process.Dispose();
            }

            return result;
        }
        catch
        {
            return null;
        }
    }

    private static int? FindProcessIdByAumid(string aumid)
    {
        if (!aumid.Contains('!') && !aumid.Contains('.'))
        {
            return null;
        }

        var processes = Process.GetProcesses();
        try
        {
            foreach (var process in processes)
            {
                int pid;
                try
                {
                    pid = process.Id;
                }
                catch
                {
                    continue;
                }

                if (pid <= 0)
                {
                    continue;
                }

                var id = GetProcessAumid((uint)pid);
                if (string.Equals(id, aumid, StringComparison.OrdinalIgnoreCase))
                {
                    return pid;
                }
            }
        }
        finally
        {
            foreach (var process in processes)
            {
                process.Dispose();
            }
        }

        return null;
    }
}
