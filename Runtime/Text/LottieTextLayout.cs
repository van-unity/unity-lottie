using System;
using System.Collections.Generic;
using System.Globalization;

namespace BabyCheese.Lottie
{
    public readonly struct LottieShapedRun
    {
        private readonly LottieShapedGlyph[] glyphs;

        public int FontIndex { get; }
        public int TextOffset { get; }
        public int TextLength { get; }
        public LottieTextDirection Direction { get; }
        public uint Iso15924Tag { get; }
        public ReadOnlySpan<LottieShapedGlyph> Glyphs => glyphs ?? Array.Empty<LottieShapedGlyph>();

        internal LottieShapedRun(
            int fontIndex,
            int textOffset,
            int textLength,
            LottieTextDirection direction,
            uint iso15924Tag,
            LottieShapedGlyph[] shapedGlyphs)
        {
            FontIndex = fontIndex;
            TextOffset = textOffset;
            TextLength = textLength;
            Direction = direction;
            Iso15924Tag = iso15924Tag;
            glyphs = shapedGlyphs ?? Array.Empty<LottieShapedGlyph>();
        }
    }

    /// <summary>
    /// Resolves UAX #9 visual runs, UAX #24 script runs, and glyph-level font fallback before
    /// asking HarfBuzz to shape each resulting span.
    /// </summary>
    public static class LottieTextLayout
    {
        public static bool TryShapeWithFallback(
            string text,
            int pixelSize,
            LottieTextDirection baseDirection,
            string language,
            IReadOnlyList<LottieNativeFont> fallbackChain,
            out LottieShapedRun[] shapedRuns,
            out string diagnostic)
        {
            shapedRuns = Array.Empty<LottieShapedRun>();
            diagnostic = string.Empty;
            if (text == null)
            {
                diagnostic = "Text is null.";
                return false;
            }
            if (pixelSize <= 0 || pixelSize > 16384)
            {
                diagnostic = "Text pixel size must be in the range 1..16384.";
                return false;
            }
            if (fallbackChain == null || fallbackChain.Count == 0)
            {
                diagnostic = "The font fallback chain is empty.";
                return false;
            }
            for (var index = 0; index < fallbackChain.Count; index++)
            {
                if (fallbackChain[index] == null || !fallbackChain[index].IsCreated)
                {
                    diagnostic = $"Font fallback slot {index} is null or disposed.";
                    return false;
                }
            }
            if (!LottieTextUnicodeLayout.TryResolveBidi(
                    text,
                    baseDirection,
                    out LottieBidiRun[] bidiRuns,
                    out LottieBidiMirror[] mirrors,
                    out diagnostic) ||
                !LottieTextUnicodeLayout.TryResolveScripts(
                    text,
                    out LottieScriptRun[] scriptRuns,
                    out diagnostic))
            {
                return false;
            }
            if (!TryApplyMirrors(text, mirrors, out string shapingText, out diagnostic))
                return false;

            var output = new List<LottieShapedRun>();
            for (var bidiIndex = 0; bidiIndex < bidiRuns.Length; bidiIndex++)
            {
                LottieBidiRun bidi = bidiRuns[bidiIndex];
                LottieTextDirection direction = bidi.IsRightToLeft
                    ? LottieTextDirection.RightToLeft
                    : LottieTextDirection.LeftToRight;
                var intersections = IntersectScripts(bidi, scriptRuns);
                if (bidi.IsRightToLeft)
                    intersections.Reverse();
                for (var scriptIndex = 0; scriptIndex < intersections.Count; scriptIndex++)
                {
                    TextSpan scriptSpan = intersections[scriptIndex];
                    if (!TryResolveFontSpans(
                            shapingText,
                            scriptSpan.Offset,
                            scriptSpan.Length,
                            fallbackChain,
                            out List<FontSpan> fontSpans,
                            out diagnostic))
                    {
                        return false;
                    }
                    if (bidi.IsRightToLeft)
                        fontSpans.Reverse();
                    for (var fontIndex = 0; fontIndex < fontSpans.Count; fontIndex++)
                    {
                        FontSpan span = fontSpans[fontIndex];
                        if (!fallbackChain[span.FontIndex].TryShape(
                                shapingText,
                                span.Offset,
                                span.Length,
                                pixelSize,
                                direction,
                                scriptSpan.ScriptTag,
                                language,
                                out LottieShapedGlyph[] glyphs,
                                out diagnostic))
                        {
                            diagnostic =
                                $"Font fallback slot {span.FontIndex} could not shape UTF-16 range " +
                                $"[{span.Offset}, {span.Offset + span.Length}): {diagnostic}";
                            return false;
                        }
                        output.Add(new LottieShapedRun(
                            span.FontIndex,
                            span.Offset,
                            span.Length,
                            direction,
                            scriptSpan.ScriptTag,
                            glyphs));
                    }
                }
            }
            shapedRuns = output.ToArray();
            return true;
        }

