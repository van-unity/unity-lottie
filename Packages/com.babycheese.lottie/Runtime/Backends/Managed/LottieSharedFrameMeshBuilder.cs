using System;
using System.Runtime.InteropServices;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace BabyCheese.Lottie
{
    internal static class LottieSharedFrameMeshBuilder
    {
        private const int SharedVertexStride = 36;

        private static readonly VertexAttributeDescriptor[] VertexLayout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 1),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.Float32, 1),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord3, VertexAttributeFormat.Float32, 2),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord4, VertexAttributeFormat.Float32, 1)
        };

        internal static Mesh Build(
            NativeArray<byte> bytes,
            in LottieBakedIrHeader header,
            string name)
        {
            return Build(bytes, in header, name, 0);
        }

        internal static Mesh Build(
            NativeArray<byte> bytes,
            in LottieBakedIrHeader header,
            string name,
            ushort renderDrivenEligibility)
        {
            ValidateHeader(bytes, in header);
            if (UnsafeUtility.SizeOf<SharedFrameVertex>() != SharedVertexStride)
            {
                throw new InvalidOperationException(
                    $"Shared Lottie vertex layout is {UnsafeUtility.SizeOf<SharedFrameVertex>()} bytes; " +
                    $"the GPU declaration requires {SharedVertexStride}.");
            }

            NativeArray<FrameRange> ranges = default;
            NativeArray<int> vertexRemap = default;
            NativeArray<SharedFrameVertex> vertices = default;
            NativeArray<uint> indices = default;
            try
            {
                ranges = new NativeArray<FrameRange>(
                    header.FrameCount,
                    Allocator.TempJob,
                    NativeArrayOptions.UninitializedMemory);
                BuildValidatedRanges(
                    bytes,
                    in header,
                    ranges,
                    out int totalSourceVertexCount);
                vertexRemap = new NativeArray<int>(
                    totalSourceVertexCount,
                    Allocator.TempJob,
                    NativeArrayOptions.UninitializedMemory);
                BuildSelectedRanges(
                    bytes,
                    ranges,
                    vertexRemap,
                    renderDrivenEligibility,
                    out int totalVertexCount,
                    out int totalIndexCount);

                vertices = new NativeArray<SharedFrameVertex>(
                    totalVertexCount,
                    Allocator.TempJob,
                    NativeArrayOptions.UninitializedMemory);
                indices = new NativeArray<uint>(
                    totalIndexCount,
                    Allocator.TempJob,
                    NativeArrayOptions.UninitializedMemory);

                var decode = new DecodeAllFramesJob
                {
                    Source = bytes,
                    Ranges = ranges,
                    VertexRemap = vertexRemap,
                    Vertices = vertices,
                    Indices = indices,
                    PositionCenter = header.PositionCenter,
                    PositionExtent = header.PositionExtent
                };
                decode.Schedule(header.FrameCount, 1).Complete();

                return CreateUploadedMesh(
                    vertices,
                    indices,
                    totalVertexCount,
                    totalIndexCount,
                    in header,
                    name);
            }
            finally
            {
                if (indices.IsCreated)
                    indices.Dispose();
                if (vertices.IsCreated)
                    vertices.Dispose();
                if (vertexRemap.IsCreated)
                    vertexRemap.Dispose();
                if (ranges.IsCreated)
                    ranges.Dispose();
            }
        }

        private static void ValidateHeader(
            NativeArray<byte> bytes,
            in LottieBakedIrHeader header)
        {
            if (!bytes.IsCreated)
                throw new ArgumentException("Baked Lottie IR storage is not created.", nameof(bytes));
            if (header.Magic != LottieBakedIr.Magic ||
                header.Version != LottieBakedIr.CurrentVersion ||
                header.HeaderSize != LottieBakedIr.HeaderSize ||
                header.PackedVertexStride != LottieBakedIr.PackedVertexStride ||
                header.FrameRecordStride != LottieBakedIr.FrameRecordStride)
            {
                throw new FormatException("Baked Lottie IR header constants do not match the runtime format.");
            }
            if (header.FrameCount <= 0 ||
                header.MaxVertexCount < 0 ||
                header.MaxIndexCount < 0 ||
                header.GradientCount < 0 ||
                header.GradientCount > LottieBakedIr.MaximumGradientCount ||
                header.MaximumGradientStopCount < 0 ||
                header.MaximumGradientStopCount > LottieBakedIr.MaximumGradientStops)
            {
                throw new FormatException("Baked Lottie IR contains invalid frame or maximum counts.");
            }
            if (header.TotalLength != bytes.Length)
            {
                throw new FormatException(
                    $"Baked Lottie IR storage is {bytes.Length} bytes, but the header declares " +
                    $"{header.TotalLength}.");
            }
            if (!math.all(math.isfinite(header.PositionCenter)) ||
                !math.all(math.isfinite(header.PositionExtent)) ||
                math.any(header.PositionExtent < 0f))
            {
                throw new FormatException("Baked Lottie IR contains invalid global position bounds.");
            }

            long frameTableEnd = header.FrameTableOffset +
                                 (long)header.FrameCount * header.FrameRecordStride;
            if (header.FrameTableOffset != LottieBakedIr.HeaderSize ||
                frameTableEnd != header.VertexDataOffset ||
                header.VertexDataOffset < header.FrameTableOffset ||
                header.IndexDataOffset < header.VertexDataOffset ||
                header.GradientTableOffset < header.IndexDataOffset ||
                header.GradientDataOffset < header.GradientTableOffset ||
                header.GradientDataOffset > header.TotalLength ||
                header.IndexDataOffset % sizeof(uint) != 0 ||
                header.GradientTableOffset % sizeof(uint) != 0 ||
                header.GradientDataOffset != header.GradientTableOffset +
                    (long)header.GradientCount * LottieBakedIr.GradientRecordStride)
            {
                throw new FormatException("Baked Lottie IR section offsets are invalid or misaligned.");
            }
        }

        private static void BuildValidatedRanges(
            NativeArray<byte> bytes,
            in LottieBakedIrHeader header,
            NativeArray<FrameRange> ranges,
            out int totalSourceVertexCount)
        {
            totalSourceVertexCount = 0;
            long nextVertexByteOffset = 0;
            long nextIndexByteOffset = 0;
            var maximumVertexCount = 0;
            var maximumIndexCount = 0;

            for (int frameIndex = 0; frameIndex < header.FrameCount; frameIndex++)
            {
                LottieBakedIrFrame frame = LottieBakedIr.ReadFrame(bytes, in header, frameIndex);
                ValidateFrame(
                    bytes,
                    in header,
                    frame,
                    frameIndex);
                ValidateCanonicalRange(
                    ranges,
                    frameIndex,
                    frame.VertexByteOffset,
                    frame.VertexCount,
                    header.PackedVertexStride,
                    true,
                    ref nextVertexByteOffset);
                ValidateCanonicalRange(
                    ranges,
                    frameIndex,
                    frame.IndexByteOffset,
                    frame.IndexCount,
                    sizeof(uint),
                    false,
                    ref nextIndexByteOffset);

                int sourceVertexSequenceStart = totalSourceVertexCount;
                totalSourceVertexCount = CheckedAggregateCount(
                    totalSourceVertexCount,
                    frame.VertexCount,
                    "source vertex",
                    frameIndex);

                ranges[frameIndex] = new FrameRange
                {
                    VertexSourceOffset = header.VertexDataOffset + frame.VertexByteOffset,
                    SourceVertexCount = frame.VertexCount,
                    IndexSourceOffset = header.IndexDataOffset + frame.IndexByteOffset,
                    SourceIndexCount = frame.IndexCount,
                    SourceVertexSequenceStart = sourceVertexSequenceStart
                };

                maximumVertexCount = math.max(maximumVertexCount, frame.VertexCount);
                maximumIndexCount = math.max(maximumIndexCount, frame.IndexCount);
            }

            if (header.VertexDataOffset + nextVertexByteOffset != header.IndexDataOffset ||
                header.IndexDataOffset + nextIndexByteOffset != header.GradientTableOffset)
            {
                throw new FormatException("Baked Lottie IR frame ranges do not exactly cover their data sections.");
            }
            if (maximumVertexCount != header.MaxVertexCount ||
                maximumIndexCount != header.MaxIndexCount)
            {
                throw new FormatException("Baked Lottie IR frame ranges do not match the declared maximum counts.");
            }
        }

        private static void ValidateCanonicalRange(
            NativeArray<FrameRange> ranges,
            int frameIndex,
            int byteOffset,
            int elementCount,
            int elementStride,
            bool vertexRange,
            ref long nextByteOffset)
        {
            long end = byteOffset + (long)elementCount * elementStride;
            string label = vertexRange ? "vertex" : "index";
            if (byteOffset == nextByteOffset)
            {
                nextByteOffset = end;
                return;
            }
            if (byteOffset > nextByteOffset)
            {
                throw new FormatException(
                    $"Baked Lottie IR frame {frameIndex} leaves a gap in its packed {label} data.");
            }

            for (var previousFrameIndex = 0;
                 previousFrameIndex < frameIndex;
                 previousFrameIndex++)
            {
                FrameRange previous = ranges[previousFrameIndex];
                int previousAbsoluteOffset = vertexRange
                    ? previous.VertexSourceOffset
                    : previous.IndexSourceOffset;
                int firstAbsoluteOffset = vertexRange
                    ? ranges[0].VertexSourceOffset
                    : ranges[0].IndexSourceOffset;
                int previousOffset = previousAbsoluteOffset - firstAbsoluteOffset;
                int previousCount = vertexRange
                    ? previous.SourceVertexCount
                    : previous.SourceIndexCount;
                if (previousOffset == byteOffset && previousCount == elementCount)
                    return;
            }

            throw new FormatException(
                $"Baked Lottie IR frame {frameIndex} has a non-canonical overlapping {label} range.");
        }

        private static void BuildSelectedRanges(
            NativeArray<byte> bytes,
            NativeArray<FrameRange> ranges,
            NativeArray<int> vertexRemap,
            ushort renderDrivenEligibility,
            out int totalVertexCount,
            out int totalIndexCount)
        {
            totalVertexCount = 0;
            totalIndexCount = 0;
            for (var frameIndex = 0; frameIndex < ranges.Length; frameIndex++)
            {
                FrameRange range = ranges[frameIndex];
                int selectedVertexCount = 0;
                for (var vertexIndex = 0;
                     vertexIndex < range.SourceVertexCount;
                     vertexIndex++)
                {
                    int sourceOffset = range.VertexSourceOffset +
                                       vertexIndex * LottieBakedIr.PackedVertexStride;
                    int owner = LottieBakedIr.ReadInt32(bytes, sourceOffset + 8);
                    bool selected = frameIndex == 0 ||
                                    !IsRenderDrivenOwner(owner, renderDrivenEligibility);
                    vertexRemap[range.SourceVertexSequenceStart + vertexIndex] =
                        selected ? selectedVertexCount++ : -1;
                }

                int selectedIndexCount = 0;
                for (var index = 0; index < range.SourceIndexCount; index += 3)
                {
                    int first = checked((int)LottieBakedIr.ReadUInt32(
                        bytes,
                        range.IndexSourceOffset + index * sizeof(uint)));
                    int second = checked((int)LottieBakedIr.ReadUInt32(
                        bytes,
                        range.IndexSourceOffset + (index + 1) * sizeof(uint)));
                    int third = checked((int)LottieBakedIr.ReadUInt32(
                        bytes,
                        range.IndexSourceOffset + (index + 2) * sizeof(uint)));
                    bool firstSelected = vertexRemap[
                        range.SourceVertexSequenceStart + first] >= 0;
                    bool secondSelected = vertexRemap[
                        range.SourceVertexSequenceStart + second] >= 0;
                    bool thirdSelected = vertexRemap[
                        range.SourceVertexSequenceStart + third] >= 0;
                    if (firstSelected != secondSelected || firstSelected != thirdSelected)
                    {
                        throw new InvalidOperationException(
                            $"Render-driven eligibility crosses a triangle in baked frame {frameIndex}.");
                    }
                    if (firstSelected)
                        selectedIndexCount += 3;
                }

                range.DestinationVertexStart = totalVertexCount;
                range.DestinationVertexCount = selectedVertexCount;
                range.DestinationIndexStart = totalIndexCount;
                range.DestinationIndexCount = selectedIndexCount;
                ranges[frameIndex] = range;
                totalVertexCount = CheckedAggregateCount(
                    totalVertexCount,
                    selectedVertexCount,
                    "selected vertex",
                    frameIndex);
                totalIndexCount = CheckedAggregateCount(
                    totalIndexCount,
                    selectedIndexCount,
                    "selected index",
                    frameIndex);
            }
        }

        private static bool IsRenderDrivenOwner(int owner, ushort eligibility)
        {
            return (uint)owner < 16u && (eligibility & 1 << owner) != 0;
        }

        private static void ValidateFrame(
            NativeArray<byte> bytes,
            in LottieBakedIrHeader header,
            LottieBakedIrFrame frame,
            int frameIndex)
        {
            if (frame.VertexByteOffset < 0 || frame.VertexCount < 0 ||
                frame.IndexByteOffset < 0 || frame.IndexCount < 0)
            {
                throw new FormatException(
                    $"Baked Lottie IR frame {frameIndex} contains a negative range.");
            }
            if (frame.VertexByteOffset % header.PackedVertexStride != 0 ||
                frame.IndexByteOffset % sizeof(uint) != 0)
            {
                throw new FormatException(
                    $"Baked Lottie IR frame {frameIndex} has a misaligned data range.");
            }
            if (frame.IndexCount % 3 != 0)
            {
                throw new FormatException(
                    $"Baked Lottie IR frame {frameIndex} has a non-triangular index count.");
            }

            long vertexStart = header.VertexDataOffset + (long)frame.VertexByteOffset;
            long vertexEnd = vertexStart + (long)frame.VertexCount * header.PackedVertexStride;
            long indexStart = header.IndexDataOffset + (long)frame.IndexByteOffset;
            long indexEnd = indexStart + (long)frame.IndexCount * sizeof(uint);
            if (vertexStart < header.VertexDataOffset || vertexEnd > header.IndexDataOffset ||
                indexStart < header.IndexDataOffset || indexEnd > header.GradientTableOffset)
            {
                throw new FormatException(
                    $"Baked Lottie IR frame {frameIndex} extends outside its data section.");
            }

            Vector3 boundsCenter = frame.Bounds.center;
            Vector3 boundsExtents = frame.Bounds.extents;
            if (!IsFinite(boundsCenter) || !IsFinite(boundsExtents) ||
                boundsExtents.x < 0f || boundsExtents.y < 0f || boundsExtents.z < 0f)
            {
                throw new FormatException(
                    $"Baked Lottie IR frame {frameIndex} contains invalid bounds.");
            }

            int absoluteVertexOffset = checked((int)vertexStart);
            for (int vertexIndex = 0; vertexIndex < frame.VertexCount; vertexIndex++)
            {
                int sourceOffset = absoluteVertexOffset + vertexIndex * header.PackedVertexStride;
                if (LottieBakedIr.ReadInt16(bytes, sourceOffset) == short.MinValue ||
                    LottieBakedIr.ReadInt16(bytes, sourceOffset + 2) == short.MinValue)
                {
                    throw new FormatException(
                        $"Baked Lottie IR frame {frameIndex} vertex {vertexIndex} contains an invalid quantized position.");
                }
                int owner = LottieBakedIr.ReadInt32(bytes, sourceOffset + 8);
                if (owner < -1)
                {
                    throw new FormatException(
                        $"Baked Lottie IR frame {frameIndex} vertex {vertexIndex} contains invalid layer owner {owner}.");
                }
                float2 gradientCoordinate = new float2(
                    LottieBakedIr.ReadSingle(bytes, sourceOffset + 12),
                    LottieBakedIr.ReadSingle(bytes, sourceOffset + 16));
                int gradientSelector = LottieBakedIr.ReadInt32(bytes, sourceOffset + 20);
                if (!math.all(math.isfinite(gradientCoordinate)) ||
                    gradientSelector == int.MinValue ||
                    (gradientSelector != 0 &&
                     (uint)(math.abs(gradientSelector) - 1) >=
                     (uint)header.GradientCount))
                {
                    throw new FormatException(
                        $"Baked Lottie IR frame {frameIndex} vertex {vertexIndex} contains invalid gradient metadata.");
                }
            }

            int absoluteIndexOffset = checked((int)indexStart);
            for (int index = 0; index < frame.IndexCount; index++)
            {
                uint vertexIndex = LottieBakedIr.ReadUInt32(
                    bytes,
                    absoluteIndexOffset + index * sizeof(uint));
                if (vertexIndex >= frame.VertexCount)
                {
                    throw new FormatException(
                        $"Baked Lottie IR frame {frameIndex} index {index} references vertex " +
                        $"{vertexIndex}, but the frame contains {frame.VertexCount} vertices.");
                }
            }
        }

        private static int CheckedAggregateCount(
            int current,
            int addition,
            string label,
            int frameIndex)
        {
            try
            {
                return checked(current + addition);
            }
            catch (OverflowException exception)
            {
                throw new FormatException(
                    $"Baked Lottie IR aggregate {label} count overflowed at frame {frameIndex}.",
                    exception);
            }
        }

        private static Mesh CreateUploadedMesh(
            NativeArray<SharedFrameVertex> vertices,
            NativeArray<uint> indices,
            int vertexCount,
            int indexCount,
            in LottieBakedIrHeader header,
            string name)
        {
            var mesh = new Mesh
            {
                name = string.IsNullOrEmpty(name) ? "Lottie Shared Frames" : name,
                hideFlags = HideFlags.DontSave,
                indexFormat = IndexFormat.UInt32
            };

            try
            {
                mesh.SetVertexBufferParams(vertexCount, VertexLayout);
                mesh.SetIndexBufferParams(indexCount, IndexFormat.UInt32);

                const MeshUpdateFlags uploadFlags =
                    MeshUpdateFlags.DontRecalculateBounds |
                    MeshUpdateFlags.DontValidateIndices |
                    MeshUpdateFlags.DontNotifyMeshUsers |
                    MeshUpdateFlags.DontResetBoneBounds;
                if (vertexCount > 0)
                {
                    mesh.SetVertexBufferData(
                        vertices,
                        0,
                        0,
                        vertexCount,
                        0,
                        uploadFlags);
                }
                if (indexCount > 0)
                {
                    mesh.SetIndexBufferData(
                        indices,
                        0,
                        0,
                        indexCount,
                        uploadFlags);
                }

                var clipBounds = new Bounds(
                    new Vector3(header.PositionCenter.x, header.PositionCenter.y, 0f),
                    new Vector3(
                        header.PositionExtent.x * 2f,
                        header.PositionExtent.y * 2f,
                        0f));
                mesh.subMeshCount = 1;
                mesh.SetSubMesh(
                    0,
                    new SubMeshDescriptor(0, indexCount, MeshTopology.Triangles)
                    {
                        baseVertex = 0,
                        firstVertex = 0,
                        vertexCount = vertexCount,
                        bounds = clipBounds
                    },
                    uploadFlags);
                mesh.bounds = clipBounds;
                mesh.UploadMeshData(true);
                return mesh;
            }
            catch
            {
                DestroyUnityObject(mesh);
                throw;
            }
        }

        private static bool IsFinite(Vector3 value)
        {
            return !float.IsNaN(value.x) && !float.IsInfinity(value.x) &&
                   !float.IsNaN(value.y) && !float.IsInfinity(value.y) &&
                   !float.IsNaN(value.z) && !float.IsInfinity(value.z);
        }

        private static void DestroyUnityObject(Object value)
        {
            if (value == null)
                return;
            if (Application.isPlaying)
                Object.Destroy(value);
            else
                Object.DestroyImmediate(value);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct FrameRange
        {
            internal int VertexSourceOffset;
            internal int SourceVertexCount;
            internal int IndexSourceOffset;
            internal int SourceIndexCount;
            internal int SourceVertexSequenceStart;
            internal int DestinationVertexStart;
            internal int DestinationVertexCount;
            internal int DestinationIndexStart;
            internal int DestinationIndexCount;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        private struct SharedFrameVertex
        {
            internal float3 Position;
            internal byte Red;
            internal byte Green;
            internal byte Blue;
            internal byte Alpha;
            internal float Frame;
            internal float LayerOwner;
            internal float2 GradientCoordinate;
            internal float GradientSelector;
        }

        [BurstCompile]
        private struct DecodeAllFramesJob : IJobParallelFor
        {
            [ReadOnly] internal NativeArray<byte> Source;
            [ReadOnly] internal NativeArray<FrameRange> Ranges;
            [ReadOnly] internal NativeArray<int> VertexRemap;
            [WriteOnly, NativeDisableParallelForRestriction]
            internal NativeArray<SharedFrameVertex> Vertices;
            [WriteOnly, NativeDisableParallelForRestriction]
            internal NativeArray<uint> Indices;
            internal float2 PositionCenter;
            internal float2 PositionExtent;

            public void Execute(int frameIndex)
            {
                FrameRange range = Ranges[frameIndex];
                for (int vertexIndex = 0;
                     vertexIndex < range.SourceVertexCount;
                     vertexIndex++)
                {
                    int destinationVertex = VertexRemap[
                        range.SourceVertexSequenceStart + vertexIndex];
                    if (destinationVertex < 0)
                        continue;

                    int sourceOffset = range.VertexSourceOffset +
                                       vertexIndex * LottieBakedIr.PackedVertexStride;
                    short quantizedX = LottieBakedIr.ReadInt16(Source, sourceOffset);
                    short quantizedY = LottieBakedIr.ReadInt16(Source, sourceOffset + 2);
                    int gradientSelector = LottieBakedIr.ReadInt32(Source, sourceOffset + 20);
                    Vertices[range.DestinationVertexStart + destinationVertex] = new SharedFrameVertex
                    {
                        Position = new float3(
                            PositionCenter.x + PositionExtent.x * (quantizedX / 32767f),
                            PositionCenter.y + PositionExtent.y * (quantizedY / 32767f),
                            0f),
                        Red = Source[sourceOffset + 4],
                        Green = Source[sourceOffset + 5],
                        Blue = Source[sourceOffset + 6],
                        Alpha = Source[sourceOffset + 7],
                        Frame = frameIndex,
                        LayerOwner = LottieBakedIr.ReadInt32(Source, sourceOffset + 8),
                        GradientCoordinate = new float2(
                            LottieBakedIr.ReadSingle(Source, sourceOffset + 12),
                            LottieBakedIr.ReadSingle(Source, sourceOffset + 16)),
                        GradientSelector = gradientSelector
                    };
                }

                uint destinationVertexStart = (uint)range.DestinationVertexStart;
                int destinationIndex = 0;
                for (int index = 0; index < range.SourceIndexCount; index++)
                {
                    uint sourceIndex = LottieBakedIr.ReadUInt32(
                        Source,
                        range.IndexSourceOffset + index * sizeof(uint));
                    int remappedIndex = VertexRemap[
                        range.SourceVertexSequenceStart + (int)sourceIndex];
                    if (remappedIndex < 0)
                        continue;
                    Indices[range.DestinationIndexStart + destinationIndex++] =
                        destinationVertexStart + (uint)remappedIndex;
                }
            }
        }
    }
}
