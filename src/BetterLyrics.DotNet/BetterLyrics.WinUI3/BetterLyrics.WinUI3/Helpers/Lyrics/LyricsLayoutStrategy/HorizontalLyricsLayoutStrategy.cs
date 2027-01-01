using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Extensions;
using BetterLyrics.Core.Helpers.Lyrics;
using BetterLyrics.Core.Models.Settings;
using BetterLyrics.WinUI3.Models.Lyrics;
using Microsoft.Graphics.Canvas.Text;
using Microsoft.Graphics.Canvas.UI.Xaml;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Windows.Foundation;

namespace BetterLyrics.WinUI3.Helpers.Lyrics.LyricsLayoutStrategy;

public class HorizontalLyricsLayoutStrategy : LyricsLayoutStrategyBase
{
    /// <summary>
    /// 重排歌词，Y 轴从 0 刻度开始算
    /// </summary>
    /// <param name="resourceCreator"></param>
    /// <param name="lyricsData"></param>
    /// <param name="status"></param>
    /// <param name="appSettings"></param>
    /// <param name="canvasWidth"></param>
    /// <param name="canvasHeight"></param>
    /// <param name="lyricsWidth"></param>
    /// <param name="lyricsHeight"></param>
    public override void MeasureAndArrange(
        ICanvasAnimatedControl? resourceCreator,
        IList<RenderLyricsLine>? lines,
        LyricsWindowStatus status,
        AppSettings appSettings,
        double canvasWidth,
        double canvasHeight,
        double lyricsWidth,
        double lyricsHeight)
    {
        if (lines == null || resourceCreator == null)
        {
            return;
        }

        var style = status.LyricsStyleSettings;

        if (style.IsFixedRowLayout && style.LyricsLayoutOrientation == LyricsLayoutOrientation.Horizontal)
        {
            MeasureAndArrangeFixedRows(resourceCreator, lines, status, appSettings, canvasWidth, lyricsWidth,
                lyricsHeight);
            return;
        }

        // 计算字体大小
        int originalFontSize, phoneticFontSize, translatedFontSize;

        if (style.IsDynamicLyricsFontSize)
        {
            var lyricsLayoutMetrics = LyricsLayoutHelper.CalculateLayout(canvasWidth, canvasHeight);

            phoneticFontSize = (int)lyricsLayoutMetrics.TransliterationSize;
            originalFontSize = (int)lyricsLayoutMetrics.MainLyricsSize;
            translatedFontSize = (int)lyricsLayoutMetrics.TranslationSize;
        }
        else
        {
            phoneticFontSize = style.PhoneticLyricsFontSize;
            originalFontSize = style.OriginalLyricsFontSize;
            translatedFontSize = style.TranslatedLyricsFontSize;
        }

        var fontWeight = style.LyricsFontWeight;

        // 排版 (横排 Y 从 0 开始往正数递增)
        double currentX = 0;
        double currentY = 0;

        foreach (var line in lines)
        {
            if (line == null)
            {
                continue;
            }

            double actualWidth = 0;

            var alignment = style.UseInternalLyricsAlignment
                ? line.HorizontalAlignmentType ?? style.LyricsAlignmentType
                : style.LyricsAlignmentType;

            if (alignment == TextAlignmentType.LeftRight)
            {
                alignment = lines.IndexOf(line) % 2 == 0 ? TextAlignmentType.Left : TextAlignmentType.Right;
            }

            line.RecreateTextLayout(
                resourceCreator,
                appSettings.TranslationSettings.IsMandarinRomanizationEnabled ||
                appSettings.TranslationSettings.IsCantoneseRomanizationEnabled ||
                appSettings.TranslationSettings.IsJapaneseRomanizationEnabled ||
                appSettings.TranslationSettings.IsKoreanRomanizationEnabled,
                appSettings.TranslationSettings.IsTranslationEnabled,
                phoneticFontSize, originalFontSize, translatedFontSize,
                fontWeight,
                style.LyricsCJKFontFamily, style.LyricsWesternFontFamily,
                lyricsWidth, lyricsHeight,
                alignment, style.AutoWrap,
                style.LyricsLayoutOrientation
            );

            line.RecreateTextGeometry();
            line.DisposeLineCaches();

            var startY = currentY; // 记录本行的初始顶部位置

            // 找出当前行实际存在的图层，并按设置里的顺序排列
            var validLayers = new List<(LyricsLayerConfig Type, CanvasTextLayout Layout, Rect Bounds)>();
            foreach (var layer in style.LyricsLayerOrder)
            {
                var layout = layer.LyricsLayerType switch
                {
                    LyricsLayerType.Primary => line.PrimaryTextLayout,
                    LyricsLayerType.Secondary => line.SecondaryTextLayout,
                    LyricsLayerType.Tertiary => line.TertiaryTextLayout,
                    _ => null
                };

                if (layout != null)
                {
                    validLayers.Add((layer, layout, layout.LayoutBounds));
                }
            }

            // 按顺序从上往下排
            for (var i = 0; i < validLayers.Count; i++)
            {
                var (layer, layout, bounds) = validLayers[i];
                var type = layer.LyricsLayerType;

                var pos = new Vector2((float)(currentX - bounds.X), (float)(currentY - bounds.Y));

                // 赋值给对应的图层
                if (type == LyricsLayerType.Primary)
                {
                    line.PrimaryPosition = pos;
                }
                else if (type == LyricsLayerType.Secondary)
                {
                    line.SecondaryPosition = pos;
                }
                else if (type == LyricsLayerType.Tertiary)
                {
                    line.TertiaryPosition = pos;
                }

                currentY += bounds.Height;
                actualWidth = Math.Max(actualWidth, bounds.Width);

                // 如果不是最后一个图层，则加上层间距 (避免底部多出空隙)
                if (i < validLayers.Count - 1)
                {
                    currentY += bounds.Height / layout.LineCount * style.LyricsLineInnerSpacingFactor;
                }
            }

            // 初始包围盒上下边界
            line.TopLeftPosition = new Vector2((float)currentX, (float)startY);
            line.BottomRightPosition = new Vector2((float)(currentX + actualWidth), (float)currentY);

            // 行间距
            if (line.PrimaryTextLayout != null)
            {
                currentY += line.PrimaryTextLayout.LayoutBounds.Height / line.PrimaryTextLayout.LineCount *
                            style.LyricsLineOverallSpacingFactor;
            }

            // 计算全局 X 轴偏移量
            var offsetX = alignment switch
            {
                TextAlignmentType.Left => 0,
                TextAlignmentType.Center => (lyricsWidth - actualWidth) / 2,
                TextAlignmentType.Right => lyricsWidth - actualWidth,
                _ => 0
            };

            // 应用包围盒 X 轴偏移
            line.TopLeftPosition = line.TopLeftPosition.AddX((float)offsetX);
            line.BottomRightPosition = line.BottomRightPosition.AddX((float)offsetX);

            // 计算每个子层内部的相对 X 轴偏移，让长短文本相互对齐
            if (line.TertiaryTextLayout != null)
            {
                var relativeX = alignment switch
                {
                    TextAlignmentType.Center => (actualWidth - line.TertiaryTextLayout.LayoutBounds.Width) / 2,
                    TextAlignmentType.Right => actualWidth - line.TertiaryTextLayout.LayoutBounds.Width,
                    _ => 0
                };
                line.TertiaryPosition = line.TertiaryPosition.AddX((float)(offsetX + relativeX));
            }

            if (line.PrimaryTextLayout != null)
            {
                var relativeX = alignment switch
                {
                    TextAlignmentType.Center => (actualWidth - line.PrimaryTextLayout.LayoutBounds.Width) / 2,
                    TextAlignmentType.Right => actualWidth - line.PrimaryTextLayout.LayoutBounds.Width,
                    _ => 0
                };
                line.PrimaryPosition = line.PrimaryPosition.AddX((float)(offsetX + relativeX));
            }

            if (line.SecondaryTextLayout != null)
            {
                var relativeX = alignment switch
                {
                    TextAlignmentType.Center => (actualWidth - line.SecondaryTextLayout.LayoutBounds.Width) / 2,
                    TextAlignmentType.Right => actualWidth - line.SecondaryTextLayout.LayoutBounds.Width,
                    _ => 0
                };
                line.SecondaryPosition = line.SecondaryPosition.AddX((float)(offsetX + relativeX));
            }

            // 更新旋转与缩放的中心点
            double centerY = (line.TopLeftPosition.Y + line.BottomRightPosition.Y) / 2;

            line.CenterPosition = alignment switch
            {
                TextAlignmentType.Left => new Vector2(0, (float)centerY),
                TextAlignmentType.Center => new Vector2((float)(lyricsWidth / 2), (float)centerY),
                TextAlignmentType.Right => new Vector2((float)lyricsWidth, (float)centerY),
                _ => line.CenterPosition
            };

            line.RecreateRenderChars(style.LyricsFontStrokeWidth);
        }
    }

