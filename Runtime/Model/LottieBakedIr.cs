using System;
using System.Runtime.CompilerServices;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace BabyCheese.Lottie
{
    internal readonly struct LottieBakedIrHeader
    {
        internal uint Magic { get; }
        internal int Version { get; }
        internal int HeaderSize { get; }
        internal int FrameCount { get; }
        internal int MaxVertexCount { get; }
        internal int MaxIndexCount { get; }
        internal int FrameTableOffset { get; }
        internal int VertexDataOffset { get; }
        internal int IndexDataOffset { get; }
        internal float2 PositionCenter { get; }
        internal float2 PositionExtent { get; }
        internal int PackedVertexStride { get; }
        internal int FrameRecordStride { get; }
        internal int GradientTableOffset { get; }
        internal int GradientDataOffset { get; }
        internal int GradientCount { get; }
        internal int MaximumGradientStopCount { get; }
        internal int TotalLength { get; }

        internal LottieBakedIrHeader(
            uint magic,
            int version,
            int headerSize,
            int frameCount,
            int maxVertexCount,
            int maxIndexCount,
            int frameTableOffset,
            int vertexDataOffset,
            int indexDataOffset,
            float2 positionCenter,
            float2 positionExtent,
            int packedVertexStride,
            int frameRecordStride,
            int gradientTableOffset,
            int gradientDataOffset,
            int gradientCount,
            int maximumGradientStopCount,
            int totalLength)
        {
            Magic = magic;
            Version = version;
            HeaderSize = headerSize;
            FrameCount = frameCount;
            MaxVertexCount = maxVertexCount;
            MaxIndexCount = maxIndexCount;
            FrameTableOffset = frameTableOffset;
            VertexDataOffset = vertexDataOffset;
            IndexDataOffset = indexDataOffset;
            PositionCenter = positionCenter;
            PositionExtent = positionExtent;
            PackedVertexStride = packedVertexStride;
            FrameRecordStride = frameRecordStride;
            GradientTableOffset = gradientTableOffset;
            GradientDataOffset = gradientDataOffset;
            GradientCount = gradientCount;
            MaximumGradientStopCount = maximumGradientStopCount;
            TotalLength = totalLength;
        }
    }

    internal readonly struct LottieBakedIrGradient
    {
        internal int ColorStopByteOffset { get; }
        internal int ColorStopCount { get; }
        internal int OpacityStopByteOffset { get; }
        internal int OpacityStopCount { get; }
        internal float2 FocalPoint { get; }

        internal LottieBakedIrGradient(
            int colorStopByteOffset,
            int colorStopCount,
            int opacityStopByteOffset,
            int opacityStopCount,
            float2 focalPoint)
        {
            ColorStopByteOffset = colorStopByteOffset;
            ColorStopCount = colorStopCount;
            OpacityStopByteOffset = opacityStopByteOffset;
            OpacityStopCount = opacityStopCount;
            FocalPoint = focalPoint;
        }
    }

    internal readonly struct LottieBakedIrFrame
    {
        internal int VertexByteOffset { get; }
        internal int VertexCount { get; }
        internal int IndexByteOffset { get; }
        internal int IndexCount { get; }
        internal Bounds Bounds { get; }

        internal LottieBakedIrFrame(
            int vertexByteOffset,
            int vertexCount,
            int indexByteOffset,
            int indexCount,
            Bounds bounds)
        {
            VertexByteOffset = vertexByteOffset;
            VertexCount = vertexCount;
            IndexByteOffset = indexByteOffset;
            IndexCount = indexCount;
            Bounds = bounds;
        }
    }

    internal static class LottieBakedIr
    {
        // The little-endian byte sequence is "BLIR".
        internal const uint Magic = 0x52494c42u;
        internal const int CurrentVersion = 3;
        internal const int HeaderSize = 80;
        internal const int PackedVertexStride = 24;
        internal const int FrameRecordStride = 40;
        internal const int GradientRecordStride = 24;
        internal const int GradientStopStride = 8;
        internal const int MaximumGradientStops = 64;
        // WebGL2 guarantees at least 2048 texels in either texture dimension.
        internal const int MaximumGradientCount = 2048;

        internal static bool TryReadHeader(
            ReadOnlySpan<byte> bytes,
            out LottieBakedIrHeader header,
            out string error)
        {
            header = default;
            if (bytes.Length < HeaderSize)
            {
                error = $"Baked Lottie IR is {bytes.Length} bytes; the header requires {HeaderSize}.";
                return false;
            }

            var candidate = new LottieBakedIrHeader(
                ReadUInt32(bytes, 0),
                ReadInt32(bytes, 4),
                ReadInt32(bytes, 8),
                ReadInt32(bytes, 12),
                ReadInt32(bytes, 16),
                ReadInt32(bytes, 20),
                ReadInt32(bytes, 24),
                ReadInt32(bytes, 28),
                ReadInt32(bytes, 32),
                new float2(ReadSingle(bytes, 36), ReadSingle(bytes, 40)),
                new float2(ReadSingle(bytes, 44), ReadSingle(bytes, 48)),
                ReadInt32(bytes, 52),
                ReadInt32(bytes, 56),
                ReadInt32(bytes, 60),
                ReadInt32(bytes, 64),
                ReadInt32(bytes, 68),
                ReadInt32(bytes, 72),
                ReadInt32(bytes, 76));

            if (candidate.Magic != Magic)
            {
                error = $"Baked Lottie IR magic is 0x{candidate.Magic:x8}, expected 0x{Magic:x8}.";
                return false;
            }
            if (candidate.Version != CurrentVersion)
            {
                error = $"Baked Lottie IR version is {candidate.Version}, expected {CurrentVersion}.";
                return false;
            }
            if (candidate.HeaderSize != HeaderSize)
            {
                error = $"Baked Lottie IR header size is {candidate.HeaderSize}, expected {HeaderSize}.";
                return false;
            }
            if (candidate.PackedVertexStride != PackedVertexStride)
            {
                error = $"Baked Lottie IR vertex stride is {candidate.PackedVertexStride}, expected {PackedVertexStride}.";
                return false;
            }
            if (candidate.FrameRecordStride != FrameRecordStride)
            {
                error = $"Baked Lottie IR frame stride is {candidate.FrameRecordStride}, expected {FrameRecordStride}.";
                return false;
            }
            if (candidate.FrameCount <= 0 ||
                candidate.MaxVertexCount < 0 ||
                candidate.MaxIndexCount < 0 ||
                candidate.GradientCount < 0 ||
                candidate.GradientCount > MaximumGradientCount ||
                candidate.MaximumGradientStopCount < 0 ||
                candidate.MaximumGradientStopCount > MaximumGradientStops ||
                (candidate.GradientCount == 0) !=
                (candidate.MaximumGradientStopCount == 0))
            {
                error = "Baked Lottie IR contains an invalid frame, geometry, or gradient count.";
                return false;
            }
            if (!IsFinite(candidate.PositionCenter) ||
                !IsFinite(candidate.PositionExtent) ||
                math.any(candidate.PositionExtent < 0f))
            {
                error = "Baked Lottie IR contains a non-finite center or an invalid position extent.";
                return false;
            }
            if (candidate.TotalLength != bytes.Length)
            {
                error = $"Baked Lottie IR length is {bytes.Length}, but its header declares {candidate.TotalLength}.";
                return false;
            }
            if (candidate.FrameTableOffset != HeaderSize)
            {
                error = $"Baked Lottie IR frame table starts at {candidate.FrameTableOffset}, expected {HeaderSize}.";
                return false;
            }

            long frameTableEnd = candidate.FrameTableOffset +
                                 (long)candidate.FrameCount * candidate.FrameRecordStride;
            if (frameTableEnd != candidate.VertexDataOffset ||
                candidate.VertexDataOffset < HeaderSize ||
                candidate.IndexDataOffset < candidate.VertexDataOffset ||
                candidate.GradientTableOffset < candidate.IndexDataOffset ||
                candidate.GradientDataOffset < candidate.GradientTableOffset ||
                candidate.GradientDataOffset > candidate.TotalLength)
            {
                error = "Baked Lottie IR section offsets overlap, are out of order, or leave an invalid table.";
                return false;
            }
            long gradientTableEnd = candidate.GradientTableOffset +
                                    (long)candidate.GradientCount * GradientRecordStride;
            if (gradientTableEnd != candidate.GradientDataOffset)
            {
                error = "Baked Lottie IR gradient table does not exactly reach its data section.";
                return false;
            }

            long nextVertexByteOffset = 0;
            long nextIndexByteOffset = 0;
            var actualMaxVertexCount = 0;
            var actualMaxIndexCount = 0;
            for (var frameIndex = 0; frameIndex < candidate.FrameCount; frameIndex++)
            {
                int recordOffset = candidate.FrameTableOffset + frameIndex * candidate.FrameRecordStride;
                LottieBakedIrFrame frame = ReadFrame(bytes, recordOffset);
                if (frame.VertexByteOffset < 0 || frame.VertexCount < 0 ||
                    frame.IndexByteOffset < 0 || frame.IndexCount < 0)
                {
                    error = $"Baked Lottie IR frame {frameIndex} contains a negative offset or count.";
                    return false;
                }
                if (frame.VertexByteOffset % PackedVertexStride != 0 ||
                    frame.IndexByteOffset % sizeof(uint) != 0)
                {
                    error = $"Baked Lottie IR frame {frameIndex} contains an unaligned data offset.";
                    return false;
                }
                if (!ValidateCanonicalFrameRange(
                        bytes,
                        candidate,
                        frameIndex,
                        frame.VertexByteOffset,
                        frame.VertexCount,
                        PackedVertexStride,
                        true,
                        ref nextVertexByteOffset,
                        out error) ||
                    !ValidateCanonicalFrameRange(
                        bytes,
                        candidate,
                        frameIndex,
                        frame.IndexByteOffset,
                        frame.IndexCount,
                        sizeof(uint),
                        false,
                        ref nextIndexByteOffset,
                        out error))
                {
                    return false;
                }
                if (!IsFinite(frame.Bounds.center) ||
                    !IsFinite(frame.Bounds.extents) ||
                    frame.Bounds.extents.x < 0f ||
                    frame.Bounds.extents.y < 0f ||
                    frame.Bounds.extents.z < 0f)
                {
                    error = $"Baked Lottie IR frame {frameIndex} contains invalid bounds.";
                    return false;
                }

                long vertexEnd = candidate.VertexDataOffset +
                                 (long)frame.VertexByteOffset +
                                 (long)frame.VertexCount * PackedVertexStride;
                long indexEnd = candidate.IndexDataOffset +
                                (long)frame.IndexByteOffset +
                                (long)frame.IndexCount * sizeof(uint);
                if (vertexEnd > candidate.IndexDataOffset ||
                    indexEnd > candidate.GradientTableOffset)
                {
                    error = $"Baked Lottie IR frame {frameIndex} extends beyond its data section.";
                    return false;
                }

                int absoluteVertexOffset = candidate.VertexDataOffset + frame.VertexByteOffset;
                for (var vertexIndex = 0; vertexIndex < frame.VertexCount; vertexIndex++)
                {
                    int vertexOffset = absoluteVertexOffset +
                                       vertexIndex * PackedVertexStride;
                    int owner = ReadInt32(
                        bytes,
                        vertexOffset + 8);
                    if (owner < -1)
                    {
                        error = $"Baked Lottie IR frame {frameIndex} vertex {vertexIndex} contains " +
                                $"invalid layer owner {owner}.";
                        return false;
                    }
                    float2 gradientCoordinate = new float2(
                        ReadSingle(bytes, vertexOffset + 12),
                        ReadSingle(bytes, vertexOffset + 16));
                    int gradientSelector = ReadInt32(bytes, vertexOffset + 20);
                    if (!IsFinite(gradientCoordinate) || gradientSelector == int.MinValue ||
                        (gradientSelector != 0 &&
                         (uint)(Math.Abs(gradientSelector) - 1) >=
                         (uint)candidate.GradientCount))
                    {
                        error = $"Baked Lottie IR frame {frameIndex} vertex {vertexIndex} contains " +
                                "invalid gradient metadata.";
                        return false;
                    }
                }

                int absoluteIndexOffset = candidate.IndexDataOffset + frame.IndexByteOffset;
                for (var index = 0; index < frame.IndexCount; index++)
                {
                    uint vertexIndex = ReadUInt32(bytes, absoluteIndexOffset + index * sizeof(uint));
                    if (vertexIndex >= frame.VertexCount)
                    {
                        error = $"Baked Lottie IR frame {frameIndex} index {index} references vertex {vertexIndex}, " +
                                $"but the frame contains {frame.VertexCount} vertices.";
                        return false;
                    }
                }

                actualMaxVertexCount = math.max(actualMaxVertexCount, frame.VertexCount);
                actualMaxIndexCount = math.max(actualMaxIndexCount, frame.IndexCount);
            }

            if (candidate.VertexDataOffset + nextVertexByteOffset != candidate.IndexDataOffset ||
                candidate.IndexDataOffset + nextIndexByteOffset != candidate.GradientTableOffset)
            {
                error = "Baked Lottie IR data sections contain trailing or missing bytes.";
                return false;
            }
            if (candidate.MaxVertexCount != actualMaxVertexCount ||
                candidate.MaxIndexCount != actualMaxIndexCount)
            {
                error = "Baked Lottie IR maximum counts do not match its frame records.";
                return false;
            }

            long expectedGradientBytes = 0;
            var actualMaximumGradientStopCount = 0;
            for (var gradientIndex = 0;
                 gradientIndex < candidate.GradientCount;
                 gradientIndex++)
            {
                LottieBakedIrGradient gradient = ReadGradient(
                    bytes,
                    candidate.GradientTableOffset +
                    gradientIndex * GradientRecordStride);
                if (gradient.ColorStopByteOffset != expectedGradientBytes ||
                    gradient.ColorStopCount <= 0 ||
                    gradient.ColorStopCount > MaximumGradientStops ||
                    gradient.OpacityStopByteOffset !=
                    expectedGradientBytes +
                    (long)gradient.ColorStopCount * GradientStopStride ||
                    gradient.OpacityStopCount <= 0 ||
                    gradient.OpacityStopCount > MaximumGradientStops ||
                    !IsFinite(gradient.FocalPoint))
                {
                    error = $"Baked Lottie IR gradient {gradientIndex} contains an invalid stop range or focal point.";
                    return false;
                }

                if (!ValidateStops(
                        bytes,
                        candidate,
                        gradient.ColorStopByteOffset,
                        gradient.ColorStopCount,
                        gradientIndex,
                        "color",
                        out error) ||
                    !ValidateStops(
                        bytes,
                        candidate,
                        gradient.OpacityStopByteOffset,
                        gradient.OpacityStopCount,
                        gradientIndex,
                        "opacity",
                        out error))
                {
                    return false;
                }

                expectedGradientBytes +=
                    (long)(gradient.ColorStopCount + gradient.OpacityStopCount) *
                    GradientStopStride;
                if (candidate.GradientDataOffset + expectedGradientBytes >
                    candidate.TotalLength)
                {
                    error = $"Baked Lottie IR gradient {gradientIndex} extends beyond its data section.";
                    return false;
                }
                actualMaximumGradientStopCount = math.max(
                    actualMaximumGradientStopCount,
                    math.max(gradient.ColorStopCount, gradient.OpacityStopCount));
            }
            long morphDataOffset = candidate.GradientDataOffset + expectedGradientBytes;
            if (morphDataOffset > candidate.TotalLength ||
                actualMaximumGradientStopCount != candidate.MaximumGradientStopCount)
            {
                error = "Baked Lottie IR gradient data length or maximum stop count is inconsistent.";
                return false;
            }
            if (morphDataOffset < candidate.TotalLength)
            {
                ReadOnlySpan<byte> morphBytes = bytes.Slice((int)morphDataOffset);
                if (!LottieMorphIr.TryReadHeader(
                        morphBytes,
                        out LottieMorphIrHeader morphHeader,
                        out error) ||
                    !LottieMorphIr.ValidateGradientSelectors(
                        in morphHeader,
                        candidate.GradientCount,
                        out error))
                {
                    error = $"Baked Lottie IR morph section is invalid: {error}";
                    return false;
                }
            }

            header = candidate;
            error = string.Empty;
            return true;
        }

        internal static int GetMorphDataOffset(
            NativeArray<byte> bytes,
            in LottieBakedIrHeader header)
        {
            if (!bytes.IsCreated || bytes.Length < header.TotalLength)
                throw new FormatException("Baked Lottie IR storage is shorter than its validated header.");
            if (header.GradientCount == 0)
                return header.GradientDataOffset;

            LottieBakedIrGradient last = ReadGradient(
                bytes,
                in header,
                header.GradientCount - 1);
            return checked(
                header.GradientDataOffset +
                last.OpacityStopByteOffset +
                last.OpacityStopCount * GradientStopStride);
        }

        private static bool ValidateCanonicalFrameRange(
            ReadOnlySpan<byte> bytes,
            in LottieBakedIrHeader header,
            int frameIndex,
            int byteOffset,
            int elementCount,
            int elementStride,
            bool vertexRange,
            ref long nextByteOffset,
            out string error)
        {
            long byteLength = (long)elementCount * elementStride;
            long sectionLength = vertexRange
                ? header.IndexDataOffset - (long)header.VertexDataOffset
                : header.GradientTableOffset - (long)header.IndexDataOffset;
            long end = byteOffset + byteLength;
            string label = vertexRange ? "vertex" : "index";
            if (end > sectionLength)
            {
                error = $"Baked Lottie IR frame {frameIndex} {label} range exceeds its data section.";
                return false;
            }

            if (byteOffset == nextByteOffset)
            {
                nextByteOffset = end;
                error = string.Empty;
                return true;
            }
            if (byteOffset > nextByteOffset)
            {
                error = $"Baked Lottie IR frame {frameIndex} leaves a gap in its packed {label} data.";
                return false;
            }

            for (var previousFrameIndex = 0;
                 previousFrameIndex < frameIndex;
                 previousFrameIndex++)
            {
                int recordOffset = header.FrameTableOffset +
                                   previousFrameIndex * header.FrameRecordStride;
                LottieBakedIrFrame previous = ReadFrame(bytes, recordOffset);
                int previousOffset = vertexRange
                    ? previous.VertexByteOffset
                    : previous.IndexByteOffset;
                int previousCount = vertexRange
                    ? previous.VertexCount
                    : previous.IndexCount;
                if (previousOffset == byteOffset && previousCount == elementCount)
                {
                    error = string.Empty;
                    return true;
                }
            }

            error = $"Baked Lottie IR frame {frameIndex} has a non-canonical overlapping {label} range.";
            return false;
        }

        internal static LottieBakedIrFrame ReadFrame(
            NativeArray<byte> bytes,
            in LottieBakedIrHeader header,
            int frameIndex)
        {
            if (!bytes.IsCreated)
                throw new InvalidOperationException("Baked Lottie IR storage is not created.");
            if ((uint)frameIndex >= (uint)header.FrameCount)
                throw new ArgumentOutOfRangeException(nameof(frameIndex));
            if (bytes.Length < header.TotalLength)
                throw new FormatException("Baked Lottie IR storage is shorter than its validated header.");

            int offset = header.FrameTableOffset + frameIndex * header.FrameRecordStride;
            var bounds = new Bounds
            {
                center = new Vector3(
                    math.asfloat(ReadUInt32(bytes, offset + 16)),
                    math.asfloat(ReadUInt32(bytes, offset + 20)),
                    math.asfloat(ReadUInt32(bytes, offset + 24))),
                extents = new Vector3(
                    math.asfloat(ReadUInt32(bytes, offset + 28)),
                    math.asfloat(ReadUInt32(bytes, offset + 32)),
                    math.asfloat(ReadUInt32(bytes, offset + 36)))
            };
            return new LottieBakedIrFrame(
                unchecked((int)ReadUInt32(bytes, offset)),
                unchecked((int)ReadUInt32(bytes, offset + 4)),
                unchecked((int)ReadUInt32(bytes, offset + 8)),
                unchecked((int)ReadUInt32(bytes, offset + 12)),
                bounds);
        }

        internal static LottieBakedIrGradient ReadGradient(
            NativeArray<byte> bytes,
            in LottieBakedIrHeader header,
            int gradientIndex)
        {
            if (!bytes.IsCreated)
                throw new InvalidOperationException("Baked Lottie IR storage is not created.");
            if ((uint)gradientIndex >= (uint)header.GradientCount)
                throw new ArgumentOutOfRangeException(nameof(gradientIndex));
            if (bytes.Length < header.TotalLength)
                throw new FormatException("Baked Lottie IR storage is shorter than its validated header.");

            int offset = header.GradientTableOffset +
                         gradientIndex * GradientRecordStride;
            return new LottieBakedIrGradient(
                ReadInt32(bytes, offset),
                ReadInt32(bytes, offset + 4),
                ReadInt32(bytes, offset + 8),
                ReadInt32(bytes, offset + 12),
                new float2(
                    ReadSingle(bytes, offset + 16),
                    ReadSingle(bytes, offset + 20)));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static short ReadInt16(NativeArray<byte> bytes, int offset)
        {
            return unchecked((short)(bytes[offset] | bytes[offset + 1] << 8));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static uint ReadUInt32(NativeArray<byte> bytes, int offset)
        {
            return (uint)bytes[offset] |
                   (uint)bytes[offset + 1] << 8 |
                   (uint)bytes[offset + 2] << 16 |
                   (uint)bytes[offset + 3] << 24;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static int ReadInt32(NativeArray<byte> bytes, int offset)
        {
            return unchecked((int)ReadUInt32(bytes, offset));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static float ReadSingle(NativeArray<byte> bytes, int offset)
        {
            return math.asfloat(ReadUInt32(bytes, offset));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static uint SingleToUInt32(float value)
        {
            return math.asuint(value);
        }

        private static LottieBakedIrFrame ReadFrame(ReadOnlySpan<byte> bytes, int offset)
        {
            var bounds = new Bounds
            {
                center = new Vector3(
                    ReadSingle(bytes, offset + 16),
                    ReadSingle(bytes, offset + 20),
                    ReadSingle(bytes, offset + 24)),
                extents = new Vector3(
                    ReadSingle(bytes, offset + 28),
                    ReadSingle(bytes, offset + 32),
                    ReadSingle(bytes, offset + 36))
            };
            return new LottieBakedIrFrame(
                ReadInt32(bytes, offset),
                ReadInt32(bytes, offset + 4),
                ReadInt32(bytes, offset + 8),
                ReadInt32(bytes, offset + 12),
                bounds);
        }

        private static LottieBakedIrGradient ReadGradient(
            ReadOnlySpan<byte> bytes,
            int offset)
        {
            return new LottieBakedIrGradient(
                ReadInt32(bytes, offset),
                ReadInt32(bytes, offset + 4),
                ReadInt32(bytes, offset + 8),
                ReadInt32(bytes, offset + 12),
                new float2(
                    ReadSingle(bytes, offset + 16),
                    ReadSingle(bytes, offset + 20)));
        }

        private static bool ValidateStops(
            ReadOnlySpan<byte> bytes,
            in LottieBakedIrHeader header,
            int relativeOffset,
            int count,
            int gradientIndex,
            string label,
            out string error)
        {
            if (relativeOffset < 0 || relativeOffset % GradientStopStride != 0)
            {
                error = $"Baked Lottie IR gradient {gradientIndex} has an invalid {label} stop offset.";
                return false;
            }
            long end = header.GradientDataOffset +
                       (long)relativeOffset +
                       (long)count * GradientStopStride;
            if (end > header.TotalLength)
            {
                error = $"Baked Lottie IR gradient {gradientIndex} {label} stops exceed the data section.";
                return false;
            }

            var previousOffset = -1f;
            for (var stopIndex = 0; stopIndex < count; stopIndex++)
            {
                int stopOffset = header.GradientDataOffset + relativeOffset +
                                 stopIndex * GradientStopStride;
                float offset = ReadSingle(bytes, stopOffset);
                if (float.IsNaN(offset) || float.IsInfinity(offset) ||
                    offset < 0f || offset > 1f || offset < previousOffset)
                {
                    error = $"Baked Lottie IR gradient {gradientIndex} contains an invalid or unsorted " +
                            $"{label} stop at {stopIndex}.";
                    return false;
                }
                previousOffset = offset;
            }
            error = string.Empty;
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int ReadInt32(ReadOnlySpan<byte> bytes, int offset)
        {
            return unchecked((int)ReadUInt32(bytes, offset));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static uint ReadUInt32(ReadOnlySpan<byte> bytes, int offset)
        {
            return (uint)bytes[offset] |
                   (uint)bytes[offset + 1] << 8 |
                   (uint)bytes[offset + 2] << 16 |
                   (uint)bytes[offset + 3] << 24;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float ReadSingle(ReadOnlySpan<byte> bytes, int offset)
        {
            return math.asfloat(ReadUInt32(bytes, offset));
        }

        private static bool IsFinite(float2 value)
        {
            return math.all(math.isfinite(value));
        }

        private static bool IsFinite(Vector3 value)
        {
            return !float.IsNaN(value.x) && !float.IsInfinity(value.x) &&
                   !float.IsNaN(value.y) && !float.IsInfinity(value.y) &&
                   !float.IsNaN(value.z) && !float.IsInfinity(value.z);
        }
    }
}
