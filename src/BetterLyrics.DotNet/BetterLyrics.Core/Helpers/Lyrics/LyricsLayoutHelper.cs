using BetterLyrics.Core.Models.Lyrics;

namespace BetterLyrics.Core.Helpers.Lyrics;

public static class LyricsLayoutHelper
{
    // 硬性限制
    private const float BaseMinFontSize = 14f;
    private const float BaseMaxFontSize = 80f;
    private const float TargetMinVisibleLines = 5f;
    private const float WidthPaddingRatio = 0.85f;

    // 比例配置
    private const float RatioSongTitle = 1f;
    private const float RatioArtist = 0.85f;
    private const float RatioAlbum = 0.75f;
    private const float RatioTranslation = 0.7f;
    private const float RatioTransliteration = 0.55f;
    private const float AbsoluteMinReadableSize = 10f;

    /// <summary>
    /// Conservative single-line height factor (LayoutBounds.Height / font size) used by the
    /// fixed-row layout. Latin fonts are around 1.15–1.3, CJK fallback fonts around 1.3–1.5,
    /// so 1.4 keeps N rows inside their slots for the common font set.
    /// </summary>
    public const float FixedRowLineHeightFactor = 1.4f;

    public const float MinFixedRowLayerRatio = 0.2f;
    public const float MaxFixedRowLayerRatio = 1f;

    public static LyricsLayoutMetrics CalculateLayout(double width, double height)
    {
        var baseSize = CalculateBaseFontSize(width, height);

        return new LyricsLayoutMetrics
        {
            MainLyricsSize = baseSize,
            TranslationSize = ApplyRatio(baseSize, RatioTranslation),
            TransliterationSize = ApplyRatio(baseSize, RatioTransliteration),
            SongTitleSize = ApplyRatio(baseSize, RatioSongTitle),
            ArtistNameSize = ApplyRatio(baseSize, RatioArtist),
            AlbumNameSize = ApplyRatio(baseSize, RatioAlbum)
        };
    }

    /// <summary>
    /// Fixed-row layout: exactly <paramref name="rowCount"/> evenly spaced line slots fill
    /// the lyrics area. Each slot reserves room for the enabled auxiliary layers, so the
    /// primary text keeps the same position regardless of whether a line carries a
    /// transliteration or a translation. <paramref name="overallSpacingFactor"/> is reserved
    /// as inter-slot padding, so increasing it adds breathing room by shrinking the font.
    /// </summary>
    public static LyricsLayoutMetrics CalculateFixedRowLayout(
        double width, double height, int rowCount,
        bool hasPhonetic, bool hasTranslation,
        double phoneticRatio, double translationRatio,
        double innerSpacingFactor, double overallSpacingFactor)
    {
        var rows = Math.Max(1, rowCount);
        var slotHeight = (float)Math.Max(0, height) / rows;

        var clampedPhoneticRatio = hasPhonetic
            ? Math.Clamp((float)phoneticRatio, MinFixedRowLayerRatio, MaxFixedRowLayerRatio)
            : 0f;
        var clampedTranslationRatio = hasTranslation
            ? Math.Clamp((float)translationRatio, MinFixedRowLayerRatio, MaxFixedRowLayerRatio)
            : 0f;
        var zoneCount = 1 + (hasPhonetic ? 1 : 0) + (hasTranslation ? 1 : 0);
        var gapUnits = Math.Max(0, zoneCount - 1) * Math.Clamp((float)innerSpacingFactor, 0f, 2f);

        // 固定行数下“整体行间距”作为槽内留白：占用槽高、缩小字号，让行与行之间出现空隙
        var overallUnits = Math.Clamp((float)overallSpacingFactor, 0f, 2f);

        var sizeByHeight = slotHeight /
                           (FixedRowLineHeightFactor * (1f + clampedPhoneticRatio + clampedTranslationRatio) +
                            gapUnits + overallUnits);
        var sizeByWidth = CalculateWidthBasedFontSize(width);

        var targetSize = Math.Min(sizeByHeight, sizeByWidth);

        // 槽位必须放得下，因此底线不能超过按高度算出的适配值
        var currentMinLimit = Math.Min(width < 400 ? 16f : BaseMinFontSize, sizeByHeight);
        var baseSize = Math.Clamp(targetSize, currentMinLimit, BaseMaxFontSize);

        return new LyricsLayoutMetrics
        {
            MainLyricsSize = baseSize,
            // 固定行数模式优先保证 N 个槽位放得下，辅助行按比例缩放，不抬最小字号
            TranslationSize = hasTranslation ? baseSize * clampedTranslationRatio : 0f,
            TransliterationSize = hasPhonetic ? baseSize * clampedPhoneticRatio : 0f,
            SongTitleSize = ApplyRatio(baseSize, RatioSongTitle),
            ArtistNameSize = ApplyRatio(baseSize, RatioArtist),
            AlbumNameSize = ApplyRatio(baseSize, RatioAlbum)
        };
    }

    private static float CalculateBaseFontSize(double width, double height)
    {
        var sizeByWidth = CalculateWidthBasedFontSize(width);
        var sizeByHeight = (float)height / TargetMinVisibleLines;

        var targetSize = Math.Min(sizeByWidth, sizeByHeight);

        // 窄屏时底线设高一点 (16px)，宽屏如果高度不够可能允许更小
        var currentMinLimit = width < 400 ? 16f : BaseMinFontSize;

        return Math.Clamp(targetSize, currentMinLimit, BaseMaxFontSize);
    }

    private static float CalculateWidthBasedFontSize(double width)
    {
        var usableWidth = (float)width * WidthPaddingRatio;

        // 宽度 300~500px 时，除以 14 (字大)
        // 宽度 >1000px 时，除以 30 (字适中，展示更多内容)
        float targetCharsPerLine;
        if (width < 500)
        {
            targetCharsPerLine = 14f;
        }
        else if (width > 1000)
        {
            targetCharsPerLine = 30f;
        }
        else
        {
            // 平滑过渡
            var t = (float)(width - 500) / 500f;
            targetCharsPerLine = 14f + 16f * t;
        }

        return usableWidth / targetCharsPerLine;
    }

    private static float ApplyRatio(float baseSize, float ratio)
    {
        return Math.Max(baseSize * ratio, AbsoluteMinReadableSize);
    }
}