using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Interfaces.Providers;
using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Models.Settings;
using BetterLyrics.Sdk.Models.SettingsSchema;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.WinUI.Controls;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using TextBox = Microsoft.UI.Xaml.Controls.TextBox;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace BetterLyrics.WinUI3.Controls;

public sealed partial class PluginItemControl : UserControl
{
    public static readonly DependencyProperty PluginInfoProperty =
        DependencyProperty.Register(nameof(PluginInfo), typeof(PluginInfo), typeof(PluginItemControl),
            new PropertyMetadata(null, OnPluginInfoChanged));

    private readonly IGlobalToastProvider _globalToastProvider;
    private readonly ILogger<PluginItemControl> _logger;
    private readonly IPluginService _pluginService;
    private PluginInfo? _boundInfo;

    public PluginInfo PluginInfo
    {
        get => (PluginInfo)GetValue(PluginInfoProperty);
        set => SetValue(PluginInfoProperty, value);
    }

    public event RoutedEventHandler? UninstallClicked;

    public PluginItemControl()
    {
        InitializeComponent();
        _pluginService = Ioc.Default.GetRequiredService<IPluginService>();
        _globalToastProvider = Ioc.Default.GetRequiredService<IGlobalToastProvider>();
        _logger = Ioc.Default.GetRequiredService<ILogger<PluginItemControl>>();

        Loaded += (_, _) => SubscribeToBoundInfo();
        Unloaded += (_, _) => UnsubscribeFromBoundInfo();
    }

    private static void OnPluginInfoChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not PluginItemControl control)
        {
            return;
        }

        control.UnsubscribeFromBoundInfo();
        control._boundInfo = e.NewValue as PluginInfo;
        control.SubscribeToBoundInfo();
        control.RebuildItems();
    }

    private void SubscribeToBoundInfo()
    {
        if (_boundInfo == null)
        {
            return;
        }

        _boundInfo.PropertyChanged -= PluginInfo_PropertyChanged;
        _boundInfo.PropertyChanged += PluginInfo_PropertyChanged;
    }

    private void UnsubscribeFromBoundInfo()
    {
        if (_boundInfo == null)
        {
            return;
        }

        _boundInfo.PropertyChanged -= PluginInfo_PropertyChanged;
    }

    private void PluginInfo_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PluginInfo.IsEnabled) or nameof(PluginInfo.IsInitialized))
        {
            RebuildItems();
        }
    }

    private void RebuildItems()
    {
        RootExpander.Items.Clear();

        if (PluginInfo is not { IsEnabled: true, IsInitialized: true })
        {
            return;
        }

        var configDict = PluginInfo.Plugin?.GetSettingDefDict();
        if (configDict == null)
        {
            return;
        }

        foreach (var kvp in configDict)
        {
            var dynamicCard = CreateSettingCard(kvp);
            if (dynamicCard != null)
            {
                RootExpander.Items.Add(dynamicCard);
            }
        }
    }

    private SettingsCard? CreateSettingCard(KeyValuePair<string, SettingDef> kvp)
    {
        var def = kvp.Value;
        var currentVal = def.Value;

        FrameworkElement? inputControl = null;

        switch (def)
        {
            case TextSettingDef { IsPassword: true }:
                var passwordBox = new PasswordBox
                {
                    Password = currentVal?.ToString() ?? "",
                    MinWidth = 200
                };
                passwordBox.PasswordChanged += (s, e) => UpdateSetting(def.Key, passwordBox.Password);
                inputControl = passwordBox;
                break;

            case TextSettingDef txt:
                var textBox = new TextBox
                {
                    Text = currentVal?.ToString() ?? "",
                    MinWidth = 200
                };
                textBox.TextChanged += (s, e) => UpdateSetting(def.Key, textBox.Text);
                inputControl = textBox;
                break;

            case BoolSettingDef b:
                var toggle = new ToggleSwitch { IsOn = Convert.ToBoolean(currentVal) };
                toggle.Toggled += (s, e) => UpdateSetting(def.Key, toggle.IsOn);
                inputControl = toggle;
                break;

            case ChoiceSettingDef ch:
                var combo = new ComboBox { ItemsSource = ch.Options, MinWidth = 150 };
                combo.SelectedItem = currentVal?.ToString();
                if (combo.SelectedItem == null && ch.Options.Count > 0)
                {
                    combo.SelectedIndex = 0;
                }

                combo.SelectionChanged += (s, e) => UpdateSetting(def.Key, combo.SelectedItem);
                inputControl = combo;
                break;

            case NumberSettingDef num:
                var numBox = new NumberBox
                {
                    Value = Convert.ToDouble(currentVal),
                    Minimum = num.Min,
                    Maximum = num.Max,
                    SmallChange = num.Step,
                    LargeChange = num.Step * 10,
                    SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline,
                    MinWidth = 120
                };
                numBox.ValueChanged += (s, e) => UpdateSetting(def.Key, numBox.Value);
                inputControl = numBox;
                break;

            case ActionSettingDef act:
                var btn = new Button { Content = act.ButtonText };
                btn.Click += async (s, e) =>
                {
                    btn.IsEnabled = false;
                    try
                    {
                        await act.Action(act.Key);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Plugin setting action {Key} failed.", act.Key);
                        _globalToastProvider.Show("PluginActionFailed", ex.Message, MessageSeverity.Error);
                    }
                    finally
                    {
                        btn.IsEnabled = true;
                    }
                };
                inputControl = btn;
                break;
        }

        if (inputControl == null)
        {
            return null;
        }

        return new SettingsCard
        {
            Header = def.Header,
            Description = def.Description,
            Content = inputControl
        };
    }

    private void UpdateSetting(string key, object value)
    {
        try
        {
            _pluginService.SetSettingItem(PluginInfo.Id, key, value);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to persist plugin setting {Key}.", key);
            _globalToastProvider.Show("PluginSettingSaveFailed", ex.Message, MessageSeverity.Error);
        }
    }

    private void UninstallClick(object sender, RoutedEventArgs e)
    {
        UninstallClicked?.Invoke(this, e);
    }
}
