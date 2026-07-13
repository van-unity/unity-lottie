using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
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
        private NativeArray<float4> evaluatedProperties;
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
                if (geometryArena.PropertyHeader.PropertyCount > 0)
                {
                    evaluatedProperties = new NativeArray<float4>(
                        geometryArena.PropertyHeader.PropertyCount,
                        Allocator.Persistent,
                        NativeArrayOptions.UninitializedMemory);
                }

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

            EvaluateProperties(asset.InFrame + timeSeconds * asset.FrameRate);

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

        internal bool TryGetEvaluatedProperty(ulong propertyId, out Vector4 value)
        {
            value = default;
            if (geometryArena == null || !geometryArena.PropertyBytes.IsCreated ||
                !evaluatedProperties.IsCreated)
            {
                return false;
            }

            for (var propertyIndex = 0;
                 propertyIndex < geometryArena.PropertyHeader.PropertyCount;
                 propertyIndex++)
            {
                LottiePropertyIrPropertyRecord property = LottiePropertyIr.ReadPropertyUnchecked(
                    geometryArena.PropertyBytes,
                    geometryArena.PropertyHeader,
                    propertyIndex);
                if (property.PropertyId != propertyId)
                    continue;
                float4 evaluated = evaluatedProperties[propertyIndex];
                value = new Vector4(evaluated.x, evaluated.y, evaluated.z, evaluated.w);
                return true;
            }
            return false;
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
            if (evaluatedProperties.IsCreated)
                evaluatedProperties.Dispose();
            evaluatedProperties = default;
            if (asset != null && geometryArena != null)
                asset.ReleaseGeometryArena(geometryArena);

            sharedFrameMesh = null;
            geometryArena = null;
            meshRenderer = null;
            meshFilter = null;
            asset = null;
            displayedFrame = -1;
        }

        private void EvaluateProperties(float frame)
        {
            if (!evaluatedProperties.IsCreated || !geometryArena.PropertyBytes.IsCreated)
                return;
            var job = new LottieEvaluatePropertiesJob
            {
                Bytes = geometryArena.PropertyBytes,
                Header = geometryArena.PropertyHeader,
                Output = evaluatedProperties,
                Frame = frame
            };
#if UNITY_WEBGL && !UNITY_EDITOR
            job.ExecuteSingleThreaded();
#else
            job.Schedule(evaluatedProperties.Length, 16).Complete();
#endif
        }
    }
}
