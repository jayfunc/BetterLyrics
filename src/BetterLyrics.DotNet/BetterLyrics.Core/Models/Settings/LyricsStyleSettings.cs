using BetterLyrics.Core.Collections;
using BetterLyrics.Core.Constants;
using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Messages.LyricsWindow;
using BetterLyrics.Core.Models.Domain;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Messaging;
using System.Text.Json.Serialization;

namespace BetterLyrics.Core.Models.Settings;

public partial class LyricsStyleSettings : ObservableObject, ICloneable
{
    [ObservableProperty]
    public partial bool IsDynamicLyricsFontSize { get; set; } = true;

    [ObservableProperty]
    public partial int PhoneticLyricsFontSize { get; set; } = 12;

    [ObservableProperty]
    public partial int OriginalLyricsFontSize { get; set; } = 24;

    [ObservableProperty]
    public partial int TranslatedLyricsFontSize { get; set; } = 12;

    [ObservableProperty]
    public partial int PhoneticLyricsOpacity { get; set; } = 60; // 60 %

    [ObservableProperty]
    public partial int PlayedOriginalLyricsOpacity { get; set; } = 100; // 100 % 已播

    [ObservableProperty]
    [JsonPropertyName("OriginalLyricsOpacity")]
    public partial int UnplayedOriginalLyricsOpacity { get; set; } = 30; // 30 % 未播

    [ObservableProperty]
    public partial int TranslatedLyricsOpacity { get; set; } = 60; // 60 %

    [ObservableProperty]
    public partial TextAlignmentType LyricsAlignmentType { get; set; } = TextAlignmentType.Left;

    [ObservableProperty]
    public partial bool UseInternalLyricsAlignment { get; set; } = true;

    [ObservableProperty]
    public partial LyricsLayoutOrientation LyricsLayoutOrientation { get; set; } = LyricsLayoutOrientation.Horizontal;

    [ObservableProperty]
    public partial FullyObservableCollection<LyricsLayerConfig> LyricsLayerOrder { get; set; } = new()
    {
        new LyricsLayerConfig(LyricsLayerType.Tertiary), new LyricsLayerConfig(LyricsLayerType.Primary),
        new LyricsLayerConfig(LyricsLayerType.Secondary)
    };

    [ObservableProperty]
    public partial bool AutoWrap { get; set; } = true;

    [ObservableProperty]
    public partial int LyricsFontStrokeWidth { get; set; } = 0;

    [ObservableProperty]
    public partial AppColor LyricsCustomBgFontColor { get; set; } = Colors.White;

    [ObservableProperty]
    [JsonPropertyName("LyricsCustomFgFontColor")]
    public partial AppColor LyricsCustomPlayedFgFontColor { get; set; } = Colors.White;

    [ObservableProperty]
    public partial AppColor LyricsCustomUnplayedFgFontColor { get; set; } = Colors.White;

    [ObservableProperty]
    [JsonPropertyName("LyricsCustomStrokeFontColor")]
    public partial AppColor LyricsCustomPlayedStrokeFontColor { get; set; } = Colors.White;

    [ObservableProperty]
    public partial AppColor LyricsCustomUnplayedStrokeFontColor { get; set; } = Colors.White;

    [ObservableProperty]
    public partial LyricsFontColorType LyricsBgFontColorType { get; set; } = LyricsFontColorType.AdaptiveGrayed;

    [ObservableProperty]
    [JsonPropertyName("LyricsFgFontColorType")]
    public partial LyricsFontColorType LyricsPlayedFgFontColorType { get; set; } = LyricsFontColorType.AdaptiveGrayed;

    [ObservableProperty]
    public partial LyricsFontColorType LyricsUnplayedFgFontColorType { get; set; } = LyricsFontColorType.AdaptiveGrayed;

    [ObservableProperty]
    [JsonPropertyName("LyricsStrokeFontColorType")]
    public partial LyricsFontColorType LyricsPlayedStrokeFontColorType { get; set; } =
        LyricsFontColorType.AdaptiveGrayed;

    [ObservableProperty]
    public partial LyricsFontColorType LyricsUnplayedStrokeFontColorType { get; set; } =
        LyricsFontColorType.AdaptiveGrayed;

