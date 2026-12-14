using System;
using UnityEngine;

namespace BabyCheese.Lottie
{
    public enum LottieFontSource
    {
        Embedded = 0,
        DeveloperMapped = 1,
        BundledNoto = 2,
        SystemOptIn = 3,
        Unresolved = 4
    }

    public enum LottieTextJustification
    {
        Left = 0,
        Right = 1,
        Center = 2,
        FullLastLeft = 3,
        FullLastRight = 4,
        FullLastCenter = 5,
        FullLastFull = 6
    }

    public enum LottieTextSelectorUnits
    {
        Percentage = 1,
        Index = 2
    }

    public enum LottieTextSelectorBasedOn
    {
        Characters = 1,
        CharactersExcludingSpaces = 2,
        Words = 3,
        Lines = 4
    }

    public enum LottieTextSelectorShape
    {
        Square = 1,
        RampUp = 2,
        RampDown = 3,
        Triangle = 4,
        Round = 5,
        Smooth = 6
    }

    [Serializable]
    public sealed class LottieTextPlan
    {
        [SerializeField] private LottieTextFontPlan[] fonts = Array.Empty<LottieTextFontPlan>();
        [SerializeField] private LottieTextLayerPlan[] layers = Array.Empty<LottieTextLayerPlan>();
        [SerializeField] private string[] diagnostics = Array.Empty<string>();
        [SerializeField] private bool isComplete;
        [SerializeField] private string runtimeFontMarker;
        [SerializeField] private string runtimeGlyphMarker;
        [SerializeField] private bool nativePreparationUnavailable;

        public ReadOnlySpan<LottieTextFontPlan> Fonts => fonts;
        public ReadOnlySpan<LottieTextLayerPlan> Layers => layers;
        public ReadOnlySpan<string> Diagnostics => diagnostics;
        public bool IsComplete => isComplete;
        public bool HasText => layers != null && layers.Length != 0;
        public bool HasDynamicText
        {
            get
            {
                LottieTextLayerPlan[] available = layers ?? Array.Empty<LottieTextLayerPlan>();
                for (var index = 0; index < available.Length; index++)
                {
                    if (available[index] != null && available[index].SupportsDynamicText)
                        return true;
                }
                return false;
            }
        }

        internal string RuntimeFontMarker => runtimeFontMarker ?? string.Empty;
        internal string RuntimeGlyphMarker => runtimeGlyphMarker ?? string.Empty;
        internal bool HasRuntimeTemplate =>
            !string.IsNullOrEmpty(RuntimeFontMarker) && !string.IsNullOrEmpty(RuntimeGlyphMarker);
        internal bool NativePreparationUnavailable => nativePreparationUnavailable;

        internal LottieTextPlan(
            LottieTextFontPlan[] bakedFonts,
            LottieTextLayerPlan[] bakedLayers,
            string[] bakeDiagnostics,
            bool complete,
            string importedRuntimeFontMarker = null,
            string importedRuntimeGlyphMarker = null,
            bool importedNativePreparationUnavailable = false)
        {
            fonts = bakedFonts ?? Array.Empty<LottieTextFontPlan>();
            layers = bakedLayers ?? Array.Empty<LottieTextLayerPlan>();
            diagnostics = bakeDiagnostics ?? Array.Empty<string>();
            isComplete = complete;
            runtimeFontMarker = importedRuntimeFontMarker ?? string.Empty;
            runtimeGlyphMarker = importedRuntimeGlyphMarker ?? string.Empty;
            nativePreparationUnavailable = importedNativePreparationUnavailable;
        }

        internal static LottieTextPlan Empty()
        {
            return new LottieTextPlan(
                Array.Empty<LottieTextFontPlan>(),
                Array.Empty<LottieTextLayerPlan>(),
                Array.Empty<string>(),
                true);
        }
    }

