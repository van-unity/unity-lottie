using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using BabyCheese.Lottie.Editor;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace BabyCheese.Lottie.Tests
{
    public sealed class LottieCommunityConformanceTests
    {
        private const string FixtureRoot =
            "Packages/com.babycheese.lottie/Tests/Fixtures/Community";

        [TestCase(
            "rectangle.json",
            "211aafa835b4c986261dd1c9fc0ae7af290926b33dd6ac389ceb20f7d327590e")]
        [TestCase(
            "rectangleAnimated.json",
            "67bea38f181c8df08c76ed942eb9b1293b5f213f08020b3e9e0eb345ce441962")]
        [TestCase(
            "shape.json",
            "14289e5c0c3b0dca4e28141f27b93c4056272c6d3bc9e86959ded78d854c5964")]
        [TestCase(
            "precomp.json",
            "49a24c870ba3c135396a1f1acd71c3c96381de9c39d0b90c67ae9251ef582f31")]
        [TestCase(
            "image.json",
            "1c2ac5cc53fb4ec107e31a1c3c8504fa43055b527ca26199820e18f8aee015e5")]
        [TestCase(
            "images/img_0.jpg",
            "6ff9a9bb8695bf5a601243e43f49cff54f22f4fa7047490e57215d53f35b31b5")]
        [TestCase(
            "LICENSE",
            "d89285ddaf283fbb86be56245ce21014a0bf40e7b7359c2cffb4948870a53f88")]
        public void FixturesRemainByteForBytePinnedToTheOfficialCommit(
            string relativePath,
            string expectedSha256)
        {
            byte[] bytes = ReadFixture(relativePath);

            using var sha256 = SHA256.Create();
            string actualSha256 = BitConverter.ToString(sha256.ComputeHash(bytes))
                .Replace("-", string.Empty)
                .ToLowerInvariant();

            Assert.That(actualSha256, Is.EqualTo(expectedSha256));
        }

        [TestCase("rectangle.json")]
        [TestCase("rectangleAnimated.json")]
        [TestCase("shape.json")]
        [TestCase("precomp.json")]
        [TestCase("image.json")]
        public void JsonContainerDecodeIsDeterministicAndPreservesOfficialBytes(
            string fixtureName)
        {
            byte[] bytes = ReadFixture(fixtureName);

            LottieContainerContent first = LottieContainer.Read(".json", bytes);
            LottieContainerContent second = LottieContainer.Read("json", bytes);

            Assert.That(first.DefaultAnimationId, Is.EqualTo("animation"));
            Assert.That(second.DefaultAnimationId, Is.EqualTo("animation"));
            Assert.That(first.Animations.Count, Is.EqualTo(1));
            Assert.That(second.Animations.Count, Is.EqualTo(1));
            CollectionAssert.AreEqual(bytes, first.Animations[0].JsonUtf8);
            CollectionAssert.AreEqual(
                first.Animations[0].JsonUtf8,
                second.Animations[0].JsonUtf8);
        }

        [TestCase(
            "rectangle.json",
            "Deep Red Solid 1",
            LottieFeature.SolidLayers,
            "Native: solid layers.")]
        [TestCase(
            "rectangleAnimated.json",
            "Deep Red Solid 1",
            LottieFeature.SolidLayers,
            "Native: solid layers.")]
        [TestCase(
            "shape.json",
            "Shape Layer 1",
            LottieFeature.MergePaths |
            LottieFeature.Repeaters |
            LottieFeature.ComplexShapeGroups |
            LottieFeature.UnsupportedShapeTypes,
            "Native: merge paths, repeaters, complex shape groups, unsupported shape types.")]
        [TestCase(
            "precomp.json",
            "precomp_nested",
            LottieFeature.Precompositions,
            "Native: precompositions.")]
        [TestCase(
            "image.json",
            "profile.JPG",
            LottieFeature.Images,
            "Native: images.")]
        public void OfficialExamplesHaveStableCapabilityAndLayerRouting(
            string fixtureName,
            string layerName,
            LottieFeature expectedFeatures,
            string expectedSummary)
        {
            byte[] bytes = ReadFixture(fixtureName);

            LottieCapabilityResult first = LottieCapabilityAnalysis.AnalyzeJson(bytes);
            LottieCapabilityResult second = LottieCapabilityAnalysis.AnalyzeJson(bytes);

            Assert.That(first.RenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(first.Features, Is.EqualTo(expectedFeatures));
            Assert.That(first.Summary, Is.EqualTo(expectedSummary));
            Assert.That(second.RenderPath, Is.EqualTo(first.RenderPath));
            Assert.That(second.Features, Is.EqualTo(first.Features));
            Assert.That(second.Summary, Is.EqualTo(first.Summary));

            Assert.That(first.LayerRoutes.Length, Is.EqualTo(1));
            AssertRoute(first.LayerRoutes[0], layerName, expectedFeatures);
            AssertRoute(second.LayerRoutes[0], layerName, expectedFeatures);
        }

        [TestCase("image.json", LottieFeature.Images, "Native: images.")]
        [TestCase(
            "precomp.json",
            LottieFeature.Precompositions,
            "Native: precompositions.")]
        public void ImageAndPrecompositionExamplesRequireTheirPreciseNativeCapability(
            string fixtureName,
            LottieFeature expectedFeature,
            string expectedSummary)
        {
            LottieCapabilityResult result =
                LottieCapabilityAnalysis.AnalyzeJson(ReadFixture(fixtureName));

            Assert.That(result.RenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(result.Features, Is.EqualTo(expectedFeature));
            Assert.That(result.Summary, Is.EqualTo(expectedSummary));
            Assert.That(result.LayerRoutes.Length, Is.EqualTo(1));
            Assert.That(result.LayerRoutes[0].RenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(result.LayerRoutes[0].Features, Is.EqualTo(expectedFeature));
        }

        [Test]
        public void ShapeExampleBakesEveryManagedFallbackFrameWithGeometry()
        {
            byte[] bytes = ReadFixture("shape.json");

            LottieBakedMeshFrame[] first = LottieMeshBaker.Bake(
                JObject.Parse(Encoding.UTF8.GetString(bytes)),
                out _);
            LottieBakedMeshFrame[] second = LottieMeshBaker.Bake(
                JObject.Parse(Encoding.UTF8.GetString(bytes)),
                out _);

            Assert.That(first.Length, Is.EqualTo(25));
            Assert.That(second.Length, Is.EqualTo(first.Length));
            for (var frameIndex = 0; frameIndex < first.Length; frameIndex++)
            {
                Assert.That(
                    first[frameIndex].Vertices.Length,
                    Is.GreaterThan(0),
                    $"Managed fallback frame {frameIndex} has no vertices.");
                Assert.That(
                    first[frameIndex].Indices.Length,
                    Is.GreaterThan(0),
                    $"Managed fallback frame {frameIndex} has no triangle indices.");
            }

            byte[] firstIr = LottieBakedIrWriter.Write(first);
            byte[] secondIr = LottieBakedIrWriter.Write(second);
            CollectionAssert.AreEqual(firstIr, secondIr);
            Assert.That(
                LottieBakedIr.TryReadHeader(firstIr, out LottieBakedIrHeader header, out string error),
                Is.True,
                error);
            Assert.That(header.FrameCount, Is.EqualTo(first.Length));
            Assert.That(header.MaxVertexCount, Is.GreaterThan(0));
            Assert.That(header.MaxIndexCount, Is.GreaterThan(0));
        }

        private static byte[] ReadFixture(string relativePath)
        {
            string path = Path.Combine(FixtureRoot, relativePath);
            Assert.That(File.Exists(path), Is.True, $"Missing community fixture '{path}'.");
            return File.ReadAllBytes(path);
        }

        private static void AssertRoute(
            LottieLayerRoute route,
            string layerName,
            LottieFeature features)
        {
            Assert.That(route.CompositionSlot, Is.Zero);
            Assert.That(route.SourceArraySlot, Is.Zero);
            Assert.That(route.LayerName, Is.EqualTo(layerName));
            Assert.That(route.LayerIndex, Is.EqualTo(1));
            Assert.That(route.RenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(route.Features, Is.EqualTo(features));
        }
    }
}