        internal static bool TryValidateSyntheticSelectorSemantics(
            string text,
            LottieShapedRun[] shapedRuns,
            ReadOnlySpan<LottieTextAnimatorPlan> animators,
            out string diagnostic)
        {
            diagnostic = string.Empty;
            if (animators.Length == 0)
                return true;
            if (text == null || shapedRuns == null)
            {
                diagnostic = "Text and shaped runs are required for selector validation.";
                return false;
            }
            if (!LottieUnicode.TryValidate(text, out diagnostic))
                return false;
            if (!TryCollectSyntheticClusters(
                    text,
                    shapedRuns,
                    out List<int> syntheticClusters,
                    out int separatorCount,
                    out diagnostic))
            {
                return false;
            }

            for (var animatorIndex = 0; animatorIndex < animators.Length; animatorIndex++)
            {
                LottieTextAnimatorPlan animator = animators[animatorIndex];
                LottieTextSelectorPlan selector = animator?.Selector;
                if (selector == null || IsUniformFullRange(selector))
                    continue;

                string animatorName = string.IsNullOrEmpty(animator.Name)
                    ? animatorIndex.ToString(CultureInfo.InvariantCulture)
                    : animator.Name;
                int authoredUnitCount;
                switch (selector.BasedOn)
                {
                    case LottieTextSelectorBasedOn.Characters:
                        if (separatorCount != 0)
                        {
                            diagnostic =
                                $"Selective text animator '{animatorName}' is based on Characters, " +
                                "but ThorVG counts synthetic carriage-return tokens as characters " +
                                "while authored Lottie character selectors exclude line separators; " +
                                "the local-glyph rewrite was refused.";
                            return false;
                        }
                        if (!TryValidateCharacterClusters(
                                text,
                                syntheticClusters,
                                false,
                                out authoredUnitCount,
                                out string characterFailure))
                        {
                            diagnostic = BuildClusterDiagnostic(
                                animatorName,
                                "Characters",
                                characterFailure);
                            return false;
                        }
                        break;
                    case LottieTextSelectorBasedOn.CharactersExcludingSpaces:
                        if (separatorCount != 0)
                        {
                            diagnostic =
                                $"Selective text animator '{animatorName}' is based on Characters " +
                                "Excluding Spaces, but ThorVG excludes literal spaces and still " +
                                "counts synthetic carriage-return tokens; the local-glyph rewrite " +
                                "cannot preserve authored indices across lines and was refused.";
                            return false;
                        }
                        if (!TryValidateCharacterClusters(
                                text,
                                syntheticClusters,
                                true,
                                out authoredUnitCount,
                                out string nonSpaceFailure))
                        {
                            diagnostic = BuildClusterDiagnostic(
                                animatorName,
                                "Characters Excluding Spaces",
                                nonSpaceFailure);
                            return false;
                        }
                        break;
                    case LottieTextSelectorBasedOn.Words:
                        if (!TryValidateGroupedClusters(
                                text,
                                syntheticClusters,
                                true,
                                out authoredUnitCount,
                                out string wordFailure))
                        {
                            diagnostic = BuildClusterDiagnostic(
                                animatorName,
                                "Words",
                                wordFailure);
                            return false;
                        }
                        break;
                    case LottieTextSelectorBasedOn.Lines:
                        if (!TryValidateGroupedClusters(
                                text,
                                syntheticClusters,
                                false,
                                out authoredUnitCount,
                                out string lineFailure))
                        {
                            diagnostic = BuildClusterDiagnostic(
                                animatorName,
                                "Lines",
                                lineFailure);
                            return false;
                        }
                        break;
                    default:
                        diagnostic =
                            $"Selective text animator '{animatorName}' has unsupported Based On " +
                            $"value {(int)selector.BasedOn}; the local-glyph rewrite was refused.";
                        return false;
                }

                if (selector.Units == LottieTextSelectorUnits.Percentage &&
                    selector.BasedOn != LottieTextSelectorBasedOn.Characters &&
                    authoredUnitCount != syntheticClusters.Count)
                {
                    diagnostic =
                        $"Selective text animator '{animatorName}' is based on " +
                        $"{SelectorName(selector.BasedOn)} with Percentage units. ThorVG 1.0.7 " +
                        $"normalizes that range by {syntheticClusters.Count} synthetic text " +
                        $"characters instead of the {authoredUnitCount} authored selector units; " +
                        "the local-glyph rewrite was refused rather than changing its range.";
                    return false;
                }
            }
            return true;
        }

