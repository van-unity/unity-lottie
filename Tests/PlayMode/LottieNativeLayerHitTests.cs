#if UNITY_EDITOR_OSX || UNITY_EDITOR_WIN || UNITY_EDITOR_LINUX
using System;
using System.Collections;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BabyCheese.Lottie.Tests
{
    public sealed class LottieNativeLayerHitTests
    {
        [UnityTest]
        public IEnumerator PackagedThorVGQueriesExactTransformedLayerBounds()
        {
            const string exactLayerName = "Hit Target";
            LottieAsset golden = GoldenTestAsset.LoadValid(out _);
            var bakedIr = new byte[golden.BakedIr.Length];
            golden.BakedIr.CopyTo(bakedIr);

            var asset = ScriptableObject.CreateInstance<LottieAsset>();
            asset.SetImportedData(
                "native-layer-hit",
                "Native Layer Hit Test",
                "5.12.1",
                100,
                80,
                30f,
                0f,
                2f,
                RenderPath.Native,
                LottieFeature.None,
                "test",
                string.Empty,
                bakedIr,
                Encoding.UTF8.GetBytes(TransformedRectangleJson(exactLayerName)),
                Array.Empty<LottieMarker>());
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);

            var gameObject = new GameObject("Packaged ThorVG layer hit subject");
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.PlayOnEnable = false;
            renderer.BackendPreference = LottieBackendPreference.Native;
            renderer.Asset = asset;
            var backend = new ThorVGBackend();
            LottieAnimatorController controller = null;

            try
            {
                Assert.That(renderer.ActiveRenderPath, Is.EqualTo(RenderPath.Native));
                Assert.That(
                    backend.TryPrepare(renderer, asset, out string prepareFailure),
                    Is.True,
                    prepareFailure);
                backend.Evaluate(0f);

                var center = new Vector2(60f, 35f);
                Vector2 transformedXAxis = new Vector2(
                    Mathf.Cos(30f * Mathf.Deg2Rad),
                    Mathf.Sin(30f * Mathf.Deg2Rad));
                Vector2 inclusiveEdge = center + transformedXAxis * 15f;
                Vector2 justOutsideEdge = center + transformedXAxis * 15.1f;

                AssertHit(backend, exactLayerName, center, true);
                AssertHit(backend, exactLayerName, inclusiveEdge, true);
                AssertHit(backend, exactLayerName, justOutsideEdge, false);
                AssertHit(backend, exactLayerName, new Vector2(5f, 70f), false);
                AssertHit(backend, "hit target", center, false);

                LottieAnimatorState colored =
                    DotLottieEmbeddedPlaybackTests.PlaybackState(
                        "colored",
                        asset,
                        false,
                        0,
                        false,
                        LottieAnimatorPlaybackMode.Forward,
                        Array.Empty<LottieAnimatorAction>(),
                        Array.Empty<LottieAnimatorAction>(),
                        string.Empty,
                        true,
                        0x12345678u);
                controller = DotLottieEmbeddedPlaybackTests.Controller(
                    "native-background-machine",
                    "colored",
                    new[] { colored },
                    Array.Empty<LottieAnimatorParameter>(),
                    Array.Empty<LottieAnimatorTransition>());
                renderer.BackgroundColor = new Color32(0xAA, 0xBB, 0xCC, 0xDD);
                renderer.Controller = controller;
                Assert.That(renderer.StartStateMachine(), Is.True, renderer.LastStateMachineError);
                Assert.That(renderer.ActiveRenderPath, Is.EqualTo(RenderPath.Native));
                Assert.That(
                    (Color32)renderer.EffectiveBackgroundColor,
                    Is.EqualTo(new Color32(0x12, 0x34, 0x56, 0x78)));
                MeshRenderer[] renderers = renderer.GetComponentsInChildren<MeshRenderer>(true);
                Assert.That(renderers.Length, Is.EqualTo(2));
                MeshRenderer background = renderers[0] == renderer.MeshRenderer
                    ? renderers[1]
                    : renderers[0];
                Assert.That(
                    background.GetComponent<MeshFilter>().sharedMesh.colors32[0],
                    Is.EqualTo(new Color32(0x12, 0x34, 0x56, 0x78)));
                renderer.StopStateMachine();
                Assert.That(
                    (Color32)renderer.EffectiveBackgroundColor,
                    Is.EqualTo(new Color32(0xAA, 0xBB, 0xCC, 0xDD)));
            }
            finally
            {
                backend.Dispose();
                Object.Destroy(gameObject);
                if (controller != null)
                    Object.Destroy(controller);
                Object.Destroy(asset);
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator DistinctLayerNamesWithTheSameAccessorIdFailClosed()
        {
            const string firstLayerName = "abaaaa";
            const string secondLayerName = "bAaaaa";
            LottieAsset golden = GoldenTestAsset.LoadValid(out _);
            var bakedIr = new byte[golden.BakedIr.Length];
            golden.BakedIr.CopyTo(bakedIr);

            var asset = ScriptableObject.CreateInstance<LottieAsset>();
            asset.SetImportedData(
                "native-layer-collision",
                "Native Layer Collision Test",
                "5.12.1",
                100,
                80,
                30f,
                0f,
                2f,
                RenderPath.Native,
                LottieFeature.None,
                "test",
                string.Empty,
                bakedIr,
                Encoding.UTF8.GetBytes(TwoRectangleJson(firstLayerName, secondLayerName)),
                Array.Empty<LottieMarker>(),
                new[]
                {
                    new LottieLayerRouteInfo(
                        0,
                        0,
                        firstLayerName,
                        1,
                        RenderPath.Native,
                        LottieFeature.None),
                    new LottieLayerRouteInfo(
                        0,
                        1,
                        secondLayerName,
                        2,
                        RenderPath.Native,
                        LottieFeature.None)
                });
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);

            var gameObject = new GameObject("Packaged ThorVG layer collision subject");
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.PlayOnEnable = false;
            renderer.BackendPreference = LottieBackendPreference.Native;
            renderer.Asset = asset;
            var backend = new ThorVGBackend();

            try
            {
                Assert.That(
                    backend.TryPrepare(renderer, asset, out string prepareFailure),
                    Is.True,
                    prepareFailure);
                backend.Evaluate(0f);

                Assert.That(
                    backend.TryHitTestLayer(
                        firstLayerName,
                        new Vector2(25f, 40f),
                        out bool hit,
                        out string failure),
                    Is.False);
                Assert.That(hit, Is.False);
                StringAssert.Contains("share accessor id", failure);
                StringAssert.Contains("Rename", failure);
            }
            finally
            {
                backend.Dispose();
                Object.Destroy(gameObject);
                Object.Destroy(asset);
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator LayerNameWithReservedZeroAccessorIdFailsClosed()
        {
            const string layerName = "glk#Ok";
            LottieAsset golden = GoldenTestAsset.LoadValid(out _);
            var bakedIr = new byte[golden.BakedIr.Length];
            golden.BakedIr.CopyTo(bakedIr);

            var asset = ScriptableObject.CreateInstance<LottieAsset>();
            asset.SetImportedData(
                "native-layer-zero-id",
                "Native Layer Zero ID Test",
                "5.12.1",
                100,
                80,
                30f,
                0f,
                2f,
                RenderPath.Native,
                LottieFeature.None,
                "test",
                string.Empty,
                bakedIr,
                Encoding.UTF8.GetBytes(
                    "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":2,\"w\":100,\"h\":80," +
                    "\"layers\":[" + RectangleLayerJson(layerName, 1, 50) + "]}"),
                Array.Empty<LottieMarker>(),
                new[]
                {
                    new LottieLayerRouteInfo(
                        0,
                        0,
                        layerName,
                        1,
                        RenderPath.Native,
                        LottieFeature.None)
                });
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);

            var gameObject = new GameObject("Packaged ThorVG zero layer id subject");
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.PlayOnEnable = false;
            renderer.BackendPreference = LottieBackendPreference.Native;
            renderer.Asset = asset;
            var backend = new ThorVGBackend();

            try
            {
                Assert.That(
                    backend.TryPrepare(renderer, asset, out string prepareFailure),
                    Is.True,
                    prepareFailure);
                backend.Evaluate(0f);

                Assert.That(
                    backend.TryHitTestLayer(
                        layerName,
                        new Vector2(50f, 40f),
                        out bool hit,
                        out string failure),
                    Is.False);
                Assert.That(hit, Is.False);
                StringAssert.Contains("reserved value 0", failure);
                StringAssert.Contains("Rename", failure);
            }
            finally
            {
                backend.Dispose();
                Object.Destroy(gameObject);
                Object.Destroy(asset);
            }

            yield return null;
        }

        private static void AssertHit(
            ThorVGBackend backend,
            string exactLayerName,
            Vector2 compositionPoint,
            bool expected)
        {
            Assert.That(
                backend.TryHitTestLayer(
                    exactLayerName,
                    compositionPoint,
                    out bool hit,
                    out string failure),
                Is.True,
                failure);
            Assert.That(
                hit,
                Is.EqualTo(expected),
                $"Layer '{exactLayerName}' at composition point {compositionPoint}.");
        }

        private static string TransformedRectangleJson(string layerName)
        {
            return
                "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":2,\"w\":100,\"h\":80," +
                "\"layers\":[{\"ddd\":0,\"ind\":1,\"ty\":4,\"nm\":\"" + layerName +
                "\",\"sr\":1,\"ks\":{" +
                "\"o\":{\"a\":0,\"k\":100},\"r\":{\"a\":0,\"k\":30}," +
                "\"p\":{\"a\":0,\"k\":[60,35,0]},\"a\":{\"a\":0,\"k\":[0,0,0]}," +
                "\"s\":{\"a\":0,\"k\":[150,50,100]}},\"ao\":0,\"shapes\":[{" +
                "\"ty\":\"rc\",\"d\":1,\"s\":{\"a\":0,\"k\":[20,12]}," +
                "\"p\":{\"a\":0,\"k\":[0,0]},\"r\":{\"a\":0,\"k\":0}," +
                "\"nm\":\"Rectangle\"},{\"ty\":\"fl\"," +
                "\"c\":{\"a\":0,\"k\":[1,0.2,0.1,1]}," +
                "\"o\":{\"a\":0,\"k\":100},\"r\":1,\"nm\":\"Fill\"}]," +
                "\"ip\":0,\"op\":2,\"st\":0,\"bm\":0}]}";
        }

        private static string TwoRectangleJson(string firstLayerName, string secondLayerName)
        {
            return
                "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":2,\"w\":100,\"h\":80," +
                "\"layers\":[" +
                RectangleLayerJson(firstLayerName, 1, 25) + "," +
                RectangleLayerJson(secondLayerName, 2, 75) + "]}";
        }

        private static string RectangleLayerJson(string layerName, int index, int x)
        {
            return
                "{\"ddd\":0,\"ind\":" + index + ",\"ty\":4,\"nm\":\"" + layerName +
                "\",\"sr\":1,\"ks\":{" +
                "\"o\":{\"a\":0,\"k\":100},\"r\":{\"a\":0,\"k\":0}," +
                "\"p\":{\"a\":0,\"k\":[" + x + ",40,0]}," +
                "\"a\":{\"a\":0,\"k\":[0,0,0]}," +
                "\"s\":{\"a\":0,\"k\":[100,100,100]}},\"ao\":0,\"shapes\":[{" +
                "\"ty\":\"rc\",\"d\":1,\"s\":{\"a\":0,\"k\":[20,20]}," +
                "\"p\":{\"a\":0,\"k\":[0,0]},\"r\":{\"a\":0,\"k\":0}," +
                "\"nm\":\"Rectangle\"},{\"ty\":\"fl\"," +
                "\"c\":{\"a\":0,\"k\":[1,0.2,0.1,1]}," +
                "\"o\":{\"a\":0,\"k\":100},\"r\":1,\"nm\":\"Fill\"}]," +
                "\"ip\":0,\"op\":2,\"st\":0,\"bm\":0}";
        }
    }
}
#endif