    [Serializable]
    public sealed class LottieTextFontPlan
    {
        [SerializeField] private string id;
        [SerializeField] private string family;
        [SerializeField] private string style;
        [SerializeField] private string sourceReference;
        [SerializeField] private LottieFontSource source;
        [SerializeField] private bool subsetted;
        [SerializeField] private bool supportsDynamicText;
        [SerializeField] private byte[] bytes = Array.Empty<byte>();
        [SerializeField] private int faceIndex;

        public string Id => id ?? string.Empty;
        public string Family => family ?? string.Empty;
        public string Style => style ?? string.Empty;
        public string SourceReference => sourceReference ?? string.Empty;
        public LottieFontSource Source => source;
        public bool IsSubsetted => subsetted;
        public bool SupportsDynamicText => supportsDynamicText;
        public ReadOnlySpan<byte> Bytes => bytes;
        public int FaceIndex => faceIndex;
        internal byte[] BytesArray => bytes ?? Array.Empty<byte>();

        internal LottieTextFontPlan(
            string importedId,
            string importedFamily,
            string importedStyle,
            string importedSourceReference,
            LottieFontSource importedSource,
            bool importedSubsetted,
            bool importedSupportsDynamicText,
            byte[] importedBytes,
            int importedFaceIndex = 0)
        {
            id = importedId ?? string.Empty;
            family = importedFamily ?? string.Empty;
            style = importedStyle ?? string.Empty;
            sourceReference = importedSourceReference ?? string.Empty;
            source = importedSource;
            subsetted = importedSubsetted;
            supportsDynamicText = importedSupportsDynamicText;
            bytes = importedBytes ?? Array.Empty<byte>();
            faceIndex = importedFaceIndex;
        }
    }

    [Serializable]
    public sealed class LottieTextLayerPlan
    {
        [SerializeField] private int compositionSlot;
        [SerializeField] private int sourceArraySlot;
        [SerializeField] private int layerIndex;
        [SerializeField] private string layerName;
        [SerializeField] private string dynamicTextKey;
        [SerializeField] private bool dynamicText;
        [SerializeField] private string syntheticFontId;
        [SerializeField] private bool runtimeGenerated;
        [SerializeField] private LottieTextDocumentKeyframe[] documents =
            Array.Empty<LottieTextDocumentKeyframe>();
        [SerializeField] private LottieTextAnimatorPlan[] animators =
            Array.Empty<LottieTextAnimatorPlan>();

        public int CompositionSlot => compositionSlot;
        public int SourceArraySlot => sourceArraySlot;
        public int LayerIndex => layerIndex;
        public string LayerName => layerName ?? string.Empty;
        /// <summary>Shared keys intentionally update every dynamic layer mapped to that key.</summary>
        public string DynamicTextKey => dynamicTextKey ?? string.Empty;
        public bool SupportsDynamicText => dynamicText;
        public ReadOnlySpan<LottieTextDocumentKeyframe> Documents => documents;
        public ReadOnlySpan<LottieTextAnimatorPlan> Animators => animators;
        internal string SyntheticFontId => syntheticFontId ?? string.Empty;
        internal bool RequiresRuntimeGeneration => runtimeGenerated;

        internal LottieTextLayerPlan(
            int importedCompositionSlot,
            int importedSourceArraySlot,
            int importedLayerIndex,
            string importedLayerName,
            string importedDynamicTextKey,
            bool importedDynamicText,
            LottieTextDocumentKeyframe[] importedDocuments,
            LottieTextAnimatorPlan[] importedAnimators,
            string importedSyntheticFontId = null,
            bool importedRuntimeGenerated = false)
        {
            compositionSlot = importedCompositionSlot;
            sourceArraySlot = importedSourceArraySlot;
            layerIndex = importedLayerIndex;
            layerName = importedLayerName ?? string.Empty;
            dynamicTextKey = importedDynamicTextKey ?? string.Empty;
            dynamicText = importedDynamicText;
            documents = importedDocuments ?? Array.Empty<LottieTextDocumentKeyframe>();
            animators = importedAnimators ?? Array.Empty<LottieTextAnimatorPlan>();
            syntheticFontId = importedSyntheticFontId ?? string.Empty;
            runtimeGenerated = importedRuntimeGenerated;
        }

