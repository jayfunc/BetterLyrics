using BetterLyrics.Core.Messages.AppSettings;
using BetterLyrics.Sdk.Interfaces.Plugins;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Messaging;
using System.Text.Json.Serialization;

namespace BetterLyrics.Core.Models.Settings;

public partial class PluginInfo : ObservableObject
{
    public PluginInfo()
    {
    }

    public PluginInfo(IPlugin plugin)
    {
        Id = plugin.Id;
        Plugin = plugin;

        IsEnabled = true;
    }

    public string Id { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsEnabled { get; set; }

    [JsonIgnore] public IPlugin? Plugin { get; set; }

    [ObservableProperty]
    [JsonIgnore]
    public partial bool IsInitialized { get; set; }

    partial void OnIsEnabledChanged(bool value)
    {
        WeakReferenceMessenger.Default.Send(new PluginEnabledChangedMessage(this, value));
    }
}