using BetterLyrics.Core.Constants;
using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Models.Lyrics;
using BetterLyrics.WinUI3.Extensions;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.Text;
using Microsoft.Graphics.Canvas.UI.Xaml;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Windows.UI;

namespace BetterLyrics.WinUI3.Models.Lyrics;

public class RenderLyricsLine : BaseRenderLyricsLine
{
    public RenderLyricsLine(LyricsLine lyricsLine) : base(lyricsLine)
    {
        PrimaryRenderSyllables = lyricsLine.PrimarySyllables.Select(x => new RenderLyricsSyllable(x)).ToList();
    }

    public new List<RenderLyricsChar> PrimaryRenderChars { get; } = [];
    public new List<RenderLyricsSyllable> PrimaryRenderSyllables { get; }

    public CanvasTextLayout? PrimaryTextLayout { get; private set; }
    public CanvasTextLayout? SecondaryTextLayout { get; private set; }
    public CanvasTextLayout? TertiaryTextLayout { get; private set; }

    public CanvasGeometry? PrimaryCanvasGeometry { get; private set; }
    public CanvasGeometry? SecondaryCanvasGeometry { get; private set; }
    public CanvasGeometry? TertiaryCanvasGeometry { get; private set; }

    public CanvasCommandList? CachedStroke { get; private set; }
    public CanvasCommandList? CachedFill { get; private set; }

    public TintEffect? UnplayedFillTint { get; private set; }
    public TintEffect? UnplayedStrokeTint { get; private set; }
    public CompositeEffect? UnplayedComposite { get; private set; }

    // 用播放色上色的字形蒙版：行刚结束播放、播放色还在淡向背景色时用它绘制整行
    public TintEffect? PlayedFillTint { get; private set; }
    public TintEffect? PlayedStrokeTint { get; private set; }
    public CompositeEffect? PlayedComposite { get; private set; }

    public CanvasTextLayoutRegion[]? PrimaryTextRegions { get; private set; }

    public RenderLyricsRegion[]? RenderLyricsRegions { get; private set; }

    private readonly CachedImageEffects?[] _textEffects = new CachedImageEffects?[3];

    private CanvasDevice? _gradientBrushDevice;
    private CanvasSolidColorBrush? _playedFillBrush;
    private CanvasSolidColorBrush? _unplayedFillBrush;
    private CanvasSolidColorBrush? _playedStrokeBrush;
    private CanvasSolidColorBrush? _unplayedStrokeBrush;

    internal CanvasSolidColorBrush PlayedFillBrush => _playedFillBrush!;
    internal CanvasSolidColorBrush UnplayedFillBrush => _unplayedFillBrush!;
    internal CanvasSolidColorBrush PlayedStrokeBrush => _playedStrokeBrush!;
    internal CanvasSolidColorBrush UnplayedStrokeBrush => _unplayedStrokeBrush!;

    internal void EnsureGradientBrushes(ICanvasResourceCreator resourceCreator, CanvasDevice device)
    {
        if (ReferenceEquals(_gradientBrushDevice, device) && _playedFillBrush != null)
        {
            return;
        }

        DisposeGradientBrushes();
        _gradientBrushDevice = device;

        var transparent = Color.FromArgb(0, 0, 0, 0);
        _playedFillBrush = new CanvasSolidColorBrush(resourceCreator, transparent);
        _unplayedFillBrush = new CanvasSolidColorBrush(resourceCreator, transparent);
        _playedStrokeBrush = new CanvasSolidColorBrush(resourceCreator, transparent);
        _unplayedStrokeBrush = new CanvasSolidColorBrush(resourceCreator, transparent);
    }

    internal CachedImageEffects GetTextEffects(TextEffectSlot slot, CanvasDevice device)
    {
        var index = (int)slot;
        var cache = _textEffects[index];

        if (cache == null || !cache.MatchesDevice(device))
        {
            cache?.Dispose();
            cache = new CachedImageEffects();
            cache.SetDevice(device);
            _textEffects[index] = cache;
        }

        return cache;
    }

    internal void ReleasePlayedGradientBrushes()
    {
        DisposeGradientBrushes();

        if (RenderLyricsRegions == null)
        {
            return;
        }

        foreach (var region in RenderLyricsRegions)
        {
            region?.ReleaseFadeBrushes();
        }
    }

    private void DisposeGradientBrushes()
    {
        _playedFillBrush?.Dispose();
        _unplayedFillBrush?.Dispose();
        _playedStrokeBrush?.Dispose();
        _unplayedStrokeBrush?.Dispose();

        _playedFillBrush = null;
        _unplayedFillBrush = null;
        _playedStrokeBrush = null;
        _unplayedStrokeBrush = null;
        _gradientBrushDevice = null;
    }

