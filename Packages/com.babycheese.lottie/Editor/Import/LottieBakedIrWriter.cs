using System;
using System.Collections.Generic;
using UnityEngine;

namespace BabyCheese.Lottie.Editor
{
    internal readonly struct LottieBakedGradientColorStop
    {
        internal float Offset { get; }
        internal Color32 Color { get; }

        internal LottieBakedGradientColorStop(float offset, Color32 color)
        {
            Offset = offset;
            Color = color;
        }
    }

    internal readonly struct LottieBakedGradientOpacityStop
    {
        internal float Offset { get; }
        internal byte Opacity { get; }

        internal LottieBakedGradientOpacityStop(float offset, byte opacity)
        {
            Offset = offset;
            Opacity = opacity;
        }
    }

    internal readonly struct LottieBakedGradient
    {
        internal Vector2 FocalPoint { get; }
        internal LottieBakedGradientColorStop[] ColorStops { get; }
        internal LottieBakedGradientOpacityStop[] OpacityStops { get; }

        internal LottieBakedGradient(
            Vector2 focalPoint,
            LottieBakedGradientColorStop[] colorStops,
            LottieBakedGradientOpacityStop[] opacityStops)
        {
            FocalPoint = focalPoint;
            ColorStops = colorStops;
            OpacityStops = opacityStops;
        }
    }

    internal readonly struct LottieBakedGradientVertex
    {
        internal static readonly LottieBakedGradientVertex None =
            new LottieBakedGradientVertex(Vector2.zero, 0);

        internal Vector2 Coordinate { get; }
        internal int Selector { get; }

        internal LottieBakedGradientVertex(Vector2 coordinate, int selector)
        {
            Coordinate = coordinate;
            Selector = selector;
        }
    }