        private static bool IsUniformFullRange(LottieTextSelectorPlan selector)
        {
            return selector.Units == LottieTextSelectorUnits.Percentage &&
                   selector.Shape == LottieTextSelectorShape.Square &&
                   !selector.RandomizeOrder &&
                   TrackIsConstant(selector.Start, 0f, 0f) &&
                   TrackIsConstant(selector.End, 100f, 100f) &&
                   TrackIsConstant(selector.Offset, 0f, 0f);
        }

        private static bool TrackIsConstant(
            LottieTextTrack track,
            float expected,
            float nullValue)
        {
            if (track == null)
                return Math.Abs(expected - nullValue) <= 0.0001f;
            ReadOnlySpan<LottieTextTrackKeyframe> keyframes = track.Keyframes;
            if (keyframes.Length == 0)
                return Math.Abs(expected) <= 0.0001f;
            for (var index = 0; index < keyframes.Length; index++)
            {
                if (Math.Abs(keyframes[index].Value.x - expected) > 0.0001f)
                    return false;
            }
            return true;
        }

        private static bool TryCollectSyntheticClusters(
            string text,
            LottieShapedRun[] shapedRuns,
            out List<int> clusters,
            out int separatorCount,
            out string diagnostic)
        {
            clusters = new List<int>();
            separatorCount = 0;
            diagnostic = string.Empty;
            var paragraphStart = 0;
            for (var index = 0; index <= text.Length; index++)
            {
                bool atEnd = index == text.Length;
                char value = atEnd ? '\0' : text[index];
                if (!atEnd && value != '\r' && value != '\n' && value != '\u0003')
                    continue;

                int contentEnd = index;
                int separatorEnd = index;
                if (!atEnd)
                {
                    separatorEnd++;
                    if (value == '\r' && separatorEnd < text.Length &&
                        text[separatorEnd] == '\n')
                    {
                        separatorEnd++;
                    }
                }
                for (var runIndex = 0; runIndex < shapedRuns.Length; runIndex++)
                {
                    LottieShapedRun run = shapedRuns[runIndex];
                    int runEnd;
                    try
                    {
                        runEnd = checked(run.TextOffset + run.TextLength);
                    }
                    catch (OverflowException)
                    {
                        diagnostic = "A shaped text run has an overflowing UTF-16 range.";
                        return false;
                    }
                    if (runEnd <= paragraphStart || run.TextOffset >= separatorEnd)
                        continue;
                    ReadOnlySpan<LottieShapedGlyph> glyphs = run.Glyphs;
                    for (var glyphIndex = 0; glyphIndex < glyphs.Length; glyphIndex++)
                    {
                        int cluster = glyphs[glyphIndex].Cluster;
                        if (cluster < paragraphStart || cluster >= contentEnd)
                            continue;
                        if (!IsScalarStart(text, cluster))
                        {
                            diagnostic =
                                $"HarfBuzz returned invalid UTF-16 cluster {cluster}.";
                            return false;
                        }
                        clusters.Add(cluster);
                    }
                }
                if (!atEnd)
                {
                    clusters.Add(-1);
                    separatorCount++;
                    paragraphStart = separatorEnd;
                    index = separatorEnd - 1;
                }
            }
            return true;
        }