    private void DisposeTextEffects()
    {
        for (var i = 0; i < _textEffects.Length; i++)
        {
            _textEffects[i]?.Dispose();
            _textEffects[i] = null;
        }
    }

    /// <summary>
    /// 空行：用于占位一段没有歌词的间隙（播放时显示呼吸圆点）
    /// </summary>
    public bool IsGapLine => string.IsNullOrWhiteSpace(PrimaryText);

    /// <summary>
    /// 在重新排版之前先给间隙占位行一个临时锚点（位置取前后两句之间的空白），
    /// 排版完成后会被真实的行位覆盖。
    /// </summary>
    public void PlaceAsGap(ICanvasAnimatedControl control, Vector2 center)
    {
        PrimaryTextLayout ??= new CanvasTextLayout(control, "", new CanvasTextFormat { FontSize = 1f }, 1f, 1f);
        PrimaryTextRegions = [];

        TopLeftPosition = center;
        BottomRightPosition = center;
        CenterPosition = center;
    }

    public void DisposeTextLayout()
    {
        TertiaryTextLayout?.Dispose();
        TertiaryTextLayout = null;

        PrimaryTextLayout?.Dispose();
        PrimaryTextLayout = null;

        SecondaryTextLayout?.Dispose();
        SecondaryTextLayout = null;
    }

    public void RecreateTextLayout(
        ICanvasAnimatedControl control,
        bool createPhonetic, bool createTranslated,
        int phoneticTextFontSize, int originalTextFontSize, int translatedTextFontSize,
        LyricsFontWeight fontWeight,
        string fontFamilyCJK, string fontFamilyWestern,
        double maxWidth, double maxHeight,
        TextAlignmentType type, bool autoWrap, LyricsLayoutOrientation orientation)
    {
        DisposeTextLayout();

        var wordWrapping = autoWrap ? CanvasWordWrapping.Wrap : CanvasWordWrapping.NoWrap;
        var horizontalAlignment = type.ToCanvasHorizontalAlignment();

        var phoneticVisible = createPhonetic && !string.IsNullOrWhiteSpace(TertiaryText);
        var translatedVisible = createTranslated && !string.IsNullOrWhiteSpace(SecondaryText);

        var verticalAlignment = CanvasVerticalAlignment.Top;
        var canvasTextDirection = orientation == LyricsLayoutOrientation.Vertical
            ? CanvasTextDirection.TopToBottomThenRightToLeft
            : CanvasTextDirection.LeftToRightThenTopToBottom;

        // 音译
        if (phoneticVisible)
        {
            TertiaryTextLayout = new CanvasTextLayout(control, TertiaryText, new CanvasTextFormat
            {
                VerticalAlignment = verticalAlignment,
                FontSize = phoneticTextFontSize,
                FontWeight = fontWeight.ToFontWeight(),
                WordWrapping = wordWrapping
            }, (float)maxWidth, (float)maxHeight)
            {
                HorizontalAlignment = horizontalAlignment,
                Options = CanvasDrawTextOptions.NoPixelSnap,
                Direction = canvasTextDirection
            };
            TertiaryTextLayout.SetFontFamily(TertiaryText, fontFamilyCJK, fontFamilyWestern);
        }

        // 原文：间隙占位行没有文字，用不换行空格撑出行高，才能为呼吸圆点占住一整行
        var primaryLayoutText = PrimaryText.Length > 0 ? PrimaryText : "\u00A0";
        PrimaryTextLayout = new CanvasTextLayout(control, primaryLayoutText, new CanvasTextFormat
        {
            VerticalAlignment = verticalAlignment,
            FontSize = originalTextFontSize,
            FontWeight = fontWeight.ToFontWeight(),
            WordWrapping = wordWrapping
        }, (float)maxWidth, (float)maxHeight)
        {
            HorizontalAlignment = horizontalAlignment,
            Options = CanvasDrawTextOptions.NoPixelSnap,
            Direction = canvasTextDirection
        };
        PrimaryTextLayout.SetFontFamily(primaryLayoutText, fontFamilyCJK, fontFamilyWestern);
        PrimaryTextRegions = PrimaryText.Length > 0
            ? PrimaryTextLayout.GetCharacterRegions(0, PrimaryText.Length)
            : [];

        // 翻译
        if (translatedVisible)
        {
            SecondaryTextLayout = new CanvasTextLayout(control, SecondaryText, new CanvasTextFormat
            {
                VerticalAlignment = verticalAlignment,
                FontSize = translatedTextFontSize,
                FontWeight = fontWeight.ToFontWeight(),
                WordWrapping = wordWrapping
            }, (float)maxWidth, (float)maxHeight)
            {
                HorizontalAlignment = horizontalAlignment,
                Options = CanvasDrawTextOptions.NoPixelSnap,
                Direction = canvasTextDirection
            };
            SecondaryTextLayout.SetFontFamily(SecondaryText, fontFamilyCJK, fontFamilyWestern);
        }
    }

