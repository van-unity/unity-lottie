using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace BabyCheese.Lottie.UIToolkit
{
    // UI Toolkit supplies one UV channel and scopes custom materials to an element. Ordered
    // paint runs keep the second gradient coordinate intact without encoding it in vertex tint.
    internal sealed class LottieUIToolkitRenderSurface : ILottieRenderSurface, IDisposable
    {
        private static readonly ProfilerMarker PresentationMarker = new ProfilerMarker("Lottie.UIToolkit.PresentManaged");
        private static readonly ProfilerMarker MeshGenerationMarker = new ProfilerMarker("Lottie.UIToolkit.GenerateMesh");
        private static readonly ushort[] QuadIndices = { 0, 1, 2, 0, 2, 3 };
        private const int MaximumVertices = ushort.MaxValue;
        private const string GradientMaterialPath = "BabyCheese/LottieUIToolkitGradient";
        private readonly LottieElement owner;
        private readonly List<DrawElement> draws = new List<DrawElement>();
        private readonly Vector4[] rows0 = new Vector4[16];
        private readonly Vector4[] rows1 = new Vector4[16];
        private readonly Vector4[] styles = new Vector4[16];
        private readonly int[][] baseLayerVertices = new int[16][];
        private readonly int[] layerCursors = new int[16];
        private LottieGeometryArena arena;
        private Material gradientSource;
        private Material gradientMaterial;
        private LottieCanvasVertex[] sourceVertices = Array.Empty<LottieCanvasVertex>();
        private LottieCanvasVertex[] baseVertices = Array.Empty<LottieCanvasVertex>();
        private uint[] sourceIndices = Array.Empty<uint>();
        private Vertex[] presentationVertices = Array.Empty<Vertex>();
        private ushort[] presentationIndices = Array.Empty<ushort>();
        private int presentationVertexCount;
        private int presentationIndexCount;
        private int[] remap = Array.Empty<int>();
        private int[] stamps = Array.Empty<int>();
        private int stamp;
        private int sourceVertexCount;
        private int sourceIndexCount;
        private int activeDrawCount;
        private int displayedFrame = -1;
        private ushort eligibility;
        private bool layersDirty;
        private DrawElement background;

        internal LottieUIToolkitRenderSurface(LottieElement owner)
        {
            this.owner = owner ?? throw new ArgumentNullException(nameof(owner));
        }

        public bool RequiresSharedFrameMesh => false;
        internal LottieAsset PresentedAsset { get; private set; }
        internal int VertexCount { get; private set; }

        public bool Prepare(LottieAsset asset)
        {
            ClearOutput();
            PresentedAsset = asset;
            if (asset == null || !asset.IsValid)
                return false;
            gradientSource = Resources.Load<Material>(GradientMaterialPath);
            if (gradientSource == null || gradientSource.shader == null ||
                !gradientSource.HasProperty("_LottieGradientAtlas") ||
                !gradientSource.HasProperty("_LottieGradientSelector"))
            {
                Debug.LogError($"The package UI Toolkit material '{GradientMaterialPath}' is missing or incompatible.", asset);
                return false;
            }
            return true;
        }

        public void PrepareManaged(LottieGeometryArena geometryArena, Mesh sharedFrameMesh, string gradientName)
        {
            arena = geometryArena ?? throw new ArgumentNullException(nameof(geometryArena));
            if (gradientSource == null)
                throw new InvalidOperationException("The UI Toolkit surface is not prepared.");
            gradientMaterial = arena.GetOrCreateGradientMaterial(gradientSource, gradientName);
            arena.TryGetRenderDrivenEligibility(out eligibility);
            int maximumVertices = arena.HasMorphIr
                ? Math.Max(arena.Header.MaxVertexCount, arena.MorphHeader.MaximumVertexCount)
                : arena.Header.MaxVertexCount;
            int maximumIndices = arena.HasMorphIr
                ? Math.Max(arena.Header.MaxIndexCount, arena.MorphHeader.MaximumIndexCount)
                : arena.Header.MaxIndexCount;
            sourceVertices = new LottieCanvasVertex[maximumVertices];
            sourceIndices = new uint[maximumIndices];
            // Paint boundaries may duplicate source vertices, but never more than one per index.
            presentationVertices = new Vertex[maximumIndices];
            presentationIndices = new ushort[maximumIndices];
            remap = new int[maximumVertices];
            stamps = new int[maximumVertices];
            if (eligibility != 0)
            {
                LottieBakedIrFrame first = LottieBakedIr.ReadFrame(arena.Bytes, arena.Header, 0);
                baseVertices = new LottieCanvasVertex[first.VertexCount];
                Array.Clear(layerCursors, 0, layerCursors.Length);
                for (int i = 0; i < first.VertexCount; i++)
                {
                    LottieCanvasVertex vertex = ReadVertex(first, i);
                    baseVertices[i] = vertex;
                    int layer = (int)vertex.LayerOwner;
                    if (IsDriven(layer)) layerCursors[layer]++;
                }
                for (int layer = 0; layer < 16; layer++)
                    baseLayerVertices[layer] = new int[layerCursors[layer]];
                Array.Clear(layerCursors, 0, layerCursors.Length);
                for (int i = 0; i < baseVertices.Length; i++)
                {
                    int layer = (int)baseVertices[i].LayerOwner;
                    if (IsDriven(layer)) baseLayerVertices[layer][layerCursors[layer]++] = i;
                }
            }
            displayedFrame = -1;
            layersDirty = true;
        }

        public void SetManagedLayer(int index, Vector4 transformRow0, Vector4 transformRow1, Vector4 style)
        {
            if ((uint)index >= 16u) throw new ArgumentOutOfRangeException(nameof(index));
            if (rows0[index] == transformRow0 && rows1[index] == transformRow1 && styles[index] == style)
                return;
            rows0[index] = transformRow0;
            rows1[index] = transformRow1;
            styles[index] = style;
            layersDirty = true;
        }

        public void PresentManaged(Mesh mesh, int frameIndex, bool useFrameSelection)
        {
            using var marker = PresentationMarker.Auto();
            if (arena == null) throw new InvalidOperationException("Managed UI Toolkit output was not prepared.");
            if (useFrameSelection)
            {
                if (displayedFrame == frameIndex && !layersDirty) return;
                LottieBakedIrFrame frame = LottieBakedIr.ReadFrame(arena.Bytes, arena.Header, frameIndex);
                sourceVertexCount = frame.VertexCount;
                sourceIndexCount = frame.IndexCount;
                Array.Clear(layerCursors, 0, layerCursors.Length);
                for (int i = 0; i < sourceVertexCount; i++)
                {
                    LottieCanvasVertex vertex = ReadVertex(frame, i);
                    int layer = (int)vertex.LayerOwner;
                    if (IsDriven(layer))
                    {
                        // Backend eligibility verifies each layer's vertex ordinals and topology
                        // against frame zero. Retain this frame's triangle order between layers.
                        int ordinal = layerCursors[layer]++;
                        if (ordinal >= baseLayerVertices[layer].Length)
                            throw new InvalidOperationException("Render-driven UI Toolkit geometry changed its validated vertex count.");
                        vertex = baseVertices[baseLayerVertices[layer][ordinal]];
                        Vector4 row0 = rows0[layer], row1 = rows1[layer], style = styles[layer];
                        float x = vertex.Position.x, y = vertex.Position.y;
                        vertex.Position.x = row0.x * x + row0.y * y + row0.z;
                        vertex.Position.y = row1.x * x + row1.y * y + row1.z;
                        if (vertex.GradientSelector != 0f)
                            vertex.Red = vertex.Green = vertex.Blue = 255;
                        if (row0.w > 1.5f)
                        {
                            vertex.Red = ToByte(style.x);
                            vertex.Green = ToByte(style.y);
                            vertex.Blue = ToByte(style.z);
                        }
                        vertex.Alpha = ToByte(vertex.Alpha / 255f * style.w);
                    }
                    sourceVertices[i] = vertex;
                }
                for (int i = 0; i < sourceIndexCount; i++)
                    sourceIndices[i] = LottieBakedIr.ReadUInt32(arena.Bytes,
                        arena.Header.IndexDataOffset + frame.IndexByteOffset + i * sizeof(uint));
                displayedFrame = frameIndex;
                layersDirty = false;
            }
            else
            {
                if (mesh == null || !mesh.isReadable || mesh.subMeshCount != 1)
                    throw new InvalidOperationException("UI Toolkit morph output requires one readable triangle mesh.");
                SubMeshDescriptor submesh = mesh.GetSubMesh(0);
                if (submesh.topology != MeshTopology.Triangles || submesh.indexCount % 3 != 0 ||
                    mesh.vertexCount > sourceVertices.Length || submesh.indexCount > sourceIndices.Length)
                    throw new InvalidOperationException("UI Toolkit morph output exceeds its validated geometry contract.");
                sourceVertexCount = mesh.vertexCount;
                sourceIndexCount = submesh.indexCount;
                using Mesh.MeshDataArray data = Mesh.AcquireReadOnlyMeshData(mesh);
                NativeArray<LottieCanvasVertex>.Copy(data[0].GetVertexData<LottieCanvasVertex>(),
                    0, sourceVertices, 0, sourceVertexCount);
                if (mesh.indexFormat == IndexFormat.UInt32)
                {
                    NativeArray<uint> indices = data[0].GetIndexData<uint>();
                    for (int i = 0; i < sourceIndexCount; i++)
                        sourceIndices[i] = checked(indices[submesh.indexStart + i] + (uint)submesh.baseVertex);
                }
                else
                {
                    NativeArray<ushort> indices = data[0].GetIndexData<ushort>();
                    for (int i = 0; i < sourceIndexCount; i++)
                        sourceIndices[i] = checked((uint)(indices[submesh.indexStart + i] + submesh.baseVertex));
                }
                displayedFrame = -1;
            }
            PresentTriangles();
        }

        private void PresentTriangles()
        {
            activeDrawCount = 0;
            VertexCount = 0;
            presentationVertexCount = presentationIndexCount = 0;
            int offset = 0;
            while (offset < sourceIndexCount)
            {
                int first = CheckedIndex(sourceIndices[offset]);
                int selector = checked((int)sourceVertices[first].GradientSelector);
                DrawElement draw = GetDraw(activeDrawCount++);
                draw.Begin(selector, gradientMaterial, selector == 0 ? null : Texture2D.whiteTexture);
                NextStamp();
                while (offset < sourceIndexCount)
                {
                    int a = CheckedIndex(sourceIndices[offset]);
                    int b = CheckedIndex(sourceIndices[offset + 1]);
                    int c = CheckedIndex(sourceIndices[offset + 2]);
                    float triangleSelector = sourceVertices[a].GradientSelector;
                    if (triangleSelector != sourceVertices[b].GradientSelector || triangleSelector != sourceVertices[c].GradientSelector)
                        throw new InvalidOperationException("A UI Toolkit triangle crosses gradient paints.");
                    int missing = stamps[a] == stamp ? 0 : 1;
                    if (b != a && stamps[b] != stamp) missing++;
                    if (c != a && c != b && stamps[c] != stamp) missing++;
                    if (triangleSelector != selector || draw.VertexCount + missing > MaximumVertices) break;
                    draw.AddIndex(MapVertex(draw, a));
                    draw.AddIndex(MapVertex(draw, b));
                    draw.AddIndex(MapVertex(draw, c));
                    offset += 3;
                }
                VertexCount += draw.VertexCount;
                draw.End();
            }
            DisableUnusedDraws();
        }

        private int CheckedIndex(uint value)
        {
            if (value >= sourceVertexCount)
                throw new InvalidOperationException("UI Toolkit geometry contains an out-of-range triangle index.");
            return (int)value;
        }

        private ushort MapVertex(DrawElement draw, int index)
        {
            if (stamps[index] == stamp) return (ushort)remap[index];
            LottieCanvasVertex source = sourceVertices[index];
            if (!math.all(math.isfinite(source.Position)) || !math.all(math.isfinite(source.GradientCoordinate)))
                throw new InvalidOperationException("UI Toolkit geometry contains a non-finite vertex.");
            ushort destination = (ushort)draw.VertexCount;
            stamps[index] = stamp;
            remap[index] = destination;
            draw.AddVertex(new Vertex
            {
                position = new Vector3(source.Position.x, source.Position.y, Vertex.nearZ),
                tint = new Color32(source.Red, source.Green, source.Blue, source.Alpha),
                uv = new Vector2(source.GradientCoordinate.x, source.GradientCoordinate.y)
            });
            return destination;
        }

        private void NextStamp()
        {
            stamp++;
            if (stamp != 0) return;
            Array.Clear(stamps, 0, stamps.Length);
            stamp = 1;
        }

        public void PrepareNative(LottieAsset asset, Texture texture)
        {
            if (asset == null) throw new ArgumentNullException(nameof(asset));
            if (texture == null) throw new ArgumentNullException(nameof(texture));
            PresentedAsset = asset;
            activeDrawCount = 1;
            DrawElement draw = GetDraw(0);
            draw.SetQuad(Color.white, texture);
            VertexCount = 4;
            DisableUnusedDraws();
        }

        public void PresentBackground(LottieAsset asset, Color color)
        {
            if (asset == null || !asset.IsValid || color.a <= 0f)
            {
                if (background != null) background.style.display = DisplayStyle.None;
                return;
            }
            if (PresentedAsset == null) PresentedAsset = asset;
            if (background == null)
            {
                background = new DrawElement(this) { name = "lottie-background" };
                owner.hierarchy.Insert(0, background);
            }
            background.SetQuad(color, null);
        }

        internal void Invalidate()
        {
            background?.MarkDirtyRepaint();
            for (int i = 0; i < activeDrawCount; i++) draws[i].MarkDirtyRepaint();
        }

        public void ClearOutput()
        {
            for (int i = 0; i < draws.Count; i++) draws[i].RemoveFromHierarchy();
            draws.Clear();
            background?.RemoveFromHierarchy();
            background = null;
            arena = null;
            gradientMaterial = null;
            sourceVertices = Array.Empty<LottieCanvasVertex>();
            baseVertices = Array.Empty<LottieCanvasVertex>();
            sourceIndices = Array.Empty<uint>();
            presentationVertices = Array.Empty<Vertex>();
            presentationIndices = Array.Empty<ushort>();
            presentationVertexCount = presentationIndexCount = 0;
            remap = stamps = Array.Empty<int>();
            for (int i = 0; i < baseLayerVertices.Length; i++) baseLayerVertices[i] = null;
            eligibility = 0;
            activeDrawCount = sourceVertexCount = sourceIndexCount = VertexCount = 0;
            displayedFrame = -1;
        }

        public void Dispose()
        {
            ClearOutput();
            gradientSource = null;
            PresentedAsset = null;
        }

        private DrawElement GetDraw(int index)
        {
            if (index == draws.Count)
            {
                var draw = new DrawElement(this) { name = "lottie-paint" };
                draws.Add(draw);
                owner.hierarchy.Insert((background != null ? 1 : 0) + index, draw);
            }
            return draws[index];
        }

        private void DisableUnusedDraws()
        {
            for (int i = activeDrawCount; i < draws.Count; i++) draws[i].Hide();
        }

        private bool IsDriven(int layer) => (uint)layer < 16u && (eligibility & (1 << layer)) != 0;
        private static byte ToByte(float value) => (byte)Mathf.Clamp(Mathf.RoundToInt(value * 255f), 0, 255);

        private LottieCanvasVertex ReadVertex(in LottieBakedIrFrame frame, int index)
        {
            int offset = arena.Header.VertexDataOffset + frame.VertexByteOffset + index * LottieBakedIr.PackedVertexStride;
            return new LottieCanvasVertex
            {
                Position = new float3(
                    arena.Header.PositionCenter.x + arena.Header.PositionExtent.x * LottieBakedIr.ReadInt16(arena.Bytes, offset) / 32767f,
                    arena.Header.PositionCenter.y + arena.Header.PositionExtent.y * LottieBakedIr.ReadInt16(arena.Bytes, offset + 2) / 32767f, 0),
                Red = arena.Bytes[offset + 4], Green = arena.Bytes[offset + 5],
                Blue = arena.Bytes[offset + 6], Alpha = arena.Bytes[offset + 7],
                LayerOwner = LottieBakedIr.ReadInt32(arena.Bytes, offset + 8),
                GradientCoordinate = new float2(LottieBakedIr.ReadSingle(arena.Bytes, offset + 12), LottieBakedIr.ReadSingle(arena.Bytes, offset + 16)),
                GradientSelector = LottieBakedIr.ReadInt32(arena.Bytes, offset + 20)
            };
        }

        private sealed class DrawElement : VisualElement
        {
            private readonly LottieUIToolkitRenderSurface surface;
            private int vertexStart;
            private int indexStart;
            private Color32 quadColor;
            private int indexCount;
            private Texture texture;
            private bool quad;
            private int selector = int.MinValue;
            private Material material;
            private Vector4 coordinateBounds;
            private Vector4 appliedCoordinateBounds;
            private int appliedSelector = int.MinValue;
            private Material appliedMaterial;
            internal int VertexCount { get; private set; }

            internal DrawElement(LottieUIToolkitRenderSurface surface)
            {
                this.surface = surface;
                pickingMode = PickingMode.Ignore;
                style.position = Position.Absolute;
                style.left = style.top = style.right = style.bottom = 0;
                generateVisualContent += Generate;
            }

            internal void Begin(int paint, Material sourceMaterial, Texture source)
            {
                quad = false;
                VertexCount = indexCount = 0;
                vertexStart = surface.presentationVertexCount;
                indexStart = surface.presentationIndexCount;
                texture = source;
                selector = paint;
                material = paint == 0 ? null : sourceMaterial;
                coordinateBounds = new Vector4(float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
                style.display = DisplayStyle.Flex;
            }

            internal void AddVertex(Vertex vertex)
            {
                surface.presentationVertices[surface.presentationVertexCount++] = vertex;
                VertexCount++;
                coordinateBounds.x = Mathf.Min(coordinateBounds.x, vertex.uv.x);
                coordinateBounds.y = Mathf.Min(coordinateBounds.y, vertex.uv.y);
                coordinateBounds.z = Mathf.Max(coordinateBounds.z, vertex.uv.x);
                coordinateBounds.w = Mathf.Max(coordinateBounds.w, vertex.uv.y);
            }

            internal void AddIndex(ushort index)
            {
                surface.presentationIndices[surface.presentationIndexCount++] = index;
                indexCount++;
            }

            internal void End()
            {
                coordinateBounds.z = Mathf.Max(0.000001f, coordinateBounds.z - coordinateBounds.x);
                coordinateBounds.w = Mathf.Max(0.000001f, coordinateBounds.w - coordinateBounds.y);
                if (appliedSelector != selector || appliedMaterial != material ||
                    appliedCoordinateBounds != coordinateBounds)
                {
                    var definition = new MaterialDefinition(material);
                    if (material != null)
                    {
                        definition.SetFloat("_LottieGradientSelector", selector);
                        definition.SetVector("_LottieGradientCoordinateBounds", coordinateBounds);
                    }
                    style.unityMaterial = new StyleMaterialDefinition(definition);
                    appliedSelector = selector;
                    appliedMaterial = material;
                    appliedCoordinateBounds = coordinateBounds;
                }
                MarkDirtyRepaint();
            }

            internal void SetQuad(Color color, Texture source)
            {
                Begin(0, null, source);
                quad = true;
                quadColor = color;
                coordinateBounds = new Vector4(0, 0, 1, 1);
                VertexCount = 4;
                indexCount = 6;
                End();
            }

            internal void Hide()
            {
                texture = null;
                style.display = DisplayStyle.None;
            }

            private void Generate(MeshGenerationContext context)
            {
                using var marker = MeshGenerationMarker.Auto();
                LottieAsset asset = surface.PresentedAsset;
                Rect rect = surface.owner.DrawingRect;
                if (asset == null || VertexCount == 0 || rect.width <= 0 || rect.height <= 0) return;
                context.AllocateTempMesh(VertexCount, indexCount,
                    out NativeSlice<Vertex> meshVertices, out NativeSlice<ushort> meshIndices);
                Vector2 origin = surface.owner.ChangeCoordinatesTo(this, rect.position);
                Vector2 right = surface.owner.ChangeCoordinatesTo(this, rect.position + Vector2.right) - origin;
                Vector2 down = surface.owner.ChangeCoordinatesTo(this, rect.position + Vector2.up) - origin;
                Color tint = surface.owner.Tint;
                for (int i = 0; i < VertexCount; i++)
                {
                    Vertex vertex = quad ? new Vertex
                    {
                        tint = quadColor,
                        uv = new Vector2(i == 0 || i == 3 ? 0 : 1, i < 2 ? 0 : 1)
                    } : surface.presentationVertices[vertexStart + i];
                    if (quad)
                    {
                        vertex.position = new Vector3(i == 0 || i == 3 ? rect.xMin : rect.xMax,
                            i < 2 ? rect.yMin : rect.yMax, Vertex.nearZ);
                    }
                    else
                    {
                        vertex.position = new Vector3(
                            rect.x + (vertex.position.x * 100f / asset.Width + 0.5f) * rect.width,
                            rect.y + (0.5f - vertex.position.y * 100f / asset.Height) * rect.height, Vertex.nearZ);
                    }
                    Vector2 local = origin + right * (vertex.position.x - rect.x) +
                                    down * (vertex.position.y - rect.y);
                    vertex.position = new Vector3(local.x, local.y, Vertex.nearZ);
                    if (selector != 0)
                    {
                        vertex.uv = new Vector2((vertex.uv.x - coordinateBounds.x) / coordinateBounds.z,
                            (vertex.uv.y - coordinateBounds.y) / coordinateBounds.w);
                    }
                    vertex.tint = (Color)vertex.tint * tint;
                    meshVertices[i] = vertex;
                }
                for (int i = 0; i < indexCount; i++)
                    meshIndices[i] = quad ? QuadIndices[i] : surface.presentationIndices[indexStart + i];
#if UNITY_6000_5_OR_NEWER
                // Gradient coordinates travel in uv, so the dynamic atlas must not remap them.
                context.DrawMesh(meshVertices, meshIndices, texture, TextureOptions.SkipDynamicAtlas);
#else
                // TextureOptions is internal before Unity 6000.5.
                context.DrawMesh(meshVertices, meshIndices, texture);
#endif
            }
        }
    }
}
