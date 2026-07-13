#if UNITY_EDITOR_OSX
using System;
using System.Collections;
using System.IO;
using System.Text;
using NUnit.Framework;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BabyCheese.Lottie.Tests
{
    public sealed class LottieVisualParityTests
    {
        private const string GoldenPath = "Assets/TestLottie/Juggling ball.lottie";
        private const string RenderDrivenPath = "Assets/__BabyCheeseRenderDrivenVisual.json";
        private const int TestLayer = 30;

        [UnityTest]
        public IEnumerator GoldenManagedFramesMatchThorVGReferenceEnvelope()
        {
            AssetDatabase.ImportAsset(
                GoldenPath,
                ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            LottieAsset asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(GoldenPath);
            Assert.That(asset, Is.Not.Null);
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);

            var renderObject = new GameObject("Lottie Visual Parity Subject");
            renderObject.SetActive(false);
            renderObject.layer = TestLayer;
            var renderer = renderObject.AddComponent<LottieRenderer>();
            renderer.Asset = asset;
            renderer.BackendPreference = LottieBackendPreference.Managed;

            var cameraObject = new GameObject("Lottie Visual Parity Camera");
            cameraObject.layer = TestLayer;
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            camera.cullingMask = 1 << TestLayer;
            camera.orthographic = true;
            camera.orthographicSize = asset.Height / 200f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 20f;
            camera.transform.position = new Vector3(0f, 0f, -10f);
            camera.enabled = false;

            var target = new RenderTexture(
                asset.Width,
                asset.Height,
                24,
                RenderTextureFormat.ARGB32,
                RenderTextureReadWrite.Linear)
            {
                name = "Lottie Visual Parity Target",
                antiAliasing = 1,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            target.Create();
            camera.targetTexture = target;
            renderObject.SetActive(true);
            yield return null;

            try
            {
                float[] normalizedTimes = { 0f, 0.33333334f, 0.6666667f };
                for (var index = 0; index < normalizedTimes.Length; index++)
                {
                    float time = normalizedTimes[index] * asset.DurationSeconds;

                    renderer.BackendPreference = LottieBackendPreference.Managed;
                    renderer.SeekSeconds(time);
                    Assert.That(renderer.ActiveRenderPath, Is.EqualTo(RenderPath.Mesh));
                    Color32[] managed = Capture(camera, target);

                    renderer.BackendPreference = LottieBackendPreference.Native;
                    renderer.SeekSeconds(time);
                    Assert.That(renderer.ActiveRenderPath, Is.EqualTo(RenderPath.Native));
                    Assert.That(renderer.OutputTexture, Is.Not.Null);
                    Color32[] reference = Capture(camera, target);

                    VisualMetrics metrics = Compare(managed, reference);
                    Debug.Log(
                        $"Lottie visual parity frame {normalizedTimes[index]:0.###}: " +
                        $"alpha IoU {metrics.AlphaIntersectionOverUnion:0.0000}, " +
                        $"alpha MAE {metrics.AlphaMeanAbsoluteError:0.0000}, " +
                        $"premultiplied RGB MAE {metrics.PremultipliedRgbMeanAbsoluteError:0.0000}.");
                    Assert.That(
                        metrics.ReferenceVisiblePixels,
                        Is.GreaterThan(0),
                        "ThorVG reference frame was blank.");
                    Assert.That(
                        metrics.ManagedVisiblePixels,
                        Is.GreaterThan(0),
                        "Managed reference frame was blank.");
                    Assert.That(
                        metrics.AlphaIntersectionOverUnion,
                        Is.GreaterThan(0.9f),
                        "Managed and ThorVG silhouettes diverged beyond the accepted rasterization envelope.");
                    Assert.That(
                        metrics.AlphaMeanAbsoluteError,
                        Is.LessThan(0.02f),
                        "Managed and ThorVG alpha coverage diverged beyond the accepted rasterization envelope.");
                    Assert.That(
                        metrics.PremultipliedRgbMeanAbsoluteError,
                        Is.LessThan(0.05f),
                        "Managed and ThorVG color output diverged beyond the accepted rasterization envelope.");
                }
            }
            finally
            {
                camera.targetTexture = null;
                target.Release();
                Object.Destroy(target);
                Object.Destroy(cameraObject);
                Object.Destroy(renderObject);
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator ManagedLpirDrivesSubframeTransformOpacityAndBoundColorPixelsWithZeroGc()
        {
            File.WriteAllBytes(RenderDrivenPath, Encoding.UTF8.GetBytes(RenderDrivenJson()));
            AssetDatabase.ImportAsset(
                RenderDrivenPath,
                ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            LottieAsset asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(RenderDrivenPath);
            Assert.That(asset, Is.Not.Null);
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            Assert.That(asset.Bindings.Length, Is.EqualTo(1));

            var renderObject = new GameObject("Lottie Render-driven Visual Subject");
            renderObject.SetActive(false);
            renderObject.layer = TestLayer;
            var renderer = renderObject.AddComponent<LottieRenderer>();
            renderer.BackendPreference = LottieBackendPreference.Managed;
            renderer.Asset = asset;

            var cameraObject = new GameObject("Lottie Render-driven Visual Camera");
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            camera.cullingMask = 1 << TestLayer;
            camera.orthographic = true;
            camera.orthographicSize = asset.Height / 200f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 20f;
            camera.transform.position = new Vector3(0f, 0f, -10f);
            camera.enabled = false;

            var target = new RenderTexture(
                64,
                64,
                24,
                RenderTextureFormat.ARGB32,
                RenderTextureReadWrite.Linear)
            {
                name = "Lottie Render-driven Visual Target",
                antiAliasing = 1,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            target.Create();
            camera.targetTexture = target;
            renderObject.SetActive(true);
            yield return null;

            try
            {
                renderer.SeekFrame(10f);
                Color32[] baseline = Capture(camera, target);
                PixelSummary baselineSummary = Summarize(baseline, target.width);
                Assert.That(baselineSummary.VisiblePixels, Is.GreaterThan(0));
                Assert.That(baselineSummary.Strongest.r, Is.GreaterThan(240));
                Assert.That(baselineSummary.Strongest.b, Is.LessThan(10));

                renderer.SeekFrame(10.5f);
                Assert.That(renderer.TrySetBinding(asset.Bindings[0].Id, Color.blue), Is.True);
                Color32[] driven = Capture(camera, target);
                PixelSummary drivenSummary = Summarize(driven, target.width);
                Assert.That(drivenSummary.VisiblePixels, Is.GreaterThan(0));
                Assert.That(
                    drivenSummary.CenterX,
                    Is.GreaterThan(baselineSummary.CenterX + 7f),
                    "The exact subframe LPIR position did not move rendered pixels.");
                Assert.That(drivenSummary.Strongest.r, Is.LessThan(10));
                Assert.That(drivenSummary.Strongest.b, Is.InRange(180, 200));
                Assert.That(
                    drivenSummary.Strongest.a,
                    Is.InRange(185, 195),
                    "The exact subframe LPIR opacity did not fade rendered pixels.");

                renderer.SeekFrame(10.25f);
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (var iteration = 0; iteration < 64; iteration++)
                    renderer.SeekFrame(10f + (iteration & 1) * 0.75f);
                Assert.That(
                    GC.GetAllocatedBytesForCurrentThread() - before,
                    Is.Zero,
                    "The graphics-enabled LPIR-driven steady-state path allocated managed memory.");
            }
            finally
            {
                camera.targetTexture = null;
                target.Release();
                Object.Destroy(target);
                Object.Destroy(cameraObject);
                Object.Destroy(renderObject);
                AssetDatabase.DeleteAsset(RenderDrivenPath);
            }

            yield return null;
        }

        private static Color32[] Capture(Camera camera, RenderTexture target)
        {
            RenderTexture previous = RenderTexture.active;
            var capture = new Texture2D(
                target.width,
                target.height,
                TextureFormat.RGBA32,
                false,
                true);
            try
            {
                camera.Render();
                RenderTexture.active = target;
                capture.ReadPixels(new Rect(0f, 0f, target.width, target.height), 0, 0, false);
                capture.Apply(false, false);
                NativeArray<Color32> pixels = capture.GetRawTextureData<Color32>();
                var copy = new Color32[pixels.Length];
                pixels.CopyTo(copy);
                return copy;
            }
            finally
            {
                RenderTexture.active = previous;
                Object.Destroy(capture);
            }
        }

        private static VisualMetrics Compare(Color32[] managed, Color32[] reference)
        {
            Assert.That(managed.Length, Is.EqualTo(reference.Length));
            long intersection = 0;
            long union = 0;
            long managedVisible = 0;
            long referenceVisible = 0;
            double alphaError = 0d;
            double premultipliedColorError = 0d;
            for (var index = 0; index < managed.Length; index++)
            {
                Color32 left = managed[index];
                Color32 right = reference[index];
                bool leftVisible = left.a >= 8;
                bool rightVisible = right.a >= 8;
                if (leftVisible)
                    managedVisible++;
                if (rightVisible)
                    referenceVisible++;
                if (leftVisible && rightVisible)
                    intersection++;
                if (leftVisible || rightVisible)
                    union++;

                alphaError += System.Math.Abs(left.a - right.a) / 255d;
                premultipliedColorError += PremultipliedError(left.r, left.a, right.r, right.a);
                premultipliedColorError += PremultipliedError(left.g, left.a, right.g, right.a);
                premultipliedColorError += PremultipliedError(left.b, left.a, right.b, right.a);
            }

            double count = managed.Length;
            return new VisualMetrics(
                managedVisible,
                referenceVisible,
                union > 0 ? (float)(intersection / (double)union) : 1f,
                (float)(alphaError / count),
                (float)(premultipliedColorError / (count * 3d)));
        }

        private static PixelSummary Summarize(Color32[] pixels, int width)
        {
            long visiblePixels = 0;
            double weightedX = 0d;
            double alphaWeight = 0d;
            var strongest = default(Color32);
            for (var index = 0; index < pixels.Length; index++)
            {
                Color32 pixel = pixels[index];
                if (pixel.a >= 8)
                    visiblePixels++;
                weightedX += index % width * pixel.a;
                alphaWeight += pixel.a;
                if (pixel.a > strongest.a)
                    strongest = pixel;
            }
            return new PixelSummary(
                visiblePixels,
                alphaWeight > 0d ? (float)(weightedX / alphaWeight) : 0f,
                strongest);
        }

        private static string RenderDrivenJson()
        {
            return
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
        }

        private static double PremultipliedError(byte left, byte leftAlpha, byte right, byte rightAlpha)
        {
            double leftPremultiplied = left * leftAlpha / 65025d;
            double rightPremultiplied = right * rightAlpha / 65025d;
            return System.Math.Abs(leftPremultiplied - rightPremultiplied);
        }

        private readonly struct VisualMetrics
        {
            internal readonly long ManagedVisiblePixels;
            internal readonly long ReferenceVisiblePixels;
            internal readonly float AlphaIntersectionOverUnion;
            internal readonly float AlphaMeanAbsoluteError;
            internal readonly float PremultipliedRgbMeanAbsoluteError;

            internal VisualMetrics(
                long managedVisiblePixels,
                long referenceVisiblePixels,
                float alphaIntersectionOverUnion,
                float alphaMeanAbsoluteError,
                float premultipliedRgbMeanAbsoluteError)
            {
                ManagedVisiblePixels = managedVisiblePixels;
                ReferenceVisiblePixels = referenceVisiblePixels;
                AlphaIntersectionOverUnion = alphaIntersectionOverUnion;
                AlphaMeanAbsoluteError = alphaMeanAbsoluteError;
                PremultipliedRgbMeanAbsoluteError = premultipliedRgbMeanAbsoluteError;
            }
        }

        private readonly struct PixelSummary
        {
            internal readonly long VisiblePixels;
            internal readonly float CenterX;
            internal readonly Color32 Strongest;

            internal PixelSummary(long visiblePixels, float centerX, Color32 strongest)
            {
                VisiblePixels = visiblePixels;
                CenterX = centerX;
                Strongest = strongest;
            }
        }
    }
}
#endif