    /// <summary>
    /// 计算为了让当前歌词行的竖直几何中心点对齐到 0（原点），画布应该移动的距离（从画布最初始状态计算的值）
    /// </summary>
    public override double? CalculateTargetScrollOffset(IList<RenderLyricsLine>? lines, int playingLineIndex)
    {
        if (lines == null || lines.Count == 0)
        {
            return null;
        }

        var currentLine = lines.ElementAtOrDefault(playingLineIndex);
        if (currentLine?.PrimaryTextLayout == null)
        {
            return null;
        }

        return -currentLine.CenterPosition.Y;
    }

    /// <summary>
    /// 计算当前屏幕可见的行范围
    /// 返回值: (StartVisibleIndex, EndVisibleIndex)
    /// </summary>
    public override (int Start, int End) CalculateVisibleRange(
        IList<RenderLyricsLine>? lines,
        double currentScrollOffset,
        double lyricsY,
        double lyricsHeight,
        double playingLineTopOffsetFactor
    )
    {
        if (lines == null || lines.Count == 0)
        {
            return (-1, -1);
        }

        var offset = currentScrollOffset + lyricsY + lyricsHeight * playingLineTopOffsetFactor;

        var start = FindFirstVisibleLine(lines, offset, lyricsY);
        var end = FindLastVisibleLine(lines, offset, lyricsY, lyricsHeight);

        // 修正边界情况
        if (start != -1 && end == -1)
        {
            end = lines.Count - 1;
        }

        return (start, end);
    }

