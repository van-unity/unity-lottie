#if UNITY_EDITOR_OSX || UNITY_EDITOR_WIN || UNITY_EDITOR_LINUX
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BabyCheese.Lottie.UGUI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace BabyCheese.Lottie.Tests
{
    public sealed class LottieGraphicPlayModeTests
    {
        private const string FixturePath =
            "Packages/com.babycheese.lottie/Tests/Fixtures/JugglingBall.json";
        private const string CacheFixturePath = "Assets/__BabyCheeseCanvasCacheProbe.json";
        private const string GradientFixturePath =
            "Assets/__BabyCheeseCanvasGradientVisual.json";
        private const string SolidColorFixturePath = "Assets/__BabyCheeseCanvasSolidColor.json";
        private const string GradientColorFixturePath = "Assets/__BabyCheeseCanvasGradientColor.json";
        private readonly List<Object> owned = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (var index = owned.Count - 1; index >= 0; index--)
            {
                if (owned[index] != null)
                    Object.DestroyImmediate(owned[index]);
            }
            owned.Clear();
            if (File.Exists(GradientFixturePath))
                AssetDatabase.DeleteAsset(GradientFixturePath);
            if (File.Exists(CacheFixturePath))
                AssetDatabase.DeleteAsset(CacheFixturePath);
            if (File.Exists(SolidColorFixturePath))
                AssetDatabase.DeleteAsset(SolidColorFixturePath);
            if (File.Exists(GradientColorFixturePath))
                AssetDatabase.DeleteAsset(GradientColorFixturePath);
        }

        [UnityTest]
        public IEnumerator ManagedGraphicSubmitsInEveryCanvasModeWithTintAndGroupAlpha()
        {
            RequireGraphics();
            LottieAsset asset = LoadFixture();
            Camera camera = CreateCamera();
            RenderMode[] modes =
            {
                RenderMode.ScreenSpaceOverlay,
                RenderMode.ScreenSpaceCamera,
                RenderMode.WorldSpace
            };

            for (var index = 0; index < modes.Length; index++)
            {
                Canvas canvas = CreateCanvas(
                    modes[index],
                    modes[index] == RenderMode.ScreenSpaceOverlay ? null : camera);
                var group = canvas.gameObject.AddComponent<CanvasGroup>();
                group.alpha = 0.5f;
                LottieGraphic graphic = CreateGraphic(canvas.transform, asset, $"{modes[index]}");
                graphic.color = new Color(0.75f, 0.5f, 0.25f, 0.8f);
                Canvas.ForceUpdateCanvases();
                yield return null;

                LottieCanvasChunkGraphic[] chunks =
                    graphic.GetComponentsInChildren<LottieCanvasChunkGraphic>(true);
                Assert.That(graphic.VertexCount, Is.GreaterThan(0));
                Assert.That(chunks.Length, Is.GreaterThan(0));
                Assert.That(chunks[0].DirectMesh.indexFormat, Is.EqualTo(IndexFormat.UInt16));
                Assert.That(chunks[0].DirectMesh.isReadable, Is.True);
                Assert.That(
                    chunks[0].canvasRenderer.GetColor(),
                    Is.EqualTo(graphic.color * graphic.canvasRenderer.GetColor()));
                Assert.That(
                    chunks[0].canvasRenderer.GetInheritedAlpha(),
                    Is.EqualTo(0.5f).Within(0.001f));
                Assert.That(canvas.rootCanvas.renderMode, Is.EqualTo(modes[index]));
            }
        }

        [UnityTest]
        public IEnumerator CachedPlaybackIsZeroGcAndUnchangedPresentationDoesNotResubmit()
        {
            RequireGraphics();
            LottieAsset asset = ImportCacheFixture();
            Canvas canvas = CreateCanvas(RenderMode.ScreenSpaceOverlay, null);
            LottieGraphic graphic = CreateGraphic(canvas.transform, asset, "Allocation");
            graphic.Pause();
            Assert.That(
                asset.BakedFrameCount,
                Is.GreaterThan(LottieCanvasFrameMeshCache.MaximumCachedFrames));
            Assert.That(graphic.HasMorphStagingMesh, Is.False);
            Assert.That(graphic.HasSharedFrameMesh, Is.False);

            for (var frame = 0; frame < asset.BakedFrameCount; frame++)
                graphic.SeekSeconds(frame / asset.FrameRate);
            Assert.That(
                graphic.CachedFrameCount,
                Is.EqualTo(LottieCanvasFrameMeshCache.MaximumCachedFrames));
            int boundedMeshCount = graphic.CachedFrameMeshCount;
            Assert.That(boundedMeshCount, Is.GreaterThan(0));
            graphic.SeekSeconds(0f);
            int beforeUnchanged = graphic.MeshSubmissionCount;
            int vertexUploadsBeforeUnchanged = graphic.VertexUploadCount;
            int indexUploadsBeforeUnchanged = graphic.IndexUploadCount;
            int materialSubmissionsBeforeUnchanged = graphic.MaterialSubmissionCount;
            int textureSubmissionsBeforeUnchanged = graphic.TextureSubmissionCount;
            int vertexDirtiesBeforeUnchanged = graphic.VertexDirtyCount;
            int materialDirtiesBeforeUnchanged = graphic.MaterialDirtyCount;
            int layoutDirtiesBeforeUnchanged = graphic.LayoutDirtyCount;
            for (var index = 0; index < 16; index++)
                graphic.SeekSeconds(0f);
            Assert.That(graphic.MeshSubmissionCount, Is.EqualTo(beforeUnchanged));
            Assert.That(graphic.VertexUploadCount, Is.EqualTo(vertexUploadsBeforeUnchanged));
            Assert.That(graphic.IndexUploadCount, Is.EqualTo(indexUploadsBeforeUnchanged));
            Assert.That(
                graphic.MaterialSubmissionCount,
                Is.EqualTo(materialSubmissionsBeforeUnchanged));
            Assert.That(
                graphic.TextureSubmissionCount,
                Is.EqualTo(textureSubmissionsBeforeUnchanged));
            Assert.That(graphic.VertexDirtyCount, Is.EqualTo(vertexDirtiesBeforeUnchanged));
            Assert.That(graphic.MaterialDirtyCount, Is.EqualTo(materialDirtiesBeforeUnchanged));
            Assert.That(graphic.LayoutDirtyCount, Is.EqualTo(layoutDirtiesBeforeUnchanged));
            int unchangedSubmissions = graphic.MeshSubmissionCount - beforeUnchanged;

            int vertexUploadsBeforeLoop = graphic.VertexUploadCount;
            int indexUploadsBeforeLoop = graphic.IndexUploadCount;
            int materialSubmissionsBeforeLoop = graphic.MaterialSubmissionCount;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (var loop = 0; loop < 2; loop++)
            {
                for (var frame = 0; frame < asset.BakedFrameCount; frame++)
                    graphic.SeekSeconds(frame / asset.FrameRate);
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.That(graphic.HasMorphStagingMesh, Is.False);
            Assert.That(
                graphic.CachedFrameCount,
                Is.EqualTo(LottieCanvasFrameMeshCache.MaximumCachedFrames));
            Assert.That(graphic.CachedFrameMeshCount, Is.EqualTo(boundedMeshCount));
            Assert.That(
                graphic.VertexUploadCount,
                Is.EqualTo(vertexUploadsBeforeLoop),
                "Cached source frames performed a per-instance vertex upload.");
            Assert.That(
                graphic.IndexUploadCount,
                Is.EqualTo(indexUploadsBeforeLoop),
                "Cached source frames performed a per-instance index upload.");
            Assert.That(
                graphic.MaterialSubmissionCount,
                Is.EqualTo(materialSubmissionsBeforeLoop));
            LottieGcAccounting.AssertZeroAllocations(
                allocated,
                "Warmed two-loop Canvas playback allocated managed memory.");
            Debug.Log(
                $"UGUI_TASK4_ALLOC warmed_two_loop_gc={allocated};" +
                $"frames_per_loop={asset.BakedFrameCount};" +
                $"unchanged_mesh_submissions={unchangedSubmissions};" +
                $"cached_frames={graphic.CachedFrameCount};" +
                $"cached_meshes={graphic.CachedFrameMeshCount};morph_staging=0;aggregate=0");
            yield return null;
        }

        [UnityTest]
        public IEnumerator BoundedFrameCacheRetainsDisplayedMeshesAndReleasesDisabledGraphics()
        {
            RequireGraphics();
            LottieAsset asset = ImportCacheFixture();
            Canvas canvas = CreateCanvas(RenderMode.ScreenSpaceOverlay, null);
            LottieGraphic stationary = CreateGraphic(canvas.transform, asset, "Pinned Frame");
            LottieGraphic seeking = CreateGraphic(canvas.transform, asset, "Cache Churn");
            stationary.Pause();
            seeking.Pause();
            stationary.SeekSeconds(0f);
            LottieCanvasChunkGraphic stationaryChunk =
                stationary.GetComponentInChildren<LottieCanvasChunkGraphic>(true);
            Mesh stationaryMesh = stationaryChunk.DirectMesh;
            uint stationaryHash = MeshContentHash(stationaryMesh);

            for (var frame = 1; frame < asset.BakedFrameCount; frame++)
                seeking.SeekSeconds(frame / asset.FrameRate);

            Assert.That(stationaryChunk.DirectMesh, Is.SameAs(stationaryMesh));
            Assert.That(MeshContentHash(stationaryMesh), Is.EqualTo(stationaryHash));
            Assert.That(
                seeking.CachedFrameCount,
                Is.EqualTo(LottieCanvasFrameMeshCache.MaximumCachedFrames));
            int meshCount = seeking.CachedFrameMeshCount;

            stationary.gameObject.SetActive(false);
            for (var frame = 0; frame < asset.BakedFrameCount; frame++)
                seeking.SeekSeconds(frame / asset.FrameRate);

            Assert.That(
                seeking.CachedFrameCount,
                Is.EqualTo(LottieCanvasFrameMeshCache.MaximumCachedFrames));
            Assert.That(seeking.CachedFrameMeshCount, Is.EqualTo(meshCount));
            yield return null;
        }

        [UnityTest]
        public IEnumerator SeekFromLruPinnedFrameResubmitsRecycledChunkMesh()
        {
            RequireGraphics();
            LottieAsset asset = ImportCacheFixture();
            Canvas canvas = CreateCanvas(RenderMode.ScreenSpaceOverlay, null);
            LottieGraphic stationary = CreateGraphic(canvas.transform, asset, "Pinned Stale");
            LottieGraphic seeking = CreateGraphic(canvas.transform, asset, "Slot Churn");
            stationary.Pause();
            seeking.Pause();
            stationary.SeekSeconds(0f);

            // The churn below must evict the frame-5 seek target from the cache.
            Assert.That(
                asset.BakedFrameCount,
                Is.GreaterThan(LottieCanvasFrameMeshCache.MaximumCachedFrames + 5));

            // Make the pinned frame's slot the LRU-oldest while filling the cache.
            for (var frame = 1; frame < asset.BakedFrameCount; frame++)
                seeking.SeekSeconds(frame / asset.FrameRate);

            int submissionsBefore = stationary.MeshSubmissionCount;
            stationary.SeekSeconds(5f / asset.FrameRate);

            Assert.That(
                stationary.MeshSubmissionCount,
                Is.GreaterThan(submissionsBefore),
                "Seeking a pinned graphic to an uncached frame must resubmit its chunk mesh.");
            yield return null;
        }

        [UnityTest]
        public IEnumerator TwentyFiveInstancesShareFramesAndDoNotDirtySiblings()
        {
            RequireGraphics();
            const int instanceCount = 25;
            LottieAsset asset = LoadFixture();
            Canvas canvas = CreateCanvas(RenderMode.ScreenSpaceOverlay, null);
            var graphics = new LottieGraphic[instanceCount];
            var firstChunks = new LottieCanvasChunkGraphic[instanceCount];
            for (var index = 0; index < instanceCount; index++)
            {
                graphics[index] = CreateGraphic(canvas.transform, asset, $"Shared {index}");
                graphics[index].Pause();
                graphics[index].SeekSeconds(0f);
                firstChunks[index] =
                    graphics[index].GetComponentInChildren<LottieCanvasChunkGraphic>(true);
            }

            Mesh sharedMesh = firstChunks[0].DirectMesh;
            Material sharedMaterial = firstChunks[0].material;
            for (var index = 1; index < instanceCount; index++)
            {
                Assert.That(firstChunks[index].DirectMesh, Is.SameAs(sharedMesh));
                Assert.That(firstChunks[index].material, Is.SameAs(sharedMaterial));
            }

            for (var frame = 0; frame < asset.BakedFrameCount; frame++)
            {
                float time = frame / asset.FrameRate;
                for (var index = 0; index < instanceCount; index++)
                    graphics[index].SeekSeconds(time);
            }
            var stopwatch = Stopwatch.StartNew();
            long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            for (var loop = 0; loop < 2; loop++)
            {
                for (var frame = 0; frame < asset.BakedFrameCount; frame++)
                {
                    float time = frame / asset.FrameRate;
                    for (var index = 0; index < instanceCount; index++)
                        graphics[index].SeekSeconds(time);
                }
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
            stopwatch.Stop();
            for (var index = 1; index < instanceCount; index++)
            {
                Assert.That(firstChunks[index].DirectMesh, Is.SameAs(firstChunks[0].DirectMesh));
                Assert.That(firstChunks[index].material, Is.SameAs(sharedMaterial));
            }

            Canvas.ForceUpdateCanvases();
            yield return null;
            int siblingSubmissions = graphics[1].MeshSubmissionCount;
            int siblingVertexDirties = graphics[1].VertexDirtyCount;
            int siblingMaterialDirties = graphics[1].MaterialDirtyCount;
            int siblingLayoutDirties = graphics[1].LayoutDirtyCount;
            graphics[0].SeekSeconds(1f / asset.FrameRate);
            Canvas.ForceUpdateCanvases();
            yield return null;
            Assert.That(graphics[1].MeshSubmissionCount, Is.EqualTo(siblingSubmissions));
            Assert.That(graphics[1].VertexDirtyCount, Is.EqualTo(siblingVertexDirties));
            Assert.That(graphics[1].MaterialDirtyCount, Is.EqualTo(siblingMaterialDirties));
            Assert.That(graphics[1].LayoutDirtyCount, Is.EqualTo(siblingLayoutDirties));
            int siblingDirtyDelta = graphics[1].MeshSubmissionCount - siblingSubmissions;
            Assert.That(
                UnityStats.drawCalls,
                Is.LessThanOrEqualTo(7),
                "Synchronized unmasked instances exceeded the Task 1 Canvas batch baseline.");
            Assert.That(
                UnityStats.setPassCalls,
                Is.LessThanOrEqualTo(7),
                "Synchronized unmasked instances exceeded the Task 1 SetPass baseline.");
            int synchronizedBatches = UnityStats.drawCalls;
            int synchronizedSetPasses = UnityStats.setPassCalls;

            for (var index = 0; index < instanceCount; index++)
            {
                graphics[index].SeekSeconds(
                    index % asset.BakedFrameCount / asset.FrameRate);
            }
            Canvas.ForceUpdateCanvases();
            yield return null;
            for (var index = 1; index < instanceCount; index++)
                Assert.That(firstChunks[index].material, Is.SameAs(sharedMaterial));
            Assert.That(
                UnityStats.drawCalls,
                Is.LessThanOrEqualTo(7),
                "Independent timing introduced a Canvas batch break without distinct GPU state.");
            Assert.That(
                UnityStats.setPassCalls,
                Is.LessThanOrEqualTo(7),
                "Independent timing introduced a SetPass without distinct GPU state.");
            LottieGcAccounting.AssertZeroAllocations(
                allocated,
                "The 25-instance Canvas loop allocated after warm-up.");
            Debug.Log(
                $"UGUI_TASK7_MANAGED25 instances={instanceCount};gc={allocated};" +
                $"loop_ms={stopwatch.Elapsed.TotalMilliseconds:F3};" +
                $"sync_batches={synchronizedBatches};sync_setpasses={synchronizedSetPasses};" +
                $"independent_batches={UnityStats.drawCalls};" +
                $"independent_setpasses={UnityStats.setPassCalls};shared_arena_mesh_material=1;" +
                $"sibling_dirty_delta={siblingDirtyDelta}");
        }

        [UnityTest]
        public IEnumerator NestedMaskAndSoftRectMaskUseStableModifiedMaterials()
        {
            RequireGraphics();
            LottieAsset asset = LoadFixture();
            Canvas canvas = CreateCanvas(RenderMode.ScreenSpaceOverlay, null);
            var maskObject = Own(new GameObject(
                "Stencil Mask",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Image),
                typeof(Mask)));
            maskObject.transform.SetParent(canvas.transform, false);
            maskObject.GetComponent<RectTransform>().sizeDelta = new Vector2(256f, 256f);
            var rectMaskObject = Own(new GameObject("Soft Rect Mask", typeof(RectTransform)));
            rectMaskObject.transform.SetParent(maskObject.transform, false);
            var rectMask = rectMaskObject.AddComponent<RectMask2D>();
            rectMask.softness = new Vector2Int(12, 8);
            rectMaskObject.GetComponent<RectTransform>().sizeDelta = new Vector2(200f, 180f);
            LottieGraphic graphic = CreateGraphic(rectMaskObject.transform, asset, "Masked");
            Canvas.ForceUpdateCanvases();
            yield return null;

            LottieCanvasChunkGraphic chunk =
                graphic.GetComponentInChildren<LottieCanvasChunkGraphic>(true);
            Material first = chunk.materialForRendering;
            Assert.That(first, Is.Not.Null);
            Assert.That(first, Is.Not.SameAs(chunk.material));
            int materialCountBefore = Resources.FindObjectsOfTypeAll<Material>().Length;
            for (var index = 0; index < 20; index++)
            {
                Canvas.ForceUpdateCanvases();
                Assert.That(chunk.materialForRendering, Is.SameAs(first));
            }
            for (var frame = 0; frame < asset.BakedFrameCount; frame++)
                graphic.SeekSeconds(frame / asset.FrameRate);
            long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            for (var loop = 0; loop < 2; loop++)
            {
                for (var frame = 0; frame < asset.BakedFrameCount; frame++)
                    graphic.SeekSeconds(frame / asset.FrameRate);
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
            Canvas.ForceUpdateCanvases();
            int materialCountAfter = Resources.FindObjectsOfTypeAll<Material>().Length;
            Assert.That(chunk.materialForRendering, Is.SameAs(first));
            Assert.That(materialCountAfter, Is.EqualTo(materialCountBefore));
            LottieGcAccounting.AssertZeroAllocations(
                allocated,
                "Repeated masked playback allocated after warm-up.");
            Debug.Log(
                $"UGUI_TASK7_MASK gc={allocated};material_growth=" +
                $"{materialCountAfter - materialCountBefore}");
        }

        [UnityTest]
        public IEnumerator CameraCanvasProducesVisiblePremultipliedPixelsAndBackgroundArtifact()
        {
            RequireGraphics();
            LottieAsset asset = LoadFixture();
            Camera camera = CreateCamera();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            var target = Own(new RenderTexture(256, 256, 24, RenderTextureFormat.ARGB32));
            camera.targetTexture = target;
            Canvas canvas = CreateCanvas(RenderMode.ScreenSpaceCamera, camera);
            canvas.planeDistance = 1f;
            LottieGraphic graphic = CreateGraphic(canvas.transform, asset, "Pixel Artifact");
            graphic.rectTransform.sizeDelta = new Vector2(180f, 180f);
            graphic.BackgroundColor = new Color(0.8f, 0.2f, 0.1f, 0.75f);
            Canvas.ForceUpdateCanvases();
            yield return null;

            camera.Render();
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            var capture = Own(new Texture2D(256, 256, TextureFormat.RGBA32, false));
            capture.ReadPixels(new Rect(0f, 0f, 256f, 256f), 0, 0);
            capture.Apply();
            RenderTexture.active = previous;
            Color32[] pixels = capture.GetPixels32();
            var visible = 0;
            for (var index = 0; index < pixels.Length; index++)
                visible += pixels[index].a > 8 ? 1 : 0;
            Assert.That(visible, Is.GreaterThan(100));
            File.WriteAllBytes("/tmp/ugui-task4-camera.png", capture.EncodeToPNG());
        }

        [UnityTest]
        public IEnumerator ManagedCanvasAppliesGraphicAndSelectableRendererTintToPixels()
        {
            RequireGraphics();
            LottieAsset asset = LoadFixture();
            Camera camera = CreateCamera();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            var target = Own(new RenderTexture(256, 256, 24, RenderTextureFormat.ARGB32));
            camera.targetTexture = target;
            Canvas canvas = CreateCanvas(RenderMode.ScreenSpaceCamera, camera);
            canvas.planeDistance = 1f;
            LottieGraphic graphic = CreateGraphic(canvas.transform, asset, "Tint Pixels");
            graphic.rectTransform.sizeDelta = new Vector2(180f, 180f);
            Canvas.ForceUpdateCanvases();
            yield return null;

            Color32[] baseline = Capture(camera, target, "/tmp/lottie-canvas-tint-baseline.png");
            Assert.That(CountVisiblePixels(baseline), Is.GreaterThan(100));

            graphic.color = new Color(1f, 1f, 1f, 0f);
            Canvas.ForceUpdateCanvases();
            yield return null;
            Color32[] graphicTint = Capture(
                camera,
                target,
                "/tmp/lottie-canvas-tint-graphic-clear.png");
            Assert.That(CountVisiblePixels(graphicTint), Is.Zero);

            graphic.color = Color.white;
            var eventSystemObject = Own(new GameObject("Tint Event System", typeof(EventSystem)));
            EventSystem eventSystem = eventSystemObject.GetComponent<EventSystem>();
            var button = graphic.gameObject.AddComponent<Button>();
            button.targetGraphic = graphic;
            ColorBlock colors = ColorBlock.defaultColorBlock;
            colors.pressedColor = Color.clear;
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0f;
            button.colors = colors;
            button.OnPointerDown(new PointerEventData(eventSystem)
            {
                button = PointerEventData.InputButton.Left
            });
            graphic.SendMessage("LateUpdate", SendMessageOptions.RequireReceiver);
            Canvas.ForceUpdateCanvases();
            yield return null;
            Assert.That(graphic.canvasRenderer.GetColor().a, Is.Zero);
            Color32[] selectableTint = Capture(
                camera,
                target,
                "/tmp/lottie-canvas-tint-selectable-clear.png");
            Assert.That(CountVisiblePixels(selectableTint), Is.Zero);
        }

        [UnityTest]
        public IEnumerator CanvasMidtoneColorsMatchUnityUiAcrossVertexColorModes()
        {
            RequireGraphics();
            LottieAsset[] assets = { ImportColorFixture(false), ImportColorFixture(true) };
            var paint = new Color32(26, 179, 255, 255);
            var texture = Own(new Texture2D(1, 1, TextureFormat.RGBA32, false, false));
            texture.SetPixel(0, 0, paint);
            texture.Apply();
            Camera camera = CreateCamera();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            var target = Own(new RenderTexture(
                128, 128, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear));
            camera.targetTexture = target;
            Canvas canvas = CreateCanvas(RenderMode.ScreenSpaceCamera, camera);
            canvas.planeDistance = 1f;
            var referenceObject = Own(new GameObject("Unity UI Color Reference", typeof(RectTransform)));
            referenceObject.transform.SetParent(canvas.transform, false);
            var solidReference = referenceObject.AddComponent<Image>();
            solidReference.color = paint;
            var textureReferenceObject = Own(new GameObject("Unity UI Texture Reference", typeof(RectTransform)));
            textureReferenceObject.transform.SetParent(canvas.transform, false);
            var textureReference = textureReferenceObject.AddComponent<RawImage>();
            textureReference.texture = texture;
            referenceObject.SetActive(false);
            textureReferenceObject.SetActive(false);

            foreach (bool gammaVertices in new[] { false, true })
            {
                canvas.vertexColorAlwaysGammaSpace = gammaVertices;
                for (var paintIndex = 0; paintIndex < assets.Length; paintIndex++)
                {
                    foreach (LottieBackendPreference backend in new[]
                        { LottieBackendPreference.Managed, LottieBackendPreference.Native })
                    {
                        LottieGraphic graphic = CreateGraphic(canvas.transform, assets[paintIndex], "Midtone", backend);
                        graphic.rectTransform.sizeDelta = new Vector2(100f, 100f);
                        Assert.That(graphic.ActiveRenderPath, Is.EqualTo(
                            backend == LottieBackendPreference.Native ? RenderPath.Native : RenderPath.Mesh));
                        for (var tinted = 0; tinted < 2; tinted++)
                        {
                            Color tint = tinted == 0 ? Color.white : new Color(0.8f, 0.6f, 0.4f, 1f);
                            Color rendererTint = tinted == 0 ? Color.white : new Color(0.9f, 0.7f, 0.5f, 1f);
                            graphic.color = tint;
                            graphic.canvasRenderer.SetColor(rendererTint);
                            graphic.SendMessage("LateUpdate", SendMessageOptions.RequireReceiver);
                            Canvas.ForceUpdateCanvases();
                            yield return null;
                            Color32 actual = Capture(camera, target, "/tmp/lottie-canvas-midtone-actual.png")[64 * 128 + 64];
                            graphic.gameObject.SetActive(false);
                            Graphic reference = paintIndex == 0 && backend == LottieBackendPreference.Managed
                                ? (Graphic)solidReference : textureReference;
                            reference.gameObject.SetActive(true);
                            reference.canvasRenderer.SetColor(tint * rendererTint);
                            Canvas.ForceUpdateCanvases();
                            yield return null;
                            Color32 expected = Capture(camera, target, "/tmp/lottie-canvas-midtone-reference.png")[64 * 128 + 64];
                            string context = $"{QualitySettings.activeColorSpace}, gammaVertices={gammaVertices}, " +
                                $"gradient={paintIndex == 1}, backend={backend}, tinted={tinted}";
                            Assert.That(actual.r, Is.EqualTo(expected.r).Within(3), context + " red");
                            Assert.That(actual.g, Is.EqualTo(expected.g).Within(3), context + " green");
                            Assert.That(actual.b, Is.EqualTo(expected.b).Within(3), context + " blue");
                            Assert.That(actual.a, Is.EqualTo(255).Within(1), context + " alpha");
                            if (tinted == 0)
                            {
                                Color expectedColor = paint;
                                if (QualitySettings.activeColorSpace == ColorSpace.Linear)
                                    expectedColor = expectedColor.linear;
                                Color32 cpuExpected = expectedColor;
                                Assert.That(actual.r, Is.EqualTo(cpuExpected.r).Within(3), context + " CPU red");
                                Assert.That(actual.g, Is.EqualTo(cpuExpected.g).Within(3), context + " CPU green");
                                Assert.That(actual.b, Is.EqualTo(cpuExpected.b).Within(3), context + " CPU blue");
                            }
                            reference.gameObject.SetActive(false);
                            graphic.gameObject.SetActive(true);
                        }
                        Object.DestroyImmediate(graphic.gameObject);
                    }
                }
            }
        }

        [UnityTest]
        public IEnumerator ManagedCanvasPreservesHardGradientStopsThroughSubmission()
        {
            RequireGraphics();
            LottieAsset asset = ImportGradientFixture();
            Camera camera = CreateCamera();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            var target = Own(new RenderTexture(256, 256, 24, RenderTextureFormat.ARGB32));
            camera.targetTexture = target;
            Canvas canvas = CreateCanvas(RenderMode.ScreenSpaceCamera, camera);
            canvas.planeDistance = 1f;
            LottieGraphic graphic = CreateGraphic(canvas.transform, asset, "Hard Gradient");
            graphic.rectTransform.sizeDelta = new Vector2(180f, 180f);
            Canvas.ForceUpdateCanvases();
            yield return null;

            Color32[] pixels = Capture(
                camera,
                target,
                "/tmp/lottie-canvas-hard-gradient.png");
            AssertVisibleBounds(
                pixels,
                target.width,
                target.height,
                out int minimumX,
                out int maximumX,
                out int minimumY,
                out int maximumY);
            Assert.That(maximumX - minimumX, Is.GreaterThan(50));
            Assert.That(maximumY - minimumY, Is.GreaterThan(30));
            int y = (minimumY + maximumY) / 2;
            Color32 left = pixels[y * target.width + Mathf.RoundToInt(
                Mathf.Lerp(minimumX, maximumX, 0.35f))];
            Color32 right = pixels[y * target.width + Mathf.RoundToInt(
                Mathf.Lerp(minimumX, maximumX, 0.65f))];
            Assert.That(left.a, Is.GreaterThan(220));
            Assert.That(left.r, Is.GreaterThan(200));
            Assert.That(left.b, Is.LessThan(50));
            Assert.That(right.a, Is.GreaterThan(220));
            Assert.That(right.b, Is.GreaterThan(200));
            Assert.That(right.r, Is.LessThan(50));

            graphic.color = Color.cyan;
            Canvas.ForceUpdateCanvases();
            yield return null;
            Color32[] graphicTint = Capture(
                camera,
                target,
                "/tmp/lottie-canvas-hard-gradient-graphic-tint.png");
            Color32 graphicTintLeft = graphicTint[y * target.width + Mathf.RoundToInt(
                Mathf.Lerp(minimumX, maximumX, 0.35f))];
            Color32 graphicTintRight = graphicTint[y * target.width + Mathf.RoundToInt(
                Mathf.Lerp(minimumX, maximumX, 0.65f))];
            Assert.That(graphicTintLeft.a, Is.GreaterThan(220));
            Assert.That(graphicTintLeft.r, Is.LessThan(20));
            Assert.That(graphicTintRight.b, Is.GreaterThan(200));

            graphic.color = Color.white;
            var eventSystemObject = Own(new GameObject(
                "Gradient Tint Event System",
                typeof(EventSystem)));
            EventSystem eventSystem = eventSystemObject.GetComponent<EventSystem>();
            var button = graphic.gameObject.AddComponent<Button>();
            button.targetGraphic = graphic;
            ColorBlock colors = ColorBlock.defaultColorBlock;
            colors.pressedColor = Color.yellow;
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0f;
            button.colors = colors;
            button.OnPointerDown(new PointerEventData(eventSystem)
            {
                button = PointerEventData.InputButton.Left
            });
            graphic.SendMessage("LateUpdate", SendMessageOptions.RequireReceiver);
            Canvas.ForceUpdateCanvases();
            yield return null;
            Color32[] selectableTint = Capture(
                camera,
                target,
                "/tmp/lottie-canvas-hard-gradient-selectable-tint.png");
            Color32 selectableTintLeft = selectableTint[y * target.width + Mathf.RoundToInt(
                Mathf.Lerp(minimumX, maximumX, 0.35f))];
            Color32 selectableTintRight = selectableTint[y * target.width + Mathf.RoundToInt(
                Mathf.Lerp(minimumX, maximumX, 0.65f))];
            Assert.That(selectableTintLeft.r, Is.GreaterThan(200));
            Assert.That(selectableTintRight.a, Is.GreaterThan(220));
            Assert.That(selectableTintRight.b, Is.LessThan(20));
        }

        [UnityTest]
        public IEnumerator ReparentedManagedGraphicEnablesGradientChannelsOnNewCanvas()
        {
            RequireGraphics();
            LottieAsset asset = ImportGradientFixture();
            Canvas first = CreateCanvas(RenderMode.ScreenSpaceOverlay, null);
            Canvas second = CreateCanvas(RenderMode.ScreenSpaceOverlay, null);
            LottieGraphic graphic = CreateGraphic(first.transform, asset, "Reparented Gradient");
            const AdditionalCanvasShaderChannels required =
                AdditionalCanvasShaderChannels.TexCoord1 |
                AdditionalCanvasShaderChannels.TexCoord2 |
                AdditionalCanvasShaderChannels.TexCoord3;

            Assert.That(first.additionalShaderChannels & required, Is.EqualTo(required));
            Assert.That(
                second.additionalShaderChannels & required,
                Is.EqualTo(AdditionalCanvasShaderChannels.None));

            graphic.transform.SetParent(second.transform, false);
            Canvas.ForceUpdateCanvases();
            yield return null;

            Assert.That(graphic.canvas, Is.SameAs(second));
            Assert.That(second.additionalShaderChannels & required, Is.EqualTo(required));
        }

        [UnityTest]
        public IEnumerator NativeGraphicUsesOneDirectUploadWithoutGeometryDirtyOrGc()
        {
            RequireGraphics();
            LottieAsset asset = LoadFixture();
            Canvas canvas = CreateCanvas(RenderMode.ScreenSpaceOverlay, null);
            LottieGraphic graphic = CreateGraphic(
                canvas.transform,
                asset,
                "Native Direct Texture",
                LottieBackendPreference.Native);
            graphic.Pause();
            Canvas.ForceUpdateCanvases();
            yield return null;

            Assert.That(graphic.ActiveRenderPath, Is.EqualTo(RenderPath.Native));
            LottieCanvasChunkGraphic chunk =
                graphic.GetComponentInChildren<LottieCanvasChunkGraphic>(true);
            var texture = graphic.OutputTexture as Texture2D;
            Assert.That(texture, Is.Not.Null);
            Assert.That(chunk.mainTexture, Is.SameAs(texture));
            Assert.That(chunk.DirectMesh.vertexCount, Is.EqualTo(4));
            Assert.That(chunk.material.GetFloat("_UseTexture"), Is.EqualTo(1f));
            Assert.That(texture.width, Is.EqualTo(asset.RequestedNativeTextureSize.x));
            Assert.That(texture.height, Is.EqualTo(asset.RequestedNativeTextureSize.y));

            int unchangedUploads = graphic.NativeTextureUploadCount;
            int unchangedSubmissions = graphic.MeshSubmissionCount;
            graphic.SeekSeconds(0f);
            Canvas.ForceUpdateCanvases();
            Assert.That(graphic.NativeTextureUploadCount, Is.EqualTo(unchangedUploads));
            Assert.That(graphic.MeshSubmissionCount, Is.EqualTo(unchangedSubmissions));

            for (var frame = 0; frame < asset.BakedFrameCount; frame++)
                graphic.SeekSeconds(frame / asset.FrameRate);
            int uploadsBefore = graphic.NativeTextureUploadCount;
            long bytesBefore = graphic.NativeTextureUploadBytes;
            int submissionsBefore = graphic.MeshSubmissionCount;
            int vertexDirtiesBefore = graphic.VertexDirtyCount;
            int materialDirtiesBefore = graphic.MaterialDirtyCount;
            int layoutDirtiesBefore = graphic.LayoutDirtyCount;
            int materialSubmissionsBefore = graphic.MaterialSubmissionCount;
            int textureSubmissionsBefore = graphic.TextureSubmissionCount;
            long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            for (var loop = 0; loop < 2; loop++)
            {
                for (var frame = 0; frame < asset.BakedFrameCount; frame++)
                    graphic.SeekSeconds(frame / asset.FrameRate);
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
            int changedFrames = graphic.NativeTextureUploadCount - uploadsBefore;
            long uploadedBytes = graphic.NativeTextureUploadBytes - bytesBefore;
            long expectedBytes = (long)texture.width * texture.height * 4L * changedFrames;

            Assert.That(changedFrames, Is.EqualTo(asset.BakedFrameCount * 2));
            Assert.That(uploadedBytes, Is.EqualTo(expectedBytes));
            Assert.That(graphic.MeshSubmissionCount, Is.EqualTo(submissionsBefore));
            Assert.That(graphic.VertexDirtyCount, Is.EqualTo(vertexDirtiesBefore));
            Assert.That(graphic.MaterialDirtyCount, Is.EqualTo(materialDirtiesBefore));
            Assert.That(graphic.LayoutDirtyCount, Is.EqualTo(layoutDirtiesBefore));
            Assert.That(graphic.MaterialSubmissionCount, Is.EqualTo(materialSubmissionsBefore));
            Assert.That(graphic.TextureSubmissionCount, Is.EqualTo(textureSubmissionsBefore));
            LottieGcAccounting.AssertZeroAllocations(
                allocated,
                "Warmed native Canvas playback allocated managed memory.");
            Debug.Log(
                $"UGUI_TASK5_NATIVE uploads={changedFrames};bytes={uploadedBytes};" +
                $"mesh_dirty_delta={graphic.MeshSubmissionCount - submissionsBefore};gc={allocated}");
        }

        [UnityTest]
        public IEnumerator PausedGraphicsStayCleanAndResizeDoesNotDirtySibling()
        {
            RequireGraphics();
            LottieAsset asset = LoadFixture();
            Canvas canvas = CreateCanvas(RenderMode.ScreenSpaceOverlay, null);
            LottieGraphic first = CreateGraphic(canvas.transform, asset, "Resize Target");
            LottieGraphic sibling = CreateGraphic(canvas.transform, asset, "Resize Sibling");
            first.Pause();
            sibling.Pause();
            Canvas.ForceUpdateCanvases();
            yield return null;

            int firstMesh = first.MeshSubmissionCount;
            int firstVertexDirty = first.VertexDirtyCount;
            int firstMaterialDirty = first.MaterialDirtyCount;
            int firstLayoutDirty = first.LayoutDirtyCount;
            for (var index = 0; index < 64; index++)
            {
                first.SendMessage("Update", SendMessageOptions.RequireReceiver);
                first.SendMessage("LateUpdate", SendMessageOptions.RequireReceiver);
                Canvas.ForceUpdateCanvases();
            }
            Assert.That(first.MeshSubmissionCount, Is.EqualTo(firstMesh));
            Assert.That(first.VertexDirtyCount, Is.EqualTo(firstVertexDirty));
            Assert.That(first.MaterialDirtyCount, Is.EqualTo(firstMaterialDirty));
            Assert.That(first.LayoutDirtyCount, Is.EqualTo(firstLayoutDirty));

            int siblingMesh = sibling.MeshSubmissionCount;
            int siblingVertexDirty = sibling.VertexDirtyCount;
            int siblingMaterialDirty = sibling.MaterialDirtyCount;
            int siblingLayoutDirty = sibling.LayoutDirtyCount;
            first.rectTransform.sizeDelta = new Vector2(360f, 220f);
            Canvas.ForceUpdateCanvases();
            yield return null;
            Assert.That(sibling.MeshSubmissionCount, Is.EqualTo(siblingMesh));
            Assert.That(sibling.VertexDirtyCount, Is.EqualTo(siblingVertexDirty));
            Assert.That(sibling.MaterialDirtyCount, Is.EqualTo(siblingMaterialDirty));
            Assert.That(sibling.LayoutDirtyCount, Is.EqualTo(siblingLayoutDirty));

            first.gameObject.SetActive(false);
            first.gameObject.SetActive(true);
            first.Pause();
            Canvas.ForceUpdateCanvases();
            yield return null;
            firstMesh = first.MeshSubmissionCount;
            firstVertexDirty = first.VertexDirtyCount;
            firstMaterialDirty = first.MaterialDirtyCount;
            firstLayoutDirty = first.LayoutDirtyCount;
            for (var index = 0; index < 16; index++)
            {
                first.SendMessage("Update", SendMessageOptions.RequireReceiver);
                first.SendMessage("LateUpdate", SendMessageOptions.RequireReceiver);
                Canvas.ForceUpdateCanvases();
            }
            Assert.That(first.MeshSubmissionCount, Is.EqualTo(firstMesh));
            Assert.That(first.VertexDirtyCount, Is.EqualTo(firstVertexDirty));
            Assert.That(first.MaterialDirtyCount, Is.EqualTo(firstMaterialDirty));
            Assert.That(first.LayoutDirtyCount, Is.EqualTo(firstLayoutDirty));
            Debug.Log("UGUI_TASK7_STATIC paused=clean;resize_sibling_dirty=0;reactivated=clean");
        }

        [UnityTest]
        public IEnumerator NativeGraphicsRetainDeferredJobOverlapUntilLateUpdate()
        {
            RequireGraphics();
            yield return null;
            LottieAsset asset = LoadFixture();
            Canvas canvas = CreateCanvas(RenderMode.ScreenSpaceOverlay, null);
            LottieGraphic first = CreateGraphic(
                canvas.transform,
                asset,
                "First Native Deferred",
                LottieBackendPreference.Native);
            LottieGraphic second = CreateGraphic(
                canvas.transform,
                asset,
                "Second Native Deferred",
                LottieBackendPreference.Native);
            first.LoopMode = LottieLoopMode.Once;
            second.LoopMode = LottieLoopMode.Once;
            float step = Mathf.Min(0.25f, asset.DurationSeconds * 0.25f);
            float speed = step / Time.deltaTime;
            first.Speed = speed;
            second.Speed = speed;
            first.Play();
            second.Play();
            int firstUploads = first.NativeTextureUploadCount;
            int secondUploads = second.NativeTextureUploadCount;

            first.SendMessage("Update", SendMessageOptions.RequireReceiver);
            second.SendMessage("Update", SendMessageOptions.RequireReceiver);
            Assert.That(first.NativeEvaluationPending, Is.True);
            Assert.That(second.NativeEvaluationPending, Is.True);
            Assert.That(first.NativeTextureUploadCount, Is.EqualTo(firstUploads));
            Assert.That(second.NativeTextureUploadCount, Is.EqualTo(secondUploads));

            first.SendMessage("LateUpdate", SendMessageOptions.RequireReceiver);
            Assert.That(first.NativeEvaluationPending, Is.False);
            Assert.That(second.NativeEvaluationPending, Is.True);
            Assert.That(first.NativeTextureUploadCount, Is.EqualTo(firstUploads + 1));
            Assert.That(second.NativeTextureUploadCount, Is.EqualTo(secondUploads));
            second.SendMessage("LateUpdate", SendMessageOptions.RequireReceiver);
            Assert.That(second.NativeEvaluationPending, Is.False);
            Assert.That(second.NativeTextureUploadCount, Is.EqualTo(secondUploads + 1));
            Debug.Log("UGUI_TASK5_SYNC scheduled=2;early_uploads=0;lateupdate_completions=2");
        }

        [UnityTest]
        public IEnumerator NativeAndManagedCanvasProduceMatchingVisibleArtifacts()
        {
            RequireGraphics();
            LottieAsset asset = LoadFixture();
            Camera camera = CreateCamera();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            var target = Own(new RenderTexture(256, 256, 24, RenderTextureFormat.ARGB32));
            camera.targetTexture = target;
            Canvas canvas = CreateCanvas(RenderMode.ScreenSpaceCamera, camera);
            canvas.planeDistance = 1f;

            LottieGraphic native = CreateGraphic(
                canvas.transform,
                asset,
                "Native Parity",
                LottieBackendPreference.Native);
            native.rectTransform.sizeDelta = new Vector2(180f, 180f);
            native.Pause();
            native.SeekSeconds(0f);
            Canvas.ForceUpdateCanvases();
            yield return null;
            Color32[] nativePixels = Capture(camera, target, "/tmp/ugui-task5-native.png");

            native.gameObject.SetActive(false);
            LottieGraphic managed = CreateGraphic(
                canvas.transform,
                asset,
                "Managed Parity",
                LottieBackendPreference.Managed);
            managed.rectTransform.sizeDelta = new Vector2(180f, 180f);
            managed.Pause();
            managed.SeekSeconds(0f);
            Canvas.ForceUpdateCanvases();
            yield return null;
            Color32[] managedPixels = Capture(camera, target, "/tmp/ugui-task5-managed.png");

            var nativeVisible = 0;
            var managedVisible = 0;
            var sharedVisible = 0;
            long channelError = 0;
            for (var index = 0; index < nativePixels.Length; index++)
            {
                bool hasNative = nativePixels[index].a > 8;
                bool hasManaged = managedPixels[index].a > 8;
                nativeVisible += hasNative ? 1 : 0;
                managedVisible += hasManaged ? 1 : 0;
                if (!hasNative || !hasManaged)
                    continue;
                sharedVisible++;
                channelError += Mathf.Abs(nativePixels[index].r - managedPixels[index].r);
                channelError += Mathf.Abs(nativePixels[index].g - managedPixels[index].g);
                channelError += Mathf.Abs(nativePixels[index].b - managedPixels[index].b);
                channelError += Mathf.Abs(nativePixels[index].a - managedPixels[index].a);
            }

            Assert.That(nativeVisible, Is.GreaterThan(100));
            Assert.That(managedVisible, Is.GreaterThan(100));
            Assert.That(sharedVisible, Is.GreaterThan(Mathf.Min(nativeVisible, managedVisible) * 0.85f));
            double meanChannelError = channelError / (double)(sharedVisible * 4);
            Debug.Log(
                $"UGUI_TASK5_PARITY native_visible={nativeVisible};managed_visible={managedVisible};" +
                $"shared_visible={sharedVisible};mean_channel_error={meanChannelError:F3}");
            Assert.That(meanChannelError, Is.LessThan(40d));
        }

        [UnityTest]
        public IEnumerator PendingNativeResourcesReleaseAcrossDisableSwapAndCanvasDestroy()
        {
            RequireGraphics();
            yield return null;
            LottieAsset asset = LoadFixture();
            Canvas canvas = CreateCanvas(RenderMode.ScreenSpaceOverlay, null);
            var overrideMaterial = Own(new Material(Shader.Find("BabyCheese/Lottie/UI")));
            var gameObject = Own(new GameObject(
                "Native Lifecycle",
                typeof(RectTransform),
                typeof(CanvasRenderer)));
            gameObject.transform.SetParent(canvas.transform, false);
            var graphic = gameObject.AddComponent<LottieGraphic>();
            graphic.material = overrideMaterial;
            graphic.BackendPreference = LottieBackendPreference.Native;
            graphic.Asset = asset;
            LottieCanvasChunkGraphic chunk =
                graphic.GetComponentInChildren<LottieCanvasChunkGraphic>(true);
            Texture firstTexture = graphic.OutputTexture;
            Mesh firstQuad = chunk.DirectMesh;
            Material firstMaterial = chunk.material;
            Assert.That(firstMaterial, Is.Not.SameAs(overrideMaterial));

            float step = Mathf.Min(0.25f, asset.DurationSeconds * 0.25f);
            graphic.LoopMode = LottieLoopMode.Once;
            graphic.Speed = step / Time.deltaTime;
            graphic.Play();
            graphic.SendMessage("Update", SendMessageOptions.RequireReceiver);
            Assert.That(graphic.NativeEvaluationPending, Is.True);
            gameObject.SetActive(false);
            Assert.That(graphic.OutputTexture, Is.Null);
            yield return null;
            Assert.That(firstTexture == null, Is.True);
            Assert.That(firstQuad == null, Is.True);
            Assert.That(firstMaterial == null, Is.True);

            gameObject.SetActive(true);
            Assert.That(graphic.ActiveRenderPath, Is.EqualTo(RenderPath.Native));
            Texture secondTexture = graphic.OutputTexture;
            Mesh secondQuad = graphic.GetComponentInChildren<LottieCanvasChunkGraphic>(true).DirectMesh;
            graphic.Asset = null;
            yield return null;
            Assert.That(secondTexture == null, Is.True);
            Assert.That(secondQuad == null, Is.True);
            Assert.That(graphic.OutputTexture, Is.Null);

            graphic.Asset = asset;
            Assert.That(graphic.ActiveRenderPath, Is.EqualTo(RenderPath.Native));
            Texture thirdTexture = graphic.OutputTexture;
            Mesh thirdQuad = graphic.GetComponentInChildren<LottieCanvasChunkGraphic>(true).DirectMesh;
            graphic.BackendPreference = LottieBackendPreference.Managed;
            yield return null;
            Assert.That(thirdTexture == null, Is.True);
            Assert.That(thirdQuad == null, Is.True);
            Assert.That(graphic.ActiveRenderPath, Is.EqualTo(RenderPath.Mesh));
            Assert.That(graphic.VertexCount, Is.GreaterThan(0));

            graphic.BackendPreference = LottieBackendPreference.Native;
            Texture fourthTexture = graphic.OutputTexture;
            Mesh fourthQuad = graphic.GetComponentInChildren<LottieCanvasChunkGraphic>(true).DirectMesh;
            Object.Destroy(canvas.gameObject);
            yield return null;
            Assert.That(fourthTexture == null, Is.True);
            Assert.That(fourthQuad == null, Is.True);
            Assert.That(overrideMaterial, Is.Not.Null);
            Debug.Log("UGUI_TASK5_LIFECYCLE pending_disable=clean;backend_swap=clean;canvas_destroy=clean");
        }

        [UnityTest]
        public IEnumerator CanvasAndWorldReportTheSameNativeFailureBeforeManagedFallback()
        {
            RequireGraphics();
            LottieAsset source = LoadFixture();
            int maximumTextureSize = Mathf.Max(1, SystemInfo.maxTextureSize);
            var fallback = Own(ScriptableObject.CreateInstance<LottieAsset>());
            fallback.name = "UGUI Task 5 Forced Native Fallback";
            fallback.SetImportedData(
                "ugui-task5-fallback",
                fallback.name,
                source.SourceVersion,
                maximumTextureSize + 1,
                source.Height,
                source.FrameRate,
                source.InFrame,
                source.OutFrame,
                RenderPath.Native,
                source.NativeFeatures,
                source.FeatureReport,
                source.ImportDiagnostic,
                source.BakedIr.ToArray(),
                source.SourceJsonUtf8.ToArray(),
                source.Markers.ToArray(),
                source.LayerRoutes.ToArray(),
                source.InitialThemeId,
                source.Themes.ToArray(),
                source.Bindings.ToArray(),
                source.PropertyIr.ToArray(),
                source.TextPlan);
            Assert.That(fallback.IsValid, Is.True);
            string requirement = fallback.NativeFeatures != LottieFeature.None
                ? fallback.NativeFeatures.ToString()
                : fallback.Bindings.Length > 0
                    ? "runtime binding slot application"
                    : "its imported native route";
            string failure =
                $"asset '{fallback.name}' requests a {maximumTextureSize + 1}x{source.Height} " +
                $"ThorVG texture, which exceeds this device's {maximumTextureSize}-pixel texture " +
                "limit. Lower Native Render Scale in the asset importer and reimport it";
            string expected =
                $"Lottie asset '{fallback.name}' requires the native path for {requirement}, but " +
                $"{failure}. Rendering the baked mesh-able subset; parity features are skipped.";

            var worldObject = Own(new GameObject("World Native Fallback"));
            var world = worldObject.AddComponent<LottieRenderer>();
            world.BackendPreference = LottieBackendPreference.Native;
            LogAssert.Expect(LogType.Warning, expected);
            world.Asset = fallback;
            Assert.That(world.ActiveRenderPath, Is.EqualTo(RenderPath.Mesh));
            Assert.That(world.VertexCount, Is.GreaterThan(0));

            Canvas canvas = CreateCanvas(RenderMode.ScreenSpaceOverlay, null);
            LogAssert.Expect(LogType.Warning, expected);
            LottieGraphic graphic = CreateGraphic(
                canvas.transform,
                fallback,
                "Canvas Native Fallback",
                LottieBackendPreference.Native);
            Assert.That(graphic.ActiveRenderPath, Is.EqualTo(RenderPath.Mesh));
            Assert.That(graphic.VertexCount, Is.GreaterThan(0));
            Debug.Log($"UGUI_TASK5_FALLBACK reason={failure}");
            yield return null;
        }

        [UnityTest]
        public IEnumerator NativeCanvasBindingUpdatesThorVGTextureInPlace()
        {
            RequireGraphics();
            const string json =
                "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":30,\"w\":32,\"h\":32," +
                "\"slots\":{},\"layers\":[{\"ddd\":0,\"ind\":1,\"ty\":4,\"nm\":\"Bound\",\"sr\":1," +
                "\"ks\":{\"o\":{\"a\":0,\"k\":100},\"r\":{\"a\":0,\"k\":0}," +
                "\"p\":{\"a\":0,\"k\":[0,0]},\"a\":{\"a\":0,\"k\":[0,0]}," +
                "\"s\":{\"a\":0,\"k\":[100,100]}},\"ao\":0,\"shapes\":[{" +
                "\"ty\":\"rc\",\"s\":{\"a\":0,\"k\":[24,24]},\"p\":{\"a\":0,\"k\":[16,16]}," +
                "\"r\":{\"a\":0,\"k\":0}},{\"ty\":\"fl\"," +
                "\"c\":{\"a\":0,\"k\":[1,0,0,1],\"sid\":\"dynamic_color\"}," +
                "\"o\":{\"a\":0,\"k\":100},\"r\":1}],\"ip\":0,\"op\":30,\"st\":0,\"bm\":0}]}";
            LottieAsset golden = LoadFixture();
            var binding = new LottieBinding(
                "animation:$/layers/0/shapes/1/c",
                "$/layers/0/shapes/1/c",
                "dynamic_color",
                -1,
                LottieBindingValueKind.Vector4,
                new Vector4(1f, 0f, 0f, 1f),
                false,
                string.Empty,
                "test");
            var asset = Own(ScriptableObject.CreateInstance<LottieAsset>());
            asset.SetImportedData(
                "native-canvas-binding",
                "Native Canvas Binding Test",
                "5.12.1",
                32,
                32,
                30f,
                0f,
                30f,
                RenderPath.Native,
                LottieFeature.None,
                "test",
                string.Empty,
                golden.BakedIr.ToArray(),
                Encoding.UTF8.GetBytes(json),
                Array.Empty<LottieMarker>(),
                Array.Empty<LottieLayerRouteInfo>(),
                string.Empty,
                Array.Empty<LottieTheme>(),
                new[] { binding });
            Canvas canvas = CreateCanvas(RenderMode.ScreenSpaceOverlay, null);
            LottieGraphic graphic = CreateGraphic(
                canvas.transform,
                asset,
                "Native Canvas Binding",
                LottieBackendPreference.Native);
            var texture = (Texture2D)graphic.OutputTexture;
            uint redHash = TextureHash(texture);
            int initialSubmissions = graphic.MeshSubmissionCount;

            Assert.That(graphic.TrySetBinding(binding.Id, Color.blue), Is.True);
            Assert.That(graphic.OutputTexture, Is.SameAs(texture));
            Assert.That(TextureHash(texture), Is.Not.EqualTo(redHash));
            Color32 strongest = StrongestPixel(texture);
            Assert.That(strongest.b, Is.GreaterThan(240));
            Assert.That(strongest.r, Is.LessThan(15));
            Assert.That(graphic.MeshSubmissionCount, Is.EqualTo(initialSubmissions));
            Debug.Log("UGUI_TASK5_BINDING texture_identity=stable;mesh_dirty_delta=0");
            yield return null;
        }

        private LottieGraphic CreateGraphic(Transform parent, LottieAsset asset, string name)
        {
            return CreateGraphic(parent, asset, name, LottieBackendPreference.Managed);
        }

        private LottieGraphic CreateGraphic(
            Transform parent,
            LottieAsset asset,
            string name,
            LottieBackendPreference preference)
        {
            var gameObject = Own(new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer)));
            gameObject.transform.SetParent(parent, false);
            var graphic = gameObject.AddComponent<LottieGraphic>();
            graphic.rectTransform.sizeDelta = new Vector2(320f, 180f);
            graphic.BackendPreference = preference;
            graphic.Asset = asset;
            graphic.Pause();
            return graphic;
        }

        private Color32[] Capture(Camera camera, RenderTexture target, string path)
        {
            camera.Render();
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            var capture = Own(new Texture2D(target.width, target.height, TextureFormat.RGBA32, false));
            capture.ReadPixels(new Rect(0f, 0f, target.width, target.height), 0, 0);
            capture.Apply();
            RenderTexture.active = previous;
            File.WriteAllBytes(path, capture.EncodeToPNG());
            return capture.GetPixels32();
        }

        private Canvas CreateCanvas(RenderMode mode, Camera camera)
        {
            var gameObject = Own(new GameObject($"Canvas {mode}", typeof(Canvas)));
            var canvas = gameObject.GetComponent<Canvas>();
            canvas.renderMode = mode;
            canvas.worldCamera = camera;
            if (mode == RenderMode.WorldSpace)
                canvas.GetComponent<RectTransform>().sizeDelta = new Vector2(640f, 360f);
            return canvas;
        }

        private Camera CreateCamera()
        {
            var gameObject = Own(new GameObject("UGUI Camera", typeof(Camera)));
            var camera = gameObject.GetComponent<Camera>();
            camera.enabled = false;
            camera.orthographic = true;
            camera.orthographicSize = 180f;
            camera.transform.position = new Vector3(0f, 0f, -10f);
            return camera;
        }

        private static LottieAsset LoadFixture()
        {
            AssetDatabase.ImportAsset(
                FixturePath,
                ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            LottieAsset asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(FixturePath);
            Assert.That(asset, Is.Not.Null);
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            return asset;
        }

        private static LottieAsset ImportColorFixture(bool gradient)
        {
            string path = gradient ? GradientColorFixturePath : SolidColorFixturePath;
            string paint = gradient
                ? "\"ty\":\"gf\",\"o\":{\"a\":0,\"k\":100},\"r\":1,\"t\":1," +
                  "\"s\":{\"a\":0,\"k\":[0,32]},\"e\":{\"a\":0,\"k\":[128,32]}," +
                  "\"g\":{\"p\":4,\"k\":{\"a\":0,\"k\":[" +
                  "0,0.1,0.7,1,0.49,0.1,0.7,1,0.51,0.8,0.2,0.4,1,0.8,0.2,0.4]}}"
                : "\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[0.1,0.7,1,1]}," +
                  "\"o\":{\"a\":0,\"k\":100},\"r\":1";
            string json =
                "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":2,\"w\":64,\"h\":64," +
                "\"layers\":[{\"ty\":4,\"ind\":1,\"ip\":0,\"op\":2," +
                "\"ks\":{\"a\":{\"a\":0,\"k\":[0,0]},\"p\":{\"a\":0,\"k\":[0,0]}," +
                "\"s\":{\"a\":0,\"k\":[100,100]},\"r\":{\"a\":0,\"k\":0}," +
                "\"o\":{\"a\":0,\"k\":100}},\"shapes\":[{" +
                "\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[32,32]}," +
                "\"s\":{\"a\":0,\"k\":[56,40]},\"r\":{\"a\":0,\"k\":0}},{" + paint + "}]}]}";
            File.WriteAllBytes(path, Encoding.UTF8.GetBytes(json));
            AssetDatabase.ImportAsset(path,
                ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            LottieAsset asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(path);
            Assert.That(asset, Is.Not.Null);
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            return asset;
        }

        private static LottieAsset ImportGradientFixture()
        {
            const string json =
                "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":2,\"w\":64,\"h\":64," +
                "\"layers\":[{\"ty\":4,\"ind\":1,\"ip\":0,\"op\":2," +
                "\"ks\":{\"a\":{\"a\":0,\"k\":[0,0]},\"p\":{\"a\":0,\"k\":[0,0]}," +
                "\"s\":{\"a\":0,\"k\":[100,100]},\"r\":{\"a\":0,\"k\":0}," +
                "\"o\":{\"a\":0,\"k\":100}},\"shapes\":[{" +
                "\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[32,32]}," +
                "\"s\":{\"a\":0,\"k\":[56,40]},\"r\":{\"a\":0,\"k\":0}},{" +
                "\"ty\":\"gf\",\"o\":{\"a\":0,\"k\":100},\"r\":1,\"t\":1," +
                "\"s\":{\"a\":0,\"k\":[4,32]},\"e\":{\"a\":0,\"k\":[60,32]}," +
                "\"g\":{\"p\":4,\"k\":{\"a\":0,\"k\":[" +
                "0,1,0,0,0.49,1,0,0,0.51,0,0,1,1,0,0,1]}}}]}]}";
            File.WriteAllBytes(GradientFixturePath, Encoding.UTF8.GetBytes(json));
            AssetDatabase.ImportAsset(
                GradientFixturePath,
                ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            LottieAsset asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(GradientFixturePath);
            Assert.That(asset, Is.Not.Null);
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            return asset;
        }

        private static LottieAsset ImportCacheFixture()
        {
            const string json =
                "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":48,\"w\":64,\"h\":64," +
                "\"layers\":[{\"ty\":4,\"ind\":1,\"ip\":0,\"op\":48,\"st\":0," +
                "\"ks\":{\"a\":{\"a\":0,\"k\":[0,0]},\"p\":{\"a\":0,\"k\":[0,0]}," +
                "\"s\":{\"a\":0,\"k\":[100,100]},\"r\":{\"a\":0,\"k\":0}," +
                "\"o\":{\"a\":0,\"k\":100}},\"shapes\":[{" +
                "\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[32,32]},\"s\":{\"a\":1,\"k\":[" +
                "{\"t\":0,\"s\":[16,16],\"e\":[48,48]}," +
                "{\"t\":47,\"s\":[48,48]}]},\"r\":{\"a\":0,\"k\":0}},{" +
                "\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,0,0,1]}," +
                "\"o\":{\"a\":0,\"k\":100},\"r\":1}]}]}";
            File.WriteAllBytes(CacheFixturePath, Encoding.UTF8.GetBytes(json));
            AssetDatabase.ImportAsset(
                CacheFixturePath,
                ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            LottieAsset asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(CacheFixturePath);
            Assert.That(asset, Is.Not.Null);
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            return asset;
        }

        private static void RequireGraphics()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("UGUI rendering requires a graphics device.");
        }

        private static int CountVisiblePixels(Color32[] pixels)
        {
            var visible = 0;
            for (var index = 0; index < pixels.Length; index++)
                visible += pixels[index].a > 8 ? 1 : 0;
            return visible;
        }

        private static void AssertVisibleBounds(
            Color32[] pixels,
            int width,
            int height,
            out int minimumX,
            out int maximumX,
            out int minimumY,
            out int maximumY)
        {
            minimumX = width;
            maximumX = -1;
            minimumY = height;
            maximumY = -1;
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    if (pixels[y * width + x].a <= 8)
                        continue;
                    minimumX = Mathf.Min(minimumX, x);
                    maximumX = Mathf.Max(maximumX, x);
                    minimumY = Mathf.Min(minimumY, y);
                    maximumY = Mathf.Max(maximumY, y);
                }
            }
            Assert.That(maximumX, Is.GreaterThanOrEqualTo(minimumX));
            Assert.That(maximumY, Is.GreaterThanOrEqualTo(minimumY));
        }

        private static uint TextureHash(Texture2D texture)
        {
            Color32[] pixels = texture.GetPixels32();
            var hash = 2166136261u;
            for (var index = 0; index < pixels.Length; index++)
            {
                hash = (hash ^ pixels[index].r) * 16777619u;
                hash = (hash ^ pixels[index].g) * 16777619u;
                hash = (hash ^ pixels[index].b) * 16777619u;
                hash = (hash ^ pixels[index].a) * 16777619u;
            }
            return hash;
        }

        private static uint MeshContentHash(Mesh mesh)
        {
            Vector3[] positions = mesh.vertices;
            Color32[] colors = mesh.colors32;
            int[] meshIndices = mesh.GetIndices(0);
            var hash = 2166136261u;
            for (var index = 0; index < positions.Length; index++)
            {
                hash = (hash ^ (uint)positions[index].GetHashCode()) * 16777619u;
                if (index < colors.Length)
                {
                    hash = (hash ^ colors[index].r) * 16777619u;
                    hash = (hash ^ colors[index].g) * 16777619u;
                    hash = (hash ^ colors[index].b) * 16777619u;
                    hash = (hash ^ colors[index].a) * 16777619u;
                }
            }
            for (var index = 0; index < meshIndices.Length; index++)
                hash = (hash ^ (uint)meshIndices[index]) * 16777619u;
            return hash;
        }

        private static Color32 StrongestPixel(Texture2D texture)
        {
            Color32[] pixels = texture.GetPixels32();
            Color32 strongest = default;
            var strength = -1;
            for (var index = 0; index < pixels.Length; index++)
            {
                int candidate = pixels[index].r + pixels[index].g + pixels[index].b;
                if (candidate <= strength)
                    continue;
                strength = candidate;
                strongest = pixels[index];
            }
            return strongest;
        }

        private GameObject Own(GameObject value)
        {
            owned.Add(value);
            return value;
        }

        private T Own<T>(T value) where T : Object
        {
            owned.Add(value);
            return value;
        }
    }
}
#endif