        private static bool TryValidateCharacterClusters(
            string text,
            List<int> syntheticClusters,
            bool excludeSpaces,
            out int authoredUnitCount,
            out string failure)
        {
            var expected = new List<int>();
            for (var index = 0; index < text.Length;)
            {
                char value = text[index];
                if (value == '\r' || value == '\n' || value == '\u0003')
                {
                    if (value == '\r' && index + 1 < text.Length && text[index + 1] == '\n')
                        index++;
                    index++;
                    continue;
                }
                LottieUnicode.ReadScalar(text, index, out uint codepoint, out int width);
                if (!excludeSpaces || codepoint != 0x20u)
                    expected.Add(index);
                index += width;
            }
            authoredUnitCount = expected.Count;

            var actual = new List<int>(syntheticClusters.Count);
            for (var index = 0; index < syntheticClusters.Count; index++)
            {
                int cluster = syntheticClusters[index];
                if (cluster < 0)
                    continue;
                LottieUnicode.ReadScalar(text, cluster, out uint codepoint, out _);
                if (!excludeSpaces || codepoint != 0x20u)
                    actual.Add(cluster);
            }
            return TryCompareUnitSequence(expected, actual, out failure);
        }

        private static bool TryValidateGroupedClusters(
            string text,
            List<int> syntheticClusters,
            bool words,
            out int authoredUnitCount,
            out string failure)
        {
            var unitByCluster = new int[text.Length];
            Array.Fill(unitByCluster, -1);
            var expected = new List<int>();
            var ordinal = 0;
            var sawToken = false;
            var lastWasBoundary = false;
            for (var index = 0; index < text.Length;)
            {
                char value = text[index];
                if (value == '\r' || value == '\n' || value == '\u0003')
                {
                    if (value == '\r' && index + 1 < text.Length && text[index + 1] == '\n')
                        index++;
                    ordinal++;
                    sawToken = true;
                    lastWasBoundary = true;
                    index++;
                    continue;
                }

                LottieUnicode.ReadScalar(text, index, out uint codepoint, out int width);
                bool boundary = words && codepoint == 0x20u;
                if (boundary)
                {
                    ordinal++;
                    lastWasBoundary = true;
                }
                else
                {
                    unitByCluster[index] = ordinal;
                    if (expected.Count == 0 || expected[expected.Count - 1] != ordinal)
                        expected.Add(ordinal);
                    lastWasBoundary = false;
                }
                sawToken = true;
                index += width;
            }
            authoredUnitCount = sawToken ? ordinal + (lastWasBoundary ? 0 : 1) : 0;

            var actual = new List<int>();
            for (var index = 0; index < syntheticClusters.Count; index++)
            {
                int cluster = syntheticClusters[index];
                if (cluster < 0)
                    continue;
                LottieUnicode.ReadScalar(text, cluster, out uint codepoint, out _);
                if (words && codepoint == 0x20u)
                    continue;
                int unit = unitByCluster[cluster];
                if (unit < 0)
                {
                    failure =
                        $"synthetic glyph cluster {cluster} has no authored " +
                        $"{(words ? "word" : "line")} selector unit";
                    return false;
                }
                if (actual.Count == 0 || actual[actual.Count - 1] != unit)
                    actual.Add(unit);
            }
            return TryCompareUnitSequence(expected, actual, out failure);
        }

        private static bool TryCompareUnitSequence(
            List<int> expected,
            List<int> actual,
            out string failure)
        {
            int count = Math.Min(expected.Count, actual.Count);
            for (var index = 0; index < count; index++)
            {
                if (expected[index] == actual[index])
                    continue;
                failure =
                    $"authored unit {expected[index]} maps to synthetic unit " +
                    $"{actual[index]} at selector position {index}";
                return false;
            }
            if (expected.Count != actual.Count)
            {
                failure =
                    $"the authored selector stream has {expected.Count} units but the " +
                    $"synthetic glyph stream has {actual.Count}";
                return false;
            }
            failure = string.Empty;
            return true;
        }

        private static string BuildClusterDiagnostic(
            string animatorName,
            string basedOn,
            string failure)
        {
            return
                $"Selective text animator '{animatorName}' is based on {basedOn}, but {failure}. " +
                "HarfBuzz ligatures, multi-glyph Arabic/Indic clusters, or bidi visual " +
                "reordering would change the authored selector semantics in ThorVG's " +
                "one-token-per-glyph stream; the local-glyph rewrite was refused.";
        }

        private static string SelectorName(LottieTextSelectorBasedOn basedOn)
        {
            return basedOn switch
            {
                LottieTextSelectorBasedOn.CharactersExcludingSpaces =>
                    "Characters Excluding Spaces",
                LottieTextSelectorBasedOn.Words => "Words",
                LottieTextSelectorBasedOn.Lines => "Lines",
                _ => "Characters"
            };
        }

        private static bool IsScalarStart(string text, int index)
        {
            return index >= 0 && index < text.Length &&
                   !(index > 0 && char.IsLowSurrogate(text[index]));
        }

