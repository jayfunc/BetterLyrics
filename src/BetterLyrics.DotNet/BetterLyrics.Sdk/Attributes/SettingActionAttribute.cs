namespace BetterLyrics.Sdk.Attributes;

/// <summary>
/// Renders a parameterless <see langword="void"/> or <see cref="System.Threading.Tasks.Task"/> method
/// as a button in the plugin settings page. A
/// <see cref="System.ComponentModel.DataAnnotations.DisplayAttribute"/> can supply the label and description.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class SettingActionAttribute(string? buttonText = null) : Attribute
{
    public string? ButtonText { get; } = buttonText;
}
