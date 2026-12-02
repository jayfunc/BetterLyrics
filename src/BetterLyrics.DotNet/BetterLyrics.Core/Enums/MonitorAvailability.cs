namespace BetterLyrics.Core.Enums;

/// <summary>
/// Availability of a monitor that a lyrics window is bound to.
/// </summary>
public enum MonitorAvailability
{
    /// <summary>The monitor is part of the current desktop topology.</summary>
    Active,

    /// <summary>The monitor is connected but not part of the active desktop (for example
    /// when the user selected "PC screen only" or turned the display off).</summary>
    ConnectedInactive,

    /// <summary>No such monitor is currently connected.</summary>
    Disconnected
}
