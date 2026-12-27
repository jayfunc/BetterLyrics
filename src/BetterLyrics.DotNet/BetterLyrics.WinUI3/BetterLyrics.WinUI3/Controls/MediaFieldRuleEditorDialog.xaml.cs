using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Models.Settings;
using BetterLyrics.Core.ViewModels;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.ComponentModel;

namespace BetterLyrics.WinUI3.Controls;

public sealed partial class MediaFieldRuleEditorDialog : ContentDialog
{
    private readonly ILocalizationService _localizationService =
        Ioc.Default.GetRequiredService<ILocalizationService>();

    private readonly PlaybackSettingsControlViewModel _viewModel;
    private readonly MediaFieldRuleEditorViewModel _editor;
    private readonly MediaFieldMappingRule? _editingRule;

    public MediaFieldRuleEditorDialog(PlaybackSettingsControlViewModel viewModel, MediaFieldMappingRule? editingRule = null)
    {
        _viewModel = viewModel;
        _editingRule = editingRule;

        InitializeComponent();

        Title = _localizationService.GetLocalizedString(
            editingRule == null ? "MediaFieldCorrectionAddCustom/Content" : "MediaFieldCorrectionEditRule/Content");

        _editor = viewModel.CreateFieldCorrectionRuleEditor(editingRule ?? viewModel.CreateFieldCorrectionRule());
        _editor.PropertyChanged += Editor_PropertyChanged;

        EditorView.DataContext = _editor;
        PrimaryButtonText = _localizationService.GetLocalizedString("Confirm");
        CloseButtonText = _localizationService.GetLocalizedString("Cancel");
        IsPrimaryButtonEnabled = _editor.CanSave;

        Opened += EditorDialog_Opened;
    }

    private void EditorDialog_Opened(ContentDialog sender, ContentDialogOpenedEventArgs args)
    {
        PatternBox.Focus(FocusState.Programmatic);
    }

    private void Editor_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MediaFieldRuleEditorViewModel.CanSave))
        {
            IsPrimaryButtonEnabled = _editor.CanSave;
        }
    }

    private void Dialog_PrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        if (!_editor.CanSave)
        {
            args.Cancel = true;
            return;
        }

        if (_editingRule == null)
        {
            _viewModel.AddFieldCorrectionRule(_editor.Rule);
        }
        else
        {
            _editingRule.CopyFrom(_editor.Rule);
            _viewModel.RefreshFieldCorrectionPreview();
        }
    }

    private void Dialog_Closed(ContentDialog sender, ContentDialogClosedEventArgs args)
    {
        _editor.PropertyChanged -= Editor_PropertyChanged;
        Opened -= EditorDialog_Opened;
    }
}