    public void DisposeTextGeometry()
    {
        TertiaryCanvasGeometry?.Dispose();
        TertiaryCanvasGeometry = null;

        PrimaryCanvasGeometry?.Dispose();
        PrimaryCanvasGeometry = null;

        SecondaryCanvasGeometry?.Dispose();
        SecondaryCanvasGeometry = null;
    }

    public void RecreateTextGeometry()
    {
        DisposeTextGeometry();

        if (TertiaryTextLayout != null)
        {
            TertiaryCanvasGeometry = CanvasGeometry.CreateText(TertiaryTextLayout);
        }

        if (PrimaryTextLayout != null)
        {
            PrimaryCanvasGeometry = CanvasGeometry.CreateText(PrimaryTextLayout);
        }

        if (SecondaryTextLayout != null)
        {
            SecondaryCanvasGeometry = CanvasGeometry.CreateText(SecondaryTextLayout);
        }
    }

    public void RecreateRenderChars(int strokeWidth)
    {
        // 重排时若字符文本与时间轴未变，复用旧实例并只更新布局矩形，
        // 保留浮动 / 缩放 / 辉光过渡与播放状态，避免重排把所有字符动画瞬间拉到终态
        var oldChars = PrimaryRenderChars.ToList();
        var oldCharSyllables = new Dictionary<RenderLyricsChar, RenderLyricsSyllable>();
        foreach (var syllable in PrimaryRenderSyllables)
        {
            foreach (var child in syllable.ChildrenRenderLyricsChars)
            {
                oldCharSyllables[child] = syllable;
            }

            syllable.ChildrenRenderLyricsChars.Clear();
        }

        var oldCharByStartIndex = new Dictionary<int, RenderLyricsChar>(oldChars.Count);
        foreach (var oldChar in oldChars)
        {
            oldCharByStartIndex[oldChar.StartIndex] = oldChar;
        }

        PrimaryRenderChars.Clear();
        var reusedChars = new HashSet<RenderLyricsChar>();

        if (PrimaryTextLayout != null)
        {
            var textLength = PrimaryText.Length;

            for (var startCharIndex = 0; startCharIndex < textLength; startCharIndex++)
            {
                var region = PrimaryTextLayout.GetCharacterRegions(startCharIndex, 1).FirstOrDefault();
                var bounds = region.LayoutBounds.Extend(
                    startCharIndex == 0 ? strokeWidth : strokeWidth / 4f,
                    strokeWidth / 2f,
                    startCharIndex == textLength - 1 ? strokeWidth : strokeWidth / 4f,
                    strokeWidth / 2f).ToAppRect();

                var syllable = PrimaryRenderSyllables.FirstOrDefault(x =>
                    x.StartIndex <= startCharIndex && startCharIndex <= x.EndIndex);
                if (syllable == null)
                {
                    continue;
                }

                var avgCharDuration = syllable.DurationMs / syllable.Length;
                var charStartMs = syllable.StartMs + (startCharIndex - syllable.StartIndex) * avgCharDuration;
                var charEndMs = charStartMs + avgCharDuration;
                var charText = PrimaryText[startCharIndex].ToString();

                if (oldCharByStartIndex.TryGetValue(startCharIndex, out var existingChar) &&
                    existingChar.Text == charText &&
                    existingChar.StartMs == charStartMs &&
                    existingChar.EndMs == charEndMs &&
                    oldCharSyllables.TryGetValue(existingChar, out var oldSyllable) &&
                    ReferenceEquals(oldSyllable, syllable))
                {
                    existingChar.UpdateLayoutRect(bounds);
                    reusedChars.Add(existingChar);
                    syllable.ChildrenRenderLyricsChars.Add(existingChar);
                    PrimaryRenderChars.Add(existingChar);
                    continue;
                }

                var renderLyricsChar = new RenderLyricsChar(new BaseLyrics
                {
                    StartIndex = startCharIndex,
                    Text = charText,
                    StartMs = charStartMs,
                    EndMs = charEndMs
                }, bounds);

                syllable.ChildrenRenderLyricsChars.Add(renderLyricsChar);

                PrimaryRenderChars.Add(renderLyricsChar);
            }
        }

        foreach (var oldChar in oldChars)
        {
            if (!reusedChars.Contains(oldChar))
            {
                oldChar.DisposeEffetcts();
            }
        }
    }

