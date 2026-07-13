#if UNITY_EDITOR
using System;
using System.Collections;
using System.Diagnostics;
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
        private const string GoldenPath = "Assets/TestLottie/Juggling ball.lottie";

        [UnityTest]
        public IEnumerator GoldenRendererAdvancesTwoLoopsWithoutExceptionsOrManagedAllocations()
        {
            var asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(GoldenPath);
            Assert.That(asset, Is.Not.Null);
            var gameObject = new GameObject("Golden Lottie Playback Test");
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.Asset = asset;
            renderer.LoopMode = LottieLoopMode.Loop;
            renderer.Play();

            Assert.That(renderer.ActiveRenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(renderer.OutputTexture, Is.Not.Null);
            Assert.That(HasVisiblePixels((Texture2D)renderer.OutputTexture), Is.True);

            renderer.Advance(1f / asset.FrameRate); // Warm the native render and texture-upload path.
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var frame = 0; frame < asset.BakedFrameCount * 2 + 1; frame++)
                renderer.Advance(1f / asset.FrameRate);
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.That(renderer.IsPlaying, Is.True);
            Assert.That(renderer.VertexCount, Is.GreaterThan(0));
            Assert.That(HasVisiblePixels((Texture2D)renderer.OutputTexture), Is.True);
            Assert.That(allocated, Is.Zero, "Steady-state frame changes allocated managed memory.");

            Object.Destroy(gameObject);
            yield return null;
        }

        [UnityTest]
        public IEnumerator GoldenAssetSupportsTwentyFiveZeroGcInstances()
        {
            const int instanceCount = 25;
            var asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(GoldenPath);
            Assert.That(asset, Is.Not.Null);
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

            var stopwatch = Stopwatch.StartNew();
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var frame = 0; frame < managedAsset.BakedFrameCount; frame++)
            {
                for (var instance = 0; instance < renderers.Length; instance++)
                    renderers[instance].Advance(1f / managedAsset.FrameRate);
            }
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            stopwatch.Stop();

            Assert.That(allocated, Is.Zero, "The 25-instance steady-state path allocated managed memory.");
            Assert.That(stopwatch.ElapsedMilliseconds, Is.LessThan(500));
            for (var i = 0; i < renderers.Length; i++)
                Object.Destroy(renderers[i].gameObject);
            Object.Destroy(managedAsset);
            yield return null;
        }

#if UNITY_EDITOR_OSX
        [UnityTest]
        public IEnumerator NativeTextureUsesStraightRgbaForLinearSpacePremultiplication()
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
                Array.Empty<Mesh>(),
                Encoding.UTF8.GetBytes(json),
                Array.Empty<LottieMarker>());
            var gameObject = new GameObject("Native Straight RGBA Test");
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.Asset = asset;

            Assert.That(renderer.ActiveRenderPath, Is.EqualTo(RenderPath.Native));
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
        public IEnumerator NativePeerSurvivesDisabledAndDestroyedRendererLifecycle()
        {
            var asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(GoldenPath);
            Assert.That(asset, Is.Not.Null);
            var firstObject = new GameObject("First Native Lottie");
            var secondObject = new GameObject("Second Native Lottie");
            var first = firstObject.AddComponent<LottieRenderer>();
            var second = secondObject.AddComponent<LottieRenderer>();
            first.Asset = asset;
            second.Asset = asset;

            Assert.That(first.ActiveRenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(second.ActiveRenderPath, Is.EqualTo(RenderPath.Native));
            var initialSecondHash = TextureHash((Texture2D)second.OutputTexture);

            firstObject.SetActive(false);
            Assert.That(first.OutputTexture, Is.Null);
            first.Asset = null;
            first.Asset = asset;
            Assert.That(first.OutputTexture, Is.Null, "A disabled renderer recreated native resources.");

            firstObject.SetActive(true);
            Assert.That(first.ActiveRenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(first.OutputTexture, Is.Not.Null);
            Object.Destroy(firstObject);
            yield return null;

            second.SeekSeconds(asset.DurationSeconds * 0.5f);
            Assert.That(second.OutputTexture, Is.Not.Null);
            Assert.That(TextureHash((Texture2D)second.OutputTexture), Is.Not.EqualTo(initialSecondHash));

            Object.Destroy(secondObject);
            yield return null;
        }
#endif

        private static LottieAsset CreateManagedCopy(LottieAsset source)
        {
            var frames = new Mesh[source.BakedFrameCount];
            for (var i = 0; i < frames.Length; i++)
                frames[i] = source.GetBakedFrame(i);

            var copy = ScriptableObject.CreateInstance<LottieAsset>();
            copy.SetImportedData(
                source.AnimationId,
                source.AnimationName,
                source.SourceVersion,
                source.Width,
                source.Height,
                source.FrameRate,
                source.InFrame,
                source.OutFrame,
                RenderPath.Mesh,
                LottieFeature.None,
                "Managed performance-test copy",
                string.Empty,
                frames,
                new byte[] { 1 },
                Array.Empty<LottieMarker>());
            return copy;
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

        [UnityTest]
        public IEnumerator MarkerEventsFireWhenPlaybackCrossesMarkerTime()
        {
            var mesh = new Mesh { name = "Marker Test Mesh" };
            mesh.vertices = new[] { Vector3.zero, Vector3.right, Vector3.up };
            mesh.triangles = new[] { 0, 1, 2 };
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
                new[] { mesh },
                new byte[] { 1 },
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
            Object.Destroy(mesh);
            yield return null;

            void OnMarker(LottieMarker marker)
            {
                if (marker.Name == "middle")
                    eventCount++;
            }
        }
    }
}
#endif
