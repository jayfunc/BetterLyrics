using BetterLyrics.Core.Models.Settings;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace BetterLyrics.WinUI3.Controls;

public sealed partial class VisualStyleSettingsControl : UserControl
{
    public static readonly DependencyProperty VisualStyleSettingsProperty =
        DependencyProperty.Register(nameof(VisualStyleSettings), typeof(VisualStyleSettings),
            typeof(VisualStyleSettingsControl), new PropertyMetadata(default));

    public VisualStyleSettings VisualStyleSettings
    {
        get => (VisualStyleSettings)GetValue(VisualStyleSettingsProperty);
        set => SetValue(VisualStyleSettingsProperty, value);
    }

    public VisualStyleSettingsControl()
    {
        InitializeComponent();
    }
}
