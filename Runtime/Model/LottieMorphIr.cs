using System;
using System.Runtime.CompilerServices;
using Unity.Collections;
using Unity.Mathematics;

namespace BabyCheese.Lottie
{
    [Flags]
    internal enum LottieMorphFlags
    {
        None = 0,
        Closed = 1 << 0,
        PathAnimated = 1 << 1,
        Fill = 1 << 2,
        FillGradient = 1 << 3,
        FillRadial = 1 << 4,
        FillEvenOdd = 1 << 5,
        Stroke = 1 << 6,
        StrokeGradient = 1 << 7,
        StrokeRadial = 1 << 8,
        Trim = 1 << 9,
        Dashes = 1 << 10
    }

    [Flags]
    internal enum LottieMorphKeyframeFlags
    {
        None = 0,
        Hold = 1 << 0
    }

    internal readonly struct LottieMorphIrHeader
    {
        internal readonly uint Magic;
        internal readonly int Version;
        internal readonly int HeaderSize;
        internal readonly int TotalLength;
        internal readonly LottieMorphFlags Flags;
        internal readonly int LayerOwner;
        internal readonly int ControlPointCount;
        internal readonly int KeyframeCount;
        internal readonly int KeyframeTableOffset;
        internal readonly int PointDataOffset;
        internal readonly int DashPropertyTableOffset;
        internal readonly int DashPropertyCount;
        internal readonly int MaximumFlattenedPointCount;
        internal readonly int MaximumVertexCount;
        internal readonly int MaximumIndexCount;
        internal readonly int FillGradientSelector;
        internal readonly int StrokeGradientSelector;
        internal readonly int FillRule;
        internal readonly int LineCap;
        internal readonly int LineJoin;
        internal readonly float FlattenTolerance;
        internal readonly float2 TransformRow0;
        internal readonly float TransformTranslateX;
        internal readonly float2 TransformRow1;
        internal readonly float TransformTranslateY;
        internal readonly ulong LayerOpacityPropertyId;
        internal readonly ulong FillColorPropertyId;
        internal readonly ulong FillOpacityPropertyId;
        internal readonly ulong FillGradientStartPropertyId;
        internal readonly ulong FillGradientEndPropertyId;
        internal readonly ulong FillGradientHighlightLengthPropertyId;
        internal readonly ulong FillGradientHighlightAnglePropertyId;
        internal readonly ulong StrokeColorPropertyId;
        internal readonly ulong StrokeOpacityPropertyId;
        internal readonly ulong StrokeGradientStartPropertyId;
        internal readonly ulong StrokeGradientEndPropertyId;
        internal readonly ulong StrokeGradientHighlightLengthPropertyId;
        internal readonly ulong StrokeGradientHighlightAnglePropertyId;
        internal readonly ulong StrokeWidthPropertyId;
        internal readonly ulong StrokeMiterLimitPropertyId;
        internal readonly ulong TrimStartPropertyId;
        internal readonly ulong TrimEndPropertyId;
        internal readonly ulong TrimOffsetPropertyId;
        internal readonly ulong DashOffsetPropertyId;

        internal bool HasFill => (Flags & LottieMorphFlags.Fill) != 0;
        internal bool HasStroke => (Flags & LottieMorphFlags.Stroke) != 0;
        internal bool HasTrim => (Flags & LottieMorphFlags.Trim) != 0;
        internal bool HasDashes => (Flags & LottieMorphFlags.Dashes) != 0;
        internal bool IsClosed => (Flags & LottieMorphFlags.Closed) != 0;
        internal bool IsPathAnimated => (Flags & LottieMorphFlags.PathAnimated) != 0;
        internal bool FillUsesGradient => (Flags & LottieMorphFlags.FillGradient) != 0;
        internal bool StrokeUsesGradient => (Flags & LottieMorphFlags.StrokeGradient) != 0;

        internal LottieMorphIrHeader(
            uint magic,
            int version,
            int headerSize,
            int totalLength,
            LottieMorphFlags flags,
            int layerOwner,
            int controlPointCount,
            int keyframeCount,
            int keyframeTableOffset,
            int pointDataOffset,
            int dashPropertyTableOffset,
            int dashPropertyCount,
            int maximumFlattenedPointCount,
            int maximumVertexCount,
            int maximumIndexCount,
            int fillGradientSelector,
            int strokeGradientSelector,
            int fillRule,
            int lineCap,
            int lineJoin,
            float flattenTolerance,
            float2 transformRow0,
            float transformTranslateX,
            float2 transformRow1,
            float transformTranslateY,
            ulong layerOpacityPropertyId,
            ulong fillColorPropertyId,
            ulong fillOpacityPropertyId,
            ulong fillGradientStartPropertyId,
            ulong fillGradientEndPropertyId,
            ulong fillGradientHighlightLengthPropertyId,
            ulong fillGradientHighlightAnglePropertyId,
            ulong strokeColorPropertyId,
            ulong strokeOpacityPropertyId,
            ulong strokeGradientStartPropertyId,
            ulong strokeGradientEndPropertyId,
            ulong strokeGradientHighlightLengthPropertyId,
            ulong strokeGradientHighlightAnglePropertyId,
            ulong strokeWidthPropertyId,
            ulong strokeMiterLimitPropertyId,
            ulong trimStartPropertyId,
            ulong trimEndPropertyId,
            ulong trimOffsetPropertyId,
            ulong dashOffsetPropertyId)
        {
            Magic = magic;
            Version = version;
            HeaderSize = headerSize;
            TotalLength = totalLength;
            Flags = flags;
            LayerOwner = layerOwner;
            ControlPointCount = controlPointCount;
            KeyframeCount = keyframeCount;
            KeyframeTableOffset = keyframeTableOffset;
            PointDataOffset = pointDataOffset;
            DashPropertyTableOffset = dashPropertyTableOffset;
            DashPropertyCount = dashPropertyCount;
            MaximumFlattenedPointCount = maximumFlattenedPointCount;
            MaximumVertexCount = maximumVertexCount;
            MaximumIndexCount = maximumIndexCount;
            FillGradientSelector = fillGradientSelector;
            StrokeGradientSelector = strokeGradientSelector;
            FillRule = fillRule;
            LineCap = lineCap;
            LineJoin = lineJoin;
            FlattenTolerance = flattenTolerance;
            TransformRow0 = transformRow0;
            TransformTranslateX = transformTranslateX;
            TransformRow1 = transformRow1;
            TransformTranslateY = transformTranslateY;
            LayerOpacityPropertyId = layerOpacityPropertyId;
            FillColorPropertyId = fillColorPropertyId;
            FillOpacityPropertyId = fillOpacityPropertyId;
            FillGradientStartPropertyId = fillGradientStartPropertyId;
            FillGradientEndPropertyId = fillGradientEndPropertyId;
            FillGradientHighlightLengthPropertyId = fillGradientHighlightLengthPropertyId;
            FillGradientHighlightAnglePropertyId = fillGradientHighlightAnglePropertyId;
            StrokeColorPropertyId = strokeColorPropertyId;
            StrokeOpacityPropertyId = strokeOpacityPropertyId;
            StrokeGradientStartPropertyId = strokeGradientStartPropertyId;
            StrokeGradientEndPropertyId = strokeGradientEndPropertyId;
            StrokeGradientHighlightLengthPropertyId = strokeGradientHighlightLengthPropertyId;
            StrokeGradientHighlightAnglePropertyId = strokeGradientHighlightAnglePropertyId;
            StrokeWidthPropertyId = strokeWidthPropertyId;
            StrokeMiterLimitPropertyId = strokeMiterLimitPropertyId;
            TrimStartPropertyId = trimStartPropertyId;
            TrimEndPropertyId = trimEndPropertyId;
            TrimOffsetPropertyId = trimOffsetPropertyId;
            DashOffsetPropertyId = dashOffsetPropertyId;
        }
    }

