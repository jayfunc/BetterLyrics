using BetterLyrics.Core.Extensions;
using BetterLyrics.Core.Helpers;
using BetterLyrics.Core.Models.Settings;
using BetterLyrics.WinUI3.Extensions;
using BetterLyrics.WinUI3.Models.Lyrics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using System;
using System.Numerics;
using Windows.Foundation;
using Windows.UI;

namespace BetterLyrics.WinUI3.Renderer.LyricsRenderer;

public abstract class LyricsLineRendererBase
{
    private const float NormalFrontGain = 1.5f;

    public bool IsPlaying { get; set; }
    public int StrokeWidth { get; set; }
    public double CurrentProgressMs { get; set; }
    public double LyricsWidth { get; set; }
    public double LyricsHeight { get; set; }
    public float HdrHighlightGain { get; set; } = 1;

    public RenderLyricsLine? Line { get; set; }
    public LyricsWindowStatus? LyricsWindowStatus { get; set; }

    public void Draw(ICanvasResourceCreator resourceCreator, CanvasDrawingSession ds)
    {
        if (!IsPlaying)
        {
            Line?.ReleasePlayedGradientBrushes();
        }

        DrawTertiaryText(ds);
        DrawPrimaryText(resourceCreator, ds);
        DrawSecondaryText(ds);
    }

    protected abstract Rect ApplyNonAutoWrapOffset(Rect rect, double offset);

    protected abstract Vector2 GetNonAutoWrapOffsetVector(double offset);

    protected abstract float CalculateRegionPlayProgress(int regionIndex);

    protected abstract CanvasLinearGradientBrush CreateGradientBrush(ICanvasResourceCreator resourceCreator,
        CanvasGradientStop[] stops, Rect bounds);

    protected abstract void DrawGradientSegments(CanvasDrawingSession ds, Rect rect, float progress,
        float fadeWidth, CanvasSolidColorBrush playedBrush, CanvasSolidColorBrush unplayedBrush,
        CanvasLinearGradientBrush fadeBrush);

    protected abstract Rect GetPlayedCharCropRect(Rect sourceCharRect, double progressPlayed);

    protected abstract Rect ApplyFloatOffset(Rect rect, double floatOffset);

    private int ShadowAmount
    {
        get
        {
            var effectSettings = LyricsWindowStatus?.LyricsEffectSettings;
            return effectSettings is { IsLyricsShadowEffectEnabled: true }
                ? Math.Max(0, effectSettings.LyricsShadowEffectAmount)
                : 0;
        }
    }

    private void DrawTertiaryText(CanvasDrawingSession ds)
    {
        if (LyricsWindowStatus == null || Line == null || Line.TertiaryTextLayout == null)
        {
            return;
        }

        var opacity = Line.TertiaryOpacityTransition.Value;
        var blur = Line.BlurAmountTransition.Value;
        if (double.IsNaN(opacity) || opacity <= 0)
        {
            return;
        }

        var bounds = Line.TertiaryTextLayout.LayoutBounds.Extend(StrokeWidth / 2f);
        var srcRect = new Rect(bounds.X + Line.TertiaryPosition.X, bounds.Y + Line.TertiaryPosition.Y, bounds.Width,
            bounds.Height);
        var destRect = srcRect;

        if (!LyricsWindowStatus.LyricsStyleSettings.AutoWrap)
        {
            destRect = ApplyNonAutoWrapOffset(destRect, Line.TertiaryXOffsetTransition.Value);
        }

        DrawImageWithEffects(ds, Line.GetTextEffects(TextEffectSlot.Tertiary, ds.Device), Line.UnplayedComposite,
            srcRect, destRect, blur, opacity, ShadowAmount);
    }