    [ObservableProperty]
    public partial LyricsFontWeight LyricsFontWeight { get; set; } = LyricsFontWeight.Bold;

    [ObservableProperty]
    [JsonPropertyName("LyricsLineSpacingFactor")]
    public partial double LyricsLineOverallSpacingFactor { get; set; } = 0.5;

    [ObservableProperty]
    public partial double LyricsLineInnerSpacingFactor { get; set; } = 0.1;

    [ObservableProperty]
    public partial string LyricsCJKFontFamily { get; set; } = "Arial";

    [ObservableProperty]
    public partial string LyricsWesternFontFamily { get; set; } = "Arial";

    [ObservableProperty]
    public partial int PlayingLineTopOffset { get; set; } = 50; // 50 %

    public const int MinFixedRowCount = 1;
    public const int MaxFixedRowCount = 10;

    public const int MinFixedRowLayerRatioPercent = 20;
    public const int MaxFixedRowLayerRatioPercent = 100;

    /// <summary>
    /// Chooses between the continuous layout (natural line flow, positioned by
    /// <see cref="PlayingLineTopOffset"/>) and the fixed-row layout (N evenly spaced
    /// line slots, positioned by <see cref="FixedRowPlayingPosition"/>).
    /// </summary>
    [ObservableProperty]
    public partial LyricsLayoutMode LayoutMode { get; set; } = LyricsLayoutMode.Continuous;

    /// <summary>
    /// Number of lyric lines (slots) visible when the current lyrics only contain the original text.
    /// </summary>
    [ObservableProperty]
    public partial int FixedRowCount { get; set; } = 5;

    /// <summary>
    /// Number of lyric lines (slots) used when the current lyrics actually contain an enabled
    /// translation or transliteration, so one line can show its auxiliary content without
    /// squeezing several rich lines into a compact window.
    /// </summary>
    [ObservableProperty]
    public partial int FixedRowCountWithAuxiliary { get; set; } = 1;

    /// <summary>
    /// One-based slot the playing line occupies in the fixed-row layout.
    /// </summary>
    [ObservableProperty]
    public partial int FixedRowPlayingPosition { get; set; } = 3;

    /// <summary>
    /// Transliteration size relative to the original text (percent, 20–100) in the fixed-row layout.
    /// </summary>
    [ObservableProperty]
    public partial int FixedRowPhoneticRatioPercent { get; set; } = 55;

    /// <summary>
    /// Translation size relative to the original text (percent, 20–100) in the fixed-row layout.
    /// </summary>
    [ObservableProperty]
    public partial int FixedRowTranslationRatioPercent { get; set; } = 70;

    [JsonIgnore]
    public double FixedRowPhoneticRatio =>
        Math.Clamp(FixedRowPhoneticRatioPercent, MinFixedRowLayerRatioPercent, MaxFixedRowLayerRatioPercent) / 100.0;

    [JsonIgnore]
    public double FixedRowTranslationRatio =>
        Math.Clamp(FixedRowTranslationRatioPercent, MinFixedRowLayerRatioPercent, MaxFixedRowLayerRatioPercent) /
        100.0;

    [JsonIgnore] public bool IsFixedRowLayout => LayoutMode == LyricsLayoutMode.FixedRows;

    [JsonIgnore]
    public bool CanUseFixedRowLayout => !AutoWrap && LyricsLayoutOrientation == LyricsLayoutOrientation.Horizontal;

    [JsonIgnore] public int ClampedFixedRowCount => Math.Clamp(FixedRowCount, MinFixedRowCount, MaxFixedRowCount);

    [JsonIgnore]
    public int ClampedFixedRowCountWithAuxiliary =>
        Math.Clamp(FixedRowCountWithAuxiliary, MinFixedRowCount, MaxFixedRowCount);

    [JsonIgnore]
    public int MaxFixedRowPlayingPosition => Math.Max(ClampedFixedRowCount, ClampedFixedRowCountWithAuxiliary);

    public int GetEffectiveFixedRowCount(bool hasAuxiliaryLyrics) =>
        IsFixedRowLayout && hasAuxiliaryLyrics ? ClampedFixedRowCountWithAuxiliary : ClampedFixedRowCount;