    internal readonly struct LottieMorphIrKeyframe
    {
        internal readonly float Time;
        internal readonly LottieMorphKeyframeFlags Flags;
        internal readonly float2 OutHandle;
        internal readonly float2 InHandle;
        internal readonly int PointByteOffset;

        internal bool IsHold => (Flags & LottieMorphKeyframeFlags.Hold) != 0;

        internal LottieMorphIrKeyframe(
            float time,
            LottieMorphKeyframeFlags flags,
            float2 outHandle,
            float2 inHandle,
            int pointByteOffset)
        {
            Time = time;
            Flags = flags;
            OutHandle = outHandle;
            InHandle = inHandle;
            PointByteOffset = pointByteOffset;
        }
    }

    internal readonly struct LottieMorphIrControlPoint
    {
        internal readonly float2 Position;
        internal readonly float2 InTangent;
        internal readonly float2 OutTangent;

        internal LottieMorphIrControlPoint(float2 position, float2 inTangent, float2 outTangent)
        {
            Position = position;
            InTangent = inTangent;
            OutTangent = outTangent;
        }
    }

    internal static class LottieMorphIr
    {
        internal const uint Magic = 0x52494d4cu;
        internal const int CurrentVersion = 1;
        internal const int HeaderSize = 264;
        internal const int KeyframeStride = 32;
        internal const int ControlPointStride = 24;
        internal const int DashPropertyStride = 8;
        internal const int MaximumControlPoints = 32;
        internal const int MaximumKeyframes = 64;
        internal const int MaximumDashProperties = 8;
        internal const int MaximumDashRanges = 128;
        internal const int MaximumFlattenedPoints = 1024;
        internal const int MaximumOutputVertices = 131072;
        internal const int MaximumOutputIndices = 393216;
        internal const int FillGradientSelectorOffset = 60;
        internal const int StrokeGradientSelectorOffset = 64;

