#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BabyCheese.Lottie.Editor;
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
    public sealed class LottieElementGeometryTests
    {
        private const int Size = 128;
        private readonly List<Object> owned = new List<Object>();
        private string testFolder;
        private RenderPipelineAsset previousPipeline;
        private RenderPipelineAsset previousQualityPipeline;
        private UIDocument document;
        private RenderTexture target;

        [SetUp]
        public void SetUp()
        {
            previousPipeline = GraphicsSettings.defaultRenderPipeline;
            previousQualityPipeline = QualitySettings.renderPipeline;
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("UI Toolkit geometry pixel tests require a graphics device.");

            string folderName = "__LottieToolkitGeometry_" + Guid.NewGuid().ToString("N");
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
            target = Own(new RenderTexture(descriptor) { name = "Lottie Toolkit geometry pixels" });
            Assert.That(target.Create(), Is.True);
            var settings = Own(ScriptableObject.CreateInstance<PanelSettings>());
            settings.targetTexture = target;
            settings.scaleMode = PanelScaleMode.ConstantPixelSize;
            settings.scale = 1f;
            settings.clearColor = true;
            settings.colorClearValue = Color.clear;
            var host = Own(new GameObject("Lottie Toolkit geometry document"));
            document = host.AddComponent<UIDocument>();
            document.panelSettings = settings;
            document.rootVisualElement.style.width = Size;
            document.rootVisualElement.style.height = Size;
        }

        [TearDown]
        public void TearDown()
        {
            // Detach players before destroying their assets and shared geometry arenas.
            if (document != null)
                document.rootVisualElement.Clear();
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
        public IEnumerator MoreThan65535VerticesPreserveLateGeometryAndPainterOrder()
        {
            const int backgroundQuads = Size * Size;
            const int quadCount = backgroundQuads + 3;
            var vertices = new Vector3[quadCount * 4];
            var colors = new Color32[vertices.Length];
            var indices = new int[quadCount * 6];
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                    WriteQuad(y * Size + x, x, y, x + 1, y + 1, Color.red,
                        vertices, colors, indices);
            }
            // All three overlays occur after the ushort vertex boundary. Their order is
            // blue, green, yellow; sorting paints or reversing chunks changes these pixels.
            WriteQuad(backgroundQuads, 24, 24, 104, 104, Color.blue, vertices, colors, indices);
            WriteQuad(backgroundQuads + 1, 48, 48, 80, 80, Color.green, vertices, colors, indices);
            WriteQuad(backgroundQuads + 2, 112, 4, 124, 16, Color.yellow, vertices, colors, indices);
            var frame = new LottieBakedMeshFrame(vertices, colors, indices,
                new Bounds(Vector3.zero, new Vector3(Size / 100f, Size / 100f, 0f)));
            var asset = Own(ScriptableObject.CreateInstance<LottieAsset>());
            asset.SetImportedData("large-toolkit-geometry", "Large Toolkit geometry", "5.12.1",
                Size, Size, 30f, 0f, 1f, RenderPath.Mesh, LottieFeature.None,
                "Deterministic large geometry fixture", string.Empty,
                LottieBakedIrWriter.Write(new[] { frame }),
                Encoding.UTF8.GetBytes("{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":1,\"w\":128,\"h\":128,\"layers\":[]}"),
                Array.Empty<LottieMarker>(), Array.Empty<LottieLayerRouteInfo>());
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            LottieElement element = Attach(asset);
            yield return Frames(5);

            Assert.That(element.VertexCount, Is.GreaterThan(ushort.MaxValue));
            Color[] pixels = Capture();
            AssertColor(Pixel(pixels, 8, 8), Color.red, "early source vertices");
            AssertColor(Pixel(pixels, 120, 120), Color.red, "late background vertices");
            AssertColor(Pixel(pixels, 32, 64), Color.blue, "first overlay after the index boundary");
            AssertColor(Pixel(pixels, 64, 64), Color.green, "last opaque paint at the overlap");
            AssertColor(Pixel(pixels, 118, 10), Color.yellow, "final source vertices");
            Assert.That(element.ActiveRenderPath, Is.EqualTo(RenderPath.Mesh));
            Assert.That(element.OutputTexture, Is.Null);
        }

        [UnityTest]
        public IEnumerator RenderDrivenSubframeMovesAndFadesBoundColorWithoutBakedFrameSnapping()
        {
            LottieAsset asset = ImportFixture(RenderDrivenJson());
            Assert.That(asset.Bindings.Length, Is.EqualTo(1));
            LottieElement element = Attach(asset);
            element.SeekFrame(10f);
            yield return Frames(4);
            Color[] baseline = Capture();
            AssertColor(Pixel(baseline, 48, 64), Color.red, "initial rectangle");
            Assert.That(Pixel(baseline, 100, 64).a, Is.LessThan(0.02f));

            element.SeekFrame(10.5f);
            Assert.That(element.TrySetBinding(asset.Bindings[0].Id, Color.blue), Is.True);
            yield return Frames(4);
            Color[] subframe = Capture();
            Assert.That(Pixel(subframe, 48, 64).a, Is.LessThan(0.02f),
                "The subframe transform must remove pixels from the previous position.");
            foreach (int x in new[] { 70, 100 })
            {
                Color pixel = Pixel(subframe, x, 64);
                Assert.That(pixel.a, Is.EqualTo(0.75f).Within(0.06f),
                    "Subframe opacity must remain between the two integer-frame values.");
                Assert.That(pixel.r, Is.LessThan(0.03f));
                Assert.That(pixel.b, Is.GreaterThan(0.65f));
            }
            Assert.That(element.ActiveRenderPath, Is.EqualTo(RenderPath.Mesh));
            Assert.That(element.OutputTexture, Is.Null);
        }

        [UnityTest]
        public IEnumerator RuntimePathMorphRendersPixelsDistinctFromBothAdjacentBakedFrames()
        {
            LottieAsset asset = ImportFixture(PathMorphJson());
            LottieElement element = Attach(asset);
            element.SeekFrame(10f);
            yield return Frames(4);
            Color[] first = Capture();
            Assert.That(Pixel(first, 29, 36).a, Is.LessThan(0.02f));
            AssertColor(Pixel(first, 36, 92), Color.red, "initial lower-left path edge");

            element.SeekFrame(10.5f);
            yield return Frames(4);
            Color[] halfway = Capture();
            AssertColor(Pixel(halfway, 29, 36), Color.red,
                "The interpolated upper edge must extend beyond the first baked frame.");
            AssertColor(Pixel(halfway, 36, 92), Color.red,
                "The interpolated lower edge must not snap to the second baked frame.");

            element.SeekFrame(11f);
            yield return Frames(4);
            Color[] second = Capture();
            AssertColor(Pixel(second, 29, 36), Color.red, "final upper path edge");
            Assert.That(Pixel(second, 36, 92).a, Is.LessThan(0.02f));
            Assert.That(element.ActiveRenderPath, Is.EqualTo(RenderPath.Mesh));
            Assert.That(element.OutputTexture, Is.Null);
        }

        private LottieElement Attach(LottieAsset asset)
        {
            var element = new LottieElement
            {
                PlayOnEnable = false,
                BackendPreference = LottieBackendPreference.Managed,
                Asset = asset
            };
            element.style.width = Size;
            element.style.height = Size;
            element.style.flexShrink = 0;
            document.rootVisualElement.Add(element);
            return element;
        }

        private LottieAsset ImportFixture(string json)
        {
            string path = testFolder + "/animation.json";
            File.WriteAllText(path, json);
            AssetDatabase.ImportAsset(path,
                ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            var asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(path);
            Assert.That(asset, Is.Not.Null);
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            return asset;
        }

        private static void WriteQuad(int quad, float left, float top, float right, float bottom,
            Color color, Vector3[] vertices, Color32[] colors, int[] indices)
        {
            int vertex = quad * 4;
            vertices[vertex] = new Vector3((left - Size * 0.5f) / 100f, (Size * 0.5f - top) / 100f, 0f);
            vertices[vertex + 1] = new Vector3((right - Size * 0.5f) / 100f, (Size * 0.5f - top) / 100f, 0f);
            vertices[vertex + 2] = new Vector3((right - Size * 0.5f) / 100f, (Size * 0.5f - bottom) / 100f, 0f);
            vertices[vertex + 3] = new Vector3((left - Size * 0.5f) / 100f, (Size * 0.5f - bottom) / 100f, 0f);
            for (int i = 0; i < 4; i++)
                colors[vertex + i] = color;
            int index = quad * 6;
            indices[index] = vertex;
            indices[index + 1] = vertex + 1;
            indices[index + 2] = vertex + 2;
            indices[index + 3] = vertex;
            indices[index + 4] = vertex + 2;
            indices[index + 5] = vertex + 3;
        }

        private static IEnumerator Frames(int count)
        {
            for (int i = 0; i < count; i++)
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

        private static void AssertColor(Color actual, Color expected, string context)
        {
            Assert.That(actual.r, Is.EqualTo(expected.r).Within(0.06f), context + " red");
            Assert.That(actual.g, Is.EqualTo(expected.g).Within(0.06f), context + " green");
            Assert.That(actual.b, Is.EqualTo(expected.b).Within(0.06f), context + " blue");
            Assert.That(actual.a, Is.EqualTo(expected.a).Within(0.06f), context + " alpha");
        }

        private T Own<T>(T value) where T : Object
        {
            owned.Add(value);
            return value;
        }

        // The same authored cases used by the world renderer's LPIR and runtime-morph tests.
        private static string RenderDrivenJson() =>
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
            "\"shapes\":[{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[16,16]}," +
            "\"s\":{\"a\":0,\"k\":[12,12]},\"r\":{\"a\":0,\"k\":0}}," +
            "{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,0,0,1]," +
            "\"x\":\"data.color\"},\"o\":{\"a\":0,\"k\":100},\"r\":1}]}]}";

        private static string PathMorphJson()
        {
            const string first = "{\"v\":[[8,8],[24,8],[24,24],[8,24]]," +
                "\"i\":[[0,0],[0,0],[0,0],[0,0]],\"o\":[[0,0],[0,0],[0,0],[0,0]],\"c\":true}";
            const string second = "{\"v\":[[6,8],[26,8],[22,24],[10,24]]," +
                "\"i\":[[0,0],[0,0],[0,0],[0,0]],\"o\":[[0,0],[0,0],[0,0],[0,0]],\"c\":true}";
            return "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":10,\"op\":12,\"w\":32,\"h\":32," +
                "\"layers\":[{\"ty\":4,\"ind\":1,\"ip\":10,\"op\":12,\"st\":0," +
                "\"ks\":{\"a\":{\"a\":0,\"k\":[0,0]},\"p\":{\"a\":0,\"k\":[0,0]}," +
                "\"s\":{\"a\":0,\"k\":[100,100]},\"r\":{\"a\":0,\"k\":0},\"o\":{\"a\":0,\"k\":100}}," +
                "\"shapes\":[{\"ty\":\"sh\",\"ks\":{\"a\":1,\"k\":[" +
                "{\"t\":10,\"s\":[" + first + "],\"e\":[" + second + "]," +
                "\"o\":{\"x\":[0.333333],\"y\":[0.333333]},\"i\":{\"x\":[0.666667],\"y\":[0.666667]}}," +
                "{\"t\":11,\"s\":[" + second + "]}]}}," +
                "{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,0,0,1]},\"o\":{\"a\":0,\"k\":100},\"r\":1}]}]}";
        }
    }
}
#endif
