namespace BetterLyrics.Sdk.Interfaces.Plugins;

/// <summary>
/// Services and information provided by the host while a plugin is initialized.
/// </summary>
public interface IPluginContext
{
    /// <summary>
    /// Absolute path of the plugin folder. The host keeps per-plugin configuration under
    /// <c>config/config.json</c> inside this folder, so it is a safe place for caches and small assets.
    /// </summary>
    string PluginDirectory { get; }

    /// <summary>
    /// BetterLyrics version that loaded this plugin, or <see langword="null"/> when it is unknown.
    /// Use it to guard behaviour that depends on newer host features.
    /// </summary>
    Version? HostVersion { get; }

    /// <summary>
    /// Writes through to the BetterLyrics log with the plugin id prefixed on every entry.
    /// </summary>
    IPluginLogger Logger { get; }

    /// <summary>
    /// The enabled AI provider plugin, or <see langword="null"/> when none is available.
    /// Resolve this at call time instead of caching it during initialization: another plugin
    /// may be enabled later, and hosted AI providers can be disabled at runtime.
    /// </summary>
    IAIService? AIService { get; }

    /// <summary>
    /// Resolves strings from the plugin's <c>Langs/*.json</c> files. Missing keys are returned as-is.
    /// </summary>
    ILocalizer Localizer { get; }

    /// <summary>
    /// Raw access to the plugin configuration store. Prefer <c>PluginBase&lt;TConfig&gt;.Config</c>.
    /// </summary>
    IConfigurator Configurator { get; }
}