        private const LottieMorphFlags KnownFlags =
            LottieMorphFlags.Closed |
            LottieMorphFlags.PathAnimated |
            LottieMorphFlags.Fill |
            LottieMorphFlags.FillGradient |
            LottieMorphFlags.FillRadial |
            LottieMorphFlags.FillEvenOdd |
            LottieMorphFlags.Stroke |
            LottieMorphFlags.StrokeGradient |
            LottieMorphFlags.StrokeRadial |
            LottieMorphFlags.Trim |
            LottieMorphFlags.Dashes;

        internal static bool TryReadHeader(
            ReadOnlySpan<byte> bytes,
            out LottieMorphIrHeader header,
            out string error)
        {
            header = default;
            if (bytes.Length < HeaderSize)
            {
                error = $"Lottie morph IR is {bytes.Length} bytes; the header requires {HeaderSize}.";
                return false;
            }

            LottieMorphIrHeader candidate = ReadHeader(bytes);
            if (candidate.Magic != Magic || candidate.Version != CurrentVersion ||
                candidate.HeaderSize != HeaderSize)
            {
                error = "Lottie morph IR header constants do not match the runtime format.";
                return false;
            }
            if (candidate.TotalLength != bytes.Length)
            {
                error = $"Lottie morph IR length is {bytes.Length}, but its header declares {candidate.TotalLength}.";
                return false;
            }
            if ((candidate.Flags & ~KnownFlags) != 0 ||
                candidate.LayerOwner < 0 || candidate.LayerOwner >= 16 ||
                candidate.ControlPointCount < 2 ||
                candidate.ControlPointCount > MaximumControlPoints ||
                candidate.KeyframeCount <= 0 || candidate.KeyframeCount > MaximumKeyframes ||
                candidate.IsPathAnimated != (candidate.KeyframeCount > 1) ||
                (!candidate.HasFill && !candidate.HasStroke))
            {
                error = "Lottie morph IR contains invalid flags, ownership, or path counts.";
                return false;
            }
            if (candidate.FillUsesGradient && !candidate.HasFill ||
                (candidate.Flags & LottieMorphFlags.FillRadial) != 0 && !candidate.FillUsesGradient ||
                candidate.StrokeUsesGradient && !candidate.HasStroke ||
                (candidate.Flags & LottieMorphFlags.StrokeRadial) != 0 && !candidate.StrokeUsesGradient ||
                candidate.HasDashes && !candidate.HasStroke ||
                candidate.HasTrim !=
                    (candidate.TrimStartPropertyId != 0 &&
                     candidate.TrimEndPropertyId != 0 &&
                     candidate.TrimOffsetPropertyId != 0))
            {
                error = "Lottie morph IR feature flags are internally inconsistent.";
                return false;
            }
            if (candidate.HasFill && !candidate.FillUsesGradient && candidate.FillColorPropertyId == 0 ||
                candidate.FillUsesGradient &&
                    (candidate.FillGradientSelector == 0 ||
                     candidate.FillGradientStartPropertyId == 0 ||
                     candidate.FillGradientEndPropertyId == 0) ||
                candidate.HasStroke && candidate.StrokeWidthPropertyId == 0 ||
                candidate.HasStroke && !candidate.StrokeUsesGradient && candidate.StrokeColorPropertyId == 0 ||
                candidate.StrokeUsesGradient &&
                    (candidate.StrokeGradientSelector == 0 ||
                     candidate.StrokeGradientStartPropertyId == 0 ||
                     candidate.StrokeGradientEndPropertyId == 0))
            {
                error = "Lottie morph IR is missing a required property or gradient selector.";
                return false;
            }
            if (!candidate.FillUsesGradient && candidate.FillGradientSelector != 0 ||
                !candidate.StrokeUsesGradient && candidate.StrokeGradientSelector != 0 ||
                candidate.FillRule is not (1 or 2) ||
                candidate.LineCap is < 1 or > 3 ||
                candidate.LineJoin is < 1 or > 3 ||
                !math.isfinite(candidate.FlattenTolerance) || candidate.FlattenTolerance <= 0f ||
                !math.all(math.isfinite(candidate.TransformRow0)) ||
                !math.isfinite(candidate.TransformTranslateX) ||
                !math.all(math.isfinite(candidate.TransformRow1)) ||
                !math.isfinite(candidate.TransformTranslateY))
            {
                error = "Lottie morph IR contains invalid paint or transform metadata.";
                return false;
            }
            if (candidate.DashPropertyCount < 0 ||
                candidate.DashPropertyCount > MaximumDashProperties ||
                candidate.HasDashes != (candidate.DashPropertyCount > 0) ||
                candidate.MaximumFlattenedPointCount < candidate.ControlPointCount ||
                candidate.MaximumFlattenedPointCount > MaximumFlattenedPoints ||
                candidate.MaximumVertexCount <= 0 ||
                candidate.MaximumVertexCount > MaximumOutputVertices ||
                candidate.MaximumIndexCount <= 0 ||
                candidate.MaximumIndexCount > MaximumOutputIndices)
            {
                error = "Lottie morph IR contains invalid dash or bounded-capacity metadata.";
                return false;
            }

            long keyframeEnd = HeaderSize + (long)candidate.KeyframeCount * KeyframeStride;
            long pointEnd = keyframeEnd +
                            (long)candidate.KeyframeCount *
                            candidate.ControlPointCount * ControlPointStride;
            long dashEnd = pointEnd +
                           (long)candidate.DashPropertyCount * DashPropertyStride;
            if (candidate.KeyframeTableOffset != HeaderSize ||
                candidate.PointDataOffset != keyframeEnd ||
                candidate.DashPropertyTableOffset != pointEnd ||
                dashEnd != candidate.TotalLength)
            {
                error = "Lottie morph IR sections are not canonical or exactly packed.";
                return false;
            }

            var previousTime = float.NegativeInfinity;
            for (var keyframeIndex = 0; keyframeIndex < candidate.KeyframeCount; keyframeIndex++)
            {
                LottieMorphIrKeyframe keyframe = ReadKeyframe(bytes, candidate, keyframeIndex);
                int expectedPointOffset = checked(
                    keyframeIndex * candidate.ControlPointCount * ControlPointStride);
                if (!math.isfinite(keyframe.Time) || keyframe.Time <= previousTime ||
                    (keyframe.Flags & ~LottieMorphKeyframeFlags.Hold) != 0 ||
                    !math.all(math.isfinite(keyframe.OutHandle)) ||
                    !math.all(math.isfinite(keyframe.InHandle)) ||
                    keyframe.OutHandle.x < 0f || keyframe.OutHandle.x > 1f ||
                    keyframe.InHandle.x < 0f || keyframe.InHandle.x > 1f ||
                    keyframe.PointByteOffset != expectedPointOffset)
                {
                    error = $"Lottie morph IR keyframe {keyframeIndex} is invalid or non-canonical.";
                    return false;
                }
                previousTime = keyframe.Time;

                for (var pointIndex = 0;
                     pointIndex < candidate.ControlPointCount;
                     pointIndex++)
                {
                    LottieMorphIrControlPoint point = ReadControlPoint(
                        bytes,
                        candidate,
                        keyframe,
                        pointIndex);
                    if (!math.all(math.isfinite(point.Position)) ||
                        !math.all(math.isfinite(point.InTangent)) ||
                        !math.all(math.isfinite(point.OutTangent)))
                    {
                        error = $"Lottie morph IR keyframe {keyframeIndex} point {pointIndex} is non-finite.";
                        return false;
                    }
                }
            }

            for (var dashIndex = 0; dashIndex < candidate.DashPropertyCount; dashIndex++)
            {
                ulong propertyId = ReadUInt64(
                    bytes,
                    candidate.DashPropertyTableOffset + dashIndex * DashPropertyStride);
                if (propertyId == 0)
                {
                    error = $"Lottie morph IR dash property {dashIndex} has an invalid id.";
                    return false;
                }
            }

            header = candidate;
            error = string.Empty;
            return true;
        }

