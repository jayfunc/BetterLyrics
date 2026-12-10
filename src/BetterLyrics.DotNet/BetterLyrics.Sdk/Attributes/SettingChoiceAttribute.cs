namespace BetterLyrics.Sdk.Attributes;

/// <summary>
/// Renders a string property as a ComboBox with the given options.
/// The property value itself is what gets persisted.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class SettingChoiceAttribute(params string[] options) : Attribute
{
    public IReadOnlyList<string> Options { get; } = options;
}