        public LottieTextDocumentKeyframe DocumentAt(float frame)
        {
            if (documents == null || documents.Length == 0)
                return default;
            var selected = 0;
            for (var index = 1; index < documents.Length && documents[index].Frame <= frame; index++)
                selected = index;
            return documents[selected];
        }
    }

    [Serializable]
    public struct LottieTextDocumentKeyframe
    {
        [SerializeField] private float frame;
        [SerializeField] private string text;
        [SerializeField] private string fontId;
        [SerializeField] private float fontSize;
        [SerializeField] private float lineHeight;
        [SerializeField] private float tracking;
        [SerializeField] private float baselineShift;
        [SerializeField] private LottieTextJustification justification;
        [SerializeField] private Color fillColor;
        [SerializeField] private Color strokeColor;
        [SerializeField] private float strokeWidth;
        [SerializeField] private bool strokeOverFill;
        [SerializeField] private Vector2 boxPosition;
        [SerializeField] private Vector2 boxSize;
        [SerializeField] private LottieTextBakedRun[] shapedRuns;
        [SerializeField] private string resolvedFontId;
        [SerializeField] private string language;
        [SerializeField] private string runtimeTextMarker;

        public readonly float Frame => frame;
        public readonly string Text => text ?? string.Empty;
        public readonly string FontId => fontId ?? string.Empty;
        public readonly float FontSize => fontSize;
        public readonly float LineHeight => lineHeight;
        public readonly float Tracking => tracking;
        public readonly float BaselineShift => baselineShift;
        public readonly LottieTextJustification Justification => justification;
        public readonly Color FillColor => fillColor;
        public readonly Color StrokeColor => strokeColor;
        public readonly float StrokeWidth => strokeWidth;
        public readonly bool StrokeOverFill => strokeOverFill;
        public readonly Vector2 BoxPosition => boxPosition;
        public readonly Vector2 BoxSize => boxSize;
        public readonly ReadOnlySpan<LottieTextBakedRun> ShapedRuns =>
            shapedRuns ?? Array.Empty<LottieTextBakedRun>();
        public readonly string ResolvedFontId => resolvedFontId ?? string.Empty;
        public readonly string Language => language ?? string.Empty;
        internal readonly string RuntimeTextMarker => runtimeTextMarker ?? string.Empty;

        internal LottieTextDocumentKeyframe(
            float importedFrame,
            string importedText,
            string importedFontId,
            float importedFontSize,
            float importedLineHeight,
            float importedTracking,
            float importedBaselineShift,
            LottieTextJustification importedJustification,
            Color importedFillColor,
            Color importedStrokeColor,
            float importedStrokeWidth,
            bool importedStrokeOverFill,
            Vector2 importedBoxPosition,
            Vector2 importedBoxSize,
            LottieTextBakedRun[] importedShapedRuns = null,
            string importedResolvedFontId = null,
            string importedLanguage = null,
            string importedRuntimeTextMarker = null)
        {
            frame = importedFrame;
            text = importedText ?? string.Empty;
            fontId = importedFontId ?? string.Empty;
            fontSize = importedFontSize;
            lineHeight = importedLineHeight;
            tracking = importedTracking;
            baselineShift = importedBaselineShift;
            justification = importedJustification;
            fillColor = importedFillColor;
            strokeColor = importedStrokeColor;
            strokeWidth = importedStrokeWidth;
            strokeOverFill = importedStrokeOverFill;
            boxPosition = importedBoxPosition;
            boxSize = importedBoxSize;
            shapedRuns = importedShapedRuns ?? Array.Empty<LottieTextBakedRun>();
            resolvedFontId = importedResolvedFontId ?? importedFontId ?? string.Empty;
            language = importedLanguage ?? string.Empty;
            runtimeTextMarker = importedRuntimeTextMarker ?? string.Empty;
        }
    }

