using System;
using System.Collections.Generic;
using System.Diagnostics;
using Unity.Collections;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace BabyCheese.Lottie.UGUI
{
    internal sealed class LottieCanvasDynamicMesh : IDisposable
    {
#if ENABLE_PROFILER
        private static readonly ProfilerMarker MeshUpdateMarker =
            new ProfilerMarker(ProfilerCategory.Scripts, "Lottie.UGUI.MeshDecodeUpdate");
        private static readonly ProfilerMarker VertexUploadMarker =
            new ProfilerMarker(ProfilerCategory.Scripts, "Lottie.UGUI.VertexUpload");
        private static readonly ProfilerMarker IndexUploadMarker =
            new ProfilerMarker(ProfilerCategory.Scripts, "Lottie.UGUI.IndexUpload");
        private static int profiledVertexUploadCount;
        private static long profiledVertexUploadBytes;
        private static int profiledIndexUploadCount;
        private static long profiledIndexUploadBytes;
#endif

        private const MeshUpdateFlags UploadFlags =
            MeshUpdateFlags.DontRecalculateBounds |
            MeshUpdateFlags.DontValidateIndices |
            MeshUpdateFlags.DontNotifyMeshUsers |
            MeshUpdateFlags.DontResetBoneBounds;

        private readonly List<Mesh> chunks = new List<Mesh>();
        private readonly List<int> vertexCapacities = new List<int>();
        private readonly List<int> indexCapacities = new List<int>();
        private NativeArray<LottieCanvasVertex> sourceVertices;
        private NativeArray<LottieCanvasVertex> baseVertices;
        private NativeArray<uint> sourceIndices;
        private NativeArray<ushort> sourceIndices16;
        private NativeArray<LottieCanvasVertex> chunkVertices;
        private NativeArray<ushort> chunkIndices;
        private int[] remap;
        private int[] stamps;
        private int stamp;
        private Bounds bounds;
        private int sourceVertexCount;
        private int sourceIndexCount;
        private bool hasUploadedTopology;

        internal int ActiveChunkCount { get; private set; }
        internal int ActiveVertexCount { get; private set; }
        internal int VertexUploadCount { get; private set; }
        internal long VertexUploadBytes { get; private set; }
        internal int IndexUploadCount { get; private set; }
        internal long IndexUploadBytes { get; private set; }
        internal Mesh GetChunk(int index) => chunks[index];

        internal LottieCanvasDynamicMesh(int maximumVertexCount, int maximumIndexCount)
        {
            if (maximumVertexCount < 0)
                throw new ArgumentOutOfRangeException(nameof(maximumVertexCount));
            if (maximumIndexCount < 0 || maximumIndexCount % 3 != 0)
                throw new ArgumentOutOfRangeException(nameof(maximumIndexCount));
            int vertexCapacity = Math.Max(1, maximumVertexCount);
            int indexCapacity = Math.Max(3, maximumIndexCount);
            sourceVertices = new NativeArray<LottieCanvasVertex>(
                vertexCapacity,
                Allocator.Persistent,
                NativeArrayOptions.UninitializedMemory);
            sourceIndices = new NativeArray<uint>(
                indexCapacity,
                Allocator.Persistent,
                NativeArrayOptions.UninitializedMemory);
            sourceIndices16 = new NativeArray<ushort>(
                indexCapacity,
                Allocator.Persistent,
                NativeArrayOptions.UninitializedMemory);
            chunkVertices = new NativeArray<LottieCanvasVertex>(
                Math.Min(vertexCapacity, LottieCanvasFrameMeshCache.MaximumVerticesPerChunk),
                Allocator.Persistent,
                NativeArrayOptions.UninitializedMemory);
            chunkIndices = new NativeArray<ushort>(
                indexCapacity,
                Allocator.Persistent,
                NativeArrayOptions.UninitializedMemory);
            remap = new int[vertexCapacity];
            stamps = new int[vertexCapacity];
        }

        internal static LottieCanvasDynamicMesh CreateRenderDriven(
            LottieGeometryArena arena,
            ushort eligibility)
        {
            if (arena == null)
                throw new ArgumentNullException(nameof(arena));
            var result = new LottieCanvasDynamicMesh(
                arena.Header.MaxVertexCount,
                arena.Header.MaxIndexCount);
            try
            {
                result.LoadRenderDrivenBase(arena, eligibility);
                return result;
            }
            catch
            {
                result.Dispose();
                throw;
            }
        }

        internal bool UpdateRenderDriven(
            Vector4[] rows0,
            Vector4[] rows1,
            Vector4[] styles)
        {
#if ENABLE_PROFILER
            using var marker = MeshUpdateMarker.Auto();
#endif
            if (!baseVertices.IsCreated)
                return false;
            NativeArray<LottieCanvasVertex>.Copy(
                baseVertices,
                sourceVertices,
                sourceVertexCount);
            for (var index = 0; index < sourceVertexCount; index++)
            {
                LottieCanvasVertex vertex = sourceVertices[index];
                int owner = (int)math.round(vertex.LayerOwner);
                if ((uint)owner >= (uint)rows0.Length)
                    continue;
                Vector4 row0 = rows0[owner];
                Vector4 row1 = rows1[owner];
                Vector4 style = styles[owner];
                float x = vertex.Position.x;
                float y = vertex.Position.y;
                vertex.Position.x = row0.x * x + row0.y * y + row0.z;
                vertex.Position.y = row1.x * x + row1.y * y + row1.z;
                if (vertex.GradientSelector != 0f)
                {
                    vertex.Red = 255;
                    vertex.Green = 255;
                    vertex.Blue = 255;
                }
                if (row0.w > 1.5f)
                {
                    vertex.Red = ToByte(style.x);
                    vertex.Green = ToByte(style.y);
                    vertex.Blue = ToByte(style.z);
                }
                vertex.Alpha = ToByte(vertex.Alpha / 255f * style.w);
                sourceVertices[index] = vertex;
            }
            Upload(!hasUploadedTopology);
            return true;
        }

        internal void UpdateFromMesh(Mesh source)
        {
#if ENABLE_PROFILER
            using var marker = MeshUpdateMarker.Auto();
#endif
            if (source == null)
                throw new ArgumentNullException(nameof(source));
            if (!source.isReadable)
                throw new InvalidOperationException("Canvas dynamic geometry requires a readable source mesh.");
            if (source.subMeshCount != 1)
                throw new InvalidOperationException("Canvas dynamic geometry requires exactly one triangle submesh.");

            SubMeshDescriptor subMesh = source.GetSubMesh(0);
            if (subMesh.topology != MeshTopology.Triangles || subMesh.indexCount % 3 != 0)
                throw new InvalidOperationException("Canvas dynamic geometry must contain triangle indices.");
            if (source.vertexCount > sourceVertices.Length || subMesh.indexCount > sourceIndices.Length)
                throw new InvalidOperationException("Canvas dynamic geometry exceeded its imported capacity.");

            int nextVertexCount = source.vertexCount;
            int nextIndexCount = subMesh.indexCount;
            int previousIndexCount = sourceIndexCount;
            bool topologyChanged = !hasUploadedTopology || nextIndexCount != previousIndexCount;
            sourceVertexCount = nextVertexCount;
            bounds = source.bounds;
            using Mesh.MeshDataArray meshDataArray = Mesh.AcquireReadOnlyMeshData(source);
            Mesh.MeshData meshData = meshDataArray[0];
            if (sourceVertexCount > 0)
            {
                NativeArray<LottieCanvasVertex> sourceVertexData =
                    meshData.GetVertexData<LottieCanvasVertex>(0);
                NativeArray<LottieCanvasVertex>.Copy(
                    sourceVertexData,
                    0,
                    sourceVertices,
                    0,
                    sourceVertexCount);
            }
            if (nextIndexCount > 0)
            {
                if (source.indexFormat == IndexFormat.UInt32)
                {
                    NativeArray<uint> indexData = meshData.GetIndexData<uint>();
                    for (var index = 0; index < nextIndexCount; index++)
                    {
                        uint value = indexData[subMesh.indexStart + index] +
                                     (uint)subMesh.baseVertex;
                        if (!topologyChanged && sourceIndices[index] != value)
                            topologyChanged = true;
                        sourceIndices[index] = value;
                    }
                }
                else
                {
                    NativeArray<ushort> indexData = meshData.GetIndexData<ushort>();
                    for (var index = 0; index < nextIndexCount; index++)
                    {
                        ushort sourceValue = indexData[subMesh.indexStart + index];
                        sourceIndices16[index] = sourceValue;
                        uint value = sourceValue + (uint)subMesh.baseVertex;
                        if (!topologyChanged && sourceIndices[index] != value)
                            topologyChanged = true;
                        sourceIndices[index] = value;
                    }
                }
            }
            sourceIndexCount = nextIndexCount;
            Upload(topologyChanged);
        }

        public void Dispose()
        {
            for (var index = 0; index < chunks.Count; index++)
                DestroyUnityObject(chunks[index]);
            chunks.Clear();
            vertexCapacities.Clear();
            indexCapacities.Clear();
            if (chunkIndices.IsCreated) chunkIndices.Dispose();
            if (chunkVertices.IsCreated) chunkVertices.Dispose();
            if (sourceIndices16.IsCreated) sourceIndices16.Dispose();
            if (sourceIndices.IsCreated) sourceIndices.Dispose();
            if (baseVertices.IsCreated) baseVertices.Dispose();
            if (sourceVertices.IsCreated) sourceVertices.Dispose();
            remap = Array.Empty<int>();
            stamps = Array.Empty<int>();
            ActiveChunkCount = 0;
            ActiveVertexCount = 0;
            VertexUploadCount = 0;
            VertexUploadBytes = 0;
            IndexUploadCount = 0;
            IndexUploadBytes = 0;
            hasUploadedTopology = false;
        }

        private void LoadRenderDrivenBase(LottieGeometryArena arena, ushort eligibility)
        {
            LottieBakedIrFrame frame = LottieBakedIr.ReadFrame(arena.Bytes, arena.Header, 0);
            sourceVertexCount = frame.VertexCount;
            bounds = new Bounds(
                new Vector3(
                    arena.Header.PositionCenter.x,
                    arena.Header.PositionCenter.y,
                    0f),
                new Vector3(
                    arena.Header.PositionExtent.x * 2f,
                    arena.Header.PositionExtent.y * 2f,
                    0f));
            baseVertices = new NativeArray<LottieCanvasVertex>(
                Math.Max(1, sourceVertexCount),
                Allocator.Persistent,
                NativeArrayOptions.UninitializedMemory);
            for (var vertexIndex = 0; vertexIndex < frame.VertexCount; vertexIndex++)
            {
                int sourceOffset = arena.Header.VertexDataOffset + frame.VertexByteOffset +
                                   vertexIndex * LottieBakedIr.PackedVertexStride;
                short x = LottieBakedIr.ReadInt16(arena.Bytes, sourceOffset);
                short y = LottieBakedIr.ReadInt16(arena.Bytes, sourceOffset + 2);
                baseVertices[vertexIndex] = new LottieCanvasVertex
                {
                    Position = new float3(
                        arena.Header.PositionCenter.x + arena.Header.PositionExtent.x * (x / 32767f),
                        arena.Header.PositionCenter.y + arena.Header.PositionExtent.y * (y / 32767f),
                        0f),
                    Red = arena.Bytes[sourceOffset + 4],
                    Green = arena.Bytes[sourceOffset + 5],
                    Blue = arena.Bytes[sourceOffset + 6],
                    Alpha = arena.Bytes[sourceOffset + 7],
                    LayerOwner = LottieBakedIr.ReadInt32(arena.Bytes, sourceOffset + 8),
                    GradientCoordinate = new float2(
                        LottieBakedIr.ReadSingle(arena.Bytes, sourceOffset + 12),
                        LottieBakedIr.ReadSingle(arena.Bytes, sourceOffset + 16)),
                    GradientSelector = LottieBakedIr.ReadInt32(arena.Bytes, sourceOffset + 20)
                };
            }

            sourceIndexCount = 0;
            for (var index = 0; index < frame.IndexCount; index += 3)
            {
                uint first = ReadIndex(arena, frame, index);
                uint second = ReadIndex(arena, frame, index + 1);
                uint third = ReadIndex(arena, frame, index + 2);
                ValidateIndex(first, frame.VertexCount);
                ValidateIndex(second, frame.VertexCount);
                ValidateIndex(third, frame.VertexCount);
                int firstOwner = (int)baseVertices[(int)first].LayerOwner;
                int secondOwner = (int)baseVertices[(int)second].LayerOwner;
                int thirdOwner = (int)baseVertices[(int)third].LayerOwner;
                bool firstSelected = (uint)firstOwner < 16u && (eligibility & 1 << firstOwner) != 0;
                bool secondSelected = (uint)secondOwner < 16u && (eligibility & 1 << secondOwner) != 0;
                bool thirdSelected = (uint)thirdOwner < 16u && (eligibility & 1 << thirdOwner) != 0;
                if (firstSelected != secondSelected || firstSelected != thirdSelected)
                    throw new InvalidOperationException("Render-driven eligibility crosses a Canvas triangle.");
                if (!firstSelected)
                    continue;
                sourceIndices[sourceIndexCount++] = first;
                sourceIndices[sourceIndexCount++] = second;
                sourceIndices[sourceIndexCount++] = third;
            }
        }

        private void Upload(bool topologyChanged)
        {
            ActiveChunkCount = 0;
            ActiveVertexCount = 0;
            if (sourceIndexCount == 0)
                return;

            int sourceIndex = 0;
            while (sourceIndex < sourceIndexCount)
            {
                BeginChunk();
                var chunkVertexCount = 0;
                var chunkIndexCount = 0;
                while (sourceIndex < sourceIndexCount)
                {
                    int first = checked((int)sourceIndices[sourceIndex]);
                    int second = checked((int)sourceIndices[sourceIndex + 1]);
                    int third = checked((int)sourceIndices[sourceIndex + 2]);
                    ValidateSourceVertex(first);
                    ValidateSourceVertex(second);
                    ValidateSourceVertex(third);
                    int missing = CountMissing(first, second, third);
                    if (chunkIndexCount > 0 &&
                        chunkVertexCount + missing > LottieCanvasFrameMeshCache.MaximumVerticesPerChunk)
                    {
                        break;
                    }
                    chunkIndices[chunkIndexCount++] = MapVertex(first, ref chunkVertexCount);
                    chunkIndices[chunkIndexCount++] = MapVertex(second, ref chunkVertexCount);
                    chunkIndices[chunkIndexCount++] = MapVertex(third, ref chunkVertexCount);
                    sourceIndex += 3;
                }
                UploadChunk(
                    ActiveChunkCount,
                    chunkVertexCount,
                    chunkIndexCount,
                    topologyChanged);
                ActiveChunkCount++;
                ActiveVertexCount += chunkVertexCount;
            }
            hasUploadedTopology = true;
        }

        private void BeginChunk()
        {
            stamp++;
            if (stamp != 0)
                return;
            Array.Clear(stamps, 0, stamps.Length);
            stamp = 1;
        }

        private int CountMissing(int first, int second, int third)
        {
            int missing = stamps[first] == stamp ? 0 : 1;
            if (second != first && stamps[second] != stamp) missing++;
            if (third != first && third != second && stamps[third] != stamp) missing++;
            return missing;
        }

        private ushort MapVertex(int sourceIndex, ref int chunkVertexCount)
        {
            if (stamps[sourceIndex] == stamp)
                return (ushort)remap[sourceIndex];
            int destination = chunkVertexCount++;
            stamps[sourceIndex] = stamp;
            remap[sourceIndex] = destination;
            chunkVertices[destination] = sourceVertices[sourceIndex];
            return (ushort)destination;
        }

        private void UploadChunk(
            int chunkIndex,
            int vertexCount,
            int indexCount,
            bool topologyChanged)
        {
            Mesh mesh = EnsureChunk(chunkIndex);
            if (vertexCapacities[chunkIndex] < vertexCount)
            {
                mesh.SetVertexBufferParams(vertexCount, LottieCanvasFrameMeshCache.VertexLayout);
                vertexCapacities[chunkIndex] = vertexCount;
                topologyChanged = true;
            }
            if (indexCapacities[chunkIndex] < indexCount)
            {
                mesh.SetIndexBufferParams(indexCount, IndexFormat.UInt16);
                indexCapacities[chunkIndex] = indexCount;
                topologyChanged = true;
            }
#if ENABLE_PROFILER
            using (VertexUploadMarker.Auto())
#endif
                mesh.SetVertexBufferData(chunkVertices, 0, 0, vertexCount, 0, UploadFlags);
            long vertexBytes = (long)vertexCount * LottieCanvasFrameMeshCache.VertexStride;
            VertexUploadCount++;
            VertexUploadBytes += vertexBytes;
            RecordVertexUpload(vertexBytes);
            if (topologyChanged)
            {
#if ENABLE_PROFILER
                using (IndexUploadMarker.Auto())
#endif
                    mesh.SetIndexBufferData(chunkIndices, 0, 0, indexCount, UploadFlags);
                long indexBytes = (long)indexCount * sizeof(ushort);
                IndexUploadCount++;
                IndexUploadBytes += indexBytes;
                RecordIndexUpload(indexBytes);
                mesh.subMeshCount = 1;
                mesh.SetSubMesh(
                    0,
                    new SubMeshDescriptor(0, indexCount, MeshTopology.Triangles)
                    {
                        baseVertex = 0,
                        firstVertex = 0,
                        vertexCount = vertexCount,
                        bounds = bounds
                    },
                    UploadFlags);
            }
            mesh.bounds = bounds;
        }

        [Conditional("ENABLE_PROFILER")]
        private static void RecordVertexUpload(long bytes)
        {
#if ENABLE_PROFILER
            profiledVertexUploadCount++;
            profiledVertexUploadBytes += bytes;
#endif
        }

        [Conditional("ENABLE_PROFILER")]
        private static void RecordIndexUpload(long bytes)
        {
#if ENABLE_PROFILER
            profiledIndexUploadCount++;
            profiledIndexUploadBytes += bytes;
#endif
        }

        private Mesh EnsureChunk(int chunkIndex)
        {
            if (chunkIndex < chunks.Count)
                return chunks[chunkIndex];
            var mesh = new Mesh
            {
                name = $"Lottie Canvas Dynamic Chunk {chunkIndex}",
                hideFlags = HideFlags.DontSave,
                indexFormat = IndexFormat.UInt16
            };
            chunks.Add(mesh);
            vertexCapacities.Add(0);
            indexCapacities.Add(0);
            return mesh;
        }

        private void ValidateSourceVertex(int index)
        {
            if ((uint)index >= (uint)sourceVertexCount)
                throw new FormatException($"Canvas triangle references invalid vertex {index}.");
        }

        private static uint ReadIndex(
            LottieGeometryArena arena,
            in LottieBakedIrFrame frame,
            int index)
        {
            int offset = arena.Header.IndexDataOffset + frame.IndexByteOffset + index * sizeof(uint);
            return LottieBakedIr.ReadUInt32(arena.Bytes, offset);
        }

        private static void ValidateIndex(uint index, int vertexCount)
        {
            if (index >= vertexCount)
                throw new FormatException($"Canvas triangle references invalid vertex {index}.");
        }

        private static byte ToByte(float value) =>
            (byte)Mathf.Clamp(Mathf.RoundToInt(value * 255f), 0, 255);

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
