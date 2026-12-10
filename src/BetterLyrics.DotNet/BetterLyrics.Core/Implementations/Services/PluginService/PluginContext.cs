using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Sdk.Interfaces.Plugins;

namespace BetterLyrics.Core.Implementations.Services.PluginService;

public class PluginContext : IPluginContext
{
    private readonly IPluginService _pluginService;

    public PluginContext(IPluginService pluginService, string pluginDir, ILocalizer localizer,
        IConfigurator configurator, IPluginLogger logger, Version? hostVersion)
    {
        _pluginService = pluginService;
        Localizer = localizer;
        Configurator = configurator;
        Logger = logger;
        HostVersion = hostVersion;
        PluginDirectory = pluginDir;
    }

    public string PluginDirectory { get; }
    public Version? HostVersion { get; }
    public IPluginLogger Logger { get; }
    public IAIService? AIService => _pluginService.GetPlugin<IAIService>();
    public ILocalizer Localizer { get; }
    public IConfigurator Configurator { get; }
}
