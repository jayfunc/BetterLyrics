using BetterLyrics.Core.Constants;
using BetterLyrics.Core.Enums;
using BetterLyrics.Core.Models;
using BetterLyrics.Core.Models.Lyrics;
using BetterLyrics.Core.Models.Settings;

namespace BetterLyrics.Core.Helpers.Lyrics;

public class LyricsAnimator
{
    // 呼吸效果权重的淡入 / 淡出时长，用于消除行开始与结束播放时的缩放跳变
    private const double BreathingFadeInDurationSeconds = 0.35;
    private const double BreathingFadeOutDurationSeconds = 0.5;

    private readonly double _defaultScale = 0.75f;
    private readonly double _highlightedScale = 1.0f;

    public void UpdateLines(
        IList<BaseRenderLyricsLine>? lines,
        int startIndex,
        int endIndex,
        int primaryPlayingLineIndex,
        double lyricsWidth,
        double lyricsHeight,
        double targetScrollOffset,
        double playingLineTopOffsetFactor,
        LyricsStyleSettings lyricsStyle,
        LyricsEffectSettings lyricsEffect,
        ValueTransition<double> canvasScrollTransition,
        NowPlayingPalette albumArtThemeColors,
        TimeSpan elapsedTime,
        bool isMouseScrolling,
        bool isLayoutChanged,
        bool isPrimaryPlayingLineChanged,
        bool isMouseScrollingChanged,
        bool isArtThemeColorsChanged,
        double currentPositionMs
    )
    {
        if (lines == null || lines.Count == 0)
        {
            return;
        }

        if (primaryPlayingLineIndex < 0 || primaryPlayingLineIndex >= lines.Count)
        {
            return;
        }

        var primaryPlayingLine = lines[primaryPlayingLineIndex];

        var autoWrap = lyricsStyle.AutoWrap;
        var isVertical = lyricsStyle.LyricsLayoutOrientation == LyricsLayoutOrientation.Vertical;

        var phoneticOpacity = lyricsStyle.PhoneticLyricsOpacity / 100.0;
        var originalOpacity = lyricsStyle.UnplayedOriginalLyricsOpacity / 100.0;
        var translatedOpacity = lyricsStyle.TranslatedLyricsOpacity / 100.0;

        // 动态视口缓冲区域
        var spaceBefore = isVertical
            ? lyricsWidth * playingLineTopOffsetFactor
            : lyricsHeight * playingLineTopOffsetFactor;

        var spaceAfter = isVertical
            ? lyricsWidth * (1 - playingLineTopOffsetFactor)
            : lyricsHeight * (1 - playingLineTopOffsetFactor);

        var scrollTopDurationSec = lyricsEffect.LyricsScrollTopDuration / 1000.0;
        var scrollTopDelaySec = lyricsEffect.LyricsScrollTopDelay / 1000.0;
        var scrollBottomDurationSec = lyricsEffect.LyricsScrollBottomDuration / 1000.0;
        var scrollBottomDelaySec = lyricsEffect.LyricsScrollBottomDelay / 1000.0;
        var canvasTransDuration = canvasScrollTransition.DurationSeconds;

        var isBlurEnabled = lyricsEffect.IsLyricsBlurEffectEnabled;
        var isOutOfSightEnabled = lyricsEffect.IsLyricsOutOfSightEffectEnabled;
        var isFanEnabled = lyricsEffect.IsFanLyricsEnabled;
        var fanAngleRad = Math.PI * (lyricsEffect.FanLyricsAngle / 180.0);
        var isGlowEnabled = lyricsEffect.IsLyricsGlowEffectEnabled;
        var isFloatEnabled = lyricsEffect.IsLyricsFloatAnimationEnabled;
        var isScaleEnabled = lyricsEffect.IsLyricsScaleEffectEnabled;

        var safeStart = Math.Max(0, startIndex);
        var safeEnd = Math.Min(lines.Count - 1, endIndex + 1);

        for (var i = safeStart; i <= safeEnd; i++)
        {
            var line = lines[i];
            if (line == null)
            {
                continue;
            }

            var lineHeight = line.PrimaryLineHeight;
            if (lineHeight == null || lineHeight <= 0)
            {
                continue;
            }

            var isWordAnimationEnabled = lyricsEffect.WordByWordEffectMode switch
            {
                WordByWordEffectMode.Auto => line.IsPrimaryHasRealSyllableInfo,
                WordByWordEffectMode.Always => true,
                WordByWordEffectMode.Never => false,
                _ => line.IsPrimaryHasRealSyllableInfo
            };

            // 关闭译文 / 音译时先保持旧布局淡出，因此本行需要忽略其基础不透明度
            var linePhoneticOpacity = line.IsTertiaryVisible ? phoneticOpacity : 0;
            var lineTranslatedOpacity = line.IsSecondaryVisible ? translatedOpacity : 0;

            var targetCharFloat = lyricsEffect.IsLyricsFloatAnimationAmountAutoAdjust
                ? lineHeight.Value * 0.1
                : lyricsEffect.LyricsFloatAnimationAmount;
            var targetCharGlow = lyricsEffect.IsLyricsGlowEffectAmountAutoAdjust
                ? lineHeight.Value * 0.2
                : lyricsEffect.LyricsGlowEffectAmount;
            var targetCharScale = lyricsEffect.IsLyricsScaleEffectAmountAutoAdjust
                ? 1.15
                : lyricsEffect.LyricsScaleEffectAmount / 100.0;

            var maxAnimationDurationMs = Math.Max((line.EndMs ?? 0) - currentPositionMs, 0);

            var isSecondaryLinePlaying = line.GetIsPlaying(currentPositionMs);
            var isSecondaryLinePlayingChanged = line.IsPlayingLastFrame != isSecondaryLinePlaying;
            line.IsPlayingLastFrame = isSecondaryLinePlaying;

            // 呼吸效果权重仅在行播放期间为 1，进入 / 离开时平滑过渡，避免缩放突然开始或结束
            UpdateBreathingWeight(line, isSecondaryLinePlaying);

            // 行动画
            if (isLayoutChanged || isPrimaryPlayingLineChanged || isMouseScrollingChanged ||
                isSecondaryLinePlayingChanged || isArtThemeColorsChanged)
            {
                var lineCountDelta = i - primaryPlayingLineIndex;

                // 动态距离计算
                double distanceFromPlayingLine = isVertical
                    ? Math.Abs(line.TopLeftPosition.X - primaryPlayingLine.TopLeftPosition.X)
                    : Math.Abs(line.TopLeftPosition.Y - primaryPlayingLine.TopLeftPosition.Y);

                double distanceFactor;
                if (lineCountDelta < 0)
                {
                    distanceFactor = Math.Clamp(distanceFromPlayingLine / spaceBefore, 0, 1);
                }
                else
                {
                    distanceFactor = Math.Clamp(distanceFromPlayingLine / spaceAfter, 0, 1);
                }

                double scrollDuration;
                double scrollDelay;

                // Use the first visible line as the origin of the wave (delay = 0)
                int visibleIndex = i - startIndex;
                double totalVisible = Math.Max(1, endIndex - startIndex);
                // 循环含 endIndex + 1 的预加载行，visibleIndex 可能超过 totalVisible，
                // 需夹紧到 [0, 1] 避免向底部时长外推出负数
                double factor = Math.Clamp(visibleIndex / totalVisible, 0.0, 1.0); // 0.0 at top, 1.0 at bottom

                // Smoothly interpolate duration from TopDuration to BottomDuration
                double topExtraDuration = distanceFactor * (scrollTopDurationSec - canvasTransDuration);
                double bottomExtraDuration = distanceFactor * (scrollBottomDurationSec - canvasTransDuration);
                scrollDuration = Math.Max(0,
                    canvasTransDuration + (1.0 - factor) * topExtraDuration + factor * bottomExtraDuration);

                double baseDelay = scrollTopDelaySec; // Top delay acts as the base starting delay
                double staggerDelay = 0;

                // Reference: Apple Music-like exponential stagger delay curve
                // Note: This algorithm is a collaborative open-source evolution. It was initially inspired by
                // earlier versions of BetterLyrics, mathematically enhanced by Johnwikix in original-sound-hq-player,
                // and has now been ported back to BetterLyrics.
                // Ported back from: https://github.com/Johnwikix/original-sound-hq-player/blob/201e424e05cf56ad2679abab7f9bd8841f7ca887/External/AnimatedWin2dControls/AnimatedWin2dControls/Controls/AnimatedLyricsLineControl/Advance/Animation/LyricsAnimator.cs
                if (scrollBottomDelaySec > 0)
                {
                    double budget = Math.Min(0.4, Math.Max(0, scrollDuration) * 0.75);
                    staggerDelay = budget > 0
                        ? budget * (1.0 - Math.Exp(-visibleIndex * scrollBottomDelaySec / budget))
                        : 0;
                }

                scrollDelay = baseDelay + staggerDelay;

                line.BlurAmountTransition.SetDuration(scrollDuration);
                line.BlurAmountTransition.SetDelay(scrollDelay);
                line.BlurAmountTransition.Start(
                    isMouseScrolling || isSecondaryLinePlaying ? 0 : isBlurEnabled ? 5 * distanceFactor : 0);

                line.ScaleTransition.SetDuration(scrollDuration);
                line.ScaleTransition.SetDelay(scrollDelay);
                line.ScaleTransition.Start(
                    isSecondaryLinePlaying
                        ? _highlightedScale
                        : isOutOfSightEnabled
                            ? _highlightedScale - distanceFactor * (_highlightedScale - _defaultScale)
                            : _highlightedScale);

                // 正在淡出的译文 / 音译由关闭开关时的短过渡接管，避免被行滚动动画重新拉长
                if (line.IsTertiaryVisible)
                {
                    line.TertiaryOpacityTransition.SetDuration(scrollDuration);
                    line.TertiaryOpacityTransition.SetDelay(scrollDelay);
                    line.TertiaryOpacityTransition.Start(
                        isSecondaryLinePlaying
                            ? linePhoneticOpacity
                            : CalculateTargetOpacity(linePhoneticOpacity, linePhoneticOpacity, distanceFactor,
                                isMouseScrolling, lyricsEffect));
                }

                // 原文不透明度（已播放）
                line.PlayedPrimaryOpacityTransition.SetDuration(scrollDuration);
                line.PlayedPrimaryOpacityTransition.SetDelay(scrollDelay);
                line.PlayedPrimaryOpacityTransition.Start(
                    isSecondaryLinePlaying
                        ? 1.0
                        : CalculateTargetOpacity(originalOpacity, 1.0, distanceFactor, isMouseScrolling,
                            lyricsEffect));
                // 原文不透明度（未播放）
                line.UnplayedPrimaryOpacityTransition.SetDuration(scrollDuration);
                line.UnplayedPrimaryOpacityTransition.SetDelay(scrollDelay);
                line.UnplayedPrimaryOpacityTransition.Start(
                    isSecondaryLinePlaying
                        ? originalOpacity
                        : CalculateTargetOpacity(originalOpacity, originalOpacity, distanceFactor, isMouseScrolling,
                            lyricsEffect));

                if (line.IsSecondaryVisible)
                {
                    line.SecondaryOpacityTransition.SetDuration(scrollDuration);
                    line.SecondaryOpacityTransition.SetDelay(scrollDelay);
                    line.SecondaryOpacityTransition.Start(
                        isSecondaryLinePlaying
                            ? lineTranslatedOpacity
                            : CalculateTargetOpacity(lineTranslatedOpacity, lineTranslatedOpacity, distanceFactor,
                                isMouseScrolling, lyricsEffect));
                }

                line.PlayedFillColorTransition.SetDuration(scrollDuration);
                line.PlayedFillColorTransition.SetDelay(scrollDelay);
                line.PlayedFillColorTransition.Start(isSecondaryLinePlaying
                    ? albumArtThemeColors.PlayedCurrentLineFillColor
                    : albumArtThemeColors.NonCurrentLineFillColor);

                line.UnplayedFillColorTransition.SetDuration(scrollDuration);
                line.UnplayedFillColorTransition.SetDelay(scrollDelay);
                line.UnplayedFillColorTransition.Start(isSecondaryLinePlaying
                    ? albumArtThemeColors.UnplayedCurrentLineFillColor
                    : albumArtThemeColors.NonCurrentLineFillColor);

                line.PlayedStrokeColorTransition.SetDuration(scrollDuration);
                line.PlayedStrokeColorTransition.SetDelay(scrollDelay);
                line.PlayedStrokeColorTransition.Start(isSecondaryLinePlaying
                    ? albumArtThemeColors.PlayedTextStrokeColor
                    : albumArtThemeColors.UnplayedTextStrokeColor);

                line.UnplayedStrokeColorTransition.SetDuration(scrollDuration);
                line.UnplayedStrokeColorTransition.SetDelay(scrollDelay);
                line.UnplayedStrokeColorTransition.Start(isSecondaryLinePlaying
                    ? albumArtThemeColors.UnplayedTextStrokeColor
                    : albumArtThemeColors.UnplayedTextStrokeColor);

                line.AngleTransition.SetInterpolator(canvasScrollTransition.Interpolator);
                line.AngleTransition.SetDuration(scrollDuration);
                line.AngleTransition.SetDelay(scrollDelay);
                line.AngleTransition.Start(
                    isFanEnabled && !isMouseScrolling
                        ? fanAngleRad * distanceFactor * (i > primaryPlayingLineIndex ? 1 : -1)
                        : 0);

                if (isLayoutChanged || isPrimaryPlayingLineChanged || isMouseScrollingChanged)
                {
                    line.OffsetTransition.SetInterpolator(canvasScrollTransition.Interpolator);
                    line.OffsetTransition.SetDuration(scrollDuration);
                    line.OffsetTransition.SetDelay(scrollDelay);
                    line.OffsetTransition.IsSpring = lyricsEffect.LyricsScrollEasingType == EasingType.Spring;
                    if (isLayoutChanged)
                    {
                        line.OffsetTransition.JumpTo(targetScrollOffset);
                    }
                    else
                    {
                        line.OffsetTransition.Start(targetScrollOffset);
                    }
                }
            }

            line.UpdatePlayedColorFadeState(isSecondaryLinePlaying, isSecondaryLinePlayingChanged);

            if (isWordAnimationEnabled)
            {
                if (isSecondaryLinePlayingChanged)
                {
                    // 辉光动画（从行首开始到当前）
                    if (isGlowEnabled && lyricsEffect.LyricsGlowEffectScope ==
                                      LyricsEffectScope.LineStartToCurrentChar
                                      && isSecondaryLinePlaying)
                    {
                        foreach (var renderChar in line.PrimaryRenderChars)
                        {
                            var stepInOutDuration =
                                Math.Min(Time.AnimationDuration.TotalMilliseconds, maxAnimationDurationMs) / 2.0 /
                                1000.0;
                            var stepLastingDuration =
                                Math.Max(maxAnimationDurationMs / 1000.0 - stepInOutDuration * 2, 0);
                            renderChar.GlowTransition.Start(
                                new Keyframe<double>(targetCharGlow, stepInOutDuration),
                                new Keyframe<double>(targetCharGlow, stepLastingDuration),
                                new Keyframe<double>(0, stepInOutDuration)
                            );
                        }
                    }

                    // 浮动动画（控制整体）
                    if (isFloatEnabled)
                    {
                        foreach (var renderChar in line.PrimaryRenderChars)
                        {
                            if (isSecondaryLinePlaying)
                            {
                                if (renderChar.EndMs < currentPositionMs)
                                {
                                    // 确保已播放的部分恢复原位
                                    renderChar.FloatTransition.JumpTo(0);
                                }
                                else
                                {
                                    // 下沉（以便后续上浮）
                                    renderChar.FloatTransition.Start(targetCharFloat);
                                }
                            }
                            else
                            {
                                // 恢复初始状态（相当于上浮）
                                renderChar.FloatTransition.Start(0);
                            }
                        }
                    }
                }

                // 浮动动画（控制单个）
                foreach (var renderChar in line.PrimaryRenderChars)
                {
                    renderChar.ProgressPlayed = renderChar.GetPlayProgress(currentPositionMs);

                    var isCharPlaying = renderChar.GetIsPlaying(currentPositionMs);
                    var isCharPlayingChanged = renderChar.IsPlayingLastFrame != isCharPlaying;

                    if (isCharPlayingChanged)
                    {
                        if (isFloatEnabled)
                        {
                            renderChar.FloatTransition.SetDurationMs(
                                Math.Min(lyricsEffect.LyricsFloatAnimationDuration, maxAnimationDurationMs));
                            renderChar.FloatTransition.Start(0);
                        }

                        renderChar.IsPlayingLastFrame = isCharPlaying;
                    }
                    else
                    {
                        if (!isCharPlaying && currentPositionMs > renderChar.EndMs &&
                            renderChar.FloatTransition.Value != 0)
                        {
                            renderChar.FloatTransition.SetDurationMs(
                                Math.Min(lyricsEffect.LyricsFloatAnimationDuration, maxAnimationDurationMs));
                            renderChar.FloatTransition.Start(0);
                        }
                    }
                }

                foreach (var syllable in line.PrimaryRenderSyllables)
                {
                    var isSyllablePlaying = syllable.GetIsPlaying(currentPositionMs);
                    var isSyllablePlayingChanged = syllable.IsPlayingLastFrame != isSyllablePlaying;

                    var desiredAnimationDurationMs = Math.Max((syllable.EndMs ?? 0) - currentPositionMs, 0);

                    if (isSyllablePlayingChanged)
                    {
                        // 缩放
                        if (isScaleEnabled && isSyllablePlaying)
                        {
                            foreach (var renderChar in syllable.ChildrenRenderLyricsChars)
                            {
                                if (syllable.DurationMs >= lyricsEffect.LyricsScaleEffectLongSyllableDuration)
                                {
                                    var (inDuration, outDuration) =
                                        CalculateSegmentDuration(desiredAnimationDurationMs / 1000.0,
                                            maxAnimationDurationMs / 1000.0);
                                    renderChar.ScaleTransition.Start(
                                        new Keyframe<double>(targetCharScale, inDuration),
                                        new Keyframe<double>(1.0, outDuration)
                                    );
                                }
                            }
                        }

                        // 辉光（长音节）
                        if (isGlowEnabled && isSyllablePlaying && lyricsEffect.LyricsGlowEffectScope ==
                            LyricsEffectScope.LongDurationSyllable
                            && syllable.DurationMs >= lyricsEffect.LyricsGlowEffectLongSyllableDuration)
                        {
                            foreach (var renderChar in syllable.ChildrenRenderLyricsChars)
                            {
                                var (inDuration, outDuration) =
                                    CalculateSegmentDuration(desiredAnimationDurationMs / 1000.0,
                                        maxAnimationDurationMs / 1000.0);
                                renderChar.GlowTransition.Start(
                                    new Keyframe<double>(targetCharGlow, inDuration),
                                    new Keyframe<double>(0, outDuration)
                                );
                            }
                        }

                        syllable.IsPlayingLastFrame = isSyllablePlaying;
                    }
                }

                foreach (var renderChar in line.PrimaryRenderChars)
                {
                    renderChar.Update(elapsedTime);
                }
            }

            if (!autoWrap)
            {
                // 长文本跑马灯滚动计算，竖排用高度做极限比较，横排用宽度
                var layoutLimit = isVertical ? lyricsHeight : lyricsWidth;

                var pSize = line.PrimaryTextLayoutBounds != null ? (isVertical ? line.PrimaryTextLayoutBounds.Height : line.PrimaryTextLayoutBounds.Width) : 0;
                var sSize = line.SecondaryTextLayoutBounds != null ? (isVertical ? line.SecondaryTextLayoutBounds.Height : line.SecondaryTextLayoutBounds.Width) : 0;
                var tSize = line.TertiaryTextLayoutBounds != null ? (isVertical ? line.TertiaryTextLayoutBounds.Height : line.TertiaryTextLayoutBounds.Width) : 0;

                var alignmentForNonWrap = lyricsStyle.UseInternalLyricsAlignment
                    ? line.HorizontalAlignmentType ?? lyricsStyle.LyricsAlignmentType
                    : lyricsStyle.LyricsAlignmentType;
                if (alignmentForNonWrap == TextAlignmentType.LeftRight)
                {
                    alignmentForNonWrap = i % 2 == 0 ? TextAlignmentType.Left : TextAlignmentType.Right;
                }

                // 滚动保持在当前行窗口内：播放结束后到下一句开始前仍停在终点，
                // 只有下一句歌词开始（本句不再是当前行）才回位
                var nextLyricStartMs = GetNextLyricStartMs(lines, i);
                var isCurrentLine = isSecondaryLinePlaying ||
                                    (currentPositionMs >= line.StartMs && currentPositionMs < nextLyricStartMs);
                var isCurrentLineChanged = line.IsNonWrapCurrentLastFrame != isCurrentLine;
                line.IsNonWrapCurrentLastFrame = isCurrentLine;

                if (isCurrentLine)
                {
                    // 滚动由文本播放位置驱动（与逐字高亮同源），停顿/拖腔不跟时间空转
                    var scrollProgress = line.GetPlayedFraction(currentPositionMs);
                    if (pSize > 0)
                    {
                        line.PrimaryXOffsetTransition.JumpTo(
                            CalculateTargetNonWrapOffset(alignmentForNonWrap, pSize, layoutLimit,
                                scrollProgress));
                    }
                    if (sSize > 0)
                    {
                        line.SecondaryXOffsetTransition.JumpTo(
                            CalculateTargetNonWrapOffset(alignmentForNonWrap, sSize, layoutLimit,
                                scrollProgress));
                    }
                    if (tSize > 0)
                    {
                        line.TertiaryXOffsetTransition.JumpTo(
                            CalculateTargetNonWrapOffset(alignmentForNonWrap, tSize, layoutLimit,
                                scrollProgress));
                    }
                }
                else if (isCurrentLineChanged)
                {
                    if (pSize > 0)
                    {
                        line.PrimaryXOffsetTransition.Start(
                            CalculateTargetNonWrapOffset(alignmentForNonWrap, pSize, layoutLimit, 0));
                    }
                    if (sSize > 0)
                    {
                        line.SecondaryXOffsetTransition.Start(
                            CalculateTargetNonWrapOffset(alignmentForNonWrap, sSize, layoutLimit, 0));
                    }
                    if (tSize > 0)
                    {
                        line.TertiaryXOffsetTransition.Start(
                            CalculateTargetNonWrapOffset(alignmentForNonWrap, tSize, layoutLimit, 0));
                    }
                }
            }

            line.Update(elapsedTime);
        }
    }

