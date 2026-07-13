using System;
using System.Collections.Generic;
using UnityEngine;

namespace BabyCheese.Lottie.Editor
{
    internal readonly struct LottieBakedMeshFrame
    {
        internal Vector3[] Vertices { get; }
        internal Color32[] Colors { get; }
        internal int[] LayerOwners { get; }
        internal int[] Indices { get; }
        internal Bounds Bounds { get; }

        internal LottieBakedMeshFrame(
            Vector3[] vertices,
            Color32[] colors,
            int[] indices,
            Bounds bounds)
            : this(vertices, colors, CreateUnowned(vertices), indices, bounds)
        {
        }

        internal LottieBakedMeshFrame(
            Vector3[] vertices,
            Color32[] colors,
            int[] layerOwners,
            int[] indices,
            Bounds bounds)
        {
            Vertices = vertices;
            Colors = colors;
            LayerOwners = layerOwners;
            Indices = indices;
            Bounds = bounds;
        }

        private static int[] CreateUnowned(Vector3[] vertices)
        {
            if (vertices == null)
                return null;
            var owners = new int[vertices.Length];
            for (var index = 0; index < owners.Length; index++)
                owners[index] = -1;
            return owners;
        }
    }

    internal static class LottieBakedIrWriter
    {
        private const int QuantizedMaximum = short.MaxValue;

