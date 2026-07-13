using UnityEngine;
using UnityEngine.Rendering;

namespace BabyCheese.Lottie
{
    internal sealed class ManagedMeshBackend : ILottieRenderBackend
    {
        private static readonly int FramePropertyId = Shader.PropertyToID("_LottieFrame");
        private static readonly int FrameSelectionPropertyId =
            Shader.PropertyToID("_LottieUseFrameSelection");
        private static readonly int UseTexturePropertyId = Shader.PropertyToID("_UseTexture");

        private readonly MaterialPropertyBlock materialProperties = new MaterialPropertyBlock();
        private MeshFilter meshFilter;
        private MeshRenderer meshRenderer;
        private LottieAsset asset;
        private LottieGeometryArena geometryArena;
        private Mesh sharedFrameMesh;
        private int displayedFrame = -1;

        public bool Supports(LottieAsset candidate, RenderPath path)
        {
            return candidate != null && candidate.IsValid && candidate.BakedFrameCount > 0 &&
                   candidate.MaximumBakedVertexCount > 0 && candidate.MaximumBakedIndexCount > 0;
        }

        public void Prepare(LottieRenderer renderer, LottieAsset candidate)
        {
            Dispose();
            if (!Supports(candidate, RenderPath.Mesh))
                throw new System.InvalidOperationException("The asset has no renderable managed baked IR.");

            asset = candidate;
            meshFilter = renderer.MeshFilter;
            meshRenderer = renderer.MeshRenderer;
            try
            {
                geometryArena = asset.AcquireGeometryArena(renderer.ActiveThemeId);
                sharedFrameMesh = geometryArena.GetOrCreateSharedFrameMesh(
                    $"{candidate.name} (Shared Managed IR)");
                meshFilter.sharedMesh = sharedFrameMesh;

                meshRenderer.GetPropertyBlock(materialProperties);
                materialProperties.SetFloat(UseTexturePropertyId, 0f);
                materialProperties.SetFloat(FrameSelectionPropertyId, 1f);
                displayedFrame = -1;
                Evaluate(0f);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void Evaluate(float timeSeconds)
        {
            if (asset == null || geometryArena == null || !geometryArena.IsCreated ||
                sharedFrameMesh == null || meshRenderer == null)
            {
                return;
            }

            var frameIndex = Mathf.Clamp(
                Mathf.FloorToInt(timeSeconds * asset.FrameRate + 0.0001f),
                0,
                geometryArena.Header.FrameCount - 1);
            if (frameIndex == displayedFrame)
                return;

            materialProperties.SetFloat(FramePropertyId, frameIndex);
            meshRenderer.SetPropertyBlock(materialProperties);
            displayedFrame = frameIndex;
        }

        public void Render(CommandBuffer commandBuffer)
        {
            // MeshRenderer submits the shared immutable frame mesh through URP.
        }

        public void Dispose()
        {
            if (meshFilter != null && meshFilter.sharedMesh == sharedFrameMesh)
                meshFilter.sharedMesh = null;
            if (meshRenderer != null)
            {
                materialProperties.SetFloat(FramePropertyId, 0f);
                materialProperties.SetFloat(FrameSelectionPropertyId, 0f);
                meshRenderer.SetPropertyBlock(materialProperties);
            }
            if (asset != null && geometryArena != null)
                asset.ReleaseGeometryArena(geometryArena);

            sharedFrameMesh = null;
            geometryArena = null;
            meshRenderer = null;
            meshFilter = null;
            asset = null;
            displayedFrame = -1;
        }
    }
}