        internal static bool ValidateGradientSelectors(
            in LottieMorphIrHeader header,
            int gradientCount,
            out string error)
        {
            if (!SelectorIsValid(header.FillGradientSelector, gradientCount) ||
                !SelectorIsValid(header.StrokeGradientSelector, gradientCount))
            {
                error = "Lottie morph IR references a gradient outside the baked gradient table.";
                return false;
            }
            error = string.Empty;
            return true;
        }

        internal static LottieMorphIrHeader ReadHeader(NativeArray<byte> bytes, int baseOffset)
        {
            return new LottieMorphIrHeader(
                LottieBakedIr.ReadUInt32(bytes, baseOffset),
                LottieBakedIr.ReadInt32(bytes, baseOffset + 4),
                LottieBakedIr.ReadInt32(bytes, baseOffset + 8),
                LottieBakedIr.ReadInt32(bytes, baseOffset + 12),
                (LottieMorphFlags)LottieBakedIr.ReadInt32(bytes, baseOffset + 16),
                LottieBakedIr.ReadInt32(bytes, baseOffset + 20),
                LottieBakedIr.ReadInt32(bytes, baseOffset + 24),
                LottieBakedIr.ReadInt32(bytes, baseOffset + 28),
                LottieBakedIr.ReadInt32(bytes, baseOffset + 32),
                LottieBakedIr.ReadInt32(bytes, baseOffset + 36),
                LottieBakedIr.ReadInt32(bytes, baseOffset + 40),
                LottieBakedIr.ReadInt32(bytes, baseOffset + 44),
                LottieBakedIr.ReadInt32(bytes, baseOffset + 48),
                LottieBakedIr.ReadInt32(bytes, baseOffset + 52),
                LottieBakedIr.ReadInt32(bytes, baseOffset + 56),
                LottieBakedIr.ReadInt32(bytes, baseOffset + 60),
                LottieBakedIr.ReadInt32(bytes, baseOffset + 64),
                LottieBakedIr.ReadInt32(bytes, baseOffset + 68),
                LottieBakedIr.ReadInt32(bytes, baseOffset + 72),
                LottieBakedIr.ReadInt32(bytes, baseOffset + 76),
                LottieBakedIr.ReadSingle(bytes, baseOffset + 80),
                new float2(
                    LottieBakedIr.ReadSingle(bytes, baseOffset + 84),
                    LottieBakedIr.ReadSingle(bytes, baseOffset + 88)),
                LottieBakedIr.ReadSingle(bytes, baseOffset + 92),
                new float2(
                    LottieBakedIr.ReadSingle(bytes, baseOffset + 96),
                    LottieBakedIr.ReadSingle(bytes, baseOffset + 100)),
                LottieBakedIr.ReadSingle(bytes, baseOffset + 104),
                ReadUInt64(bytes, baseOffset + 112),
                ReadUInt64(bytes, baseOffset + 120),
                ReadUInt64(bytes, baseOffset + 128),
                ReadUInt64(bytes, baseOffset + 136),
                ReadUInt64(bytes, baseOffset + 144),
                ReadUInt64(bytes, baseOffset + 152),
                ReadUInt64(bytes, baseOffset + 160),
                ReadUInt64(bytes, baseOffset + 168),
                ReadUInt64(bytes, baseOffset + 176),
                ReadUInt64(bytes, baseOffset + 184),
                ReadUInt64(bytes, baseOffset + 192),
                ReadUInt64(bytes, baseOffset + 200),
                ReadUInt64(bytes, baseOffset + 208),
                ReadUInt64(bytes, baseOffset + 216),
                ReadUInt64(bytes, baseOffset + 224),
                ReadUInt64(bytes, baseOffset + 232),
                ReadUInt64(bytes, baseOffset + 240),
                ReadUInt64(bytes, baseOffset + 248),
                ReadUInt64(bytes, baseOffset + 256));
        }

