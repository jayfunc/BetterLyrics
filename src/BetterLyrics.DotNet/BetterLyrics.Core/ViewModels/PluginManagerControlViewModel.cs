using BetterLyrics.Core.Constants;
using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Interfaces.ViewModels;
using BetterLyrics.Core.Models.Settings;
using BetterLyrics.Sdk.Interfaces.Plugins;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BetterLyrics.Core.ViewModels;

/// <summary>
/// Transient ViewModel
/// </summary>
public partial class PluginManagerControlViewModel : ObservableObject, ITransientViewModel
{
    private readonly IGlobalToastProvider _globalToastProvider;
    private readonly IConfirmDialogProvider _confirmDialogProvider;
    private readonly ILocalizationService _localizationService;
    private readonly IPluginService _pluginService;
    private readonly ISettingsService _settingsService;
    private readonly IWindowManagerProvider _windowManagerProvider;
    private readonly IFilePickerProvider _filePickerProvider;
    private readonly ILogger<PluginManagerControlViewModel> _logger;

    public PluginManagerControlViewModel(IPluginService pluginService, ISettingsService settingsService,
        IGlobalToastProvider globalToastProvider, IConfirmDialogProvider confirmDialogProvider,
        ILocalizationService localizationService,
        IWindowManagerProvider windowManagerProvider, IFilePickerProvider filePickerProvider,
        ILogger<PluginManagerControlViewModel> logger)
    {
        _pluginService = pluginService;
        _settingsService = settingsService;
        _globalToastProvider = globalToastProvider;
        _confirmDialogProvider = confirmDialogProvider;
        _localizationService = localizationService;
        _windowManagerProvider = windowManagerProvider;
        _filePickerProvider = filePickerProvider;
        _logger = logger;
        AppSettings = _settingsService.AppSettings;
    }

    [ObservableProperty][NotifyPropertyChangedFor(nameof(IsListEmpty))] public partial AppSettings AppSettings { get; set; }

    public bool IsListEmpty => AppSettings.PluginsInfo.Count == 0;

    [RelayCommand]
    private async Task InstallPluginAsync()
    {
        var (_, filePath) = await _filePickerProvider.PickSingleFileAsync([".blp"], WindowType.SettingsWindow);
        await InstallPluginAsync(filePath);
    }

    public async Task InstallPluginAsync(string? filePath)
    {
        if (filePath == null)
        {
            return;
        }

        try
        {
            var pluginId = PluginMetadataHelper.IdentifyPluginIdFromPackage(filePath);
            if (pluginId != null && !PluginNaming.IsValid(pluginId))
            {
                var confirmed = await _confirmDialogProvider.ShowConfirmAsync(
                    _localizationService.GetLocalizedString("PluginNonStandardNameConfirmTitle"),
                    string.Format(
                        _localizationService.GetLocalizedString("PluginNonStandardNameConfirmDescription"),
                        pluginId));

                if (!confirmed)
                {
                    return;
                }
            }

            var isUpdate = pluginId != null && AppSettings.PluginsInfo.Any(p => p.Id == pluginId);
            var installConfirmed = await _confirmDialogProvider.ShowConfirmAsync(
                string.Format(
                    _localizationService.GetLocalizedString(isUpdate ? "PluginUpdateConfirmTitle" : "PluginInstallConfirmTitle"),
                    pluginId ?? Path.GetFileNameWithoutExtension(filePath)),
                _localizationService.GetLocalizedString(isUpdate ? "PluginUpdateConfirmDescription" : "PluginInstallConfirmDescription"));

            if (!installConfirmed)
            {
                return;
            }

            _pluginService.InstallPlugin(filePath);

            // 确保程序已保存设置
            await Task.Delay(Time.DebounceTimeout * 2);

            _windowManagerProvider.RestartApp();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to install plugin from {Path}.", filePath);
            _globalToastProvider.Show("PluginInstallFailed", ex.Message, MessageSeverity.Error);
        }
    }

    [RelayCommand]
    private async Task UninstallPluginAsync(IPlugin plugin)
    {
        try
        {
            _pluginService.UninstallPlugin(plugin.Id);

            // 确保程序已保存设置
            await Task.Delay(Time.DebounceTimeout * 2);

            _windowManagerProvider.RestartApp();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to uninstall plugin {PluginId}.", plugin.Id);
            _globalToastProvider.Show("PluginUninstallFailed", ex.Message, MessageSeverity.Error);
        }
    }
}