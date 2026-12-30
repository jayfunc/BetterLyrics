using BetterLyrics.Core.Enums;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using System;
using Windows.System;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

using IconType = FluentIcons.Common.Symbol;
namespace BetterLyrics.WinUI3.Controls;

public sealed partial class InfoTag : UserControl
{
    public static readonly DependencyProperty TextProperty =
        DependencyProperty.Register(nameof(Text), typeof(string), typeof(InfoTag),
            new PropertyMetadata(string.Empty, OnDependencyPropertyChanged));

    public static readonly DependencyProperty IconProperty =
        DependencyProperty.Register(nameof(Icon), typeof(IconType?), typeof(InfoTag),
            new PropertyMetadata(null, OnDependencyPropertyChanged));

    public static readonly DependencyProperty LinkProperty =
        DependencyProperty.Register(nameof(Link), typeof(string), typeof(InfoTag),
            new PropertyMetadata(string.Empty, OnDependencyPropertyChanged));

    public static readonly DependencyProperty ThemeProperty =
        DependencyProperty.Register(nameof(Theme), typeof(InfoTagTheme), typeof(InfoTag),
            new PropertyMetadata(InfoTagTheme.Default, OnDependencyPropertyChanged));

    public static readonly DependencyProperty IsInactiveProperty =
        DependencyProperty.Register(nameof(IsInactive), typeof(bool), typeof(InfoTag),
            new PropertyMetadata(false, OnDependencyPropertyChanged));

    public static readonly DependencyProperty ValueProperty =
        DependencyProperty.Register(nameof(Value), typeof(string), typeof(InfoTag),
            new PropertyMetadata(string.Empty, OnDependencyPropertyChanged));

    public static readonly DependencyProperty ValueMaxWidthProperty =
        DependencyProperty.Register(nameof(ValueMaxWidth), typeof(double), typeof(InfoTag),
            new PropertyMetadata(double.PositiveInfinity, OnDependencyPropertyChanged));

    public static readonly DependencyProperty LeadingIndicatorProperty =
        DependencyProperty.Register(nameof(LeadingIndicator), typeof(bool), typeof(InfoTag),
            new PropertyMetadata(false, OnDependencyPropertyChanged));

    public InfoTag()
    {
        InitializeComponent();
        Loaded += (s, e) =>
        {
            UpdateThemeColors();
            UpdateDisabledVisuals();
        };
        IsEnabledChanged += (s, e) =>
        {
            UpdateDisabledVisuals();
        };
    }