    private void DrawSecondaryText(CanvasDrawingSession ds)
    {
        if (LyricsWindowStatus == null || Line == null || Line.SecondaryTextLayout == null)
        {
            return;
        }

        var opacity = Line.SecondaryOpacityTransition.Value;
        var blur = Line.BlurAmountTransition.Value;
        if (double.IsNaN(opacity) || opacity <= 0)
        {
            return;
        }

        var bounds = Line.SecondaryTextLayout.LayoutBounds.Extend(StrokeWidth / 2f);
        var srcRect = new Rect(bounds.X + Line.SecondaryPosition.X, bounds.Y + Line.SecondaryPosition.Y,
            bounds.Width, bounds.Height);
        var destRect = srcRect;

        if (!LyricsWindowStatus.LyricsStyleSettings.AutoWrap)
        {
            destRect = ApplyNonAutoWrapOffset(destRect, Line.SecondaryXOffsetTransition.Value);
        }

        DrawImageWithEffects(ds, Line.GetTextEffects(TextEffectSlot.Secondary, ds.Device), Line.UnplayedComposite,
            srcRect, destRect, blur, opacity, ShadowAmount);
    }

    private void DrawPrimaryText(ICanvasResourceCreator resourceCreator, CanvasDrawingSession ds)
    {
        if (LyricsWindowStatus == null || Line?.PrimaryTextLayout == null ||
            Line.PrimaryTextRegions == null)
        {
            return;
        }

        var bounds = Line.PrimaryTextLayout.LayoutBounds.Extend(StrokeWidth / 2f);
        var srcRect = new Rect(bounds.X + Line.PrimaryPosition.X, bounds.Y + Line.PrimaryPosition.Y, bounds.Width,
            bounds.Height);
        var destRect = srcRect;

        if (!LyricsWindowStatus.LyricsStyleSettings.AutoWrap)
        {
            destRect = ApplyNonAutoWrapOffset(destRect, Line.PrimaryXOffsetTransition.Value);
        }

        if (IsPlaying)
        {
            for (var i = 0; i < Line.PrimaryTextRegions.Length; i++)
            {
                DrawSubLineRegion(resourceCreator, ds, i);
            }
        }
        else
        {
            var opacity = MathF.Max((float)Line.PlayedPrimaryOpacityTransition.Value,
                (float)Line.UnplayedPrimaryOpacityTransition.Value);
            if (double.IsNaN(opacity))
            {
                return;
            }

            // 刚结束播放的行改用播放色蒙版，让整行从播放色平滑淡向背景色，而不是瞬间跳到未播放色
            var composite = Line.IsFadingOutPlayedColor ? Line.PlayedComposite : Line.UnplayedComposite;
            if (composite == null)
            {
                return;
            }

            DrawImageWithEffects(ds, Line.GetTextEffects(TextEffectSlot.Primary, ds.Device), composite,
                srcRect, destRect, Line.BlurAmountTransition.Value, opacity, ShadowAmount);
        }
    }

