using BetterLyrics.Sdk.Enums;
using BetterLyrics.Sdk.Interfaces.Plugins;
using Microsoft.Extensions.Logging;

namespace BetterLyrics.Core.Implementations.Services.PluginService;

public sealed class PluginLogger : IPluginLogger
{
    private readonly ILogger _logger;
    private readonly string _pluginId;

    public PluginLogger(ILogger logger, string pluginId)
    {
        _logger = logger;
        _pluginId = pluginId;
    }

    public void Log(PluginLogLevel level, string message, Exception? exception = null)
    {
        var logLevel = level switch
        {
            PluginLogLevel.Debug => LogLevel.Debug,
            PluginLogLevel.Information => LogLevel.Information,
            PluginLogLevel.Warning => LogLevel.Warning,
            PluginLogLevel.Error => LogLevel.Error,
            _ => LogLevel.Information
        };

        _logger.Log(logLevel, exception, "[{PluginId}] {Message}", _pluginId, message);
    }
}
