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
            TotalLength = totalLength;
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
        internal const int CurrentVersion = 2;
        internal const int HeaderSize = 64;
        internal const int PackedVertexStride = 12;
        internal const int FrameRecordStride = 40;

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
                ReadInt32(bytes, 60));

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
                candidate.MaxIndexCount < 0)
            {
                error = "Baked Lottie IR contains a non-positive frame count or a negative maximum count.";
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
                candidate.IndexDataOffset > candidate.TotalLength)
            {
                error = "Baked Lottie IR section offsets overlap, are out of order, or leave an invalid frame table.";
                return false;
            }

            long expectedVertexBytes = 0;
            long expectedIndexBytes = 0;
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
                if (frame.VertexByteOffset != expectedVertexBytes ||
                    frame.IndexByteOffset != expectedIndexBytes)
                {
                    error = $"Baked Lottie IR frame {frameIndex} does not continue its packed data section.";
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

                expectedVertexBytes += (long)frame.VertexCount * PackedVertexStride;
                expectedIndexBytes += (long)frame.IndexCount * sizeof(uint);
                if (candidate.VertexDataOffset + expectedVertexBytes > candidate.IndexDataOffset ||
                    candidate.IndexDataOffset + expectedIndexBytes > candidate.TotalLength)
                {
                    error = $"Baked Lottie IR frame {frameIndex} extends beyond its data section.";
                    return false;
                }

                int absoluteVertexOffset = candidate.VertexDataOffset + frame.VertexByteOffset;
                for (var vertexIndex = 0; vertexIndex < frame.VertexCount; vertexIndex++)
                {
                    int owner = ReadInt32(
                        bytes,
                        absoluteVertexOffset + vertexIndex * PackedVertexStride + 8);
                    if (owner < -1)
                    {
                        error = $"Baked Lottie IR frame {frameIndex} vertex {vertexIndex} contains " +
                                $"invalid layer owner {owner}.";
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

            if (candidate.VertexDataOffset + expectedVertexBytes != candidate.IndexDataOffset ||
                candidate.IndexDataOffset + expectedIndexBytes != candidate.TotalLength)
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

            header = candidate;
            error = string.Empty;
            return true;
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
