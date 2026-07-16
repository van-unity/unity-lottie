using System;
using System.Runtime.InteropServices;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace BabyCheese.Lottie
{
    internal sealed class LottieRuntimeMorphMesh : IDisposable
    {
#if ENABLE_PROFILER
        private static readonly ProfilerMarker TessellationMarker =
            new ProfilerMarker(
                ProfilerCategory.Scripts,
                "Lottie.Managed.MorphTessellation");
        private static readonly ProfilerMarker VertexUploadMarker =
            new ProfilerMarker(
                ProfilerCategory.Scripts,
                "Lottie.Managed.MorphVertexUpload");
        private static readonly ProfilerMarker IndexUploadMarker =
            new ProfilerMarker(
                ProfilerCategory.Scripts,
                "Lottie.Managed.MorphIndexUpload");
        private static int profiledTessellationCount;
        private static int profiledVertexUploadCount;
        private static int profiledIndexUploadCount;
#endif

        private const int DynamicVertexStride = 36;
        private const byte FillPaint = 1;
        private const byte StrokePaint = 2;
        private const float RuntimeMorphOwner = -2f;

        private static readonly VertexAttributeDescriptor[] VertexLayout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 1),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.Float32, 1),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord3, VertexAttributeFormat.Float32, 2),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord4, VertexAttributeFormat.Float32, 1)
        };

        private readonly NativeArray<byte> bytes;
        private readonly LottieMorphIrHeader header;
        private readonly int baseOffset;
        private readonly MorphPropertyIndices properties;
        private NativeArray<int> dashPropertyIndices;
        private NativeArray<float2> controlPositions;
        private NativeArray<float2> controlInTangents;
        private NativeArray<float2> controlOutTangents;
        private NativeArray<float2> flattenedPoints;
        private NativeArray<float2> workingPoints;
        private NativeArray<float2> dashPoints;
        private NativeArray<int2> ranges;
        private NativeArray<byte> rangeClosed;
        private NativeArray<int> polygonIndices;
        private NativeArray<float> dashPattern;
        private NativeArray<DynamicVertex> vertices;
        private NativeArray<uint> indices;
        private NativeArray<float2> paintPoints;
        private NativeArray<byte> paintKinds;
        private NativeArray<int> result;
        private Mesh mesh;
        private uint geometryHash;
        private uint paintHash;
        private bool hasGeometryHash;
        private bool hasPaintHash;
        private bool permanentlyInvalid;
        private int vertexCount;
        private int indexCount;
        private uint presentationRevision;

        internal Mesh Mesh => mesh;
        internal int LayerOwner => header.LayerOwner;
        internal uint PresentationRevision => presentationRevision;

        internal bool TryHitTestObb(
            float2 compositionPoint,
            int compositionWidth,
            int compositionHeight,
            out bool hit,
            out string failure)
        {
            const float epsilon = 0.00001f;
            hit = false;
            failure = string.Empty;
            if (mesh == null || permanentlyInvalid || !paintPoints.IsCreated)
            {
                failure = "the active runtime-morph geometry is unavailable.";
                return false;
            }
            if (vertexCount <= 0 || indexCount <= 0)
                return true;

            var transform = new float2x2(
                new float2(header.TransformRow0.x, header.TransformRow1.x),
                new float2(header.TransformRow0.y, header.TransformRow1.y));
            float determinant = math.determinant(transform);
            if (!math.all(math.isfinite(transform.c0)) ||
                !math.all(math.isfinite(transform.c1)) ||
                !math.isfinite(determinant))
            {
                failure = "its runtime-morph transform is non-finite.";
                return false;
            }
            if (math.abs(determinant) <= 0.00000001f)
                return true;

            var minimum = new float2(float.MaxValue, float.MaxValue);
            var maximum = new float2(float.MinValue, float.MinValue);
            for (var vertexIndex = 0; vertexIndex < vertexCount; vertexIndex++)
            {
                float2 point = paintPoints[vertexIndex];
                if (!math.all(math.isfinite(point)))
                {
                    failure = "its runtime-morph local geometry contains non-finite points.";
                    return false;
                }
                minimum = math.min(minimum, point);
                maximum = math.max(maximum, point);
            }
            float2 size = maximum - minimum;
            if (size.x <= epsilon || size.y <= epsilon)
                return true;

            float2 unityPoint = new float2(
                (compositionPoint.x - compositionWidth * 0.5f) * 0.01f,
                (compositionHeight * 0.5f - compositionPoint.y) * 0.01f);
            float2 localPoint = math.mul(
                math.inverse(transform),
                unityPoint - new float2(
                    header.TransformTranslateX,
                    header.TransformTranslateY));
            if (!math.all(math.isfinite(localPoint)))
            {
                failure = "its runtime-morph pointer transform produced non-finite coordinates.";
                return false;
            }
            hit = localPoint.x >= minimum.x - epsilon &&
                  localPoint.x <= maximum.x + epsilon &&
                  localPoint.y >= minimum.y - epsilon &&
                  localPoint.y <= maximum.y + epsilon;
            return true;
        }

        internal static bool TryCreate(
            LottieGeometryArena arena,
            string name,
            out LottieRuntimeMorphMesh runtimeMesh,
            out string error)
        {
            runtimeMesh = null;
            error = string.Empty;
            if (arena == null || !arena.IsCreated || !arena.HasMorphIr)
                return false;
            try
            {
                runtimeMesh = new LottieRuntimeMorphMesh(arena, name);
                return true;
            }
            catch (Exception exception) when (
                exception is FormatException ||
                exception is ArgumentException ||
                exception is InvalidOperationException ||
                exception is NotSupportedException ||
                exception is UnityException ||
                exception is OverflowException)
            {
                runtimeMesh?.Dispose();
                runtimeMesh = null;
                error = exception.Message;
                return false;
            }
        }

        private LottieRuntimeMorphMesh(LottieGeometryArena arena, string name)
        {
            bytes = arena.Bytes;
            header = arena.MorphHeader;
            baseOffset = arena.MorphDataOffset;
            if (UnsafeUtility.SizeOf<DynamicVertex>() != DynamicVertexStride)
            {
                throw new InvalidOperationException(
                    $"Runtime Lottie morph vertex layout is {UnsafeUtility.SizeOf<DynamicVertex>()} bytes; " +
                    $"the GPU declaration requires {DynamicVertexStride}.");
            }
            if (!arena.PropertyBytes.IsCreated || arena.PropertyHeader.PropertyCount <= 0)
                throw new FormatException("Runtime Lottie morph IR has no property stream.");

            try
            {
                properties = ResolveProperties(arena);
                dashPropertyIndices = new NativeArray<int>(
                    header.DashPropertyCount,
                    Allocator.Persistent,
                    NativeArrayOptions.UninitializedMemory);
                for (var index = 0; index < dashPropertyIndices.Length; index++)
                {
                    ulong propertyId = LottieMorphIr.ReadDashPropertyId(
                        bytes,
                        baseOffset,
                        in header,
                        index);
                    dashPropertyIndices[index] = ResolveProperty(arena, propertyId, true);
                }

                int workingCapacity = checked(header.MaximumFlattenedPointCount + 4);
                controlPositions = Allocate<float2>(header.ControlPointCount);
                controlInTangents = Allocate<float2>(header.ControlPointCount);
                controlOutTangents = Allocate<float2>(header.ControlPointCount);
                flattenedPoints = Allocate<float2>(header.MaximumFlattenedPointCount);
                workingPoints = Allocate<float2>(workingCapacity);
                dashPoints = Allocate<float2>(workingCapacity);
                ranges = Allocate<int2>(2);
                rangeClosed = Allocate<byte>(2);
                polygonIndices = Allocate<int>(workingCapacity);
                dashPattern = Allocate<float>(math.max(1, header.DashPropertyCount * 2));
                vertices = Allocate<DynamicVertex>(header.MaximumVertexCount);
                indices = Allocate<uint>(header.MaximumIndexCount);
                paintPoints = Allocate<float2>(header.MaximumVertexCount);
                paintKinds = Allocate<byte>(header.MaximumVertexCount);
                result = Allocate<int>(3, NativeArrayOptions.ClearMemory);

                mesh = new Mesh
                {
                    name = string.IsNullOrEmpty(name) ? "Lottie Runtime Morph" : name,
                    hideFlags = HideFlags.DontSave,
                    indexFormat = IndexFormat.UInt32
                };
                mesh.MarkDynamic();
                mesh.SetVertexBufferParams(header.MaximumVertexCount, VertexLayout);
                mesh.SetIndexBufferParams(header.MaximumIndexCount, IndexFormat.UInt32);
                mesh.subMeshCount = 1;
                Bounds bounds = new Bounds(
                    new Vector3(arena.Header.PositionCenter.x, arena.Header.PositionCenter.y, 0f),
                    new Vector3(
                        math.max(1f, arena.Header.PositionExtent.x * 2f + 1f),
                        math.max(1f, arena.Header.PositionExtent.y * 2f + 1f),
                        0.1f));
                mesh.SetSubMesh(
                    0,
                    new SubMeshDescriptor(0, 0, MeshTopology.Triangles)
                    {
                        baseVertex = 0,
                        firstVertex = 0,
                        vertexCount = 0,
                        bounds = bounds
                    },
                    UploadFlags);
                mesh.bounds = bounds;
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal bool Evaluate(float frame, NativeArray<float4> evaluatedProperties)
        {
            if (permanentlyInvalid || mesh == null || !evaluatedProperties.IsCreated)
                return false;

            try
            {
                uint nextGeometryHash = ComputeGeometryHash(frame, evaluatedProperties);
                uint nextPaintHash = ComputePaintHash(evaluatedProperties);
                bool geometryDirty = !hasGeometryHash || nextGeometryHash != geometryHash;
                bool paintDirty = geometryDirty || !hasPaintHash || nextPaintHash != paintHash;
                if (!geometryDirty && !paintDirty)
                    return true;

                if (geometryDirty)
                {
#if ENABLE_PROFILER
                    using var tessellationMarker = TessellationMarker.Auto();
#endif
                    RecordTessellation();
                    var tessellate = new TessellateJob
                    {
                        Bytes = bytes,
                        Header = header,
                        BaseOffset = baseOffset,
                        Properties = properties,
                        DashPropertyIndices = dashPropertyIndices,
                        EvaluatedProperties = evaluatedProperties,
                        Frame = frame,
                        ControlPositions = controlPositions,
                        ControlInTangents = controlInTangents,
                        ControlOutTangents = controlOutTangents,
                        FlattenedPoints = flattenedPoints,
                        WorkingPoints = workingPoints,
                        DashPoints = dashPoints,
                        Ranges = ranges,
                        RangeClosed = rangeClosed,
                        PolygonIndices = polygonIndices,
                        DashPattern = dashPattern,
                        Vertices = vertices,
                        Indices = indices,
                        PaintPoints = paintPoints,
                        PaintKinds = paintKinds,
                        Result = result
                    };
#if UNITY_WEBGL && !UNITY_EDITOR
                    tessellate.Execute();
#else
                    tessellate.Schedule().Complete();
#endif
                    if (result[2] != 0)
                    {
                        permanentlyInvalid = true;
                        return false;
                    }
                    vertexCount = result[0];
                    indexCount = result[1];
                }

                if (paintDirty && vertexCount > 0)
                {
                    var repaint = new RepaintJob
                    {
                        Header = header,
                        Properties = properties,
                        EvaluatedProperties = evaluatedProperties,
                        Vertices = vertices,
                        PaintPoints = paintPoints,
                        PaintKinds = paintKinds
                    };
#if UNITY_WEBGL && !UNITY_EDITOR
                    for (var index = 0; index < vertexCount; index++)
                        repaint.Execute(index);
#else
                    repaint.Schedule(vertexCount, 64).Complete();
#endif
                }

                if (vertexCount > 0)
                {
#if ENABLE_PROFILER
                    using (VertexUploadMarker.Auto())
#endif
                    {
                        mesh.SetVertexBufferData(
                            vertices,
                            0,
                            0,
                            vertexCount,
                            0,
                            UploadFlags);
                    }
                    RecordVertexUpload();
                }
                if (geometryDirty && indexCount > 0)
                {
#if ENABLE_PROFILER
                    using (IndexUploadMarker.Auto())
#endif
                    {
                        mesh.SetIndexBufferData(
                            indices,
                            0,
                            0,
                            indexCount,
                            UploadFlags);
                    }
                    RecordIndexUpload();
                }
                if (geometryDirty)
                {
                    Bounds bounds = mesh.bounds;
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

                geometryHash = nextGeometryHash;
                paintHash = nextPaintHash;
                hasGeometryHash = true;
                hasPaintHash = true;
                presentationRevision++;
                return true;
            }
            catch (Exception exception) when (
                exception is ArgumentException ||
                exception is InvalidOperationException ||
                exception is NotSupportedException ||
                exception is UnityException)
            {
                permanentlyInvalid = true;
                return false;
            }
        }

        [System.Diagnostics.Conditional("ENABLE_PROFILER")]
        private static void RecordTessellation()
        {
#if ENABLE_PROFILER
            profiledTessellationCount++;
#endif
        }

        [System.Diagnostics.Conditional("ENABLE_PROFILER")]
        private static void RecordVertexUpload()
        {
#if ENABLE_PROFILER
            profiledVertexUploadCount++;
#endif
        }

        [System.Diagnostics.Conditional("ENABLE_PROFILER")]
        private static void RecordIndexUpload()
        {
#if ENABLE_PROFILER
            profiledIndexUploadCount++;
#endif
        }

        internal bool UsesPropertyIndex(int propertyIndex)
        {
            if (properties.Contains(propertyIndex))
                return true;
            for (var index = 0; index < dashPropertyIndices.Length; index++)
            {
                if (dashPropertyIndices[index] == propertyIndex)
                    return true;
            }
            return false;
        }

        public void Dispose()
        {
            DestroyUnityObject(mesh);
            mesh = null;
            Dispose(ref result);
            Dispose(ref paintKinds);
            Dispose(ref paintPoints);
            Dispose(ref indices);
            Dispose(ref vertices);
            Dispose(ref dashPattern);
            Dispose(ref polygonIndices);
            Dispose(ref rangeClosed);
            Dispose(ref ranges);
            Dispose(ref dashPoints);
            Dispose(ref workingPoints);
            Dispose(ref flattenedPoints);
            Dispose(ref controlOutTangents);
            Dispose(ref controlInTangents);
            Dispose(ref controlPositions);
            Dispose(ref dashPropertyIndices);
        }

        private uint ComputeGeometryHash(float frame, NativeArray<float4> values)
        {
            uint hash = 2166136261u;
            if (header.IsPathAnimated)
                hash = ComputePathHash(hash, frame);
            hash = Hash(hash, Read(values, properties.StrokeWidth, 0f));
            hash = Hash(hash, Read(values, properties.StrokeMiterLimit, 4f));
            hash = Hash(hash, Read(values, properties.TrimStart, 0f));
            hash = Hash(hash, Read(values, properties.TrimEnd, 100f));
            hash = Hash(hash, Read(values, properties.TrimOffset, 0f));
            hash = Hash(hash, Read(values, properties.DashOffset, 0f));
            for (var index = 0; index < dashPropertyIndices.Length; index++)
                hash = Hash(hash, Read(values, dashPropertyIndices[index], 0f));
            return hash;
        }

        private uint ComputePathHash(uint hash, float frame)
        {
            LottieMorphIrKeyframe first = LottieMorphIr.ReadKeyframe(
                bytes,
                baseOffset,
                in header,
                0);
            if (frame <= first.Time)
                return Hash(hash, 0u);
            for (var index = 0; index < header.KeyframeCount - 1; index++)
            {
                LottieMorphIrKeyframe next = LottieMorphIr.ReadKeyframe(
                    bytes,
                    baseOffset,
                    in header,
                    index + 1);
                if (frame >= next.Time)
                    continue;
                LottieMorphIrKeyframe start = LottieMorphIr.ReadKeyframe(
                    bytes,
                    baseOffset,
                    in header,
                    index);
                hash = Hash(hash, (uint)index);
                if (start.IsHold)
                    return hash;
                float linear = math.saturate((frame - start.Time) / (next.Time - start.Time));
                float eased = LottieMath.CubicBezierEasing(
                    linear,
                    start.OutHandle.x,
                    start.OutHandle.y,
                    start.InHandle.x,
                    start.InHandle.y);
                return Hash(hash, eased);
            }
            return Hash(hash, (uint)(header.KeyframeCount - 1));
        }

        private uint ComputePaintHash(NativeArray<float4> values)
        {
            uint hash = 2166136261u;
            hash = Hash(hash, Read4(values, properties.LayerOpacity, new float4(100f, 0f, 0f, 0f)));
            hash = Hash(hash, Read4(values, properties.FillColor, new float4(1f)));
            hash = Hash(hash, Read4(values, properties.FillOpacity, new float4(100f, 0f, 0f, 0f)));
            hash = Hash(hash, Read4(values, properties.FillGradientStart, float4.zero));
            hash = Hash(hash, Read4(values, properties.FillGradientEnd, float4.zero));
            hash = Hash(hash, Read4(values, properties.StrokeColor, new float4(1f)));
            hash = Hash(hash, Read4(values, properties.StrokeOpacity, new float4(100f, 0f, 0f, 0f)));
            hash = Hash(hash, Read4(values, properties.StrokeGradientStart, float4.zero));
            hash = Hash(hash, Read4(values, properties.StrokeGradientEnd, float4.zero));
            return hash;
        }

        private static MorphPropertyIndices ResolveProperties(LottieGeometryArena arena)
        {
            LottieMorphIrHeader morph = arena.MorphHeader;
            return new MorphPropertyIndices
            {
                LayerOpacity = ResolveProperty(arena, morph.LayerOpacityPropertyId, false),
                FillColor = ResolveProperty(arena, morph.FillColorPropertyId, morph.HasFill && !morph.FillUsesGradient),
                FillOpacity = ResolveProperty(arena, morph.FillOpacityPropertyId, false),
                FillGradientStart = ResolveProperty(arena, morph.FillGradientStartPropertyId, morph.FillUsesGradient),
                FillGradientEnd = ResolveProperty(arena, morph.FillGradientEndPropertyId, morph.FillUsesGradient),
                StrokeColor = ResolveProperty(arena, morph.StrokeColorPropertyId, morph.HasStroke && !morph.StrokeUsesGradient),
                StrokeOpacity = ResolveProperty(arena, morph.StrokeOpacityPropertyId, false),
                StrokeGradientStart = ResolveProperty(arena, morph.StrokeGradientStartPropertyId, morph.StrokeUsesGradient),
                StrokeGradientEnd = ResolveProperty(arena, morph.StrokeGradientEndPropertyId, morph.StrokeUsesGradient),
                StrokeWidth = ResolveProperty(arena, morph.StrokeWidthPropertyId, morph.HasStroke),
                StrokeMiterLimit = ResolveProperty(arena, morph.StrokeMiterLimitPropertyId, false),
                TrimStart = ResolveProperty(arena, morph.TrimStartPropertyId, morph.HasTrim),
                TrimEnd = ResolveProperty(arena, morph.TrimEndPropertyId, morph.HasTrim),
                TrimOffset = ResolveProperty(arena, morph.TrimOffsetPropertyId, morph.HasTrim),
                DashOffset = ResolveProperty(arena, morph.DashOffsetPropertyId, false)
            };
        }

        private static int ResolveProperty(
            LottieGeometryArena arena,
            ulong propertyId,
            bool required)
        {
            if (propertyId == 0)
            {
                if (required)
                    throw new FormatException("Runtime Lottie morph IR omits a required property id.");
                return -1;
            }
            for (var index = 0; index < arena.PropertyHeader.PropertyCount; index++)
            {
                LottiePropertyIrPropertyRecord property = LottiePropertyIr.ReadPropertyUnchecked(
                    arena.PropertyBytes,
                    arena.PropertyHeader,
                    index);
                if (property.PropertyId == propertyId)
                    return index;
            }
            throw new FormatException(
                $"Runtime Lottie morph IR property 0x{propertyId:x16} is absent from the property stream.");
        }

        private static NativeArray<T> Allocate<T>(
            int length,
            NativeArrayOptions options = NativeArrayOptions.UninitializedMemory)
            where T : struct
        {
            return new NativeArray<T>(length, Allocator.Persistent, options);
        }

        private static void Dispose<T>(ref NativeArray<T> value) where T : struct
        {
            if (value.IsCreated)
                value.Dispose();
            value = default;
        }

        private static uint Hash(uint hash, float value)
        {
            return Hash(hash, math.asuint(value));
        }

        private static uint Hash(uint hash, uint value)
        {
            hash = (hash ^ (byte)value) * 16777619u;
            hash = (hash ^ (byte)(value >> 8)) * 16777619u;
            hash = (hash ^ (byte)(value >> 16)) * 16777619u;
            return (hash ^ (byte)(value >> 24)) * 16777619u;
        }

        private static uint Hash(uint hash, float4 value)
        {
            hash = Hash(hash, math.asuint(value.x));
            hash = Hash(hash, math.asuint(value.y));
            hash = Hash(hash, math.asuint(value.z));
            return Hash(hash, math.asuint(value.w));
        }

        private static float Read(NativeArray<float4> values, int index, float fallback)
        {
            return index >= 0 ? values[index].x : fallback;
        }

        private static float4 Read4(NativeArray<float4> values, int index, float4 fallback)
        {
            return index >= 0 ? values[index] : fallback;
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

        private const MeshUpdateFlags UploadFlags =
            MeshUpdateFlags.DontRecalculateBounds |
            MeshUpdateFlags.DontValidateIndices |
            MeshUpdateFlags.DontNotifyMeshUsers |
            MeshUpdateFlags.DontResetBoneBounds;

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        private struct DynamicVertex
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

        private struct MorphPropertyIndices
        {
            internal int LayerOpacity;
            internal int FillColor;
            internal int FillOpacity;
            internal int FillGradientStart;
            internal int FillGradientEnd;
            internal int StrokeColor;
            internal int StrokeOpacity;
            internal int StrokeGradientStart;
            internal int StrokeGradientEnd;
            internal int StrokeWidth;
            internal int StrokeMiterLimit;
            internal int TrimStart;
            internal int TrimEnd;
            internal int TrimOffset;
            internal int DashOffset;

            internal bool Contains(int value)
            {
                return value >= 0 &&
                       (LayerOpacity == value || FillColor == value || FillOpacity == value ||
                        FillGradientStart == value || FillGradientEnd == value ||
                        StrokeColor == value || StrokeOpacity == value ||
                        StrokeGradientStart == value || StrokeGradientEnd == value ||
                        StrokeWidth == value || StrokeMiterLimit == value ||
                        TrimStart == value || TrimEnd == value || TrimOffset == value ||
                        DashOffset == value);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct CubicSegment
        {
            internal float2 P0;
            internal float2 P1;
            internal float2 P2;
            internal float2 P3;
            internal int Depth;

            internal CubicSegment(float2 p0, float2 p1, float2 p2, float2 p3, int depth)
            {
                P0 = p0;
                P1 = p1;
                P2 = p2;
                P3 = p3;
                Depth = depth;
            }
        }

        [BurstCompile]
        private struct TessellateJob : IJob
        {
            private const float Epsilon = 0.00001f;
            private const float EpsilonSquared = Epsilon * Epsilon;
            private const int MaximumFlattenDepth = 12;

            [ReadOnly] internal NativeArray<byte> Bytes;
            [ReadOnly] internal NativeArray<int> DashPropertyIndices;
            [ReadOnly] internal NativeArray<float4> EvaluatedProperties;
            internal LottieMorphIrHeader Header;
            internal int BaseOffset;
            internal MorphPropertyIndices Properties;
            internal float Frame;
            internal NativeArray<float2> ControlPositions;
            internal NativeArray<float2> ControlInTangents;
            internal NativeArray<float2> ControlOutTangents;
            internal NativeArray<float2> FlattenedPoints;
            internal NativeArray<float2> WorkingPoints;
            internal NativeArray<float2> DashPoints;
            internal NativeArray<int2> Ranges;
            internal NativeArray<byte> RangeClosed;
            internal NativeArray<int> PolygonIndices;
            internal NativeArray<float> DashPattern;
            internal NativeArray<DynamicVertex> Vertices;
            internal NativeArray<uint> Indices;
            internal NativeArray<float2> PaintPoints;
            internal NativeArray<byte> PaintKinds;
            internal NativeArray<int> Result;

            private int vertexCount;
            private int indexCount;
            private int error;

            public void Execute()
            {
                vertexCount = 0;
                indexCount = 0;
                error = 0;
                Result[0] = 0;
                Result[1] = 0;
                Result[2] = 0;

                InterpolateControls();
                int flattenedCount = FlattenPath();
                if (error != 0)
                {
                    Finish();
                    return;
                }
                flattenedCount = RemoveDegeneratePoints(flattenedCount, Header.IsClosed);
                if (flattenedCount < 2)
                {
                    error = 2;
                    Finish();
                    return;
                }

                int rangeCount = BuildTrimmedRanges(flattenedCount);
                if (error != 0)
                {
                    Finish();
                    return;
                }
                if (Header.HasFill)
                {
                    for (var rangeIndex = 0; rangeIndex < rangeCount; rangeIndex++)
                    {
                        int2 range = Ranges[rangeIndex];
                        if (RangeClosed[rangeIndex] != 0 && range.y >= 3)
                            AddFill(range.x, range.y);
                        if (error != 0)
                            break;
                    }
                }
                if (error == 0 && Header.HasStroke)
                {
                    float width = math.max(0f, Read(Properties.StrokeWidth, 0f));
                    if (width > Epsilon)
                    {
                        for (var rangeIndex = 0; rangeIndex < rangeCount; rangeIndex++)
                        {
                            int2 range = Ranges[rangeIndex];
                            if (Header.HasDashes)
                            {
                                AddDashedStroke(
                                    range.x,
                                    range.y,
                                    RangeClosed[rangeIndex] != 0,
                                    width);
                            }
                            else
                            {
                                AddStroke(
                                    WorkingPoints,
                                    range.x,
                                    range.y,
                                    RangeClosed[rangeIndex] != 0,
                                    width);
                            }
                            if (error != 0)
                                break;
                        }
                    }
                }
                Finish();
            }

            private void Finish()
            {
                Result[0] = vertexCount;
                Result[1] = indexCount;
                Result[2] = error;
            }

            private void InterpolateControls()
            {
                var startIndex = 0;
                var endIndex = 0;
                float progress = 0f;
                if (Header.KeyframeCount > 1)
                {
                    LottieMorphIrKeyframe first = LottieMorphIr.ReadKeyframe(
                        Bytes,
                        BaseOffset,
                        in Header,
                        0);
                    if (Frame <= first.Time)
                    {
                        startIndex = 0;
                        endIndex = 0;
                    }
                    else
                    {
                        startIndex = Header.KeyframeCount - 1;
                        endIndex = startIndex;
                        for (var index = 0; index < Header.KeyframeCount - 1; index++)
                        {
                            LottieMorphIrKeyframe next = LottieMorphIr.ReadKeyframe(
                                Bytes,
                                BaseOffset,
                                in Header,
                                index + 1);
                            if (Frame >= next.Time)
                                continue;
                            startIndex = index;
                            endIndex = index + 1;
                            LottieMorphIrKeyframe start = LottieMorphIr.ReadKeyframe(
                                Bytes,
                                BaseOffset,
                                in Header,
                                index);
                            if (!start.IsHold)
                            {
                                float linear = math.saturate(
                                    (Frame - start.Time) / (next.Time - start.Time));
                                progress = LottieMath.CubicBezierEasing(
                                    linear,
                                    start.OutHandle.x,
                                    start.OutHandle.y,
                                    start.InHandle.x,
                                    start.InHandle.y);
                            }
                            break;
                        }
                    }
                }

                LottieMorphIrKeyframe startKeyframe = LottieMorphIr.ReadKeyframe(
                    Bytes,
                    BaseOffset,
                    in Header,
                    startIndex);
                LottieMorphIrKeyframe endKeyframe = LottieMorphIr.ReadKeyframe(
                    Bytes,
                    BaseOffset,
                    in Header,
                    endIndex);
                for (var index = 0; index < Header.ControlPointCount; index++)
                {
                    LottieMorphIrControlPoint start = LottieMorphIr.ReadControlPoint(
                        Bytes,
                        BaseOffset,
                        in Header,
                        in startKeyframe,
                        index);
                    LottieMorphIrControlPoint end = LottieMorphIr.ReadControlPoint(
                        Bytes,
                        BaseOffset,
                        in Header,
                        in endKeyframe,
                        index);
                    ControlPositions[index] = math.lerp(start.Position, end.Position, progress);
                    ControlInTangents[index] = math.lerp(start.InTangent, end.InTangent, progress);
                    ControlOutTangents[index] = math.lerp(start.OutTangent, end.OutTangent, progress);
                }
            }

            private unsafe int FlattenPath()
            {
                var count = 1;
                FlattenedPoints[0] = ControlPositions[0];
                int segmentCount = Header.IsClosed
                    ? Header.ControlPointCount
                    : Header.ControlPointCount - 1;
                float toleranceSquared = Header.FlattenTolerance * Header.FlattenTolerance;
                for (var segmentIndex = 0; segmentIndex < segmentCount; segmentIndex++)
                {
                    int nextIndex = (segmentIndex + 1) % Header.ControlPointCount;
                    float2 p0 = ControlPositions[segmentIndex];
                    float2 p1 = p0 + ControlOutTangents[segmentIndex];
                    float2 p3 = ControlPositions[nextIndex];
                    float2 p2 = p3 + ControlInTangents[nextIndex];
                    CubicSegment* stack = stackalloc CubicSegment[MaximumFlattenDepth + 2];
                    var stackCount = 1;
                    stack[0] = new CubicSegment(p0, p1, p2, p3, 0);
                    while (stackCount > 0)
                    {
                        CubicSegment segment = stack[--stackCount];
                        if (segment.Depth >= MaximumFlattenDepth ||
                            IsFlatEnough(segment, toleranceSquared))
                        {
                            if (math.lengthsq(FlattenedPoints[count - 1] - segment.P3) <= EpsilonSquared)
                                continue;
                            if (count >= FlattenedPoints.Length)
                            {
                                error = 1;
                                return count;
                            }
                            FlattenedPoints[count++] = segment.P3;
                            continue;
                        }

                        float2 p01 = (segment.P0 + segment.P1) * 0.5f;
                        float2 p12 = (segment.P1 + segment.P2) * 0.5f;
                        float2 p23 = (segment.P2 + segment.P3) * 0.5f;
                        float2 p012 = (p01 + p12) * 0.5f;
                        float2 p123 = (p12 + p23) * 0.5f;
                        float2 middle = (p012 + p123) * 0.5f;
                        int depth = segment.Depth + 1;
                        stack[stackCount++] = new CubicSegment(
                            middle,
                            p123,
                            p23,
                            segment.P3,
                            depth);
                        stack[stackCount++] = new CubicSegment(
                            segment.P0,
                            p01,
                            p012,
                            middle,
                            depth);
                    }
                }
                if (Header.IsClosed && count > 2 &&
                    math.lengthsq(FlattenedPoints[0] - FlattenedPoints[count - 1]) <= EpsilonSquared)
                {
                    count--;
                }
                return count;
            }

            private int RemoveDegeneratePoints(int count, bool closed)
            {
                for (var index = count - 1; index > 0; index--)
                {
                    if (math.lengthsq(FlattenedPoints[index] - FlattenedPoints[index - 1]) <= EpsilonSquared)
                        RemovePoint(FlattenedPoints, ref count, index);
                }
                if (closed && count > 2 &&
                    math.lengthsq(FlattenedPoints[0] - FlattenedPoints[count - 1]) <= EpsilonSquared)
                {
                    count--;
                }

                bool removed;
                do
                {
                    removed = false;
                    int first = closed ? 0 : 1;
                    int limit = closed ? count : count - 1;
                    for (var index = first; index < limit && count > 2; index++)
                    {
                        int previous = (index + count - 1) % count;
                        int next = (index + 1) % count;
                        float2 incoming = FlattenedPoints[index] - FlattenedPoints[previous];
                        float2 outgoing = FlattenedPoints[next] - FlattenedPoints[index];
                        if (math.abs(Cross(incoming, outgoing)) > Epsilon ||
                            math.dot(incoming, outgoing) < 0f)
                        {
                            continue;
                        }
                        RemovePoint(FlattenedPoints, ref count, index);
                        removed = true;
                        break;
                    }
                }
                while (removed);
                return count;
            }

            private int BuildTrimmedRanges(int flattenedCount)
            {
                if (!Header.HasTrim ||
                    math.abs(Read(Properties.TrimEnd, 100f) - Read(Properties.TrimStart, 0f)) >= 99.999f)
                {
                    for (var index = 0; index < flattenedCount; index++)
                        WorkingPoints[index] = FlattenedPoints[index];
                    Ranges[0] = new int2(0, flattenedCount);
                    RangeClosed[0] = Header.IsClosed ? (byte)1 : (byte)0;
                    return 1;
                }

                float start = math.frac(
                    Read(Properties.TrimStart, 0f) * 0.01f +
                    Read(Properties.TrimOffset, 0f) / 360f);
                float end = math.frac(
                    Read(Properties.TrimEnd, 100f) * 0.01f +
                    Read(Properties.TrimOffset, 0f) / 360f);
                if (math.abs(start - end) <= 0.000001f)
                    return 0;

                float totalLength = PolylineLength(
                    FlattenedPoints,
                    0,
                    flattenedCount,
                    Header.IsClosed);
                if (totalLength <= Epsilon)
                    return 0;
                var destinationCount = 0;
                var rangeCount = 0;
                if (start < end)
                {
                    AppendRange(
                        FlattenedPoints,
                        0,
                        flattenedCount,
                        Header.IsClosed,
                        start * totalLength,
                        end * totalLength,
                        WorkingPoints,
                        ref destinationCount,
                        ref rangeCount);
                }
                else
                {
                    AppendRange(
                        FlattenedPoints,
                        0,
                        flattenedCount,
                        Header.IsClosed,
                        start * totalLength,
                        totalLength,
                        WorkingPoints,
                        ref destinationCount,
                        ref rangeCount);
                    AppendRange(
                        FlattenedPoints,
                        0,
                        flattenedCount,
                        Header.IsClosed,
                        0f,
                        end * totalLength,
                        WorkingPoints,
                        ref destinationCount,
                        ref rangeCount);
                }
                return rangeCount;
            }

            private void AppendRange(
                NativeArray<float2> source,
                int sourceStart,
                int sourceCount,
                bool closed,
                float fromDistance,
                float toDistance,
                NativeArray<float2> destination,
                ref int destinationCount,
                ref int rangeCount)
            {
                if (toDistance - fromDistance <= Epsilon || rangeCount >= Ranges.Length)
                    return;
                int rangeStart = destinationCount;
                ExtractRange(
                    source,
                    sourceStart,
                    sourceCount,
                    closed,
                    fromDistance,
                    toDistance,
                    destination,
                    ref destinationCount);
                int count = destinationCount - rangeStart;
                if (count < 2)
                {
                    destinationCount = rangeStart;
                    return;
                }
                Ranges[rangeCount] = new int2(rangeStart, count);
                RangeClosed[rangeCount] = 0;
                rangeCount++;
            }

            private void ExtractRange(
                NativeArray<float2> source,
                int sourceStart,
                int sourceCount,
                bool closed,
                float fromDistance,
                float toDistance,
                NativeArray<float2> destination,
                ref int destinationCount)
            {
                int segmentCount = closed ? sourceCount : sourceCount - 1;
                float cursor = 0f;
                for (var segment = 0; segment < segmentCount; segment++)
                {
                    float2 first = source[sourceStart + segment];
                    float2 second = source[sourceStart + (segment + 1) % sourceCount];
                    float length = math.distance(first, second);
                    float segmentEnd = cursor + length;
                    if (length > Epsilon && segmentEnd > fromDistance + Epsilon &&
                        cursor < toDistance - Epsilon)
                    {
                        float localStart = math.saturate((math.max(fromDistance, cursor) - cursor) / length);
                        float localEnd = math.saturate((math.min(toDistance, segmentEnd) - cursor) / length);
                        AppendPoint(destination, ref destinationCount, math.lerp(first, second, localStart));
                        AppendPoint(destination, ref destinationCount, math.lerp(first, second, localEnd));
                        if (error != 0)
                            return;
                    }
                    cursor = segmentEnd;
                    if (cursor >= toDistance - Epsilon)
                        break;
                }
            }

            private void AppendPoint(
                NativeArray<float2> destination,
                ref int count,
                float2 point)
            {
                if (count > 0 && math.lengthsq(destination[count - 1] - point) <= EpsilonSquared)
                    return;
                if (count >= destination.Length)
                {
                    error = 1;
                    return;
                }
                destination[count++] = point;
            }

            private void AddFill(int start, int count)
            {
                if (!IsSimplePolygon(start, count))
                {
                    error = 2;
                    return;
                }
                float area = SignedArea(WorkingPoints, start, count);
                if (math.abs(area) <= Epsilon)
                {
                    error = 2;
                    return;
                }
                bool counterClockwise = area > 0f;
                int baseVertex = vertexCount;
                for (var index = 0; index < count; index++)
                {
                    PolygonIndices[index] = index;
                    AddVertex(WorkingPoints[start + index], FillPaint);
                    if (error != 0)
                        return;
                }

                int remaining = count;
                var guard = count * count;
                while (remaining > 3 && guard-- > 0)
                {
                    var foundEar = false;
                    for (var cursor = 0; cursor < remaining; cursor++)
                    {
                        int previousCursor = (cursor + remaining - 1) % remaining;
                        int nextCursor = (cursor + 1) % remaining;
                        int previous = PolygonIndices[previousCursor];
                        int current = PolygonIndices[cursor];
                        int next = PolygonIndices[nextCursor];
                        float2 a = WorkingPoints[start + previous];
                        float2 b = WorkingPoints[start + current];
                        float2 c = WorkingPoints[start + next];
                        float turn = Cross(b - a, c - b);
                        if (counterClockwise ? turn <= Epsilon : turn >= -Epsilon)
                            continue;

                        bool containsPoint = false;
                        for (var testCursor = 0; testCursor < remaining; testCursor++)
                        {
                            int test = PolygonIndices[testCursor];
                            if (test == previous || test == current || test == next)
                                continue;
                            if (PointInsideTriangleStrict(
                                    WorkingPoints[start + test],
                                    a,
                                    b,
                                    c))
                            {
                                containsPoint = true;
                                break;
                            }
                        }
                        if (containsPoint)
                            continue;

                        AddIndex((uint)(baseVertex + previous));
                        AddIndex((uint)(baseVertex + current));
                        AddIndex((uint)(baseVertex + next));
                        if (error != 0)
                            return;
                        for (var shift = cursor; shift < remaining - 1; shift++)
                            PolygonIndices[shift] = PolygonIndices[shift + 1];
                        remaining--;
                        foundEar = true;
                        break;
                    }
                    if (!foundEar)
                    {
                        error = 2;
                        return;
                    }
                }
                if (remaining != 3)
                {
                    error = 2;
                    return;
                }
                AddIndex((uint)(baseVertex + PolygonIndices[0]));
                AddIndex((uint)(baseVertex + PolygonIndices[1]));
                AddIndex((uint)(baseVertex + PolygonIndices[2]));
            }

            private void AddDashedStroke(int start, int count, bool closed, float width)
            {
                int patternCount = DashPropertyIndices.Length;
                float patternLength = 0f;
                for (var index = 0; index < patternCount; index++)
                {
                    float value = Read(DashPropertyIndices[index], 0f);
                    if (value < 0f)
                    {
                        AddStroke(WorkingPoints, start, count, closed, width);
                        return;
                    }
                    DashPattern[index] = value;
                    patternLength += value;
                }
                if ((patternCount & 1) != 0)
                {
                    for (var index = 0; index < patternCount; index++)
                    {
                        DashPattern[patternCount + index] = DashPattern[index];
                        patternLength += DashPattern[index];
                    }
                    patternCount *= 2;
                }
                float pathLength = PolylineLength(WorkingPoints, start, count, closed);
                if (patternCount == 0 || patternLength <= Epsilon)
                {
                    AddStroke(WorkingPoints, start, count, closed, width);
                    return;
                }
                if (pathLength <= Epsilon)
                    return;

                float offset = Read(Properties.DashOffset, 0f);
                float phase = offset - math.floor(offset / patternLength) * patternLength;
                var patternIndex = 0;
                var phaseGuard = patternCount * 2;
                while (phase >= DashPattern[patternIndex] && phaseGuard-- > 0)
                {
                    phase -= DashPattern[patternIndex];
                    patternIndex = (patternIndex + 1) % patternCount;
                }
                float remainingPattern = math.max(0f, DashPattern[patternIndex] - phase);
                float distance = 0f;
                var rangeCount = 0;
                int guard = LottieMorphIr.MaximumDashRanges * patternCount * 2;
                while (distance < pathLength - Epsilon && guard-- > 0)
                {
                    if (remainingPattern <= Epsilon)
                    {
                        patternIndex = (patternIndex + 1) % patternCount;
                        remainingPattern = DashPattern[patternIndex];
                        continue;
                    }
                    float next = math.min(pathLength, distance + remainingPattern);
                    if ((patternIndex & 1) == 0)
                    {
                        if (rangeCount++ >= LottieMorphIr.MaximumDashRanges)
                        {
                            error = 4;
                            return;
                        }
                        var dashCount = 0;
                        ExtractRange(
                            WorkingPoints,
                            start,
                            count,
                            closed,
                            distance,
                            next,
                            DashPoints,
                            ref dashCount);
                        if (error != 0)
                            return;
                        if (dashCount >= 2)
                            AddStroke(DashPoints, 0, dashCount, false, width);
                        if (error != 0)
                            return;
                    }
                    distance = next;
                    patternIndex = (patternIndex + 1) % patternCount;
                    remainingPattern = DashPattern[patternIndex];
                }
                if (guard <= 0)
                    error = 4;
            }

            private void AddStroke(
                NativeArray<float2> points,
                int start,
                int count,
                bool closed,
                float width)
            {
                if (count < 2)
                    return;
                float halfWidth = width * 0.5f;
                int segmentCount = closed ? count : count - 1;
                for (var segment = 0; segment < segmentCount; segment++)
                {
                    float2 first = points[start + segment];
                    float2 second = points[start + (segment + 1) % count];
                    float2 direction = SafeDirection(second - first);
                    if (!closed && Header.LineCap == 3)
                    {
                        if (segment == 0)
                            first -= direction * halfWidth;
                        if (segment == segmentCount - 1)
                            second += direction * halfWidth;
                    }
                    float2 normal = new float2(-direction.y, direction.x) * halfWidth;
                    AddQuad(first + normal, first - normal, second + normal, second - normal);
                    if (error != 0)
                        return;
                }

                int firstJoin = closed ? 0 : 1;
                int joinLimit = closed ? count : count - 1;
                float miterLimit = math.max(1f, Read(Properties.StrokeMiterLimit, 4f));
                for (var pointIndex = firstJoin; pointIndex < joinLimit; pointIndex++)
                {
                    int previousIndex = (pointIndex + count - 1) % count;
                    int nextIndex = (pointIndex + 1) % count;
                    float2 previousDirection = SafeDirection(
                        points[start + pointIndex] - points[start + previousIndex]);
                    float2 nextDirection = SafeDirection(
                        points[start + nextIndex] - points[start + pointIndex]);
                    float turn = Cross(previousDirection, nextDirection);
                    if (math.abs(turn) <= Epsilon)
                        continue;
                    float2 previousNormal = new float2(-previousDirection.y, previousDirection.x);
                    float2 nextNormal = new float2(-nextDirection.y, nextDirection.x);
                    float outsideSign = turn > 0f ? -1f : 1f;
                    float2 center = points[start + pointIndex];
                    float2 previousOutside = center + previousNormal * (outsideSign * halfWidth);
                    float2 nextOutside = center + nextNormal * (outsideSign * halfWidth);
                    if (Header.LineJoin == 2)
                    {
                        AddRoundJoin(center, previousOutside, nextOutside, turn);
                    }
                    else if (Header.LineJoin == 1 &&
                             TryLineIntersection(
                                 previousOutside,
                                 previousDirection,
                                 nextOutside,
                                 nextDirection,
                                 out float2 miter) &&
                             math.distance(miter, center) <= miterLimit * halfWidth)
                    {
                        AddTriangle(previousOutside, miter, nextOutside);
                    }
                    else
                    {
                        AddTriangle(previousOutside, center, nextOutside);
                    }
                    if (error != 0)
                        return;
                }

                if (!closed && Header.LineCap == 2)
                {
                    AddRoundCap(
                        points[start],
                        SafeDirection(points[start] - points[start + 1]),
                        halfWidth);
                    if (error != 0)
                        return;
                    AddRoundCap(
                        points[start + count - 1],
                        SafeDirection(points[start + count - 1] - points[start + count - 2]),
                        halfWidth);
                }
            }

            private void AddRoundCap(float2 center, float2 outward, float radius)
            {
                const int segments = 8;
                int baseVertex = vertexCount;
                AddVertex(center, StrokePaint);
                float baseAngle = math.atan2(outward.y, outward.x) - math.PI * 0.5f;
                for (var index = 0; index <= segments; index++)
                {
                    float angle = baseAngle + math.PI * index / segments;
                    AddVertex(center + new float2(math.cos(angle), math.sin(angle)) * radius, StrokePaint);
                    if (index == 0)
                        continue;
                    AddIndex((uint)baseVertex);
                    AddIndex((uint)(baseVertex + index));
                    AddIndex((uint)(baseVertex + index + 1));
                }
            }

            private void AddRoundJoin(float2 center, float2 start, float2 end, float turn)
            {
                float startAngle = math.atan2(start.y - center.y, start.x - center.x);
                float endAngle = math.atan2(end.y - center.y, end.x - center.x);
                float delta = endAngle - startAngle;
                if (turn > 0f)
                {
                    while (delta > 0f)
                        delta -= math.PI * 2f;
                }
                else
                {
                    while (delta < 0f)
                        delta += math.PI * 2f;
                }
                int segmentCount = math.clamp(
                    (int)math.ceil(math.abs(delta) / (math.PI / 8f)),
                    1,
                    16);
                int baseVertex = vertexCount;
                AddVertex(center, StrokePaint);
                float radius = math.distance(start, center);
                for (var index = 0; index <= segmentCount; index++)
                {
                    float angle = startAngle + delta * (index / (float)segmentCount);
                    AddVertex(center + new float2(math.cos(angle), math.sin(angle)) * radius, StrokePaint);
                    if (index == 0)
                        continue;
                    AddIndex((uint)baseVertex);
                    AddIndex((uint)(baseVertex + index));
                    AddIndex((uint)(baseVertex + index + 1));
                }
            }

            private void AddQuad(float2 a, float2 b, float2 c, float2 d)
            {
                int baseVertex = vertexCount;
                AddVertex(a, StrokePaint);
                AddVertex(b, StrokePaint);
                AddVertex(c, StrokePaint);
                AddVertex(d, StrokePaint);
                AddIndex((uint)baseVertex);
                AddIndex((uint)(baseVertex + 1));
                AddIndex((uint)(baseVertex + 2));
                AddIndex((uint)(baseVertex + 1));
                AddIndex((uint)(baseVertex + 3));
                AddIndex((uint)(baseVertex + 2));
            }

            private void AddTriangle(float2 a, float2 b, float2 c)
            {
                int baseVertex = vertexCount;
                AddVertex(a, StrokePaint);
                AddVertex(b, StrokePaint);
                AddVertex(c, StrokePaint);
                AddIndex((uint)baseVertex);
                AddIndex((uint)(baseVertex + 1));
                AddIndex((uint)(baseVertex + 2));
            }

            private void AddVertex(float2 point, byte paintKind)
            {
                if (error != 0)
                    return;
                if (vertexCount >= Vertices.Length)
                {
                    error = 1;
                    return;
                }
                float2 transformed = new float2(
                    math.dot(Header.TransformRow0, point) + Header.TransformTranslateX,
                    math.dot(Header.TransformRow1, point) + Header.TransformTranslateY);
                if (!math.all(math.isfinite(transformed)))
                {
                    error = 3;
                    return;
                }
                Vertices[vertexCount] = new DynamicVertex
                {
                    Position = new float3(transformed, 0f),
                    Frame = 0f,
                    LayerOwner = RuntimeMorphOwner
                };
                PaintPoints[vertexCount] = point;
                PaintKinds[vertexCount] = paintKind;
                vertexCount++;
            }

            private void AddIndex(uint value)
            {
                if (error != 0)
                    return;
                if (indexCount >= Indices.Length)
                {
                    error = 1;
                    return;
                }
                Indices[indexCount++] = value;
            }

            private bool IsSimplePolygon(int start, int count)
            {
                for (var firstEdge = 0; firstEdge < count; firstEdge++)
                {
                    int firstNext = (firstEdge + 1) % count;
                    float2 a = WorkingPoints[start + firstEdge];
                    float2 b = WorkingPoints[start + firstNext];
                    for (var secondEdge = firstEdge + 1; secondEdge < count; secondEdge++)
                    {
                        int secondNext = (secondEdge + 1) % count;
                        if (secondEdge == firstEdge || secondEdge == firstNext ||
                            secondNext == firstEdge)
                        {
                            continue;
                        }
                        float2 c = WorkingPoints[start + secondEdge];
                        float2 d = WorkingPoints[start + secondNext];
                        if (SegmentsIntersect(a, b, c, d))
                            return false;
                    }
                }
                return true;
            }

            private static bool SegmentsIntersect(float2 a, float2 b, float2 c, float2 d)
            {
                float abC = Cross(b - a, c - a);
                float abD = Cross(b - a, d - a);
                float cdA = Cross(d - c, a - c);
                float cdB = Cross(d - c, b - c);
                if ((abC > Epsilon && abD < -Epsilon || abC < -Epsilon && abD > Epsilon) &&
                    (cdA > Epsilon && cdB < -Epsilon || cdA < -Epsilon && cdB > Epsilon))
                {
                    return true;
                }
                return math.abs(abC) <= Epsilon && OnSegment(a, b, c) ||
                       math.abs(abD) <= Epsilon && OnSegment(a, b, d) ||
                       math.abs(cdA) <= Epsilon && OnSegment(c, d, a) ||
                       math.abs(cdB) <= Epsilon && OnSegment(c, d, b);
            }

            private static bool OnSegment(float2 a, float2 b, float2 point)
            {
                return point.x >= math.min(a.x, b.x) - Epsilon &&
                       point.x <= math.max(a.x, b.x) + Epsilon &&
                       point.y >= math.min(a.y, b.y) - Epsilon &&
                       point.y <= math.max(a.y, b.y) + Epsilon;
            }

            private static bool PointInsideTriangleStrict(float2 point, float2 a, float2 b, float2 c)
            {
                float first = Cross(b - a, point - a);
                float second = Cross(c - b, point - b);
                float third = Cross(a - c, point - c);
                return first > Epsilon && second > Epsilon && third > Epsilon ||
                       first < -Epsilon && second < -Epsilon && third < -Epsilon;
            }

            private static float SignedArea(
                NativeArray<float2> points,
                int start,
                int count)
            {
                float area = 0f;
                for (var index = 0; index < count; index++)
                {
                    float2 current = points[start + index];
                    float2 next = points[start + (index + 1) % count];
                    area += current.x * next.y - next.x * current.y;
                }
                return area * 0.5f;
            }

            private static float PolylineLength(
                NativeArray<float2> points,
                int start,
                int count,
                bool closed)
            {
                float length = 0f;
                int segmentCount = closed ? count : count - 1;
                for (var segment = 0; segment < segmentCount; segment++)
                {
                    length += math.distance(
                        points[start + segment],
                        points[start + (segment + 1) % count]);
                }
                return length;
            }

            private static bool TryLineIntersection(
                float2 firstPoint,
                float2 firstDirection,
                float2 secondPoint,
                float2 secondDirection,
                out float2 intersection)
            {
                float denominator = Cross(firstDirection, secondDirection);
                if (math.abs(denominator) <= Epsilon)
                {
                    intersection = default;
                    return false;
                }
                float distance = Cross(secondPoint - firstPoint, secondDirection) / denominator;
                intersection = firstPoint + firstDirection * distance;
                return math.all(math.isfinite(intersection));
            }

            private static float2 SafeDirection(float2 value)
            {
                float length = math.length(value);
                return length > Epsilon ? value / length : new float2(1f, 0f);
            }

            private static bool IsFlatEnough(CubicSegment segment, float toleranceSquared)
            {
                return DistanceToSegmentSquared(segment.P1, segment.P0, segment.P3) <= toleranceSquared &&
                       DistanceToSegmentSquared(segment.P2, segment.P0, segment.P3) <= toleranceSquared;
            }

            private static float DistanceToSegmentSquared(float2 point, float2 first, float2 second)
            {
                float2 direction = second - first;
                float lengthSquared = math.lengthsq(direction);
                if (lengthSquared <= EpsilonSquared)
                    return math.lengthsq(point - first);
                float progress = math.saturate(math.dot(point - first, direction) / lengthSquared);
                return math.lengthsq(point - (first + direction * progress));
            }

            private static void RemovePoint(
                NativeArray<float2> points,
                ref int count,
                int index)
            {
                for (var shift = index; shift < count - 1; shift++)
                    points[shift] = points[shift + 1];
                count--;
            }

            private float Read(int propertyIndex, float fallback)
            {
                return propertyIndex >= 0 ? EvaluatedProperties[propertyIndex].x : fallback;
            }

            private static float Cross(float2 first, float2 second)
            {
                return first.x * second.y - first.y * second.x;
            }
        }

        [BurstCompile]
        private struct RepaintJob : IJobParallelFor
        {
            [ReadOnly] internal NativeArray<float4> EvaluatedProperties;
            [ReadOnly] internal NativeArray<float2> PaintPoints;
            [ReadOnly] internal NativeArray<byte> PaintKinds;
            internal LottieMorphIrHeader Header;
            internal MorphPropertyIndices Properties;
            internal NativeArray<DynamicVertex> Vertices;

            public void Execute(int index)
            {
                byte kind = PaintKinds[index];
                bool fill = kind == FillPaint;
                bool gradient = fill ? Header.FillUsesGradient : Header.StrokeUsesGradient;
                float opacity = math.saturate(Read(Properties.LayerOpacity, 100f) * 0.01f) *
                                math.saturate(Read(
                                    fill ? Properties.FillOpacity : Properties.StrokeOpacity,
                                    100f) * 0.01f);
                float4 color = gradient
                    ? new float4(1f, 1f, 1f, opacity)
                    : Read4(
                        fill ? Properties.FillColor : Properties.StrokeColor,
                        new float4(1f));
                if (!gradient)
                    color.w = math.saturate(color.w * opacity);

                DynamicVertex vertex = Vertices[index];
                vertex.Red = ToByte(color.x);
                vertex.Green = ToByte(color.y);
                vertex.Blue = ToByte(color.z);
                vertex.Alpha = ToByte(color.w);
                if (gradient)
                {
                    float2 start = Read4(
                        fill ? Properties.FillGradientStart : Properties.StrokeGradientStart,
                        float4.zero).xy;
                    float2 end = Read4(
                        fill ? Properties.FillGradientEnd : Properties.StrokeGradientEnd,
                        float4.zero).xy;
                    float2 point = PaintPoints[index];
                    int selector = fill
                        ? Header.FillGradientSelector
                        : Header.StrokeGradientSelector;
                    if (selector < 0)
                    {
                        float2 extent = math.abs(end - start);
                        float radius = math.max(extent.x, extent.y) +
                                       0.375f * math.min(extent.x, extent.y);
                        vertex.GradientCoordinate = radius < 0.02f
                            ? float2.zero
                            : (point - start) / radius;
                    }
                    else
                    {
                        float2 direction = end - start;
                        float lengthSquared = math.lengthsq(direction);
                        vertex.GradientCoordinate = new float2(
                            lengthSquared <= 0.000001f
                                ? 0f
                                : math.dot(point - start, direction) / lengthSquared,
                            0f);
                    }
                    vertex.GradientSelector = selector;
                }
                else
                {
                    vertex.GradientCoordinate = float2.zero;
                    vertex.GradientSelector = 0f;
                }
                Vertices[index] = vertex;
            }

            private float Read(int propertyIndex, float fallback)
            {
                return propertyIndex >= 0 ? EvaluatedProperties[propertyIndex].x : fallback;
            }

            private float4 Read4(int propertyIndex, float4 fallback)
            {
                return propertyIndex >= 0 ? EvaluatedProperties[propertyIndex] : fallback;
            }

            private static byte ToByte(float value)
            {
                return (byte)math.clamp((int)math.round(math.saturate(value) * 255f), 0, 255);
            }
        }
    }
}