        internal static byte[] Write(IReadOnlyList<LottieBakedMeshFrame> frames)
        {
            if (frames == null)
                throw new ArgumentNullException(nameof(frames));
            if (frames.Count == 0)
                throw new ArgumentException("Baked Lottie IR requires at least one frame.", nameof(frames));

            var maximumVertexCount = 0;
            var maximumIndexCount = 0;
            long totalVertexCount = 0;
            long totalIndexCount = 0;
            var hasVertices = false;
            var minimumX = double.PositiveInfinity;
            var minimumY = double.PositiveInfinity;
            var maximumX = double.NegativeInfinity;
            var maximumY = double.NegativeInfinity;

            for (var frameIndex = 0; frameIndex < frames.Count; frameIndex++)
            {
                LottieBakedMeshFrame frame = frames[frameIndex];
                if (frame.Vertices == null || frame.Colors == null ||
                    frame.LayerOwners == null || frame.Indices == null)
                {
                    throw new ArgumentException(
                        $"Baked Lottie frame {frameIndex} contains a null array.",
                        nameof(frames));
                }
                if (frame.Colors.Length != frame.Vertices.Length)
                {
                    throw new ArgumentException(
                        $"Baked Lottie frame {frameIndex} has {frame.Vertices.Length} vertices but " +
                        $"{frame.Colors.Length} colors.",
                        nameof(frames));
                }
                if (frame.LayerOwners.Length != frame.Vertices.Length)
                {
                    throw new ArgumentException(
                        $"Baked Lottie frame {frameIndex} has {frame.Vertices.Length} vertices but " +
                        $"{frame.LayerOwners.Length} layer owners.",
                        nameof(frames));
                }
                ValidateBounds(frame.Bounds, frameIndex);

                for (var vertexIndex = 0; vertexIndex < frame.Vertices.Length; vertexIndex++)
                {
                    Vector3 vertex = frame.Vertices[vertexIndex];
                    if (!IsFinite(vertex) || vertex.z != 0f)
                    {
                        throw new ArgumentException(
                            $"Baked Lottie frame {frameIndex} vertex {vertexIndex} is not finite 2D data.",
                            nameof(frames));
                    }

                    hasVertices = true;
                    minimumX = Math.Min(minimumX, vertex.x);
                    minimumY = Math.Min(minimumY, vertex.y);
                    maximumX = Math.Max(maximumX, vertex.x);
                    maximumY = Math.Max(maximumY, vertex.y);
                    if (frame.LayerOwners[vertexIndex] < -1)
                    {
                        throw new ArgumentException(
                            $"Baked Lottie frame {frameIndex} vertex {vertexIndex} has invalid layer owner " +
                            $"{frame.LayerOwners[vertexIndex]}.",
                            nameof(frames));
                    }
                }

                for (var index = 0; index < frame.Indices.Length; index++)
                {
                    if ((uint)frame.Indices[index] >= (uint)frame.Vertices.Length)
                    {
                        throw new ArgumentException(
                            $"Baked Lottie frame {frameIndex} index {index} references vertex " +
                            $"{frame.Indices[index]}, but the frame contains {frame.Vertices.Length} vertices.",
                            nameof(frames));
                    }
                }

                maximumVertexCount = Math.Max(maximumVertexCount, frame.Vertices.Length);
                maximumIndexCount = Math.Max(maximumIndexCount, frame.Indices.Length);
                totalVertexCount += frame.Vertices.Length;
                totalIndexCount += frame.Indices.Length;
            }

            float centerX = hasVertices ? CheckedFloat((minimumX + maximumX) * 0.5d, "position center X") : 0f;
            float centerY = hasVertices ? CheckedFloat((minimumY + maximumY) * 0.5d, "position center Y") : 0f;
            float extentX = hasVertices ? CheckedFloat((maximumX - minimumX) * 0.5d, "position extent X") : 0f;
            float extentY = hasVertices ? CheckedFloat((maximumY - minimumY) * 0.5d, "position extent Y") : 0f;

            long frameTableOffset = LottieBakedIr.HeaderSize;
            long vertexDataOffset = frameTableOffset + (long)frames.Count * LottieBakedIr.FrameRecordStride;
            long indexDataOffset = vertexDataOffset + totalVertexCount * LottieBakedIr.PackedVertexStride;
            long totalLength = indexDataOffset + totalIndexCount * sizeof(uint);
            if (totalLength > int.MaxValue)
                throw new ArgumentException("Baked Lottie IR exceeds Unity's byte-array size limit.", nameof(frames));

            var bytes = new byte[(int)totalLength];
            WriteUInt32(bytes, 0, LottieBakedIr.Magic);
            WriteInt32(bytes, 4, LottieBakedIr.CurrentVersion);
            WriteInt32(bytes, 8, LottieBakedIr.HeaderSize);
            WriteInt32(bytes, 12, frames.Count);
            WriteInt32(bytes, 16, maximumVertexCount);
            WriteInt32(bytes, 20, maximumIndexCount);
            WriteInt32(bytes, 24, (int)frameTableOffset);
            WriteInt32(bytes, 28, (int)vertexDataOffset);
            WriteInt32(bytes, 32, (int)indexDataOffset);
            WriteSingle(bytes, 36, centerX);
            WriteSingle(bytes, 40, centerY);
            WriteSingle(bytes, 44, extentX);
            WriteSingle(bytes, 48, extentY);
            WriteInt32(bytes, 52, LottieBakedIr.PackedVertexStride);
            WriteInt32(bytes, 56, LottieBakedIr.FrameRecordStride);
            WriteInt32(bytes, 60, (int)totalLength);

            var relativeVertexOffset = 0;
            var relativeIndexOffset = 0;
            for (var frameIndex = 0; frameIndex < frames.Count; frameIndex++)
            {
                LottieBakedMeshFrame frame = frames[frameIndex];
                int recordOffset = (int)frameTableOffset + frameIndex * LottieBakedIr.FrameRecordStride;
                WriteInt32(bytes, recordOffset, relativeVertexOffset);
                WriteInt32(bytes, recordOffset + 4, frame.Vertices.Length);
                WriteInt32(bytes, recordOffset + 8, relativeIndexOffset);
                WriteInt32(bytes, recordOffset + 12, frame.Indices.Length);
                WriteBounds(bytes, recordOffset + 16, frame.Bounds);

                int vertexOffset = (int)vertexDataOffset + relativeVertexOffset;
                for (var vertexIndex = 0; vertexIndex < frame.Vertices.Length; vertexIndex++)
                {
                    Vector3 vertex = frame.Vertices[vertexIndex];
                    Color32 color = frame.Colors[vertexIndex];
                    WriteInt16(bytes, vertexOffset, Quantize(vertex.x, centerX, extentX));
                    WriteInt16(bytes, vertexOffset + 2, Quantize(vertex.y, centerY, extentY));
                    bytes[vertexOffset + 4] = color.r;
                    bytes[vertexOffset + 5] = color.g;
                    bytes[vertexOffset + 6] = color.b;
                    bytes[vertexOffset + 7] = color.a;
                    WriteInt32(bytes, vertexOffset + 8, frame.LayerOwners[vertexIndex]);
                    vertexOffset += LottieBakedIr.PackedVertexStride;
                }

                int indexOffset = (int)indexDataOffset + relativeIndexOffset;
                for (var index = 0; index < frame.Indices.Length; index++)
                    WriteUInt32(bytes, indexOffset + index * sizeof(uint), (uint)frame.Indices[index]);

                relativeVertexOffset += frame.Vertices.Length * LottieBakedIr.PackedVertexStride;
                relativeIndexOffset += frame.Indices.Length * sizeof(uint);
            }

            if (!LottieBakedIr.TryReadHeader(bytes, out _, out string error))
                throw new InvalidOperationException($"Baked Lottie IR self-validation failed: {error}");
            return bytes;
        }