    public override double CalculateActualSize(IList<RenderLyricsLine>? lines)
    {
        if (lines == null || lines.Count == 0)
        {
            return 0;
        }

        return lines.Last().BottomRightPosition.Y;
    }

    public override int FindMouseHoverLineIndex(
        IList<RenderLyricsLine>? lines,
        bool isMouseInLyricsArea,
        Point mousePosition,
        double currentScrollOffset,
        double lyricsY,
        double lyricsHeight,
        double playingLineTopOffsetFactor
    )
    {
        if (!isMouseInLyricsArea)
        {
            return -1;
        }

        if (lines == null || lines.Count == 0)
        {
            return -1;
        }

        var yOffset = currentScrollOffset + lyricsHeight * playingLineTopOffsetFactor;

        int left = 0, right = lines.Count - 1, result = -1;
        while (left <= right)
        {
            var mid = (left + right) / 2;
            var line = lines[mid];
            if (line.PrimaryTextLayout == null)
            {
                break;
            }

            var lineBottomY = yOffset + line.BottomRightPosition.Y;
            if (lineBottomY >= mousePosition.Y)
            {
                result = mid;
                right = mid - 1;
            }
            else
            {
                left = mid + 1;
            }
        }

        if (result != -1)
        {
            var line = lines[result];
            double lineLeftX = line.TopLeftPosition.X;
            double lineRightX = line.BottomRightPosition.X;
            var lineTopY = yOffset + line.TopLeftPosition.Y;
            if (mousePosition.X < lineLeftX || mousePosition.X > lineRightX || mousePosition.Y < lineTopY)
            {
                result = -1;
            }
        }

        return result;
    }

