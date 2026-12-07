using BetterLyrics.Core.Interfaces.Services;
using BetterLyrics.Core.Models.Settings;
using BetterLyrics.Core.ViewModels;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.ComponentModel;
using System.Threading.Tasks;

namespace BetterLyrics.WinUI3.Controls;

public sealed partial class MediaFieldCorrectionDialog : ContentDialog
{
    private readonly ILocalizationService _localizationService =
        Ioc.Default.GetRequiredService<ILocalizationService>();

    public PlaybackSettingsControlViewModel ViewModel { get; }

    private MediaFieldRuleEditorViewModel? _editor;
    private MediaFieldMappingRule? _editingRule;
    private bool _isNewRule;
    private TaskCompletionSource<bool>? _confirmCompletion;

    public MediaFieldCorrectionDialog(PlaybackSettingsControlViewModel viewModel)
    {
        ViewModel = viewModel;

        InitializeComponent();

        Title = _localizationService.GetLocalizedString("MediaFieldCorrectionDialogTitle");
        EnterListMode();

        ViewModel.RefreshFieldCorrectionPreview();
    }

    private void EnterListMode()
    {
        if (_editor != null)
        {
            _editor.PropertyChanged -= Editor_PropertyChanged;
            _editor = null;
        }

        _editingRule = null;

        EditorView.DataContext = null;
        EditorView.Visibility = Visibility.Collapsed;
        ConfirmView.Visibility = Visibility.Collapsed;
        RulesView.Visibility = Visibility.Visible;

        PrimaryButtonText = _localizationService.GetLocalizedString("Confirm");
        CloseButtonText = string.Empty;
        IsPrimaryButtonEnabled = true;
    }

    private void BeginEdit(MediaFieldMappingRule rule, bool isNew)
    {
        _editor = ViewModel.CreateFieldCorrectionRuleEditor(rule);
        _editor.PropertyChanged += Editor_PropertyChanged;

        _isNewRule = isNew;
        _editingRule = isNew ? null : rule;

        EditorView.DataContext = _editor;
        RulesView.Visibility = Visibility.Collapsed;
        ConfirmView.Visibility = Visibility.Collapsed;
        EditorView.Visibility = Visibility.Visible;

        PrimaryButtonText = _localizationService.GetLocalizedString("Confirm");
        CloseButtonText = _localizationService.GetLocalizedString("Cancel");
        IsPrimaryButtonEnabled = _editor.CanSave;

        PatternBox.Focus(FocusState.Programmatic);
    }