        private static List<TextSpan> IntersectScripts(
            LottieBidiRun bidi,
            LottieScriptRun[] scripts)
        {
            var result = new List<TextSpan>();
            int start = bidi.Offset;
            int end = checked(bidi.Offset + bidi.Length);
            for (var index = 0; index < scripts.Length; index++)
            {
                int overlapStart = Math.Max(start, scripts[index].Offset);
                int overlapEnd = Math.Min(end, checked(scripts[index].Offset + scripts[index].Length));
                if (overlapStart < overlapEnd)
                {
                    result.Add(new TextSpan(
                        overlapStart,
                        overlapEnd - overlapStart,
                        scripts[index].Iso15924Tag));
                }
            }
            if (result.Count == 0 && bidi.Length != 0)
                result.Add(new TextSpan(bidi.Offset, bidi.Length, 0u));
            result.Sort((left, right) => left.Offset.CompareTo(right.Offset));
            return result;
        }

        private static bool TryResolveFontSpans(
            string text,
            int offset,
            int length,
            IReadOnlyList<LottieNativeFont> fonts,
            out List<FontSpan> spans,
            out string diagnostic)
        {
            spans = new List<FontSpan>();
            diagnostic = string.Empty;
            if (length == 0)
                return true;
            if (TryFindCoveringFont(text, offset, length, fonts, out int completeFont, out diagnostic))
            {
                spans.Add(new FontSpan(offset, length, completeFont));
                return true;
            }
            if (!string.IsNullOrEmpty(diagnostic))
                return false;

            int end = checked(offset + length);
            int clusterStart = offset;
            while (clusterStart < end)
            {
                int clusterEnd = NextClusterBoundary(text, clusterStart, end);
                if (!TryFindCoveringFont(
                        text,
                        clusterStart,
                        clusterEnd - clusterStart,
                        fonts,
                        out int selectedFont,
                        out diagnostic))
                {
                    if (!string.IsNullOrEmpty(diagnostic))
                        return false;
                    uint missing = FirstMissingCodepoint(text, clusterStart, clusterEnd, fonts);
                    diagnostic =
                        $"No embedded, developer-mapped, or bundled fallback font contains U+{missing:X} " +
                        $"at UTF-16 index {clusterStart}; refusing to emit tofu.";
                    return false;
                }
                if (spans.Count != 0 && spans[spans.Count - 1].FontIndex == selectedFont &&
                    spans[spans.Count - 1].Offset + spans[spans.Count - 1].Length == clusterStart)
                {
                    FontSpan previous = spans[spans.Count - 1];
                    spans[spans.Count - 1] = new FontSpan(
                        previous.Offset,
                        previous.Length + clusterEnd - clusterStart,
                        previous.FontIndex);
                }
                else
                {
                    spans.Add(new FontSpan(
                        clusterStart,
                        clusterEnd - clusterStart,
                        selectedFont));
                }
                clusterStart = clusterEnd;
            }
            return true;
        }

        private static bool TryFindCoveringFont(
            string text,
            int offset,
            int length,
            IReadOnlyList<LottieNativeFont> fonts,
            out int fontIndex,
            out string diagnostic)
        {
            diagnostic = string.Empty;
            for (var candidate = 0; candidate < fonts.Count; candidate++)
            {
                bool covers = true;
                int end = checked(offset + length);
                for (int index = offset; index < end;)
                {
                    LottieUnicode.ReadScalar(text, index, out uint codepoint, out int width);
                    if (RequiresGlyph(codepoint))
                    {
                        if (!fonts[candidate].TryHasGlyph(
                                codepoint,
                                out bool hasGlyph,
                                out diagnostic))
                        {
                            fontIndex = -1;
                            return false;
                        }
                        if (!hasGlyph)
                        {
                            covers = false;
                            break;
                        }
                    }
                    index += width;
                }
                if (covers)
                {
                    fontIndex = candidate;
                    return true;
                }
            }
            fontIndex = -1;
            return false;
        }

