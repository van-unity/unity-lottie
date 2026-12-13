#if UNITY_EDITOR
using System;
using System.Collections;
using System.Text.RegularExpressions;
using BabyCheese.Lottie.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BabyCheese.Lottie.Tests
{
    public sealed class LottieRendererControlTests
    {
        private const string PackageShaderName = "BabyCheese/Lottie/Unlit";

        [UnityTest]
        public IEnumerator ManagedInspectorBackgroundChangesWaitForValidationAndPreservePreviewTime()
        {
            return CheckSerializedBackgroundUpdate(
                CreateManagedAsset(),
                LottieBackendPreference.Managed);
        }

        [UnityTest]
        public IEnumerator PendingInspectorValidationDoesNotRecreateDisabledOrDestroyedOutput()
        {
            LottieAsset asset = CreateManagedAsset();
            var gameObject = new GameObject("Lottie deferred validation teardown test");
            gameObject.SetActive(false);
            var renderer = gameObject.AddComponent<LottieRenderer>();

            try
            {
                renderer.PlayOnEnable = false;
                renderer.BackendPreference = LottieBackendPreference.Managed;
                renderer.Asset = asset;
                gameObject.SetActive(true);

                using (var serialized = new SerializedObject(renderer))
                {
                    serialized.FindProperty("backgroundColor").colorValue = Color.blue;
                    Assert.That(serialized.ApplyModifiedProperties(), Is.True);
                }
                renderer.enabled = false;
                Assert.That(renderer.MeshFilter.sharedMesh, Is.Null);

                yield return WaitForEditorDelayCall();

                Assert.That(renderer.MeshFilter.sharedMesh, Is.Null);
                Assert.That(gameObject.transform.childCount, Is.Zero);
                LogAssert.NoUnexpectedReceived();

                renderer.enabled = true;
                Assert.That(renderer.MeshFilter.sharedMesh, Is.Not.Null);
                Assert.That(
                    gameObject.transform.Find("Lottie Background")
                        .GetComponent<MeshFilter>().sharedMesh.colors32,
                    Is.All.EqualTo((Color32)Color.blue));

                using (var serialized = new SerializedObject(renderer))
                {
                    serialized.FindProperty("backgroundColor").colorValue = Color.green;
                    Assert.That(serialized.ApplyModifiedProperties(), Is.True);
                }
                Mesh output = renderer.MeshFilter.sharedMesh;
                Object.DestroyImmediate(gameObject);

                yield return WaitForEditorDelayCall();

                Assert.That(output == null, Is.True);
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                if (gameObject != null)
                    Object.DestroyImmediate(gameObject);
                Object.DestroyImmediate(asset);
            }
        }

        [Test]
        public void PublicControlsApplyWithoutMutatingTheOverrideOrLosingPlayback()
        {
            LottieAsset asset = CreateManagedAsset();
            Shader shader = Shader.Find(PackageShaderName);
            Assert.That(shader, Is.Not.Null);

            var overrideMaterial = new Material(shader)
            {
                name = "User-owned Lottie override",
                enableInstancing = false
            };
            var gameObject = new GameObject("Lottie renderer control test");
            gameObject.SetActive(false);
            var renderer = gameObject.AddComponent<LottieRenderer>();

            try
            {
                renderer.PlayOnEnable = false;
                renderer.BackendPreference = LottieBackendPreference.Managed;
                renderer.Asset = asset;
                renderer.MaterialOverride = overrideMaterial;
                renderer.LightingMode = LottieLightingMode.Unlit;
                renderer.SortingLayerName = null;
                renderer.SortingOrder = 37;
                gameObject.SetActive(true);

                renderer.SeekNormalized(0.4f);
                renderer.Play();
                float retainedTime = renderer.TimeSeconds;

                Assert.That(renderer.PlayOnEnable, Is.False);
                Assert.That(renderer.MaterialOverride, Is.SameAs(overrideMaterial));
                Assert.That(renderer.SortingLayerName, Is.EqualTo("Default"));
                Assert.That(renderer.SortingOrder, Is.EqualTo(37));
                Assert.That(renderer.MeshRenderer.sortingLayerName, Is.EqualTo("Default"));
                Assert.That(renderer.MeshRenderer.sortingOrder, Is.EqualTo(37));
                Assert.That(renderer.MeshRenderer.sharedMaterial, Is.Not.SameAs(overrideMaterial));
                Assert.That(renderer.MeshRenderer.sharedMaterial.enableInstancing, Is.True);
                Assert.That(overrideMaterial.enableInstancing, Is.False);
                Assert.That(overrideMaterial.IsKeywordEnabled("_LOTTIE_LIT"), Is.False);

                renderer.LightingMode = LottieLightingMode.Lit;

                Assert.That(renderer.TimeSeconds, Is.EqualTo(retainedTime).Within(0.00001f));
                Assert.That(renderer.IsPlaying, Is.True);
                Assert.That(renderer.VertexCount, Is.GreaterThan(0));
                Assert.That(renderer.MeshRenderer.sharedMaterial.IsKeywordEnabled("_LOTTIE_LIT"), Is.True);
                Assert.That(renderer.MeshRenderer.sharedMaterial.GetFloat("_LottieLit"), Is.EqualTo(1f));
                Assert.That(overrideMaterial.IsKeywordEnabled("_LOTTIE_LIT"), Is.False);
                Assert.That(overrideMaterial.GetFloat("_LottieLit"), Is.EqualTo(0f));
                Assert.That(overrideMaterial.enableInstancing, Is.False);
            }
            finally
            {
                Object.DestroyImmediate(gameObject);
                Object.DestroyImmediate(overrideMaterial);
                Object.DestroyImmediate(asset);
            }
        }

        [Test]
        public void IncompatibleOverrideWarnsOnceAndFallsBackToAWorkingPackageMaterial()
        {
            LottieAsset asset = CreateManagedAsset();
            Shader incompatibleShader = Shader.Find("Hidden/InternalErrorShader");
            Assert.That(incompatibleShader, Is.Not.Null);
            var incompatible = new Material(incompatibleShader)
            {
                name = "Incompatible override",
                enableInstancing = false
            };
            var gameObject = new GameObject("Lottie material fallback test");
            gameObject.SetActive(false);
            var renderer = gameObject.AddComponent<LottieRenderer>();

            try
            {
                renderer.PlayOnEnable = false;
                renderer.BackendPreference = LottieBackendPreference.Managed;
                renderer.Asset = asset;
                gameObject.SetActive(true);
                renderer.SeekNormalized(0.25f);
                renderer.Play();
                float retainedTime = renderer.TimeSeconds;

                LogAssert.Expect(
                    LogType.Warning,
                    new Regex(
                        "Lottie material override 'Incompatible override' is incompatible: .*" +
                        "Using the package material"));
                renderer.MaterialOverride = incompatible;

                Assert.That(renderer.TimeSeconds, Is.EqualTo(retainedTime).Within(0.00001f));
                Assert.That(renderer.IsPlaying, Is.True);
                Assert.That(renderer.VertexCount, Is.GreaterThan(0));
                Assert.That(renderer.MeshRenderer.sharedMaterial, Is.Not.SameAs(incompatible));
                Assert.That(renderer.MeshRenderer.sharedMaterial.shader.name, Is.EqualTo(PackageShaderName));
                Assert.That(renderer.MeshRenderer.sharedMaterial.enableInstancing, Is.True);
                Assert.That(incompatible.enableInstancing, Is.False);

                renderer.LightingMode = LottieLightingMode.Lit;
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                Object.DestroyImmediate(gameObject);
                Object.DestroyImmediate(incompatible);
                Object.DestroyImmediate(asset);
            }
        }

        [Test]
        public void PackageMaterialsSatisfyTheCompleteRendererContract()
        {
            Material unlit = Resources.Load<Material>("BabyCheese/LottieDefault");
            Material lit = Resources.Load<Material>("BabyCheese/LottieLit");

            Assert.That(LottieRenderer.IsCompatibleMaterial(unlit, out string unlitFailure),
                Is.True,
                unlitFailure);
            Assert.That(LottieRenderer.IsCompatibleMaterial(lit, out string litFailure),
                Is.True,
                litFailure);
            Assert.That(unlit.enableInstancing, Is.True);
            Assert.That(lit.enableInstancing, Is.True);
            Assert.That(unlit.IsKeywordEnabled("_LOTTIE_LIT"), Is.False);
            Assert.That(lit.IsKeywordEnabled("_LOTTIE_LIT"), Is.True);
        }

#if UNITY_EDITOR_OSX || UNITY_EDITOR_WIN || UNITY_EDITOR_LINUX
        [UnityTest]
        public IEnumerator NativeInspectorBackgroundChangesWaitForValidationAndPreservePreviewTime()
        {
            return CheckSerializedBackgroundUpdate(
                CreateNativeAsset(),
                LottieBackendPreference.Native);
        }

        [Test]
        public void ResolvedImagesAndBakedExpressionsDoNotEmitLimitationWarnings()
        {
            LottieAsset asset = CreateNativeAsset();
            var gameObject = new GameObject("Resolved native warning test");
            gameObject.SetActive(false);
            var renderer = gameObject.AddComponent<LottieRenderer>();

            try
            {
                renderer.PlayOnEnable = false;
                renderer.BackendPreference = LottieBackendPreference.Native;
                renderer.Asset = asset;
                gameObject.SetActive(true);

                Assert.That(renderer.ActiveRenderPath, Is.EqualTo(RenderPath.Native));
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                Object.DestroyImmediate(gameObject);
                Object.DestroyImmediate(asset);
            }
        }

        private static LottieAsset CreateNativeAsset()
        {
            LottieAsset asset = CreateManagedAsset();
            asset.SetImportedData(
                "resolved-native-features",
                "Resolved Native Features",
                "5.12.1",
                200,
                150,
                1f,
                0f,
                1f,
                RenderPath.Native,
                LottieFeature.Images | LottieFeature.Expressions,
                "test",
                string.Empty,
                asset.BakedIr.ToArray(),
                System.Text.Encoding.UTF8.GetBytes(
                    "{\"v\":\"5.12.1\",\"fr\":1,\"ip\":0,\"op\":1," +
                    "\"w\":200,\"h\":150,\"layers\":[]}"),
                Array.Empty<LottieMarker>());
            return asset;
        }
#endif

        private static IEnumerator CheckSerializedBackgroundUpdate(
            LottieAsset asset,
            LottieBackendPreference preference)
        {
            var gameObject = new GameObject("Lottie serialized background test");
            gameObject.SetActive(false);
            var renderer = gameObject.AddComponent<LottieRenderer>();
            Color32 initialColor = new Color32(190, 30, 60, 255);
            Color32 expectedColor = new Color32(20, 160, 220, 255);

            try
            {
                renderer.PlayOnEnable = false;
                renderer.BackendPreference = preference;
                renderer.Asset = asset;
                renderer.BackgroundColor = initialColor;
                gameObject.SetActive(true);
                renderer.SeekSeconds(0.4f);

                Assert.That(renderer.ActiveRenderPath, Is.EqualTo(
                    preference == LottieBackendPreference.Native
                        ? RenderPath.Native
                        : RenderPath.Mesh));
                Mesh output = renderer.MeshFilter.sharedMesh;
                Assert.That(output, Is.Not.Null);
                Mesh background = gameObject.transform.Find("Lottie Background")
                    .GetComponent<MeshFilter>().sharedMesh;
                Assert.That(background.colors32, Is.All.EqualTo(initialColor));

                using (var serialized = new SerializedObject(renderer))
                {
                    SerializedProperty backgroundColor = serialized.FindProperty("backgroundColor");
                    backgroundColor.colorValue = Color.yellow;
                    Assert.That(serialized.ApplyModifiedProperties(), Is.True);
                    backgroundColor.colorValue = expectedColor;
                    Assert.That(serialized.ApplyModifiedProperties(), Is.True);
                }

                Assert.That(output != null, Is.True,
                    "Inspector validation must not destroy the currently presented mesh.");
                Assert.That(renderer.MeshFilter.sharedMesh, Is.SameAs(output));
                Assert.That(background.colors32, Is.All.EqualTo(initialColor));
                Assert.That(renderer.TimeSeconds, Is.EqualTo(0.4f).Within(0.00001f));
                LogAssert.NoUnexpectedReceived();

                yield return WaitForEditorDelayCall();

                if (preference == LottieBackendPreference.Native)
                    Assert.That(output == null, Is.True,
                        "Deferred native validation must release the previous output quad.");
                Assert.That(renderer.MeshFilter.sharedMesh, Is.Not.Null);
                Assert.That(renderer.TimeSeconds, Is.EqualTo(0.4f).Within(0.00001f));
                Transform updatedBackground = gameObject.transform.Find("Lottie Background");
                Assert.That(updatedBackground, Is.Not.Null);
                Assert.That(updatedBackground.GetComponent<MeshRenderer>().enabled, Is.True);
                Color32[] appliedColors = updatedBackground.GetComponent<MeshFilter>().sharedMesh.colors32;
                Assert.That(appliedColors, Has.Length.EqualTo(4));
                Assert.That(appliedColors, Is.All.EqualTo(expectedColor));
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                Object.DestroyImmediate(gameObject);
                Object.DestroyImmediate(asset);
            }
        }

        private static IEnumerator WaitForEditorDelayCall()
        {
            bool completed = false;
            EditorApplication.CallbackFunction callback = () => completed = true;
            EditorApplication.delayCall += callback;
            try
            {
                double deadline = EditorApplication.timeSinceStartup + 5d;
                while (!completed && EditorApplication.timeSinceStartup < deadline)
                    yield return null;
                Assert.That(completed, Is.True, "The queued editor callback did not run.");
            }
            finally
            {
                EditorApplication.delayCall -= callback;
            }
        }

        private static LottieAsset CreateManagedAsset()
        {
            var vertices = new[]
            {
                new Vector3(-1f, -0.75f),
                new Vector3(1f, -0.75f),
                new Vector3(1f, 0.75f),
                new Vector3(-1f, 0.75f)
            };
            var colors = new[]
            {
                new Color32(180, 40, 20, 255),
                new Color32(180, 40, 20, 255),
                new Color32(180, 40, 20, 255),
                new Color32(180, 40, 20, 255)
            };
            byte[] baked = LottieBakedIrWriter.Write(new[]
            {
                new LottieBakedMeshFrame(
                    vertices,
                    colors,
                    new[] { 0, 2, 1, 0, 3, 2 },
                    new Bounds(Vector3.zero, new Vector3(2f, 1.5f, 0f)))
            });
            var asset = ScriptableObject.CreateInstance<LottieAsset>();
            asset.SetImportedData(
                "renderer-controls",
                "Renderer Controls",
                "5.12.1",
                200,
                150,
                1f,
                0f,
                1f,
                RenderPath.Mesh,
                LottieFeature.None,
                "test",
                string.Empty,
                baked,
                new byte[] { (byte)'{', (byte)'}' },
                Array.Empty<LottieMarker>());
            return asset;
        }
    }
}
#endif