    /// <summary>
    /// 固定行数排版：歌词区均分为 N 个等高槽位，每句占一个槽。
    /// 槽内按图层顺序为音译/原文/翻译保留固定区域，原文区位置与行内容无关，
    /// 因此同一首歌里每句的主行位置一致；滚动、可见范围与动画继续复用现有机制。
    /// </summary>
    private static void MeasureAndArrangeFixedRows(
        ICanvasAnimatedControl resourceCreator,
        IList<RenderLyricsLine> lines,
        LyricsWindowStatus status,
        AppSettings appSettings,
        double canvasWidth,
        double lyricsWidth,
        double lyricsHeight)
    {
        var style = status.LyricsStyleSettings;
        var translationSettings = appSettings.TranslationSettings;

        // 只为本曲中实际存在的附属图层预留槽内空间：
        // 开了翻译但本曲没有译文时，普通歌仍然按干净的原文槽位排版。
        var hasPhonetic = status.HasPhoneticLyrics &&
                          (translationSettings.IsMandarinRomanizationEnabled ||
                           translationSettings.IsCantoneseRomanizationEnabled ||
                           translationSettings.IsJapaneseRomanizationEnabled ||
                           translationSettings.IsKoreanRomanizationEnabled);
        var hasTranslation = status.HasTranslationLyrics && translationSettings.IsTranslationEnabled;

        var rowCount = status.EffectiveFixedRowCount;
        var metrics = LyricsLayoutHelper.CalculateFixedRowLayout(
            canvasWidth, lyricsHeight, rowCount, hasPhonetic, hasTranslation,
            style.FixedRowPhoneticRatio, style.FixedRowTranslationRatio,
            style.LyricsLineInnerSpacingFactor, style.LyricsLineOverallSpacingFactor);

        var originalFontSize = Math.Max(1, (int)metrics.MainLyricsSize);
        var phoneticFontSize = Math.Max(1, (int)metrics.TransliterationSize);
        var translatedFontSize = Math.Max(1, (int)metrics.TranslationSize);

        var slotHeight = lyricsHeight / rowCount;
        var innerSpacing = Math.Clamp(style.LyricsLineInnerSpacingFactor, 0, 2);
        var rowGap = originalFontSize * innerSpacing;

        // 槽内分区顺序遵循图层顺序，但只保留全局启用的图层；原文永远保留
        var zoneTypes = new List<LyricsLayerType>(3);
        foreach (var layer in style.LyricsLayerOrder)
        {
            var type = layer.LyricsLayerType;
            if (type == LyricsLayerType.Primary ||
                (type == LyricsLayerType.Secondary && hasTranslation) ||
                (type == LyricsLayerType.Tertiary && hasPhonetic))
            {
                if (!zoneTypes.Contains(type))
                {
                    zoneTypes.Add(type);
                }
            }
        }
        if (!zoneTypes.Contains(LyricsLayerType.Primary))
        {
            zoneTypes.Insert(0, LyricsLayerType.Primary);
        }

        var fontWeight = style.LyricsFontWeight;

        TextAlignmentType CreateLayout(RenderLyricsLine line, int index)
        {
            var alignment = style.UseInternalLyricsAlignment
                ? line.HorizontalAlignmentType ?? style.LyricsAlignmentType
                : style.LyricsAlignmentType;

            if (alignment == TextAlignmentType.LeftRight)
            {
                alignment = index % 2 == 0 ? TextAlignmentType.Left : TextAlignmentType.Right;
            }

            line.RecreateTextLayout(
                resourceCreator,
                hasPhonetic,
                hasTranslation,
                phoneticFontSize, originalFontSize, translatedFontSize,
                fontWeight,
                style.LyricsCJKFontFamily, style.LyricsWesternFontFamily,
                lyricsWidth, lyricsHeight,
                alignment, style.AutoWrap,
                style.LyricsLayoutOrientation);

            line.RecreateTextGeometry();
            line.DisposeLineCaches();

            return alignment;
        }

        // 固定行高系数由 LyricsLayoutHelper 统一给出，字号和槽内分区都基于同一预测行高，
        // 不再需要在排版时逐行测量。
        var unit = LyricsLayoutHelper.FixedRowLineHeightFactor * originalFontSize;

        // 分区高度只由字号比例决定，与具体行内容无关，因此所有槽共用同一套分区
        var zoneHeights = new double[zoneTypes.Count];
        var contentHeight = 0d;
        for (var z = 0; z < zoneTypes.Count; z++)
        {
            zoneHeights[z] = zoneTypes[z] switch
            {
                LyricsLayerType.Secondary => unit * (translatedFontSize / (double)originalFontSize),
                LyricsLayerType.Tertiary => unit * (phoneticFontSize / (double)originalFontSize),
                _ => unit
            };

            contentHeight += zoneHeights[z];
            if (z < zoneTypes.Count - 1)
            {
                contentHeight += rowGap;
            }
        }
        // 槽内留白上下均分：内容块居中，顶部和底部各占一半；
        // 相邻两行之间的空隙 = 上一行的底部留白 + 下一行的顶部留白，正好等于一份完整行距。
        var slotPadding = (slotHeight - contentHeight) / 2;

        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index];
            if (line == null)
            {
                continue;
            }

            var alignment = CreateLayout(line, index);

            var slotTop = index * slotHeight;
            var zoneTop = slotTop + slotPadding;

