using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

using IconType = FluentIcons.Common.Symbol;
namespace BetterLyrics.WinUI3.Controls;

public sealed partial class EmptyStateControl : UserControl
{
    public static readonly DependencyProperty IconProperty =
        DependencyProperty.Register(nameof(Icon), typeof(IconType?), typeof(EmptyStateControl),
            new PropertyMetadata(null));

    public static readonly DependencyProperty TextProperty =
        DependencyProperty.Register(nameof(Text), typeof(string), typeof(EmptyStateControl),
            new PropertyMetadata(string.Empty, OnTextChanged));

    public EmptyStateControl()
    {
        InitializeComponent();
    }

    public IconType? Icon
    {
        get => (IconType?)GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    public IconType DisplayIcon => Icon ?? default;

    public Visibility HasIcon => Icon is null ? Visibility.Collapsed : Visibility.Visible;

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    private static void OnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (EmptyStateControl)d;
        control.MessageTextBlock.Visibility = string.IsNullOrEmpty(e.NewValue as string)
            ? Visibility.Collapsed
            : Visibility.Visible;
    }
}