    private void DrawSubLineRegion(ICanvasResourceCreator resourceCreator, CanvasDrawingSession ds, int regionIndex)
    {
        if (LyricsWindowStatus == null)
        {
            return;
        }

        if (Line == null)
        {
            return;
        }

        if (Line.PrimaryTextRegions == null)
        {
            return;
        }

        if (Line.RenderLyricsRegions == null || regionIndex >= Line.RenderLyricsRegions.Length)
        {
            return;
        }

        var subLineRegion = Line.PrimaryTextRegions[regionIndex];

        var playedOpacity = Line.PlayedPrimaryOpacityTransition.Value;
        var unplayedOpacity = Line.UnplayedPrimaryOpacityTransition.Value;

        var playedFillColor = Line.PlayedFillColorTransition.Value;
        var unplayedFillColor = Line.UnplayedFillColorTransition.Value;
        var playedStrokeColor = Line.PlayedStrokeColorTransition.Value;
        var unplayedStrokeColor = Line.UnplayedStrokeColorTransition.Value;

        var subLineLayoutBounds = subLineRegion.LayoutBounds.Extend(StrokeWidth, StrokeWidth / 2f);
        Rect subLineRect = new(
            subLineLayoutBounds.X + Line.PrimaryPosition.X,
            subLineLayoutBounds.Y + Line.PrimaryPosition.Y,
            subLineLayoutBounds.Width,
            subLineLayoutBounds.Height
        );

        var progressInRegion = CalculateRegionPlayProgress(regionIndex);
        var fadeProgressInRegion = 1f / subLineRegion.CharacterCount * 0.5f;

        if (subLineRegion.CharacterIndex >= Line.PrimaryRenderChars.Count)
        {
            return;
        }

        var firstCharProgressInRegion =
            Math.Clamp(
                (float)Line.PrimaryRenderChars[subLineRegion.CharacterIndex].GetPlayProgress(CurrentProgressMs), 0f,
                1f);

        // RenderLyricsRegion 缓存
        var region = Line.RenderLyricsRegions[regionIndex];

        var playedFill = ColorExtensions.FromAppColor(playedFillColor.WithAlpha((byte)(255 * playedOpacity)));
        var unplayedFill = ColorExtensions.FromAppColor(unplayedFillColor.WithAlpha((byte)(255 * unplayedOpacity)));
        var playedStroke = ColorExtensions.FromAppColor(playedStrokeColor.WithAlpha((byte)(255 * playedOpacity)));
        var unplayedStroke = ColorExtensions.FromAppColor(unplayedStrokeColor.WithAlpha((byte)(255 * unplayedOpacity)));

        var fadeWidthInRegion = fadeProgressInRegion * firstCharProgressInRegion;

        Line.EnsureGradientBrushes(resourceCreator, ds.Device);
        Line.PlayedFillBrush.Color = playedFill;
        Line.UnplayedFillBrush.Color = unplayedFill;
        Line.PlayedStrokeBrush.Color = playedStroke;
        Line.UnplayedStrokeBrush.Color = unplayedStroke;

        var hasStroke = Line.CachedStroke != null && region.FinalStrokeEffect != null &&
                        region.CombinedEffect != null;

        var fillFadeBrush = region.GetFillFadeBrush(resourceCreator, ds.Device, playedFill, unplayedFill);
        var strokeFadeBrush = hasStroke
            ? region.GetStrokeFadeBrush(resourceCreator, ds.Device, playedStroke, unplayedStroke)
            : null;

        using var fillGradientLayer = new CanvasCommandList(resourceCreator);
        using (var gds = fillGradientLayer.CreateDrawingSession())
        {
            DrawGradientSegments(gds, subLineRect, progressInRegion, fadeWidthInRegion,
                Line.PlayedFillBrush, Line.UnplayedFillBrush, fillFadeBrush);
        }

        region.FinalFillEffect.Source = fillGradientLayer;
        ICanvasImage finalOutputImage = region.FinalFillEffect;

        using var strokeGradientLayer = hasStroke ? new CanvasCommandList(resourceCreator) : null;

        if (hasStroke)
        {
            using (var gds = strokeGradientLayer!.CreateDrawingSession())
            {
                DrawGradientSegments(gds, subLineRect, progressInRegion, fadeWidthInRegion,
                    Line.PlayedStrokeBrush, Line.UnplayedStrokeBrush, strokeFadeBrush!);
            }

            region.FinalStrokeEffect!.Source = strokeGradientLayer;
            finalOutputImage = region.CombinedEffect!;
        }

        var hdrEnabled = HdrHighlightGain > 1 && playedOpacity > 0;
        using var hdrFrontMask = hdrEnabled && progressInRegion is > 0 and < 1
            ? CreateHdrFrontMask(resourceCreator, subLineRect, progressInRegion,
                fadeProgressInRegion * firstCharProgressInRegion, subLineRegion.CharacterCount)
            : null;
        using var hdrFill = hdrFrontMask != null || (hdrEnabled && LyricsWindowStatus.LyricsEffectSettings.IsLyricsGlowEffectEnabled)
            ? new HdrGlyphFill(region, hdrFrontMask, subLineRect)
            : null;
        var normalBoost = hdrFrontMask == null ? 0 : Math.Min(HdrHighlightGain, NormalFrontGain) - 1;

        if (hdrFill == null && !LyricsWindowStatus.LyricsEffectSettings.IsLyricsFloatAnimationEnabled &&
            !LyricsWindowStatus.LyricsEffectSettings.IsLyricsGlowEffectEnabled &&
            !LyricsWindowStatus.LyricsEffectSettings.IsLyricsScaleEffectEnabled &&
            ShadowAmount <= 0)
        {
            // 整行直绘快路径同样应用非换行滚动偏移，与逐字符路径保持一致
            DrawWholeRegion(ds, finalOutputImage);
        }
        else
        {
            var endCharIndex = subLineRegion.CharacterIndex + subLineRegion.CharacterCount;
            for (var i = subLineRegion.CharacterIndex; i < endCharIndex; i++)
            {
                DrawSingleCharacter(ds, i, finalOutputImage, hdrFill, normalBoost, playedFill);
            }
        }
    }

