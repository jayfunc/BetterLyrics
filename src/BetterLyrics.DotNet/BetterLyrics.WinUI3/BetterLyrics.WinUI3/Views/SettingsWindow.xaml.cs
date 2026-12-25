using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Models;
using BetterLyrics.WinUI3.Extensions;
using Microsoft.UI.Xaml;
using System.Threading.Tasks;

namespace BetterLyrics.WinUI3.Views;

public sealed partial class SettingsWindow : BaseWindow
{
    public SettingsWindow()
    {
        InitializeComponent();
        this.Init("SettingsPageTitle");
    }

    public async Task NavigateToSettingAsync(SettingSearchItem item)
    {
        if (!SettingsPageView.IsLoaded)
        {
            var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void OnLoaded(object sender, RoutedEventArgs e)
            {
                SettingsPageView.Loaded -= OnLoaded;
                loaded.TrySetResult();
            }
            SettingsPageView.Loaded += OnLoaded;
            await loaded.Task;
        }

        await SettingsPageView.NavigateToSettingAsync(item);
    }

    private void MusicGalleryButton_Click(object sender, RoutedEventArgs e)
    {
        _windowManagerProvider.OpenOrShowWindow(WindowType.MusicGalleryWindow);
    }

    private void LyricsWindowSwitchButton_Click(object sender, RoutedEventArgs e)
    {
        _windowManagerProvider.OpenOrShowWindow(WindowType.LyricsWindowSwitchWindow);
    }
}