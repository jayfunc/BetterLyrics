using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.WinUI3.Helpers;
using BetterLyrics.WinUI3.Views;
using System.Linq;
using System.Threading.Tasks;

namespace BetterLyrics.WinUI3.Providers;

/// <summary>
/// Singleton Provider
/// </summary>
public class ConfirmDialogProvider : IConfirmDialogProvider
{
    private readonly IWindowManagerProvider _windowManagerProvider;

    public ConfirmDialogProvider(IWindowManagerProvider windowManagerProvider)
    {
        _windowManagerProvider = windowManagerProvider;
    }

    public Task<bool> ShowConfirmAsync(string title, string content)
    {
        var xamlRoot = _windowManagerProvider.GetWindow<SettingsWindow>()?.Content.XamlRoot ??
                       _windowManagerProvider.GetWindows<NowPlayingWindow>().FirstOrDefault()?.Content.XamlRoot;

        return ConfirmDialogHelper.ShowConfirmAsync(xamlRoot, title, content);
    }
}