            double actualWidth = 0;
            for (var z = 0; z < zoneTypes.Count; z++)
            {
                var type = zoneTypes[z];
                var layout = type switch
                {
                    LyricsLayerType.Primary => line.PrimaryTextLayout,
                    LyricsLayerType.Secondary => line.SecondaryTextLayout,
                    LyricsLayerType.Tertiary => line.TertiaryTextLayout,
                    _ => null
                };

                var zoneHeight = zoneHeights[z];
                if (layout != null)
                {
                    var bounds = layout.LayoutBounds;
                    var position = new Vector2(
                        (float)-bounds.X,
                        (float)(zoneTop + (zoneHeight - bounds.Height) / 2 - bounds.Y));

                    if (type == LyricsLayerType.Primary)
                    {
                        line.PrimaryPosition = position;
                    }
                    else if (type == LyricsLayerType.Secondary)
                    {
                        line.SecondaryPosition = position;
                    }
                    else if (type == LyricsLayerType.Tertiary)
                    {
                        line.TertiaryPosition = position;
                    }

                    actualWidth = Math.Max(actualWidth, bounds.Width);
                }

                zoneTop += zoneHeight;
                if (z < zoneTypes.Count - 1)
                {
                    zoneTop += rowGap;
                }
            }

            var offsetX = alignment switch
            {
                TextAlignmentType.Left => 0,
                TextAlignmentType.Center => (lyricsWidth - actualWidth) / 2,
                TextAlignmentType.Right => lyricsWidth - actualWidth,
                _ => 0
            };

            ApplyHorizontalOffset(LyricsLayerType.Primary, line.PrimaryTextLayout);
            ApplyHorizontalOffset(LyricsLayerType.Secondary, line.SecondaryTextLayout);
            ApplyHorizontalOffset(LyricsLayerType.Tertiary, line.TertiaryTextLayout);

            line.TopLeftPosition = new Vector2((float)offsetX, (float)slotTop);
            line.BottomRightPosition = new Vector2((float)(offsetX + actualWidth), (float)(slotTop + slotHeight));

            var centerX = alignment switch
            {
                TextAlignmentType.Center => lyricsWidth / 2,
                TextAlignmentType.Right => lyricsWidth,
                _ => 0
            };
            line.CenterPosition = new Vector2((float)centerX, (float)(slotTop + slotHeight / 2));

            line.RecreateRenderChars(style.LyricsFontStrokeWidth);

            void ApplyHorizontalOffset(LyricsLayerType type, CanvasTextLayout? layout)
            {
                if (layout == null)
                {
                    return;
                }

                var relativeX = alignment switch
                {
                    TextAlignmentType.Center => (actualWidth - layout.LayoutBounds.Width) / 2,
                    TextAlignmentType.Right => actualWidth - layout.LayoutBounds.Width,
                    _ => 0
                };
                var delta = new Vector2((float)(offsetX + relativeX), 0);

                if (type == LyricsLayerType.Primary)
                {
                    line.PrimaryPosition += delta;
                }
                else if (type == LyricsLayerType.Secondary)
                {
                    line.SecondaryPosition += delta;
                }
                else if (type == LyricsLayerType.Tertiary)
                {
                    line.TertiaryPosition += delta;
                }
            }
        }
    }

    private static int FindFirstVisibleLine(IList<RenderLyricsLine> lines, double offset, double lyricsY)
    {
        int left = 0, right = lines.Count - 1, result = -1;
        while (left <= right)
        {
            var mid = (left + right) / 2;
            var line = lines[mid];
            if (line.PrimaryTextLayout == null)
            {
                break;
            }

            var value = offset + line.BottomRightPosition.Y;
            if (value >= lyricsY)
            {
                result = mid;
                right = mid - 1;
            }
            else
            {
                left = mid + 1;
            }
        }

        return result;
    }

    private static int FindLastVisibleLine(IList<RenderLyricsLine> lines, double offset, double lyricsY,
        double lyricsHeight)
    {
        int left = 0, right = lines.Count - 1, result = -1;
        while (left <= right)
        {
            var mid = (left + right) / 2;
            var line = lines[mid];
            if (line.PrimaryTextLayout == null)
            {
                break;
            }

            var value = offset + line.BottomRightPosition.Y;
            if (value >= lyricsY + lyricsHeight)
            {
                result = mid;
                right = mid - 1;
            }
            else
            {
                left = mid + 1;
            }
        }

        return result;
    }
}