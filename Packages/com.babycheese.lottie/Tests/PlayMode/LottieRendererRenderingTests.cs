#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BabyCheese.Lottie.Tests
{
    public sealed class LottieRendererRenderingTests
    {
        private const string LightingAssetPath = "Assets/__BabyCheeseRendererLighting.json";
        private const string MsaaAssetPath = "Assets/__BabyCheeseRendererMsaa.json";
        private const int TestLayer = 30;

        [UnityTest]
        public IEnumerator LitModePreservesCoverageAndLightsBothVisibleFaces()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Lit pixel verification requires a graphics device.");
            LottieAsset asset = ImportFixture(LightingAssetPath);
            Light[] existingLights = Object.FindObjectsByType<Light>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            var existingLightStates = new bool[existingLights.Length];
            for (var index = 0; index < existingLights.Length; index++)
            {
                existingLightStates[index] = existingLights[index].enabled;
                existingLights[index].enabled = false;
            }
            var renderObject = new GameObject("Lottie lit subject");
            renderObject.SetActive(false);
            renderObject.layer = TestLayer;
            var renderer = renderObject.AddComponent<LottieRenderer>();
            renderer.PlayOnEnable = false;
            renderer.BackendPreference = LottieBackendPreference.Managed;
            renderer.Asset = asset;

            var cameraObject = new GameObject("Lottie lit camera");
            var camera = cameraObject.AddComponent<Camera>();
            ConfigureCamera(camera, asset);
            var lightObject = new GameObject("Lottie main light");
            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = Color.white;
            light.intensity = 1f;
            light.shadows = LightShadows.None;
            light.transform.rotation = Quaternion.identity;

            var target = CreateTarget(asset, 1, "Lottie lighting target");
            camera.targetTexture = target;
            AmbientMode previousAmbientMode = RenderSettings.ambientMode;
            Color previousAmbientLight = RenderSettings.ambientLight;
            float previousAmbientIntensity = RenderSettings.ambientIntensity;
            Light previousSun = RenderSettings.sun;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = Color.black;
            RenderSettings.ambientIntensity = 0f;
            RenderSettings.sun = light;
            DynamicGI.UpdateEnvironment();
            renderObject.SetActive(true);
            yield return null;

            try
            {
                renderer.SeekSeconds(0f);
                renderer.LightingMode = LottieLightingMode.Unlit;
                PixelSummary unlit = Capture(camera, target);

                renderer.LightingMode = LottieLightingMode.Lit;
                PixelSummary litFront = Capture(camera, target);

                renderObject.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
                PixelSummary litBack = Capture(camera, target);

                renderObject.transform.rotation = Quaternion.identity;
                light.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
                PixelSummary litOpposite = Capture(camera, target);

                Assert.That(unlit.VisiblePixels, Is.GreaterThan(0));
                Assert.That(litFront.AlphaSum, Is.EqualTo(unlit.AlphaSum));
                Assert.That(litBack.AlphaSum, Is.EqualTo(unlit.AlphaSum));
                Assert.That(litOpposite.AlphaSum, Is.EqualTo(unlit.AlphaSum));
                Assert.That(litFront.RgbSum, Is.GreaterThan(unlit.RgbSum * 0.7));
                Assert.That(
                    litBack.RgbSum,
                    Is.GreaterThan(unlit.RgbSum * 0.7),
                    "The visible back face did not flip its constant Lottie plane normal.");
                Assert.That(
                    litOpposite.RgbSum,
                    Is.LessThan(litFront.RgbSum * 0.5),
                    $"Lit output did not respond to the main-light direction: " +
                    $"front={litFront.RgbSum}, opposite={litOpposite.RgbSum}.");
            }
            finally
            {
                RenderSettings.ambientMode = previousAmbientMode;
                RenderSettings.ambientLight = previousAmbientLight;
                RenderSettings.ambientIntensity = previousAmbientIntensity;
                RenderSettings.sun = previousSun;
                DynamicGI.UpdateEnvironment();
                for (var index = 0; index < existingLights.Length; index++)
                {
                    if (existingLights[index] != null)
                        existingLights[index].enabled = existingLightStates[index];
                }
                camera.targetTexture = null;
                target.Release();
                Object.Destroy(target);
                Object.Destroy(lightObject);
                Object.Destroy(cameraObject);
                Object.Destroy(renderObject);
                AssetDatabase.DeleteAsset(LightingAssetPath);
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator FourSampleTargetProducesResolvedVectorEdgeCoverage()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("MSAA resolve verification requires a graphics device.");
            LottieAsset asset = ImportFixture(MsaaAssetPath);
            var renderObject = new GameObject("Lottie MSAA subject");
            renderObject.SetActive(false);
            renderObject.layer = TestLayer;
            renderObject.transform.rotation = Quaternion.Euler(0f, 0f, 13f);
            var renderer = renderObject.AddComponent<LottieRenderer>();
            renderer.PlayOnEnable = false;
            renderer.BackendPreference = LottieBackendPreference.Managed;
            renderer.Asset = asset;

            var cameraObject = new GameObject("Lottie MSAA camera");
            var camera = cameraObject.AddComponent<Camera>();
            ConfigureCamera(camera, asset);
            camera.allowMSAA = true;
            var singleSample = CreateTarget(asset, 1, "Lottie single-sample target");
            var fourSample = CreateTarget(asset, 4, "Lottie four-sample target");
            renderObject.SetActive(true);
            yield return null;

            try
            {
                renderer.SeekSeconds(0f);
                PixelSummary aliased = Capture(camera, singleSample);
                PixelSummary resolved = Capture(camera, fourSample);

                Assert.That(singleSample.antiAliasing, Is.EqualTo(1));
                Assert.That(fourSample.antiAliasing, Is.EqualTo(4));
                Assert.That(aliased.VisiblePixels, Is.GreaterThan(0));
                Assert.That(resolved.VisiblePixels, Is.GreaterThan(0));
                Assert.That(
                    resolved.PartialAlphaPixels,
                    Is.GreaterThan(aliased.PartialAlphaPixels + 20),
                    "The 4x target did not resolve fractional coverage along rotated Lottie edges.");
            }
            finally
            {
                camera.targetTexture = null;
                singleSample.Release();
                fourSample.Release();
                Object.Destroy(singleSample);
                Object.Destroy(fourSample);
                Object.Destroy(cameraObject);
                Object.Destroy(renderObject);
                AssetDatabase.DeleteAsset(MsaaAssetPath);
            }

            yield return null;
        }

        private static LottieAsset ImportFixture(string destination)
        {
            File.WriteAllBytes(destination, Encoding.UTF8.GetBytes(ShapeFixtureJson()));
            AssetDatabase.ImportAsset(
                destination,
                ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            LottieAsset asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(destination);
            Assert.That(asset, Is.Not.Null);
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            return asset;
        }

        private static string ShapeFixtureJson()
        {
            return
                "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":2,\"w\":64,\"h\":64," +
                "\"layers\":[{\"ty\":4,\"ind\":1,\"ip\":0,\"op\":2,\"st\":0," +
                "\"ks\":{\"a\":{\"a\":0,\"k\":[0,0]},\"p\":{\"a\":0,\"k\":[0,0]}," +
                "\"s\":{\"a\":0,\"k\":[100,100]},\"r\":{\"a\":0,\"k\":0}," +
                "\"o\":{\"a\":0,\"k\":100}},\"shapes\":[" +
                "{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[32,32]}," +
                "\"s\":{\"a\":0,\"k\":[42,30]},\"r\":{\"a\":0,\"k\":0}}," +
                "{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[0.8,0.2,0.1,1]}," +
                "\"o\":{\"a\":0,\"k\":100},\"r\":1}]}]}";
        }

        private static void ConfigureCamera(Camera camera, LottieAsset asset)
        {
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            camera.cullingMask = 1 << TestLayer;
            camera.orthographic = true;
            camera.orthographicSize = asset.Height / 200f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 20f;
            camera.transform.position = new Vector3(0f, 0f, -10f);
            camera.enabled = false;
        }

        private static RenderTexture CreateTarget(
            LottieAsset asset,
            int samples,
            string name)
        {
            int width = 192;
            int height = Mathf.Max(1, Mathf.RoundToInt(width * asset.Height / (float)asset.Width));
            var target = new RenderTexture(
                width,
                height,
                24,
                RenderTextureFormat.ARGB32,
                RenderTextureReadWrite.Linear)
            {
                name = name,
                antiAliasing = samples,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            Assert.That(target.Create(), Is.True, $"Could not create {samples}x MSAA target.");
            return target;
        }

        private static PixelSummary Capture(Camera camera, RenderTexture target)
        {
            camera.targetTexture = target;
            camera.Render();
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            var readback = new Texture2D(
                target.width,
                target.height,
                TextureFormat.RGBA32,
                false,
                true);
            readback.ReadPixels(new Rect(0f, 0f, target.width, target.height), 0, 0, false);
            readback.Apply(false, false);
            Color32[] pixels = readback.GetPixels32();
            RenderTexture.active = previous;
            Object.Destroy(readback);

            long alpha = 0;
            long rgb = 0;
            var visible = 0;
            var partial = 0;
            for (var index = 0; index < pixels.Length; index++)
            {
                Color32 pixel = pixels[index];
                alpha += pixel.a;
                rgb += pixel.r + pixel.g + pixel.b;
                if (pixel.a > 0)
                    visible++;
                if (pixel.a > 0 && pixel.a < 255)
                    partial++;
            }
            return new PixelSummary(alpha, rgb, visible, partial);
        }

        private readonly struct PixelSummary
        {
            internal long AlphaSum { get; }
            internal long RgbSum { get; }
            internal int VisiblePixels { get; }
            internal int PartialAlphaPixels { get; }

            internal PixelSummary(long alphaSum, long rgbSum, int visiblePixels, int partialAlphaPixels)
            {
                AlphaSum = alphaSum;
                RgbSum = rgbSum;
                VisiblePixels = visiblePixels;
                PartialAlphaPixels = partialAlphaPixels;
            }
        }
    }
}
#endif
