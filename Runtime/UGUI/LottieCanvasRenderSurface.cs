using System;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace BabyCheese.Lottie.UGUI
{
    internal sealed class LottieCanvasRenderSurface : ILottieRenderSurface, IDisposable
    {
#if ENABLE_PROFILER
        private static readonly ProfilerMarker SubmissionMarker =
            new ProfilerMarker(
                ProfilerCategory.Scripts,
                "Lottie.UGUI.MaterialTextureSubmission");
        private static int profiledMaterialSubmissionCount;
#endif

        private const string MaterialResourcePath = "BabyCheese/LottieUI";
        private const string NativeMaterialResourcePath = "BabyCheese/LottieUINative";
        private const string CompatibleShaderName = "BabyCheese/Lottie/UI";
        private const int MaximumRenderDrivenLayers = 16;

        private static readonly int GradientAtlasPropertyId =
            Shader.PropertyToID("_LottieGradientAtlas");
        private static readonly int MainTexturePropertyId = Shader.PropertyToID("_MainTex");
        private static readonly int UseTexturePropertyId = Shader.PropertyToID("_UseTexture");
        private readonly LottieGraphic owner;
        private readonly List<LottieCanvasChunkGraphic> contentGraphics =
            new List<LottieCanvasChunkGraphic>();
        private readonly Vector4[] layerRows0 = new Vector4[MaximumRenderDrivenLayers];
        private readonly Vector4[] layerRows1 = new Vector4[MaximumRenderDrivenLayers];
        private readonly Vector4[] layerStyles = new Vector4[MaximumRenderDrivenLayers];
        private readonly LottieCanvasVertex[] backgroundVertices = new LottieCanvasVertex[4];
        private readonly ushort[] backgroundIndices = { 0, 2, 1, 0, 3, 2 };

        private LottieAsset asset;
        private LottieGeometryArena geometryArena;
        private Material preparedMaterial;
        private Material managedMaterial;
        private Material nativeMaterial;
        private bool ownsNativeMaterial;
        private bool usesMaterialOverride;
        private LottieCanvasDynamicMesh renderDrivenMesh;
        private LottieCanvasDynamicMesh morphMesh;
        private Mesh nativeQuad;
        private LottieCanvasChunkGraphic backgroundGraphic;
        private Mesh backgroundMesh;
        private Mesh[] staticMeshes = Array.Empty<Mesh>();
        private int staticMeshCount;
        private int displayedFrame = -1;
        private bool renderDrivenDirty;
        private Color32 appliedBackgroundColor;
        private int backgroundWidth = -1;
        private int backgroundHeight = -1;
        private string canvasMeshName = "Lottie Canvas";

        internal LottieCanvasRenderSurface(LottieGraphic owner)
        {
            this.owner = owner != null ? owner : throw new ArgumentNullException(nameof(owner));
        }

        public bool RequiresSharedFrameMesh => false;

        internal int VertexCount
        {
            get
            {
                var count = 0;
                for (var index = 0; index < contentGraphics.Count; index++)
                {
                    if (contentGraphics[index].gameObject.activeSelf &&
                        contentGraphics[index].DirectMesh != null)
                    {
                        count += contentGraphics[index].DirectMesh.GetSubMesh(0).vertexCount;
                    }
                }
                return count;
            }
        }

        internal int MeshSubmissionCount
        {
            get
            {
                var count = backgroundGraphic != null ? backgroundGraphic.MeshSubmissionCount : 0;
                for (var index = 0; index < contentGraphics.Count; index++)
                    count += contentGraphics[index].MeshSubmissionCount;
                return count;
            }
        }

        internal int VertexUploadCount =>
            (renderDrivenMesh?.VertexUploadCount ?? 0) + (morphMesh?.VertexUploadCount ?? 0);
        internal long VertexUploadBytes =>
            (renderDrivenMesh?.VertexUploadBytes ?? 0L) + (morphMesh?.VertexUploadBytes ?? 0L);
        internal int IndexUploadCount =>
            (renderDrivenMesh?.IndexUploadCount ?? 0) + (morphMesh?.IndexUploadCount ?? 0);
        internal long IndexUploadBytes =>
            (renderDrivenMesh?.IndexUploadBytes ?? 0L) + (morphMesh?.IndexUploadBytes ?? 0L);
        internal int MaterialSubmissionCount { get; private set; }
        internal bool HasMorphStagingMesh => morphMesh != null;
        internal int CachedFrameCount => geometryArena?.CachedCanvasFrameCount ?? 0;
        internal int CachedFrameMeshCount => geometryArena?.CachedCanvasFrameMeshCount ?? 0;
        internal bool HasSharedFrameMesh => geometryArena?.HasSharedFrameMesh ?? false;

        internal int TextureSubmissionCount
        {
            get
            {
                var count = 0;
                for (var index = 0; index < contentGraphics.Count; index++)
                    count += contentGraphics[index].TextureSubmissionCount;
                return count;
            }
        }

        internal int VertexDirtyCount
        {
            get
            {
                var count = backgroundGraphic != null ? backgroundGraphic.VertexDirtyCount : 0;
                for (var index = 0; index < contentGraphics.Count; index++)
                    count += contentGraphics[index].VertexDirtyCount;
                return count;
            }
        }

        internal int MaterialDirtyCount
        {
            get
            {
                var count = backgroundGraphic != null ? backgroundGraphic.MaterialDirtyCount : 0;
                for (var index = 0; index < contentGraphics.Count; index++)
                    count += contentGraphics[index].MaterialDirtyCount;
                return count;
            }
        }

        internal int LayoutDirtyCount
        {
            get
            {
                var count = backgroundGraphic != null ? backgroundGraphic.LayoutDirtyCount : 0;
                for (var index = 0; index < contentGraphics.Count; index++)
                    count += contentGraphics[index].LayoutDirtyCount;
                return count;
            }
        }

        internal LottieAsset PresentedAsset => asset;

        public bool Prepare(LottieAsset candidate)
        {
            ClearOutput();
            ReleaseDynamicMeshes();
            asset = candidate;
            canvasMeshName = candidate != null ? candidate.name + " Canvas" : "Lottie Canvas";
            geometryArena = null;
            preparedMaterial = null;
            managedMaterial = null;
            usesMaterialOverride = false;
            EnsureCanvasChannels();
            ApplyLayout();
            ApplyGraphicState();
            if (candidate == null || !candidate.IsValid)
                return false;

            Material packageMaterial = Resources.Load<Material>(MaterialResourcePath);
            if (packageMaterial == null)
            {
                Debug.LogError(
                    $"The package UGUI material resource '{MaterialResourcePath}' is missing.",
                    owner);
                return false;
            }
            if (!IsCompatibleMaterial(packageMaterial, out string packageFailure))
            {
                Debug.LogError(
                    $"The package UGUI material resource '{MaterialResourcePath}' is incompatible: " +
                    packageFailure,
                    owner);
                return false;
            }

            Material candidateOverride = owner.MaterialOverride;
            if (candidateOverride != null &&
                !IsCompatibleMaterial(candidateOverride, out string overrideFailure))
            {
                owner.WarnIncompatibleMaterial(candidateOverride, overrideFailure);
                candidateOverride = null;
            }
            preparedMaterial = candidateOverride != null ? candidateOverride : packageMaterial;
            usesMaterialOverride = candidateOverride != null;
            return true;
        }

        public void PrepareManaged(
            LottieGeometryArena arena,
            Mesh aggregateMesh,
            string gradientName)
        {
            geometryArena = arena ?? throw new ArgumentNullException(nameof(arena));
            if (preparedMaterial == null)
                throw new InvalidOperationException("The Lottie Canvas material is not prepared.");

            managedMaterial = geometryArena.GetOrCreateGradientMaterial(
                preparedMaterial,
                gradientName);
            ushort eligibility = 0;
            geometryArena.TryGetRenderDrivenEligibility(out eligibility);
            try
            {
                if (eligibility != 0)
                {
                    renderDrivenMesh = LottieCanvasDynamicMesh.CreateRenderDriven(
                        geometryArena,
                        eligibility);
                    renderDrivenDirty = true;
                }
            }
            catch
            {
                ReleaseDynamicMeshes();
                throw;
            }
            displayedFrame = -1;
            ApplyGraphicState();
        }

        public void SetManagedLayer(
            int index,
            Vector4 transformRow0,
            Vector4 transformRow1,
            Vector4 style)
        {
            if ((uint)index >= MaximumRenderDrivenLayers)
                throw new ArgumentOutOfRangeException(nameof(index));
            if (layerRows0[index] == transformRow0 &&
                layerRows1[index] == transformRow1 &&
                layerStyles[index] == style)
            {
                return;
            }
            layerRows0[index] = transformRow0;
            layerRows1[index] = transformRow1;
            layerStyles[index] = style;
            renderDrivenDirty = true;
        }

        public void PresentManaged(Mesh mesh, int frameIndex, bool useFrameSelection)
        {
            if (geometryArena == null || managedMaterial == null)
                throw new InvalidOperationException("Managed Canvas output was not prepared.");

            if (!useFrameSelection)
            {
                if (mesh == null)
                    throw new ArgumentNullException(nameof(mesh));
                if (morphMesh == null)
                {
                    morphMesh = new LottieCanvasDynamicMesh(
                        geometryArena.HasMorphIr
                            ? Mathf.Max(
                                geometryArena.Header.MaxVertexCount,
                                geometryArena.MorphHeader.MaximumVertexCount)
                            : geometryArena.Header.MaxVertexCount,
                        geometryArena.HasMorphIr
                            ? Mathf.Max(
                                geometryArena.Header.MaxIndexCount,
                                geometryArena.MorphHeader.MaximumIndexCount)
                            : geometryArena.Header.MaxIndexCount);
                }
                morphMesh.UpdateFromMesh(mesh);
                ReleaseDisplayedFrame();
                displayedFrame = -1;
                PresentMorphMeshes();
                return;
            }

            ushort eligibility = 0;
            geometryArena.TryGetRenderDrivenEligibility(out eligibility);
            if (displayedFrame != frameIndex)
            {
                // Acquire before releasing so the displayed frame stays
                // referenced and its slot can never be recycled into meshes
                // still submitted to the CanvasRenderers.
                staticMeshes = geometryArena.GetOrCreateCanvasFrameMeshes(
                    frameIndex,
                    eligibility,
                    canvasMeshName,
                    out staticMeshCount);
                ReleaseDisplayedFrame();
                displayedFrame = frameIndex;
            }
            var renderDrivenUpdated = false;
            if (renderDrivenMesh != null && renderDrivenDirty)
            {
                renderDrivenUpdated = renderDrivenMesh.UpdateRenderDriven(
                    layerRows0,
                    layerRows1,
                    layerStyles);
                renderDrivenDirty = false;
            }
            PresentBakedMeshes(renderDrivenUpdated);
        }

        public void PrepareNative(LottieAsset candidate, Texture texture)
        {
            if (candidate == null)
                throw new ArgumentNullException(nameof(candidate));
            if (texture == null)
                throw new ArgumentNullException(nameof(texture));
            if (preparedMaterial == null)
                throw new InvalidOperationException("The Lottie Canvas material is not prepared.");

            ReleaseNativePresentation();
            if (usesMaterialOverride)
            {
                nativeMaterial = new Material(preparedMaterial)
                {
                    name = $"{preparedMaterial.name} (Native Lottie Canvas)",
                    hideFlags = HideFlags.DontSave
                };
                nativeMaterial.SetFloat(UseTexturePropertyId, 1f);
                ownsNativeMaterial = true;
            }
            else
            {
                nativeMaterial = Resources.Load<Material>(NativeMaterialResourcePath);
                if (nativeMaterial == null)
                {
                    throw new InvalidOperationException(
                        $"The package UGUI native material resource '{NativeMaterialResourcePath}' is missing.");
                }
                if (!IsCompatibleMaterial(nativeMaterial, out string failure) ||
                    nativeMaterial.GetFloat(UseTexturePropertyId) <= 0.5f)
                {
                    if (string.IsNullOrEmpty(failure))
                        failure = "native texture mode is disabled";
                    nativeMaterial = null;
                    throw new InvalidOperationException(
                        $"The package UGUI native material resource '{NativeMaterialResourcePath}' " +
                        $"is incompatible: {failure}");
                }
            }

            nativeQuad = CreateNativeQuad(candidate);
            LottieCanvasChunkGraphic graphic = EnsureContentGraphic(0);
            if (!graphic.gameObject.activeSelf)
                graphic.gameObject.SetActive(true);
            graphic.SetDirectTexture(texture);
            graphic.SetDirectMesh(nativeQuad);
            ApplyGraphicState(graphic);
            DisableContentAfter(1);
        }

        public void PresentBackground(LottieAsset candidate, Color color)
        {
            Color32 nextColor = color;
            if (candidate == null || !candidate.IsValid || nextColor.a == 0)
            {
                if (backgroundGraphic != null)
                    backgroundGraphic.gameObject.SetActive(false);
                return;
            }

            EnsureBackgroundGraphic();
            bool geometryChanged = backgroundWidth != candidate.Width ||
                                   backgroundHeight != candidate.Height;
            bool colorChanged = appliedBackgroundColor.r != nextColor.r ||
                                appliedBackgroundColor.g != nextColor.g ||
                                appliedBackgroundColor.b != nextColor.b ||
                                appliedBackgroundColor.a != nextColor.a;
            if (geometryChanged || colorChanged || backgroundMesh == null)
            {
                bool alreadyPresented = backgroundMesh != null &&
                                        backgroundGraphic.DirectMesh == backgroundMesh;
                UpdateBackgroundMesh(candidate, nextColor);
                backgroundGraphic.SetDirectMesh(backgroundMesh);
                if (alreadyPresented)
                    backgroundGraphic.ResubmitMesh();
            }
            backgroundGraphic.gameObject.SetActive(true);
            ApplyGraphicState(backgroundGraphic);
            ApplyLayout(backgroundGraphic.rectTransform);
        }

        public void ClearOutput()
        {
            ReleaseDisplayedFrame();
            staticMeshes = Array.Empty<Mesh>();
            staticMeshCount = 0;
            displayedFrame = -1;
            for (var index = 0; index < contentGraphics.Count; index++)
            {
                contentGraphics[index].ClearDirectTexture();
                contentGraphics[index].ClearDirectMesh();
                contentGraphics[index].gameObject.SetActive(false);
            }
            if (backgroundGraphic != null)
            {
                backgroundGraphic.ClearDirectMesh();
                backgroundGraphic.gameObject.SetActive(false);
            }
            ReleaseNativePresentation();
        }

        internal void ApplyLayout()
        {
            if (backgroundGraphic != null)
                ApplyLayout(backgroundGraphic.rectTransform);
            for (var index = 0; index < contentGraphics.Count; index++)
                ApplyLayout(contentGraphics[index].rectTransform);
        }

        internal void ApplyGraphicState()
        {
            if (backgroundGraphic != null)
                ApplyGraphicState(backgroundGraphic);
            for (var index = 0; index < contentGraphics.Count; index++)
                ApplyGraphicState(contentGraphics[index]);
        }

        internal static bool IsCompatibleMaterial(Material material, out string failure)
        {
            failure = string.Empty;
            if (material == null)
            {
                failure = "the material is null";
                return false;
            }
            if (material.shader == null || material.shader.name != CompatibleShaderName)
            {
                failure = $"shader must be '{CompatibleShaderName}'";
                return false;
            }
            if (!material.HasProperty(MainTexturePropertyId) ||
                !material.HasProperty(GradientAtlasPropertyId) ||
                !material.HasProperty(UseTexturePropertyId))
            {
                failure = "shader is missing the Lottie texture, mode, or gradient properties";
                return false;
            }
            return true;
        }

        public void Dispose()
        {
            ClearOutput();
            ReleaseDynamicMeshes();
            DestroyUnityObject(backgroundMesh);
            backgroundMesh = null;
            for (var index = contentGraphics.Count - 1; index >= 0; index--)
                DestroyUnityObject(contentGraphics[index].gameObject);
            contentGraphics.Clear();
            if (backgroundGraphic != null)
                DestroyUnityObject(backgroundGraphic.gameObject);
            backgroundGraphic = null;
            asset = null;
            geometryArena = null;
            preparedMaterial = null;
            managedMaterial = null;
            usesMaterialOverride = false;
        }

        private void PresentBakedMeshes(bool renderDrivenUpdated)
        {
            int dynamicCount = renderDrivenMesh?.ActiveChunkCount ?? 0;
            int required = staticMeshCount + dynamicCount;
            for (var index = 0; index < staticMeshCount; index++)
                SetContentMesh(index, staticMeshes[index], false);
            for (var index = 0; index < dynamicCount; index++)
            {
                SetContentMesh(
                    staticMeshCount + index,
                    renderDrivenMesh.GetChunk(index),
                    renderDrivenUpdated);
            }
            DisableContentAfter(required);
        }

        private void PresentMorphMeshes()
        {
            int required = morphMesh.ActiveChunkCount;
            for (var index = 0; index < required; index++)
                SetContentMesh(index, morphMesh.GetChunk(index), true);
            DisableContentAfter(required);
        }

        private void SetContentMesh(int index, Mesh mesh, bool resubmitChangedBuffer)
        {
            LottieCanvasChunkGraphic graphic = EnsureContentGraphic(index);
            if (!graphic.gameObject.activeSelf)
                graphic.gameObject.SetActive(true);
            bool alreadyPresented = graphic.DirectMesh == mesh;
            graphic.SetDirectMesh(mesh);
            if (alreadyPresented && resubmitChangedBuffer)
                graphic.ResubmitMesh();
            ApplyGraphicState(graphic);
        }

        private void DisableContentAfter(int activeCount)
        {
            for (var index = activeCount; index < contentGraphics.Count; index++)
            {
                contentGraphics[index].ClearDirectMesh();
                contentGraphics[index].gameObject.SetActive(false);
            }
        }

        private LottieCanvasChunkGraphic EnsureContentGraphic(int index)
        {
            while (contentGraphics.Count <= index)
            {
                LottieCanvasChunkGraphic graphic = CreateGraphic(
                    $"Lottie Canvas Chunk {contentGraphics.Count}");
                graphic.transform.SetSiblingIndex(contentGraphics.Count + 1);
                contentGraphics.Add(graphic);
                ApplyLayout(graphic.rectTransform);
            }
            return contentGraphics[index];
        }

        private void EnsureBackgroundGraphic()
        {
            if (backgroundGraphic != null)
                return;
            backgroundGraphic = CreateGraphic("Lottie Canvas Background");
            backgroundGraphic.transform.SetAsFirstSibling();
        }

        private LottieCanvasChunkGraphic CreateGraphic(string name)
        {
            var gameObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer));
            gameObject.hideFlags = HideFlags.HideAndDontSave;
            gameObject.transform.SetParent(owner.transform, false);
            var graphic = gameObject.AddComponent<LottieCanvasChunkGraphic>();
            graphic.raycastTarget = false;
            graphic.maskable = true;
            ApplyGraphicState(graphic);
            return graphic;
        }

        private void ApplyGraphicState(LottieCanvasChunkGraphic graphic)
        {
            if (graphic == null)
                return;
            Color effectiveTint = owner.color * owner.canvasRenderer.GetColor();
            if (graphic.canvasRenderer.GetColor() != effectiveTint)
                graphic.canvasRenderer.SetColor(effectiveTint);
            Material next = graphic == backgroundGraphic
                ? preparedMaterial
                : nativeMaterial != null
                    ? nativeMaterial
                    : managedMaterial != null
                        ? managedMaterial
                        : preparedMaterial;
            if (next != null && graphic.material != next)
            {
#if ENABLE_PROFILER
                using (SubmissionMarker.Auto())
#endif
                    graphic.material = next;
                MaterialSubmissionCount++;
                RecordMaterialSubmission();
            }
        }

        private void ApplyLayout(RectTransform child)
        {
            if (child == null || asset == null || asset.Width <= 0 || asset.Height <= 0)
                return;
            Rect rect = owner.rectTransform.rect;
            float scaleX = rect.width / asset.Width;
            float scaleY = rect.height / asset.Height;
            if (owner.PreserveAspect)
            {
                float scale = Mathf.Min(scaleX, scaleY);
                scaleX = scale;
                scaleY = scale;
            }
            child.anchorMin = new Vector2(0.5f, 0.5f);
            child.anchorMax = new Vector2(0.5f, 0.5f);
            child.pivot = new Vector2(0.5f, 0.5f);
            child.anchoredPosition = Vector2.zero;
            child.sizeDelta = new Vector2(asset.Width, asset.Height);
            child.localScale = new Vector3(scaleX * 100f, scaleY * 100f, 1f);
            child.localRotation = Quaternion.identity;
        }

        internal void EnsureCanvasChannels()
        {
            Canvas rootCanvas = owner.canvas;
            if (rootCanvas == null)
                return;
            const AdditionalCanvasShaderChannels required =
                AdditionalCanvasShaderChannels.TexCoord1 |
                AdditionalCanvasShaderChannels.TexCoord2 |
                AdditionalCanvasShaderChannels.TexCoord3;
            rootCanvas.additionalShaderChannels |= required;
        }

        private void UpdateBackgroundMesh(LottieAsset candidate, Color32 color)
        {
            if (backgroundMesh == null)
            {
                backgroundMesh = new Mesh
                {
                    name = $"{candidate.name} Canvas Background",
                    hideFlags = HideFlags.DontSave,
                    indexFormat = IndexFormat.UInt16
                };
                backgroundMesh.SetVertexBufferParams(4, LottieCanvasFrameMeshCache.VertexLayout);
                backgroundMesh.SetIndexBufferParams(6, IndexFormat.UInt16);
                backgroundMesh.SetIndexBufferData(backgroundIndices, 0, 0, 6);
            }
            float halfWidth = candidate.Width / 200f;
            float halfHeight = candidate.Height / 200f;
            SetBackgroundVertex(0, -halfWidth, halfHeight, color);
            SetBackgroundVertex(1, halfWidth, halfHeight, color);
            SetBackgroundVertex(2, halfWidth, -halfHeight, color);
            SetBackgroundVertex(3, -halfWidth, -halfHeight, color);
            backgroundMesh.SetVertexBufferData(backgroundVertices, 0, 0, 4);
            var bounds = new Bounds(Vector3.zero, new Vector3(halfWidth * 2f, halfHeight * 2f, 0f));
            backgroundMesh.subMeshCount = 1;
            backgroundMesh.SetSubMesh(
                0,
                new SubMeshDescriptor(0, 6, MeshTopology.Triangles)
                {
                    baseVertex = 0,
                    firstVertex = 0,
                    vertexCount = 4,
                    bounds = bounds
                });
            backgroundMesh.bounds = bounds;
            backgroundWidth = candidate.Width;
            backgroundHeight = candidate.Height;
            appliedBackgroundColor = color;
        }

        private void SetBackgroundVertex(int index, float x, float y, Color32 color)
        {
            backgroundVertices[index] = new LottieCanvasVertex
            {
                Position = new Unity.Mathematics.float3(x, y, 0f),
                Red = color.r,
                Green = color.g,
                Blue = color.b,
                Alpha = color.a
            };
        }

        private void ReleaseDynamicMeshes()
        {
            renderDrivenMesh?.Dispose();
            renderDrivenMesh = null;
            morphMesh?.Dispose();
            morphMesh = null;
            renderDrivenDirty = false;
        }

        private void ReleaseDisplayedFrame()
        {
            if (displayedFrame >= 0)
                geometryArena?.ReleaseCanvasFrameMeshes(displayedFrame);
        }

        private void ReleaseNativePresentation()
        {
            DestroyUnityObject(nativeQuad);
            nativeQuad = null;
            if (ownsNativeMaterial)
                DestroyUnityObject(nativeMaterial);
            nativeMaterial = null;
            ownsNativeMaterial = false;
        }

        private static Mesh CreateNativeQuad(LottieAsset candidate)
        {
            float halfWidth = candidate.Width / 200f;
            float halfHeight = candidate.Height / 200f;
            var mesh = new Mesh
            {
                name = $"{candidate.name} (ThorVG Canvas Quad)",
                hideFlags = HideFlags.DontSave,
                vertices = new[]
                {
                    new Vector3(-halfWidth, -halfHeight),
                    new Vector3(halfWidth, -halfHeight),
                    new Vector3(halfWidth, halfHeight),
                    new Vector3(-halfWidth, halfHeight)
                },
                uv = new[]
                {
                    new Vector2(0f, 1f),
                    new Vector2(1f, 1f),
                    new Vector2(1f, 0f),
                    new Vector2(0f, 0f)
                },
                colors32 = new[]
                {
                    new Color32(255, 255, 255, 255),
                    new Color32(255, 255, 255, 255),
                    new Color32(255, 255, 255, 255),
                    new Color32(255, 255, 255, 255)
                },
                triangles = new[] { 0, 2, 1, 0, 3, 2 }
            };
            mesh.RecalculateBounds();
            return mesh;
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

        [System.Diagnostics.Conditional("ENABLE_PROFILER")]
        private static void RecordMaterialSubmission()
        {
#if ENABLE_PROFILER
            profiledMaterialSubmissionCount++;
#endif
        }
    }
}