        internal static LottieMorphIrKeyframe ReadKeyframe(
            NativeArray<byte> bytes,
            int baseOffset,
            in LottieMorphIrHeader header,
            int keyframeIndex)
        {
            int offset = baseOffset + header.KeyframeTableOffset + keyframeIndex * KeyframeStride;
            return new LottieMorphIrKeyframe(
                LottieBakedIr.ReadSingle(bytes, offset),
                (LottieMorphKeyframeFlags)LottieBakedIr.ReadInt32(bytes, offset + 4),
                new float2(
                    LottieBakedIr.ReadSingle(bytes, offset + 8),
                    LottieBakedIr.ReadSingle(bytes, offset + 12)),
                new float2(
                    LottieBakedIr.ReadSingle(bytes, offset + 16),
                    LottieBakedIr.ReadSingle(bytes, offset + 20)),
                LottieBakedIr.ReadInt32(bytes, offset + 24));
        }

        internal static LottieMorphIrControlPoint ReadControlPoint(
            NativeArray<byte> bytes,
            int baseOffset,
            in LottieMorphIrHeader header,
            in LottieMorphIrKeyframe keyframe,
            int pointIndex)
        {
            int offset = baseOffset + header.PointDataOffset + keyframe.PointByteOffset +
                         pointIndex * ControlPointStride;
            return new LottieMorphIrControlPoint(
                new float2(
                    LottieBakedIr.ReadSingle(bytes, offset),
                    LottieBakedIr.ReadSingle(bytes, offset + 4)),
                new float2(
                    LottieBakedIr.ReadSingle(bytes, offset + 8),
                    LottieBakedIr.ReadSingle(bytes, offset + 12)),
                new float2(
                    LottieBakedIr.ReadSingle(bytes, offset + 16),
                    LottieBakedIr.ReadSingle(bytes, offset + 20)));
        }

