using BetterLyrics.Sdk.Interfaces.Plugins;
using BetterLyrics.Sdk.Models.SettingsSchema;
using System.Reflection;

namespace BetterLyrics.Sdk.Helpers;

public static class SettingBuilder
{
    public static BoolSettingDef Bool(PropertyInfo propertyInfo, ILocalizer loc, bool value = false)
    {
        return new BoolSettingDef
        {
            Key = propertyInfo.Name,
            Header = SettingMetadata.GetHeader(loc, propertyInfo),
            Description = SettingMetadata.GetDescription(loc, propertyInfo),
            Value = value
        };
    }

    public static TextSettingDef Text(PropertyInfo propertyInfo, ILocalizer loc, string value = "",
        bool isPassword = false)
    {
        return new TextSettingDef
        {
            Key = propertyInfo.Name,
            Header = SettingMetadata.GetHeader(loc, propertyInfo),
            Description = SettingMetadata.GetDescription(loc, propertyInfo),
            Value = value,
            IsPassword = isPassword
        };
    }

    public static TextSettingDef Password(PropertyInfo propertyInfo, ILocalizer loc, string value = "")
    {
        return Text(propertyInfo, loc, value, true);
    }

    public static NumberSettingDef Number(PropertyInfo propertyInfo, ILocalizer loc, double value,
        double min = NumberSettingDef.DefaultMin, double max = NumberSettingDef.DefaultMax, double step = 1)
    {
        return new NumberSettingDef
        {
            Key = propertyInfo.Name,
            Header = SettingMetadata.GetHeader(loc, propertyInfo),
            Description = SettingMetadata.GetDescription(loc, propertyInfo),
            Value = value,
            Min = min,
            Max = max,
            Step = step
        };
    }

    public static ChoiceSettingDef Choice(PropertyInfo propertyInfo, ILocalizer loc, IReadOnlyList<string> options,
        string value)
    {
        return new ChoiceSettingDef
        {
            Key = propertyInfo.Name,
            Header = SettingMetadata.GetHeader(loc, propertyInfo),
            Description = SettingMetadata.GetDescription(loc, propertyInfo),
            Options = options,
            Value = value
        };
    }

    public static ActionSettingDef Action(string key, string header, string description, string buttonText,
        Func<string, Task> action)
    {
        return new ActionSettingDef
        {
            Key = key,
            Header = header,
            Description = description,
            ButtonText = buttonText,
            Action = action
        };
    }
}
