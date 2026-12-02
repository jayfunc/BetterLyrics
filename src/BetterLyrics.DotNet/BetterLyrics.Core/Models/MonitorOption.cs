using BetterLyrics.Core.Models.Domain;

namespace BetterLyrics.Core.Models;

/// <summary>
/// A selectable monitor in the target-display dropdown: carries the localized display text
/// (including an "inactive" marker) together with the identity used for binding.
/// </summary>
public sealed record MonitorOption(MonitorInfo Monitor, string DisplayName)
{
    public string GdiDeviceName => Monitor.GdiDeviceName;
    public string DevicePath => Monitor.DevicePath;
    public bool IsActive => Monitor.IsActive;
}
