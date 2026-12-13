#if UNITY_EDITOR
using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BabyCheese.Lottie.Tests
{
    public sealed class LottiePlaybackTests
    {
        [OneTimeTearDown]
        public void DeleteGeneratedGoldenFixture()
        {
            GoldenTestAsset.DeleteGeneratedFixture();
        }

        [UnityTest]
        public IEnumerator DiscoveredGoldenRendererAdvancesTwoLoopsWithVisibleZeroGcOutput()
        {
            LottieAsset asset = GoldenTestAsset.LoadValid(out string goldenPath);
            var gameObject = new GameObject("Golden Lottie Playback Test");
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.Asset = asset;
            renderer.LoopMode = LottieLoopMode.Loop;
            renderer.Play();

            int framesPerLoop = Mathf.Max(
                1,
                Mathf.CeilToInt(asset.DurationSeconds * asset.FrameRate));
            bool sawVisibleOutput = HasRenderableOutput(renderer);
            for (var frame = 0; frame < framesPerLoop; frame++)
            {
                renderer.Advance(1f / asset.FrameRate);
                sawVisibleOutput |= HasRenderableOutput(renderer);
            }
            Assert.That(
                sawVisibleOutput,
                Is.True,
                $"Discovered golden input '{goldenPath}' produced no visible output in one loop.");

            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var frame = 0; frame < framesPerLoop * 2 + 1; frame++)
                renderer.Advance(1f / asset.FrameRate);
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.That(renderer.IsPlaying, Is.True);

            Object.Destroy(gameObject);
            LottieGcAccounting.AssertZeroAllocations(
                allocated,
                "Steady-state frame changes allocated managed memory.");
            yield return null;
        }

        [UnityTest]
        public IEnumerator GoldenRendererForcedManagedAdvancesTwoLoopsWithBakedAlphaMatteAndZeroGc()
        {
            LottieAsset asset = LoadRepositoryFixture();
            StringAssert.Contains("baked alpha shape track-matte", asset.ImportDiagnostic);
            var gameObject = new GameObject("Golden Forced Managed Playback Test");
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.BackendPreference = LottieBackendPreference.Managed;
            renderer.Asset = asset;
            renderer.LoopMode = LottieLoopMode.Loop;
            renderer.Play();

            Assert.That(renderer.ActiveRenderPath, Is.EqualTo(RenderPath.Mesh));
            Assert.That(renderer.OutputTexture, Is.Null);
            Assert.That(renderer.VertexCount, Is.GreaterThan(0));

            renderer.Advance(1f / asset.FrameRate);
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var frame = 0; frame < asset.BakedFrameCount * 2 + 1; frame++)
                renderer.Advance(1f / asset.FrameRate);
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.That(renderer.IsPlaying, Is.True);
            Assert.That(renderer.ActiveRenderPath, Is.EqualTo(RenderPath.Mesh));
            Assert.That(renderer.VertexCount, Is.GreaterThan(0));

            Object.Destroy(gameObject);
            LottieGcAccounting.AssertZeroAllocations(
                allocated,
                "Forced-managed steady-state playback allocated managed memory.");
            yield return null;
        }

        [UnityTest]
        public IEnumerator GoldenAssetSupportsTwentyFiveZeroGcInstances()
        {
            const int instanceCount = 25;
            LottieAsset asset = LoadRepositoryFixture();
            var managedAsset = CreateManagedCopy(asset);
            var renderers = new LottieRenderer[instanceCount];
            for (var i = 0; i < instanceCount; i++)
            {
                var gameObject = new GameObject($"Lottie Perf Instance {i:00}");
                var renderer = gameObject.AddComponent<LottieRenderer>();
                renderer.Asset = managedAsset;
                renderer.Play();
                renderer.Advance(1f / managedAsset.FrameRate);
                renderers[i] = renderer;
            }

            var sharedFrameMesh = renderers[0].MeshFilter.sharedMesh;
            var sharedMaterial = renderers[0].MeshRenderer.sharedMaterial;
            Assert.That(sharedFrameMesh, Is.Not.Null);
            Assert.That(sharedMaterial, Is.Not.Null);
            Assert.That(sharedMaterial.enableInstancing, Is.True);
            for (var instance = 1; instance < renderers.Length; instance++)
            {
                Assert.That(renderers[instance].MeshFilter.sharedMesh, Is.SameAs(sharedFrameMesh));
                Assert.That(renderers[instance].MeshRenderer.sharedMaterial, Is.SameAs(sharedMaterial));
            }

            var stopwatch = Stopwatch.StartNew();
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var frame = 0; frame < managedAsset.BakedFrameCount; frame++)
            {
                for (var instance = 0; instance < renderers.Length; instance++)
                    renderers[instance].Advance(1f / managedAsset.FrameRate);
            }
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            stopwatch.Stop();

            Assert.That(stopwatch.ElapsedMilliseconds, Is.LessThan(500));
            for (var i = 0; i < renderers.Length; i++)
                Object.Destroy(renderers[i].gameObject);
            Object.Destroy(managedAsset);
            LottieGcAccounting.AssertZeroAllocations(
                allocated,
                "The 25-instance steady-state path allocated managed memory.");
            yield return null;
        }

        [UnityTest]
        public IEnumerator ThemeChangesPreservePlaybackAndRejectUnknownIds()
        {
            var golden = LoadValidGoldenAsset();
            byte[] baked = CloneBakedIr(golden);
            byte[] source = CloneBytes(golden.SourceJsonUtf8);
            var asset = ScriptableObject.CreateInstance<LottieAsset>();
            asset.SetImportedData(
                "themed",
                "Themed Playback Test",
                golden.SourceVersion,
                golden.Width,
                golden.Height,
                golden.FrameRate,
                golden.InFrame,
                golden.OutFrame,
                RenderPath.Mesh,
                LottieFeature.None,
                "test",
                string.Empty,
                baked,
                source,
                Array.Empty<LottieMarker>(),
                Array.Empty<LottieLayerRouteInfo>(),
                "night",
                new[] { new LottieTheme("night", CloneBytes(baked), CloneBytes(source)) });
            var gameObject = new GameObject("Theme Playback Test");
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.BackendPreference = LottieBackendPreference.Managed;
            renderer.Asset = asset;
            renderer.Play();
            renderer.Advance(asset.DurationSeconds * 0.4f);
            float retainedTime = renderer.TimeSeconds;

            Assert.That(renderer.ActiveThemeId, Is.EqualTo("night"));
            renderer.ClearTheme();
            Assert.That(renderer.ActiveThemeId, Is.Empty);
            Assert.That(renderer.TimeSeconds, Is.EqualTo(retainedTime).Within(0.00001f));
            Assert.That(renderer.IsPlaying, Is.True);
            Assert.That(renderer.VertexCount, Is.GreaterThan(0));
            Assert.That(renderer.SetTheme("missing"), Is.False);
            Assert.That(renderer.ActiveThemeId, Is.Empty);
            Assert.That(renderer.SetTheme("night"), Is.True);
            Assert.That(renderer.ActiveThemeId, Is.EqualTo("night"));
            Assert.That(renderer.TimeSeconds, Is.EqualTo(retainedTime).Within(0.00001f));
            Assert.That(renderer.IsPlaying, Is.True);

            renderer.Advance(1f / asset.FrameRate);
            long before = GC.GetAllocatedBytesForCurrentThread();
            renderer.Advance(1f / asset.FrameRate);
            long steadyAllocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Object.Destroy(gameObject);
            Object.Destroy(asset);
            LottieGcAccounting.AssertZeroAllocations(
                steadyAllocated,
                "A warmed single-frame advance allocated managed memory.");
            yield return null;
        }

