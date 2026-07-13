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
            StringAssert.Contains("156 shape items", asset.FeatureReport);
            StringAssert.Contains("track mattes", asset.FeatureReport);
            StringAssert.Contains("TrackMattes", asset.ImportDiagnostic);
        }

        [Test]
        public void EveryGoldenFrameContainsSharedRenderableGeometry()
        {
            var asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(GoldenPath);
            Assert.That(asset, Is.Not.Null);

            var smallestFrame = int.MaxValue;
            var largestFrame = 0;
            for (var frame = 0; frame < asset.BakedFrameCount; frame++)
            {
                var mesh = asset.GetBakedFrame(frame);
                Assert.That(mesh, Is.Not.Null, $"Missing baked frame {frame}.");
                Assert.That(mesh.vertexCount, Is.GreaterThan(0), $"Frame {frame} is blank.");
                smallestFrame = Mathf.Min(smallestFrame, mesh.vertexCount);
                largestFrame = Mathf.Max(largestFrame, mesh.vertexCount);
            }

            Assert.That(smallestFrame, Is.GreaterThan(100));
            Assert.That(largestFrame, Is.GreaterThanOrEqualTo(smallestFrame));
        }
    }
}

