using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace BabyCheese.Lottie
{
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    internal struct LottieCanvasVertex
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

    internal sealed class LottieCanvasFrameMeshCache : IDisposable
    {
#if ENABLE_PROFILER
        private static readonly ProfilerMarker DecodeMarker =
            new ProfilerMarker(ProfilerCategory.Scripts, "Lottie.UGUI.MeshDecodeUpdate");
        private static readonly ProfilerMarker VertexUploadMarker =
            new ProfilerMarker(ProfilerCategory.Scripts, "Lottie.UGUI.VertexUpload");
        private static readonly ProfilerMarker IndexUploadMarker =
            new ProfilerMarker(ProfilerCategory.Scripts, "Lottie.UGUI.IndexUpload");
        private static int profiledDecodeCount;
        private static long profiledVertexUploadBytes;
        private static long profiledIndexUploadBytes;
#endif

        internal const int MaximumVerticesPerChunk = ushort.MaxValue;
        internal const int VertexStride = 36;

        internal static readonly VertexAttributeDescriptor[] VertexLayout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 1),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.Float32, 1),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord3, VertexAttributeFormat.Float32, 2),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord4, VertexAttributeFormat.Float32, 1)
        };

        private readonly LottieGeometryArena arena;
        private readonly ushort renderDrivenEligibility;
        private readonly Dictionary<int, Mesh[]> frames = new Dictionary<int, Mesh[]>();

        internal LottieCanvasFrameMeshCache(
            LottieGeometryArena arena,
            ushort renderDrivenEligibility)
        {
            this.arena = arena ?? throw new ArgumentNullException(nameof(arena));
            this.renderDrivenEligibility = renderDrivenEligibility;
        }

        internal Mesh[] GetOrCreateFrame(int frameIndex, string name)
        {
            if (!arena.IsCreated)
                throw new ObjectDisposedException(nameof(LottieGeometryArena));
            if ((uint)frameIndex >= (uint)arena.Header.FrameCount)
                throw new ArgumentOutOfRangeException(nameof(frameIndex));
            if (frames.TryGetValue(frameIndex, out Mesh[] cached))
                return cached;

            Mesh[] meshes = BuildFrame(frameIndex, name);
            frames.Add(frameIndex, meshes);
            return meshes;
        }

        public void Dispose()
        {
            foreach (Mesh[] meshes in frames.Values)
            {
                for (var index = 0; index < meshes.Length; index++)
                    DestroyUnityObject(meshes[index]);
            }
            frames.Clear();
        }

        private Mesh[] BuildFrame(int frameIndex, string name)
        {
#if ENABLE_PROFILER
            using var marker = DecodeMarker.Auto();
#endif
            RecordDecode();
            LottieBakedIrHeader header = arena.Header;
            LottieBakedIrFrame frame = LottieBakedIr.ReadFrame(
                arena.Bytes,
                header,
                frameIndex);
            if (frame.IndexCount % 3 != 0)
            {
                throw new FormatException(
                    $"Baked Lottie IR frame {frameIndex} has a non-triangular index count.");
            }

            var meshes = new List<Mesh>();
            var vertices = new List<LottieCanvasVertex>(
                Math.Min(frame.VertexCount, MaximumVerticesPerChunk));
            var indices = new List<ushort>(Math.Min(frame.IndexCount, MaximumVerticesPerChunk));
            var remap = new Dictionary<int, ushort>(vertices.Capacity);

            for (var sourceIndexOffset = 0;
                 sourceIndexOffset < frame.IndexCount;
                 sourceIndexOffset += 3)
            {
                int first = ReadSourceIndex(frame, sourceIndexOffset);
                int second = ReadSourceIndex(frame, sourceIndexOffset + 1);
                int third = ReadSourceIndex(frame, sourceIndexOffset + 2);
                ValidateSourceIndex(first, frame.VertexCount, frameIndex, sourceIndexOffset);
                ValidateSourceIndex(second, frame.VertexCount, frameIndex, sourceIndexOffset + 1);
                ValidateSourceIndex(third, frame.VertexCount, frameIndex, sourceIndexOffset + 2);

                bool firstSelected = IsStaticVertex(frame, first);
                bool secondSelected = IsStaticVertex(frame, second);
                bool thirdSelected = IsStaticVertex(frame, third);
                if (firstSelected != secondSelected || firstSelected != thirdSelected)
                {
                    throw new InvalidOperationException(
                        $"Render-driven eligibility crosses a triangle in baked frame {frameIndex}.");
                }
                if (!firstSelected)
                    continue;

                int newVertexCount = Missing(remap, first);
                if (second != first)
                    newVertexCount += Missing(remap, second);
                if (third != first && third != second)
                    newVertexCount += Missing(remap, third);
                if (vertices.Count > 0 &&
                    vertices.Count + newVertexCount > MaximumVerticesPerChunk)
                {
                    meshes.Add(CreateMesh(vertices, indices, header, name, meshes.Count));
                    vertices.Clear();
                    indices.Clear();
                    remap.Clear();
                }

                indices.Add(GetOrAddVertex(remap, vertices, frame, first, frameIndex));
                indices.Add(GetOrAddVertex(remap, vertices, frame, second, frameIndex));
                indices.Add(GetOrAddVertex(remap, vertices, frame, third, frameIndex));
            }

            if (indices.Count > 0)
                meshes.Add(CreateMesh(vertices, indices, header, name, meshes.Count));
            return meshes.ToArray();
        }

        private bool IsStaticVertex(in LottieBakedIrFrame frame, int vertexIndex)
        {
            int owner = ReadOwner(frame, vertexIndex);
            return (uint)owner >= 16u ||
                   (renderDrivenEligibility & 1 << owner) == 0;
        }

        private int ReadOwner(in LottieBakedIrFrame frame, int vertexIndex)
        {
            int sourceOffset = arena.Header.VertexDataOffset + frame.VertexByteOffset +
                               vertexIndex * LottieBakedIr.PackedVertexStride;
            return LottieBakedIr.ReadInt32(arena.Bytes, sourceOffset + 8);
        }

        private int ReadSourceIndex(in LottieBakedIrFrame frame, int indexOffset)
        {
            int sourceOffset = arena.Header.IndexDataOffset + frame.IndexByteOffset +
                               indexOffset * sizeof(uint);
            return checked((int)LottieBakedIr.ReadUInt32(arena.Bytes, sourceOffset));
        }

        private ushort GetOrAddVertex(
            Dictionary<int, ushort> remap,
            List<LottieCanvasVertex> vertices,
            in LottieBakedIrFrame frame,
            int sourceVertex,
            int frameIndex)
        {
            if (remap.TryGetValue(sourceVertex, out ushort existing))
                return existing;
            if (vertices.Count >= MaximumVerticesPerChunk)
            {
                throw new InvalidOperationException(
                    $"Baked Lottie IR frame {frameIndex} cannot be partitioned into UInt16 Canvas chunks.");
            }
            ushort destination = (ushort)vertices.Count;
            remap.Add(sourceVertex, destination);
            vertices.Add(ReadVertex(frame, sourceVertex));
            return destination;
        }

        private LottieCanvasVertex ReadVertex(in LottieBakedIrFrame frame, int vertexIndex)
        {
            int sourceOffset = arena.Header.VertexDataOffset + frame.VertexByteOffset +
                               vertexIndex * LottieBakedIr.PackedVertexStride;
            short quantizedX = LottieBakedIr.ReadInt16(arena.Bytes, sourceOffset);
            short quantizedY = LottieBakedIr.ReadInt16(arena.Bytes, sourceOffset + 2);
            int gradientSelector = LottieBakedIr.ReadInt32(arena.Bytes, sourceOffset + 20);
            return new LottieCanvasVertex
            {
                Position = new float3(
                    arena.Header.PositionCenter.x +
                    arena.Header.PositionExtent.x * (quantizedX / 32767f),
                    arena.Header.PositionCenter.y +
                    arena.Header.PositionExtent.y * (quantizedY / 32767f),
                    0f),
                Red = arena.Bytes[sourceOffset + 4],
                Green = arena.Bytes[sourceOffset + 5],
                Blue = arena.Bytes[sourceOffset + 6],
                Alpha = arena.Bytes[sourceOffset + 7],
                Frame = 0f,
                LayerOwner = LottieBakedIr.ReadInt32(arena.Bytes, sourceOffset + 8),
                GradientCoordinate = new float2(
                    LottieBakedIr.ReadSingle(arena.Bytes, sourceOffset + 12),
                    LottieBakedIr.ReadSingle(arena.Bytes, sourceOffset + 16)),
                GradientSelector = gradientSelector
            };
        }

        private static Mesh CreateMesh(
            List<LottieCanvasVertex> vertices,
            List<ushort> indices,
            in LottieBakedIrHeader header,
            string name,
            int chunkIndex)
        {
            var mesh = new Mesh
            {
                name = $"{name} Frame Chunk {chunkIndex}",
                hideFlags = HideFlags.DontSave,
                indexFormat = IndexFormat.UInt16
            };
            try
            {
                mesh.SetVertexBufferParams(vertices.Count, VertexLayout);
                mesh.SetIndexBufferParams(indices.Count, IndexFormat.UInt16);
                const MeshUpdateFlags flags =
                    MeshUpdateFlags.DontRecalculateBounds |
                    MeshUpdateFlags.DontValidateIndices |
                    MeshUpdateFlags.DontNotifyMeshUsers |
                    MeshUpdateFlags.DontResetBoneBounds;
#if ENABLE_PROFILER
                using (VertexUploadMarker.Auto())
#endif
                    mesh.SetVertexBufferData(vertices, 0, 0, vertices.Count, 0, flags);
#if ENABLE_PROFILER
                using (IndexUploadMarker.Auto())
#endif
                    mesh.SetIndexBufferData(indices, 0, 0, indices.Count, flags);
                RecordVertexUpload((long)vertices.Count * VertexStride);
                RecordIndexUpload((long)indices.Count * sizeof(ushort));
                var bounds = new Bounds(
                    new Vector3(header.PositionCenter.x, header.PositionCenter.y, 0f),
                    new Vector3(header.PositionExtent.x * 2f, header.PositionExtent.y * 2f, 0f));
                mesh.subMeshCount = 1;
                mesh.SetSubMesh(
                    0,
                    new SubMeshDescriptor(0, indices.Count, MeshTopology.Triangles)
                    {
                        baseVertex = 0,
                        firstVertex = 0,
                        vertexCount = vertices.Count,
                        bounds = bounds
                    },
                    flags);
                mesh.bounds = bounds;
                return mesh;
            }
            catch
            {
                DestroyUnityObject(mesh);
                throw;
            }
        }

        private static int Missing(Dictionary<int, ushort> remap, int sourceIndex) =>
            remap.ContainsKey(sourceIndex) ? 0 : 1;

        [Conditional("ENABLE_PROFILER")]
        private static void RecordDecode()
        {
#if ENABLE_PROFILER
            profiledDecodeCount++;
#endif
        }

        [Conditional("ENABLE_PROFILER")]
        private static void RecordVertexUpload(long bytes)
        {
#if ENABLE_PROFILER
            profiledVertexUploadBytes += bytes;
#endif
        }

        [Conditional("ENABLE_PROFILER")]
        private static void RecordIndexUpload(long bytes)
        {
#if ENABLE_PROFILER
            profiledIndexUploadBytes += bytes;
#endif
        }

        private static void ValidateSourceIndex(
            int vertexIndex,
            int vertexCount,
            int frameIndex,
            int indexOffset)
        {
            if ((uint)vertexIndex >= (uint)vertexCount)
            {
                throw new FormatException(
                    $"Baked Lottie IR frame {frameIndex} index {indexOffset} references vertex " +
                    $"{vertexIndex}, but the frame contains {vertexCount} vertices.");
            }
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
    }
}
