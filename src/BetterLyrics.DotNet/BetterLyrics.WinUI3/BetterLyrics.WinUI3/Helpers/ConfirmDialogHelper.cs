using BetterLyrics.Core.Interfaces.Services;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Threading.Tasks;

namespace BetterLyrics.WinUI3.Helpers;

public static class ConfirmDialogHelper
{
    public static Task<bool> ShowDeleteConfirmAsync(XamlRoot? xamlRoot, string? itemName)
    {
        var localizationService = Ioc.Default.GetRequiredService<ILocalizationService>();

        return ShowConfirmAsync(
            xamlRoot,
            localizationService.GetLocalizedString("DeleteConfirmTitle"),
            string.Format(
                localizationService.GetLocalizedString("DeleteConfirmDescription"),
                itemName ?? string.Empty));
    }

    public static async Task<bool> ShowConfirmAsync(XamlRoot? xamlRoot, string title, string content)
    {
        if (xamlRoot == null)
        {
            return false;
        }

        var localizationService = Ioc.Default.GetRequiredService<ILocalizationService>();

        var dialog = new ContentDialog
        {
            XamlRoot = xamlRoot,
            Style = (Style?)Application.Current.Resources["DefaultContentDialogStyle"],
            Title = title,
            Content = content,
            PrimaryButtonText = localizationService.GetLocalizedString("Confirm"),
            CloseButtonText = localizationService.GetLocalizedString("Cancel"),
            DefaultButton = ContentDialogButton.Primary
        };

        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }
}