    private void DrawWholeRegion(CanvasDrawingSession ds, ICanvasImage image)
    {
        if (LyricsWindowStatus == null || Line == null || LyricsWindowStatus.LyricsStyleSettings.AutoWrap)
        {
            ds.DrawImage(image);
            return;
        }

        var offset = Line.PrimaryXOffsetTransition.Value;
        if (offset == 0)
        {
            ds.DrawImage(image);
            return;
        }

        var previousTransform = ds.Transform;
        var translation = GetNonAutoWrapOffsetVector(offset);
        ds.Transform = Matrix3x2.CreateTranslation(translation.X, translation.Y) * previousTransform;
        try
        {
            ds.DrawImage(image);
        }
        finally
        {
            ds.Transform = previousTransform;
        }
    }

    private void DrawSingleCharacter(CanvasDrawingSession ds, int charIndex, ICanvasImage source,
        HdrGlyphFill? hdrFill, float normalBoost, Color hdrColor)
    {
        if (LyricsWindowStatus == null || Line?.PrimaryTextLayout == null ||
            charIndex >= Line.PrimaryRenderChars.Count)
        {
            return;
        }

        var renderChar = Line.PrimaryRenderChars[charIndex];
        var (sourceCharRect, destCharRect) = GetCharacterRects(renderChar, Line,
            LyricsWindowStatus.LyricsStyleSettings.AutoWrap);

        var shadowAmount = ShadowAmount;
        if (shadowAmount > 0)
        {
            var shadowBlur = shadowAmount * CachedImageEffects.ShadowBlurFactor;
            var shadowPadding = shadowBlur * 3;
            renderChar.Crop.Source = source;
            renderChar.Crop.SourceRectangle = sourceCharRect;
            renderChar.Shadow.BlurAmount = shadowBlur;
            renderChar.Shadow.ShadowColor = Color.FromArgb(CachedImageEffects.ShadowAlpha, 0, 0, 0);

            var shadowSource = sourceCharRect.Extend(shadowPadding);
            var shadowDestination = destCharRect.Extend(shadowPadding)
                .AddY(shadowAmount * CachedImageEffects.ShadowOffsetFactor);
            ds.DrawImage(renderChar.Shadow, shadowDestination, shadowSource);
        }

        var hdrGlowStrength = 0f;
        var playedRect = sourceCharRect;
        var glowBlur = (float)renderChar.GlowTransition.Value;
        if (glowBlur > 0)
        {
            playedRect = GetPlayedCharCropRect(sourceCharRect, renderChar.ProgressPlayed);
            renderChar.Crop.SourceRectangle = playedRect;
            renderChar.Crop.Source = source;
            renderChar.Glow.BlurAmount = glowBlur;
            var glowSource = sourceCharRect.Extend(sourceCharRect.Height);
            var glowDestination = destCharRect.Extend(destCharRect.Height);
            ds.DrawImage(renderChar.Glow, glowDestination, glowSource);
            if (hdrFill != null && LyricsWindowStatus.LyricsEffectSettings.IsLyricsGlowEffectEnabled)
            {
                hdrGlowStrength = EasingHelper.SmoothStep(Math.Clamp(glowBlur / 4, 0, 1));
                renderChar.DrawHdrHalo(ds, glowSource, glowDestination, HdrHighlightGain, hdrColor, hdrGlowStrength);
            }
        }

        if (hdrFill != null && (normalBoost > 0 || hdrGlowStrength > 0))
        {
            var peakBoost = HdrHighlightGain - 1;
            var frontBoost = normalBoost > 0 ? normalBoost + (peakBoost - normalBoost) * hdrGlowStrength : 0;
            source = hdrFill.Apply(playedRect, frontBoost, peakBoost * hdrGlowStrength * 0.78f);
        }

        ds.DrawImage(source, destCharRect, sourceCharRect);
    }