    internal readonly struct LottieBakedMeshFrame
    {
        internal Vector3[] Vertices { get; }
        internal Color32[] Colors { get; }
        internal int[] LayerOwners { get; }
        internal LottieBakedGradientVertex[] GradientVertices { get; }
        internal LottieBakedGradient[] Gradients { get; }
        internal int[] Indices { get; }
        internal Bounds Bounds { get; }

        internal LottieBakedMeshFrame(
            Vector3[] vertices,
            Color32[] colors,
            int[] indices,
            Bounds bounds)
            : this(
                vertices,
                colors,
                CreateUnowned(vertices),
                CreateSolidGradientVertices(vertices),
                Array.Empty<LottieBakedGradient>(),
                indices,
                bounds)
        {
        }

        internal LottieBakedMeshFrame(
            Vector3[] vertices,
            Color32[] colors,
            int[] layerOwners,
            int[] indices,
            Bounds bounds)
            : this(
                vertices,
                colors,
                layerOwners,
                CreateSolidGradientVertices(vertices),
                Array.Empty<LottieBakedGradient>(),
                indices,
                bounds)
        {
        }

        internal LottieBakedMeshFrame(
            Vector3[] vertices,
            Color32[] colors,
            int[] layerOwners,
            LottieBakedGradientVertex[] gradientVertices,
            LottieBakedGradient[] gradients,
            int[] indices,
            Bounds bounds)
        {
            Vertices = vertices;
            Colors = colors;
            LayerOwners = layerOwners;
            GradientVertices = gradientVertices;
            Gradients = gradients;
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

        private static LottieBakedGradientVertex[] CreateSolidGradientVertices(Vector3[] vertices)
        {
            return vertices == null
                ? null
                : new LottieBakedGradientVertex[vertices.Length];
        }
    }

    internal static class LottieBakedIrWriter
    {
        private const int QuantizedMaximum = short.MaxValue;

        internal static byte[] Write(IReadOnlyList<LottieBakedMeshFrame> frames)
        {
            return Write(frames, Array.Empty<byte>());
        }

        internal static byte[] Write(
            IReadOnlyList<LottieBakedMeshFrame> frames,
            byte[] morphIr)
        {
            if (frames == null)
                throw new ArgumentNullException(nameof(frames));
            if (morphIr == null)
                throw new ArgumentNullException(nameof(morphIr));
            if (frames.Count == 0)
                throw new ArgumentException("Baked Lottie IR requires at least one frame.", nameof(frames));

            List<LottieBakedGradient> gradients = CollectGradients(
                frames,
                out int[][] gradientRemaps,
                out int maximumGradientStopCount,
                out long totalGradientStopCount);
            byte[] remappedMorphIr = RemapMorphGradientSelectors(
                morphIr,
                frames[0].Gradients.Length,
                gradientRemaps[0],
                gradients.Count);

            var maximumVertexCount = 0;
            var maximumIndexCount = 0;
            var hasVertices = false;
            var minimumX = double.PositiveInfinity;
            var minimumY = double.PositiveInfinity;
            var maximumX = double.NegativeInfinity;
            var maximumY = double.NegativeInfinity;

            for (var frameIndex = 0; frameIndex < frames.Count; frameIndex++)
            {
                LottieBakedMeshFrame frame = frames[frameIndex];
                if (frame.Vertices == null || frame.Colors == null ||
                    frame.LayerOwners == null || frame.GradientVertices == null ||
                    frame.Gradients == null || frame.Indices == null)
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
                if (frame.GradientVertices.Length != frame.Vertices.Length)
                {
                    throw new ArgumentException(
                        $"Baked Lottie frame {frameIndex} has {frame.Vertices.Length} vertices but " +
                        $"{frame.GradientVertices.Length} gradient vertices.",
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


                    LottieBakedGradientVertex gradientVertex = frame.GradientVertices[vertexIndex];
                    if (!IsFinite(gradientVertex.Coordinate))
                    {
                        throw new ArgumentException(
                            $"Baked Lottie frame {frameIndex} vertex {vertexIndex} has a non-finite " +
                            "gradient coordinate.",
                            nameof(frames));
                    }
                    if (gradientVertex.Selector == int.MinValue)
                    {
                        throw new ArgumentException(
                            $"Baked Lottie frame {frameIndex} vertex {vertexIndex} has an invalid " +
                            "gradient selector.",
                            nameof(frames));
                    }
                    int localGradientIndex = Math.Abs(gradientVertex.Selector) - 1;
                    if (gradientVertex.Selector != 0 &&
                        (uint)localGradientIndex >= (uint)frame.Gradients.Length)
                    {
                        throw new ArgumentException(
                            $"Baked Lottie frame {frameIndex} vertex {vertexIndex} references gradient " +
                            $"{localGradientIndex}, but the frame contains {frame.Gradients.Length} gradients.",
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
            }

            float centerX = hasVertices ? CheckedFloat((minimumX + maximumX) * 0.5d, "position center X") : 0f;
            float centerY = hasVertices ? CheckedFloat((minimumY + maximumY) * 0.5d, "position center Y") : 0f;
            float extentX = hasVertices ? CheckedFloat((maximumX - minimumX) * 0.5d, "position extent X") : 0f;
            float extentY = hasVertices ? CheckedFloat((maximumY - minimumY) * 0.5d, "position extent Y") : 0f;

            var uniqueVertexBlocks = new List<byte[]>();
            var uniqueVertexOffsets = new List<int>();
            var uniqueIndexBlocks = new List<byte[]>();
            var uniqueIndexOffsets = new List<int>();
            var frameVertexOffsets = new int[frames.Count];
            var frameIndexOffsets = new int[frames.Count];
            long packedVertexByteCount = 0;
            long packedIndexByteCount = 0;
            for (var frameIndex = 0; frameIndex < frames.Count; frameIndex++)
            {
                byte[] vertexBlock = PackVertices(
                    frames[frameIndex],
                    gradientRemaps[frameIndex],
                    centerX,
                    centerY,
                    extentX,
                    extentY);
                frameVertexOffsets[frameIndex] = AddOrFindPackedBlock(
                    uniqueVertexBlocks,
                    uniqueVertexOffsets,
                    vertexBlock,
                    ref packedVertexByteCount,
                    "vertex");

                byte[] indexBlock = PackIndices(frames[frameIndex].Indices);
                frameIndexOffsets[frameIndex] = AddOrFindPackedBlock(
                    uniqueIndexBlocks,
                    uniqueIndexOffsets,
                    indexBlock,
                    ref packedIndexByteCount,
                    "index");
            }

            long frameTableOffset = LottieBakedIr.HeaderSize;
            long vertexDataOffset = frameTableOffset + (long)frames.Count * LottieBakedIr.FrameRecordStride;
            long indexDataOffset = vertexDataOffset + packedVertexByteCount;
            long gradientTableOffset = indexDataOffset + packedIndexByteCount;
            long gradientDataOffset = gradientTableOffset +
                                      gradients.Count * LottieBakedIr.GradientRecordStride;
            long totalLength = gradientDataOffset +
                               totalGradientStopCount * LottieBakedIr.GradientStopStride +
                               remappedMorphIr.Length;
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
            WriteInt32(bytes, 60, (int)gradientTableOffset);
            WriteInt32(bytes, 64, (int)gradientDataOffset);
            WriteInt32(bytes, 68, gradients.Count);
            WriteInt32(bytes, 72, maximumGradientStopCount);
            WriteInt32(bytes, 76, (int)totalLength);

            for (var frameIndex = 0; frameIndex < frames.Count; frameIndex++)
            {
                LottieBakedMeshFrame frame = frames[frameIndex];
                int recordOffset = (int)frameTableOffset + frameIndex * LottieBakedIr.FrameRecordStride;
                WriteInt32(bytes, recordOffset, frameVertexOffsets[frameIndex]);
                WriteInt32(bytes, recordOffset + 4, frame.Vertices.Length);
                WriteInt32(bytes, recordOffset + 8, frameIndexOffsets[frameIndex]);
                WriteInt32(bytes, recordOffset + 12, frame.Indices.Length);
                WriteBounds(bytes, recordOffset + 16, frame.Bounds);
            }

            CopyPackedBlocks(bytes, (int)vertexDataOffset, uniqueVertexBlocks, uniqueVertexOffsets);
            CopyPackedBlocks(bytes, (int)indexDataOffset, uniqueIndexBlocks, uniqueIndexOffsets);

            WriteGradients(
                bytes,
                (int)gradientTableOffset,
                (int)gradientDataOffset,
                gradients);
            if (remappedMorphIr.Length > 0)
            {
                int morphOffset = checked(
                    (int)(gradientDataOffset +
                          totalGradientStopCount * LottieBakedIr.GradientStopStride));
                Buffer.BlockCopy(
                    remappedMorphIr,
                    0,
                    bytes,
                    morphOffset,
                    remappedMorphIr.Length);
            }

            if (!LottieBakedIr.TryReadHeader(bytes, out _, out string error))
                throw new InvalidOperationException($"Baked Lottie IR self-validation failed: {error}");
            return bytes;
        }

        private static byte[] RemapMorphGradientSelectors(
            byte[] source,
            int localGradientCount,
            int[] gradientRemap,
            int globalGradientCount)
        {
            if (source.Length == 0)
                return Array.Empty<byte>();
            if (!LottieMorphIr.TryReadHeader(source, out LottieMorphIrHeader header, out string error))
            {
                throw new ArgumentException(
                    $"Lottie morph IR validation failed before gradient remapping: {error}",
                    nameof(source));
            }
            if (!LottieMorphIr.ValidateGradientSelectors(
                    in header,
                    localGradientCount,
                    out error))
            {
                throw new ArgumentException(error, nameof(source));
            }

            var destination = (byte[])source.Clone();
            RemapMorphGradientSelector(
                destination,
                LottieMorphIr.FillGradientSelectorOffset,
                gradientRemap);
            RemapMorphGradientSelector(
                destination,
                LottieMorphIr.StrokeGradientSelectorOffset,
                gradientRemap);
            if (!LottieMorphIr.TryReadHeader(
                    destination,
                    out LottieMorphIrHeader remappedHeader,
                    out error) ||
                !LottieMorphIr.ValidateGradientSelectors(
                    in remappedHeader,
                    globalGradientCount,
                    out error))
            {
                throw new InvalidOperationException(
                    $"Lottie morph IR validation failed after gradient remapping: {error}");
            }
            return destination;
        }

        private static void RemapMorphGradientSelector(
            byte[] bytes,
            int offset,
            int[] gradientRemap)
        {
            int selector = unchecked((int)ReadUInt32(bytes, offset));
            if (selector == 0)
                return;
            int localIndex = Math.Abs(selector) - 1;
            int globalSelector = checked(gradientRemap[localIndex] + 1);
            WriteInt32(bytes, offset, selector < 0 ? -globalSelector : globalSelector);
        }

        private static byte[] PackVertices(
            in LottieBakedMeshFrame frame,
            int[] gradientRemap,
            float centerX,
            float centerY,
            float extentX,
            float extentY)
        {
            var block = new byte[checked(frame.Vertices.Length * LottieBakedIr.PackedVertexStride)];
            var offset = 0;
            for (var vertexIndex = 0; vertexIndex < frame.Vertices.Length; vertexIndex++)
            {
                Vector3 vertex = frame.Vertices[vertexIndex];
                Color32 color = frame.Colors[vertexIndex];
                WriteInt16(block, offset, Quantize(vertex.x, centerX, extentX));
                WriteInt16(block, offset + 2, Quantize(vertex.y, centerY, extentY));
                block[offset + 4] = color.r;
                block[offset + 5] = color.g;
                block[offset + 6] = color.b;
                block[offset + 7] = color.a;
                WriteInt32(block, offset + 8, frame.LayerOwners[vertexIndex]);
                LottieBakedGradientVertex gradientVertex = frame.GradientVertices[vertexIndex];
                WriteSingle(block, offset + 12, gradientVertex.Coordinate.x);
                WriteSingle(block, offset + 16, gradientVertex.Coordinate.y);
                WriteInt32(
                    block,
                    offset + 20,
                    RemapGradientSelector(gradientVertex.Selector, gradientRemap));
                offset += LottieBakedIr.PackedVertexStride;
            }
            return block;
        }

        private static byte[] PackIndices(int[] indices)
        {
            var block = new byte[checked(indices.Length * sizeof(uint))];
            for (var index = 0; index < indices.Length; index++)
                WriteUInt32(block, index * sizeof(uint), (uint)indices[index]);
            return block;
        }

        private static int AddOrFindPackedBlock(
            List<byte[]> blocks,
            List<int> offsets,
            byte[] candidate,
            ref long packedByteCount,
            string label)
        {
            for (var blockIndex = 0; blockIndex < blocks.Count; blockIndex++)
            {
                if (BlocksEqual(blocks[blockIndex], candidate))
                    return offsets[blockIndex];
            }

            if (packedByteCount > int.MaxValue)
                throw new ArgumentException($"Baked Lottie {label} data exceeds Unity's byte-array size limit.");
            int offset = (int)packedByteCount;
            packedByteCount += candidate.Length;
            if (packedByteCount > int.MaxValue)
                throw new ArgumentException($"Baked Lottie {label} data exceeds Unity's byte-array size limit.");
            blocks.Add(candidate);
            offsets.Add(offset);
            return offset;
        }

        private static bool BlocksEqual(byte[] first, byte[] second)
        {
            if (first.Length != second.Length)
                return false;
            for (var index = 0; index < first.Length; index++)
            {
                if (first[index] != second[index])
                    return false;
            }
            return true;
        }

        private static void CopyPackedBlocks(
            byte[] destination,
            int destinationOffset,
            List<byte[]> blocks,
            List<int> offsets)
        {
            for (var blockIndex = 0; blockIndex < blocks.Count; blockIndex++)
            {
                byte[] block = blocks[blockIndex];
                Buffer.BlockCopy(
                    block,
                    0,
                    destination,
                    destinationOffset + offsets[blockIndex],
                    block.Length);
            }
        }

        private static List<LottieBakedGradient> CollectGradients(
            IReadOnlyList<LottieBakedMeshFrame> frames,
            out int[][] remaps,
            out int maximumStopCount,
            out long totalStopCount)
        {
            var gradients = new List<LottieBakedGradient>();
            remaps = new int[frames.Count][];
            maximumStopCount = 0;
            totalStopCount = 0;
            for (var frameIndex = 0; frameIndex < frames.Count; frameIndex++)
            {
                LottieBakedGradient[] frameGradients = frames[frameIndex].Gradients;
                if (frameGradients == null)
                {
                    throw new ArgumentException(
                        $"Baked Lottie frame {frameIndex} contains a null gradient array.",
                        nameof(frames));
                }

                var frameRemap = new int[frameGradients.Length];
                for (var localIndex = 0; localIndex < frameGradients.Length; localIndex++)
                {
                    LottieBakedGradient gradient = frameGradients[localIndex];
                    ValidateGradient(gradient, frameIndex, localIndex);
                    int globalIndex = FindGradient(gradients, gradient);
                    if (globalIndex < 0)
                    {
                        if (gradients.Count >= LottieBakedIr.MaximumGradientCount)
                        {
                            throw new ArgumentException(
                                $"Baked Lottie IR contains more than " +
                                $"{LottieBakedIr.MaximumGradientCount} unique gradients.",
                                nameof(frames));
                        }
                        globalIndex = gradients.Count;
                        gradients.Add(gradient);
                        maximumStopCount = Math.Max(
                            maximumStopCount,
                            Math.Max(gradient.ColorStops.Length, gradient.OpacityStops.Length));
                        totalStopCount += gradient.ColorStops.Length + gradient.OpacityStops.Length;
                    }
                    frameRemap[localIndex] = globalIndex;
                }
                remaps[frameIndex] = frameRemap;
            }
            return gradients;
        }

        private static void ValidateGradient(
            in LottieBakedGradient gradient,
            int frameIndex,
            int gradientIndex)
        {
            if (!IsFinite(gradient.FocalPoint))
            {
                throw new ArgumentException(
                    $"Baked Lottie frame {frameIndex} gradient {gradientIndex} has a non-finite focal point.");
            }
            if (gradient.ColorStops == null || gradient.OpacityStops == null)
            {
                throw new ArgumentException(
                    $"Baked Lottie frame {frameIndex} gradient {gradientIndex} contains a null stop array.");
            }
            if (gradient.ColorStops.Length <= 0 ||
                gradient.ColorStops.Length > LottieBakedIr.MaximumGradientStops ||
                gradient.OpacityStops.Length <= 0 ||
                gradient.OpacityStops.Length > LottieBakedIr.MaximumGradientStops)
            {
                throw new ArgumentException(
                    $"Baked Lottie frame {frameIndex} gradient {gradientIndex} must contain between 1 and " +
                    $"{LottieBakedIr.MaximumGradientStops} color and opacity stops.");
            }

            float previousOffset = -1f;
            for (var stopIndex = 0; stopIndex < gradient.ColorStops.Length; stopIndex++)
            {
                float offset = gradient.ColorStops[stopIndex].Offset;
                if (!IsFinite(offset) || offset < 0f || offset > 1f || offset < previousOffset)
                {
                    throw new ArgumentException(
                        $"Baked Lottie frame {frameIndex} gradient {gradientIndex} contains an invalid or " +
                        $"unsorted color stop at {stopIndex}.");
                }
                previousOffset = offset;
            }

            previousOffset = -1f;
            for (var stopIndex = 0; stopIndex < gradient.OpacityStops.Length; stopIndex++)
            {
                float offset = gradient.OpacityStops[stopIndex].Offset;
                if (!IsFinite(offset) || offset < 0f || offset > 1f || offset < previousOffset)
                {
                    throw new ArgumentException(
                        $"Baked Lottie frame {frameIndex} gradient {gradientIndex} contains an invalid or " +
                        $"unsorted opacity stop at {stopIndex}.");
                }
                previousOffset = offset;
            }
        }

        private static int FindGradient(
            List<LottieBakedGradient> gradients,
            in LottieBakedGradient candidate)
        {
            for (var index = 0; index < gradients.Count; index++)
            {
                if (GradientEquals(gradients[index], candidate))
                    return index;
            }
            return -1;
        }

        private static bool GradientEquals(
            in LottieBakedGradient first,
            in LottieBakedGradient second)
        {
            if (LottieBakedIr.SingleToUInt32(first.FocalPoint.x) !=
                    LottieBakedIr.SingleToUInt32(second.FocalPoint.x) ||
                LottieBakedIr.SingleToUInt32(first.FocalPoint.y) !=
                    LottieBakedIr.SingleToUInt32(second.FocalPoint.y) ||
                first.ColorStops.Length != second.ColorStops.Length ||
                first.OpacityStops.Length != second.OpacityStops.Length)
            {
                return false;
            }
            for (var index = 0; index < first.ColorStops.Length; index++)
            {
                LottieBakedGradientColorStop left = first.ColorStops[index];
                LottieBakedGradientColorStop right = second.ColorStops[index];
                if (LottieBakedIr.SingleToUInt32(left.Offset) !=
                        LottieBakedIr.SingleToUInt32(right.Offset) ||
                    !left.Color.Equals(right.Color))
                {
                    return false;
                }
            }
            for (var index = 0; index < first.OpacityStops.Length; index++)
            {
                LottieBakedGradientOpacityStop left = first.OpacityStops[index];
                LottieBakedGradientOpacityStop right = second.OpacityStops[index];
                if (LottieBakedIr.SingleToUInt32(left.Offset) !=
                        LottieBakedIr.SingleToUInt32(right.Offset) ||
                    left.Opacity != right.Opacity)
                {
                    return false;
                }
            }
            return true;
        }

        private static int RemapGradientSelector(int selector, int[] remap)
        {
            if (selector == 0)
                return 0;
            int localIndex = Math.Abs(selector) - 1;
            int globalSelector = checked(remap[localIndex] + 1);
            return selector < 0 ? -globalSelector : globalSelector;
        }

        private static void WriteGradients(
            byte[] bytes,
            int tableOffset,
            int dataOffset,
            List<LottieBakedGradient> gradients)
        {
            var relativeStopOffset = 0;
            for (var gradientIndex = 0; gradientIndex < gradients.Count; gradientIndex++)
            {
                LottieBakedGradient gradient = gradients[gradientIndex];
                int recordOffset = tableOffset +
                                   gradientIndex * LottieBakedIr.GradientRecordStride;
                WriteInt32(bytes, recordOffset, relativeStopOffset);
                WriteInt32(bytes, recordOffset + 4, gradient.ColorStops.Length);
                int opacityStopOffset = relativeStopOffset +
                                        gradient.ColorStops.Length * LottieBakedIr.GradientStopStride;
                WriteInt32(bytes, recordOffset + 8, opacityStopOffset);
                WriteInt32(bytes, recordOffset + 12, gradient.OpacityStops.Length);
                WriteSingle(bytes, recordOffset + 16, gradient.FocalPoint.x);
                WriteSingle(bytes, recordOffset + 20, gradient.FocalPoint.y);

                for (var stopIndex = 0; stopIndex < gradient.ColorStops.Length; stopIndex++)
                {
                    LottieBakedGradientColorStop stop = gradient.ColorStops[stopIndex];
                    int stopOffset = dataOffset + relativeStopOffset;
                    WriteSingle(bytes, stopOffset, stop.Offset);
                    bytes[stopOffset + 4] = stop.Color.r;
                    bytes[stopOffset + 5] = stop.Color.g;
                    bytes[stopOffset + 6] = stop.Color.b;
                    bytes[stopOffset + 7] = stop.Color.a;
                    relativeStopOffset += LottieBakedIr.GradientStopStride;
                }
                for (var stopIndex = 0; stopIndex < gradient.OpacityStops.Length; stopIndex++)
                {
                    LottieBakedGradientOpacityStop stop = gradient.OpacityStops[stopIndex];
                    int stopOffset = dataOffset + relativeStopOffset;
                    WriteSingle(bytes, stopOffset, stop.Offset);
                    bytes[stopOffset + 4] = stop.Opacity;
                    relativeStopOffset += LottieBakedIr.GradientStopStride;
                }
            }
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

        private static bool IsFinite(Vector2 value)
        {
            return IsFinite(value.x) && IsFinite(value.y);
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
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

        private static uint ReadUInt32(byte[] bytes, int offset)
        {
            return (uint)bytes[offset] |
                   (uint)bytes[offset + 1] << 8 |
                   (uint)bytes[offset + 2] << 16 |
                   (uint)bytes[offset + 3] << 24;
        }
    }
}
