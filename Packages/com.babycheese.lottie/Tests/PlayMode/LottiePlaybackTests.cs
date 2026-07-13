#if UNITY_EDITOR
using System;
using System.Collections;
using System.Diagnostics;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;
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
            LogAssert.Expect(LogType.Warning, new Regex("requires the native path.*Rendering the baked mesh-able subset"));
            renderer.Asset = asset;
            renderer.LoopMode = LottieLoopMode.Loop;
            renderer.Play();

            renderer.Advance(1f / asset.FrameRate); // Warm Unity's mesh-property path.
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var frame = 0; frame < asset.BakedFrameCount * 2 + 1; frame++)
                renderer.Advance(1f / asset.FrameRate);
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.That(renderer.IsPlaying, Is.True);
            Assert.That(renderer.VertexCount, Is.GreaterThan(0));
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
            var renderers = new LottieRenderer[instanceCount];
            for (var i = 0; i < instanceCount; i++)
            {
                var gameObject = new GameObject($"Lottie Perf Instance {i:00}");
                var renderer = gameObject.AddComponent<LottieRenderer>();
                LogAssert.Expect(LogType.Warning, new Regex("requires the native path.*Rendering the baked mesh-able subset"));
                renderer.Asset = asset;
                renderer.Play();
                renderer.Advance(1f / asset.FrameRate);
                renderers[i] = renderer;
            }

            var stopwatch = Stopwatch.StartNew();
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var frame = 0; frame < asset.BakedFrameCount; frame++)
            {
                for (var instance = 0; instance < renderers.Length; instance++)
                    renderers[instance].Advance(1f / asset.FrameRate);
            }
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            stopwatch.Stop();

            Assert.That(allocated, Is.Zero, "The 25-instance steady-state path allocated managed memory.");
            Assert.That(stopwatch.ElapsedMilliseconds, Is.LessThan(500));
            for (var i = 0; i < renderers.Length; i++)
                Object.Destroy(renderers[i].gameObject);
            yield return null;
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