#if UNITY_EDITOR_OSX || UNITY_EDITOR_WIN || UNITY_EDITOR_LINUX
        [UnityTest]
        public IEnumerator NativeTypedColorBindingAppliesThroughThorVGSlots()
        {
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
            var golden = LoadValidGoldenAsset();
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
            var rejectedBinding = new LottieBinding(
                "animation:$/missing/c",
                "$/missing/c",
                "missing_color",
                -1,
                LottieBindingValueKind.Vector4,
                Vector4.zero,
                false,
                string.Empty,
                "test");
            var asset = ScriptableObject.CreateInstance<LottieAsset>();
            asset.SetImportedData(
                "native-binding",
                "Native Binding Test",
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
                CloneBakedIr(golden),
                Encoding.UTF8.GetBytes(json),
                Array.Empty<LottieMarker>(),
                Array.Empty<LottieLayerRouteInfo>(),
                string.Empty,
                Array.Empty<LottieTheme>(),
                new[] { binding });
            var gameObject = new GameObject("Native Binding Test");
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.Asset = asset;
            uint redHash = TextureHash((Texture2D)renderer.OutputTexture);

            Assert.That(renderer.TrySetBinding(binding.Id, Color.blue), Is.True);
            uint blueHash = TextureHash((Texture2D)renderer.OutputTexture);
            Assert.That(blueHash, Is.Not.EqualTo(redHash));
            Color32 strongest = StrongestPixel((Texture2D)renderer.OutputTexture);
            Assert.That(strongest.b, Is.GreaterThan(240));
            Assert.That(strongest.r, Is.LessThan(15));

            var rejectedAsset = ScriptableObject.CreateInstance<LottieAsset>();
            rejectedAsset.SetImportedData(
                "rejected-native-binding",
                "Rejected Native Binding Test",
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
                CloneBakedIr(golden),
                Encoding.UTF8.GetBytes(json),
                Array.Empty<LottieMarker>(),
                Array.Empty<LottieLayerRouteInfo>(),
                string.Empty,
                Array.Empty<LottieTheme>(),
                new[] { rejectedBinding });
            var rejectedObject = new GameObject("Rejected Native Binding State");
            var rejectedRenderer = rejectedObject.AddComponent<LottieRenderer>();
            rejectedObject.SetActive(false);
            rejectedRenderer.Asset = rejectedAsset;
            Assert.That(rejectedRenderer.TrySetBinding(rejectedBinding.Id, Color.green), Is.True);

            var directBackend = new ThorVGBackend();
            try
            {
                Assert.That(
                    directBackend.TryPrepare(renderer, asset, out string prepareFailure),
                    Is.True,
                    prepareFailure);
                uint retainedHash = TextureHash(directBackend.OutputTexture);
                Assert.That(
                    directBackend.TryApplyBindings(rejectedRenderer, out string failure),
                    Is.False);
                Assert.That(
                    failure,
                    Is.EqualTo("ThorVG rejected the generated typed binding slot data."));
                directBackend.Evaluate(asset.DurationSeconds * 0.5f);
                Assert.That(TextureHash(directBackend.OutputTexture), Is.EqualTo(retainedHash));
                Assert.That(
                    directBackend.TryApplyBindings(renderer, out string restoreFailure),
                    Is.True,
                    restoreFailure);
                directBackend.Evaluate(0f);
                Assert.That(TextureHash(directBackend.OutputTexture), Is.EqualTo(retainedHash));

                rejectedRenderer.ResetBindings();
                Assert.That(rejectedRenderer.BuildNativeBindingSlotJson(), Is.Empty);
                Assert.That(
                    directBackend.TryApplyBindings(rejectedRenderer, out string clearFailure),
                    Is.True,
                    clearFailure);
                directBackend.Evaluate(0f);
                Assert.That(TextureHash(directBackend.OutputTexture), Is.EqualTo(redHash));

                Assert.That(
                    directBackend.TryApplyBindings(renderer, out string reapplyFailure),
                    Is.True,
                    reapplyFailure);
                directBackend.Evaluate(0f);
                Assert.That(TextureHash(directBackend.OutputTexture), Is.EqualTo(retainedHash));
            }
            finally
            {
                directBackend.Dispose();
                Object.Destroy(rejectedObject);
                Object.Destroy(rejectedAsset);
            }

            renderer.Advance(1f / asset.FrameRate);
            long before = GC.GetAllocatedBytesForCurrentThread();
            renderer.Advance(1f / asset.FrameRate);
            long steadyAllocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Object.Destroy(gameObject);
            Object.Destroy(asset);
            LottieGcAccounting.AssertZeroAllocations(
                steadyAllocated,
                "A warmed single-frame advance allocated managed memory.");
            yield return null;
        }

        [UnityTest]
        public IEnumerator NativeDeferredJobsCompleteAcrossRenderersBeforeBindingMutation()
        {
            yield return null;

            const string json =
                "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":30,\"w\":32,\"h\":32," +
                "\"slots\":{},\"layers\":[{\"ddd\":0,\"ind\":1,\"ty\":4,\"nm\":\"Bound\",\"sr\":1," +
                "\"ks\":{\"o\":{\"a\":0,\"k\":100},\"r\":{\"a\":0,\"k\":0}," +
                "\"p\":{\"a\":0,\"k\":[0,0]},\"a\":{\"a\":0,\"k\":[0,0]}," +
                "\"s\":{\"a\":0,\"k\":[100,100]}},\"ao\":0,\"shapes\":[{" +
                "\"ty\":\"rc\",\"s\":{\"a\":0,\"k\":[10,10]},\"p\":{\"a\":1,\"k\":[{" +
                "\"t\":0,\"s\":[8,16],\"e\":[24,16],\"o\":{\"x\":0.333333,\"y\":0.333333}}," +
                "{\"t\":29,\"s\":[24,16],\"i\":{\"x\":0.666667,\"y\":0.666667}}]}," +
                "\"r\":{\"a\":0,\"k\":0}},{\"ty\":\"fl\"," +
                "\"c\":{\"a\":0,\"k\":[1,0,0,1],\"sid\":\"dynamic_color\"}," +
                "\"o\":{\"a\":0,\"k\":100},\"r\":1}],\"ip\":0,\"op\":30,\"st\":0,\"bm\":0}]}";
            var golden = LoadValidGoldenAsset();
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
            var asset = ScriptableObject.CreateInstance<LottieAsset>();
            asset.SetImportedData(
                "native-deferred-jobs",
                "Native Deferred Jobs Test",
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
                CloneBakedIr(golden),
                Encoding.UTF8.GetBytes(json),
                Array.Empty<LottieMarker>(),
                Array.Empty<LottieLayerRouteInfo>(),
                string.Empty,
                Array.Empty<LottieTheme>(),
                new[] { binding });
            var firstObject = new GameObject("First Deferred Native Lottie");
            var secondObject = new GameObject("Second Deferred Native Lottie");
            var first = firstObject.AddComponent<LottieRenderer>();
            var second = secondObject.AddComponent<LottieRenderer>();
            first.BackendPreference = LottieBackendPreference.Native;
            second.BackendPreference = LottieBackendPreference.Native;
            first.Asset = asset;
            second.Asset = asset;

            Assert.That(first.ActiveRenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(second.ActiveRenderPath, Is.EqualTo(RenderPath.Native));
            var firstTexture = (Texture2D)first.OutputTexture;
            var secondTexture = (Texture2D)second.OutputTexture;
            uint firstInitialHash = TextureHash(firstTexture);
            uint secondInitialHash = TextureHash(secondTexture);
            Assert.That(Time.deltaTime, Is.GreaterThan(0f));
            float speed = 0.25f / Time.deltaTime;
            first.LoopMode = LottieLoopMode.Once;
            second.LoopMode = LottieLoopMode.Once;
            first.Speed = speed;
            second.Speed = speed;
            first.Play();
            second.Play();

            first.SendMessage("Update", SendMessageOptions.RequireReceiver);
            second.SendMessage("Update", SendMessageOptions.RequireReceiver);
            Assert.That(first.TimeSeconds, Is.EqualTo(0.25f).Within(0.00001f));
            Assert.That(second.TimeSeconds, Is.EqualTo(first.TimeSeconds).Within(0.00001f));

            Assert.That(first.TrySetBinding(binding.Id, Color.blue), Is.True);
            first.SendMessage("LateUpdate", SendMessageOptions.RequireReceiver);
            second.SendMessage("LateUpdate", SendMessageOptions.RequireReceiver);
            first.Pause();
            second.Pause();

            Assert.That(TextureHash(firstTexture), Is.Not.EqualTo(firstInitialHash));
            Assert.That(TextureHash(secondTexture), Is.Not.EqualTo(secondInitialHash));
            Color32 firstStrongest = StrongestPixel(firstTexture);
            Color32 secondStrongest = StrongestPixel(secondTexture);
            Assert.That(firstStrongest.b, Is.GreaterThan(240));
            Assert.That(firstStrongest.r, Is.LessThan(15));
            Assert.That(secondStrongest.r, Is.GreaterThan(240));
            Assert.That(secondStrongest.b, Is.LessThan(15));
            int firstVisible = CountVisiblePixels(firstTexture, 0, firstTexture.width);
            int secondVisible = CountVisiblePixels(secondTexture, 0, secondTexture.width);
            Assert.That(firstVisible, Is.InRange(1, firstTexture.width * firstTexture.height - 1));
            Assert.That(secondVisible, Is.InRange(1, secondTexture.width * secondTexture.height - 1));

            Object.Destroy(firstObject);
            Object.Destroy(secondObject);
            Object.Destroy(asset);
            yield return null;
        }

        [UnityTest]
        public IEnumerator ImportedGeometryBindingAutoRoutesNativeAndUpdatesThorVGSlot()
        {
            const string path = "Assets/__BabyCheeseNativeGeometryBinding.json";
            const string json =
                "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":2,\"w\":32,\"h\":32," +
                "\"layers\":[{\"ty\":4,\"ind\":1,\"ip\":0,\"op\":2," +
                "\"ks\":{\"o\":{\"a\":0,\"k\":100},\"r\":{\"a\":0,\"k\":0}," +
                "\"p\":{\"a\":0,\"k\":[0,0]},\"a\":{\"a\":0,\"k\":[0,0]}," +
                "\"s\":{\"a\":0,\"k\":[100,100]}}," +
                "\"shapes\":[{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[16,16]}," +
                "\"s\":{\"a\":0,\"k\":[12,12],\"x\":\"data.size\"}," +
                "\"r\":{\"a\":0,\"k\":0}},{\"ty\":\"fl\"," +
                "\"c\":{\"a\":0,\"k\":[1,0,0,1]}," +
                "\"o\":{\"a\":0,\"k\":100},\"r\":1}]}]}";
            GameObject gameObject = null;
            try
            {
                File.WriteAllBytes(path, Encoding.UTF8.GetBytes(json));
                AssetDatabase.ImportAsset(
                    path,
                    ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                LottieAsset asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(path);
                Assert.That(asset, Is.Not.Null);
                Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
                Assert.That(asset.PreferredRenderPath, Is.EqualTo(RenderPath.Native));
                Assert.That(asset.Bindings.Length, Is.EqualTo(1));
                StringAssert.Contains("Auto routes 1 imported slot to Native", asset.ImportDiagnostic);

                gameObject = new GameObject("Imported Native Geometry Binding Test");
                var renderer = gameObject.AddComponent<LottieRenderer>();
                renderer.Asset = asset;
                Assert.That(renderer.ActiveRenderPath, Is.EqualTo(RenderPath.Native));
                uint baselineHash = TextureHash((Texture2D)renderer.OutputTexture);

                Assert.That(
                    renderer.TrySetBinding(asset.Bindings[0].Id, new Vector2(28f, 28f)),
                    Is.True);
                uint enlargedHash = TextureHash((Texture2D)renderer.OutputTexture);
                Assert.That(enlargedHash, Is.Not.EqualTo(baselineHash));
            }
            finally
            {
                if (gameObject != null)
                    Object.Destroy(gameObject);
                AssetDatabase.DeleteAsset(path);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator NativeRenderScaleChangesTextureResolutionWithoutChangingLogicalBounds()
        {
            const string json =
                "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":2,\"w\":64,\"h\":40," +
                "\"layers\":[{\"ty\":4,\"ind\":1,\"ip\":0,\"op\":2,\"st\":0," +
                "\"ks\":{\"o\":{\"a\":0,\"k\":100},\"r\":{\"a\":0,\"k\":0}," +
                "\"p\":{\"a\":0,\"k\":[0,0]},\"a\":{\"a\":0,\"k\":[0,0]}," +
                "\"s\":{\"a\":0,\"k\":[100,100]}},\"shapes\":[{" +
                "\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[32,20]}," +
                "\"s\":{\"a\":0,\"k\":[40,24]},\"r\":{\"a\":0,\"k\":0}},{" +
                "\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,0,0,1]}," +
                "\"o\":{\"a\":0,\"k\":100},\"r\":1}]}]}";
            var golden = LoadValidGoldenAsset();
            byte[] source = Encoding.UTF8.GetBytes(json);
            var defaultAsset = ScriptableObject.CreateInstance<LottieAsset>();
            defaultAsset.SetImportedData(
                "native-scale-default",
                "Native Scale Default Test",
                "5.12.1",
                64,
                40,
                30f,
                0f,
                2f,
                RenderPath.Native,
                LottieFeature.None,
                "test",
                string.Empty,
                CloneBakedIr(golden),
                CloneBytes(source),
                Array.Empty<LottieMarker>());
            var scaledAsset = ScriptableObject.CreateInstance<LottieAsset>();
            scaledAsset.SetImportedData(
                "native-scale-half",
                "Native Scale Half Test",
                "5.12.1",
                64,
                40,
                30f,
                0f,
                2f,
                RenderPath.Native,
                LottieFeature.None,
                "test",
                string.Empty,
                CloneBakedIr(golden),
                source,
                Array.Empty<LottieMarker>(),
                Array.Empty<LottieLayerRouteInfo>(),
                string.Empty,
                Array.Empty<LottieTheme>(),
                Array.Empty<LottieBinding>(),
                Array.Empty<byte>(),
                LottieTextPlan.Empty(),
                0.5f);
            var gameObject = new GameObject("Native Render Scale Bounds Test");
            gameObject.transform.position = new Vector3(3f, -2f, 0f);
            gameObject.transform.localScale = new Vector3(1.5f, 2f, 1f);
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.BackendPreference = LottieBackendPreference.Native;

            renderer.Asset = defaultAsset;
            Assert.That(renderer.ActiveRenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(defaultAsset.NativeRenderScale, Is.EqualTo(1f));
            Assert.That(
                defaultAsset.RequestedNativeTextureSize,
                Is.EqualTo(new Vector2Int(64, 40)));
            var fullTexture = renderer.OutputTexture as Texture2D;
            Assert.That(fullTexture, Is.Not.Null);
            Assert.That(fullTexture.width, Is.EqualTo(64));
            Assert.That(fullTexture.height, Is.EqualTo(40));
            Bounds fullLocalBounds = renderer.MeshFilter.sharedMesh.bounds;
            Bounds fullWorldBounds = renderer.MeshRenderer.bounds;
            Assert.That(fullLocalBounds.size.x, Is.EqualTo(0.64f).Within(0.00001f));
            Assert.That(fullLocalBounds.size.y, Is.EqualTo(0.4f).Within(0.00001f));
            Assert.That(fullWorldBounds.size.x, Is.EqualTo(0.96f).Within(0.00001f));
            Assert.That(fullWorldBounds.size.y, Is.EqualTo(0.8f).Within(0.00001f));

            renderer.Asset = scaledAsset;
            Assert.That(renderer.ActiveRenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(scaledAsset.NativeRenderScale, Is.EqualTo(0.5f));
            Assert.That(
                scaledAsset.RequestedNativeTextureSize,
                Is.EqualTo(new Vector2Int(32, 20)));
            var scaledTexture = renderer.OutputTexture as Texture2D;
            Assert.That(scaledTexture, Is.Not.Null);
            Assert.That(scaledTexture.width, Is.EqualTo(32));
            Assert.That(scaledTexture.height, Is.EqualTo(20));
            Bounds scaledLocalBounds = renderer.MeshFilter.sharedMesh.bounds;
            Bounds scaledWorldBounds = renderer.MeshRenderer.bounds;
            Assert.That(scaledLocalBounds.center, Is.EqualTo(fullLocalBounds.center));
            Assert.That(scaledLocalBounds.size, Is.EqualTo(fullLocalBounds.size));
            Assert.That(scaledWorldBounds.center, Is.EqualTo(fullWorldBounds.center));
            Assert.That(scaledWorldBounds.size, Is.EqualTo(fullWorldBounds.size));

            Object.Destroy(gameObject);
            Object.Destroy(defaultAsset);
            Object.Destroy(scaledAsset);
            yield return null;
        }

        [UnityTest]
        public IEnumerator NativeFramesClearTransparentAndPreviouslyDrawnPixelsAtReducedScale()
        {
            const string json =
                "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":4,\"w\":64,\"h\":32," +
                "\"layers\":[{\"ty\":4,\"ind\":1,\"ip\":1,\"op\":4,\"st\":0," +
                "\"ks\":{\"o\":{\"a\":0,\"k\":100},\"r\":{\"a\":0,\"k\":0}," +
                "\"p\":{\"a\":0,\"k\":[0,0]},\"a\":{\"a\":0,\"k\":[0,0]}," +
                "\"s\":{\"a\":0,\"k\":[100,100]}},\"shapes\":[{" +
                "\"ty\":\"rc\",\"p\":{\"a\":1,\"k\":[{" +
                "\"t\":1,\"s\":[10,16],\"e\":[54,16]," +
                "\"o\":{\"x\":0.333333,\"y\":0.333333}},{" +
                "\"t\":3,\"s\":[54,16],\"i\":{\"x\":0.666667,\"y\":0.666667}}]}," +
                "\"s\":{\"a\":0,\"k\":[12,12]},\"r\":{\"a\":0,\"k\":0}},{" +
                "\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,0,0,1]}," +
                "\"o\":{\"a\":0,\"k\":50},\"r\":1}]}]}";
            var golden = LoadValidGoldenAsset();
            var asset = ScriptableObject.CreateInstance<LottieAsset>();
            asset.SetImportedData(
                "native-clear",
                "Native Clear Test",
                "5.12.1",
                64,
                32,
                30f,
                0f,
                4f,
                RenderPath.Native,
                LottieFeature.None,
                "test",
                string.Empty,
                CloneBakedIr(golden),
                Encoding.UTF8.GetBytes(json),
                Array.Empty<LottieMarker>(),
                Array.Empty<LottieLayerRouteInfo>(),
                string.Empty,
                Array.Empty<LottieTheme>(),
                Array.Empty<LottieBinding>(),
                Array.Empty<byte>(),
                LottieTextPlan.Empty(),
                0.5f);
            var gameObject = new GameObject("Native Transparent And Dirty Clear Test");
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.BackendPreference = LottieBackendPreference.Native;
            renderer.Asset = asset;

            Assert.That(renderer.ActiveRenderPath, Is.EqualTo(RenderPath.Native));
            var texture = renderer.OutputTexture as Texture2D;
            Assert.That(texture, Is.Not.Null);
            Assert.That(texture.width, Is.EqualTo(32));
            Assert.That(texture.height, Is.EqualTo(16));
            Assert.That(HasVisiblePixels(texture), Is.False, "The inactive first frame was not transparent.");

            renderer.SeekFrame(1f);
            int firstLeftPixels = CountVisiblePixels(texture, 0, 12);
            int firstRightPixels = CountVisiblePixels(texture, 20, texture.width);
            Assert.That(firstLeftPixels, Is.GreaterThan(10));
            Assert.That(firstRightPixels, Is.Zero);
            Color32 firstStrongest = StrongestPixel(texture);
            Assert.That(firstStrongest.a, Is.InRange(120, 135));
            Assert.That(firstStrongest.r, Is.GreaterThanOrEqualTo(250));
            Assert.That(firstStrongest.g, Is.LessThanOrEqualTo(5));
            Assert.That(firstStrongest.b, Is.LessThanOrEqualTo(5));

            renderer.SeekFrame(3f);
            int movedLeftPixels = CountVisiblePixels(texture, 0, 12);
            int movedRightPixels = CountVisiblePixels(texture, 20, texture.width);
            Assert.That(movedRightPixels, Is.GreaterThan(10));
            Assert.That(
                movedLeftPixels,
                Is.Zero,
                "Pixels from the previous dirty region remained after the shape moved.");
            Color32 movedStrongest = StrongestPixel(texture);
            Assert.That(movedStrongest.a, Is.InRange(120, 135));
            Assert.That(movedStrongest.r, Is.GreaterThanOrEqualTo(250));
            Assert.That(movedStrongest.g, Is.LessThanOrEqualTo(5));
            Assert.That(movedStrongest.b, Is.LessThanOrEqualTo(5));

            Object.Destroy(gameObject);
            Object.Destroy(asset);
            yield return null;
        }

        [UnityTest]
        public IEnumerator NativeTextureUsesStraightRgbaAtReducedRenderScale()
        {
            const string json =
                "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":30,\"w\":32,\"h\":32,\"layers\":[{" +
                "\"ddd\":0,\"ind\":1,\"ty\":4,\"nm\":\"Half Alpha Red\",\"sr\":1," +
                "\"ks\":{\"o\":{\"a\":0,\"k\":100},\"r\":{\"a\":0,\"k\":0}," +
                "\"p\":{\"a\":0,\"k\":[0,0,0]},\"a\":{\"a\":0,\"k\":[0,0,0]}," +
                "\"s\":{\"a\":0,\"k\":[100,100,100]}},\"ao\":0,\"shapes\":[{" +
                "\"ty\":\"gr\",\"it\":[{\"d\":1,\"ty\":\"rc\",\"s\":{\"a\":0,\"k\":[16,16]}," +
                "\"p\":{\"a\":0,\"k\":[8,8]},\"r\":{\"a\":0,\"k\":0}},{" +
                "\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,0,0,1]},\"o\":{\"a\":0,\"k\":50},\"r\":1},{" +
                "\"ty\":\"tr\",\"p\":{\"a\":0,\"k\":[0,0]},\"a\":{\"a\":0,\"k\":[0,0]}," +
                "\"s\":{\"a\":0,\"k\":[100,100]},\"r\":{\"a\":0,\"k\":0}," +
                "\"o\":{\"a\":0,\"k\":100},\"sk\":{\"a\":0,\"k\":0},\"sa\":{\"a\":0,\"k\":0}}]}]," +
                "\"ip\":0,\"op\":30,\"st\":0,\"bm\":0}]}";
            var goldenAsset = LoadValidGoldenAsset();
            var asset = ScriptableObject.CreateInstance<LottieAsset>();
            asset.SetImportedData(
                "straight-rgba",
                "Straight RGBA Test",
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
                CloneBakedIr(goldenAsset),
                Encoding.UTF8.GetBytes(json),
                Array.Empty<LottieMarker>(),
                Array.Empty<LottieLayerRouteInfo>(),
                string.Empty,
                Array.Empty<LottieTheme>(),
                Array.Empty<LottieBinding>(),
                Array.Empty<byte>(),
                LottieTextPlan.Empty(),
                0.5f);
            var gameObject = new GameObject("Native Straight RGBA Test");
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.Asset = asset;

            Assert.That(renderer.ActiveRenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(asset.RequestedNativeTextureSize, Is.EqualTo(new Vector2Int(16, 16)));
            Assert.That(renderer.OutputTexture.width, Is.EqualTo(16));
            Assert.That(renderer.OutputTexture.height, Is.EqualTo(16));
            var pixels = ((Texture2D)renderer.OutputTexture).GetRawTextureData<Color32>();
            var strongest = default(Color32);
            for (var i = 0; i < pixels.Length; i++)
            {
                if (pixels[i].a > strongest.a)
                    strongest = pixels[i];
            }
            Assert.That(strongest.a, Is.InRange(120, 135));
            Assert.That(strongest.r, Is.GreaterThanOrEqualTo(250));
            Assert.That(strongest.g, Is.LessThanOrEqualTo(5));
            Assert.That(strongest.b, Is.LessThanOrEqualTo(5));

            Object.Destroy(gameObject);
            Object.Destroy(asset);
            yield return null;
        }

        [UnityTest]
        public IEnumerator NativeThemeSwitchPreservesScaledTextureAndLogicalBoundsWhileChangingPixels()
        {
            const string redJson =
                "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":2,\"w\":48,\"h\":32," +
                "\"layers\":[{\"ty\":4,\"ind\":1,\"ip\":0,\"op\":2,\"st\":0," +
                "\"ks\":{\"o\":{\"a\":0,\"k\":100},\"r\":{\"a\":0,\"k\":0}," +
                "\"p\":{\"a\":0,\"k\":[0,0]},\"a\":{\"a\":0,\"k\":[0,0]}," +
                "\"s\":{\"a\":0,\"k\":[100,100]}},\"shapes\":[{" +
                "\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[24,16]}," +
                "\"s\":{\"a\":0,\"k\":[32,20]},\"r\":{\"a\":0,\"k\":0}},{" +
                "\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,0,0,1]}," +
                "\"o\":{\"a\":0,\"k\":100},\"r\":1}]}]}";
            const string blueJson =
                "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":2,\"w\":48,\"h\":32," +
                "\"layers\":[{\"ty\":4,\"ind\":1,\"ip\":0,\"op\":2,\"st\":0," +
                "\"ks\":{\"o\":{\"a\":0,\"k\":100},\"r\":{\"a\":0,\"k\":0}," +
                "\"p\":{\"a\":0,\"k\":[0,0]},\"a\":{\"a\":0,\"k\":[0,0]}," +
                "\"s\":{\"a\":0,\"k\":[100,100]}},\"shapes\":[{" +
                "\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[24,16]}," +
                "\"s\":{\"a\":0,\"k\":[32,20]},\"r\":{\"a\":0,\"k\":0}},{" +
                "\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[0,0,1,1]}," +
                "\"o\":{\"a\":0,\"k\":100},\"r\":1}]}]}";
            var golden = LoadValidGoldenAsset();
            byte[] baked = CloneBakedIr(golden);
            var asset = ScriptableObject.CreateInstance<LottieAsset>();
            asset.SetImportedData(
                "native-scaled-theme",
                "Native Scaled Theme Test",
                "5.12.1",
                48,
                32,
                30f,
                0f,
                2f,
                RenderPath.Native,
                LottieFeature.None,
                "test",
                string.Empty,
                CloneBytes(baked),
                Encoding.UTF8.GetBytes(redJson),
                Array.Empty<LottieMarker>(),
                Array.Empty<LottieLayerRouteInfo>(),
                string.Empty,
                new[]
                {
                    new LottieTheme(
                        "blue",
                        CloneBytes(baked),
                        Encoding.UTF8.GetBytes(blueJson))
                },
                Array.Empty<LottieBinding>(),
                Array.Empty<byte>(),
                LottieTextPlan.Empty(),
                0.5f);
            var gameObject = new GameObject("Native Scaled Theme Test");
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.BackendPreference = LottieBackendPreference.Native;
            renderer.Asset = asset;

            Assert.That(renderer.ActiveRenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(asset.RequestedNativeTextureSize, Is.EqualTo(new Vector2Int(24, 16)));
            var redTexture = renderer.OutputTexture as Texture2D;
            Assert.That(redTexture, Is.Not.Null);
            Assert.That(redTexture.width, Is.EqualTo(24));
            Assert.That(redTexture.height, Is.EqualTo(16));
            uint redHash = TextureHash(redTexture);
            Color32 redStrongest = StrongestPixel(redTexture);
            Bounds redLocalBounds = renderer.MeshFilter.sharedMesh.bounds;
            Bounds redWorldBounds = renderer.MeshRenderer.bounds;
            Assert.That(redStrongest.r, Is.GreaterThan(240));
            Assert.That(redStrongest.b, Is.LessThan(15));

            Assert.That(renderer.SetTheme("blue"), Is.True);
            Assert.That(renderer.ActiveRenderPath, Is.EqualTo(RenderPath.Native));
            var blueTexture = renderer.OutputTexture as Texture2D;
            Assert.That(blueTexture, Is.Not.Null);
            Assert.That(blueTexture.width, Is.EqualTo(24));
            Assert.That(blueTexture.height, Is.EqualTo(16));
            Assert.That(TextureHash(blueTexture), Is.Not.EqualTo(redHash));
            Color32 blueStrongest = StrongestPixel(blueTexture);
            Assert.That(blueStrongest.r, Is.LessThan(15));
            Assert.That(blueStrongest.b, Is.GreaterThan(240));
            Assert.That(renderer.MeshFilter.sharedMesh.bounds.center, Is.EqualTo(redLocalBounds.center));
            Assert.That(renderer.MeshFilter.sharedMesh.bounds.size, Is.EqualTo(redLocalBounds.size));
            Assert.That(renderer.MeshRenderer.bounds.center, Is.EqualTo(redWorldBounds.center));
            Assert.That(renderer.MeshRenderer.bounds.size, Is.EqualTo(redWorldBounds.size));

            Object.Destroy(gameObject);
            Object.Destroy(asset);
            yield return null;
        }

        [UnityTest]
        public IEnumerator NativePeerSurvivesDisabledAndDestroyedRendererLifecycle()
        {
            yield return null;

            LottieAsset asset = LoadRepositoryFixture();
            var firstObject = new GameObject("First Native Lottie");
            var secondObject = new GameObject("Second Native Lottie");
            var first = firstObject.AddComponent<LottieRenderer>();
            var second = secondObject.AddComponent<LottieRenderer>();
            first.Asset = asset;
            second.Asset = asset;

            Assert.That(first.ActiveRenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(second.ActiveRenderPath, Is.EqualTo(RenderPath.Native));
            var secondTexture = (Texture2D)second.OutputTexture;
            uint initialSecondHash = TextureHash(secondTexture);
            Assert.That(Time.deltaTime, Is.GreaterThan(0f));
            float stepSeconds = Mathf.Min(0.25f, asset.DurationSeconds * 0.25f);
            float speed = stepSeconds / Time.deltaTime;
            first.LoopMode = LottieLoopMode.Once;
            second.LoopMode = LottieLoopMode.Once;
            first.Speed = speed;
            second.Speed = speed;
            first.Play();
            second.Play();

            first.SendMessage("Update", SendMessageOptions.RequireReceiver);
            second.SendMessage("Update", SendMessageOptions.RequireReceiver);
            Assert.That(first.TimeSeconds, Is.EqualTo(stepSeconds).Within(0.00001f));
            Assert.That(second.TimeSeconds, Is.EqualTo(stepSeconds).Within(0.00001f));

            firstObject.SetActive(false);
            Assert.That(first.OutputTexture, Is.Null);
            second.SendMessage("LateUpdate", SendMessageOptions.RequireReceiver);
            second.Pause();
            uint completedPeerHash = TextureHash(secondTexture);
            Assert.That(completedPeerHash, Is.Not.EqualTo(initialSecondHash));

            var referenceObject = new GameObject("Reference Native Lottie");
            var reference = referenceObject.AddComponent<LottieRenderer>();
            reference.Asset = asset;
            reference.SeekSeconds(stepSeconds);
            Assert.That(
                completedPeerHash,
                Is.EqualTo(TextureHash((Texture2D)reference.OutputTexture)),
                "Disposing a pending renderer changed its peer's completed output.");
            Object.DestroyImmediate(referenceObject);

            second.SeekSeconds(asset.DurationSeconds * 0.5f);
            Assert.That(TextureHash(secondTexture), Is.Not.EqualTo(completedPeerHash));

            first.Asset = null;
            first.Asset = asset;
            Assert.That(first.OutputTexture, Is.Null, "A disabled renderer recreated native resources.");

            firstObject.SetActive(true);
            Assert.That(first.ActiveRenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(first.OutputTexture, Is.Not.Null);
            first.SeekSeconds(0f);
            second.SeekSeconds(0f);
            first.Speed = speed;
            second.Speed = speed;
            first.Play();
            second.Play();

            first.SendMessage("Update", SendMessageOptions.RequireReceiver);
            second.SendMessage("Update", SendMessageOptions.RequireReceiver);
            Object.DestroyImmediate(firstObject);
            second.SendMessage("LateUpdate", SendMessageOptions.RequireReceiver);
            second.Pause();
            Assert.That(
                TextureHash(secondTexture),
                Is.EqualTo(completedPeerHash),
                "Destroying a pending renderer changed its peer's completed output.");

            second.SeekSeconds(asset.DurationSeconds * 0.5f);
            Assert.That(second.OutputTexture, Is.Not.Null);
            Assert.That(TextureHash(secondTexture), Is.Not.EqualTo(completedPeerHash));

            Object.Destroy(secondObject);
            yield return null;
        }
#endif

        [UnityTest]
        public IEnumerator ManagedPropertyReadbackUsesSubframesNonzeroInFrameAndPerInstanceState()
        {
            LottieAsset source = LoadRepositoryFixture();
            var discoveryAsset = CreateManagedCopy(source);
            var firstObject = new GameObject("First Managed Property Readback");
            var first = firstObject.AddComponent<LottieRenderer>();
            first.BackendPreference = LottieBackendPreference.Managed;
            first.Asset = discoveryAsset;
            ulong[] propertyIds = ReadPropertyIds(discoveryAsset);
            Assert.That(propertyIds.Length, Is.EqualTo(discoveryAsset.PropertyCount));
            Assert.That(
                TryFindSubframeChange(
                    first,
                    discoveryAsset,
                    propertyIds,
                    out ulong propertyId,
                    out int absoluteFrame,
                    out Vector4 expectedEarly,
                    out Vector4 expectedLate),
                Is.True,
                "The golden animation did not expose an animated LPIR value within an integer frame.");
            Assert.That(absoluteFrame, Is.GreaterThan(0));

            float shiftedOutFrame = absoluteFrame + (source.OutFrame - source.InFrame);
            var shiftedAsset = CreateManagedCopy(source, absoluteFrame, shiftedOutFrame);
            Assert.That(shiftedAsset.InFrame, Is.EqualTo(absoluteFrame));
            first.Asset = shiftedAsset;
            var secondObject = new GameObject("Second Managed Property Readback");
            var second = secondObject.AddComponent<LottieRenderer>();
            second.BackendPreference = LottieBackendPreference.Managed;
            second.Asset = shiftedAsset;

            float earlyTime = 0.2f / shiftedAsset.FrameRate;
            float lateTime = 0.8f / shiftedAsset.FrameRate;
            first.SeekSeconds(earlyTime);
            Assert.That(first.TryGetEvaluatedProperty(propertyId, out Vector4 firstEarly), Is.True);
            AssertVector4(firstEarly, expectedEarly);
            second.SeekSeconds(lateTime);
            Assert.That(second.TryGetEvaluatedProperty(propertyId, out Vector4 secondLate), Is.True);
            AssertVector4(secondLate, expectedLate);
            Assert.That((firstEarly - secondLate).sqrMagnitude, Is.GreaterThan(0.00000001f));

            Assert.That(first.TryGetEvaluatedProperty(propertyId, out Vector4 firstStillEarly), Is.True);
            AssertVector4(firstStillEarly, expectedEarly);
            Assert.That(second.TryGetEvaluatedProperty(propertyId, out Vector4 secondStillLate), Is.True);
            AssertVector4(secondStillLate, expectedLate);
            var properties = new MaterialPropertyBlock();
            first.MeshRenderer.GetPropertyBlock(properties);
            Assert.That(properties.GetFloat("_LottieFrame"), Is.Zero);
            first.SeekSeconds(lateTime);
            Assert.That(first.TryGetEvaluatedProperty(propertyId, out Vector4 firstLate), Is.True);
            AssertVector4(firstLate, expectedLate);
            first.MeshRenderer.GetPropertyBlock(properties);
            Assert.That(
                properties.GetFloat("_LottieFrame"),
                Is.Zero,
                "Subframe LPIR evaluation must occur before the integer mesh-frame early return.");

            Object.Destroy(firstObject);
            Object.Destroy(secondObject);
            Object.Destroy(discoveryAsset);
            Object.Destroy(shiftedAsset);
            yield return null;
        }

        private static ulong[] ReadPropertyIds(LottieAsset asset)
        {
            var result = new ulong[asset.PropertyCount];
            LottieGeometryArena arena = asset.AcquireGeometryArena();
            try
            {
                for (var propertyIndex = 0; propertyIndex < result.Length; propertyIndex++)
                {
                    result[propertyIndex] = LottiePropertyIr.ReadProperty(
                        arena.PropertyBytes,
                        arena.PropertyHeader,
                        propertyIndex).PropertyId;
                }
            }
            finally
            {
                asset.ReleaseGeometryArena(arena);
            }
            return result;
        }

        private static bool TryFindSubframeChange(
            LottieRenderer renderer,
            LottieAsset asset,
            ulong[] propertyIds,
            out ulong propertyId,
            out int absoluteFrame,
            out Vector4 earlyValue,
            out Vector4 lateValue)
        {
            propertyId = 0;
            absoluteFrame = 0;
            earlyValue = default;
            lateValue = default;
            var earlyValues = new Vector4[propertyIds.Length];
            int firstFrame = Mathf.Max(1, Mathf.CeilToInt(asset.InFrame));
            int lastFrame = Mathf.FloorToInt(asset.OutFrame) - 1;
            for (var frame = firstFrame; frame <= lastFrame; frame++)
            {
                renderer.SeekFrame(frame + 0.2f);
                for (var propertyIndex = 0; propertyIndex < propertyIds.Length; propertyIndex++)
                {
                    Assert.That(
                        renderer.TryGetEvaluatedProperty(
                            propertyIds[propertyIndex],
                            out earlyValues[propertyIndex]),
                        Is.True);
                }

                renderer.SeekFrame(frame + 0.8f);
                for (var propertyIndex = 0; propertyIndex < propertyIds.Length; propertyIndex++)
                {
                    Assert.That(
                        renderer.TryGetEvaluatedProperty(
                            propertyIds[propertyIndex],
                            out Vector4 candidate),
                        Is.True);
                    if ((earlyValues[propertyIndex] - candidate).sqrMagnitude <= 0.00000001f)
                        continue;
                    propertyId = propertyIds[propertyIndex];
                    absoluteFrame = frame;
                    earlyValue = earlyValues[propertyIndex];
                    lateValue = candidate;
                    return true;
                }
            }
            return false;
        }

        private static void AssertVector4(Vector4 actual, Vector4 expected)
        {
            Assert.That(actual.x, Is.EqualTo(expected.x).Within(0.00001f));
            Assert.That(actual.y, Is.EqualTo(expected.y).Within(0.00001f));
            Assert.That(actual.z, Is.EqualTo(expected.z).Within(0.00001f));
            Assert.That(actual.w, Is.EqualTo(expected.w).Within(0.00001f));
        }

        private static LottieAsset CreateManagedCopy(LottieAsset source)
        {
            return CreateManagedCopy(source, source.InFrame, source.OutFrame);
        }

        private static LottieAsset CreateManagedCopy(
            LottieAsset source,
            float importedInFrame,
            float importedOutFrame)
        {
            var copy = ScriptableObject.CreateInstance<LottieAsset>();
            copy.SetImportedData(
                source.AnimationId,
                source.AnimationName,
                source.SourceVersion,
                source.Width,
                source.Height,
                source.FrameRate,
                importedInFrame,
                importedOutFrame,
                RenderPath.Mesh,
                LottieFeature.None,
                "Managed performance-test copy",
                string.Empty,
                CloneBakedIr(source),
                CloneBytes(source.SourceJsonUtf8),
                Array.Empty<LottieMarker>(),
                Array.Empty<LottieLayerRouteInfo>(),
                string.Empty,
                Array.Empty<LottieTheme>(),
                Array.Empty<LottieBinding>(),
                CloneBytes(source.PropertyIr));
            return copy;
        }

        private static LottieAsset CreateOneSecondManagedAsset(LottieMarker[] markers)
        {
            var goldenAsset = LoadValidGoldenAsset();
            var asset = ScriptableObject.CreateInstance<LottieAsset>();
            asset.name = "Playback Test Asset";
            asset.SetImportedData(
                "playback",
                "Playback Test",
                "5.12.1",
                100,
                100,
                10f,
                0f,
                10f,
                RenderPath.Mesh,
                LottieFeature.None,
                "test",
                string.Empty,
                CloneBakedIr(goldenAsset),
                CloneBytes(goldenAsset.SourceJsonUtf8),
                markers);
            return asset;
        }

        private static void DestroyOneSecondManagedAsset(LottieAsset asset)
        {
            Object.Destroy(asset);
        }

        private static LottieAsset LoadValidGoldenAsset()
        {
            LottieAsset asset = GoldenTestAsset.LoadValid(out _);
            Assert.That(
                asset.BakedIr.Length,
                Is.GreaterThan(0),
                "Golden Lottie asset did not contain baked IR.");
            return asset;
        }

        private static LottieAsset LoadRepositoryFixture()
        {
            LottieAsset asset = GoldenTestAsset.LoadValid(out string goldenPath);
            if (!GoldenTestAsset.IsRepositoryFixture(goldenPath))
            {
                Assert.Ignore(
                    $"Repository regression requires '{GoldenTestAsset.RepositoryFixturePath}', " +
                    $"but deterministic discovery selected '{goldenPath}'.");
            }
            return asset;
        }

        private static byte[] CloneBakedIr(LottieAsset source)
        {
            Assert.That(source, Is.Not.Null);
            Assert.That(source.IsValid, Is.True, "The source Lottie asset must be a valid import.");
            Assert.That(source.BakedIr.Length, Is.GreaterThan(0), "The source Lottie asset has no baked IR.");
            return CloneBytes(source.BakedIr);
        }

        private static byte[] CloneBytes(ReadOnlySpan<byte> source)
        {
            var clone = new byte[source.Length];
            source.CopyTo(clone);
            return clone;
        }

        private static bool HasVisiblePixels(Texture2D texture)
        {
            var pixels = texture.GetRawTextureData<Color32>();
            for (var i = 0; i < pixels.Length; i++)
            {
                if (pixels[i].a != 0)
                    return true;
            }
            return false;
        }

        private static int CountVisiblePixels(Texture2D texture, int minimumX, int maximumX)
        {
            Assert.That(minimumX, Is.InRange(0, texture.width));
            Assert.That(maximumX, Is.InRange(minimumX, texture.width));
            var pixels = texture.GetRawTextureData<Color32>();
            var visible = 0;
            for (var y = 0; y < texture.height; y++)
            {
                int row = y * texture.width;
                for (var x = minimumX; x < maximumX; x++)
                {
                    if (pixels[row + x].a != 0)
                        visible++;
                }
            }
            return visible;
        }

        private static bool HasRenderableOutput(LottieRenderer renderer)
        {
            return renderer.ActiveRenderPath == RenderPath.Native
                ? renderer.OutputTexture is Texture2D texture && HasVisiblePixels(texture)
                : renderer.VertexCount > 0;
        }

        private static uint TextureHash(Texture2D texture)
        {
            var pixels = texture.GetRawTextureData<Color32>();
            var hash = 2166136261u;
            for (var i = 0; i < pixels.Length; i++)
            {
                hash = (hash ^ pixels[i].r) * 16777619u;
                hash = (hash ^ pixels[i].g) * 16777619u;
                hash = (hash ^ pixels[i].b) * 16777619u;
                hash = (hash ^ pixels[i].a) * 16777619u;
            }
            return hash;
        }

        private static Color32 StrongestPixel(Texture2D texture)
        {
            var pixels = texture.GetRawTextureData<Color32>();
            var strongest = default(Color32);
            for (var index = 0; index < pixels.Length; index++)
            {
                if (pixels[index].a > strongest.a)
                    strongest = pixels[index];
            }
            return strongest;
        }

        [UnityTest]
        public IEnumerator MarkerEventsFireWhenPlaybackCrossesMarkerTime()
        {
            var goldenAsset = LoadValidGoldenAsset();
            var asset = ScriptableObject.CreateInstance<LottieAsset>();
            asset.SetImportedData(
                "markers",
                "Marker Test",
                "5.12.1",
                100,
                100,
                10f,
                0f,
                10f,
                RenderPath.Mesh,
                LottieFeature.None,
                "test",
                string.Empty,
                CloneBakedIr(goldenAsset),
                CloneBytes(goldenAsset.SourceJsonUtf8),
                new[] { new LottieMarker("middle", 0.5f, 0.1f) });
            var gameObject = new GameObject("Marker Playback Test");
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.Asset = asset;
            var eventCount = 0;
            renderer.MarkerReached += OnMarker;
            renderer.Play();
            renderer.Advance(0.6f);

            Assert.That(eventCount, Is.EqualTo(1));

            renderer.MarkerReached -= OnMarker;
            Object.Destroy(gameObject);
            Object.Destroy(asset);
            yield return null;

            void OnMarker(LottieMarker marker)
            {
                if (marker.Name == "middle")
                    eventCount++;
            }
        }

        [UnityTest]
        public IEnumerator MarkerCallbackSeekAndPauseOwnTheFinalPlaybackState()
        {
            var asset = CreateOneSecondManagedAsset(new[]
            {
                new LottieMarker("middle", 0.5f, 0f)
            });
            var gameObject = new GameObject("Reentrant Marker Seek Test");
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.Asset = asset;
            renderer.LoopMode = LottieLoopMode.Once;
            renderer.Play();
            var eventCount = 0;
            renderer.MarkerReached += OnMarker;

            renderer.Advance(0.6f);

            Assert.That(eventCount, Is.EqualTo(1));
            Assert.That(renderer.TimeSeconds, Is.EqualTo(0.75f).Within(0.00001f));
            Assert.That(renderer.IsPlaying, Is.False);

            renderer.MarkerReached -= OnMarker;
            Object.Destroy(gameObject);
            DestroyOneSecondManagedAsset(asset);
            yield return null;

            void OnMarker(LottieMarker marker)
            {
                eventCount++;
                renderer.SeekSeconds(0.75f);
                renderer.Pause();
            }
        }

        [UnityTest]
        public IEnumerator MarkerCallbackPauseKeepsTheAdvancedTime()
        {
            var asset = CreateOneSecondManagedAsset(new[]
            {
                new LottieMarker("middle", 0.5f, 0f)
            });
            var gameObject = new GameObject("Reentrant Marker Pause Test");
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.Asset = asset;
            renderer.Play();
            renderer.MarkerReached += OnMarker;

            renderer.Advance(0.6f);

            Assert.That(renderer.TimeSeconds, Is.EqualTo(0.6f).Within(0.00001f));
            Assert.That(renderer.IsPlaying, Is.False);

            renderer.MarkerReached -= OnMarker;
            Object.Destroy(gameObject);
            DestroyOneSecondManagedAsset(asset);
            yield return null;

            void OnMarker(LottieMarker marker)
            {
                renderer.Pause();
            }
        }

        [UnityTest]
        public IEnumerator MarkerCallbackCannotRecursivelyAdvanceTheClock()
        {
            var asset = CreateOneSecondManagedAsset(new[]
            {
                new LottieMarker("middle", 0.5f, 0f)
            });
            var gameObject = new GameObject("Nested Marker Advance Test");
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.Asset = asset;
            renderer.Play();
            var eventCount = 0;
            renderer.MarkerReached += OnMarker;

            Assert.DoesNotThrow(() => renderer.Advance(0.6f));
            Assert.That(eventCount, Is.EqualTo(1));
            Assert.That(renderer.TimeSeconds, Is.EqualTo(0.6f).Within(0.00001f));

            renderer.MarkerReached -= OnMarker;
            Object.Destroy(gameObject);
            DestroyOneSecondManagedAsset(asset);
            yield return null;

            void OnMarker(LottieMarker marker)
            {
                eventCount++;
                renderer.Advance(0.6f);
            }
        }

        [UnityTest]
        public IEnumerator MarkerCallbackCanDisableRendererDuringAdvance()
        {
            var asset = CreateOneSecondManagedAsset(new[]
            {
                new LottieMarker("middle", 0.5f, 0f)
            });
            var gameObject = new GameObject("Reentrant Marker Disable Test");
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.Asset = asset;
            renderer.Play();
            renderer.MarkerReached += OnMarker;

            Assert.DoesNotThrow(() => renderer.Advance(0.6f));
            Assert.That(gameObject.activeSelf, Is.False);

            renderer.MarkerReached -= OnMarker;
            Object.Destroy(gameObject);
            DestroyOneSecondManagedAsset(asset);
            yield return null;

            void OnMarker(LottieMarker marker)
            {
                gameObject.SetActive(false);
            }
        }

        [UnityTest]
        public IEnumerator NegativeLoopAdvanceWrapsInEitherDirectionAcrossMultipleCycles()
        {
            var asset = CreateOneSecondManagedAsset(Array.Empty<LottieMarker>());
            var gameObject = new GameObject("Negative Loop Playback Test");
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.Asset = asset;
            renderer.LoopMode = LottieLoopMode.Loop;
            renderer.SeekSeconds(0.2f);
            renderer.Play();

            renderer.Advance(-0.35f);
            Assert.That(renderer.TimeSeconds, Is.EqualTo(0.85f).Within(0.00001f));

            renderer.Advance(-2.1f);
            Assert.That(renderer.TimeSeconds, Is.EqualTo(0.75f).Within(0.00001f));
            Assert.That(renderer.IsPlaying, Is.True);

            Object.Destroy(gameObject);
            DestroyOneSecondManagedAsset(asset);
            yield return null;
        }

        [UnityTest]
        public IEnumerator NegativeOnceAdvanceStopsAtTheSegmentStart()
        {
            var asset = CreateOneSecondManagedAsset(Array.Empty<LottieMarker>());
            var gameObject = new GameObject("Negative Once Playback Test");
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.Asset = asset;
            renderer.LoopMode = LottieLoopMode.Once;
            renderer.SeekSeconds(0.8f);
            renderer.Play();

            renderer.Advance(-0.3f);
            Assert.That(renderer.TimeSeconds, Is.EqualTo(0.5f).Within(0.00001f));
            Assert.That(renderer.IsPlaying, Is.True);

            renderer.Advance(-5f);
            Assert.That(renderer.TimeSeconds, Is.Zero.Within(0.00001f));
            Assert.That(renderer.IsPlaying, Is.False);

            Object.Destroy(gameObject);
            DestroyOneSecondManagedAsset(asset);
            yield return null;
        }

        [UnityTest]
        public IEnumerator OncePlaybackKeepsTheFinalManagedFrame()
        {
            var asset = CreateOneSecondManagedAsset(Array.Empty<LottieMarker>());
            var gameObject = new GameObject("Once Final Frame Playback Test");
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.Asset = asset;
            renderer.LoopMode = LottieLoopMode.Once;
            var outputMesh = renderer.MeshFilter.sharedMesh;

            Assert.That(outputMesh, Is.Not.Null);
            Assert.That(outputMesh.vertexCount, Is.GreaterThan(0));

            renderer.SeekSeconds(0.4f);
            Assert.That(renderer.MeshFilter.sharedMesh, Is.SameAs(outputMesh));
            Assert.That(outputMesh.vertexCount, Is.GreaterThan(0));
            var properties = new MaterialPropertyBlock();
            renderer.MeshRenderer.GetPropertyBlock(properties);
            Assert.That(properties.GetFloat("_LottieUseFrameSelection"), Is.EqualTo(1f));
            Assert.That(properties.GetFloat("_LottieFrame"), Is.EqualTo(4f));

            renderer.Play();

            renderer.Advance(2f);

            Assert.That(renderer.TimeSeconds, Is.EqualTo(1f).Within(0.00001f));
            Assert.That(renderer.IsPlaying, Is.False);
            Assert.That(renderer.MeshFilter.sharedMesh, Is.SameAs(outputMesh));
            Assert.That(outputMesh.vertexCount, Is.GreaterThan(0));

            Object.Destroy(gameObject);
            DestroyOneSecondManagedAsset(asset);
            yield return null;
        }

        [UnityTest]
        public IEnumerator PingPongReflectsArbitrarilyLargeSignedAdvances()
        {
            var asset = CreateOneSecondManagedAsset(Array.Empty<LottieMarker>());
            var gameObject = new GameObject("Large Ping Pong Playback Test");
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.Asset = asset;
            renderer.LoopMode = LottieLoopMode.PingPong;
            renderer.Play();

            renderer.Advance(10001.25f);
            Assert.That(renderer.TimeSeconds, Is.EqualTo(0.75f).Within(0.00001f));

            renderer.Advance(0.25f);
            Assert.That(renderer.TimeSeconds, Is.EqualTo(0.5f).Within(0.00001f));

            renderer.Advance(-3.75f);
            Assert.That(renderer.TimeSeconds, Is.EqualTo(0.25f).Within(0.00001f));

            Object.Destroy(gameObject);
            DestroyOneSecondManagedAsset(asset);
            yield return null;
        }

        [UnityTest]
        public IEnumerator SegmentPlaybackNeverEscapesItsOwnBoundaries()
        {
            var asset = CreateOneSecondManagedAsset(Array.Empty<LottieMarker>());
            var gameObject = new GameObject("Segment Boundary Playback Test");
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.Asset = asset;
            renderer.LoopMode = LottieLoopMode.Once;
            renderer.PlaySegment(0.25f, 0.75f);

            renderer.Advance(10f);
            Assert.That(renderer.TimeSeconds, Is.EqualTo(0.75f).Within(0.00001f));
            Assert.That(renderer.IsPlaying, Is.False);

            renderer.LoopMode = LottieLoopMode.Loop;
            renderer.PlaySegment(0.25f, 0.75f);
            renderer.Advance(-0.1f);
            Assert.That(renderer.TimeSeconds, Is.EqualTo(0.65f).Within(0.00001f));

            renderer.Advance(1.1f);
            Assert.That(renderer.TimeSeconds, Is.EqualTo(0.25f).Within(0.00001f));
            Assert.That(renderer.IsPlaying, Is.True);

            Object.Destroy(gameObject);
            DestroyOneSecondManagedAsset(asset);
            yield return null;
        }

        [UnityTest]
        public IEnumerator DegenerateSegmentsSeekToTheirStartAndRemainStopped()
        {
            var asset = CreateOneSecondManagedAsset(new[]
            {
                new LottieMarker("point", 0.5f, 0f)
            });
            var gameObject = new GameObject("Degenerate Segment Playback Test");
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.Asset = asset;
            renderer.Play();

            renderer.PlaySegment(0.4f, 0.4f);
            Assert.That(renderer.TimeSeconds, Is.EqualTo(0.4f).Within(0.00001f));
            Assert.That(renderer.IsPlaying, Is.False);
            renderer.Advance(0.2f);
            Assert.That(renderer.TimeSeconds, Is.EqualTo(0.4f).Within(0.00001f));
            renderer.Stop();
            Assert.That(renderer.TimeSeconds, Is.EqualTo(0.4f).Within(0.00001f));

            Assert.That(renderer.PlayMarker("point"), Is.True);
            Assert.That(renderer.TimeSeconds, Is.EqualTo(0.5f).Within(0.00001f));
            Assert.That(renderer.IsPlaying, Is.False);
            renderer.Advance(0.2f);
            Assert.That(renderer.TimeSeconds, Is.EqualTo(0.5f).Within(0.00001f));
            renderer.Stop();
            Assert.That(renderer.TimeSeconds, Is.EqualTo(0.5f).Within(0.00001f));

            renderer.PlaySegment(0.8f, 0.2f);
            Assert.That(renderer.TimeSeconds, Is.EqualTo(0.8f).Within(0.00001f));
            Assert.That(renderer.IsPlaying, Is.False);
            renderer.Advance(-0.2f);
            Assert.That(renderer.TimeSeconds, Is.EqualTo(0.8f).Within(0.00001f));
            renderer.Stop();
            Assert.That(renderer.TimeSeconds, Is.EqualTo(0.8f).Within(0.00001f));

            Object.Destroy(gameObject);
            DestroyOneSecondManagedAsset(asset);
            yield return null;
        }

        [UnityTest]
        public IEnumerator NonFinitePlaybackInputsLeaveClockAndSegmentStateUnchanged()
        {
            var asset = CreateOneSecondManagedAsset(Array.Empty<LottieMarker>());
            var gameObject = new GameObject("Non-Finite Playback Input Test");
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.Asset = asset;
            renderer.PlaySegment(0.2f, 0.8f);
            renderer.SeekSeconds(0.4f);

            renderer.SeekSeconds(float.NaN);
            renderer.SeekFrame(float.PositiveInfinity);
            renderer.SeekNormalized(float.NegativeInfinity);
            renderer.Advance(float.NaN);
            renderer.Advance(float.PositiveInfinity);
            renderer.PlaySegment(float.NaN, 0.5f);
            renderer.PlaySegment(0.5f, float.PositiveInfinity);

            Assert.That(renderer.TimeSeconds, Is.EqualTo(0.4f).Within(0.00001f));
            Assert.That(renderer.IsPlaying, Is.True);
            renderer.Stop();
            Assert.That(renderer.TimeSeconds, Is.EqualTo(0.2f).Within(0.00001f));

            Object.Destroy(gameObject);
            DestroyOneSecondManagedAsset(asset);
            yield return null;
        }

        [UnityTest]
        public IEnumerator RendererLifecycleClearsStalePlayingState()
        {
            var asset = CreateOneSecondManagedAsset(Array.Empty<LottieMarker>());
            var gameObject = new GameObject("Renderer Lifecycle Playback Test");
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.Asset = asset;
            renderer.Play();
            Assert.That(renderer.IsPlaying, Is.True);

            renderer.Asset = null;
            Assert.That(renderer.IsPlaying, Is.False);

            renderer.Asset = asset;
            renderer.Play();
            Assert.That(renderer.IsPlaying, Is.True);
            gameObject.SetActive(false);
            Assert.That(renderer.IsPlaying, Is.False);

            Object.Destroy(gameObject);
            DestroyOneSecondManagedAsset(asset);
            yield return null;
        }

        [UnityTest]
        public IEnumerator FacadeEventSubscriptionSurvivesRuntimeDisableAndReenable()
        {
            var asset = CreateOneSecondManagedAsset(new[]
            {
                new LottieMarker("middle", 0.5f, 0f)
            });
            var gameObject = new GameObject("Playback Owner Lifecycle Test");
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.PlayOnEnable = false;
            renderer.Asset = asset;
            var markerCount = 0;
            renderer.MarkerReached += OnMarker;

            for (var cycle = 0; cycle < 2; cycle++)
            {
                gameObject.SetActive(false);
                gameObject.SetActive(true);

                Assert.That(renderer.TimeSeconds, Is.Zero);
                Assert.That(renderer.IsPlaying, Is.False);
                renderer.Play();
                renderer.Advance(0.6f);
                Assert.That(renderer.TimeSeconds, Is.EqualTo(0.6f).Within(0.00001f));
                Assert.That(markerCount, Is.EqualTo(cycle + 1));
            }

            renderer.MarkerReached -= OnMarker;
            Object.Destroy(gameObject);
            DestroyOneSecondManagedAsset(asset);
            yield return null;

            void OnMarker(LottieMarker marker)
            {
                markerCount++;
            }
        }

        [UnityTest]
        public IEnumerator ReverseLoopAtTheExactStartDoesNotCrossTheEndSeamEarly()
        {
            var asset = CreateOneSecondManagedAsset(new[]
            {
                new LottieMarker("start", 0f, 0f),
                new LottieMarker("end", 1f, 0f)
            });
            var gameObject = new GameObject("Exact Reverse Loop Seam Test");
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.Asset = asset;
            renderer.LoopMode = LottieLoopMode.Loop;
            renderer.SeekSeconds(0.25f);
            var reached = new StringBuilder();
            renderer.MarkerReached += OnMarker;

            renderer.Advance(-0.25f);
            Assert.That(renderer.TimeSeconds, Is.Zero.Within(0.00001f));
            Assert.That(reached.ToString(), Is.EqualTo("start,"));

            reached.Clear();
            renderer.Advance(-0.1f);
            Assert.That(renderer.TimeSeconds, Is.EqualTo(0.9f).Within(0.00001f));
            Assert.That(reached.ToString(), Is.EqualTo("end,"));

            renderer.MarkerReached -= OnMarker;
            Object.Destroy(gameObject);
            DestroyOneSecondManagedAsset(asset);
            yield return null;

            void OnMarker(LottieMarker marker)
            {
                reached.Append(marker.Name).Append(',');
            }
        }

        [UnityTest]
        public IEnumerator MarkerReplayIsBoundedForHugeLoopAndPingPongAdvances()
        {
            const string replayWarning =
                "Marker events for Lottie asset 'Playback Test Asset' exceeded 1024 timeline traversals " +
                "in one Advance call. Remaining marker callbacks were skipped; playback time was still advanced.";
            var asset = CreateOneSecondManagedAsset(new[]
            {
                new LottieMarker("middle", 0.5f, 0f)
            });
            var gameObject = new GameObject("Bounded Marker Replay Test");
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.Asset = asset;
            var eventCount = 0;
            renderer.MarkerReached += OnMarker;

            LogAssert.Expect(LogType.Warning, replayWarning);
            renderer.LoopMode = LottieLoopMode.Loop;
            renderer.Advance(1e20f);
            Assert.That(eventCount, Is.EqualTo(1024));
            Assert.That(float.IsNaN(renderer.TimeSeconds), Is.False);
            Assert.That(float.IsInfinity(renderer.TimeSeconds), Is.False);

            renderer.LoopMode = LottieLoopMode.PingPong;
            renderer.SeekSeconds(0f);
            renderer.Advance(1e20f);
            Assert.That(eventCount, Is.EqualTo(2048));
            Assert.That(float.IsNaN(renderer.TimeSeconds), Is.False);
            Assert.That(float.IsInfinity(renderer.TimeSeconds), Is.False);

            renderer.MarkerReached -= OnMarker;
            Object.Destroy(gameObject);
            DestroyOneSecondManagedAsset(asset);
            yield return null;

            void OnMarker(LottieMarker marker)
            {
                if (marker.Name == "middle")
                    eventCount++;
            }
        }

        [UnityTest]
        public IEnumerator MarkerCallbacksUseStableChronologicalImportOrder()
        {
            var asset = CreateOneSecondManagedAsset(new[]
            {
                new LottieMarker("late", 0.9f, 0f),
                new LottieMarker("equal-first", 0.5f, 0f),
                new LottieMarker("early", 0.1f, 0f),
                new LottieMarker("equal-second", 0.5f, 0f)
            });
            var gameObject = new GameObject("Chronological Marker Playback Test");
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.Asset = asset;
            renderer.LoopMode = LottieLoopMode.Once;
            var reached = new StringBuilder();
            renderer.MarkerReached += OnMarker;

            renderer.Advance(1f);

            Assert.That(
                reached.ToString(),
                Is.EqualTo("early,equal-first,equal-second,late,"));

            reached.Clear();
            renderer.SeekSeconds(1f);
            renderer.Advance(-1f);
            Assert.That(
                reached.ToString(),
                Is.EqualTo("late,equal-first,equal-second,early,"));

            renderer.MarkerReached -= OnMarker;
            Object.Destroy(gameObject);
            DestroyOneSecondManagedAsset(asset);
            yield return null;

            void OnMarker(LottieMarker marker)
            {
                reached.Append(marker.Name).Append(',');
            }
        }

        [UnityTest]
        public IEnumerator MarkersFollowForwardReverseAndPingPongBoundaryTraversalOnce()
        {
            var asset = CreateOneSecondManagedAsset(new[]
            {
                new LottieMarker("start", 0f, 0f),
                new LottieMarker("early", 0.1f, 0f),
                new LottieMarker("middle", 0.5f, 0f),
                new LottieMarker("late", 0.9f, 0f),
                new LottieMarker("end", 1f, 0f)
            });
            var gameObject = new GameObject("Wrapped Marker Playback Test");
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.Asset = asset;
            renderer.LoopMode = LottieLoopMode.Loop;
            renderer.SeekSeconds(0.8f);
            var reached = new StringBuilder();
            renderer.MarkerReached += OnMarker;

            renderer.Advance(0.4f);
            Assert.That(reached.ToString(), Is.EqualTo("late,end,start,early,"));

            reached.Clear();
            renderer.Advance(-0.4f);
            Assert.That(reached.ToString(), Is.EqualTo("early,start,end,late,"));

            reached.Clear();
            renderer.LoopMode = LottieLoopMode.PingPong;
            renderer.SeekSeconds(0.8f);
            renderer.Advance(0.4f);
            Assert.That(reached.ToString(), Is.EqualTo("late,end,late,"));

            renderer.MarkerReached -= OnMarker;
            Object.Destroy(gameObject);
            DestroyOneSecondManagedAsset(asset);
            yield return null;

            void OnMarker(LottieMarker marker)
            {
                reached.Append(marker.Name).Append(',');
            }
        }
    }

    internal static class GoldenTestAsset
    {
        internal const string RepositoryFixturePath =
            "Assets/TestLottie/Juggling ball.lottie";
        private const string GeneratedFixturePath =
            "Assets/TestLottie/__BabyCheeseGoldenFixture.json";
        private const string GeneratedFixtureJson =
            "{\"v\":\"5.12.1\",\"nm\":\"Generated golden fixture\",\"fr\":30," +
            "\"ip\":0,\"op\":30,\"w\":32,\"h\":32,\"layers\":[{" +
            "\"ty\":4,\"ind\":1,\"ip\":0,\"op\":30,\"st\":0," +
            "\"ks\":{\"a\":{\"a\":0,\"k\":[0,0]},\"p\":{\"a\":0,\"k\":[0,0]}," +
            "\"s\":{\"a\":0,\"k\":[100,100]},\"r\":{\"a\":0,\"k\":0}," +
            "\"o\":{\"a\":0,\"k\":100}},\"shapes\":[{" +
            "\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[16,16]}," +
            "\"s\":{\"a\":0,\"k\":[16,16]},\"r\":{\"a\":0,\"k\":0}},{" +
            "\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,0,0,1]}," +
            "\"o\":{\"a\":0,\"k\":100},\"r\":1}]}]}";
        private static readonly string[] SearchRoots =
        {
            "Assets/TestLottie",
            "Assets/TestLotie",
            "Assets/test-lotie"
        };

        private static bool generatedFixture;
        private static bool generatedRoot;

        internal static string FindOrCreatePath()
        {
            if (File.Exists(RepositoryFixturePath))
                return RepositoryFixturePath;

            for (var rootIndex = 0; rootIndex < SearchRoots.Length; rootIndex++)
            {
                string root = SearchRoots[rootIndex];
                if (!Directory.Exists(root))
                    continue;
                string[] files = Directory.GetFiles(root, "*", SearchOption.TopDirectoryOnly);
                Array.Sort(files, StringComparer.Ordinal);
                for (var fileIndex = 0; fileIndex < files.Length; fileIndex++)
                {
                    if (IsSupportedExtension(files[fileIndex]))
                        return NormalizeAssetPath(files[fileIndex]);
                }
            }

            generatedRoot = !Directory.Exists(SearchRoots[0]);
            Directory.CreateDirectory(SearchRoots[0]);
            File.WriteAllText(
                GeneratedFixturePath,
                GeneratedFixtureJson,
                new UTF8Encoding(false));
            generatedFixture = true;
            return GeneratedFixturePath;
        }

        internal static LottieAsset LoadValid(out string goldenPath)
        {
            goldenPath = FindOrCreatePath();
            const ImportAssetOptions options =
                ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate;
            AssetDatabase.ImportAsset(goldenPath, options);
            LottieAsset asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(goldenPath);
            if (asset == null)
            {
                AssetDatabase.ImportAsset(goldenPath, options);
                asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(goldenPath);
            }
            if (asset == null)
            {
                throw new InvalidOperationException(
                    $"Golden Lottie input '{goldenPath}' did not import as a LottieAsset.");
            }
            if (!asset.IsValid)
            {
                throw new InvalidOperationException(
                    $"Golden Lottie input '{goldenPath}' imported invalid: " +
                    asset.ImportDiagnostic);
            }
            return asset;
        }

        internal static bool IsRepositoryFixture(string assetPath)
        {
            return string.Equals(
                assetPath,
                RepositoryFixturePath,
                StringComparison.Ordinal);
        }

        internal static void DeleteGeneratedFixture()
        {
            if (!generatedFixture)
                return;
            AssetDatabase.DeleteAsset(GeneratedFixturePath);
            generatedFixture = false;
            if (generatedRoot && Directory.Exists(SearchRoots[0]) &&
                Directory.GetFileSystemEntries(SearchRoots[0]).Length == 0)
            {
                AssetDatabase.DeleteAsset(SearchRoots[0]);
            }
            generatedRoot = false;
        }

        private static bool IsSupportedExtension(string path)
        {
            string extension = Path.GetExtension(path);
            return string.Equals(extension, ".lottie", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(extension, ".json", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(extension, ".tgs", StringComparison.OrdinalIgnoreCase);
        }

        private static string NormalizeAssetPath(string path)
        {
            return path.Replace('\\', '/');
        }
    }
}
#endif
