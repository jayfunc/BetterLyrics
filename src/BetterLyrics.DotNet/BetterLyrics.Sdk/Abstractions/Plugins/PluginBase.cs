using BetterLyrics.Sdk.Attributes;
using BetterLyrics.Sdk.Enums;
using BetterLyrics.Sdk.Helpers;
using BetterLyrics.Sdk.Interfaces.Plugins;
using BetterLyrics.Sdk.Models.SettingsSchema;
using System.Globalization;
using System.Reflection;
using System.Runtime.ExceptionServices;

namespace BetterLyrics.Sdk.Abstractions.Plugins;

public abstract class PluginBase<TConfig> : IPlugin where TConfig : PluginConfigBase, new()
{
    private IPluginContext? _context;
    private bool _isDisposed;

    public TConfig Config { get; } = new();

    protected IPluginContext Context => _context ??
                                        throw new InvalidOperationException(
                                            "Plugin is not initialized yet! Do not access Context in the constructor.");

    public abstract string Title { get; set; }

    public virtual string Description
    {
        get
        {
            var assembly = GetType().Assembly;
            var metadata = assembly.GetCustomAttributes<AssemblyDescriptionAttribute>().FirstOrDefault();
            if (metadata != null && !string.IsNullOrWhiteSpace(metadata.Description))
            {
                return metadata.Description;
            }

            return string.Empty;
        }
    }

    public virtual string Author
    {
        get
        {
            var assembly = GetType().Assembly;

            var companyAttr = assembly.GetCustomAttribute<AssemblyCompanyAttribute>();
            if (!string.IsNullOrWhiteSpace(companyAttr?.Company))
            {
                return companyAttr.Company;
            }

            var copyrightAttr = assembly.GetCustomAttribute<AssemblyCopyrightAttribute>();
            if (!string.IsNullOrWhiteSpace(copyrightAttr?.Copyright))
            {
                return copyrightAttr.Copyright;
            }

            return "Unknown Author";
        }
    }

    public string Id => GetType().Assembly.GetName().Name ?? "UnknownPlugin";

    public DateTime LastUpdated
    {
        get
        {
            var assembly = GetType().Assembly;

            var metadata = assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(a => a.Key == "BuildDate");

            if (metadata != null && DateTime.TryParse(metadata.Value, CultureInfo.InvariantCulture, DateTimeStyles.None,
                    out var date))
            {
                return date;
            }

            if (!string.IsNullOrEmpty(assembly.Location))
            {
                return File.GetLastWriteTime(assembly.Location);
            }

            return DateTime.MinValue;
        }
    }

    public string Version
    {
        get
        {
            var assembly = GetType().Assembly;

            var attr = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
            var versionStr = attr?.InformationalVersion;

            if (string.IsNullOrWhiteSpace(versionStr))
            {
                return assembly.GetName().Version?.ToString() ?? "0.0.0";
            }

            var plusIndex = versionStr.IndexOf('+');
            if (plusIndex > 0)
            {
                return versionStr.Substring(0, plusIndex);
            }

            return versionStr;
        }
    }

    public string RepositoryUrl
    {
        get
        {
            var assembly = GetType().Assembly;
            var metadata = assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(a => a.Key == "RepositoryUrl");
            if (metadata != null && !string.IsNullOrWhiteSpace(metadata.Value))
            {
                return metadata.Value;
            }

            return string.Empty;
        }
    }

    public async Task InitializeAsync(IPluginContext context)
    {
        _context = context;
        _isDisposed = false;

        Config.BindConfigurator(_context.Configurator);

        _context.Configurator.OnConfigChanged -= HandleConfiguratorConfigChanged;
        _context.Configurator.OnConfigChanged += HandleConfiguratorConfigChanged;

        await OnInitializeAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (_isDisposed)
        {
            return;
        }

        if (_context != null)
        {
            _context.Configurator.OnConfigChanged -= HandleConfiguratorConfigChanged;
        }

        await OnShutdownAsync();
        _context = null;
        _isDisposed = true;

        GC.SuppressFinalize(this);
    }

