using System;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace BabyCheese.Lottie
{
    internal sealed class ManagedMeshBackend : ILottieRenderBackend
    {
        private const int MaximumRenderDrivenLayers = 16;
        private const int QuantizedPositionMaximum = 32767;
        private const int ColorComparisonTolerance = 1;
        private const float InvertibleTransformEpsilon = 1e-8f;
        private const float VisibleOpacityEpsilon = 1e-5f;
        private const float PositionComparisonEpsilon = 1e-5f;

        private static readonly int FramePropertyId = Shader.PropertyToID("_LottieFrame");
        private static readonly int FrameSelectionPropertyId =
            Shader.PropertyToID("_LottieUseFrameSelection");
        private static readonly int UseTexturePropertyId = Shader.PropertyToID("_UseTexture");
        private static readonly int[] LayerRow0PropertyIds = CreateLayerPropertyIds("_LottieLayerRow0_");
        private static readonly int[] LayerRow1PropertyIds = CreateLayerPropertyIds("_LottieLayerRow1_");
        private static readonly int[] LayerStylePropertyIds = CreateLayerPropertyIds("_LottieLayerStyle_");

        private readonly MaterialPropertyBlock materialProperties = new MaterialPropertyBlock();
        private MeshFilter meshFilter;
        private MeshRenderer meshRenderer;
        private LottieAsset asset;
        private LottieGeometryArena geometryArena;
        private Mesh sharedFrameMesh;
        private LottieRuntimeMorphMesh runtimeMorphMesh;
        private Material sourceMaterial;
        private Material gradientMaterial;
        private NativeArray<float4> evaluatedProperties;
        private NativeArray<float4> hitTestProperties;
        private NativeArray<float4> propertyOverrides;
        private NativeArray<byte> propertyOverrideFlags;
        private LayerRenderPlan[] layerPlans = Array.Empty<LayerRenderPlan>();
        private float3x3[] baseWorldTransforms = Array.Empty<float3x3>();
        private byte[] layerGeometryOwnership = Array.Empty<byte>();
        private int displayedFrame = -1;
        private bool hasRenderDrivenLayers;
        private bool runtimeMorphFailureLogged;

        public bool Supports(LottieAsset candidate, RenderPath path)
        {
            return candidate != null && candidate.IsValid && candidate.BakedFrameCount > 0 &&
                   candidate.MaximumBakedVertexCount > 0 && candidate.MaximumBakedIndexCount > 0;
        }

        public void Prepare(LottieRenderer renderer, LottieAsset candidate)
        {
            Dispose();
            if (!Supports(candidate, RenderPath.Mesh))
                throw new InvalidOperationException("The asset has no renderable managed baked IR.");

            asset = candidate;
            meshFilter = renderer.MeshFilter;
            meshRenderer = renderer.MeshRenderer;
            try
            {
                geometryArena = asset.AcquireGeometryArena(renderer.ActiveThemeId);
                if (geometryArena.PropertyHeader.PropertyCount > 0)
                {
                    int propertyCount = geometryArena.PropertyHeader.PropertyCount;
                    evaluatedProperties = new NativeArray<float4>(
                        propertyCount,
                        Allocator.Persistent,
                        NativeArrayOptions.UninitializedMemory);
                    hitTestProperties = new NativeArray<float4>(
                        propertyCount,
                        Allocator.Persistent,
                        NativeArrayOptions.UninitializedMemory);
                    propertyOverrides = new NativeArray<float4>(
                        propertyCount,
                        Allocator.Persistent,
                        NativeArrayOptions.ClearMemory);
                    propertyOverrideFlags = new NativeArray<byte>(
                        propertyCount,
                        Allocator.Persistent,
                        NativeArrayOptions.ClearMemory);
                    EvaluateProperties(asset.InFrame);
                    if (geometryArena.HasMorphIr)
                    {
                        geometryArena.CacheRenderDrivenEligibility(0);
                        if (!LottieRuntimeMorphMesh.TryCreate(
                                geometryArena,
                                $"{candidate.name} (Runtime Managed Morph)",
                                out runtimeMorphMesh,
                                out string morphError) &&
                            !string.IsNullOrEmpty(morphError))
                        {
                            Debug.LogWarning(
                                $"Lottie runtime tessellation could not prepare '{candidate.name}'; " +
                                $"using baked frames. {morphError}",
                                candidate);
                            runtimeMorphFailureLogged = true;
                        }
                        BuildLayerRenderPlans();
                    }
                    else
                    {
                        BuildLayerRenderPlans();
                    }
                }
                InitializeLayerGeometryOwnership();

                ushort renderDrivenEligibility = 0;
                geometryArena.TryGetRenderDrivenEligibility(out renderDrivenEligibility);
                sharedFrameMesh = geometryArena.GetOrCreateSharedFrameMesh(
                    $"{candidate.name} (Shared Managed IR)",
                    renderDrivenEligibility);
                meshFilter.sharedMesh = sharedFrameMesh;
                sourceMaterial = meshRenderer.sharedMaterial;
                gradientMaterial = geometryArena.GetOrCreateGradientMaterial(
                    sourceMaterial,
                    $"{candidate.name} Managed Gradient");
                meshRenderer.sharedMaterial = gradientMaterial;

                meshRenderer.GetPropertyBlock(materialProperties);
                materialProperties.SetFloat(UseTexturePropertyId, 0f);
                materialProperties.SetFloat(FrameSelectionPropertyId, 1f);
                InitializeLayerProperties();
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
            if (runtimeMorphMesh != null)
            {
                bool runtimeSucceeded = runtimeMorphMesh.Evaluate(
                    asset.InFrame + timeSeconds * asset.FrameRate,
                    evaluatedProperties);
                if (runtimeSucceeded)
                {
                    if (meshFilter.sharedMesh != runtimeMorphMesh.Mesh)
                    {
                        meshFilter.sharedMesh = runtimeMorphMesh.Mesh;
                        materialProperties.SetFloat(FramePropertyId, 0f);
                        materialProperties.SetFloat(FrameSelectionPropertyId, 0f);
                        meshRenderer.SetPropertyBlock(materialProperties);
                    }
                    displayedFrame = -1;
                    return;
                }
                if (!runtimeMorphFailureLogged)
                {
                    Debug.LogWarning(
                        $"Lottie runtime tessellation exceeded its validated topology or capacity for " +
                        $"'{asset.name}'; using deterministic baked frames.",
                        asset);
                    runtimeMorphFailureLogged = true;
                }
                if (meshFilter.sharedMesh != sharedFrameMesh)
                {
                    meshFilter.sharedMesh = sharedFrameMesh;
                    materialProperties.SetFloat(FrameSelectionPropertyId, 1f);
                    displayedFrame = -1;
                }
            }
            if (hasRenderDrivenLayers)
                UpdateRenderDrivenLayers();

            int frameIndex = Mathf.Clamp(
                Mathf.FloorToInt(timeSeconds * asset.FrameRate + 0.0001f),
                0,
                geometryArena.Header.FrameCount - 1);
            if (frameIndex == displayedFrame && !hasRenderDrivenLayers)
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

        internal bool TrySetPropertyOverride(
            ulong propertyId,
            LottieBindingValueKind valueKind,
            Vector4 value,
            bool assigned)
        {
            if (geometryArena == null || !geometryArena.PropertyBytes.IsCreated ||
                !propertyOverrides.IsCreated || !propertyOverrideFlags.IsCreated)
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
                if (!(IsPropertyUsedByRenderDrivenLayer(propertyIndex) ||
                      runtimeMorphMesh != null && runtimeMorphMesh.UsesPropertyIndex(propertyIndex)) ||
                    !BindingKindMatches(property.ValueType, valueKind))
                {
                    return false;
                }

                propertyOverrides[propertyIndex] = new float4(value.x, value.y, value.z, value.w);
                propertyOverrideFlags[propertyIndex] = assigned ? (byte)1 : (byte)0;
                return true;
            }
            return false;
        }

        internal void ClearPropertyOverrides()
        {
            if (!propertyOverrideFlags.IsCreated)
                return;
            for (var index = 0; index < propertyOverrideFlags.Length; index++)
                propertyOverrideFlags[index] = 0;
        }

        internal bool TryHitTestLayer(
            string exactLayerName,
            Vector2 compositionPoint,
            out bool hit,
            out string failure)
        {
            hit = false;
            failure = string.Empty;
            if (asset == null || geometryArena == null || !geometryArena.IsCreated)
            {
                failure =
                    "Managed exact layer hit testing requires a prepared Lottie asset. " +
                    "Prepare the renderer before posting layer-scoped pointer input.";
                return false;
            }
            if (exactLayerName == null)
            {
                failure = "Managed exact layer hit testing requires a non-null layer name.";
                return false;
            }
            if (float.IsNaN(compositionPoint.x) || float.IsInfinity(compositionPoint.x) ||
                float.IsNaN(compositionPoint.y) || float.IsInfinity(compositionPoint.y))
            {
                failure =
                    $"Layer '{exactLayerName}' received a non-finite composition point. " +
                    "Post finite animation-space coordinates.";
                return false;
            }

            ReadOnlySpan<LottieLayerRouteInfo> routes = asset.LayerRoutes;
            var foundNested = false;
            var foundRoot = false;
            LottieLayerRouteInfo selectedRoute = default;
            for (var routeIndex = 0; routeIndex < routes.Length; routeIndex++)
            {
                LottieLayerRouteInfo route = routes[routeIndex];
                if (!string.Equals(route.LayerName, exactLayerName, StringComparison.Ordinal))
                    continue;
                if (route.CompositionSlot != 0)
                {
                    foundNested = true;
                    continue;
                }
                selectedRoute = route;
                foundRoot = true;
                break;
            }

            if (!foundRoot)
            {
                if (!foundNested)
                    return true;
                failure =
                    $"Layer '{exactLayerName}' exists only in a nested composition. " +
                    "Managed exact hit testing supports root-composition layers; move the " +
                    "interaction to a root layer or post host-routed pointer input explicitly.";
                return false;
            }

            if (selectedRoute.RenderPath != RenderPath.Mesh)
            {
                if ((selectedRoute.Features & LottieFeature.TrackMattes) != 0)
                {
                    failure =
                        $"Layer '{exactLayerName}' uses native track-matte compositing, whose " +
                        "managed clipped geometry has no exact per-layer owner. Use a backend with " +
                        "native layer hit-test parity or remove the layer-scoped interaction.";
                }
                else
                {
                    failure =
                        $"Layer '{exactLayerName}' is routed to the native renderer because of " +
                        $"'{selectedRoute.Features}'. Managed geometry cannot hit-test that route " +
                        "exactly; use native hit-test parity or remove the layer-scoped interaction.";
                }
                return false;
            }

            int owner = selectedRoute.SourceArraySlot;
            if (owner < 0)
            {
                failure =
                    $"Layer '{exactLayerName}' has an invalid source slot and cannot be hit-tested. " +
                    "Reimport the animation to rebuild its layer routes.";
                return false;
            }

            if (runtimeMorphMesh != null && meshFilter != null &&
                meshFilter.sharedMesh == runtimeMorphMesh.Mesh)
            {
                if (runtimeMorphMesh.LayerOwner != owner)
                {
                    failure =
                        $"Layer '{exactLayerName}' is not owned by the active managed runtime-morph " +
                        "geometry. Use host-routed pointer input for this layer.";
                    return false;
                }
                if (runtimeMorphMesh.TryHitTestObb(
                        new float2(compositionPoint.x, compositionPoint.y),
                        asset.Width,
                        asset.Height,
                        out hit,
                        out string morphFailure))
                {
                    return true;
                }
                failure =
                    $"Layer '{exactLayerName}' cannot be hit-tested exactly: {morphFailure} " +
                    "Remove zero-area geometry or a non-invertible transform before enabling " +
                    "layer-scoped pointer input.";
                return false;
            }

            if (!HasAnyOwnedGeometry(owner))
            {
                failure =
                    $"Layer '{exactLayerName}' has no managed per-layer geometry ownership. " +
                    "Matte-composited, non-shape, and stale baked layers are unowned; reimport the " +
                    "asset or use host-routed pointer input instead of an approximate global hit.";
                return false;
            }
            if ((uint)owner >= (uint)layerPlans.Length ||
                layerPlans[owner].LayerRecordIndex < 0)
            {
                failure =
                    $"Layer '{exactLayerName}' has owned geometry but no managed root transform " +
                    "record. Reimport the animation before enabling exact layer hit testing.";
                return false;
            }
            return TryHitTestBakedLayer(
                exactLayerName,
                owner,
                new float2(compositionPoint.x, compositionPoint.y),
                out hit,
                out failure);
        }

        public void Render(CommandBuffer commandBuffer)
        {
            // MeshRenderer submits the shared immutable frame mesh through URP.
        }

        public void Dispose()
        {
            if (meshFilter != null &&
                (meshFilter.sharedMesh == sharedFrameMesh ||
                 runtimeMorphMesh != null && meshFilter.sharedMesh == runtimeMorphMesh.Mesh))
            {
                meshFilter.sharedMesh = null;
            }
            if (meshRenderer != null && meshRenderer.sharedMaterial == gradientMaterial)
                meshRenderer.sharedMaterial = sourceMaterial;
            if (meshRenderer != null)
            {
                materialProperties.SetFloat(FramePropertyId, 0f);
                materialProperties.SetFloat(FrameSelectionPropertyId, 0f);
                InitializeLayerProperties();
                meshRenderer.SetPropertyBlock(materialProperties);
            }
            if (propertyOverrideFlags.IsCreated)
                propertyOverrideFlags.Dispose();
            propertyOverrideFlags = default;
            if (propertyOverrides.IsCreated)
                propertyOverrides.Dispose();
            propertyOverrides = default;
            if (evaluatedProperties.IsCreated)
                evaluatedProperties.Dispose();
            evaluatedProperties = default;
            if (hitTestProperties.IsCreated)
                hitTestProperties.Dispose();
            hitTestProperties = default;
            runtimeMorphMesh?.Dispose();
            runtimeMorphMesh = null;
            if (asset != null && geometryArena != null)
                asset.ReleaseGeometryArena(geometryArena);

            layerPlans = Array.Empty<LayerRenderPlan>();
            baseWorldTransforms = Array.Empty<float3x3>();
            layerGeometryOwnership = Array.Empty<byte>();
            hasRenderDrivenLayers = false;
            runtimeMorphFailureLogged = false;
            sharedFrameMesh = null;
            gradientMaterial = null;
            sourceMaterial = null;
            geometryArena = null;
            meshRenderer = null;
            meshFilter = null;
            asset = null;
            displayedFrame = -1;
        }

        private void InitializeLayerGeometryOwnership()
        {
            int layerCount = layerPlans.Length;
            ReadOnlySpan<LottieLayerRouteInfo> routes = asset.LayerRoutes;
            for (var routeIndex = 0; routeIndex < routes.Length; routeIndex++)
            {
                LottieLayerRouteInfo route = routes[routeIndex];
                if (route.CompositionSlot == 0 && route.SourceArraySlot >= layerCount)
                    layerCount = route.SourceArraySlot + 1;
            }
            layerGeometryOwnership = layerCount > 0
                ? new byte[layerCount]
                : Array.Empty<byte>();
        }

        private bool HasAnyOwnedGeometry(int owner)
        {
            if ((uint)owner < (uint)layerGeometryOwnership.Length)
            {
                if (layerGeometryOwnership[owner] == 1)
                    return true;
                if (layerGeometryOwnership[owner] == 2)
                    return false;
            }

            for (var frameIndex = 0;
                 frameIndex < geometryArena.Header.FrameCount;
                 frameIndex++)
            {
                LottieBakedIrFrame frame = LottieBakedIr.ReadFrame(
                    geometryArena.Bytes,
                    geometryArena.Header,
                    frameIndex);
                for (var vertexIndex = 0; vertexIndex < frame.VertexCount; vertexIndex++)
                {
                    if (ReadLayerOwner(frame, vertexIndex) != owner)
                        continue;
                    if ((uint)owner < (uint)layerGeometryOwnership.Length)
                        layerGeometryOwnership[owner] = 1;
                    return true;
                }
            }

            if ((uint)owner < (uint)layerGeometryOwnership.Length)
                layerGeometryOwnership[owner] = 2;
            return false;
        }

        private bool TryHitTestBakedLayer(
            string layerName,
            int owner,
            float2 compositionPoint,
            out bool hit,
            out string failure)
        {
            hit = false;
            failure = string.Empty;
            LayerRenderPlan plan = layerPlans[owner];
            int frameIndex = plan.RenderDriven
                ? 0
                : math.clamp(
                    displayedFrame < 0 ? 0 : displayedFrame,
                    0,
                    geometryArena.Header.FrameCount - 1);

            NativeArray<float4> pointProperties = evaluatedProperties;
            float3x3 boundsWorld;
            if (plan.RenderDriven)
            {
                boundsWorld = baseWorldTransforms[owner];
            }
            else
            {
                EvaluatePropertiesSingleThreaded(
                    asset.InFrame + frameIndex,
                    hitTestProperties);
                pointProperties = hitTestProperties;
                boundsWorld = ComposeWorldTransform(owner, pointProperties);
            }
            float3x3 pointWorld = plan.RenderDriven
                ? ComposeWorldTransform(owner, pointProperties)
                : boundsWorld;
            if (!IsFiniteHitTestTransform(boundsWorld) ||
                !IsFiniteHitTestTransform(pointWorld))
            {
                failure =
                    $"Layer '{layerName}' has a non-finite evaluated transform. Correct the " +
                    "animation transform before enabling layer-scoped input.";
                return false;
            }
            if (math.abs(math.determinant(boundsWorld)) <= InvertibleTransformEpsilon ||
                math.abs(math.determinant(pointWorld)) <= InvertibleTransformEpsilon)
            {
                return true;
            }
            if (!TryInvertHitTestTransform(boundsWorld, out float3x3 boundsInverse) ||
                !TryInvertHitTestTransform(pointWorld, out float3x3 pointInverse))
            {
                failure =
                    $"Layer '{layerName}' could not invert its finite evaluated transform. " +
                    "Correct the animation transform before enabling layer-scoped input.";
                return false;
            }

            LottieBakedIrFrame frame = LottieBakedIr.ReadFrame(
                geometryArena.Bytes,
                geometryArena.Header,
                frameIndex);
            var foundVertex = false;
            var minimum = new float2(float.MaxValue, float.MaxValue);
            var maximum = new float2(float.MinValue, float.MinValue);
            for (var vertexIndex = 0; vertexIndex < frame.VertexCount; vertexIndex++)
            {
                if (ReadLayerOwner(frame, vertexIndex) != owner)
                    continue;
                float2 unityPosition = ReadBakedPosition(frame, vertexIndex);
                float2 vertexComposition = new float2(
                    unityPosition.x * 100f + asset.Width * 0.5f,
                    asset.Height * 0.5f - unityPosition.y * 100f);
                float3 local = math.mul(
                    boundsInverse,
                    new float3(vertexComposition.x, vertexComposition.y, 1f));
                if (!math.all(math.isfinite(local)))
                {
                    failure =
                        $"Layer '{layerName}' produced non-finite local bounds. Reimport the " +
                        "animation after correcting its geometry or transform.";
                    return false;
                }
                foundVertex = true;
                minimum = math.min(minimum, local.xy);
                maximum = math.max(maximum, local.xy);
            }
            if (!foundVertex)
                return true;

            float2 size = maximum - minimum;
            if (size.x <= PositionComparisonEpsilon || size.y <= PositionComparisonEpsilon)
                return true;

            float3 localPoint = math.mul(
                pointInverse,
                new float3(compositionPoint.x, compositionPoint.y, 1f));
            if (!math.all(math.isfinite(localPoint)))
            {
                failure =
                    $"Layer '{layerName}' produced a non-finite local pointer coordinate. " +
                    "Correct the layer transform before enabling layer-scoped input.";
                return false;
            }
            hit = localPoint.x >= minimum.x - PositionComparisonEpsilon &&
                  localPoint.x <= maximum.x + PositionComparisonEpsilon &&
                  localPoint.y >= minimum.y - PositionComparisonEpsilon &&
                  localPoint.y <= maximum.y + PositionComparisonEpsilon;
            return true;
        }

        private static bool TryInvertHitTestTransform(
            in float3x3 transform,
            out float3x3 inverse)
        {
            inverse = default;
            if (!IsFiniteHitTestTransform(transform) ||
                math.abs(math.determinant(transform)) <= InvertibleTransformEpsilon)
            {
                return false;
            }
            inverse = math.inverse(transform);
            return math.all(math.isfinite(inverse.c0)) &&
                   math.all(math.isfinite(inverse.c1)) &&
                   math.all(math.isfinite(inverse.c2));
        }

        private static bool IsFiniteHitTestTransform(in float3x3 transform)
        {
            return math.all(math.isfinite(transform.c0)) &&
                   math.all(math.isfinite(transform.c1)) &&
                   math.all(math.isfinite(transform.c2));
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
            for (var index = 0; index < evaluatedProperties.Length; index++)
            {
                if (propertyOverrideFlags[index] != 0)
                    evaluatedProperties[index] = propertyOverrides[index];
            }
        }

        private void EvaluatePropertiesSingleThreaded(float frame)
        {
            EvaluatePropertiesSingleThreaded(frame, evaluatedProperties);
        }

        private void EvaluatePropertiesSingleThreaded(
            float frame,
            NativeArray<float4> destination)
        {
            if (!destination.IsCreated || !geometryArena.PropertyBytes.IsCreated)
                return;
            var job = new LottieEvaluatePropertiesJob
            {
                Bytes = geometryArena.PropertyBytes,
                Header = geometryArena.PropertyHeader,
                Output = destination,
                Frame = frame
            };
            job.ExecuteSingleThreaded();
            for (var index = 0; index < destination.Length; index++)
            {
                if (propertyOverrideFlags[index] != 0)
                    destination[index] = propertyOverrides[index];
            }
        }

        private void BuildLayerRenderPlans()
        {
            hasRenderDrivenLayers = false;
            LottiePropertyIrHeader propertyHeader = geometryArena.PropertyHeader;
            if (!geometryArena.PropertyBytes.IsCreated || propertyHeader.CompositionCount <= 0)
                return;

            LottiePropertyIrCompositionRecord root = LottiePropertyIr.ReadComposition(
                geometryArena.PropertyBytes,
                propertyHeader,
                0);
            if (root.LayerCount <= 0)
                return;
            bool canDriveLayers = root.LayerCount <= MaximumRenderDrivenLayers;

            layerPlans = new LayerRenderPlan[root.LayerCount];
            baseWorldTransforms = new float3x3[root.LayerCount];
            for (var index = 0; index < layerPlans.Length; index++)
                layerPlans[index] = LayerRenderPlan.Create();

            for (var localLayerIndex = 0; localLayerIndex < root.LayerCount; localLayerIndex++)
            {
                int layerIndex = root.FirstLayer + localLayerIndex;
                LottiePropertyIrLayerRecord layer = LottiePropertyIr.ReadLayer(
                    geometryArena.PropertyBytes,
                    propertyHeader,
                    layerIndex);
                if ((uint)layer.SourceArrayIndex >= (uint)root.LayerCount)
                    return;

                LayerRenderPlan plan = LayerRenderPlan.Create();
                plan.LayerRecordIndex = layerIndex;
                plan.SourceArrayIndex = layer.SourceArrayIndex;
                plan.LayerId = layer.LayerId;
                plan.ParentLayerId = layer.ParentLayerId;
                plan.IsShapeLayer = layer.LayerType == 4;
                plan.HasNonDefaultTiming =
                    math.abs(layer.StartFrame) > 0.0000001f ||
                    math.abs(layer.Stretch - 1f) > 0.0000001f;
                plan.HasUnsupportedLayerTransform = HasUnsupportedLayerTransformRoute(
                    layer.SourceArrayIndex);
                DiscoverLayerProperties(layer, ref plan);
                layerPlans[layer.SourceArrayIndex] = plan;
            }

            for (var index = 0; index < layerPlans.Length; index++)
            {
                LayerRenderPlan plan = layerPlans[index];
                if (plan.ParentLayerId >= 0)
                {
                    for (var parent = 0; parent < layerPlans.Length; parent++)
                    {
                        if (layerPlans[parent].LayerId != plan.ParentLayerId)
                            continue;
                        plan.ParentPlanIndex = parent;
                        break;
                    }
                }
                layerPlans[index] = plan;
            }

            for (var index = 0; index < layerPlans.Length; index++)
                baseWorldTransforms[index] = ComposeWorldTransform(index);

            for (var index = 0; index < layerPlans.Length; index++)
            {
                LayerRenderPlan plan = layerPlans[index];
                if (!canDriveLayers || !plan.IsShapeLayer || plan.HasUnsupportedAnimation ||
                    !HasEligibleTransformChain(index) ||
                    math.abs(math.determinant(baseWorldTransforms[index])) <= InvertibleTransformEpsilon)
                {
                    continue;
                }

                float baseOpacity = math.saturate(ReadScalar(plan.OpacityProperty, 100f) * 0.01f);
                if (baseOpacity <= VisibleOpacityEpsilon)
                    continue;

                plan.BaseOpacity = baseOpacity;
                if (plan.ColorProperty >= 0)
                {
                    float baseColorAlpha = math.saturate(evaluatedProperties[plan.ColorProperty].w);
                    if (!HasUniformBaseColor(index, plan.ColorProperty) ||
                        baseColorAlpha <= VisibleOpacityEpsilon)
                    {
                        if (plan.ColorAnimated)
                            continue;
                        plan.ColorProperty = -1;
                    }
                    else
                    {
                        plan.BaseColorAlpha = baseColorAlpha;
                    }
                }
                plan.RenderDriven = true;
                layerPlans[index] = plan;
                hasRenderDrivenLayers = true;
            }

            if (geometryArena.TryGetRenderDrivenEligibility(out ushort cachedEligibility))
            {
                ApplyRenderDrivenEligibility(cachedEligibility);
            }
            else
            {
                if (hasRenderDrivenLayers)
                    ValidateRenderDrivenFrames();
                geometryArena.CacheRenderDrivenEligibility(GetRenderDrivenEligibility());
            }
        }

        private void DiscoverLayerProperties(
            in LottiePropertyIrLayerRecord layer,
            ref LayerRenderPlan plan)
        {
            var colorCount = 0;
            var animatedColorCount = 0;
            for (var localProperty = 0; localProperty < layer.PropertyCount; localProperty++)
            {
                int propertyIndex = layer.FirstProperty + localProperty;
                LottiePropertyIrPropertyRecord property = LottiePropertyIr.ReadPropertyUnchecked(
                    geometryArena.PropertyBytes,
                    geometryArena.PropertyHeader,
                    propertyIndex);
                int semantic = LayerPropertySemantic(property, layer);
                if (((semantic == LayerSemantic.Anchor ||
                      semantic == LayerSemantic.Position ||
                      semantic == LayerSemantic.Scale) &&
                     property.ValueType == LottiePropertyValueType.Float3) ||
                    PathEquals(property, layer, "/ks/p/z"))
                {
                    plan.HasUnsupportedLayerTransform = true;
                }
                switch (semantic)
                {
                    case LayerSemantic.Anchor: plan.AnchorProperty = propertyIndex; break;
                    case LayerSemantic.Position: plan.PositionProperty = propertyIndex; break;
                    case LayerSemantic.PositionX: plan.PositionXProperty = propertyIndex; break;
                    case LayerSemantic.PositionY: plan.PositionYProperty = propertyIndex; break;
                    case LayerSemantic.Scale: plan.ScaleProperty = propertyIndex; break;
                    case LayerSemantic.Rotation: plan.RotationProperty = propertyIndex; break;
                    case LayerSemantic.RotationZ: plan.RotationZProperty = propertyIndex; break;
                    case LayerSemantic.Skew: plan.SkewProperty = propertyIndex; break;
                    case LayerSemantic.SkewAxis: plan.SkewAxisProperty = propertyIndex; break;
                    case LayerSemantic.Opacity: plan.OpacityProperty = propertyIndex; break;
                }

                if (property.Kind == LottiePropertyKind.Color)
                {
                    colorCount++;
                    plan.ColorProperty = propertyIndex;
                    if (!property.IsStatic)
                    {
                        animatedColorCount++;
                        plan.ColorAnimated = true;
                    }
                }
                else if (!property.IsStatic && semantic == LayerSemantic.None)
                {
                    plan.HasUnsupportedAnimation = true;
                }
            }

            if (colorCount != 1)
            {
                plan.ColorProperty = -1;
                if (animatedColorCount > 0)
                    plan.HasUnsupportedAnimation = true;
            }
        }

        private int LayerPropertySemantic(
            in LottiePropertyIrPropertyRecord property,
            in LottiePropertyIrLayerRecord layer)
        {
            if (PathEquals(property, layer, "/ks/a")) return LayerSemantic.Anchor;
            if (PathEquals(property, layer, "/ks/p")) return LayerSemantic.Position;
            if (PathEquals(property, layer, "/ks/p/x")) return LayerSemantic.PositionX;
            if (PathEquals(property, layer, "/ks/p/y")) return LayerSemantic.PositionY;
            if (PathEquals(property, layer, "/ks/s")) return LayerSemantic.Scale;
            if (PathEquals(property, layer, "/ks/r")) return LayerSemantic.Rotation;
            if (PathEquals(property, layer, "/ks/rz")) return LayerSemantic.RotationZ;
            if (PathEquals(property, layer, "/ks/sk")) return LayerSemantic.Skew;
            if (PathEquals(property, layer, "/ks/sa")) return LayerSemantic.SkewAxis;
            if (PathEquals(property, layer, "/ks/o")) return LayerSemantic.Opacity;
            return LayerSemantic.None;
        }

        private bool PathEquals(
            in LottiePropertyIrPropertyRecord property,
            in LottiePropertyIrLayerRecord layer,
            string suffix)
        {
            if (property.JsonPointerLength != layer.JsonPointerLength + suffix.Length)
                return false;
            NativeArray<byte> bytes = geometryArena.PropertyBytes;
            for (var index = 0; index < layer.JsonPointerLength; index++)
            {
                if (bytes[property.JsonPointerOffset + index] != bytes[layer.JsonPointerOffset + index])
                    return false;
            }
            for (var index = 0; index < suffix.Length; index++)
            {
                if (bytes[property.JsonPointerOffset + layer.JsonPointerLength + index] !=
                    (byte)suffix[index])
                {
                    return false;
                }
            }
            return true;
        }

        private bool HasUnsupportedLayerTransformRoute(int sourceArrayIndex)
        {
            const LottieFeature unsupported =
                LottieFeature.ThreeDimensionalLayers |
                LottieFeature.AutoOrient;
            ReadOnlySpan<LottieLayerRouteInfo> routes = asset.LayerRoutes;
            for (var index = 0; index < routes.Length; index++)
            {
                LottieLayerRouteInfo route = routes[index];
                if (route.CompositionSlot == 0 &&
                    route.SourceArraySlot == sourceArrayIndex)
                {
                    return (route.Features & unsupported) != 0;
                }
            }
            return false;
        }

        private bool HasEligibleTransformChain(int layerIndex)
        {
            int current = layerIndex;
            for (var depth = 0; depth < layerPlans.Length; depth++)
            {
                if ((uint)current >= (uint)layerPlans.Length)
                    return false;
                LayerRenderPlan plan = layerPlans[current];
                if (plan.LayerRecordIndex < 0 ||
                    plan.HasUnsupportedAnimation ||
                    plan.HasNonDefaultTiming ||
                    plan.HasUnsupportedLayerTransform)
                {
                    return false;
                }
                if (plan.ParentLayerId < 0)
                    return true;
                if (plan.ParentPlanIndex < 0)
                    return false;
                current = plan.ParentPlanIndex;
            }
            return false;
        }

        private void ValidateRenderDrivenFrames()
        {
            int layerCount = layerPlans.Length;
            var basePositions = new float2[layerCount][];
            var baseColors = new Color32[layerCount][];
            var baseGradients = new float3[layerCount][];
            var baseTopology = new int[layerCount][];
            var vertexCounts = new int[layerCount];
            var topologyCounts = new int[layerCount];
            var localVertexIndices = new int[geometryArena.Header.MaxVertexCount];
            var frameDeltas = new float3x3[layerCount];
            var frameStyles = new float4[layerCount];
            LottieBakedIrFrame baseFrame = LottieBakedIr.ReadFrame(
                geometryArena.Bytes,
                geometryArena.Header,
                0);

            for (var vertexIndex = 0; vertexIndex < baseFrame.VertexCount; vertexIndex++)
            {
                int owner = ReadLayerOwner(baseFrame, vertexIndex);
                if (IsRenderDrivenOwner(owner))
                    vertexCounts[owner]++;
            }
            for (var owner = 0; owner < layerCount; owner++)
            {
                if (!IsRenderDrivenOwner(owner))
                    continue;
                if (vertexCounts[owner] <= 0)
                {
                    DisableRenderDrivenLayer(owner);
                    continue;
                }
                basePositions[owner] = new float2[vertexCounts[owner]];
                baseColors[owner] = new Color32[vertexCounts[owner]];
                baseGradients[owner] = new float3[vertexCounts[owner]];
            }

            ResetLocalVertexIndices(localVertexIndices, baseFrame.VertexCount);
            Array.Clear(vertexCounts, 0, vertexCounts.Length);
            for (var vertexIndex = 0; vertexIndex < baseFrame.VertexCount; vertexIndex++)
            {
                int owner = ReadLayerOwner(baseFrame, vertexIndex);
                if (!IsRenderDrivenOwner(owner))
                    continue;
                int localIndex = vertexCounts[owner]++;
                localVertexIndices[vertexIndex] = localIndex;
                basePositions[owner][localIndex] = ReadBakedPosition(baseFrame, vertexIndex);
                baseColors[owner][localIndex] = ReadBakedColor(baseFrame, vertexIndex);
                baseGradients[owner][localIndex] = ReadBakedGradientVertex(
                    baseFrame,
                    vertexIndex);
            }
            CountOrRejectBaseTopology(baseFrame, topologyCounts);
            for (var owner = 0; owner < layerCount; owner++)
            {
                if (!IsRenderDrivenOwner(owner))
                    continue;
                if (topologyCounts[owner] <= 0)
                {
                    DisableRenderDrivenLayer(owner);
                    continue;
                }
                baseTopology[owner] = new int[topologyCounts[owner]];
            }
            Array.Clear(topologyCounts, 0, topologyCounts.Length);
            WriteBaseTopology(
                baseFrame,
                localVertexIndices,
                topologyCounts,
                baseTopology);

            float quantizationX = geometryArena.Header.PositionExtent.x /
                                  QuantizedPositionMaximum;
            float quantizationY = geometryArena.Header.PositionExtent.y /
                                  QuantizedPositionMaximum;
            try
            {
                for (var frameIndex = 1;
                     frameIndex < geometryArena.Header.FrameCount && hasRenderDrivenLayers;
                     frameIndex++)
                {
                    EvaluatePropertiesSingleThreaded(asset.InFrame + frameIndex);
                    for (var owner = 0; owner < layerCount; owner++)
                    {
                        if (!IsRenderDrivenOwner(owner))
                            continue;
                        LayerRenderPlan plan = layerPlans[owner];
                        float3x3 currentWorld = ComposeWorldTransform(owner);
                        float3x3 delta = ComposeUnityDelta(
                            currentWorld,
                            baseWorldTransforms[owner]);
                        float opacity = math.saturate(
                            ReadScalar(plan.OpacityProperty, 100f) * 0.01f);
                        float4 color = plan.ColorProperty >= 0
                            ? math.saturate(evaluatedProperties[plan.ColorProperty])
                            : new float4(1f, 1f, 1f, 1f);
                        color.w = opacity / plan.BaseOpacity *
                                  (plan.ColorProperty >= 0
                                      ? color.w / plan.BaseColorAlpha
                                      : 1f);
                        if (!math.all(math.isfinite(delta.c0)) ||
                            !math.all(math.isfinite(delta.c1)) ||
                            !math.all(math.isfinite(delta.c2)) ||
                            !math.all(math.isfinite(color)))
                        {
                            DisableRenderDrivenLayer(owner);
                            continue;
                        }
                        frameDeltas[owner] = delta;
                        frameStyles[owner] = color;
                    }

                    LottieBakedIrFrame frame = LottieBakedIr.ReadFrame(
                        geometryArena.Bytes,
                        geometryArena.Header,
                        frameIndex);
                    ResetLocalVertexIndices(localVertexIndices, frame.VertexCount);
                    Array.Clear(vertexCounts, 0, vertexCounts.Length);
                    for (var vertexIndex = 0; vertexIndex < frame.VertexCount; vertexIndex++)
                    {
                        int owner = ReadLayerOwner(frame, vertexIndex);
                        if (!IsRenderDrivenOwner(owner))
                            continue;
                        int localIndex = vertexCounts[owner]++;
                        if (localIndex >= basePositions[owner].Length)
                        {
                            DisableRenderDrivenLayer(owner);
                            continue;
                        }
                        localVertexIndices[vertexIndex] = localIndex;
                        if (!FrameVertexMatches(
                                frame,
                                vertexIndex,
                                basePositions[owner][localIndex],
                                baseColors[owner][localIndex],
                                baseGradients[owner][localIndex],
                                frameDeltas[owner],
                                frameStyles[owner],
                                layerPlans[owner].ColorProperty >= 0,
                                quantizationX,
                                quantizationY))
                        {
                            DisableRenderDrivenLayer(owner);
                        }
                    }
                    for (var owner = 0; owner < layerCount; owner++)
                    {
                        if (IsRenderDrivenOwner(owner) &&
                            vertexCounts[owner] != basePositions[owner].Length)
                        {
                            DisableRenderDrivenLayer(owner);
                        }
                    }

                    Array.Clear(topologyCounts, 0, topologyCounts.Length);
                    CompareTopology(
                        frame,
                        localVertexIndices,
                        topologyCounts,
                        baseTopology);
                    for (var owner = 0; owner < layerCount; owner++)
                    {
                        if (IsRenderDrivenOwner(owner) &&
                            topologyCounts[owner] != baseTopology[owner].Length)
                        {
                            DisableRenderDrivenLayer(owner);
                        }
                    }
                }
            }
            finally
            {
                EvaluatePropertiesSingleThreaded(asset.InFrame);
            }

            hasRenderDrivenLayers = false;
            for (var owner = 0; owner < layerCount; owner++)
                hasRenderDrivenLayers |= layerPlans[owner].RenderDriven;
        }

        private void CountOrRejectBaseTopology(
            in LottieBakedIrFrame frame,
            int[] topologyCounts)
        {
            if (frame.IndexCount % 3 != 0)
            {
                for (var owner = 0; owner < layerPlans.Length; owner++)
                    DisableRenderDrivenLayer(owner);
                return;
            }

            for (var index = 0; index < frame.IndexCount; index += 3)
            {
                int firstOwner = ReadLayerOwner(frame, ReadBakedIndex(frame, index));
                int secondOwner = ReadLayerOwner(frame, ReadBakedIndex(frame, index + 1));
                int thirdOwner = ReadLayerOwner(frame, ReadBakedIndex(frame, index + 2));
                if (firstOwner != secondOwner || firstOwner != thirdOwner)
                {
                    if (IsRenderDrivenOwner(firstOwner)) DisableRenderDrivenLayer(firstOwner);
                    if (IsRenderDrivenOwner(secondOwner)) DisableRenderDrivenLayer(secondOwner);
                    if (IsRenderDrivenOwner(thirdOwner)) DisableRenderDrivenLayer(thirdOwner);
                    continue;
                }
                if (IsRenderDrivenOwner(firstOwner))
                    topologyCounts[firstOwner] += 3;
            }
        }

        private void WriteBaseTopology(
            in LottieBakedIrFrame frame,
            int[] localVertexIndices,
            int[] topologyCounts,
            int[][] destinationTopology)
        {
            for (var index = 0; index < frame.IndexCount; index += 3)
            {
                int first = ReadBakedIndex(frame, index);
                int second = ReadBakedIndex(frame, index + 1);
                int third = ReadBakedIndex(frame, index + 2);
                int owner = ReadLayerOwner(frame, first);
                if (!IsRenderDrivenOwner(owner) ||
                    ReadLayerOwner(frame, second) != owner ||
                    ReadLayerOwner(frame, third) != owner)
                {
                    continue;
                }
                int destination = topologyCounts[owner];
                destinationTopology[owner][destination] = localVertexIndices[first];
                destinationTopology[owner][destination + 1] = localVertexIndices[second];
                destinationTopology[owner][destination + 2] = localVertexIndices[third];
                topologyCounts[owner] += 3;
            }
        }

        private void CompareTopology(
            in LottieBakedIrFrame frame,
            int[] localVertexIndices,
            int[] topologyCounts,
            int[][] expectedTopology)
        {
            if (frame.IndexCount % 3 != 0)
            {
                for (var owner = 0; owner < layerPlans.Length; owner++)
                    DisableRenderDrivenLayer(owner);
                return;
            }
            for (var index = 0; index < frame.IndexCount; index += 3)
            {
                int first = ReadBakedIndex(frame, index);
                int second = ReadBakedIndex(frame, index + 1);
                int third = ReadBakedIndex(frame, index + 2);
                int firstOwner = ReadLayerOwner(frame, first);
                int secondOwner = ReadLayerOwner(frame, second);
                int thirdOwner = ReadLayerOwner(frame, third);
                if (firstOwner != secondOwner || firstOwner != thirdOwner)
                {
                    if (IsRenderDrivenOwner(firstOwner)) DisableRenderDrivenLayer(firstOwner);
                    if (IsRenderDrivenOwner(secondOwner)) DisableRenderDrivenLayer(secondOwner);
                    if (IsRenderDrivenOwner(thirdOwner)) DisableRenderDrivenLayer(thirdOwner);
                    continue;
                }
                if (!IsRenderDrivenOwner(firstOwner))
                    continue;

                int destination = topologyCounts[firstOwner];
                int[] expected = expectedTopology[firstOwner];
                if (expected == null ||
                    destination + 3 > expected.Length ||
                    localVertexIndices[first] < 0 ||
                    localVertexIndices[second] < 0 ||
                    localVertexIndices[third] < 0 ||
                    expected[destination] != localVertexIndices[first] ||
                    expected[destination + 1] != localVertexIndices[second] ||
                    expected[destination + 2] != localVertexIndices[third])
                {
                    DisableRenderDrivenLayer(firstOwner);
                    continue;
                }
                topologyCounts[firstOwner] += 3;
            }
        }

        private bool FrameVertexMatches(
            in LottieBakedIrFrame frame,
            int vertexIndex,
            float2 basePosition,
            Color32 baseColor,
            float3 baseGradient,
            in float3x3 delta,
            in float4 style,
            bool replaceColor,
            float quantizationX,
            float quantizationY)
        {
            float2 actualPosition = ReadBakedPosition(frame, vertexIndex);
            float3 expectedPosition = math.mul(
                delta,
                new float3(basePosition.x, basePosition.y, 1f));
            float toleranceX = math.abs(delta.c0.x) * quantizationX +
                               math.abs(delta.c1.x) * quantizationY +
                               quantizationX + PositionComparisonEpsilon;
            float toleranceY = math.abs(delta.c0.y) * quantizationX +
                               math.abs(delta.c1.y) * quantizationY +
                               quantizationY + PositionComparisonEpsilon;
            if (math.abs(actualPosition.x - expectedPosition.x) > toleranceX ||
                math.abs(actualPosition.y - expectedPosition.y) > toleranceY)
            {
                return false;
            }

            float3 actualGradient = ReadBakedGradientVertex(frame, vertexIndex);
            if ((int)actualGradient.z != (int)baseGradient.z ||
                math.any(math.asuint(actualGradient.xy) != math.asuint(baseGradient.xy)))
            {
                return false;
            }

            Color32 actualColor = ReadBakedColor(frame, vertexIndex);
            int expectedRed = replaceColor
                ? Mathf.Clamp(Mathf.RoundToInt(style.x * 255f), 0, 255)
                : baseColor.r;
            int expectedGreen = replaceColor
                ? Mathf.Clamp(Mathf.RoundToInt(style.y * 255f), 0, 255)
                : baseColor.g;
            int expectedBlue = replaceColor
                ? Mathf.Clamp(Mathf.RoundToInt(style.z * 255f), 0, 255)
                : baseColor.b;
            int expectedAlpha = Mathf.Clamp(
                Mathf.RoundToInt(baseColor.a * style.w),
                0,
                255);
            return math.abs(actualColor.r - expectedRed) <= ColorComparisonTolerance &&
                   math.abs(actualColor.g - expectedGreen) <= ColorComparisonTolerance &&
                   math.abs(actualColor.b - expectedBlue) <= ColorComparisonTolerance &&
                   math.abs(actualColor.a - expectedAlpha) <= ColorComparisonTolerance;
        }

        private float2 ReadBakedPosition(in LottieBakedIrFrame frame, int vertexIndex)
        {
            int offset = geometryArena.Header.VertexDataOffset + frame.VertexByteOffset +
                         vertexIndex * LottieBakedIr.PackedVertexStride;
            return new float2(
                geometryArena.Header.PositionCenter.x +
                geometryArena.Header.PositionExtent.x *
                (LottieBakedIr.ReadInt16(geometryArena.Bytes, offset) /
                 (float)QuantizedPositionMaximum),
                geometryArena.Header.PositionCenter.y +
                geometryArena.Header.PositionExtent.y *
                (LottieBakedIr.ReadInt16(geometryArena.Bytes, offset + 2) /
                 (float)QuantizedPositionMaximum));
        }

        private Color32 ReadBakedColor(in LottieBakedIrFrame frame, int vertexIndex)
        {
            int offset = geometryArena.Header.VertexDataOffset + frame.VertexByteOffset +
                         vertexIndex * LottieBakedIr.PackedVertexStride + 4;
            return new Color32(
                geometryArena.Bytes[offset],
                geometryArena.Bytes[offset + 1],
                geometryArena.Bytes[offset + 2],
                geometryArena.Bytes[offset + 3]);
        }

        private float3 ReadBakedGradientVertex(
            in LottieBakedIrFrame frame,
            int vertexIndex)
        {
            int offset = geometryArena.Header.VertexDataOffset + frame.VertexByteOffset +
                         vertexIndex * LottieBakedIr.PackedVertexStride;
            return new float3(
                LottieBakedIr.ReadSingle(geometryArena.Bytes, offset + 12),
                LottieBakedIr.ReadSingle(geometryArena.Bytes, offset + 16),
                LottieBakedIr.ReadInt32(geometryArena.Bytes, offset + 20));
        }

        private int ReadLayerOwner(in LottieBakedIrFrame frame, int vertexIndex)
        {
            int offset = geometryArena.Header.VertexDataOffset + frame.VertexByteOffset +
                         vertexIndex * LottieBakedIr.PackedVertexStride + 8;
            return LottieBakedIr.ReadInt32(geometryArena.Bytes, offset);
        }

        private int ReadBakedIndex(in LottieBakedIrFrame frame, int index)
        {
            int offset = geometryArena.Header.IndexDataOffset + frame.IndexByteOffset +
                         index * sizeof(uint);
            return checked((int)LottieBakedIr.ReadUInt32(geometryArena.Bytes, offset));
        }

        private static void ResetLocalVertexIndices(int[] indices, int count)
        {
            for (var index = 0; index < count; index++)
                indices[index] = -1;
        }

        private bool IsRenderDrivenOwner(int owner)
        {
            return (uint)owner < (uint)layerPlans.Length && layerPlans[owner].RenderDriven;
        }

        private void DisableRenderDrivenLayer(int owner)
        {
            if ((uint)owner >= (uint)layerPlans.Length || !layerPlans[owner].RenderDriven)
                return;
            LayerRenderPlan plan = layerPlans[owner];
            plan.RenderDriven = false;
            layerPlans[owner] = plan;
            hasRenderDrivenLayers = false;
            for (var index = 0; index < layerPlans.Length; index++)
                hasRenderDrivenLayers |= layerPlans[index].RenderDriven;
        }

        private ushort GetRenderDrivenEligibility()
        {
            ushort result = 0;
            for (var owner = 0;
                 owner < layerPlans.Length && owner < MaximumRenderDrivenLayers;
                 owner++)
            {
                if (layerPlans[owner].RenderDriven)
                    result |= (ushort)(1 << owner);
            }
            return result;
        }

        private void ApplyRenderDrivenEligibility(ushort eligibility)
        {
            hasRenderDrivenLayers = false;
            for (var owner = 0; owner < layerPlans.Length; owner++)
            {
                LayerRenderPlan plan = layerPlans[owner];
                plan.RenderDriven &= owner < MaximumRenderDrivenLayers &&
                                     (eligibility & 1 << owner) != 0;
                layerPlans[owner] = plan;
                hasRenderDrivenLayers |= plan.RenderDriven;
            }
        }

        private bool HasUniformBaseColor(int sourceLayerIndex, int colorPropertyIndex)
        {
            float4 color = evaluatedProperties[colorPropertyIndex];
            int expectedRed = Mathf.Clamp(Mathf.RoundToInt(color.x * 255f), 0, 255);
            int expectedGreen = Mathf.Clamp(Mathf.RoundToInt(color.y * 255f), 0, 255);
            int expectedBlue = Mathf.Clamp(Mathf.RoundToInt(color.z * 255f), 0, 255);
            LottieBakedIrFrame frame = LottieBakedIr.ReadFrame(
                geometryArena.Bytes,
                geometryArena.Header,
                0);
            int sourceOffset = geometryArena.Header.VertexDataOffset + frame.VertexByteOffset;
            var found = false;
            for (var vertexIndex = 0; vertexIndex < frame.VertexCount; vertexIndex++)
            {
                int vertexOffset = sourceOffset + vertexIndex * LottieBakedIr.PackedVertexStride;
                if (LottieBakedIr.ReadInt32(geometryArena.Bytes, vertexOffset + 8) != sourceLayerIndex)
                    continue;
                found = true;
                if (math.abs(geometryArena.Bytes[vertexOffset + 4] - expectedRed) > 1 ||
                    math.abs(geometryArena.Bytes[vertexOffset + 5] - expectedGreen) > 1 ||
                    math.abs(geometryArena.Bytes[vertexOffset + 6] - expectedBlue) > 1)
                {
                    return false;
                }
            }
            return found;
        }

        private void UpdateRenderDrivenLayers()
        {
            for (var index = 0; index < layerPlans.Length; index++)
            {
                LayerRenderPlan plan = layerPlans[index];
                if (!plan.RenderDriven)
                    continue;

                float3x3 currentWorld = ComposeWorldTransform(index);
                float3x3 unityDelta = ComposeUnityDelta(
                    currentWorld,
                    baseWorldTransforms[index]);
                float mode = plan.ColorProperty >= 0 ? 2f : 1f;
                float opacity = math.saturate(ReadScalar(plan.OpacityProperty, 100f) * 0.01f);
                float4 style = plan.ColorProperty >= 0
                    ? math.saturate(evaluatedProperties[plan.ColorProperty])
                    : new float4(1f, 1f, 1f, 1f);
                style.w = opacity / plan.BaseOpacity *
                          (plan.ColorProperty >= 0 ? style.w / plan.BaseColorAlpha : 1f);

                int owner = plan.SourceArrayIndex;
                materialProperties.SetVector(
                    LayerRow0PropertyIds[owner],
                    new Vector4(unityDelta.c0.x, unityDelta.c1.x, unityDelta.c2.x, mode));
                materialProperties.SetVector(
                    LayerRow1PropertyIds[owner],
                    new Vector4(unityDelta.c0.y, unityDelta.c1.y, unityDelta.c2.y, 0f));
                materialProperties.SetVector(
                    LayerStylePropertyIds[owner],
                    new Vector4(style.x, style.y, style.z, style.w));
            }
        }

        private float3x3 ComposeUnityDelta(
            in float3x3 currentWorld,
            in float3x3 baseWorld)
        {
            float3x3 lottieToUnity = new float3x3(
                new float3(0.01f, 0f, 0f),
                new float3(0f, -0.01f, 0f),
                new float3(-asset.Width * 0.005f, asset.Height * 0.005f, 1f));
            float3x3 unityToLottie = new float3x3(
                new float3(100f, 0f, 0f),
                new float3(0f, -100f, 0f),
                new float3(asset.Width * 0.5f, asset.Height * 0.5f, 1f));
            float3x3 sourceDelta = math.mul(currentWorld, math.inverse(baseWorld));
            return math.mul(math.mul(lottieToUnity, sourceDelta), unityToLottie);
        }

        private float3x3 ComposeWorldTransform(int index)
        {
            return ComposeWorldTransform(index, evaluatedProperties);
        }

        private float3x3 ComposeWorldTransform(
            int index,
            NativeArray<float4> properties)
        {
            float3x3 world = ComposeLocalTransform(layerPlans[index], properties);
            int parent = layerPlans[index].ParentPlanIndex;
            for (var depth = 0; parent >= 0 && depth < layerPlans.Length; depth++)
            {
                world = math.mul(
                    ComposeLocalTransform(layerPlans[parent], properties),
                    world);
                parent = layerPlans[parent].ParentPlanIndex;
            }
            return world;
        }

        private float3x3 ComposeLocalTransform(
            in LayerRenderPlan plan,
            NativeArray<float4> properties)
        {
            float2 anchor = ReadFloat2(properties, plan.AnchorProperty, float2.zero);
            float2 position = plan.PositionProperty >= 0
                ? ReadFloat2(properties, plan.PositionProperty, float2.zero)
                : new float2(
                    ReadScalar(properties, plan.PositionXProperty, 0f),
                    ReadScalar(properties, plan.PositionYProperty, 0f));
            float2 scale = ReadFloat2(
                properties,
                plan.ScaleProperty,
                new float2(100f, 100f));
            float rotation = plan.RotationProperty >= 0
                ? ReadScalar(properties, plan.RotationProperty, 0f)
                : ReadScalar(properties, plan.RotationZProperty, 0f);
            return LottieMath.Compose2D(
                anchor,
                position,
                rotation,
                scale,
                ReadScalar(properties, plan.SkewProperty, 0f),
                ReadScalar(properties, plan.SkewAxisProperty, 0f));
        }

        private float ReadScalar(int propertyIndex, float fallback)
        {
            return ReadScalar(evaluatedProperties, propertyIndex, fallback);
        }

        private static float ReadScalar(
            NativeArray<float4> properties,
            int propertyIndex,
            float fallback)
        {
            return propertyIndex >= 0 && properties.IsCreated
                ? properties[propertyIndex].x
                : fallback;
        }

        private static float2 ReadFloat2(
            NativeArray<float4> properties,
            int propertyIndex,
            float2 fallback)
        {
            return propertyIndex >= 0 && properties.IsCreated
                ? properties[propertyIndex].xy
                : fallback;
        }

        private bool IsPropertyUsedByRenderDrivenLayer(int propertyIndex)
        {
            for (var layerIndex = 0; layerIndex < layerPlans.Length; layerIndex++)
            {
                LayerRenderPlan layer = layerPlans[layerIndex];
                if (!layer.RenderDriven)
                    continue;
                if (layer.ColorProperty == propertyIndex || layer.OpacityProperty == propertyIndex)
                    return true;
            }
            for (var owner = 0; owner < layerPlans.Length; owner++)
            {
                if (!layerPlans[owner].ContainsTransformProperty(propertyIndex))
                    continue;
                var affectsRenderDrivenLayer = false;
                for (var candidate = 0; candidate < layerPlans.Length; candidate++)
                {
                    if (!layerPlans[candidate].IsShapeLayer ||
                        !IsDescendantOrSelf(candidate, owner))
                    {
                        continue;
                    }
                    if (!layerPlans[candidate].RenderDriven)
                        return false;
                    affectsRenderDrivenLayer = true;
                }
                return affectsRenderDrivenLayer;
            }
            return false;
        }

        private bool IsDescendantOrSelf(int candidate, int ancestor)
        {
            int current = candidate;
            for (var depth = 0; depth < layerPlans.Length; depth++)
            {
                if (current == ancestor)
                    return true;
                if ((uint)current >= (uint)layerPlans.Length)
                    return false;
                current = layerPlans[current].ParentPlanIndex;
                if (current < 0)
                    return false;
            }
            return false;
        }

        private void InitializeLayerProperties()
        {
            for (var index = 0; index < MaximumRenderDrivenLayers; index++)
            {
                materialProperties.SetVector(
                    LayerRow0PropertyIds[index],
                    new Vector4(1f, 0f, 0f, 0f));
                materialProperties.SetVector(
                    LayerRow1PropertyIds[index],
                    new Vector4(0f, 1f, 0f, 0f));
                materialProperties.SetVector(
                    LayerStylePropertyIds[index],
                    Vector4.one);
            }
        }

        private static bool BindingKindMatches(
            LottiePropertyValueType propertyType,
            LottieBindingValueKind bindingType)
        {
            return propertyType switch
            {
                LottiePropertyValueType.Scalar => bindingType == LottieBindingValueKind.Number,
                LottiePropertyValueType.Float2 => bindingType == LottieBindingValueKind.Vector2,
                LottiePropertyValueType.Float3 => bindingType == LottieBindingValueKind.Vector3,
                LottiePropertyValueType.Float4 => bindingType == LottieBindingValueKind.Vector4,
                _ => false
            };
        }

        private static int[] CreateLayerPropertyIds(string prefix)
        {
            var result = new int[MaximumRenderDrivenLayers];
            for (var index = 0; index < result.Length; index++)
                result[index] = Shader.PropertyToID(prefix + index);
            return result;
        }

        private static class LayerSemantic
        {
            internal const int None = 0;
            internal const int Anchor = 1;
            internal const int Position = 2;
            internal const int PositionX = 3;
            internal const int PositionY = 4;
            internal const int Scale = 5;
            internal const int Rotation = 6;
            internal const int RotationZ = 7;
            internal const int Skew = 8;
            internal const int SkewAxis = 9;
            internal const int Opacity = 10;
        }

        private struct LayerRenderPlan
        {
            internal int LayerRecordIndex;
            internal int SourceArrayIndex;
            internal int LayerId;
            internal int ParentLayerId;
            internal int ParentPlanIndex;
            internal int AnchorProperty;
            internal int PositionProperty;
            internal int PositionXProperty;
            internal int PositionYProperty;
            internal int ScaleProperty;
            internal int RotationProperty;
            internal int RotationZProperty;
            internal int SkewProperty;
            internal int SkewAxisProperty;
            internal int OpacityProperty;
            internal int ColorProperty;
            internal float BaseOpacity;
            internal float BaseColorAlpha;
            internal bool IsShapeLayer;
            internal bool HasUnsupportedAnimation;
            internal bool HasNonDefaultTiming;
            internal bool HasUnsupportedLayerTransform;
            internal bool ColorAnimated;
            internal bool RenderDriven;

            internal static LayerRenderPlan Create()
            {
                return new LayerRenderPlan
                {
                    LayerRecordIndex = -1,
                    SourceArrayIndex = -1,
                    LayerId = -1,
                    ParentLayerId = -1,
                    ParentPlanIndex = -1,
                    AnchorProperty = -1,
                    PositionProperty = -1,
                    PositionXProperty = -1,
                    PositionYProperty = -1,
                    ScaleProperty = -1,
                    RotationProperty = -1,
                    RotationZProperty = -1,
                    SkewProperty = -1,
                    SkewAxisProperty = -1,
                    OpacityProperty = -1,
                    ColorProperty = -1
                };
            }

            internal bool ContainsTransformProperty(int propertyIndex)
            {
                return propertyIndex == AnchorProperty ||
                       propertyIndex == PositionProperty ||
                       propertyIndex == PositionXProperty ||
                       propertyIndex == PositionYProperty ||
                       propertyIndex == ScaleProperty ||
                       propertyIndex == RotationProperty ||
                       propertyIndex == RotationZProperty ||
                       propertyIndex == SkewProperty ||
                       propertyIndex == SkewAxisProperty;
            }
        }
    }
}