    public int GetEffectiveFixedRowPlayingPosition(bool hasAuxiliaryLyrics) =>
        Math.Clamp(FixedRowPlayingPosition, 1, GetEffectiveFixedRowCount(hasAuxiliaryLyrics));

    /// <summary>
    /// Anchor factor used by the renderer: the playing line's slot centre is placed at this
    /// fraction of the lyrics area. Continuous mode keeps the legacy percentage; fixed-row
    /// mode derives it from the playing slot so the N slots tile the area.
    /// </summary>
    public double GetEffectivePlayingLineTopOffsetFactor(bool hasAuxiliaryLyrics) =>
        IsFixedRowLayout
            ? (GetEffectiveFixedRowPlayingPosition(hasAuxiliaryLyrics) - 0.5) /
              GetEffectiveFixedRowCount(hasAuxiliaryLyrics)
            : Math.Clamp(PlayingLineTopOffset, 1, 99) / 100.0;

    partial void OnLayoutModeChanged(LyricsLayoutMode value)
    {
        // Fixed rows cannot wrap, otherwise one line could occupy several text rows.
        if (value == LyricsLayoutMode.FixedRows && AutoWrap) AutoWrap = false;

        // Vertical lyrics are laid out right-to-left; the slot model only covers horizontal.
        if (value == LyricsLayoutMode.FixedRows && LyricsLayoutOrientation == LyricsLayoutOrientation.Vertical)
            LayoutMode = LyricsLayoutMode.Continuous;

        OnPropertyChanged(nameof(IsFixedRowLayout));
        OnPropertyChanged(nameof(CanUseFixedRowLayout));
        WeakReferenceMessenger.Default.Send(new LyricsStyleRelayoutChangedMessage(this));
    }

    partial void OnFixedRowCountChanged(int value)
    {
        ClampFixedRowPlayingPosition();

        OnPropertyChanged(nameof(ClampedFixedRowCount));
        OnPropertyChanged(nameof(MaxFixedRowPlayingPosition));
        WeakReferenceMessenger.Default.Send(new LyricsStyleRelayoutChangedMessage(this));
    }

    partial void OnFixedRowCountWithAuxiliaryChanged(int value)
    {
        ClampFixedRowPlayingPosition();

        OnPropertyChanged(nameof(ClampedFixedRowCountWithAuxiliary));
        OnPropertyChanged(nameof(MaxFixedRowPlayingPosition));
        WeakReferenceMessenger.Default.Send(new LyricsStyleRelayoutChangedMessage(this));
    }

    partial void OnFixedRowPlayingPositionChanged(int value) =>
        WeakReferenceMessenger.Default.Send(new LyricsStyleRelayoutChangedMessage(this));

    partial void OnFixedRowPhoneticRatioPercentChanged(int value)
    {
        OnPropertyChanged(nameof(FixedRowPhoneticRatio));
        WeakReferenceMessenger.Default.Send(new LyricsStyleRelayoutChangedMessage(this));
    }

    partial void OnFixedRowTranslationRatioPercentChanged(int value)
    {
        OnPropertyChanged(nameof(FixedRowTranslationRatio));
        WeakReferenceMessenger.Default.Send(new LyricsStyleRelayoutChangedMessage(this));
    }

    private void ClampFixedRowPlayingPosition()
    {
        if (FixedRowPlayingPosition > MaxFixedRowPlayingPosition)
        {
            FixedRowPlayingPosition = MaxFixedRowPlayingPosition;
        }

        if (FixedRowPlayingPosition < 1)
        {
            FixedRowPlayingPosition = 1;
        }
    }

    partial void OnLyricsCJKFontFamilyChanged(string value) =>
        WeakReferenceMessenger.Default.Send(new LyricsFontFamilyChangedMessage(this));

    partial void OnLyricsWesternFontFamilyChanged(string value) =>
        WeakReferenceMessenger.Default.Send(new LyricsFontFamilyChangedMessage(this));

    partial void OnLyricsCustomBgFontColorChanged(AppColor value) =>
        WeakReferenceMessenger.Default.Send(new LyricsStyleColorConfigChangedMessage(this));