    public Dictionary<string, SettingDef> GetSettingDefDict()
    {
        var dict = new Dictionary<string, SettingDef>();

        foreach (var prop in typeof(TConfig).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var settingDef = CreateSetting(prop);
            if (settingDef != null)
            {
                dict[prop.Name] = settingDef;
            }
        }

        foreach (var settingDef in GetActionSettings())
        {
            dict.TryAdd(settingDef.Key, settingDef);
        }

        return dict;
    }

    protected virtual Task OnInitializeAsync()
    {
        return Task.CompletedTask;
    }

    protected virtual Task OnShutdownAsync()
    {
        return Task.CompletedTask;
    }

    /// <summary>
    /// Called after the host or the plugin writes a configuration value.
    /// Use it when a property is cached instead of reading it through <see cref="Config"/> each time.
    /// </summary>
    protected virtual void OnConfigChanged(string key, ConfigChangedBy changedBy)
    {
    }

    private void HandleConfiguratorConfigChanged(string key, ConfigChangedBy changedBy)
    {
        try
        {
            OnConfigChanged(key, changedBy);
        }
        catch (Exception ex)
        {
            _context?.Logger.Error($"OnConfigChanged failed for '{key}'.", ex);
        }
    }

    private SettingDef? CreateSetting(PropertyInfo property)
    {
        var value = property.GetValue(Config);
        var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;

        if (type == typeof(string))
        {
            var text = value as string ?? string.Empty;
            var choice = property.GetCustomAttribute<SettingChoiceAttribute>();
            if (choice is { Options.Count: > 0 })
            {
                return SettingBuilder.Choice(property, Context.Localizer, choice.Options, text);
            }

            return SettingBuilder.Text(property, Context.Localizer, text, SettingMetadata.IsPassword(property));
        }

        if (type == typeof(bool))
        {
            return SettingBuilder.Bool(property, Context.Localizer, value is bool b && b);
        }

        if (type.IsEnum)
        {
            var options = Enum.GetNames(type);
            return SettingBuilder.Choice(property, Context.Localizer, options,
                value?.ToString() ?? options[0]);
        }

        if (IsNumeric(type))
        {
            var (min, max) = SettingMetadata.GetRange(property);
            var number = value == null ? 0 : Convert.ToDouble(value, CultureInfo.InvariantCulture);
            return SettingBuilder.Number(property, Context.Localizer, number, min, max);
        }

        return null;
    }

    private IEnumerable<SettingDef> GetActionSettings()
    {
        foreach (var method in GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance))
        {
            var attribute = method.GetCustomAttribute<SettingActionAttribute>();
            if (attribute == null)
            {
                continue;
            }

            if (method.GetParameters().Length != 0)
            {
                continue;
            }

            if (method.ReturnType != typeof(void) && !typeof(Task).IsAssignableFrom(method.ReturnType))
            {
                continue;
            }

            yield return SettingBuilder.Action(
                method.Name,
                SettingMetadata.GetHeader(Context.Localizer, method),
                SettingMetadata.GetDescription(Context.Localizer, method),
                SettingMetadata.GetButtonText(Context.Localizer, method, attribute.ButtonText),
                CreateActionDelegate(method));
        }
    }

    private Func<string, Task> CreateActionDelegate(MethodInfo method)
    {
        return async _ =>
        {
            try
            {
                if (method.Invoke(this, null) is Task task)
                {
                    await task.ConfigureAwait(false);
                }
            }
            catch (TargetInvocationException ex) when (ex.InnerException != null)
            {
                ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            }
        };
    }

    private static bool IsNumeric(Type type)
    {
        return Type.GetTypeCode(type) is TypeCode.Byte or TypeCode.SByte
            or TypeCode.Int16 or TypeCode.UInt16
            or TypeCode.Int32 or TypeCode.UInt32
            or TypeCode.Int64 or TypeCode.UInt64
            or TypeCode.Single or TypeCode.Double
            or TypeCode.Decimal;
    }
}
