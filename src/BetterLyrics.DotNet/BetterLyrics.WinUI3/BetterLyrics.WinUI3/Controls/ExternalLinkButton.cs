using BetterLyrics.Core.Interfaces.Services;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace BetterLyrics.WinUI3.Controls;

public sealed partial class ExternalLinkButton : HyperlinkButton
{
    public ExternalLinkButton()
    {
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (NavigateUri is null || ToolTipService.GetToolTip(this) is not null)
        {
            return;
        }

        var localizationService = Ioc.Default.GetRequiredService<ILocalizationService>();
        ToolTipService.SetToolTip(this, localizationService.GetLocalizedString("ExternalLinkButtonToolTip"));
    }
}