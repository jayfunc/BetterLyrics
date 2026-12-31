using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Models.Settings;
using BetterLyrics.Core.ViewModels;
using BetterLyrics.WinUI3.Helpers;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace BetterLyrics.WinUI3.Controls;

public sealed partial class PluginManagerControl : BaseUserControl
{
    public PluginManagerControlViewModel ViewModel => (PluginManagerControlViewModel)DataContext;

    public PluginManagerControl()
    {
        InitializeComponent();
        DataContext = Ioc.Default.GetRequiredService<PluginManagerControlViewModel>();

        var localizationService = Ioc.Default.GetRequiredService<ILocalizationService>();
        PageHeader.Title = localizationService.GetLocalizedString("PluginManagerControlTitle/Text");
    }

    protected override void BindGeneratedControls()
    {
        Bindings?.Update();
    }

    protected override void UnbindGeneratedControls()
    {
        Bindings?.StopTracking();
    }

    private async void UninstallPluginButton_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not PluginInfo pluginInfo)
        {
            return;
        }

        if (pluginInfo.Plugin is not { } plugin)
        {
            return;
        }

        var localizationService = Ioc.Default.GetRequiredService<ILocalizationService>();
        var confirmed = await ConfirmDialogHelper.ShowConfirmAsync(
            XamlRoot,
            string.Format(
                localizationService.GetLocalizedString("PluginUninstallConfirmTitle"),
                string.IsNullOrWhiteSpace(plugin.Title) ? plugin.Id : plugin.Title),
            localizationService.GetLocalizedString("PluginUninstallConfirmDescription"));
        if (!confirmed)
        {
            return;
        }

        ViewModel.UninstallPluginCommand.Execute(plugin);
    }
}