    private CanvasCommandList CreateHdrFrontMask(ICanvasResourceCreator resourceCreator, Rect regionRect,
        float progress, float fadeWidth, int characterCount)
    {
        using var brush = CreateGradientBrush(resourceCreator,
            CreateHdrFrontStops(progress, fadeWidth, characterCount), regionRect);
        var mask = new CanvasCommandList(resourceCreator);
        using (var fill = mask.CreateDrawingSession())
        {
            fill.FillRectangle(regionRect, brush);
        }

        return mask;
    }

    internal static CanvasGradientStop[] CreateHdrFrontStops(float progress, float fadeWidth, int characterCount)
    {
        var trail = Math.Min(0.22f, 0.9f / characterCount);
        var leadingFade = Math.Min(fadeWidth, trail * 0.25f);
        var edgeFade = EasingHelper.SmoothStep(Math.Clamp(Math.Min(progress, 1 - progress) / (trail * 0.65f), 0, 1));
        var peakAlpha = (byte)MathF.Round(255 * edgeFade);

        return
        [
            new() { Position = progress - trail, Color = Color.FromArgb(0, 255, 255, 255) },
            new() { Position = progress - trail * 0.65f, Color = Color.FromArgb((byte)(peakAlpha * 0.28f), 255, 255, 255) },
            new() { Position = progress - trail * 0.14f, Color = Color.FromArgb(peakAlpha, 255, 255, 255) },
            new() { Position = progress, Color = Color.FromArgb((byte)(peakAlpha * 0.85f), 255, 255, 255) },
            new() { Position = progress + leadingFade, Color = Color.FromArgb(0, 255, 255, 255) }
        ];
    }

    private (Rect Source, Rect Destination) GetCharacterRects(RenderLyricsChar character, RenderLyricsLine line,
        bool autoWrap)
    {
        var rect = character.LayoutRect;
        var source = new Rect(rect.X + line.PrimaryPosition.X, rect.Y + line.PrimaryPosition.Y, rect.Width, rect.Height);
        var destination = ApplyFloatOffset(source.Scale(character.ScaleTransition.Value), character.FloatTransition.Value);
        if (!autoWrap)
        {
            destination = ApplyNonAutoWrapOffset(destination, line.PrimaryXOffsetTransition.Value);
        }

        return (source, destination);
    }

    private static void DrawImageWithEffects(CanvasDrawingSession ds, CachedImageEffects cache, ICanvasImage? source,
        Rect srcRect, Rect destRect, double blur, double opacity, int shadowAmount)
    {
        if (source == null)
        {
            return;
        }

        if (blur <= 0.01 && opacity >= 0.999 && shadowAmount <= 0)
        {
            ds.DrawImage(source, destRect, srcRect);
            return;
        }

        cache.Draw(ds, source, srcRect, destRect, blur, opacity, shadowAmount);
    }
}
