#if UNITY_EDITOR_OSX
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using BabyCheese.Lottie.UGUI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace BabyCheese.Lottie.Tests
{
    public sealed class LottieGraphicPlayModeTests
    {
        private const string FixturePath = "Assets/TestLottie/Juggling ball.lottie";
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
                Assert.That(chunks[0].color, Is.EqualTo(graphic.color));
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
            LottieAsset asset = LoadFixture();
            Canvas canvas = CreateCanvas(RenderMode.ScreenSpaceOverlay, null);
            LottieGraphic graphic = CreateGraphic(canvas.transform, asset, "Allocation");
            graphic.Pause();

            for (var frame = 0; frame < asset.BakedFrameCount; frame++)
                graphic.SeekSeconds(frame / asset.FrameRate);
            graphic.SeekSeconds(0f);
            int beforeUnchanged = graphic.MeshSubmissionCount;
            for (var index = 0; index < 16; index++)
                graphic.SeekSeconds(0f);
            Assert.That(graphic.MeshSubmissionCount, Is.EqualTo(beforeUnchanged));
            int unchangedSubmissions = graphic.MeshSubmissionCount - beforeUnchanged;

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (var loop = 0; loop < 2; loop++)
            {
                for (var frame = 0; frame < asset.BakedFrameCount; frame++)
                    graphic.SeekSeconds(frame / asset.FrameRate);
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.That(allocated, Is.Zero, "Warmed two-loop Canvas playback allocated managed memory.");
            Debug.Log(
                $"UGUI_TASK4_ALLOC warmed_two_loop_gc={allocated};" +
                $"frames_per_loop={asset.BakedFrameCount};" +
                $"unchanged_mesh_submissions={unchangedSubmissions}");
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

            Canvas.ForceUpdateCanvases();
            yield return null;
            int siblingSubmissions = graphics[1].MeshSubmissionCount;
            graphics[0].SeekSeconds(1f / asset.FrameRate);
            Canvas.ForceUpdateCanvases();
            yield return null;
            Assert.That(graphics[1].MeshSubmissionCount, Is.EqualTo(siblingSubmissions));
            Debug.Log(
                $"UGUI_TASK4_BATCHES instances={instanceCount};batches={UnityStats.batches};" +
                $"setpasses={UnityStats.setPassCalls};shared_mesh=1;shared_material=1;" +
                $"sibling_dirty_delta={graphics[1].MeshSubmissionCount - siblingSubmissions}");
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
            for (var index = 0; index < 20; index++)
            {
                Canvas.ForceUpdateCanvases();
                Assert.That(chunk.materialForRendering, Is.SameAs(first));
            }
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

        private LottieGraphic CreateGraphic(Transform parent, LottieAsset asset, string name)
        {
            var gameObject = Own(new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer)));
            gameObject.transform.SetParent(parent, false);
            var graphic = gameObject.AddComponent<LottieGraphic>();
            graphic.rectTransform.sizeDelta = new Vector2(320f, 180f);
            graphic.BackendPreference = LottieBackendPreference.Managed;
            graphic.Asset = asset;
            graphic.Pause();
            return graphic;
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

        private static void RequireGraphics()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("UGUI rendering requires a graphics device.");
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
