using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BabyCheese.Lottie
{
    internal sealed class LottieWorldRenderSurface : ILottieRenderSurface
    {
        public bool RequiresSharedFrameMesh => true;
        private const float PixelsPerUnit = 100f;
        private const string DefaultUnlitMaterialResourcePath = "BabyCheese/LottieDefault";
        private const string DefaultLitMaterialResourcePath = "BabyCheese/LottieLit";
        private const string CompatibleShaderName = "BabyCheese/Lottie/Unlit";
        private const string LitShaderKeyword = "_LOTTIE_LIT";
        private const int MaximumRenderDrivenLayers = 16;

        private static readonly int OpacityPropertyId = Shader.PropertyToID("_Opacity");
        private static readonly int MainTexturePropertyId = Shader.PropertyToID("_MainTex");
        private static readonly int UseTexturePropertyId = Shader.PropertyToID("_UseTexture");
        private static readonly int LitPropertyId = Shader.PropertyToID("_LottieLit");
        private static readonly int GradientAtlasPropertyId =
            Shader.PropertyToID("_LottieGradientAtlas");
        private static readonly int FramePropertyId = Shader.PropertyToID("_LottieFrame");
        private static readonly int FrameSelectionPropertyId =
            Shader.PropertyToID("_LottieUseFrameSelection");
        private static readonly int[] LayerRow0PropertyIds =
            CreateLayerPropertyIds("_LottieLayerRow0_");
        private static readonly int[] LayerRow1PropertyIds =
            CreateLayerPropertyIds("_LottieLayerRow1_");
        private static readonly int[] LayerStylePropertyIds =
            CreateLayerPropertyIds("_LottieLayerStyle_");
        private static readonly int[] BackgroundTriangles = { 0, 2, 1, 0, 3, 2 };
        private static readonly Vector2[] BackgroundUvs =
        {
            new Vector2(0f, 1f),
            new Vector2(1f, 1f),
            new Vector2(1f, 0f),
            new Vector2(0f, 0f)
        };

        private readonly LottieRenderer owner;
        private readonly MaterialPropertyBlock materialProperties = new MaterialPropertyBlock();
        private readonly Vector3[] backgroundVertices = new Vector3[4];
        private readonly Color32[] backgroundVertexColors = new Color32[4];
        private MeshFilter meshFilter;
        private MeshRenderer meshRenderer;
        private Material preparedMaterial;
        private bool ownsPreparedMaterial;
        private Material lastMaterialOverride;
        private Material warnedMaterialOverride;
        private Material managedSourceMaterial;
        private Material managedGradientMaterial;
        private Mesh presentedMesh;
        private Mesh nativeQuad;
        private GameObject backgroundObject;
        private Mesh backgroundMesh;
        private MeshRenderer backgroundRenderer;
        private MaterialPropertyBlock backgroundProperties;
        private int backgroundAssetWidth = -1;
        private int backgroundAssetHeight = -1;
        private Color32 appliedBackgroundColor;
        private bool hasAppliedBackgroundColor;

        internal LottieWorldRenderSurface(LottieRenderer owner)
        {
            this.owner = owner != null ? owner : throw new ArgumentNullException(nameof(owner));
        }

        internal MeshFilter MeshFilter
        {
            get
            {
                CacheComponents();
                return meshFilter;
            }
        }

        internal MeshRenderer MeshRenderer
        {
            get
            {
                CacheComponents();
                return meshRenderer;
            }
        }

        internal int VertexCount => MeshFilter.sharedMesh != null
            ? MeshFilter.sharedMesh.vertexCount
            : 0;

        public bool Prepare(LottieAsset asset)
        {
            ClearOutput();
            ReleasePreparedMaterial();
            CacheComponents();
            ApplySettings();
            SetBackgroundEnabled(false);
            if (asset == null || !asset.IsValid)
                return false;

            Material source = owner.SerializedMaterialOverride;
            if (source != lastMaterialOverride)
            {
                lastMaterialOverride = source;
                warnedMaterialOverride = null;
            }
            if (source != null && !IsCompatibleMaterial(source, out string overrideFailure))
            {
                if (warnedMaterialOverride != source)
                {
                    warnedMaterialOverride = source;
                    Debug.LogWarning(
                        $"Lottie material override '{source.name}' is incompatible: {overrideFailure}. " +
                        "Using the package material so frame selection, gradients, native textures, " +
                        "premultiplied alpha, and lighting remain correct.",
                        owner);
                }
                source = null;
            }

            LottieLightingMode lightingMode = owner.SerializedLightingMode;
            if (source == null)
            {
                string resourcePath = lightingMode == LottieLightingMode.Lit
                    ? DefaultLitMaterialResourcePath
                    : DefaultUnlitMaterialResourcePath;
                source = Resources.Load<Material>(resourcePath);
                if (source == null)
                {
                    Debug.LogError(
                        $"The package material resource '{resourcePath}' is missing.",
                        owner);
                    return false;
                }
                if (!IsCompatibleMaterial(source, out string packageFailure))
                {
                    Debug.LogError(
                        $"The package material resource '{resourcePath}' is incompatible: {packageFailure}.",
                        owner);
                    return false;
                }

                preparedMaterial = source;
                ownsPreparedMaterial = false;
            }
            else
            {
                preparedMaterial = new Material(source)
                {
                    name = $"{source.name} ({lightingMode} Lottie Runtime)",
                    hideFlags = HideFlags.DontSave,
                    enableInstancing = true
                };
                ownsPreparedMaterial = true;
                preparedMaterial.SetFloat(
                    LitPropertyId,
                    lightingMode == LottieLightingMode.Lit ? 1f : 0f);
                if (lightingMode == LottieLightingMode.Lit)
                    preparedMaterial.EnableKeyword(LitShaderKeyword);
                else
                    preparedMaterial.DisableKeyword(LitShaderKeyword);
            }

            meshRenderer.sharedMaterial = preparedMaterial;
            return true;
        }

        public void PrepareManaged(
            LottieGeometryArena geometryArena,
            Mesh sharedFrameMesh,
            string gradientName)
        {
            if (geometryArena == null)
                throw new ArgumentNullException(nameof(geometryArena));
            if (sharedFrameMesh == null)
                throw new ArgumentNullException(nameof(sharedFrameMesh));
            CacheComponents();
            managedSourceMaterial = meshRenderer.sharedMaterial;
            if (managedSourceMaterial == null)
                throw new InvalidOperationException("The assigned Lottie world material is missing.");
            managedGradientMaterial = geometryArena.GetOrCreateGradientMaterial(
                managedSourceMaterial,
                gradientName);
            meshRenderer.sharedMaterial = managedGradientMaterial;
            meshFilter.sharedMesh = sharedFrameMesh;
            presentedMesh = sharedFrameMesh;
            meshRenderer.GetPropertyBlock(materialProperties);
            materialProperties.SetFloat(UseTexturePropertyId, 0f);
            materialProperties.SetFloat(FrameSelectionPropertyId, 1f);
        }

        public void SetManagedLayer(
            int index,
            Vector4 transformRow0,
            Vector4 transformRow1,
            Vector4 style)
        {
            if ((uint)index >= MaximumRenderDrivenLayers)
                throw new ArgumentOutOfRangeException(nameof(index));
            materialProperties.SetVector(LayerRow0PropertyIds[index], transformRow0);
            materialProperties.SetVector(LayerRow1PropertyIds[index], transformRow1);
            materialProperties.SetVector(LayerStylePropertyIds[index], style);
        }

        public void PresentManaged(Mesh mesh, int frameIndex, bool useFrameSelection)
        {
            if (mesh == null)
                throw new ArgumentNullException(nameof(mesh));
            CacheComponents();
            if (meshFilter.sharedMesh != mesh)
                meshFilter.sharedMesh = mesh;
            presentedMesh = mesh;
            materialProperties.SetFloat(UseTexturePropertyId, 0f);
            materialProperties.SetFloat(FramePropertyId, frameIndex);
            materialProperties.SetFloat(
                FrameSelectionPropertyId,
                useFrameSelection ? 1f : 0f);
            meshRenderer.SetPropertyBlock(materialProperties);
        }

        public void PrepareNative(LottieAsset asset, Texture texture)
        {
            if (asset == null)
                throw new ArgumentNullException(nameof(asset));
            if (texture == null)
                throw new ArgumentNullException(nameof(texture));
            CacheComponents();
            Material renderMaterial = meshRenderer.sharedMaterial;
            if (renderMaterial == null ||
                !renderMaterial.HasProperty(MainTexturePropertyId) ||
                !renderMaterial.HasProperty(UseTexturePropertyId))
            {
                throw new InvalidOperationException(
                    "the assigned material does not expose the _MainTex and _UseTexture properties required by the native texture path");
            }

            DestroyUnityObject(nativeQuad);
            nativeQuad = CreateNativeQuad(asset);
            meshFilter.sharedMesh = nativeQuad;
            presentedMesh = nativeQuad;
            meshRenderer.GetPropertyBlock(materialProperties);
            materialProperties.SetTexture(MainTexturePropertyId, texture);
            materialProperties.SetFloat(UseTexturePropertyId, 1f);
            meshRenderer.SetPropertyBlock(materialProperties);
        }

        public void PresentBackground(LottieAsset asset, Color effectiveColor)
        {
            Color32 color = effectiveColor;
            if (asset == null || !asset.IsValid || color.a == 0)
            {
                SetBackgroundEnabled(false);
                return;
            }
            if (!EnsureBackground())
                return;

            if (backgroundAssetWidth != asset.Width || backgroundAssetHeight != asset.Height)
            {
                float halfWidth = asset.Width / 200f;
                float halfHeight = asset.Height / 200f;
                backgroundVertices[0] = new Vector3(-halfWidth, -halfHeight);
                backgroundVertices[1] = new Vector3(halfWidth, -halfHeight);
                backgroundVertices[2] = new Vector3(halfWidth, halfHeight);
                backgroundVertices[3] = new Vector3(-halfWidth, halfHeight);
                backgroundMesh.Clear();
                backgroundMesh.vertices = backgroundVertices;
                backgroundMesh.uv = BackgroundUvs;
                backgroundMesh.triangles = BackgroundTriangles;
                backgroundMesh.RecalculateBounds();
                backgroundAssetWidth = asset.Width;
                backgroundAssetHeight = asset.Height;
                hasAppliedBackgroundColor = false;
            }
            if (!hasAppliedBackgroundColor ||
                appliedBackgroundColor.r != color.r ||
                appliedBackgroundColor.g != color.g ||
                appliedBackgroundColor.b != color.b ||
                appliedBackgroundColor.a != color.a)
            {
                for (var index = 0; index < backgroundVertexColors.Length; index++)
                    backgroundVertexColors[index] = color;
                backgroundMesh.colors32 = backgroundVertexColors;
                appliedBackgroundColor = color;
                hasAppliedBackgroundColor = true;
            }
            ApplySettings();
            SetBackgroundEnabled(true);
        }

        public void ClearOutput()
        {
            CacheComponents();
            if (meshFilter.sharedMesh == presentedMesh || meshFilter.sharedMesh == nativeQuad)
                meshFilter.sharedMesh = null;
            if (meshRenderer.sharedMaterial == managedGradientMaterial)
                meshRenderer.sharedMaterial = managedSourceMaterial;

            meshRenderer.GetPropertyBlock(materialProperties);
            materialProperties.SetTexture(MainTexturePropertyId, Texture2D.whiteTexture);
            materialProperties.SetFloat(UseTexturePropertyId, 0f);
            materialProperties.SetFloat(FramePropertyId, 0f);
            materialProperties.SetFloat(FrameSelectionPropertyId, 0f);
            for (var index = 0; index < MaximumRenderDrivenLayers; index++)
            {
                SetManagedLayer(
                    index,
                    new Vector4(1f, 0f, 0f, 0f),
                    new Vector4(0f, 1f, 0f, 0f),
                    Vector4.one);
            }
            meshRenderer.SetPropertyBlock(materialProperties);

            DestroyUnityObject(nativeQuad);
            nativeQuad = null;
            presentedMesh = null;
            managedGradientMaterial = null;
            managedSourceMaterial = null;
        }

        internal void ApplySettings()
        {
            CacheComponents();
            meshRenderer.sortingLayerName = owner.SerializedSortingLayerName;
            meshRenderer.sortingOrder = owner.SerializedSortingOrder;
            if (backgroundRenderer != null)
            {
                backgroundRenderer.sortingLayerName = owner.SerializedSortingLayerName;
                backgroundRenderer.sortingOrder = owner.SerializedSortingOrder == int.MinValue
                    ? int.MinValue
                    : owner.SerializedSortingOrder - 1;
            }
        }

        internal void ApplyBillboard()
        {
            if (!owner.SerializedBillboard)
                return;
            Camera mainCamera = Camera.main;
            if (mainCamera == null)
                return;
            Transform cameraTransform = mainCamera.transform;
            owner.transform.rotation = Quaternion.LookRotation(
                cameraTransform.forward,
                cameraTransform.up);
        }

        internal void ReleaseResources()
        {
            ClearOutput();
            ReleasePreparedMaterial();
            ReleaseBackground();
        }

        internal void ForgetPreparedMaterial()
        {
            preparedMaterial = null;
            ownsPreparedMaterial = false;
        }

        private void CacheComponents()
        {
            if (meshFilter == null)
                meshFilter = owner.GetComponent<MeshFilter>();
            if (meshRenderer == null)
                meshRenderer = owner.GetComponent<MeshRenderer>();
        }

        private bool EnsureBackground()
        {
            if (backgroundObject != null && backgroundMesh != null && backgroundRenderer != null)
                return true;

            ReleaseBackground();
            Material backgroundMaterial = Resources.Load<Material>(DefaultUnlitMaterialResourcePath);
            if (backgroundMaterial == null)
            {
                Debug.LogError(
                    $"The package background material resource '{DefaultUnlitMaterialResourcePath}' is missing.",
                    owner);
                return false;
            }

            backgroundObject = new GameObject("Lottie Background")
            {
                hideFlags = HideFlags.HideAndDontSave
            };
            Transform backgroundTransform = backgroundObject.transform;
            backgroundTransform.SetParent(owner.transform, false);
            backgroundTransform.localPosition = new Vector3(0f, 0f, 0.001f);
            var filter = backgroundObject.AddComponent<MeshFilter>();
            backgroundRenderer = backgroundObject.AddComponent<MeshRenderer>();
            backgroundRenderer.sharedMaterial = backgroundMaterial;
            backgroundRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            backgroundRenderer.receiveShadows = false;
            backgroundRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            backgroundRenderer.reflectionProbeUsage =
                UnityEngine.Rendering.ReflectionProbeUsage.Off;

            backgroundMesh = new Mesh
            {
                name = "Lottie Background Quad",
                hideFlags = HideFlags.HideAndDontSave
            };
            filter.sharedMesh = backgroundMesh;
            backgroundProperties = new MaterialPropertyBlock();
            backgroundProperties.SetFloat(OpacityPropertyId, 1f);
            backgroundProperties.SetFloat(UseTexturePropertyId, 0f);
            backgroundProperties.SetFloat(LitPropertyId, 0f);
            backgroundProperties.SetFloat(FrameSelectionPropertyId, 0f);
            backgroundRenderer.SetPropertyBlock(backgroundProperties);
            backgroundAssetWidth = -1;
            backgroundAssetHeight = -1;
            hasAppliedBackgroundColor = false;
            return true;
        }

        private void SetBackgroundEnabled(bool enabled)
        {
            if (backgroundRenderer != null)
                backgroundRenderer.enabled = enabled;
        }

        private void ReleaseBackground()
        {
            if (backgroundRenderer != null)
                backgroundRenderer.enabled = false;
            if (backgroundObject != null)
                backgroundObject.SetActive(false);
            DestroyUnityObject(backgroundMesh);
            DestroyUnityObject(backgroundObject);
            backgroundObject = null;
            backgroundMesh = null;
            backgroundRenderer = null;
            backgroundProperties = null;
            backgroundAssetWidth = -1;
            backgroundAssetHeight = -1;
            hasAppliedBackgroundColor = false;
        }

        private void ReleasePreparedMaterial()
        {
            if (preparedMaterial == null)
                return;
            if (meshRenderer != null && meshRenderer.sharedMaterial == preparedMaterial)
                meshRenderer.sharedMaterial = null;
            if (ownsPreparedMaterial)
                DestroyUnityObject(preparedMaterial);
            preparedMaterial = null;
            ownsPreparedMaterial = false;
        }

        internal static bool IsCompatibleMaterial(Material candidate, out string failure)
        {
            if (candidate == null)
            {
                failure = "the material is missing";
                return false;
            }
            if (candidate.shader == null ||
                !string.Equals(candidate.shader.name, CompatibleShaderName, StringComparison.Ordinal))
            {
                failure = $"its shader must be '{CompatibleShaderName}'";
                return false;
            }
            if (!candidate.HasProperty(OpacityPropertyId) ||
                !candidate.HasProperty(MainTexturePropertyId) ||
                !candidate.HasProperty(UseTexturePropertyId) ||
                !candidate.HasProperty(LitPropertyId) ||
                !candidate.HasProperty(GradientAtlasPropertyId) ||
                !candidate.HasProperty(FramePropertyId) ||
                !candidate.HasProperty(FrameSelectionPropertyId))
            {
                failure = "it does not expose the complete BabyCheese Lottie material property contract";
                return false;
            }

            failure = string.Empty;
            return true;
        }

        private static Mesh CreateNativeQuad(LottieAsset asset)
        {
            float halfWidth = asset.Width / (PixelsPerUnit * 2f);
            float halfHeight = asset.Height / (PixelsPerUnit * 2f);
            var mesh = new Mesh
            {
                name = $"{asset.name} (ThorVG Quad)",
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

        private static int[] CreateLayerPropertyIds(string prefix)
        {
            var result = new int[MaximumRenderDrivenLayers];
            for (var index = 0; index < result.Length; index++)
                result[index] = Shader.PropertyToID(prefix + index);
            return result;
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