        internal static ulong ReadDashPropertyId(
            NativeArray<byte> bytes,
            int baseOffset,
            in LottieMorphIrHeader header,
            int dashIndex)
        {
            return ReadUInt64(
                bytes,
                baseOffset + header.DashPropertyTableOffset + dashIndex * DashPropertyStride);
        }

        private static LottieMorphIrHeader ReadHeader(ReadOnlySpan<byte> bytes)
        {
            return new LottieMorphIrHeader(
                ReadUInt32(bytes, 0),
                ReadInt32(bytes, 4),
                ReadInt32(bytes, 8),
                ReadInt32(bytes, 12),
                (LottieMorphFlags)ReadInt32(bytes, 16),
                ReadInt32(bytes, 20),
                ReadInt32(bytes, 24),
                ReadInt32(bytes, 28),
                ReadInt32(bytes, 32),
                ReadInt32(bytes, 36),
                ReadInt32(bytes, 40),
                ReadInt32(bytes, 44),
                ReadInt32(bytes, 48),
                ReadInt32(bytes, 52),
                ReadInt32(bytes, 56),
                ReadInt32(bytes, 60),
                ReadInt32(bytes, 64),
                ReadInt32(bytes, 68),
                ReadInt32(bytes, 72),
                ReadInt32(bytes, 76),
                ReadSingle(bytes, 80),
                new float2(ReadSingle(bytes, 84), ReadSingle(bytes, 88)),
                ReadSingle(bytes, 92),
                new float2(ReadSingle(bytes, 96), ReadSingle(bytes, 100)),
                ReadSingle(bytes, 104),
                ReadUInt64(bytes, 112),
                ReadUInt64(bytes, 120),
                ReadUInt64(bytes, 128),
                ReadUInt64(bytes, 136),
                ReadUInt64(bytes, 144),
                ReadUInt64(bytes, 152),
                ReadUInt64(bytes, 160),
                ReadUInt64(bytes, 168),
                ReadUInt64(bytes, 176),
                ReadUInt64(bytes, 184),
                ReadUInt64(bytes, 192),
                ReadUInt64(bytes, 200),
                ReadUInt64(bytes, 208),
                ReadUInt64(bytes, 216),
                ReadUInt64(bytes, 224),
                ReadUInt64(bytes, 232),
                ReadUInt64(bytes, 240),
                ReadUInt64(bytes, 248),
                ReadUInt64(bytes, 256));
        }

