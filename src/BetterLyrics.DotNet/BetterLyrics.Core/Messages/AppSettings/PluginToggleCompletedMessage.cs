using BetterLyrics.Core.Models.Settings;

namespace BetterLyrics.Core.Messages.AppSettings;

/// <summary>
/// Sent after <see cref="Implementations.Services.PluginService"/> has finished applying a
/// <see cref="PluginEnabledChangedMessage"/> (initialization or disposal), so listeners can safely
/// react to the plugin's new runtime state.
/// </summary>
public sealed class PluginToggleCompletedMessage(PluginInfo pluginInfo)
{
    public PluginInfo PluginInfo { get; } = pluginInfo;
}