    [Serializable]
    public struct LottieTextBakedGlyph
    {
        [SerializeField] private uint glyphId;
        [SerializeField] private int cluster;
        [SerializeField] private Vector2 advance;
        [SerializeField] private Vector2 offset;
        [SerializeField] private uint flags;

        public readonly uint GlyphId => glyphId;
        public readonly int Cluster => cluster;
        public readonly Vector2 Advance => advance;
        public readonly Vector2 Offset => offset;
        public readonly uint Flags => flags;

        internal LottieTextBakedGlyph(in LottieShapedGlyph glyph)
        {
            glyphId = glyph.GlyphId;
            cluster = glyph.Cluster;
            advance = new Vector2(glyph.XAdvance, glyph.YAdvance);
            offset = new Vector2(glyph.XOffset, glyph.YOffset);
            flags = glyph.Flags;
        }
    }

    [Serializable]
    public struct LottieTextBakedRun
    {
        [SerializeField] private string fontId;
        [SerializeField] private int textOffset;
        [SerializeField] private int textLength;
        [SerializeField] private LottieTextDirection direction;
        [SerializeField] private uint iso15924Tag;
        [SerializeField] private LottieTextBakedGlyph[] glyphs;

        public readonly string FontId => fontId ?? string.Empty;
        public readonly int TextOffset => textOffset;
        public readonly int TextLength => textLength;
        public readonly LottieTextDirection Direction => direction;
        public readonly uint Iso15924Tag => iso15924Tag;
        public readonly ReadOnlySpan<LottieTextBakedGlyph> Glyphs =>
            glyphs ?? Array.Empty<LottieTextBakedGlyph>();

        internal LottieTextBakedRun(string importedFontId, in LottieShapedRun run)
        {
            fontId = importedFontId ?? string.Empty;
            textOffset = run.TextOffset;
            textLength = run.TextLength;
            direction = run.Direction;
            iso15924Tag = run.Iso15924Tag;
            ReadOnlySpan<LottieShapedGlyph> shaped = run.Glyphs;
            glyphs = new LottieTextBakedGlyph[shaped.Length];
            for (var index = 0; index < shaped.Length; index++)
                glyphs[index] = new LottieTextBakedGlyph(shaped[index]);
        }
    }

    [Serializable]
    public struct LottieTextTrackKeyframe
    {
        [SerializeField] private float frame;
        [SerializeField] private Vector4 value;
        [SerializeField] private bool hold;
        [SerializeField] private Vector2 outgoingEase;
        [SerializeField] private Vector2 incomingEase;

        public readonly float Frame => frame;
        public readonly Vector4 Value => value;
        public readonly bool Hold => hold;
        public readonly Vector2 OutgoingEase => outgoingEase;
        public readonly Vector2 IncomingEase => incomingEase;

        internal LottieTextTrackKeyframe(
            float importedFrame,
            Vector4 importedValue,
            bool importedHold,
            Vector2 importedOutgoingEase,
            Vector2 importedIncomingEase)
        {
            frame = importedFrame;
            value = importedValue;
            hold = importedHold;
            outgoingEase = importedOutgoingEase;
            incomingEase = importedIncomingEase;
        }
    }

    [Serializable]
    public sealed class LottieTextTrack
    {
        [SerializeField, Range(1, 4)] private int dimensions = 1;
        [SerializeField] private LottieTextTrackKeyframe[] keyframes =
            Array.Empty<LottieTextTrackKeyframe>();

        public int Dimensions => dimensions;
        public ReadOnlySpan<LottieTextTrackKeyframe> Keyframes => keyframes;