    private void UpdateDisabledVisuals()
    {
        var isInactive = !IsEnabled || IsInactive;
        Opacity = isInactive ? 0.6 : 1.0;
        if (DisabledStrikethrough != null)
        {
            DisabledStrikethrough.Visibility = isInactive ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public IconType? Icon
    {
        get => (IconType?)GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    public string Link
    {
        get => (string)GetValue(LinkProperty);
        set => SetValue(LinkProperty, value);
    }

    public InfoTagTheme Theme
    {
        get => (InfoTagTheme)GetValue(ThemeProperty);
        set => SetValue(ThemeProperty, value);
    }

    public bool IsInactive
    {
        get => (bool)GetValue(IsInactiveProperty);
        set => SetValue(IsInactiveProperty, value);
    }

    public string Value
    {
        get => (string)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public double ValueMaxWidth
    {
        get => (double)GetValue(ValueMaxWidthProperty);
        set => SetValue(ValueMaxWidthProperty, value);
    }

    public bool LeadingIndicator
    {
        get => (bool)GetValue(LeadingIndicatorProperty);
        set => SetValue(LeadingIndicatorProperty, value);
    }

    public IconType DisplayIcon => Icon ?? default;
    public Visibility HasIcon => Icon is null ? Visibility.Collapsed : Visibility.Visible;
    public Visibility HasText => string.IsNullOrEmpty(Text) ? Visibility.Collapsed : Visibility.Visible;
    public Visibility HasValue => string.IsNullOrEmpty(Value) ? Visibility.Collapsed : Visibility.Visible;
    public Visibility IndicatorVisibility => LeadingIndicator ? Visibility.Visible : Visibility.Collapsed;

    private bool HasLink => !string.IsNullOrEmpty(Link);

    private Brush _hoverBackground;
    private Brush _normalBackground;

    private void UpdateThemeColors()
    {
        string backgroundKey = "CardBackgroundFillColorDefaultBrush";
        string borderKey = "CardStrokeColorDefaultBrush";
        string foregroundKey = "TextFillColorSecondaryBrush";
        string valueForegroundKey = "TextFillColorPrimaryBrush";
        string hoverBackgroundKey = "CardBackgroundFillColorSecondaryBrush";

        switch (Theme)
        {
            case InfoTagTheme.Default:
                break;
            case InfoTagTheme.Accent:
                backgroundKey = "AccentFillColorDefaultBrush";
                borderKey = "AccentFillColorDefaultBrush";
                foregroundKey = "TextOnAccentFillColorPrimaryBrush";
                valueForegroundKey = foregroundKey;
                hoverBackgroundKey = "AccentFillColorSecondaryBrush";
                break;
            case InfoTagTheme.Success:
                backgroundKey = "SystemFillColorSuccessBackgroundBrush";
                borderKey = "SystemFillColorSuccessBrush";
                foregroundKey = "SystemFillColorSuccessBrush";
                valueForegroundKey = foregroundKey;
                hoverBackgroundKey = "SystemFillColorSuccessBackgroundBrush";
                break;
            case InfoTagTheme.Warning:
                backgroundKey = "SystemFillColorCautionBackgroundBrush";
                borderKey = "SystemFillColorCautionBrush";
                foregroundKey = "SystemFillColorCautionBrush";
                valueForegroundKey = foregroundKey;
                hoverBackgroundKey = "SystemFillColorCautionBackgroundBrush";
                break;
            case InfoTagTheme.Error:
                backgroundKey = "SystemFillColorCriticalBackgroundBrush";
                borderKey = "SystemFillColorCriticalBrush";
                foregroundKey = "SystemFillColorCriticalBrush";
                valueForegroundKey = foregroundKey;
                hoverBackgroundKey = "SystemFillColorCriticalBackgroundBrush";
                break;
        }

        if (Application.Current.Resources.TryGetValue(backgroundKey, out var bg) && bg is Brush bgBrush)
        {
            BadgeBorder.Background = bgBrush;
        }
        if (Application.Current.Resources.TryGetValue(borderKey, out var border) && border is Brush borderBrush)
        {
            BadgeBorder.BorderBrush = borderBrush;
        }
        if (Application.Current.Resources.TryGetValue(foregroundKey, out var fg) && fg is Brush fgBrush)
        {
            TagText.Foreground = fgBrush;
            TagIcon.Foreground = fgBrush;
        }
        if (Application.Current.Resources.TryGetValue(valueForegroundKey, out var vfg) && vfg is Brush vfgBrush)
        {
            TagValue.Foreground = vfgBrush;
        }

        _hoverBackground =
            Application.Current.Resources.TryGetValue(hoverBackgroundKey, out var hbg) && hbg is Brush hbgBrush ? hbgBrush : BadgeBorder.Background;
        _normalBackground = BadgeBorder.Background;
    }

    private static void OnDependencyPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is InfoTag tag)
        {
            if (tag.HasLink)
            {
                tag.ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.Hand);
            }
            else
            {
                tag.ProtectedCursor = null;
            }

            if (e.Property == ThemeProperty)
            {
                tag.UpdateThemeColors();
            }
            else if (e.Property == IsInactiveProperty)
            {
                tag.UpdateDisabledVisuals();
            }

            tag.Bindings.Update();
        }
    }

    private void OnPointerEntered(object sender, PointerRoutedEventArgs e)
    {
        if (HasLink && _hoverBackground != null)
        {
            BadgeBorder.Background = _hoverBackground;
        }
    }

    private void OnPointerExited(object sender, PointerRoutedEventArgs e)
    {
        if (HasLink && _normalBackground != null)
        {
            BadgeBorder.Background = _normalBackground;
        }
    }

    private async void OnTapped(object sender, TappedRoutedEventArgs e)
    {
        if (HasLink && Uri.TryCreate(Link, UriKind.Absolute, out var uri))
        {
            await Launcher.LaunchUriAsync(uri);
        }
    }
}