    private static void UpdateBreathingWeight(BaseRenderLyricsLine line, bool isPlaying)
    {
        var target = isPlaying ? 1.0 : 0.0;
        var transition = line.BreathingWeightTransition;

        // 目标未变化且动画已结束时无需重启，避免每帧都重置过渡
        if (transition.TargetValue == target && (transition.IsTransitioning || transition.Value == target))
        {
            return;
        }

        transition.SetDuration(isPlaying ? BreathingFadeInDurationSeconds : BreathingFadeOutDurationSeconds);
        transition.SetDelay(0);
        transition.Start(target);
    }

    private static double CalculateTargetOpacity(double baseOpacity, double baseOpacityWhenZeroDistanceFactor,
        double distanceFactor, bool isMouseScrolling, LyricsEffectSettings lyricsEffect)
    {
        double targetOpacity;
        if (distanceFactor == 0)
        {
            targetOpacity = baseOpacityWhenZeroDistanceFactor;
        }
        else
        {
            if (isMouseScrolling)
            {
                targetOpacity = baseOpacity;
            }
            else
            {
                if (lyricsEffect.IsLyricsFadeOutEffectEnabled)
                {
                    targetOpacity = (1 - distanceFactor) * baseOpacity;
                }
                else
                {
                    targetOpacity = baseOpacity;
                }
            }
        }

        return targetOpacity;
    }