        internal LottieTextTrack(int importedDimensions, LottieTextTrackKeyframe[] importedKeyframes)
        {
            if (importedDimensions < 1 || importedDimensions > 4)
                throw new ArgumentOutOfRangeException(nameof(importedDimensions));
            dimensions = importedDimensions;
            keyframes = importedKeyframes ?? Array.Empty<LottieTextTrackKeyframe>();
        }

        public Vector4 Evaluate(float frame)
        {
            if (keyframes == null || keyframes.Length == 0)
                return Vector4.zero;
            if (keyframes.Length == 1 || frame <= keyframes[0].Frame)
                return keyframes[0].Value;
            for (var index = 0; index < keyframes.Length - 1; index++)
            {
                LottieTextTrackKeyframe current = keyframes[index];
                LottieTextTrackKeyframe next = keyframes[index + 1];
                if (frame >= next.Frame)
                    continue;
                if (current.Hold || next.Frame <= current.Frame)
                    return current.Value;
                float progress = Mathf.Clamp01((frame - current.Frame) / (next.Frame - current.Frame));
                progress = CubicBezierProgress(
                    progress,
                    current.OutgoingEase,
                    next.IncomingEase);
                return Vector4.LerpUnclamped(current.Value, next.Value, progress);
            }
            return keyframes[keyframes.Length - 1].Value;
        }

        private static float CubicBezierProgress(
            float targetX,
            Vector2 outgoing,
            Vector2 incoming)
        {
            float x1 = Mathf.Clamp01(outgoing.x);
            float y1 = outgoing.y;
            float x2 = Mathf.Clamp01(incoming.x);
            float y2 = incoming.y;
            float lower = 0f;
            float upper = 1f;
            float parameter = targetX;
            for (var iteration = 0; iteration < 12; iteration++)
            {
                float x = Cubic(parameter, x1, x2);
                if (x < targetX)
                    lower = parameter;
                else
                    upper = parameter;
                parameter = (lower + upper) * 0.5f;
            }
            return Cubic(parameter, y1, y2);
        }

        private static float Cubic(float t, float first, float second)
        {
            float inverse = 1f - t;
            return 3f * inverse * inverse * t * first +
                   3f * inverse * t * t * second + t * t * t;
        }
    }

    [Serializable]
    public sealed class LottieTextSelectorPlan
    {
        [SerializeField] private LottieTextSelectorUnits units;
        [SerializeField] private LottieTextSelectorBasedOn basedOn;
        [SerializeField] private LottieTextSelectorShape shape;
        [SerializeField] private bool randomizeOrder;
        [SerializeField] private int randomSeed;
        [SerializeField] private LottieTextTrack start;
        [SerializeField] private LottieTextTrack end;
        [SerializeField] private LottieTextTrack offset;
        [SerializeField] private LottieTextTrack amount;
        [SerializeField] private LottieTextTrack smoothness;
        [SerializeField] private LottieTextTrack easeHigh;
        [SerializeField] private LottieTextTrack easeLow;

        public LottieTextSelectorUnits Units => units;
        public LottieTextSelectorBasedOn BasedOn => basedOn;
        public LottieTextSelectorShape Shape => shape;
        public bool RandomizeOrder => randomizeOrder;
        public int RandomSeed => randomSeed;
        public LottieTextTrack Start => start;
        public LottieTextTrack End => end;
        public LottieTextTrack Offset => offset;
        public LottieTextTrack Amount => amount;
        public LottieTextTrack Smoothness => smoothness;
        public LottieTextTrack EaseHigh => easeHigh;
        public LottieTextTrack EaseLow => easeLow;

