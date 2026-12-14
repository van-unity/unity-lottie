#if UNITY_EDITOR_OSX || UNITY_EDITOR_WIN || UNITY_EDITOR_LINUX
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
    public sealed class LottieMergePathRenderingTests
    {
        private const string AssetPath = "Assets/__BabyCheeseMergePathRendering.json";
        private const int TestLayer = 30;

        [UnityTest]
        public IEnumerator NativeThorVGMatchesAllMergeModeReferenceSamples()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Merge-path pixel verification requires a graphics device.");

            bool[,] expected =
            {
                { true, true, true },
                { true, true, true },
                { true, false, false },
                { false, true, false },
                { true, false, true }
            };

            for (var mode = 1; mode <= 5; mode++)
            {
                File.WriteAllBytes(AssetPath, Encoding.UTF8.GetBytes(Composition(mode)));
                AssetDatabase.ImportAsset(
                    AssetPath,
                    ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                LottieAsset asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(AssetPath);
                Assert.That(asset, Is.Not.Null);
                Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
                Assert.That(asset.PreferredRenderPath, Is.EqualTo(RenderPath.Native));
                Assert.That(
                    asset.NativeFeatures & LottieFeature.MergePaths,
                    Is.EqualTo(LottieFeature.MergePaths));

                var renderObject = new GameObject($"Merge mode {mode} subject");
                renderObject.SetActive(false);
                renderObject.layer = TestLayer;
                var renderer = renderObject.AddComponent<LottieRenderer>();
                renderer.PlayOnEnable = false;
                renderer.BackendPreference = LottieBackendPreference.Native;
                renderer.Asset = asset;

                var cameraObject = new GameObject($"Merge mode {mode} camera");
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
                    name = $"Merge mode {mode} target",
                    antiAliasing = 1,
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp
                };
                Assert.That(target.Create(), Is.True);
                camera.targetTexture = target;
                renderObject.SetActive(true);
                yield return null;

                try
                {
                    renderer.SeekFrame(0f);
                    Assert.That(renderer.ActiveRenderPath, Is.EqualTo(RenderPath.Native));
                    Color32[] pixels = Capture(camera, target);
                    int[] samples = { 32 * asset.Width + 20, 32 * asset.Width + 42, 32 * asset.Width + 62 };
                    for (var sample = 0; sample < samples.Length; sample++)
                    {
                        bool visible = pixels[samples[sample]].a > 200;
                        Assert.That(
                            visible,
                            Is.EqualTo(expected[mode - 1, sample]),
                            $"Merge mode {mode} semantic sample {sample} diverged.");
                    }

                    Color32 seam = pixels[32 * asset.Width + 32];
                    if (mode == 1)
                    {
                        Assert.That(seam.g, Is.GreaterThan(180), "Merge mode lost the operand stroke seam.");
                        Assert.That(seam.r, Is.LessThan(80), "Merge mode seam was overwritten by fill.");
                    }
                    else if (mode == 2)
                    {
                        Assert.That(seam.r, Is.GreaterThan(180), "Union mode did not retain the fill.");
                        Assert.That(seam.g, Is.LessThan(80), "Union mode retained an internal stroke seam.");
                    }
                }
                finally
                {
                    camera.targetTexture = null;
                    target.Release();
                    Object.Destroy(target);
                    Object.Destroy(cameraObject);
                    Object.Destroy(renderObject);
                    AssetDatabase.DeleteAsset(AssetPath);
                }

                yield return null;
            }
        }

        private static Color32[] Capture(Camera camera, RenderTexture target)
        {
            camera.Render();
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            var readback = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false, true);
            readback.ReadPixels(new Rect(0f, 0f, target.width, target.height), 0, 0, false);
            readback.Apply(false, false);
            Color32[] pixels = readback.GetPixels32();
            RenderTexture.active = previous;
            Object.Destroy(readback);
            return pixels;
        }

        private static string Composition(int mode)
        {
            string groupedEllipse =
                "{\"ty\":\"gr\",\"it\":[" +
                "{\"ty\":\"el\",\"p\":{\"a\":0,\"k\":[0,0]}," +
                "\"s\":{\"a\":0,\"k\":[40,32]}}," +
                "{\"ty\":\"tr\",\"p\":{\"a\":0,\"k\":[52,32]}," +
                "\"a\":{\"a\":0,\"k\":[0,0]},\"s\":{\"a\":0,\"k\":[100,100]}," +
                "\"r\":{\"a\":0,\"k\":0},\"o\":{\"a\":0,\"k\":100}}]}";
            return
                "{\"v\":\"5.12.2\",\"fr\":30,\"ip\":0,\"op\":2,\"w\":96,\"h\":64," +
                "\"layers\":[{\"ty\":4,\"ind\":1,\"ip\":0,\"op\":2,\"ks\":{" +
                "\"o\":{\"a\":0,\"k\":100},\"r\":{\"a\":0,\"k\":0}," +
                "\"p\":{\"a\":0,\"k\":[0,0,0]},\"a\":{\"a\":0,\"k\":[0,0,0]}," +
                "\"s\":{\"a\":0,\"k\":[100,100,100]}},\"shapes\":[" +
                "{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[32,32]}," +
                "\"s\":{\"a\":0,\"k\":[40,32]},\"r\":{\"a\":0,\"k\":0}}," +
                groupedEllipse + "," +
                "{\"ty\":\"mm\",\"mm\":" + mode + "}," +
                "{\"ty\":\"st\",\"c\":{\"a\":0,\"k\":[0,1,0,1]}," +
                "\"o\":{\"a\":0,\"k\":100},\"w\":{\"a\":0,\"k\":4}," +
                "\"lc\":1,\"lj\":1,\"ml\":4}," +
                "{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,0,0,1]}," +
                "\"o\":{\"a\":0,\"k\":100},\"r\":1}]}]}";
        }
    }
}
#endif