    public void EnsureCaches(ICanvasResourceCreator resourceCreator, double strokeWidth)
    {
        if (CachedStroke != null && CachedFill != null)
        {
            return;
        }

        // 缓存纯白色的填充（作为 Fill Mask）
        CachedFill = new CanvasCommandList(resourceCreator);
        using (var ds = CachedFill.CreateDrawingSession())
        {
            if (TertiaryTextLayout != null)
            {
                ds.DrawTextLayout(TertiaryTextLayout, TertiaryPosition, ColorExtensions.FromAppColor(Colors.White));
            }

            if (PrimaryTextLayout != null)
            {
                ds.DrawTextLayout(PrimaryTextLayout, PrimaryPosition, ColorExtensions.FromAppColor(Colors.White));
            }

            if (SecondaryTextLayout != null)
            {
                ds.DrawTextLayout(SecondaryTextLayout, SecondaryPosition,
                    ColorExtensions.FromAppColor(Colors.White));
            }
        }

        CachedStroke = new CanvasCommandList(resourceCreator);

        // 缓存纯白色的描边（作为 Stroke Mask）
        if (strokeWidth > 0)
        {
            using var roundStrokeStyle = new CanvasStrokeStyle
            {
                LineJoin = CanvasLineJoin.Round,
                StartCap = CanvasCapStyle.Round,
                EndCap = CanvasCapStyle.Round
            };
            using var ds = CachedStroke.CreateDrawingSession();
            if (TertiaryCanvasGeometry != null)
            {
                ds.DrawGeometry(TertiaryCanvasGeometry, TertiaryPosition,
                    ColorExtensions.FromAppColor(Colors.White), (float)strokeWidth, roundStrokeStyle);
            }

            if (PrimaryCanvasGeometry != null)
            {
                ds.DrawGeometry(PrimaryCanvasGeometry, PrimaryPosition, ColorExtensions.FromAppColor(Colors.White),
                    (float)strokeWidth, roundStrokeStyle);
            }

            if (SecondaryCanvasGeometry != null)
            {
                ds.DrawGeometry(SecondaryCanvasGeometry, SecondaryPosition,
                    ColorExtensions.FromAppColor(Colors.White), (float)strokeWidth, roundStrokeStyle);
            }
        }

        UnplayedFillTint = new TintEffect
        { Source = CachedFill, Color = ColorExtensions.FromAppColor(Colors.White) };
        UnplayedStrokeTint = new TintEffect
        { Source = CachedStroke, Color = ColorExtensions.FromAppColor(Colors.White) };
        UnplayedComposite = new CompositeEffect
        { Sources = { UnplayedStrokeTint, UnplayedFillTint }, Mode = CanvasComposite.SourceOver };

        PlayedFillTint = new TintEffect
        { Source = CachedFill, Color = ColorExtensions.FromAppColor(Colors.White) };
        PlayedStrokeTint = new TintEffect
        { Source = CachedStroke, Color = ColorExtensions.FromAppColor(Colors.White) };
        PlayedComposite = new CompositeEffect
        { Sources = { PlayedStrokeTint, PlayedFillTint }, Mode = CanvasComposite.SourceOver };

        if (PrimaryTextRegions != null &&
            (RenderLyricsRegions == null || RenderLyricsRegions.Length != PrimaryTextRegions.Length))
        {
            DisposeRenderLyricsRegions();
            RenderLyricsRegions = new RenderLyricsRegion[PrimaryTextRegions.Length];
            for (var i = 0; i < PrimaryTextRegions.Length; i++)
            {
                RenderLyricsRegions[i] = new RenderLyricsRegion(CachedFill, CachedStroke);
            }
        }
    }

    private void DisposePrimaryRenderCharsEffects()
    {
        foreach (var cache in PrimaryRenderChars)
        {
            cache?.DisposeEffetcts();
        }
    }

    private void DisposeRenderLyricsRegions()
    {
        if (RenderLyricsRegions != null)
        {
            foreach (var region in RenderLyricsRegions)
            {
                region?.Dispose();
            }

            RenderLyricsRegions = null;
        }
    }

    /// <summary>
    /// 重排路径只释放行级缓存；字符效果由仍存活的字符实例继续持有
    /// </summary>
    public void DisposeLineCaches()
    {
        PlayedComposite?.Dispose();
        PlayedStrokeTint?.Dispose();
        PlayedFillTint?.Dispose();
        UnplayedComposite?.Dispose();
        UnplayedStrokeTint?.Dispose();
        UnplayedFillTint?.Dispose();
        CachedStroke?.Dispose();
        CachedFill?.Dispose();

        PlayedComposite = null;
        PlayedStrokeTint = null;
        PlayedFillTint = null;
        UnplayedComposite = null;
        UnplayedStrokeTint = null;
        UnplayedFillTint = null;
        CachedStroke = null;
        CachedFill = null;

        DisposeRenderLyricsRegions();
        DisposeGradientBrushes();
        DisposeTextEffects();
    }

    public void DisposeCaches()
    {
        DisposeLineCaches();
        DisposePrimaryRenderCharsEffects();
    }
}