        internal LottieTextSelectorPlan(
            LottieTextSelectorUnits importedUnits,
            LottieTextSelectorBasedOn importedBasedOn,
            LottieTextSelectorShape importedShape,
            bool importedRandomizeOrder,
            int importedRandomSeed,
            LottieTextTrack importedStart,
            LottieTextTrack importedEnd,
            LottieTextTrack importedOffset,
            LottieTextTrack importedAmount,
            LottieTextTrack importedSmoothness,
            LottieTextTrack importedEaseHigh,
            LottieTextTrack importedEaseLow)
        {
            units = importedUnits;
            basedOn = importedBasedOn;
            shape = importedShape;
            randomizeOrder = importedRandomizeOrder;
            randomSeed = importedRandomSeed;
            start = importedStart;
            end = importedEnd;
            offset = importedOffset;
            amount = importedAmount;
            smoothness = importedSmoothness;
            easeHigh = importedEaseHigh;
            easeLow = importedEaseLow;
        }
    }

    [Serializable]
    public sealed class LottieTextAnimatorPlan
    {
        [SerializeField] private string name;
        [SerializeField] private LottieTextSelectorPlan selector;
        [SerializeField] private LottieTextTrack position;
        [SerializeField] private LottieTextTrack scale;
        [SerializeField] private LottieTextTrack rotation;
        [SerializeField] private LottieTextTrack opacity;
        [SerializeField] private LottieTextTrack fillColor;
        [SerializeField] private LottieTextTrack strokeColor;
        [SerializeField] private LottieTextTrack strokeWidth;
        [SerializeField] private LottieTextTrack tracking;

        public string Name => name ?? string.Empty;
        public LottieTextSelectorPlan Selector => selector;
        public LottieTextTrack Position => position;
        public LottieTextTrack Scale => scale;
        public LottieTextTrack Rotation => rotation;
        public LottieTextTrack Opacity => opacity;
        public LottieTextTrack FillColor => fillColor;
        public LottieTextTrack StrokeColor => strokeColor;
        public LottieTextTrack StrokeWidth => strokeWidth;
        public LottieTextTrack Tracking => tracking;

        internal LottieTextAnimatorPlan(
            string importedName,
            LottieTextSelectorPlan importedSelector,
            LottieTextTrack importedPosition,
            LottieTextTrack importedScale,
            LottieTextTrack importedRotation,
            LottieTextTrack importedOpacity,
            LottieTextTrack importedFillColor,
            LottieTextTrack importedStrokeColor,
            LottieTextTrack importedStrokeWidth,
            LottieTextTrack importedTracking)
        {
            name = importedName ?? string.Empty;
            selector = importedSelector;
            position = importedPosition;
            scale = importedScale;
            rotation = importedRotation;
            opacity = importedOpacity;
            fillColor = importedFillColor;
            strokeColor = importedStrokeColor;
            strokeWidth = importedStrokeWidth;
            tracking = importedTracking;
        }
    }

    public readonly struct LottieTextSelectionContext
    {
        public int CharacterIndex { get; }
        public int CharacterCount { get; }
        public int NonSpaceIndex { get; }
        public int NonSpaceCount { get; }
        public int WordIndex { get; }
        public int WordCount { get; }
        public int LineIndex { get; }
        public int LineCount { get; }

        public LottieTextSelectionContext(
            int characterIndex,
            int characterCount,
            int nonSpaceIndex,
            int nonSpaceCount,
            int wordIndex,
            int wordCount,
            int lineIndex,
            int lineCount)
        {
            CharacterIndex = characterIndex;
            CharacterCount = characterCount;
            NonSpaceIndex = nonSpaceIndex;
            NonSpaceCount = nonSpaceCount;
            WordIndex = wordIndex;
            WordCount = wordCount;
            LineIndex = lineIndex;
            LineCount = lineCount;
        }
    }

    public struct LottieTextGlyphStyle
    {
        public Vector3 Position;
        public Vector3 Scale;
        public float RotationDegrees;
        public float Opacity;
        public Color FillColor;
        public Color StrokeColor;
        public float StrokeWidth;
        public float Tracking;

