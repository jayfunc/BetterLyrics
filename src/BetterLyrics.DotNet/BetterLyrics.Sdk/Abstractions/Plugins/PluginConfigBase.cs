using BetterLyrics.Sdk.Enums;
using BetterLyrics.Sdk.Interfaces.Plugins;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace BetterLyrics.Sdk.Abstractions.Plugins;

public abstract class PluginConfigBase
{
    private IConfigurator? _configurator;

    public void BindConfigurator(IConfigurator configurator)
    {
        _configurator = configurator;
    }

    protected T Get<T>(T defaultValue = default!, [CallerMemberName] string? key = null)
    {
        if (_configurator == null)
        {
            return defaultValue;
        }

        try
        {
            var raw = _configurator.Get(key ?? string.Empty, defaultValue!);
            if (raw is null)
            {
                return defaultValue;
            }

            if (raw is T typed)
            {
                return typed;
            }

            if (raw is JsonElement element)
            {
                return ConvertJsonElement(element, defaultValue);
            }

            if (typeof(T).IsEnum)
            {
                return (T)Enum.Parse(typeof(T), raw.ToString() ?? string.Empty, true);
            }

            return (T)Convert.ChangeType(raw, typeof(T), CultureInfo.InvariantCulture);
        }
        catch
        {
            return defaultValue;
        }
    }

    protected void Set<T>(T value, [CallerMemberName] string? key = null)
    {
        var configurator = _configurator ??
                           throw new InvalidOperationException(
                               "Configurator is not bound yet. Do not write configuration in the constructor.");

        configurator.Set(key ?? string.Empty, value!, ConfigChangedBy.Plugin);
    }

    private static T ConvertJsonElement<T>(JsonElement element, T defaultValue)
    {
        if (element.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return defaultValue;
        }

        try
        {
            if (typeof(T) == typeof(string))
            {
                return (T)(object)(element.GetString() ?? string.Empty);
            }

            if (typeof(T).IsEnum)
            {
                return (T)Enum.Parse(typeof(T), element.GetString() ?? string.Empty, true);
            }

            if (typeof(T) == typeof(bool) && element.ValueKind is JsonValueKind.True or JsonValueKind.False)
            {
                return (T)(object)element.GetBoolean();
            }

            if (IsNumeric(typeof(T)))
            {
                return (T)Convert.ChangeType(element.GetDouble(), typeof(T), CultureInfo.InvariantCulture);
            }

            return JsonSerializer.Deserialize<T>(element.GetRawText()) ?? defaultValue;
        }
        catch
        {
            return defaultValue;
        }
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
