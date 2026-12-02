using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Models.Domain;

namespace BetterLyrics.Core.Interfaces.Providers
{
    public interface IMonitorProvider
    {
        bool IsDisplayOn { get; }
        event EventHandler<bool>? DisplayStatusChanged;
        event EventHandler? MonitorsChanged;
        IEnumerable<string> GetAllMonitorDeviceNames();

        /// <summary>
        /// Returns the active monitors together with their stable device paths and EDID identity.
        /// </summary>
        IReadOnlyList<MonitorInfo> GetMonitors();

        /// <summary>
        /// Returns every physically connected monitor, including ones that are not part of the
        /// active desktop. Each item's <c>IsActive</c> tells whether it is currently enabled.
        /// </summary>
        IReadOnlyList<MonitorInfo> GetAllConnectedMonitors();

        /// <summary>
        /// Invalidates the cached topology and returns the monitors again.
        /// </summary>
        IReadOnlyList<MonitorInfo> RefreshMonitors();

        /// <summary>
        /// Invalidates the cached topology and returns all connected monitors again.
        /// </summary>
        IReadOnlyList<MonitorInfo> RefreshAllConnectedMonitors();

        /// <summary>
        /// Resolves a stored monitor binding (device path, EDID identity, legacy GDI name or bounds)
        /// to a monitor in the current topology.
        /// </summary>
        MonitorInfo? ResolveMonitor(string? devicePath, string? edidId, string? legacyDeviceName,
            AppRect? savedBounds = null);

        /// <summary>
        /// Resolves a stored monitor binding to its current availability. Unlike
        /// <see cref="IsMonitorConnected"/>, this distinguishes a disconnected monitor from one
        /// that is connected but not part of the active desktop.
        /// </summary>
        MonitorAvailability GetMonitorAvailability(string? devicePath, string? edidId,
            string? legacyDeviceName, AppRect? savedBounds = null);

        /// <summary>
        /// Returns whether a stored monitor binding is currently available. The primary monitor is
        /// always considered connected so that a window bound to it is never hidden by mistake.
        /// </summary>
        bool IsMonitorConnected(string? devicePath, string? edidId, string? legacyDeviceName,
            AppRect? savedBounds = null);

        AppRect GetMonitorRectFromDeviceName(string deviceName);
        (string, AppRect) GetPrimaryMonitorInfo();
        string GetPrimaryMonitorDeviceName();
        (string, AppRect) GetMonitorInfoFromWindow(object? window);
        void SetKeepScreenOn(bool keepOn);
    }
}
