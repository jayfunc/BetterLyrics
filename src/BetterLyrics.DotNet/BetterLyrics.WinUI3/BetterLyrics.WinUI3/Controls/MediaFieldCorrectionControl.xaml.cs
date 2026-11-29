using BetterLyrics.Core.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;

namespace BetterLyrics.WinUI3.Controls;

public sealed partial class MediaFieldCorrectionControl : BaseUserControl
{
    public PlaybackSettingsControlViewModel ViewModel => (PlaybackSettingsControlViewModel)DataContext;

    public MediaFieldCorrectionControl()
    {
        InitializeComponent();
    }

    protected override void BindGeneratedControls()
    {
        Bindings?.Update();
    }

    protected override void UnbindGeneratedControls()
    {
        Bindings?.StopTracking();
    }

    private async void ManageRules_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new MediaFieldCorrectionDialog(ViewModel) { XamlRoot = XamlRoot };
        await dialog.ShowAsync();
    }
}