        public static LottieTextGlyphStyle FromDocument(in LottieTextDocumentKeyframe document)
        {
            return new LottieTextGlyphStyle
            {
                Position = Vector3.zero,
                Scale = Vector3.one,
                RotationDegrees = 0f,
                Opacity = 1f,
                FillColor = document.FillColor,
                StrokeColor = document.StrokeColor,
                StrokeWidth = document.StrokeWidth,
                Tracking = document.Tracking
            };
        }
    }

    public static class LottieTextAnimatorEvaluator
    {
        public static LottieTextGlyphStyle Evaluate(
            ReadOnlySpan<LottieTextAnimatorPlan> animators,
            in LottieTextSelectionContext selection,
            float frame,
            in LottieTextGlyphStyle initial)
        {
            LottieTextGlyphStyle result = initial;
            for (var index = 0; index < animators.Length; index++)
            {
                LottieTextAnimatorPlan animator = animators[index];
                if (animator == null || animator.Selector == null)
                    continue;
                float weight = SelectorWeight(animator.Selector, selection, frame);
                if (weight == 0f)
                    continue;
                if (animator.Position != null)
                {
                    Vector4 value = animator.Position.Evaluate(frame);
                    result.Position += new Vector3(value.x, value.y, value.z) * weight;
                }
                if (animator.Scale != null)
                {
                    Vector4 value = animator.Scale.Evaluate(frame) * 0.01f;
                    var target = new Vector3(value.x, value.y, value.z == 0f ? 1f : value.z);
                    result.Scale = Vector3.Scale(
                        result.Scale,
                        Vector3.LerpUnclamped(Vector3.one, target, weight));
                }
                if (animator.Rotation != null)
                    result.RotationDegrees += animator.Rotation.Evaluate(frame).x * weight;
                if (animator.Opacity != null)
                {
                    float target = animator.Opacity.Evaluate(frame).x * 0.01f;
                    result.Opacity *= Mathf.LerpUnclamped(1f, target, weight);
                }
                if (animator.FillColor != null)
                    result.FillColor = Color.LerpUnclamped(
                        result.FillColor,
                        VectorToColor(animator.FillColor.Evaluate(frame)),
                        weight);
                if (animator.StrokeColor != null)
                    result.StrokeColor = Color.LerpUnclamped(
                        result.StrokeColor,
                        VectorToColor(animator.StrokeColor.Evaluate(frame)),
                        weight);
                if (animator.StrokeWidth != null)
                    result.StrokeWidth += animator.StrokeWidth.Evaluate(frame).x * weight;
                if (animator.Tracking != null)
                    result.Tracking += animator.Tracking.Evaluate(frame).x * weight;
            }
            result.Opacity = Mathf.Clamp01(result.Opacity);
            return result;
        }