    partial void OnLyricsCustomPlayedFgFontColorChanged(AppColor value) =>
        WeakReferenceMessenger.Default.Send(new LyricsStyleColorConfigChangedMessage(this));

    partial void OnLyricsCustomUnplayedFgFontColorChanged(AppColor value) =>
        WeakReferenceMessenger.Default.Send(new LyricsStyleColorConfigChangedMessage(this));

    partial void OnLyricsCustomPlayedStrokeFontColorChanged(AppColor value) =>
        WeakReferenceMessenger.Default.Send(new LyricsStyleColorConfigChangedMessage(this));

    partial void OnLyricsCustomUnplayedStrokeFontColorChanged(AppColor value) =>
        WeakReferenceMessenger.Default.Send(new LyricsStyleColorConfigChangedMessage(this));

    partial void OnLyricsBgFontColorTypeChanged(LyricsFontColorType value) =>
        WeakReferenceMessenger.Default.Send(new LyricsStyleColorConfigChangedMessage(this));

    partial void OnLyricsPlayedFgFontColorTypeChanged(LyricsFontColorType value) =>
        WeakReferenceMessenger.Default.Send(new LyricsStyleColorConfigChangedMessage(this));

    partial void OnLyricsUnplayedFgFontColorTypeChanged(LyricsFontColorType value) =>
        WeakReferenceMessenger.Default.Send(new LyricsStyleColorConfigChangedMessage(this));

    partial void OnLyricsPlayedStrokeFontColorTypeChanged(LyricsFontColorType value) =>
        WeakReferenceMessenger.Default.Send(new LyricsStyleColorConfigChangedMessage(this));

    partial void OnLyricsUnplayedStrokeFontColorTypeChanged(LyricsFontColorType value) =>
        WeakReferenceMessenger.Default.Send(new LyricsStyleColorConfigChangedMessage(this));

    partial void OnIsDynamicLyricsFontSizeChanged(bool value) =>
        WeakReferenceMessenger.Default.Send(new LyricsStyleRelayoutChangedMessage(this));

    partial void OnAutoWrapChanged(bool value)
    {
        // Fixed rows require one text row per lyric line.
        if (value && LayoutMode == LyricsLayoutMode.FixedRows)
            LayoutMode = LyricsLayoutMode.Continuous;

        OnPropertyChanged(nameof(CanUseFixedRowLayout));
        WeakReferenceMessenger.Default.Send(new LyricsStyleRelayoutChangedMessage(this));
    }

    partial void OnUseInternalLyricsAlignmentChanged(bool value) =>
        WeakReferenceMessenger.Default.Send(new LyricsStyleRelayoutChangedMessage(this));

    partial void OnLyricsLineOverallSpacingFactorChanged(double value) =>
        WeakReferenceMessenger.Default.Send(new LyricsStyleRelayoutChangedMessage(this));

    partial void OnLyricsLineInnerSpacingFactorChanged(double value) =>
        WeakReferenceMessenger.Default.Send(new LyricsStyleRelayoutChangedMessage(this));

    partial void OnPhoneticLyricsFontSizeChanged(int value) =>
        WeakReferenceMessenger.Default.Send(new LyricsStyleRelayoutChangedMessage(this));

    partial void OnOriginalLyricsFontSizeChanged(int value) =>
        WeakReferenceMessenger.Default.Send(new LyricsStyleRelayoutChangedMessage(this));

    partial void OnTranslatedLyricsFontSizeChanged(int value) =>
        WeakReferenceMessenger.Default.Send(new LyricsStyleRelayoutChangedMessage(this));

    partial void OnLyricsFontStrokeWidthChanged(int value) =>
        WeakReferenceMessenger.Default.Send(new LyricsStyleRelayoutChangedMessage(this));

    partial void OnPlayingLineTopOffsetChanged(int value) =>
        WeakReferenceMessenger.Default.Send(new LyricsStyleRelayoutChangedMessage(this));

    partial void OnPhoneticLyricsOpacityChanged(int value) =>
        WeakReferenceMessenger.Default.Send(new LyricsStyleRelayoutChangedMessage(this));

