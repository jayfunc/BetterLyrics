using BetterLyrics.Sdk.Interfaces.Plugins;
using BetterLyrics.Sdk.Models.SettingsSchema;
using System.ComponentModel.DataAnnotations;
using System.Reflection;

namespace BetterLyrics.Sdk.Helpers;

/// <summary>
/// Resolves setting labels in this order: plugin Langs files, <see cref="DisplayAttribute"/>,
/// then a readable fallback. A missing plugin translation is returned by the host as the key
/// itself, so an unchanged key means "not translated".
/// </summary>
internal static class SettingMetadata
{
    public static string GetHeader(ILocalizer localizer, MemberInfo member, string? fallback = null)
    {
        var localized = localizer[$"Settings.{member.Name}.Label"];
        if (IsTranslated(localized, member.Name))
        {
            return localized;
        }

        var displayName = member.GetCustomAttribute<DisplayAttribute>()?.GetName();
        if (!string.IsNullOrWhiteSpace(displayName))
        {
            return displayName;
        }

        return string.IsNullOrWhiteSpace(fallback) ? member.Name : fallback;
    }

    public static string GetDescription(ILocalizer localizer, MemberInfo member)
    {
        var localized = localizer[$"Settings.{member.Name}.Desc"];
        if (IsTranslated(localized, member.Name))
        {
            return localized;
        }

        return member.GetCustomAttribute<DisplayAttribute>()?.GetDescription() ?? string.Empty;
    }

    public static string GetButtonText(ILocalizer localizer, MemberInfo member, string? fallback)
    {
        var localized = localizer[$"Settings.{member.Name}.Button"];
        if (IsTranslated(localized, member.Name))
        {
            return localized;
        }

        return string.IsNullOrWhiteSpace(fallback) ? GetHeader(localizer, member) : fallback;
    }

    public static bool IsPassword(PropertyInfo property)
    {
        return property.GetCustomAttribute<DataTypeAttribute>()?.DataType == DataType.Password;
    }

    public static (double Min, double Max) GetRange(PropertyInfo property)
    {
        var range = property.GetCustomAttribute<RangeAttribute>();
        if (range != null)
        {
            try
            {
                return (Convert.ToDouble(range.Minimum), Convert.ToDouble(range.Maximum));
            }
            catch
            {
                // Non-numeric ranges are not meaningful for NumberBox; fall back to the defaults.
            }
        }

        return (NumberSettingDef.DefaultMin, NumberSettingDef.DefaultMax);
    }

    private static bool IsTranslated(string value, string memberName)
    {
        return !string.IsNullOrWhiteSpace(value) && value != $"Settings.{memberName}.Label" &&
               value != $"Settings.{memberName}.Desc" && value != $"Settings.{memberName}.Button";
    }
}