        private static LottieMorphIrKeyframe ReadKeyframe(
            ReadOnlySpan<byte> bytes,
            in LottieMorphIrHeader header,
            int keyframeIndex)
        {
            int offset = header.KeyframeTableOffset + keyframeIndex * KeyframeStride;
            return new LottieMorphIrKeyframe(
                ReadSingle(bytes, offset),
                (LottieMorphKeyframeFlags)ReadInt32(bytes, offset + 4),
                new float2(ReadSingle(bytes, offset + 8), ReadSingle(bytes, offset + 12)),
                new float2(ReadSingle(bytes, offset + 16), ReadSingle(bytes, offset + 20)),
                ReadInt32(bytes, offset + 24));
        }

        private static LottieMorphIrControlPoint ReadControlPoint(
            ReadOnlySpan<byte> bytes,
            in LottieMorphIrHeader header,
            in LottieMorphIrKeyframe keyframe,
            int pointIndex)
        {
            int offset = header.PointDataOffset + keyframe.PointByteOffset +
                         pointIndex * ControlPointStride;
            return new LottieMorphIrControlPoint(
                new float2(ReadSingle(bytes, offset), ReadSingle(bytes, offset + 4)),
                new float2(ReadSingle(bytes, offset + 8), ReadSingle(bytes, offset + 12)),
                new float2(ReadSingle(bytes, offset + 16), ReadSingle(bytes, offset + 20)));
        }

        private static bool SelectorIsValid(int selector, int gradientCount)
        {
            return selector == 0 ||
                   selector != int.MinValue &&
                   (uint)(math.abs(selector) - 1) < (uint)gradientCount;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static uint ReadUInt32(ReadOnlySpan<byte> bytes, int offset)
        {
            return bytes[offset] |
                   (uint)bytes[offset + 1] << 8 |
                   (uint)bytes[offset + 2] << 16 |
                   (uint)bytes[offset + 3] << 24;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int ReadInt32(ReadOnlySpan<byte> bytes, int offset)
        {
            return unchecked((int)ReadUInt32(bytes, offset));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float ReadSingle(ReadOnlySpan<byte> bytes, int offset)
        {
            return math.asfloat(ReadUInt32(bytes, offset));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static ulong ReadUInt64(ReadOnlySpan<byte> bytes, int offset)
        {
            return ReadUInt32(bytes, offset) | (ulong)ReadUInt32(bytes, offset + 4) << 32;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static ulong ReadUInt64(NativeArray<byte> bytes, int offset)
        {
            return LottieBakedIr.ReadUInt32(bytes, offset) |
                   (ulong)LottieBakedIr.ReadUInt32(bytes, offset + 4) << 32;
        }
    }
}
