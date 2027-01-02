using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using System;

namespace BetterLyrics.WinUI3.Controls;

public sealed partial class SaveStatusIndicator : UserControl
{
    private static readonly TimeSpan FadeDuration = TimeSpan.FromMilliseconds(150);

    public static readonly DependencyProperty IsSavingProperty =
        DependencyProperty.Register(nameof(IsSaving), typeof(bool), typeof(SaveStatusIndicator),
            new PropertyMetadata(false, OnStatePropertyChanged));

    public static readonly DependencyProperty ShowSavedProperty =
        DependencyProperty.Register(nameof(ShowSaved), typeof(bool), typeof(SaveStatusIndicator),
            new PropertyMetadata(false, OnStatePropertyChanged));

    private Storyboard? _savingStoryboard;
    private Storyboard? _savedStoryboard;

    public SaveStatusIndicator()
    {
        InitializeComponent();
    }

    public bool IsSaving
    {
        get => (bool)GetValue(IsSavingProperty);
        set => SetValue(IsSavingProperty, value);
    }

    public bool ShowSaved
    {
        get => (bool)GetValue(ShowSavedProperty);
        set => SetValue(ShowSavedProperty, value);
    }

    private static void OnStatePropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((SaveStatusIndicator)d).UpdateVisualState();
    }

    private void UpdateVisualState()
    {
        AnimatePanel(SavingPanel, ref _savingStoryboard, IsSaving);
        AnimatePanel(SavedPanel, ref _savedStoryboard, !IsSaving && ShowSaved);
    }

    private bool ShouldShowPanel(StackPanel panel)
    {
        return panel == SavingPanel ? IsSaving : !IsSaving && ShowSaved;
    }

    private void AnimatePanel(StackPanel panel, ref Storyboard? currentStoryboard, bool show)
    {
        var currentOpacity = panel.Opacity;

        currentStoryboard?.Stop();
        currentStoryboard = null;
        panel.Opacity = currentOpacity;

        if (show)
        {
            panel.Visibility = Visibility.Visible;

            if (panel.Opacity >= 0.99)
            {
                return;
            }

            currentStoryboard = StartOpacityAnimation(panel, panel.Opacity, 1, null);
        }
        else
        {
            if (panel.Visibility == Visibility.Collapsed)
            {
                return;
            }

            if (panel.Opacity <= 0.01)
            {
                panel.Visibility = Visibility.Collapsed;
                return;
            }

            currentStoryboard = StartOpacityAnimation(panel, panel.Opacity, 0, () =>
            {
                if (!ShouldShowPanel(panel))
                {
                    panel.Visibility = Visibility.Collapsed;
                }
            });
        }
    }

    private static Storyboard StartOpacityAnimation(UIElement target, double from, double to, Action? completed)
    {
        var animation = new DoubleAnimation
        {
            From = from,
            To = to,
            Duration = FadeDuration
        };

        Storyboard.SetTarget(animation, target);
        Storyboard.SetTargetProperty(animation, "Opacity");

        var storyboard = new Storyboard();
        storyboard.Children.Add(animation);

        if (completed != null)
        {
            storyboard.Completed += (_, _) => completed();
        }

        storyboard.Begin();
        return storyboard;
    }
}