        private static void ValidateBounds(Bounds bounds, int frameIndex)
        {
            Vector3 center = bounds.center;
            Vector3 extents = bounds.extents;
            if (!IsFinite(center) || !IsFinite(extents) ||
                extents.x < 0f || extents.y < 0f || extents.z < 0f ||
                center.z != 0f || extents.z != 0f)
            {
                throw new ArgumentException($"Baked Lottie frame {frameIndex} contains invalid 2D bounds.");
            }
        }

        private static short Quantize(float value, float center, float extent)
        {
            if (extent == 0f)
                return 0;
            double normalized = (value - (double)center) / extent;
            normalized = Math.Max(-1d, Math.Min(1d, normalized));
            return checked((short)Math.Round(
                normalized * QuantizedMaximum,
                MidpointRounding.AwayFromZero));
        }

        private static float CheckedFloat(double value, string label)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) ||
                value < -float.MaxValue || value > float.MaxValue)
            {
                throw new ArgumentException($"Baked Lottie {label} is outside the finite float range.");
            }
            return (float)value;
        }

        private static bool IsFinite(Vector3 value)
        {
            return !float.IsNaN(value.x) && !float.IsInfinity(value.x) &&
                   !float.IsNaN(value.y) && !float.IsInfinity(value.y) &&
                   !float.IsNaN(value.z) && !float.IsInfinity(value.z);
        }

        private static void WriteBounds(byte[] bytes, int offset, Bounds bounds)
        {
            Vector3 center = bounds.center;
            Vector3 extents = bounds.extents;
            WriteSingle(bytes, offset, center.x);
            WriteSingle(bytes, offset + 4, center.y);
            WriteSingle(bytes, offset + 8, center.z);
            WriteSingle(bytes, offset + 12, extents.x);
            WriteSingle(bytes, offset + 16, extents.y);
            WriteSingle(bytes, offset + 20, extents.z);
        }

        private static void WriteInt16(byte[] bytes, int offset, short value)
        {
            ushort bits = unchecked((ushort)value);
            bytes[offset] = (byte)bits;
            bytes[offset + 1] = (byte)(bits >> 8);
        }

        private static void WriteInt32(byte[] bytes, int offset, int value)
        {
            WriteUInt32(bytes, offset, unchecked((uint)value));
        }

        private static void WriteSingle(byte[] bytes, int offset, float value)
        {
            WriteUInt32(bytes, offset, LottieBakedIr.SingleToUInt32(value));
        }

        private static void WriteUInt32(byte[] bytes, int offset, uint value)
        {
            bytes[offset] = (byte)value;
            bytes[offset + 1] = (byte)(value >> 8);
            bytes[offset + 2] = (byte)(value >> 16);
            bytes[offset + 3] = (byte)(value >> 24);
        }
    }
}