    private static double GetNextLyricStartMs(IList<BaseRenderLyricsLine> lines, int index)
    {
        for (var i = index + 1; i < lines.Count; i++)
        {
            var next = lines[i];
            // 跳过占位行 / 空行，间隙呼吸圆点不应让本句提前回位
            if (next == null || string.IsNullOrWhiteSpace(next.PrimaryText))
            {
                continue;
            }

            return next.StartMs;
        }

        return double.PositiveInfinity;
    }

    private static double CalculateTargetNonWrapOffset(TextAlignmentType textAlignmentType, double actualSize,
        double limitSize, double progress)
    {
        var offset = textAlignmentType switch
        {
            TextAlignmentType.Center => (limitSize - actualSize) / 2,
            TextAlignmentType.Right => limitSize - actualSize,
            _ => 0
        };
        offset = -Math.Min(0, offset);
        var progressStartToScroll = limitSize * 0.5 / actualSize;
        var progressEndToScroll = 1 - progressStartToScroll;
        return -Math.Max(Math.Min(progress, progressEndToScroll) - progressStartToScroll, 0) * actualSize +
               offset;
    }

    private static (double InDuration, double OutDuration) CalculateSegmentDuration(double desiredDuration,
        double maxDuration)
    {
        var inDuration = Math.Min(desiredDuration, maxDuration);
        var outDuration = Math.Min(maxDuration - inDuration, Time.AnimationDuration.TotalSeconds);
        if (outDuration == 0)
        {
            outDuration = inDuration / 3 * 1;
            inDuration = outDuration * 2;
        }

        return (inDuration, outDuration);
    }
}