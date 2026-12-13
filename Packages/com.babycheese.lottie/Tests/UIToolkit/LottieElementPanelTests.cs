#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using BabyCheese.Lottie.UIToolkit;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace BabyCheese.Lottie.Tests.UIToolkit
{
    public sealed class LottieElementPanelTests
    {
        private string testFolder;
        private string FixturePath => testFolder + "/animation.json";
        private const int Size = 128;
        private readonly List<Object> owned = new List<Object>();
        private RenderPipelineAsset previousPipeline;
        private RenderPipelineAsset previousQualityPipeline;
        private float previousTimeScale;
        private PanelSettings settings;
        private UIDocument document;
        private RenderTexture target;

        [SetUp]
        public void SetUp()
        {
            previousTimeScale = Time.timeScale;
            previousPipeline = GraphicsSettings.defaultRenderPipeline;
            previousQualityPipeline = QualitySettings.renderPipeline;
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("UI Toolkit panel rendering requires a graphics device.");
            string folderName = "__LottieToolkitPanel_" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", folderName);
            testFolder = "Assets/" + folderName;
            var renderer = Own(ScriptableObject.CreateInstance<UniversalRendererData>());
            var pipeline = Own(UniversalRenderPipelineAsset.Create(renderer));
            GraphicsSettings.defaultRenderPipeline = pipeline;
            QualitySettings.renderPipeline = pipeline;
            var descriptor = new RenderTextureDescriptor(Size, Size)
            {
                graphicsFormat = QualitySettings.activeColorSpace == ColorSpace.Linear
                    ? GraphicsFormat.R8G8B8A8_SRGB : GraphicsFormat.R8G8B8A8_UNorm,
                depthStencilFormat = GraphicsFormat.D24_UNorm_S8_UInt,
                msaaSamples = 1
            };
            target = Own(new RenderTexture(descriptor) { name = "Lottie Toolkit pixel proof" });
            Assert.That(target.Create(), Is.True);
            settings = Own(ScriptableObject.CreateInstance<PanelSettings>());
            settings.targetTexture = target;
            settings.scaleMode = PanelScaleMode.ConstantPixelSize;
            settings.scale = 1f;
            settings.clearColor = true;
            settings.colorClearValue = Color.clear;
            var host = Own(new GameObject("Lottie Toolkit test document"));
            document = host.AddComponent<UIDocument>();
            document.panelSettings = settings;
            document.rootVisualElement.style.width = Size;
            document.rootVisualElement.style.height = Size;
        }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = previousTimeScale;
            QualitySettings.renderPipeline = previousQualityPipeline;
            GraphicsSettings.defaultRenderPipeline = previousPipeline;
            for (int index = owned.Count - 1; index >= 0; index--)
            {
                if (owned[index] != null)
                    Object.DestroyImmediate(owned[index]);
            }
            owned.Clear();
            if (!string.IsNullOrEmpty(testFolder))
                AssetDatabase.DeleteAsset(testFolder);
        }

        [UnityTest]
        public IEnumerator AutoplayUsesScaledTimePausesWhenDisabledAndReleasesOnDetach()
        {
            LottieAsset asset = ImportFixture();
            var element = CreateElement(asset, LottieBackendPreference.Managed);
            element.PlayOnEnable = true;
            document.rootVisualElement.Add(element);
            yield return Frames(4);
            Assert.That(element.IsPlaying, Is.True);
            float first = element.TimeSeconds;
            yield return new WaitForSeconds(0.08f);
            Assert.That(element.TimeSeconds, Is.GreaterThan(first));
            Time.timeScale = 0f;
            yield return Frames(2);
            float frozen = element.TimeSeconds;
            yield return new WaitForSecondsRealtime(0.08f);
            Assert.That(element.TimeSeconds, Is.EqualTo(frozen).Within(0.001f));
            Time.timeScale = 1f;
            element.SetEnabled(false);
            yield return Frames(2);
            frozen = element.TimeSeconds;
            yield return new WaitForSecondsRealtime(0.08f);
            Assert.That(element.TimeSeconds, Is.EqualTo(frozen).Within(0.001f));
            element.SetEnabled(true);
            yield return new WaitForSeconds(0.08f);
            Assert.That(element.TimeSeconds, Is.GreaterThan(frozen));
            Assert.That(element.VertexCount, Is.GreaterThan(0));
            element.RemoveFromHierarchy();
            Assert.That(element.OutputTexture, Is.Null);
            Assert.That(element.VertexCount, Is.Zero);
            frozen = element.TimeSeconds;
            yield return Frames(3);
            Assert.That(element.TimeSeconds, Is.EqualTo(frozen));
            document.rootVisualElement.Add(element);
            yield return Frames(3);
            Assert.That(element.VertexCount, Is.GreaterThan(0));
            Assert.That(element.IsPlaying, Is.True);
        }

        [UnityTest]
        public IEnumerator ManualAdvanceUsesExplicitDeltaAndSupportsReentrantMarkerDetach()
        {
            LottieAsset asset = ImportFixture();
            var element = CreateElement(asset, LottieBackendPreference.Managed);
            document.rootVisualElement.Add(element);
            yield return Frames(2);
            element.Speed = 2f;
            element.Play();
            element.Advance(0.2f);
            Assert.That(element.TimeSeconds, Is.EqualTo(0.2f).Within(0.0001f));
            element.LoopMode = LottieLoopMode.Loop;
            element.SeekSeconds(1.9f);
            element.Advance(0.2f);
            Assert.That(element.TimeSeconds, Is.EqualTo(0.1f).Within(0.0001f));
            element.Speed = 1f;
            element.SeekSeconds(0f);
            var reached = new List<string>();
            element.MarkerReached += marker =>
            {
                reached.Add(marker.Name);
                element.RemoveFromHierarchy();
            };
            element.Advance(1f);
            Assert.That(reached, Is.EqualTo(new[] { "first" }));
            Assert.That(element.panel, Is.Null);
            Assert.That(element.OutputTexture, Is.Null);
            Assert.That(element.VertexCount, Is.Zero);
        }

        [UnityTest]
        public IEnumerator ThrowingMarkerSubscriberDoesNotStarveLaterElementsOnThePanel()
        {
            LottieAsset asset = ImportFixture();
            var thrower = CreateElement(asset, LottieBackendPreference.Managed);
            var later = CreateElement(asset, LottieBackendPreference.Managed);
            thrower.PlayOnEnable = true;
            later.PlayOnEnable = true;
            // Many loops per tick, so a marker is crossed and the subscriber throws on every tick.
            thrower.LoopMode = LottieLoopMode.Loop;
            thrower.Speed = 100000f;
            int failures = 0;
            thrower.MarkerReached += marker =>
            {
                failures++;
                throw new InvalidOperationException("marker subscriber failure");
            };
            LogAssert.ignoreFailingMessages = true;
            try
            {
                document.rootVisualElement.Add(thrower);
                document.rootVisualElement.Add(later);
                yield return Frames(2);
                float start = later.TimeSeconds;
                yield return new WaitForSeconds(0.4f);

                Assert.That(failures, Is.GreaterThan(1));
                Assert.That(later.TimeSeconds - start, Is.GreaterThan(0.2f),
                    "The element scheduled after the throwing one stopped advancing.");
            }
            finally
            {
                LogAssert.ignoreFailingMessages = false;
            }
        }

        [UnityTest]
        public IEnumerator DetachReleasesResourcesWhenStateMachineStoppedSubscriberThrows()
        {
            LottieAsset asset = ImportFixture();
            var element = CreateElement(asset, LottieBackendPreference.Managed);
            var state = new LottieAnimatorState("idle", "idle", asset, Vector2.zero);
            state.SetDotLottieV2Data(
                LottieAnimatorStateKind.Playback, asset.AnimationId, asset,
                true, false, false, 0, true, false, false, false, true,
                LottieAnimatorPlaybackMode.Forward, true, 1d, false, string.Empty,
                false, 0u, Array.Empty<LottieAnimatorAction>(), Array.Empty<LottieAnimatorAction>());
            var controller = Own(ScriptableObject.CreateInstance<LottieAnimatorController>());
            controller.SetDotLottieV2ImportedData(
                "toolkit-throw", "Toolkit throw", true, "s/toolkit-throw.json",
                "toolkit-throw-test", new byte[] { 1 }, string.Empty, new[] { state },
                Array.Empty<LottieAnimatorParameter>(), Array.Empty<LottieAnimatorTransition>(),
                Array.Empty<LottieAnimatorInteraction>(), "idle");
            element.Controller = controller;
            document.rootVisualElement.Add(element);
            yield return Frames(3);
            Assert.That(element.StartStateMachine(), Is.True, element.LastStateMachineError);
            Assert.That(element.VertexCount, Is.GreaterThan(0));
            Action throwingSubscriber = () => throw new InvalidOperationException("Toolkit detach callback proof");
            element.StateMachineStopped += throwingSubscriber;
            LogAssert.Expect(LogType.Exception,
                new System.Text.RegularExpressions.Regex("InvalidOperationException: Toolkit detach callback proof"));
            Assert.DoesNotThrow(() => element.RemoveFromHierarchy());
            element.StateMachineStopped -= throwingSubscriber;
            Assert.That(element.panel, Is.Null);
            Assert.That(element.VertexCount, Is.Zero);
            Assert.That(element.OutputTexture, Is.Null);
            Assert.That(element.IsPlaying, Is.False);
            Assert.That(element.IsStateMachineRunning, Is.False);
            document.rootVisualElement.Add(element);
            yield return Frames(3);
            Assert.That(element.StartStateMachine(), Is.True, element.LastStateMachineError);
            Assert.That(element.VertexCount, Is.GreaterThan(0));
            Assert.That(element.IsStateMachineRunning, Is.True);
        }

        [UnityTest]
        public IEnumerator ManagedGeometryRespectsTintOpacityAndAncestorClippingWithoutSceneObjects()
        {
            LottieAsset asset = ImportFixture();
            var clip = new VisualElement();
            clip.style.position = Position.Absolute;
            clip.style.left = 16;
            clip.style.top = 16;
            clip.style.width = 64;
            clip.style.height = 96;
            clip.style.overflow = Overflow.Hidden;
            clip.style.opacity = 0.5f;
            var element = CreateElement(asset, LottieBackendPreference.Managed);
            element.Tint = new Color(0f, 1f, 1f, 0.5f);
            element.style.width = 96;
            element.style.height = 96;
            clip.Add(element);
            int sceneObjects = Resources.FindObjectsOfTypeAll<GameObject>().Length;
            document.rootVisualElement.Add(clip);
            yield return Frames(4);
            element.SeekSeconds(0f);
            yield return Frames(3);
            Color[] pixels = Capture();
            Color inside = Pixel(pixels, 48, 48);
            Assert.That(inside.a, Is.EqualTo(0.25f).Within(0.06f));
            Assert.That(inside.r, Is.LessThan(0.03f));
            Assert.That(inside.g, Is.GreaterThan(0.12f));
            Assert.That(Pixel(pixels, 92, 48).a, Is.LessThan(0.02f), "Ancestor overflow must clip custom geometry.");
            Assert.That(Pixel(pixels, 8, 48).a, Is.LessThan(0.02f));
            Assert.That(Resources.FindObjectsOfTypeAll<GameObject>().Length, Is.EqualTo(sceneObjects));
            Assert.That(element.ActiveRenderPath, Is.EqualTo(RenderPath.Mesh));
            Assert.That(element.OutputTexture, Is.Null, "Managed geometry must not be rasterized into an offscreen texture.");
        }

        [UnityTest]
        public IEnumerator ApplicationChildrenOverlayTheAnimationAndClearPreservesRendering()
        {
            var element = CreateElement(ImportFixture(), LottieBackendPreference.Managed);
            var overlay = new VisualElement();
            overlay.style.position = Position.Absolute;
            overlay.style.left = 24;
            overlay.style.top = 24;
            overlay.style.width = 32;
            overlay.style.height = 32;
            overlay.style.backgroundColor = Color.red;
            element.Add(overlay);
            document.rootVisualElement.Add(element);
            yield return Frames(4);
            Color covered = Pixel(Capture(), 40, 40);
            Assert.That(covered.r, Is.GreaterThan(0.9f));
            Assert.That(covered.g, Is.LessThan(0.1f), "Application children render above the animation.");
            Assert.That(element.panel.Pick(element.LocalToWorld(new Vector2(40, 40))), Is.SameAs(overlay));
            element.Clear();
            yield return Frames(3);
            Color uncovered = Pixel(Capture(), 40, 40);
            Assert.That(uncovered.r, Is.GreaterThan(0.9f));
            Assert.That(uncovered.g, Is.GreaterThan(0.9f), "Clear removes application children while retaining the animation.");
            Assert.That(element.VertexCount, Is.GreaterThan(0));
            Assert.That(element.childCount, Is.Zero);
            Assert.That(element.panel.Pick(element.LocalToWorld(new Vector2(40, 40))), Is.SameAs(element));
        }

        [UnityTest]
        public IEnumerator HardGradientStopsRemainSharpAndShaderCompiles()
        {
            LottieAsset asset = ImportFixture(gradient: true);
            var element = CreateElement(asset, LottieBackendPreference.Managed);
            document.rootVisualElement.Add(element);
            yield return Frames(5);
            element.SeekSeconds(0f);
            yield return Frames(3);
            Color[] pixels = Capture();
            Color red = Pixel(pixels, 61, 64);
            Color blue = Pixel(pixels, 67, 64);
            Assert.That(red.r, Is.GreaterThan(0.9f));
            Assert.That(red.b, Is.LessThan(0.1f));
            Assert.That(blue.b, Is.GreaterThan(0.9f));
            Assert.That(blue.r, Is.LessThan(0.1f));
            Assert.That(red.a, Is.GreaterThan(0.9f));
            Assert.That(blue.a, Is.GreaterThan(0.9f));
            int customMaterials = 0;
            element.Query<VisualElement>().ForEach(child =>
            {
                Material material = child.resolvedStyle.unityMaterial.material;
                if (material == null)
                    return;
                customMaterials++;
                Assert.That(material.shader.isSupported, Is.True);
                Assert.That(ShaderUtil.ShaderHasError(material.shader), Is.False);
            });
            Assert.That(customMaterials, Is.GreaterThan(0));
            Assert.That(element.ActiveRenderPath, Is.EqualTo(RenderPath.Mesh));
            Assert.That(element.OutputTexture, Is.Null);
        }

        [UnityTest]
        public IEnumerator FocalRadialGradientMatchesNativePerPixel()
        {
#if !(UNITY_EDITOR_OSX || UNITY_EDITOR_WIN || UNITY_EDITOR_LINUX)
            Assert.Ignore("The package ships editor native plugins for macOS, Windows x64, and Linux x64.");
#endif
            LottieAsset asset = ImportFixture(gradient: true, radial: true);
            var element = CreateElement(asset, LottieBackendPreference.Managed);
            document.rootVisualElement.Add(element);
            yield return Frames(5);
            Color[] managed = Capture();
            Color left = Pixel(managed, 40, 64);
            Color right = Pixel(managed, 100, 64);
            Assert.That(left.b, Is.GreaterThan(0.8f), "The displaced focus changes the left radial boundary.");
            Assert.That(right.r, Is.GreaterThan(0.8f), "The displaced focus changes the right radial boundary.");
            element.BackendPreference = LottieBackendPreference.Native;
            yield return Frames(5);
            Color[] native = Capture();
            float error = 0f;
            int samples = 0;
            for (int y = 16; y < 112; y += 8)
            {
                for (int x = 16; x < 112; x += 8)
                {
                    Color a = Pixel(managed, x, y);
                    Color b = Pixel(native, x, y);
                    error += Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) + Mathf.Abs(a.a - b.a);
                    samples += 4;
                }
            }
            Assert.That(error / samples, Is.LessThan(0.04f), "Managed radial gradient pixels must agree with native rendering.");
        }

        [UnityTest]
        public IEnumerator TwentyFiveManagedInstancesReportWarmedPlaybackCost()
        {
            LottieAsset asset = ImportFixture();
            var elements = new LottieElement[25];
            for (int index = 0; index < elements.Length; index++)
            {
                LottieElement element = CreateElement(asset, LottieBackendPreference.Managed);
                element.style.position = Position.Absolute;
                document.rootVisualElement.Add(element);
                elements[index] = element;
            }
            yield return Frames(4);
            for (int frame = 0; frame < 120; frame++)
                foreach (LottieElement element in elements)
                    element.Advance(1f / 30f);
            long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            for (int frame = 0; frame < 120; frame++)
                foreach (LottieElement element in elements)
                    element.Advance(1f / 30f);
            long elapsed = System.Diagnostics.Stopwatch.GetTimestamp() - started;
            long allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
            long probeBefore = GC.GetAllocatedBytesForCurrentThread();
            var probe = new byte[1024 * 1024];
            long probeAllocated = GC.GetAllocatedBytesForCurrentThread() - probeBefore;
            GC.KeepAlive(probe);
            foreach (LottieElement element in elements)
            {
                Assert.That(element.VertexCount, Is.GreaterThan(0));
                Assert.That(element.ActiveRenderPath, Is.EqualTo(RenderPath.Mesh));
            }
            string allocationResult = probeAllocated >= probe.Length ? allocated.ToString() : "unavailable";
            Debug.Log($"UITOOLKIT_WARMED_PLAYBACK instances=25;advances=3000;allocated_bytes={allocationResult};elapsed_us={elapsed * 1000000L / System.Diagnostics.Stopwatch.Frequency}");
        }

        [UnityTest]
        public IEnumerator NativeAndManagedOutputPreserveStraightAlphaAndOrientation()
        {
#if !(UNITY_EDITOR_OSX || UNITY_EDITOR_WIN || UNITY_EDITOR_LINUX)
            Assert.Ignore("The package ships editor native plugins for macOS, Windows x64, and Linux x64.");
#endif
            LottieAsset asset = ImportFixture(opacity: 50);
            var element = CreateElement(asset, LottieBackendPreference.Managed);
            document.rootVisualElement.Add(element);
            yield return Frames(4);
            Color[] managed = Capture();
            Color managedTop = Pixel(managed, 32, 32);
            Color managedBottom = Pixel(managed, 32, 100);
            Assert.That(managedTop.a, Is.EqualTo(0.5f).Within(0.06f));
            Assert.That(managedTop.g, Is.GreaterThan(0.2f));
            Assert.That(managedBottom.a, Is.LessThan(0.02f));
            element.BackendPreference = LottieBackendPreference.Native;
            element.SeekSeconds(0f);
            yield return Frames(4);
            Assert.That(element.ActiveRenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(element.OutputTexture, Is.Not.Null);
            Color[] native = Capture();
            Color nativeTop = Pixel(native, 32, 32);
            Assert.That(nativeTop.a, Is.EqualTo(managedTop.a).Within(0.06f));
            Assert.That(nativeTop.g, Is.EqualTo(managedTop.g).Within(0.08f), "Native straight alpha must not be multiplied twice.");
            Assert.That(Pixel(native, 32, 100).a, Is.LessThan(0.02f), "Native textures must keep composition top at panel top.");
            Texture retained = element.OutputTexture;
            element.RemoveFromHierarchy();
            Assert.That(element.OutputTexture, Is.Null);
            yield return null;
            Assert.That(retained == null, Is.True, "Detachment must release the owned native texture.");
        }

        [UnityTest]
        public IEnumerator NativeSchedulerDisplaysUpdatedPixelsWithoutReplacingTheTexture()
        {
#if !(UNITY_EDITOR_OSX || UNITY_EDITOR_WIN || UNITY_EDITOR_LINUX)
            Assert.Ignore("The package ships editor native plugins for macOS, Windows x64, and Linux x64.");
#endif
            LottieAsset asset = ImportFixture(animatedColor: true);
            var element = CreateElement(asset, LottieBackendPreference.Native);
            element.LoopMode = LottieLoopMode.Once;
            document.rootVisualElement.Add(element);
            yield return Frames(4);
            Texture texture = element.OutputTexture;
            Assert.That(texture, Is.Not.Null);
            Color first = Pixel(Capture(), 32, 32);
            Assert.That(first.r, Is.GreaterThan(0.9f));
            Assert.That(first.b, Is.LessThan(0.1f));
            element.Speed = 20f;
            element.Play();
            double deadline = Time.realtimeSinceStartupAsDouble + 3d;
            while (element.TimeSeconds < 1.1f && Time.realtimeSinceStartupAsDouble < deadline)
                yield return null;
            yield return Frames(4);
            Assert.That(element.TimeSeconds, Is.GreaterThanOrEqualTo(1.1f));
            Assert.That(element.OutputTexture, Is.SameAs(texture));
            Color final = Pixel(Capture(), 32, 32);
            Assert.That(final.b, Is.GreaterThan(0.9f));
            Assert.That(final.r, Is.LessThan(0.1f), "The panel must display the new native upload, not an old atlas copy.");
        }

        [UnityTest]
        public IEnumerator PanelPointerEventsCaptureCancelClipAndTolerateReentrantDetach()
        {
            LottieAsset asset = ImportFixture();
            var element = CreateElement(asset, LottieBackendPreference.Managed);
            var state = new LottieAnimatorState("idle", "idle", asset, Vector2.zero);
            state.SetDotLottieV2Data(
                LottieAnimatorStateKind.Playback, asset.AnimationId, asset,
                true, false, false, 0, true, false, false, false, true,
                LottieAnimatorPlaybackMode.Forward, true, 1d, false, string.Empty,
                false, 0u, Array.Empty<LottieAnimatorAction>(), Array.Empty<LottieAnimatorAction>());
            var controller = Own(ScriptableObject.CreateInstance<LottieAnimatorController>());
            controller.SetDotLottieV2ImportedData(
                "toolkit-pointers", "Toolkit pointers", true, "s/toolkit-pointers.json",
                "toolkit-pointer-test", new byte[] { 1 }, string.Empty, new[] { state },
                Array.Empty<LottieAnimatorParameter>(), Array.Empty<LottieAnimatorTransition>(),
                new[]
                {
                    Interaction(LottieAnimatorInteractionType.PointerMove, "move"),
                    Interaction(LottieAnimatorInteractionType.PointerEnter, "enter"),
                    Interaction(LottieAnimatorInteractionType.PointerExit, "exit"),
                    Interaction(LottieAnimatorInteractionType.PointerDown, "down"),
                    Interaction(LottieAnimatorInteractionType.PointerUp, "up"),
                    Interaction(LottieAnimatorInteractionType.Click, "click")
                }, "idle");
            element.Controller = controller;
            var events = new List<string>();
            element.StateMachineCustomEvent += events.Add;
            document.rootVisualElement.Add(element);
            yield return Frames(4);
            Assert.That(element.StartStateMachine(), Is.True, element.LastStateMachineError);
            Vector2 inside = element.LocalToWorld(new Vector2(32, 32));
            Vector2 outside = element.LocalToWorld(new Vector2(150, 32));
            int movesBefore = events.FindAll(value => value == "move").Count;
            using (PointerEnterEvent enter = PointerEnterEvent.GetPooled(new Event
                { type = EventType.MouseMove, mousePosition = inside, button = 0 }))
            {
                enter.target = element;
                element.SendEvent(enter);
            }
            SendMouse(element, EventType.MouseMove, inside);
            Assert.That(events.FindAll(value => value == "move"), Has.Count.EqualTo(movesBefore + 1),
                "Toolkit enter and move for the same point and frame must route one move.");
            SendMouse(element, EventType.MouseDown, inside);
            Assert.That(element.HasPointerCapture(PointerId.mousePointerId), Is.True);
            SendMouse(element, EventType.MouseMove, outside);
            SendMouse(element, EventType.MouseUp, outside);
            Assert.That(events.FindAll(value => value == "click"), Is.Empty);
            Assert.That(element.HasPointerCapture(PointerId.mousePointerId), Is.False);
            SendMouse(element, EventType.MouseDown, inside);
            SendMouse(element, EventType.MouseUp, inside);
            Assert.That(events.FindAll(value => value == "click"), Has.Count.EqualTo(1));
            int exitsBeforeLeave = events.FindAll(value => value == "exit").Count;
            SendMouse(element, EventType.MouseMove, outside);
            Assert.That(events.FindAll(value => value == "exit"), Has.Count.EqualTo(exitsBeforeLeave + 1),
                "Releasing capture after an up must retain hover so the next leave delivers an exit.");
            SendMouse(element, EventType.MouseDown, inside);
            using (PointerCancelEvent cancel = PointerCancelEvent.GetPooled())
            {
                cancel.target = element;
                element.SendEvent(cancel);
            }
            SendMouse(element, EventType.MouseUp, inside);
            Assert.That(events.FindAll(value => value == "click"), Has.Count.EqualTo(1));
            Assert.That(element.HasPointerCapture(PointerId.mousePointerId), Is.False);

            SendMouse(element, EventType.MouseMove, inside);
            int exitsBeforeOverlay = events.FindAll(value => value == "exit").Count;
            var childOverlay = new VisualElement();
            childOverlay.style.position = Position.Absolute;
            childOverlay.style.left = 24;
            childOverlay.style.top = 24;
            childOverlay.style.width = 32;
            childOverlay.style.height = 32;
            element.Add(childOverlay);
            yield return Frames(2);
            SendMouse(childOverlay, EventType.MouseMove, inside);
            Assert.That(events.FindAll(value => value == "exit"), Has.Count.EqualTo(exitsBeforeOverlay + 1),
                "Moving onto interactive content above the animation ends its hover.");
            SendMouse(childOverlay, EventType.MouseDown, inside);
            SendMouse(childOverlay, EventType.MouseUp, inside);
            Assert.That(events.FindAll(value => value == "click"), Has.Count.EqualTo(1));
            childOverlay.RemoveFromHierarchy();

            // An occluding sibling prevents trusted clicks even if events target the element.
            var overlay = new VisualElement();
            overlay.style.position = Position.Absolute;
            overlay.style.left = 0;
            overlay.style.top = 0;
            overlay.style.width = Size;
            overlay.style.height = Size;
            document.rootVisualElement.Add(overlay);
            yield return Frames(2);
            SendMouse(element, EventType.MouseDown, inside);
            SendMouse(element, EventType.MouseUp, inside);
            Assert.That(events.FindAll(value => value == "click"), Has.Count.EqualTo(1));
            overlay.RemoveFromHierarchy();
            yield return Frames(2);
            element.StateMachineCustomEvent += value =>
            {
                if (value == "down")
                    element.RemoveFromHierarchy();
            };
            Assert.DoesNotThrow(() => SendMouse(element, EventType.MouseDown, inside));
            Assert.That(element.panel, Is.Null);
            Assert.That(element.IsStateMachineRunning, Is.False);
        }

        private static LottieAnimatorInteraction Interaction(LottieAnimatorInteractionType type, string name)
        {
            return new LottieAnimatorInteraction(type, false, string.Empty, string.Empty, new[]
            {
                new LottieAnimatorAction(LottieAnimatorActionType.FireCustomEvent, string.Empty, true,
                    new LottieAnimatorOperand(LottieAnimatorOperandKind.StringLiteral, 0d, name, false, string.Empty),
                    null, string.Empty)
            });
        }

        private static void SendMouse(VisualElement element, EventType type, Vector2 point)
        {
            var systemEvent = new Event { type = type, mousePosition = point, button = 0 };
            EventBase pointerEvent = type == EventType.MouseDown
                ? PointerDownEvent.GetPooled(systemEvent)
                : type == EventType.MouseUp
                    ? PointerUpEvent.GetPooled(systemEvent)
                    : PointerMoveEvent.GetPooled(systemEvent);
            using (pointerEvent)
            {
                pointerEvent.target = element;
                element.SendEvent(pointerEvent);
            }
        }

        private LottieElement CreateElement(LottieAsset asset, LottieBackendPreference preference)
        {
            var element = new LottieElement
            {
                PlayOnEnable = false,
                BackendPreference = preference,
                Asset = asset
            };
            element.style.width = Size;
            element.style.height = Size;
            element.style.flexShrink = 0;
            return element;
        }

        private LottieAsset ImportFixture(bool gradient = false, int opacity = 100, bool animatedColor = false, bool radial = false)
        {
            string paint = gradient
                ? "\"ty\":\"gf\",\"o\":{\"a\":0,\"k\":100},\"r\":1,\"t\":1," +
                  "\"s\":{\"a\":0,\"k\":[0,32]},\"e\":{\"a\":0,\"k\":[64,32]}," +
                  "\"g\":{\"p\":4,\"k\":{\"a\":0,\"k\":[0,1,0,0,0.5,1,0,0,0.5,0,0,1,1,0,0,1]}}"
                : "\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,1,1,1]}," +
                  $"\"o\":{{\"a\":0,\"k\":{opacity}}},\"r\":1";
            if (radial)
                paint = paint.Replace("\"t\":1", "\"t\":2")
                    .Replace("\"k\":[0,32]", "\"k\":[32,32]")
                    .Replace("\"k\":[64,32]", "\"k\":[58,32]") +
                    ",\"h\":{\"a\":0,\"k\":50},\"a\":{\"a\":0,\"k\":0}";
            if (animatedColor)
                paint = "\"ty\":\"fl\",\"c\":{\"a\":1,\"k\":[{\"t\":0,\"s\":[1,0,0,1],\"e\":[0,0,1,1]}," +
                        "{\"t\":30,\"s\":[0,0,1,1]}]},\"o\":{\"a\":0,\"k\":100},\"r\":1";
            string rectangle = gradient
                ? "\"p\":{\"a\":0,\"k\":[32,32]},\"s\":{\"a\":0,\"k\":[56,56]}"
                : "\"p\":{\"a\":0,\"k\":[32,20]},\"s\":{\"a\":0,\"k\":[56,32]}";
            string json = "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":60,\"w\":64,\"h\":64," +
                "\"markers\":[{\"tm\":7.5,\"cm\":\"first\",\"dr\":0},{\"tm\":22.5,\"cm\":\"second\",\"dr\":0}]," +
                "\"layers\":[{\"ty\":4,\"ind\":1,\"ip\":0,\"op\":60,\"ks\":{" +
                "\"a\":{\"a\":0,\"k\":[0,0]},\"p\":{\"a\":0,\"k\":[0,0]},\"s\":{\"a\":0,\"k\":[100,100]}," +
                "\"r\":{\"a\":0,\"k\":0},\"o\":{\"a\":0,\"k\":100}},\"shapes\":[" +
                "{\"ty\":\"rc\"," + rectangle + ",\"r\":{\"a\":0,\"k\":0}},{" + paint + "}]}]}";
            File.WriteAllText(FixturePath, json);
            AssetDatabase.ImportAsset(FixturePath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            var asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(FixturePath);
            Assert.That(asset, Is.Not.Null);
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            return asset;
        }

        private static IEnumerator Frames(int count)
        {
            for (int index = 0; index < count; index++)
                yield return null;
        }

        private Color[] Capture()
        {
            RenderTexture previous = RenderTexture.active;
            var readback = new Texture2D(Size, Size, TextureFormat.RGBA32, false, true);
            try
            {
                RenderTexture.active = target;
                readback.ReadPixels(new Rect(0, 0, Size, Size), 0, 0, false);
                readback.Apply(false);
                return readback.GetPixels();
            }
            finally
            {
                RenderTexture.active = previous;
                Object.DestroyImmediate(readback);
            }
        }

        private static Color Pixel(Color[] pixels, int x, int topY) => pixels[(Size - 1 - topY) * Size + x];

        private T Own<T>(T value) where T : Object
        {
            owned.Add(value);
            return value;
        }
    }
}
#endif