    partial void OnUnplayedOriginalLyricsOpacityChanged(int value) =>
        WeakReferenceMessenger.Default.Send(new LyricsStyleRelayoutChangedMessage(this));

    partial void OnTranslatedLyricsOpacityChanged(int value) =>
        WeakReferenceMessenger.Default.Send(new LyricsStyleRelayoutChangedMessage(this));

    partial void OnLyricsFontWeightChanged(LyricsFontWeight value) =>
        WeakReferenceMessenger.Default.Send(new LyricsStyleRelayoutChangedMessage(this));

    partial void OnLyricsLayoutOrientationChanged(LyricsLayoutOrientation value)
    {
        if (value == LyricsLayoutOrientation.Vertical && LayoutMode == LyricsLayoutMode.FixedRows)
            LayoutMode = LyricsLayoutMode.Continuous;

        OnPropertyChanged(nameof(CanUseFixedRowLayout));
        WeakReferenceMessenger.Default.Send(new LyricsStyleRelayoutChangedMessage(this));
    }

    partial void OnLyricsAlignmentTypeChanged(TextAlignmentType value) =>
        WeakReferenceMessenger.Default.Send(new LyricsStyleRelayoutChangedMessage(this));

    public object Clone()
    {
        return new LyricsStyleSettings
        {
            IsDynamicLyricsFontSize = IsDynamicLyricsFontSize,
            PhoneticLyricsFontSize = PhoneticLyricsFontSize,
            OriginalLyricsFontSize = OriginalLyricsFontSize,
            TranslatedLyricsFontSize = TranslatedLyricsFontSize,

            PhoneticLyricsOpacity = PhoneticLyricsOpacity,
            PlayedOriginalLyricsOpacity = PlayedOriginalLyricsOpacity,
            UnplayedOriginalLyricsOpacity = UnplayedOriginalLyricsOpacity,
            TranslatedLyricsOpacity = TranslatedLyricsOpacity,

            LyricsAlignmentType = LyricsAlignmentType,
            UseInternalLyricsAlignment = UseInternalLyricsAlignment,
            LyricsLayoutOrientation = LyricsLayoutOrientation,
            LyricsLayerOrder =
                new FullyObservableCollection<LyricsLayerConfig>(
                    LyricsLayerOrder.Select(p => (LyricsLayerConfig)p.Clone())),

            AutoWrap = AutoWrap,
            LyricsFontStrokeWidth = LyricsFontStrokeWidth,
            LyricsCustomBgFontColor = LyricsCustomBgFontColor,
            LyricsCustomPlayedFgFontColor = LyricsCustomPlayedFgFontColor,
            LyricsCustomUnplayedFgFontColor = LyricsCustomUnplayedFgFontColor,
            LyricsCustomPlayedStrokeFontColor = LyricsCustomPlayedStrokeFontColor,
            LyricsCustomUnplayedStrokeFontColor = LyricsCustomUnplayedStrokeFontColor,
            LyricsBgFontColorType = LyricsBgFontColorType,
            LyricsPlayedFgFontColorType = LyricsPlayedFgFontColorType,
            LyricsUnplayedFgFontColorType = LyricsUnplayedFgFontColorType,
            LyricsPlayedStrokeFontColorType = LyricsPlayedStrokeFontColorType,
            LyricsUnplayedStrokeFontColorType = LyricsUnplayedStrokeFontColorType,
            LyricsFontWeight = LyricsFontWeight,
            LyricsLineOverallSpacingFactor = LyricsLineOverallSpacingFactor,
            LyricsLineInnerSpacingFactor = LyricsLineInnerSpacingFactor,
            LyricsCJKFontFamily = LyricsCJKFontFamily,
            LyricsWesternFontFamily = LyricsWesternFontFamily,

            PlayingLineTopOffset = PlayingLineTopOffset,

            LayoutMode = LayoutMode,
            FixedRowCount = FixedRowCount,
            FixedRowCountWithAuxiliary = FixedRowCountWithAuxiliary,
            FixedRowPlayingPosition = FixedRowPlayingPosition,
            FixedRowPhoneticRatioPercent = FixedRowPhoneticRatioPercent,
            FixedRowTranslationRatioPercent = FixedRowTranslationRatioPercent
        };
    }
}