        private static uint FirstMissingCodepoint(
            string text,
            int start,
            int end,
            IReadOnlyList<LottieNativeFont> fonts)
        {
            for (int index = start; index < end;)
            {
                LottieUnicode.ReadScalar(text, index, out uint codepoint, out int width);
                if (RequiresGlyph(codepoint))
                {
                    var found = false;
                    for (var fontIndex = 0; fontIndex < fonts.Count; fontIndex++)
                    {
                        if (fonts[fontIndex].TryHasGlyph(codepoint, out bool hasGlyph, out _) && hasGlyph)
                        {
                            found = true;
                            break;
                        }
                    }
                    if (!found)
                        return codepoint;
                }
                index += width;
            }
            return 0xFFFDu;
        }

        private static int NextClusterBoundary(string text, int start, int end)
        {
            int index = start;
            LottieUnicode.ReadScalar(text, index, out _, out int width);
            index += width;
            var consumeNextBase = false;
            while (index < end)
            {
                LottieUnicode.ReadScalar(text, index, out uint codepoint, out width);
                UnicodeCategory category = CharUnicodeInfo.GetUnicodeCategory(text, index);
                bool extender = category == UnicodeCategory.NonSpacingMark ||
                                category == UnicodeCategory.SpacingCombiningMark ||
                                category == UnicodeCategory.EnclosingMark ||
                                codepoint == 0xFE0Eu || codepoint == 0xFE0Fu ||
                                codepoint >= 0x1F3FBu && codepoint <= 0x1F3FFu;
                if (consumeNextBase || extender || codepoint == 0x200Du)
                {
                    index += width;
                    consumeNextBase = codepoint == 0x200Du;
                    continue;
                }
                break;
            }
            return index;
        }

        private static bool RequiresGlyph(uint codepoint)
        {
            if (codepoint == 0x200Cu || codepoint == 0x200Du ||
                codepoint == 0xFE0Eu || codepoint == 0xFE0Fu ||
                codepoint == 0x061Cu || codepoint == 0x200Eu || codepoint == 0x200Fu ||
                codepoint >= 0x202Au && codepoint <= 0x202Eu ||
                codepoint >= 0x2066u && codepoint <= 0x2069u ||
                codepoint == 0x2060u || codepoint == 0xFEFFu ||
                codepoint == '\r' || codepoint == '\n' || codepoint == '\t' ||
                codepoint == 0x0003u)
            {
                return false;
            }
            return true;
        }

        private static bool TryApplyMirrors(
            string source,
            LottieBidiMirror[] mirrors,
            out string mirrored,
            out string diagnostic)
        {
            diagnostic = string.Empty;
            if (mirrors.Length == 0)
            {
                mirrored = source;
                return true;
            }
            char[] characters = source.ToCharArray();
            for (var index = 0; index < mirrors.Length; index++)
            {
                LottieBidiMirror replacement = mirrors[index];
                if (replacement.Utf16Index < 0 || replacement.Utf16Index >= characters.Length ||
                    !LottieUnicode.IsScalar(replacement.Mirror))
                {
                    mirrored = source;
                    diagnostic = "SheenBidi returned an invalid mirroring record.";
                    return false;
                }
                LottieUnicode.ReadScalar(source, replacement.Utf16Index, out _, out int oldWidth);
                int newWidth = replacement.Mirror > 0xFFFFu ? 2 : 1;
                if (oldWidth != newWidth)
                {
                    mirrored = source;
                    diagnostic =
                        $"Bidi mirror U+{replacement.Mirror:X} changes UTF-16 width at index " +
                        $"{replacement.Utf16Index}; this font layout cannot preserve source clusters.";
                    return false;
                }
                if (newWidth == 1)
                {
                    characters[replacement.Utf16Index] = (char)replacement.Mirror;
                }
                else
                {
                    uint scalar = replacement.Mirror - 0x10000u;
                    characters[replacement.Utf16Index] = (char)(0xD800u + (scalar >> 10));
                    characters[replacement.Utf16Index + 1] = (char)(0xDC00u + (scalar & 0x3FFu));
                }
            }
            mirrored = new string(characters);
            return true;
        }

        private readonly struct TextSpan
        {
            internal int Offset { get; }
            internal int Length { get; }
            internal uint ScriptTag { get; }

            internal TextSpan(int offset, int length, uint scriptTag)
            {
                Offset = offset;
                Length = length;
                ScriptTag = scriptTag;
            }
        }

        private readonly struct FontSpan
        {
            internal int Offset { get; }
            internal int Length { get; }
            internal int FontIndex { get; }

            internal FontSpan(int offset, int length, int fontIndex)
            {
                Offset = offset;
                Length = length;
                FontIndex = fontIndex;
            }
        }
    }
}
