using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BabyCheese.Lottie.Tests
{
    public sealed class GoldenImportTests
    {
        private const string GoldenPath = "Assets/TestLottie/Juggling ball.lottie";

        [Test]
        public void GoldenDotLottieImportsAsValidNativeRoutedAssetWithMeshFallback()
        {
            var asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(GoldenPath);

            Assert.That(asset, Is.Not.Null);
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            Assert.That(asset.AnimationId, Is.EqualTo("juggling-ball"));
            Assert.That(asset.SourceVersion, Is.EqualTo("5.12.1"));
            Assert.That(asset.Width, Is.EqualTo(546));
            Assert.That(asset.Height, Is.EqualTo(510));
            Assert.That(asset.FrameRate, Is.EqualTo(30f));
            Assert.That(asset.DurationSeconds, Is.EqualTo(1.6f).Within(0.0001f));
            Assert.That(asset.PreferredRenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(asset.NativeFeatures, Is.EqualTo(LottieFeature.TrackMattes));
            Assert.That(asset.BakedFrameCount, Is.EqualTo(48));
            Assert.That(asset.PropertyCount, Is.EqualTo(480));
            Assert.That(asset.TextPlan, Is.Not.Null);
            Assert.That(asset.TextPlan.IsComplete, Is.True);
            Assert.That(asset.TextPlan.HasText, Is.False);
            Assert.That(asset.BakedIr.Length, Is.GreaterThan(64));
            Assert.That(asset.LayerRoutes.Length, Is.EqualTo(6));
            Assert.That(asset.LayerRoutes[0].RenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(asset.LayerRoutes[1].RenderPath, Is.EqualTo(RenderPath.Native));
            for (var layerIndex = 2; layerIndex < asset.LayerRoutes.Length; layerIndex++)
                Assert.That(asset.LayerRoutes[layerIndex].RenderPath, Is.EqualTo(RenderPath.Mesh));
            foreach (var importedObject in AssetDatabase.LoadAllAssetsAtPath(GoldenPath))
                Assert.That(importedObject, Is.Not.TypeOf<Mesh>(), "Frame meshes must not be imported as sub-assets.");
            StringAssert.Contains("156 shape items", asset.FeatureReport);
            StringAssert.Contains("track mattes", asset.FeatureReport);
            StringAssert.Contains(
                "Managed fallback baked alpha shape track-matte composition.",
                asset.ImportDiagnostic);
            StringAssert.DoesNotContain(
                "skips parity compositing for: TrackMattes",
                asset.ImportDiagnostic);
        }

        [Test]
        public void EveryGoldenFrameContainsRenderableGeometryInTheSharedArena()
        {
            var asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(GoldenPath);
            Assert.That(asset, Is.Not.Null);

            var smallestFrame = int.MaxValue;
            var largestFrame = 0;
            var arena = asset.AcquireGeometryArena();
            try
            {
                for (var frameIndex = 0; frameIndex < asset.BakedFrameCount; frameIndex++)
                {
                    var frame = LottieBakedIr.ReadFrame(arena.Bytes, arena.Header, frameIndex);
                    Assert.That(frame.VertexCount, Is.GreaterThan(0), $"Frame {frameIndex} is blank.");
                    Assert.That(frame.IndexCount, Is.GreaterThan(0), $"Frame {frameIndex} has no triangles.");
                    smallestFrame = Mathf.Min(smallestFrame, frame.VertexCount);
                    largestFrame = Mathf.Max(largestFrame, frame.VertexCount);
                }
            }
            finally
            {
                asset.ReleaseGeometryArena(arena);
            }

            Assert.That(smallestFrame, Is.GreaterThan(100));
            Assert.That(largestFrame, Is.GreaterThanOrEqualTo(smallestFrame));
        }

        [Test]
        public void GeometryArenaIsSharedUntilTheFinalLeaseIsReleased()
        {
            var asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(GoldenPath);
            Assert.That(asset, Is.Not.Null);

            var first = asset.AcquireGeometryArena();
            var second = asset.AcquireGeometryArena();
            Assert.That(second, Is.SameAs(first));

            asset.ReleaseGeometryArena(first);
            Assert.That(second.IsCreated, Is.True);
            asset.ReleaseGeometryArena(second);
            Assert.That(second.IsCreated, Is.False);
        }

        [Test]
        public void CorruptSerializedPropertyIrInvalidatesTheAssetAndArenaRejectsIt()
        {
            var source = AssetDatabase.LoadAssetAtPath<LottieAsset>(GoldenPath);
            Assert.That(source, Is.Not.Null);
            byte[] corrupt = source.PropertyIr.ToArray();
            Assert.That(corrupt.Length, Is.GreaterThan(LottiePropertyIr.HeaderSize));
            corrupt[0] ^= 0xff;

            var rejected = ScriptableObject.CreateInstance<LottieAsset>();
            rejected.SetImportedData(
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
                "test",
                string.Empty,
                source.BakedIr.ToArray(),
                source.SourceJsonUtf8.ToArray(),
                Array.Empty<LottieMarker>(),
                Array.Empty<LottieLayerRouteInfo>(),
                string.Empty,
                Array.Empty<LottieTheme>(),
                Array.Empty<LottieBinding>(),
                corrupt);

            Assert.That(rejected.IsValid, Is.False);
            Assert.That(rejected.PropertyCount, Is.Zero);
            Assert.That(
                () => new LottieGeometryArena(source.BakedIr.ToArray(), corrupt),
                Throws.TypeOf<FormatException>());
            UnityEngine.Object.DestroyImmediate(rejected);
        }
    }
}
