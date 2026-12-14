using System.IO;
using System.Text;
using BabyCheese.Lottie.Editor;
using NUnit.Framework;

namespace BabyCheese.Lottie.Tests
{
    public sealed class LottieLayerRoutingTests
    {
        [OneTimeTearDown]
        public void DeleteGeneratedGoldenFixture()
        {
            GoldenTestAsset.DeleteGeneratedFixture();
        }

        [Test]
        public void GoldenRoutesOnlyTheTrackMattePairToNativeInSourceOrder()
        {
            string goldenPath = GoldenTestAsset.FindOrCreatePath();
            if (!GoldenTestAsset.IsRepositoryFixture(goldenPath))
            {
                Assert.Ignore(
                    $"Repository regression requires '{GoldenTestAsset.RepositoryFixturePath}', " +
                    $"but deterministic discovery selected '{goldenPath}'.");
            }
            byte[] archive = File.ReadAllBytes(goldenPath);
            LottieContainerContent content = LottieContainer.Read(
                Path.GetExtension(goldenPath),
                archive);
            LottieContainerAnimation animation = FindDefaultAnimation(content);

            LottieCapabilityResult result = LottieCapabilityAnalysis.AnalyzeJson(animation.JsonUtf8);
            var routes = result.LayerRoutes;

            Assert.That(result.RenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(result.Features, Is.EqualTo(LottieFeature.TrackMattes));
            Assert.That(result.Summary, Is.EqualTo("Native: track mattes."));
            Assert.That(routes.Length, Is.EqualTo(6));

            RenderPath[] expectedPaths =
            {
                RenderPath.Native,
                RenderPath.Native,
                RenderPath.Mesh,
                RenderPath.Mesh,
                RenderPath.Mesh,
                RenderPath.Mesh
            };
            string[] expectedNames =
            {
                "Shape Layer 2",
                "Shape Layer 4",
                "ball 3",
                "lace",
                "foot",
                "Shape Layer 3"
            };

            for (var sourceArraySlot = 0; sourceArraySlot < routes.Length; sourceArraySlot++)
            {
                LottieLayerRoute route = routes[sourceArraySlot];
                Assert.That(route.CompositionSlot, Is.Zero);
                Assert.That(route.SourceArraySlot, Is.EqualTo(sourceArraySlot));
                Assert.That(route.LayerName, Is.EqualTo(expectedNames[sourceArraySlot]));
                Assert.That(route.LayerIndex, Is.EqualTo(sourceArraySlot + 1));
                Assert.That(route.RenderPath, Is.EqualTo(expectedPaths[sourceArraySlot]));
                Assert.That(
                    route.Features,
                    Is.EqualTo(sourceArraySlot < 2
                        ? LottieFeature.TrackMattes
                        : LottieFeature.None));
            }
        }

        [Test]
        public void MatteConsumerPromotesItsUnmarkedProviderWithoutAffectingIndependentLayers()
        {
            const string json =
                "{\"layers\":[" +
                "{\"ty\":4,\"ind\":10,\"nm\":\"Provider\",\"shapes\":[]}," +
                "{\"ty\":4,\"ind\":20,\"nm\":\"Consumer\",\"tt\":1,\"shapes\":[]}," +
                "{\"ty\":4,\"ind\":30,\"nm\":\"Independent\",\"shapes\":[]}]}";

            LottieCapabilityResult result = Analyze(json);
            var routes = result.LayerRoutes;

            Assert.That(result.Features, Is.EqualTo(LottieFeature.TrackMattes));
            Assert.That(result.Summary, Is.EqualTo("Native: track mattes."));
            Assert.That(routes.Length, Is.EqualTo(3));
            AssertRoute(
                routes[0],
                0,
                0,
                "Provider",
                10,
                RenderPath.Native,
                LottieFeature.TrackMattes);
            AssertRoute(
                routes[1],
                0,
                1,
                "Consumer",
                20,
                RenderPath.Native,
                LottieFeature.TrackMattes);
            AssertRoute(
                routes[2],
                0,
                2,
                "Independent",
                30,
                RenderPath.Mesh,
                LottieFeature.None);
        }

        [Test]
        public void NestedNativeFeaturesPropagateTransitivelyToReferencingPrecompositions()
        {
            const string json =
                "{\"layers\":[" +
                "{\"ty\":0,\"ind\":1,\"nm\":\"Root Reference\",\"refId\":\"outer\"}]," +
                "\"assets\":[" +
                "{\"id\":\"outer\",\"layers\":[" +
                "{\"ty\":0,\"ind\":11,\"nm\":\"Nested Reference\",\"refId\":\"inner\"}]}," +
                "{\"id\":\"inner\",\"layers\":[" +
                "{\"ty\":5,\"ind\":21,\"nm\":\"Nested Text\"}]}]}";

            LottieCapabilityResult result = Analyze(json);
            var routes = result.LayerRoutes;

            LottieFeature propagated = LottieFeature.Precompositions | LottieFeature.Text;
            Assert.That(result.RenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(result.Features, Is.EqualTo(propagated));
            Assert.That(result.Summary, Is.EqualTo("Native: text, precompositions."));
            Assert.That(routes.Length, Is.EqualTo(3));
            AssertRoute(routes[0], 0, 0, "Root Reference", 1, RenderPath.Native, propagated);
            AssertRoute(routes[1], 1, 0, "Nested Reference", 11, RenderPath.Native, propagated);
            AssertRoute(routes[2], 2, 0, "Nested Text", 21, RenderPath.Native, LottieFeature.Text);
        }

        [Test]
        public void HiddenNativeTransformParentPromotesEveryDependentDescendant()
        {
            const string json =
                "{\"layers\":[" +
                "{\"ty\":5,\"ind\":1,\"nm\":\"Hidden Parent\",\"hd\":true," +
                "\"ks\":{\"p\":{\"a\":0,\"k\":[0,0],\"x\":\"time * 10\"}}}," +
                "{\"ty\":3,\"ind\":2,\"nm\":\"Hidden Intermediate\",\"hd\":true," +
                "\"parent\":1}," +
                "{\"ty\":4,\"ind\":3,\"nm\":\"Visible Grandchild\",\"parent\":2," +
                "\"shapes\":[{\"ty\":\"rc\"},{\"ty\":\"fl\"}]}," +
                "{\"ty\":4,\"ind\":4,\"nm\":\"Independent\"," +
                "\"shapes\":[{\"ty\":\"rc\"},{\"ty\":\"fl\"}]}]}";

            LottieCapabilityResult result = Analyze(json);
            var routes = result.LayerRoutes;

            Assert.That(result.Features, Is.EqualTo(LottieFeature.Expressions));
            Assert.That(result.Summary, Is.EqualTo("Native: expressions."));
            Assert.That(routes.Length, Is.EqualTo(4));
            AssertRoute(
                routes[0],
                0,
                0,
                "Hidden Parent",
                1,
                RenderPath.Native,
                LottieFeature.Expressions);
            AssertRoute(
                routes[1],
                0,
                1,
                "Hidden Intermediate",
                2,
                RenderPath.Native,
                LottieFeature.Expressions);
            AssertRoute(
                routes[2],
                0,
                2,
                "Visible Grandchild",
                3,
                RenderPath.Native,
                LottieFeature.Expressions);
            AssertRoute(
                routes[3],
                0,
                3,
                "Independent",
                4,
                RenderPath.Mesh,
                LottieFeature.None);
        }

        [Test]
        public void ParentOpacityExpressionDoesNotPromoteAChildTransform()
        {
            const string json =
                "{\"layers\":[" +
                "{\"ty\":3,\"ind\":1,\"nm\":\"Opacity Parent\"," +
                "\"ks\":{\"o\":{\"a\":0,\"k\":100,\"x\":\"time * 10\"}}}," +
                "{\"ty\":4,\"ind\":2,\"nm\":\"Child\",\"parent\":1," +
                "\"shapes\":[{\"ty\":\"rc\"},{\"ty\":\"fl\"}]}]}";

            LottieCapabilityResult result = Analyze(json);
            var routes = result.LayerRoutes;

            Assert.That(routes.Length, Is.EqualTo(2));
            AssertRoute(
                routes[0],
                0,
                0,
                "Opacity Parent",
                1,
                RenderPath.Native,
                LottieFeature.Expressions);
            AssertRoute(
                routes[1],
                0,
                1,
                "Child",
                2,
                RenderPath.Mesh,
                LottieFeature.None);
        }

        [Test]
        public void UnsupportedLayerParentPromotesItsDependentChild()
        {
            const string json =
                "{\"layers\":[" +
                "{\"ty\":6,\"ind\":1,\"nm\":\"Unsupported Parent\"}," +
                "{\"ty\":4,\"ind\":2,\"nm\":\"Child\",\"parent\":1," +
                "\"shapes\":[{\"ty\":\"rc\"},{\"ty\":\"fl\"}]}]}";

            LottieCapabilityResult result = Analyze(json);
            var routes = result.LayerRoutes;

            Assert.That(routes.Length, Is.EqualTo(2));
            AssertRoute(
                routes[0],
                0,
                0,
                "Unsupported Parent",
                1,
                RenderPath.Native,
                LottieFeature.UnsupportedLayerTypes);
            AssertRoute(
                routes[1],
                0,
                1,
                "Child",
                2,
                RenderPath.Native,
                LottieFeature.UnsupportedLayerTypes);
        }

        private static LottieCapabilityResult Analyze(string json)
        {
            return LottieCapabilityAnalysis.AnalyzeJson(Encoding.UTF8.GetBytes(json));
        }

        private static LottieContainerAnimation FindDefaultAnimation(LottieContainerContent content)
        {
            foreach (LottieContainerAnimation animation in content.Animations)
            {
                if (animation.Id == content.DefaultAnimationId)
                    return animation;
            }
            Assert.Fail($"Default animation '{content.DefaultAnimationId}' was not present in the container.");
            return default;
        }

        private static void AssertRoute(
            LottieLayerRoute route,
            int compositionSlot,
            int sourceArraySlot,
            string layerName,
            int layerIndex,
            RenderPath renderPath,
            LottieFeature features)
        {
            Assert.That(route.CompositionSlot, Is.EqualTo(compositionSlot));
            Assert.That(route.SourceArraySlot, Is.EqualTo(sourceArraySlot));
            Assert.That(route.LayerName, Is.EqualTo(layerName));
            Assert.That(route.LayerIndex, Is.EqualTo(layerIndex));
            Assert.That(route.RenderPath, Is.EqualTo(renderPath));
            Assert.That(route.Features, Is.EqualTo(features));
        }
    }
}
