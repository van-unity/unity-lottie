using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace BabyCheese.Lottie.Tests
{
    public sealed class LottieManagedRenderDrivenTests
    {
        private const string StaticGeometryPath = "Assets/__BabyCheeseRenderDrivenStatic.json";
        private const string MorphGeometryPath = "Assets/__BabyCheeseRenderDrivenMorph.json";
        private const string PathMorphPath = "Assets/__BabyCheeseRenderDrivenPathMorph.json";
        private const string GradientPath = "Assets/__BabyCheeseRenderDrivenGradient.json";
        private const string GradientEndpointPath = "Assets/__BabyCheeseRenderDrivenGradientEndpoint.json";
        private const string StaticGradientPath = "Assets/__BabyCheeseRenderDrivenStaticGradient.json";
        private const string UnsupportedParentPath = "Assets/__BabyCheeseRenderDrivenParent.json";
        private const string TimedLayerPath = "Assets/__BabyCheeseRenderDrivenTimed.json";
        private const string PartialParentPath = "Assets/__BabyCheeseRenderDrivenPartialParent.json";
        private const string HitTestOverlapPath = "Assets/__BabyCheeseHitTestOverlap.json";
        private const string HitTestMovingPath = "Assets/__BabyCheeseHitTestMoving.json";
        private const string HitTestTransformPath = "Assets/__BabyCheeseHitTestTransform.json";
        private const string HitTestNestedPath = "Assets/__BabyCheeseHitTestNested.json";
        private const string HitTestMattePath = "Assets/__BabyCheeseHitTestMatte.json";
        private const string HitTestDegeneratePath = "Assets/__BabyCheeseHitTestDegenerate.json";

        [TearDown]
        public void DeleteProbes()
        {
            if (File.Exists(StaticGeometryPath))
                AssetDatabase.DeleteAsset(StaticGeometryPath);
            if (File.Exists(MorphGeometryPath))
                AssetDatabase.DeleteAsset(MorphGeometryPath);
            if (File.Exists(PathMorphPath))
                AssetDatabase.DeleteAsset(PathMorphPath);
            if (File.Exists(GradientPath))
                AssetDatabase.DeleteAsset(GradientPath);
            if (File.Exists(GradientEndpointPath))
                AssetDatabase.DeleteAsset(GradientEndpointPath);
            if (File.Exists(StaticGradientPath))
                AssetDatabase.DeleteAsset(StaticGradientPath);
            if (File.Exists(UnsupportedParentPath))
                AssetDatabase.DeleteAsset(UnsupportedParentPath);
            if (File.Exists(TimedLayerPath))
                AssetDatabase.DeleteAsset(TimedLayerPath);
            if (File.Exists(PartialParentPath))
                AssetDatabase.DeleteAsset(PartialParentPath);
            if (File.Exists(HitTestOverlapPath))
                AssetDatabase.DeleteAsset(HitTestOverlapPath);
            if (File.Exists(HitTestMovingPath))
                AssetDatabase.DeleteAsset(HitTestMovingPath);
            if (File.Exists(HitTestTransformPath))
                AssetDatabase.DeleteAsset(HitTestTransformPath);
            if (File.Exists(HitTestNestedPath))
                AssetDatabase.DeleteAsset(HitTestNestedPath);
            if (File.Exists(HitTestMattePath))
                AssetDatabase.DeleteAsset(HitTestMattePath);
            if (File.Exists(HitTestDegeneratePath))
                AssetDatabase.DeleteAsset(HitTestDegeneratePath);
        }

        [Test]
        public void StaticGeometryUsesExactLpirTransformOpacityColorBindingAndZeroGc()
        {
            LottieAsset asset = Import(StaticGeometryPath, false);
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            Assert.That(asset.Bindings.Length, Is.EqualTo(1));
            var gameObject = new GameObject("Render-driven managed Lottie");
            try
            {
                var renderer = gameObject.AddComponent<LottieRenderer>();
                renderer.BackendPreference = LottieBackendPreference.Managed;
                renderer.Asset = asset;
                renderer.SeekFrame(10.5f);

                var properties = new MaterialPropertyBlock();
                renderer.MeshRenderer.GetPropertyBlock(properties);
                Vector4 row0 = properties.GetVector("_LottieLayerRow0_0");
                Vector4 row1 = properties.GetVector("_LottieLayerRow1_0");
                Vector4 style = properties.GetVector("_LottieLayerStyle_0");
                Assert.That(row0.w, Is.EqualTo(2f), "The single solid color should be shader-driven.");
                Assert.That(row0.x, Is.EqualTo(1f).Within(0.0001f));
                Assert.That(row1.y, Is.EqualTo(1f).Within(0.0001f));
                Assert.That(row0.z, Is.EqualTo(0.05f).Within(0.001f));
                Assert.That(style.w, Is.EqualTo(0.75f).Within(0.001f));
                Assert.That(properties.GetFloat("_LottieFrame"), Is.Zero);
                AssertSharedMeshContainsOnlyBaseFrame(asset, renderer.MeshFilter.sharedMesh);

                LottieBinding binding = asset.Bindings[0];
                Assert.That(renderer.TrySetBinding(binding.Id, Color.blue), Is.True);
                renderer.MeshRenderer.GetPropertyBlock(properties);
                style = properties.GetVector("_LottieLayerStyle_0");
                Assert.That(style.x, Is.Zero.Within(0.0001f));
                Assert.That(style.y, Is.Zero.Within(0.0001f));
                Assert.That(style.z, Is.EqualTo(1f).Within(0.0001f));
                ulong colorId = LottieAsset.ComputePropertyId(binding.PropertyPath.AsSpan());
                Assert.That(renderer.TryGetEvaluatedProperty(colorId, out Vector4 evaluated), Is.True);
                Assert.That(evaluated.z, Is.EqualTo(1f).Within(0.0001f));

                renderer.SeekFrame(10.25f);
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (var iteration = 0; iteration < 64; iteration++)
                    renderer.SeekFrame(10f + (iteration & 1) * 0.75f);
                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

                Assert.That(renderer.ResetBinding(binding.Id), Is.True);
                renderer.MeshRenderer.GetPropertyBlock(properties);
                style = properties.GetVector("_LottieLayerStyle_0");
                Assert.That(style.x, Is.EqualTo(1f).Within(0.0001f));
                Assert.That(style.z, Is.Zero.Within(0.0001f));
                LottieGcAccounting.AssertZeroAllocations(
                    allocated,
                    "Exact LPIR-driven layer updates allocated managed memory.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void RejectedManagedBindingMutationsRestoreRequestedAndAppliedState()
        {
            LottieAsset imported = Import(StaticGeometryPath, false);
            Assert.That(imported.IsValid, Is.True, imported.ImportDiagnostic);
            Assert.That(imported.Bindings.Length, Is.EqualTo(1));
            LottieBinding supported = imported.Bindings[0];
            var unsupportedNumeric = new LottieBinding(
                "unsupported-number",
                "$/missing/numeric",
                "missing_numeric",
                -1,
                LottieBindingValueKind.Vector4,
                Vector4.zero,
                false,
                string.Empty,
                "test");
            var unsupportedBoolean = new LottieBinding(
                "unsupported-boolean",
                "$/missing/boolean",
                "missing_boolean",
                -1,
                LottieBindingValueKind.Boolean,
                Vector4.zero,
                false,
                string.Empty,
                "test");
            var asset = ScriptableObject.CreateInstance<LottieAsset>();
            asset.name = "Transactional managed bindings";
            asset.SetImportedData(
                imported.AnimationId,
                imported.AnimationName,
                imported.SourceVersion,
                imported.Width,
                imported.Height,
                imported.FrameRate,
                imported.InFrame,
                imported.OutFrame,
                RenderPath.Mesh,
                imported.NativeFeatures,
                imported.FeatureReport,
                imported.ImportDiagnostic,
                imported.BakedIr.ToArray(),
                imported.SourceJsonUtf8.ToArray(),
                imported.Markers.ToArray(),
                imported.LayerRoutes.ToArray(),
                imported.InitialThemeId,
                imported.Themes.ToArray(),
                new[] { supported, unsupportedNumeric, unsupportedBoolean },
                imported.PropertyIr.ToArray(),
                imported.TextPlan);
            Assert.That(asset.IsValid, Is.True);

            var gameObject = new GameObject("Transactional managed binding probe");
            gameObject.SetActive(false);
            try
            {
                var renderer = gameObject.AddComponent<LottieRenderer>();
                renderer.BackendPreference = LottieBackendPreference.Managed;
                renderer.Asset = asset;
                Assert.That(renderer.TrySetBinding(supported.Id, Color.blue), Is.True);
                Assert.That(
                    renderer.TrySetBinding(unsupportedNumeric.Id, Vector4.one),
                    Is.True,
                    "Inactive renderers defer backend validation until preparation.");
                string deferredState = renderer.BuildNativeBindingSlotJson();

                LogAssert.Expect(
                    LogType.Warning,
                    $"Lottie asset '{asset.name}' has a binding outside its encoded managed static or " +
                    "topology-stable morph channels. Select the native backend for arbitrary property or text " +
                    "bindings; unencoded managed channels remain at their deterministic fallback.");
                gameObject.SetActive(true);

                ulong colorId = LottieAsset.ComputePropertyId(supported.PropertyPath.AsSpan());
                Assert.That(renderer.TryGetEvaluatedProperty(colorId, out Vector4 evaluated), Is.True);
                Assert.That(evaluated.z, Is.EqualTo(1f).Within(0.0001f));

                Assert.That(renderer.ResetBinding(supported.Id), Is.False);
                Assert.That(renderer.BuildNativeBindingSlotJson(), Is.EqualTo(deferredState));
                Assert.That(renderer.TryGetEvaluatedProperty(colorId, out evaluated), Is.True);
                Assert.That(evaluated.z, Is.EqualTo(1f).Within(0.0001f));

                Assert.That(renderer.TrySetBinding(supported.Id, Color.green), Is.False);
                Assert.That(renderer.BuildNativeBindingSlotJson(), Is.EqualTo(deferredState));
                Assert.That(renderer.TryGetEvaluatedProperty(colorId, out evaluated), Is.True);
                Assert.That(evaluated.y, Is.Zero.Within(0.0001f));
                Assert.That(evaluated.z, Is.EqualTo(1f).Within(0.0001f));

                renderer.ResetBindings();
                Assert.That(renderer.BuildNativeBindingSlotJson(), Is.Empty);
                Assert.That(renderer.TryGetEvaluatedProperty(colorId, out evaluated), Is.True);
                Assert.That(evaluated.x, Is.EqualTo(1f).Within(0.0001f));
                Assert.That(evaluated.z, Is.Zero.Within(0.0001f));

                Assert.That(renderer.TrySetBinding(supported.Id, Color.blue), Is.True);
                string acceptedState = renderer.BuildNativeBindingSlotJson();
                Assert.That(
                    renderer.TrySetBinding(unsupportedNumeric.Id, Vector4.one),
                    Is.False);
                Assert.That(renderer.BuildNativeBindingSlotJson(), Is.EqualTo(acceptedState));
                Assert.That(renderer.TrySetBinding(unsupportedBoolean.Id, true), Is.False);
                Assert.That(renderer.BuildNativeBindingSlotJson(), Is.EqualTo(acceptedState));
                Assert.That(renderer.TryGetEvaluatedProperty(colorId, out evaluated), Is.True);
                Assert.That(evaluated.z, Is.EqualTo(1f).Within(0.0001f));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(gameObject);
                UnityEngine.Object.DestroyImmediate(asset);
            }
        }

        [Test]
        public void GeometryAffectingAnimationRetainsBakedFrameSelection()
        {
            LottieAsset asset = Import(MorphGeometryPath, true);
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            var gameObject = new GameObject("Morphing managed Lottie");
            try
            {
                var renderer = gameObject.AddComponent<LottieRenderer>();
                renderer.BackendPreference = LottieBackendPreference.Managed;
                renderer.Asset = asset;
                renderer.SeekFrame(11f);

                var properties = new MaterialPropertyBlock();
                renderer.MeshRenderer.GetPropertyBlock(properties);
                Assert.That(properties.GetVector("_LottieLayerRow0_0").w, Is.Zero);
                Assert.That(properties.GetFloat("_LottieFrame"), Is.EqualTo(1f));
                AssertSharedMeshContainsAllFrames(asset, renderer.MeshFilter.sharedMesh);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void ConstantCountPathMorphUsesRuntimeTessellation()
        {
            LottieAsset asset = ImportRaw(PathMorphPath, PathMorphJson());
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            StringAssert.Contains("runtime tessellation encoded", asset.ImportDiagnostic.ToLowerInvariant());
            LottieGeometryArena arena = asset.AcquireGeometryArena();
            try
            {
                Assert.That(arena.HasMorphIr, Is.True);
                Assert.That(arena.MorphHeader.IsPathAnimated, Is.True);
                Assert.That(arena.MorphHeader.ControlPointCount, Is.EqualTo(4));
            }
            finally
            {
                asset.ReleaseGeometryArena(arena);
            }

            var gameObject = new GameObject("Runtime tessellated managed Lottie");
            try
            {
                var renderer = gameObject.AddComponent<LottieRenderer>();
                renderer.BackendPreference = LottieBackendPreference.Managed;
                renderer.Asset = asset;
                renderer.SeekFrame(10.5f);

                var properties = new MaterialPropertyBlock();
                renderer.MeshRenderer.GetPropertyBlock(properties);
                Assert.That(properties.GetFloat("_LottieUseFrameSelection"), Is.Zero);
                Assert.That(properties.GetFloat("_LottieFrame"), Is.Zero);
                Assert.That(
                    renderer.MeshFilter.sharedMesh.GetSubMesh(0).vertexCount,
                    Is.GreaterThan(0));
                Assert.That(renderer.MeshFilter.sharedMesh.GetIndexCount(0), Is.GreaterThan(0));
                StringAssert.Contains("Runtime Managed Morph", renderer.MeshFilter.sharedMesh.name);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void AnimatedGradientPayloadRetainsBakedFrameSelection()
        {
            AssertBakedFrameFallback(GradientPath, AnimatedGradientJson(), 0);
        }

        [Test]
        public void TinyAnimatedGradientEndpointRetainsBakedFrameSelection()
        {
            AssertBakedFrameFallback(
                GradientEndpointPath,
                AnimatedGradientEndpointJson(),
                0);
        }

        [Test]
        public void StaticGradientSharesResourcesPreservesOverrideColorsAndDisposesAfterLastLease()
        {
            LottieAsset asset = ImportRaw(StaticGradientPath, StaticGradientJson());
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            var objects = new GameObject[25];
            var renderers = new LottieRenderer[25];
            try
            {
                for (var index = 0; index < renderers.Length; index++)
                {
                    objects[index] = new GameObject($"Static gradient instance {index}");
                    renderers[index] = objects[index].AddComponent<LottieRenderer>();
                    renderers[index].BackendPreference = LottieBackendPreference.Managed;
                    renderers[index].Asset = asset;
                }

                Mesh sharedMesh = renderers[0].MeshFilter.sharedMesh;
                Material sharedMaterial = renderers[0].MeshRenderer.sharedMaterial;
                Texture sharedAtlas = sharedMaterial.GetTexture("_LottieGradientAtlas");
                Assert.That(sharedMesh, Is.Not.Null);
                Assert.That(sharedAtlas, Is.Not.Null);
                Assert.That(sharedMaterial.enableInstancing, Is.True);
                AssertSharedMeshRetainsBakedGradientColors(sharedMesh);
                AssertSharedMeshContainsOnlyBaseFrame(asset, sharedMesh);
                for (var index = 1; index < renderers.Length; index++)
                {
                    Assert.That(renderers[index].MeshFilter.sharedMesh, Is.SameAs(sharedMesh));
                    Assert.That(renderers[index].MeshRenderer.sharedMaterial, Is.SameAs(sharedMaterial));
                    Assert.That(
                        renderers[index].MeshRenderer.sharedMaterial.GetTexture("_LottieGradientAtlas"),
                        Is.SameAs(sharedAtlas));
                }

                var properties = new MaterialPropertyBlock();
                renderers[0].MeshRenderer.GetPropertyBlock(properties);
                Assert.That(
                    properties.GetVector("_LottieLayerRow0_0").w,
                    Is.GreaterThan(0.5f),
                    "A frame-invariant gradient did not pass the all-frame shader-driving proof.");

                for (var index = 0; index < renderers.Length; index++)
                    renderers[index].SeekFrame(10.25f);
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (var iteration = 0; iteration < 8; iteration++)
                {
                    float frame = 10f + (iteration & 1) * 0.75f;
                    for (var index = 0; index < renderers.Length; index++)
                        renderers[index].SeekFrame(frame);
                }
                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

                for (var index = 0; index < objects.Length - 1; index++)
                {
                    UnityEngine.Object.DestroyImmediate(objects[index]);
                    objects[index] = null;
                }
                Assert.That(sharedMesh == null, Is.False, "The shared mesh died before the final lease.");
                Assert.That(sharedMaterial == null, Is.False, "The gradient material died before the final lease.");
                Assert.That(sharedAtlas == null, Is.False, "The gradient atlas died before the final lease.");

                UnityEngine.Object.DestroyImmediate(objects[objects.Length - 1]);
                objects[objects.Length - 1] = null;
                Assert.That(sharedMesh == null, Is.True, "The shared mesh survived its final lease.");
                Assert.That(sharedMaterial == null, Is.True, "The gradient material survived its final lease.");
                Assert.That(sharedAtlas == null, Is.True, "The gradient atlas survived its final lease.");
                LottieGcAccounting.AssertZeroAllocations(
                    allocated,
                    "Twenty-five shared gradient instances allocated during steady frame evaluation.");
            }
            finally
            {
                for (var index = 0; index < objects.Length; index++)
                {
                    if (objects[index] != null)
                        UnityEngine.Object.DestroyImmediate(objects[index]);
                }
            }
        }

        [Test]
        public void UnsupportedStaticThreeDimensionalParentDisablesChildDriving()
        {
            AssertBakedFrameFallback(UnsupportedParentPath, UnsupportedParentJson(), 0);
        }

        [Test]
        public void NonDefaultShapeTimingIsConservativelyNotShaderDriven()
        {
            AssertBakedFrameFallback(TimedLayerPath, TimedLayerJson(), 0);
        }

        [Test]
        public void ManagedHitTestUsesExactCaseInclusiveEdgesAndIndependentOverlapTruth()
        {
            LottieAsset asset = ImportRaw(HitTestOverlapPath, HitTestOverlapJson());
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            ManagedMeshBackend backend = PrepareHitTestBackend(asset, out GameObject gameObject);
            try
            {
                Assert.That(
                    backend.TryHitTestLayer(
                        "Front",
                        new Vector2(50f, 50f),
                        out bool frontHit,
                        out string failure),
                    Is.True,
                    failure);
                Assert.That(frontHit, Is.True);
                Assert.That(
                    backend.TryHitTestLayer(
                        "Back",
                        new Vector2(50f, 50f),
                        out bool backHit,
                        out failure),
                    Is.True,
                    failure);
                Assert.That(backHit, Is.True, "Each overlapping layer must report its own hit truth.");
                Assert.That(
                    backend.TryHitTestLayer(
                        "Front",
                        new Vector2(30f, 50f),
                        out bool inclusiveEdgeHit,
                        out failure),
                    Is.True,
                    failure);
                Assert.That(inclusiveEdgeHit, Is.True, "The transformed OBB edge must be inclusive.");
                Assert.That(
                    backend.TryHitTestLayer(
                        "Front",
                        new Vector2(20f, 50f),
                        out bool outsideHit,
                        out failure),
                    Is.True,
                    failure);
                Assert.That(outsideHit, Is.False);
                Assert.That(
                    backend.TryHitTestLayer(
                        "front",
                        new Vector2(50f, 50f),
                        out bool wrongCaseHit,
                        out failure),
                    Is.True,
                    failure);
                Assert.That(wrongCaseHit, Is.False, "Layer-name matching must be case-sensitive.");
            }
            finally
            {
                backend.Dispose();
                UnityEngine.Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void ManagedPointerRoutingSnapshotsEveryOverlappingHitInDeclarationOrder()
        {
            LottieAsset asset = ImportRaw(HitTestOverlapPath, HitTestOverlapJson());
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            var interactions = new[]
            {
                LayerInteraction(LottieAnimatorInteractionType.PointerDown, "Front", "front-down"),
                LayerInteraction(LottieAnimatorInteractionType.PointerEnter, "Back", "back-enter"),
                LayerInteraction(LottieAnimatorInteractionType.PointerDown, "Back", "back-down"),
                LayerInteraction(LottieAnimatorInteractionType.PointerEnter, "Front", "front-enter"),
                LayerInteraction(LottieAnimatorInteractionType.PointerUp, "Front", "front-up"),
                LayerInteraction(LottieAnimatorInteractionType.PointerUp, "Back", "back-up"),
                LayerInteraction(LottieAnimatorInteractionType.Click, "Front", "front-click"),
                LayerInteraction(LottieAnimatorInteractionType.Click, "Back", "back-click"),
                LayerInteraction(LottieAnimatorInteractionType.PointerExit, "Back", "back-exit"),
                LayerInteraction(LottieAnimatorInteractionType.PointerExit, "Front", "front-exit")
            };
            LottieAnimatorController controller = PointerController(asset, interactions);
            var gameObject = new GameObject("Managed overlapping pointer routing");
            gameObject.SetActive(false);
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.PlayOnEnable = false;
            renderer.BackendPreference = LottieBackendPreference.Managed;
            renderer.Controller = controller;
            var events = new List<string>();
            renderer.StateMachineCustomEvent += events.Add;
            try
            {
                gameObject.SetActive(true);
                Assert.That(renderer.StartStateMachine(), Is.True, renderer.LastStateMachineError);

                var overlap = new Vector2(50f, 50f);
                Assert.That(renderer.PostStateMachinePointer(
                    17,
                    LottiePointerPhase.Down,
                    overlap,
                    true), Is.True, renderer.LastStateMachineError);
                Assert.That(renderer.PostStateMachinePointer(
                    17,
                    LottiePointerPhase.Up,
                    overlap,
                    true), Is.True, renderer.LastStateMachineError);
                Assert.That(renderer.PostStateMachinePointer(
                    17,
                    LottiePointerPhase.Move,
                    new Vector2(5f, 5f),
                    true), Is.True, renderer.LastStateMachineError);
                Assert.That(renderer.PostStateMachinePointer(
                    18,
                    LottiePointerPhase.Move,
                    overlap,
                    true), Is.True, renderer.LastStateMachineError);
                Assert.That(renderer.PostStateMachinePointer(
                    18,
                    LottiePointerPhase.Cancel,
                    overlap,
                    false), Is.True, renderer.LastStateMachineError);
                Assert.That(renderer.PostStateMachinePointer(
                    19,
                    LottiePointerPhase.Down,
                    new Vector2(5f, 5f),
                    true), Is.True, renderer.LastStateMachineError);
                Assert.That(renderer.PostStateMachinePointer(
                    19,
                    LottiePointerPhase.Up,
                    overlap,
                    true), Is.True, renderer.LastStateMachineError);

                Assert.That(events, Is.EqualTo(new[]
                {
                    "front-down", "back-down", "front-up", "back-up",
                    "front-click", "back-click", "back-exit",
                    "back-enter", "front-enter", "back-enter", "front-enter",
                    "front-exit", "front-up", "back-up", "front-click", "back-click"
                }));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(gameObject);
                UnityEngine.Object.DestroyImmediate(controller);
            }
        }

        [Test]
        public void LayerClickUsesFreshGeometryAfterPointerUpActions()
        {
            LottieAsset asset = ImportRaw(HitTestMovingPath, HitTestMovingJson());
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            var setFrame = new LottieAnimatorAction(
                LottieAnimatorActionType.SetFrame,
                string.Empty,
                true,
                new LottieAnimatorOperand(
                    LottieAnimatorOperandKind.NumericLiteral,
                    1d,
                    string.Empty,
                    false,
                    string.Empty),
                null,
                string.Empty);
            var interactions = new[]
            {
                new LottieAnimatorInteraction(
                    LottieAnimatorInteractionType.PointerUp,
                    false,
                    string.Empty,
                    string.Empty,
                    new[] { setFrame }),
                LayerInteraction(LottieAnimatorInteractionType.Click, "Mover", "click")
            };
            LottieAnimatorController controller = PointerController(asset, interactions);
            var gameObject = new GameObject("Managed moving layer click routing");
            gameObject.SetActive(false);
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.PlayOnEnable = false;
            renderer.BackendPreference = LottieBackendPreference.Managed;
            renderer.Controller = controller;
            var events = new List<string>();
            renderer.StateMachineCustomEvent += events.Add;
            try
            {
                gameObject.SetActive(true);
                Assert.That(renderer.StartStateMachine(), Is.True, renderer.LastStateMachineError);

                Assert.That(renderer.PostStateMachinePointer(
                    21,
                    LottiePointerPhase.Down,
                    new Vector2(20f, 50f),
                    true), Is.True, renderer.LastStateMachineError);
                Assert.That(renderer.PostStateMachinePointer(
                    21,
                    LottiePointerPhase.Up,
                    new Vector2(20f, 50f),
                    true), Is.True, renderer.LastStateMachineError);
                Assert.That(events, Is.Empty);

                renderer.SeekFrame(0f);
                Assert.That(renderer.PostStateMachinePointer(
                    22,
                    LottiePointerPhase.Down,
                    new Vector2(80f, 50f),
                    true), Is.True, renderer.LastStateMachineError);
                Assert.That(renderer.PostStateMachinePointer(
                    22,
                    LottiePointerPhase.Up,
                    new Vector2(80f, 50f),
                    true), Is.True, renderer.LastStateMachineError);
                Assert.That(events, Is.EqualTo(new[] { "click" }));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(gameObject);
                UnityEngine.Object.DestroyImmediate(controller);
            }
        }

        [Test]
        public void ManagedHitTestUsesTransformedObbAndRetainsNonDefaultTimingOwner()
        {
            LottieAsset asset = ImportRaw(HitTestTransformPath, HitTestTransformJson());
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            ManagedMeshBackend backend = PrepareHitTestBackend(asset, out GameObject gameObject);
            try
            {
                Assert.That(
                    backend.TryHitTestLayer(
                        "TimedRotated",
                        new Vector2(50f, 50f),
                        out bool centerHit,
                        out string failure),
                    Is.True,
                    failure);
                Assert.That(
                    centerHit,
                    Is.True,
                    "Non-default layer st/sr must not erase managed geometry ownership.");
                Assert.That(
                    backend.TryHitTestLayer(
                        "TimedRotated",
                        new Vector2(67f, 67f),
                        out bool axisAlignedCornerHit,
                        out failure),
                    Is.True,
                    failure);
                Assert.That(
                    axisAlignedCornerHit,
                    Is.False,
                    "A point inside the world AABB but outside the transformed local AABB must miss.");
            }
            finally
            {
                backend.Dispose();
                UnityEngine.Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void ManagedHitTestRejectsNestedAndNativeRoutesWithActionableFailures()
        {
            LottieAsset asset = ImportRaw(HitTestNestedPath, HitTestNestedJson());
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            ManagedMeshBackend backend = PrepareHitTestBackend(asset, out GameObject gameObject);
            try
            {
                Assert.That(
                    backend.TryHitTestLayer(
                        "NestedOnly",
                        Vector2.zero,
                        out _,
                        out string nestedFailure),
                    Is.False);
                Assert.That(nestedFailure, Does.Contain("nested composition"));
                Assert.That(nestedFailure, Does.Contain("root layer"));

                Assert.That(
                    backend.TryHitTestLayer(
                        "NativeContainer",
                        Vector2.zero,
                        out _,
                        out string nativeFailure),
                    Is.False);
                Assert.That(nativeFailure, Does.Contain("routed to the native renderer"));
                Assert.That(nativeFailure, Does.Contain("native hit-test parity"));
            }
            finally
            {
                backend.Dispose();
                UnityEngine.Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void ManagedHitTestRejectsMatteUnownedGeometryWithActionableFailure()
        {
            LottieAsset asset = ImportRaw(HitTestMattePath, HitTestMatteJson());
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            ManagedMeshBackend backend = PrepareHitTestBackend(asset, out GameObject gameObject);
            try
            {
                Assert.That(
                    backend.TryHitTestLayer(
                        "Matted",
                        new Vector2(50f, 50f),
                        out _,
                        out string failure),
                    Is.False);
                Assert.That(failure, Does.Contain("track-matte"));
                Assert.That(failure, Does.Contain("no exact per-layer owner"));
            }
            finally
            {
                backend.Dispose();
                UnityEngine.Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void ManagedHitTestTreatsDegenerateTransformAsSupportedMiss()
        {
            LottieAsset asset = ImportRaw(HitTestDegeneratePath, HitTestDegenerateJson());
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            ManagedMeshBackend backend = PrepareHitTestBackend(asset, out GameObject gameObject);
            try
            {
                Assert.That(
                    backend.TryHitTestLayer(
                        "Flattened",
                        new Vector2(50f, 50f),
                        out bool hit,
                        out string failure),
                    Is.True,
                    failure);
                Assert.That(hit, Is.False);
                Assert.That(failure, Is.Empty);
            }
            finally
            {
                backend.Dispose();
                UnityEngine.Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void ParentBindingRejectsPartialManagedScene()
        {
            LottieAsset asset = ImportRaw(PartialParentPath, PartialParentJson());
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            Assert.That(asset.Bindings.Length, Is.EqualTo(1));
            var gameObject = new GameObject("Partial managed parent binding probe");
            try
            {
                var renderer = gameObject.AddComponent<LottieRenderer>();
                renderer.BackendPreference = LottieBackendPreference.Managed;
                renderer.Asset = asset;
                var properties = new MaterialPropertyBlock();
                renderer.MeshRenderer.GetPropertyBlock(properties);
                Assert.That(properties.GetVector("_LottieLayerRow0_0").w, Is.GreaterThan(0.5f));
                Assert.That(properties.GetVector("_LottieLayerRow0_1").w, Is.Zero);

                LogAssert.Expect(
                    LogType.Warning,
                    $"Lottie asset '{asset.name}' has a binding outside its encoded managed static or " +
                    "topology-stable morph channels. Select the native backend for arbitrary property or text " +
                    "bindings; unencoded managed channels remain at their deterministic fallback.");
                Assert.That(
                    renderer.TrySetBinding(asset.Bindings[0].Id, new Vector2(5f, 0f)),
                    Is.False);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(gameObject);
            }
        }

        private static void AssertBakedFrameFallback(string path, string json, int owner)
        {
            LottieAsset asset = ImportRaw(path, json);
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            var gameObject = new GameObject("Managed Lottie fallback probe");
            try
            {
                var renderer = gameObject.AddComponent<LottieRenderer>();
                renderer.BackendPreference = LottieBackendPreference.Managed;
                renderer.Asset = asset;
                renderer.SeekFrame(11f);

                var properties = new MaterialPropertyBlock();
                renderer.MeshRenderer.GetPropertyBlock(properties);
                Assert.That(properties.GetVector($"_LottieLayerRow0_{owner}").w, Is.Zero);
                Assert.That(properties.GetFloat("_LottieFrame"), Is.EqualTo(1f));
                AssertSharedMeshContainsAllFrames(asset, renderer.MeshFilter.sharedMesh);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(gameObject);
            }
        }

        private static void AssertSharedMeshRetainsBakedGradientColors(Mesh mesh)
        {
            using Mesh.MeshDataArray dataArray = Mesh.AcquireReadOnlyMeshData(mesh);
            Mesh.MeshData data = dataArray[0];
            int stream = data.GetVertexAttributeStream(VertexAttribute.Color);
            int offset = data.GetVertexAttributeOffset(VertexAttribute.Color);
            int stride = data.GetVertexBufferStride(stream);
            NativeArray<byte> vertices = data.GetVertexData<byte>(stream);
            var foundNonWhite = false;
            for (var vertexIndex = 0; vertexIndex < data.vertexCount; vertexIndex++)
            {
                int color = vertexIndex * stride + offset;
                if (vertices[color] == byte.MaxValue &&
                    vertices[color + 1] == byte.MaxValue &&
                    vertices[color + 2] == byte.MaxValue)
                {
                    continue;
                }
                foundNonWhite = true;
                break;
            }
            Assert.That(
                foundNonWhite,
                Is.True,
                "The shared mesh discarded its CPU-sampled colors, so a non-gradient material override would render white.");
        }

        private static void AssertSharedMeshContainsOnlyBaseFrame(LottieAsset asset, Mesh mesh)
        {
            LottieGeometryArena arena = asset.AcquireGeometryArena();
            try
            {
                LottieBakedIrFrame frame = LottieBakedIr.ReadFrame(
                    arena.Bytes,
                    arena.Header,
                    0);
                Assert.That(mesh.vertexCount, Is.EqualTo(frame.VertexCount));
                Assert.That(mesh.GetIndexCount(0), Is.EqualTo((uint)frame.IndexCount));
            }
            finally
            {
                asset.ReleaseGeometryArena(arena);
            }
        }

        private static void AssertSharedMeshContainsAllFrames(LottieAsset asset, Mesh mesh)
        {
            LottieGeometryArena arena = asset.AcquireGeometryArena();
            try
            {
                var vertexCount = 0;
                var indexCount = 0;
                for (var frameIndex = 0;
                     frameIndex < arena.Header.FrameCount;
                     frameIndex++)
                {
                    LottieBakedIrFrame frame = LottieBakedIr.ReadFrame(
                        arena.Bytes,
                        arena.Header,
                        frameIndex);
                    vertexCount += frame.VertexCount;
                    indexCount += frame.IndexCount;
                }
                Assert.That(mesh.vertexCount, Is.EqualTo(vertexCount));
                Assert.That(mesh.GetIndexCount(0), Is.EqualTo((uint)indexCount));
            }
            finally
            {
                asset.ReleaseGeometryArena(arena);
            }
        }

        private static LottieAsset Import(string path, bool animateSize)
        {
            string size = animateSize
                ? "{\"a\":1,\"k\":[{\"t\":10,\"s\":[12,12],\"e\":[24,12]," +
                  "\"o\":{\"x\":[0.333333],\"y\":[0.333333]}}," +
                  "{\"t\":11,\"s\":[24,12],\"i\":{\"x\":[0.666667],\"y\":[0.666667]}}]}"
                : "{\"a\":0,\"k\":[12,12]}";
            string json =
                "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":10,\"op\":12,\"w\":32,\"h\":32," +
                "\"layers\":[{\"ty\":4,\"ind\":1,\"ip\":10,\"op\":12,\"st\":0," +
                "\"ks\":{\"a\":{\"a\":0,\"k\":[0,0]}," +
                "\"p\":{\"a\":1,\"k\":[{\"t\":10,\"s\":[0,0],\"e\":[10,0]," +
                "\"o\":{\"x\":[0.333333],\"y\":[0.333333]}}," +
                "{\"t\":11,\"s\":[10,0],\"i\":{\"x\":[0.666667],\"y\":[0.666667]}}]}," +
                "\"s\":{\"a\":0,\"k\":[100,100]},\"r\":{\"a\":0,\"k\":0}," +
                "\"o\":{\"a\":1,\"k\":[{\"t\":10,\"s\":[100],\"e\":[50]," +
                "\"o\":{\"x\":[0.333333],\"y\":[0.333333]}}," +
                "{\"t\":11,\"s\":[50],\"i\":{\"x\":[0.666667],\"y\":[0.666667]}}]}}," +
                "\"shapes\":[{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[16,16]},\"s\":" +
                size + ",\"r\":{\"a\":0,\"k\":0}},{\"ty\":\"fl\"," +
                "\"c\":{\"a\":0,\"k\":[1,0,0,1],\"x\":\"data.color\"}," +
                "\"o\":{\"a\":0,\"k\":100},\"r\":1}]}]}";
            return ImportRaw(path, json);
        }

        private static LottieAsset ImportRaw(string path, string json)
        {
            File.WriteAllBytes(path, Encoding.UTF8.GetBytes(json));
            AssetDatabase.ImportAsset(
                path,
                ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            LottieAsset asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(path);
            Assert.That(asset, Is.Not.Null);
            return asset;
        }

        private static ManagedMeshBackend PrepareHitTestBackend(
            LottieAsset asset,
            out GameObject gameObject)
        {
            gameObject = new GameObject("Managed exact layer hit-test probe");
            gameObject.SetActive(false);
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.MeshRenderer.sharedMaterial =
                Resources.Load<Material>("BabyCheese/LottieDefault");
            var backend = new ManagedMeshBackend();
            try
            {
                backend.Prepare(renderer, asset);
                return backend;
            }
            catch
            {
                backend.Dispose();
                UnityEngine.Object.DestroyImmediate(gameObject);
                gameObject = null;
                throw;
            }
        }

        private static LottieAnimatorController PointerController(
            LottieAsset motion,
            LottieAnimatorInteraction[] interactions)
        {
            var state = new LottieAnimatorState("idle", "idle", motion, Vector2.zero);
            state.SetDotLottieV2Data(
                LottieAnimatorStateKind.Playback,
                motion.AnimationId,
                motion,
                true,
                false,
                false,
                0,
                true,
                false,
                false,
                false,
                true,
                LottieAnimatorPlaybackMode.Forward,
                true,
                1d,
                false,
                string.Empty,
                false,
                0u,
                Array.Empty<LottieAnimatorAction>(),
                Array.Empty<LottieAnimatorAction>());
            var controller = ScriptableObject.CreateInstance<LottieAnimatorController>();
            controller.SetDotLottieV2ImportedData(
                "overlap-machine",
                "Overlap Machine",
                true,
                "s/overlap-machine.json",
                "overlap-test",
                new byte[] { 1 },
                string.Empty,
                new[] { state },
                Array.Empty<LottieAnimatorParameter>(),
                Array.Empty<LottieAnimatorTransition>(),
                interactions,
                "idle");
            Assert.That(controller.TryValidate(out string failure), Is.True, failure);
            return controller;
        }

        private static LottieAnimatorInteraction LayerInteraction(
            LottieAnimatorInteractionType type,
            string layerName,
            string eventName)
        {
            var eventOperand = new LottieAnimatorOperand(
                LottieAnimatorOperandKind.StringLiteral,
                0d,
                eventName,
                false,
                string.Empty);
            var action = new LottieAnimatorAction(
                LottieAnimatorActionType.FireCustomEvent,
                string.Empty,
                true,
                eventOperand,
                null,
                string.Empty);
            return new LottieAnimatorInteraction(
                type,
                true,
                layerName,
                string.Empty,
                new[] { action });
        }

        private static string PathMorphJson()
        {
            const string first =
                "{\"v\":[[8,8],[24,8],[24,24],[8,24]]," +
                "\"i\":[[0,0],[0,0],[0,0],[0,0]]," +
                "\"o\":[[0,0],[0,0],[0,0],[0,0]],\"c\":true}";
            const string second =
                "{\"v\":[[6,8],[26,8],[22,24],[10,24]]," +
                "\"i\":[[0,0],[0,0],[0,0],[0,0]]," +
                "\"o\":[[0,0],[0,0],[0,0],[0,0]],\"c\":true}";
            return ShapePrefix() +
                   "\"shapes\":[{\"ty\":\"sh\",\"ks\":{\"a\":1,\"k\":[" +
                   "{\"t\":10,\"s\":[" + first + "],\"e\":[" + second + "]}," +
                   "{\"t\":11,\"s\":[" + second + "]}]}}," +
                   SolidRedFill() + "]}]}";
        }

        private static string AnimatedGradientJson()
        {
            return ShapePrefix() +
                   "\"shapes\":[{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[16,16]}," +
                   "\"s\":{\"a\":0,\"k\":[16,16]},\"r\":{\"a\":0,\"k\":0}}," +
                   "{\"ty\":\"gf\",\"o\":{\"a\":0,\"k\":100},\"r\":1,\"t\":1," +
                   "\"s\":{\"a\":0,\"k\":[8,16]},\"e\":{\"a\":0,\"k\":[24,16]}," +
                   "\"g\":{\"p\":2,\"k\":{\"a\":1,\"k\":[" +
                   "{\"t\":10,\"s\":[0,1,0,0,1,0,0,1]," +
                   "\"e\":[0,0,0,1,1,0,1,0]}," +
                   "{\"t\":11,\"s\":[0,0,0,1,1,0,1,0]}]}}}]}]}";
        }

        private static string AnimatedGradientEndpointJson()
        {
            return ShapePrefix() +
                   "\"shapes\":[{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[16,16]}," +
                   "\"s\":{\"a\":0,\"k\":[16,16]},\"r\":{\"a\":0,\"k\":0}}," +
                   "{\"ty\":\"gf\",\"o\":{\"a\":0,\"k\":100},\"r\":1,\"t\":1," +
                   "\"s\":{\"a\":0,\"k\":[8,16]},\"e\":{\"a\":1,\"k\":[" +
                   "{\"t\":10,\"s\":[24,16],\"e\":[24.0001,16]}," +
                   "{\"t\":11,\"s\":[24.0001,16]}]}," +
                   "\"g\":{\"p\":2,\"k\":{\"a\":0,\"k\":[" +
                   "0,1,0,0,1,0,0,1]}}}]}]}";
        }

        private static string StaticGradientJson()
        {
            return ShapePrefix() +
                   "\"shapes\":[{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[16,16]}," +
                   "\"s\":{\"a\":0,\"k\":[24,20]},\"r\":{\"a\":0,\"k\":0}}," +
                   "{\"ty\":\"gf\",\"o\":{\"a\":0,\"k\":100},\"r\":1,\"t\":1," +
                   "\"s\":{\"a\":0,\"k\":[4,16]},\"e\":{\"a\":0,\"k\":[28,16]}," +
                   "\"g\":{\"p\":3,\"k\":{\"a\":0,\"k\":[" +
                   "0,0.12549,0.25098,0.37647," +
                   "0.5,0.50196,0.37647,0.25098," +
                   "1,0.87843,0.75294,0.62745," +
                   "0,0.25,1,0.875]}}}]}]}";
        }

        private static string HitTestOverlapJson()
        {
            return "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":2,\"w\":100,\"h\":100," +
                   "\"layers\":[" +
                   RectangleLayer("Front", 1, 50, 50, 40, 40) + "," +
                   RectangleLayer("Back", 2, 55, 50, 60, 40) + "]}";
        }

        private static string HitTestMovingJson()
        {
            return "{\"v\":\"5.12.1\",\"fr\":1,\"ip\":0,\"op\":2,\"w\":100,\"h\":100," +
                   "\"layers\":[{\"ty\":4,\"ind\":1,\"nm\":\"Mover\",\"ip\":0,\"op\":2," +
                   "\"ks\":{\"a\":{\"a\":0,\"k\":[0,0]}," +
                   "\"p\":{\"a\":1,\"k\":[{\"t\":0,\"s\":[20,50],\"e\":[80,50]}," +
                   "{\"t\":1,\"s\":[80,50]}]}," +
                   "\"s\":{\"a\":0,\"k\":[100,100]},\"r\":{\"a\":0,\"k\":0}," +
                   "\"o\":{\"a\":0,\"k\":100}}," +
                   "\"shapes\":[{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[0,0]}," +
                   "\"s\":{\"a\":0,\"k\":[20,20]},\"r\":{\"a\":0,\"k\":0}}," +
                   SolidRedFill() + "]}]}";
        }

        private static string HitTestTransformJson()
        {
            return "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":2,\"w\":100,\"h\":100," +
                   "\"layers\":[{\"ty\":4,\"ind\":1,\"nm\":\"TimedRotated\"," +
                   "\"ip\":0,\"op\":2,\"st\":2,\"sr\":2," +
                   "\"ks\":{\"a\":{\"a\":0,\"k\":[0,0]}," +
                   "\"p\":{\"a\":0,\"k\":[50,50]}," +
                   "\"s\":{\"a\":0,\"k\":[200,100]}," +
                   "\"r\":{\"a\":0,\"k\":45},\"o\":{\"a\":0,\"k\":100}}," +
                   "\"shapes\":[{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[0,0]}," +
                   "\"s\":{\"a\":0,\"k\":[20,10]},\"r\":{\"a\":0,\"k\":0}}," +
                   SolidRedFill() + "]}]}";
        }

        private static string HitTestNestedJson()
        {
            return "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":2,\"w\":100,\"h\":100," +
                   "\"layers\":[" +
                   RectangleLayer("RootMesh", 1, 20, 20, 10, 10) + "," +
                   "{\"ty\":0,\"ind\":2,\"nm\":\"NativeContainer\",\"refId\":\"pre\"," +
                   "\"ip\":0,\"op\":2," + StaticTransform() + "\"w\":100,\"h\":100}]," +
                   "\"assets\":[{\"id\":\"pre\",\"w\":100,\"h\":100,\"layers\":[" +
                   RectangleLayer("NestedOnly", 3, 50, 50, 20, 20) + "]}]}";
        }

        private static string HitTestMatteJson()
        {
            return "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":2,\"w\":100,\"h\":100," +
                   "\"layers\":[" +
                   RectangleLayer("Matte", 1, 50, 50, 40, 40, "\"td\":1,") + "," +
                   RectangleLayer("Matted", 2, 50, 50, 40, 40, "\"tt\":1,") + "]}";
        }

        private static string HitTestDegenerateJson()
        {
            return "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":2,\"w\":100,\"h\":100," +
                   "\"layers\":[{\"ty\":4,\"ind\":1,\"nm\":\"Flattened\",\"ip\":0,\"op\":2," +
                   "\"ks\":{\"a\":{\"a\":0,\"k\":[0,0]}," +
                   "\"p\":{\"a\":0,\"k\":[50,50]}," +
                   "\"s\":{\"a\":0,\"k\":[0,100]}," +
                   "\"r\":{\"a\":0,\"k\":0},\"o\":{\"a\":0,\"k\":100}}," +
                   "\"shapes\":[{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[0,0]}," +
                   "\"s\":{\"a\":0,\"k\":[20,20]},\"r\":{\"a\":0,\"k\":0}}," +
                   SolidRedFill() + "]}]}";
        }

        private static string RectangleLayer(
            string name,
            int layerId,
            int centerX,
            int centerY,
            int width,
            int height,
            string extraLayerFields = "")
        {
            return "{\"ty\":4,\"ind\":" + layerId + ",\"nm\":\"" + name +
                   "\",\"ip\":0,\"op\":2," + extraLayerFields + StaticTransform() +
                   "\"shapes\":[{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[" +
                   centerX + "," + centerY + "]},\"s\":{\"a\":0,\"k\":[" +
                   width + "," + height + "]},\"r\":{\"a\":0,\"k\":0}}," +
                   SolidRedFill() + "]}";
        }

        private static string UnsupportedParentJson()
        {
            return "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":10,\"op\":12,\"w\":32,\"h\":32," +
                   "\"layers\":[{\"ty\":4,\"ind\":2,\"parent\":1,\"ip\":10,\"op\":12," +
                   StaticTransform() +
                   "\"shapes\":[{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[16,16]}," +
                   "\"s\":{\"a\":0,\"k\":[12,12]},\"r\":{\"a\":0,\"k\":0}}," +
                   SolidRedFill() + "]}," +
                   "{\"ty\":3,\"ind\":1,\"ddd\":1,\"ip\":10,\"op\":12," +
                   "\"ks\":{\"a\":{\"a\":0,\"k\":[0,0,0]}," +
                   "\"p\":{\"a\":0,\"k\":[0,0,0]}," +
                   "\"s\":{\"a\":0,\"k\":[100,100,100]}," +
                   "\"rx\":{\"a\":0,\"k\":30},\"ry\":{\"a\":0,\"k\":0}," +
                   "\"rz\":{\"a\":0,\"k\":0},\"o\":{\"a\":0,\"k\":100}}}]}";
        }

        private static string TimedLayerJson()
        {
            return ShapePrefix("\"st\":2,\"sr\":2,") +
                   "\"shapes\":[{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[16,16]}," +
                   "\"s\":{\"a\":0,\"k\":[12,12]},\"r\":{\"a\":0,\"k\":0}}," +
                   SolidRedFill() + "]}]}";
        }

        private static string PartialParentJson()
        {
            const string animatedSize =
                "{\"a\":1,\"k\":[{\"t\":10,\"s\":[10,10],\"e\":[16,10]}," +
                "{\"t\":11,\"s\":[16,10]}]}";
            return "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":10,\"op\":12,\"w\":32,\"h\":32," +
                   "\"layers\":[" +
                   ChildShape(2, 10, "{\"a\":0,\"k\":[10,10]}") + "," +
                   ChildShape(3, 22, animatedSize) + "," +
                   "{\"ty\":3,\"ind\":10,\"ip\":10,\"op\":12," +
                   "\"ks\":{\"a\":{\"a\":0,\"k\":[0,0]}," +
                   "\"p\":{\"a\":0,\"k\":[0,0],\"x\":\"data.parentPosition\"}," +
                   "\"s\":{\"a\":0,\"k\":[100,100]}," +
                   "\"r\":{\"a\":0,\"k\":0},\"o\":{\"a\":0,\"k\":100}}}]}";
        }

        private static string ChildShape(int layerId, int positionX, string size)
        {
            return "{\"ty\":4,\"ind\":" + layerId + ",\"parent\":10,\"ip\":10,\"op\":12," +
                   "\"ks\":{\"a\":{\"a\":0,\"k\":[0,0]}," +
                   "\"p\":{\"a\":0,\"k\":[0,0]}," +
                   "\"s\":{\"a\":0,\"k\":[100,100]}," +
                   "\"r\":{\"a\":0,\"k\":0},\"o\":{\"a\":0,\"k\":100}}," +
                   "\"shapes\":[{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[" +
                   positionX + ",16]},\"s\":" + size + ",\"r\":{\"a\":0,\"k\":0}}," +
                   SolidRedFill() + "]}";
        }

        private static string ShapePrefix(string extraLayerFields = "")
        {
            return "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":10,\"op\":12,\"w\":32,\"h\":32," +
                   "\"layers\":[{\"ty\":4,\"ind\":1,\"ip\":10,\"op\":12," +
                   extraLayerFields + StaticTransform();
        }

        private static string StaticTransform()
        {
            return "\"ks\":{\"a\":{\"a\":0,\"k\":[0,0]}," +
                   "\"p\":{\"a\":0,\"k\":[0,0]}," +
                   "\"s\":{\"a\":0,\"k\":[100,100]}," +
                   "\"r\":{\"a\":0,\"k\":0},\"o\":{\"a\":0,\"k\":100}},";
        }

        private static string SolidRedFill()
        {
            return "{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,0,0,1]}," +
                   "\"o\":{\"a\":0,\"k\":100},\"r\":1}";
        }
    }
}