        private static float SelectorWeight(
            LottieTextSelectorPlan selector,
            in LottieTextSelectionContext selection,
            float frame)
        {
            SelectOrdinal(selector.BasedOn, selection, out int ordinal, out int count);
            if (count <= 0 || ordinal < 0)
                return 0f;
            if (selector.RandomizeOrder)
                ordinal = DeterministicOrdinal(ordinal, count, selector.RandomSeed);
            float position = selector.Units == LottieTextSelectorUnits.Index
                ? ordinal + 0.5f
                : (ordinal + 0.5f) * 100f / count;
            float start = EvaluateFirst(selector.Start, frame, 0f);
            float end = EvaluateFirst(
                selector.End,
                frame,
                selector.Units == LottieTextSelectorUnits.Index ? count : 100f);
            float offset = EvaluateFirst(selector.Offset, frame, 0f);
            start += offset;
            end += offset;
            if (end < start)
            {
                float swap = start;
                start = end;
                end = swap;
            }
            float normalized = end > start
                ? Mathf.Clamp01((position - start) / (end - start))
                : position >= end ? 1f : 0f;
            float shape = selector.Shape switch
            {
                LottieTextSelectorShape.RampUp => normalized,
                LottieTextSelectorShape.RampDown => 1f - normalized,
                LottieTextSelectorShape.Triangle => 1f - Mathf.Abs(normalized * 2f - 1f),
                LottieTextSelectorShape.Round =>
                    Mathf.Sqrt(Mathf.Max(0f, 1f - Mathf.Pow(normalized * 2f - 1f, 2f))),
                LottieTextSelectorShape.Smooth => normalized * normalized * (3f - 2f * normalized),
                _ => position >= start && position <= end ? 1f : 0f
            };
            float smoothness = Mathf.Clamp01(
                EvaluateFirst(selector.Smoothness, frame, 100f) * 0.01f);
            float smoothed = shape * shape * (3f - 2f * shape);
            shape = Mathf.Lerp(shape, smoothed, smoothness);
            float easeLow = Mathf.Clamp(
                EvaluateFirst(selector.EaseLow, frame, 0f) * 0.01f,
                -1f,
                1f);
            float easeHigh = Mathf.Clamp(
                EvaluateFirst(selector.EaseHigh, frame, 0f) * 0.01f,
                -1f,
                1f);
            if (easeLow != 0f)
                shape = Mathf.Pow(Mathf.Clamp01(shape), Mathf.Pow(2f, easeLow * 2f));
            if (easeHigh != 0f)
                shape = 1f - Mathf.Pow(1f - Mathf.Clamp01(shape), Mathf.Pow(2f, easeHigh * 2f));
            float amount = EvaluateFirst(selector.Amount, frame, 100f) * 0.01f;
            return shape * amount;
        }

        private static float EvaluateFirst(
            LottieTextTrack track,
            float frame,
            float fallback)
        {
            return track == null ? fallback : track.Evaluate(frame).x;
        }

        private static void SelectOrdinal(
            LottieTextSelectorBasedOn basedOn,
            in LottieTextSelectionContext selection,
            out int ordinal,
            out int count)
        {
            switch (basedOn)
            {
                case LottieTextSelectorBasedOn.CharactersExcludingSpaces:
                    ordinal = selection.NonSpaceIndex;
                    count = selection.NonSpaceCount;
                    break;
                case LottieTextSelectorBasedOn.Words:
                    ordinal = selection.WordIndex;
                    count = selection.WordCount;
                    break;
                case LottieTextSelectorBasedOn.Lines:
                    ordinal = selection.LineIndex;
                    count = selection.LineCount;
                    break;
                default:
                    ordinal = selection.CharacterIndex;
                    count = selection.CharacterCount;
                    break;
            }
        }

        private static int DeterministicOrdinal(int ordinal, int count, int seed)
        {
            unchecked
            {
                uint modulus = (uint)count;
                uint multiplier = Mix((uint)seed ^ 0x9E3779B9u) % modulus;
                if (multiplier == 0u)
                    multiplier = 1u;
                while (GreatestCommonDivisor(multiplier, modulus) != 1u)
                {
                    multiplier++;
                    if (multiplier == modulus)
                        multiplier = 1u;
                }
                uint offset = Mix((uint)seed ^ 0x85EBCA6Bu) % modulus;
                return (int)(((ulong)multiplier * (uint)ordinal + offset) % modulus);
            }
        }

        private static uint Mix(uint value)
        {
            unchecked
            {
                value ^= value >> 16;
                value *= 0x7FEB352Du;
                value ^= value >> 15;
                value *= 0x846CA68Bu;
                value ^= value >> 16;
                return value;
            }
        }

        private static uint GreatestCommonDivisor(uint left, uint right)
        {
            while (right != 0u)
            {
                uint remainder = left % right;
                left = right;
                right = remainder;
            }
            return left;
        }

        private static Color VectorToColor(Vector4 value)
        {
            return new Color(value.x, value.y, value.z, value.w == 0f ? 1f : value.w);
        }
    }
}
