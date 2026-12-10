using BetterLyrics.Sdk.Enums;

namespace BetterLyrics.Sdk.Interfaces.Plugins;

/// <summary>
/// Routes messages to the BetterLyrics log.
/// </summary>
public interface IPluginLogger
{
    void Log(PluginLogLevel level, string message, Exception? exception = null);

    void Debug(string message, Exception? exception = null) => Log(PluginLogLevel.Debug, message, exception);

    void Info(string message, Exception? exception = null) => Log(PluginLogLevel.Information, message, exception);

    void Warn(string message, Exception? exception = null) => Log(PluginLogLevel.Warning, message, exception);

    void Error(string message, Exception? exception = null) => Log(PluginLogLevel.Error, message, exception);
}