    private void Editor_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MediaFieldRuleEditorViewModel.CanSave))
        {
            IsPrimaryButtonEnabled = _editor?.CanSave ?? false;
        }
    }

    private void Dialog_PrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        // 列表模式下主按钮就是「确定」，直接关闭
        if (_editor == null) return;

        args.Cancel = true;

        if (!_editor.CanSave) return;

        if (_isNewRule)
        {
            ViewModel.AddFieldCorrectionRule(_editor.Rule);
        }
        else
        {
            _editingRule?.CopyFrom(_editor.Rule);
            ViewModel.RefreshFieldCorrectionPreview();
        }

        EnterListMode();
    }

    private void Dialog_CloseButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        if (_editor == null) return;

        args.Cancel = true;
        EnterListMode();
    }

    private void Dialog_Closed(ContentDialog sender, ContentDialogClosedEventArgs args)
    {
        _confirmCompletion?.TrySetResult(false);
        _confirmCompletion = null;

        if (_editor != null)
        {
            _editor.PropertyChanged -= Editor_PropertyChanged;
            _editor = null;
        }
    }

    private void SnippetListView_ItemClick(object sender, ItemClickEventArgs e)
    {
        InsertSnippetButton.Flyout?.Hide();

        if (e.ClickedItem is not MediaFieldCorrectionSnippetItemViewModel snippet) return;

        ViewModel.AddFieldCorrectionSnippet(snippet);
    }

    private void RuleSearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        LocateRule(sender.Text, 0);
    }

    /// <summary>
    /// 回车从当前选中项之后继续找下一条，循环回开头。
    /// </summary>
    private void RuleSearchBox_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        var items = ViewModel.FieldCorrectionRules;
        var current = FieldCorrectionRulesListView.SelectedItem is MediaFieldRuleItemViewModel selected
            ? items.IndexOf(selected)
            : -1;

        LocateRule(sender.Text, current + 1);
    }

    private void LocateRule(string? query, int startIndex)
    {
        var items = ViewModel.FieldCorrectionRules;

        if (string.IsNullOrWhiteSpace(query) || items.Count == 0)
        {
            FieldCorrectionRulesListView.SelectedItem = null;
            return;
        }

        for (var offset = 0; offset < items.Count; offset++)
        {
            var index = (startIndex + offset) % items.Count;
            var item = items[index];

            if (item.Rule.Pattern.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                item.Rule.Replacement.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                FieldCorrectionRulesListView.SelectedItem = item;
                FieldCorrectionRulesListView.ScrollIntoView(item);
                return;
            }
        }

        FieldCorrectionRulesListView.SelectedItem = null;
    }

    private void AddCustomRule_Click(object sender, RoutedEventArgs e)
    {
        BeginEdit(ViewModel.CreateFieldCorrectionRule(), true);
    }

    private void EditRule_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not MediaFieldRuleItemViewModel item) return;

        BeginEdit(item.Rule, false);
    }

    private void DeleteRule_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not MediaFieldRuleItemViewModel item) return;

        ViewModel.RemoveFieldCorrectionRule(item);
    }

    private void FieldCorrectionRulesListView_DragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs args)
    {
        ViewModel.PersistFieldCorrectionRuleOrder();
    }

    private async void ImportRules_Click(object sender, RoutedEventArgs e)
    {
        if (!await ConfirmAsync("MediaFieldCorrectionImportConfirmTitle",
                "MediaFieldCorrectionImportConfirmDescription"))
        {
            return;
        }

        ViewModel.ImportFieldCorrectionRulesCommand.Execute(null);
    }

    private void ExportRules_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.ExportFieldCorrectionRulesCommand.Execute(null);
    }

    private async void ResetRules_Click(object sender, RoutedEventArgs e)
    {
        if (!await ConfirmAsync("MediaFieldCorrectionResetConfirmTitle",
                "MediaFieldCorrectionResetConfirmDescription"))
        {
            return;
        }

        ViewModel.ResetFieldCorrectionRules();
    }

    private async void ClearRules_Click(object sender, RoutedEventArgs e)
    {
        if (!await ConfirmAsync("MediaFieldCorrectionClearConfirmTitle",
                "MediaFieldCorrectionClearConfirmDescription"))
        {
            return;
        }

        ViewModel.ClearFieldCorrectionRules();
    }

    /// <summary>
    /// 规则弹窗打开时不能再弹 ContentDialog，这里用弹窗内的确认视图代替。
    /// </summary>
    private Task<bool> ConfirmAsync(string titleKey, string descriptionKey)
    {
        ConfirmTitleText.Text = _localizationService.GetLocalizedString(titleKey);
        ConfirmDescriptionText.Text = _localizationService.GetLocalizedString(descriptionKey);
        ConfirmYesButton.Content = _localizationService.GetLocalizedString("Confirm");
        ConfirmNoButton.Content = _localizationService.GetLocalizedString("Cancel");

        RulesView.Visibility = Visibility.Collapsed;
        EditorView.Visibility = Visibility.Collapsed;
        ConfirmView.Visibility = Visibility.Visible;

        PrimaryButtonText = string.Empty;
        CloseButtonText = string.Empty;
        IsPrimaryButtonEnabled = false;

        _confirmCompletion = new TaskCompletionSource<bool>();

        return _confirmCompletion.Task;
    }

    private void ConfirmYes_Click(object sender, RoutedEventArgs e)
    {
        CompleteConfirm(true);
    }

    private void ConfirmNo_Click(object sender, RoutedEventArgs e)
    {
        CompleteConfirm(false);
    }

    private void CompleteConfirm(bool result)
    {
        var completion = _confirmCompletion;
        _confirmCompletion = null;

        EnterListMode();

        completion?.TrySetResult(result);
    }
}