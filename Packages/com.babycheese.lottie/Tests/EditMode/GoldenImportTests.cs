using System;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BabyCheese.Lottie.Tests
{
    public sealed class GoldenImportTests
    {
        [OneTimeTearDown]
        public void DeleteGeneratedGoldenFixture()
        {
            GoldenTestAsset.DeleteGeneratedFixture();
        }

        [Test]
        public void DiscoveredGoldenInputImportsAsValidBakedAsset()
        {
            LottieAsset asset = GoldenTestAsset.LoadValid(out string goldenPath);

            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            Assert.That(asset.Width, Is.GreaterThan(0));
            Assert.That(asset.Height, Is.GreaterThan(0));
            Assert.That(asset.FrameRate, Is.GreaterThan(0f));
            Assert.That(asset.DurationSeconds, Is.GreaterThan(0f));
            Assert.That(asset.BakedFrameCount, Is.GreaterThan(0));
            Assert.That(asset.BakedIr.Length, Is.GreaterThan(0));
            Assert.That(asset.SourceJsonUtf8.Length, Is.GreaterThan(0));
            Assert.That(asset.TextPlan, Is.Not.Null);
            foreach (UnityEngine.Object importedObject in
                     AssetDatabase.LoadAllAssetsAtPath(goldenPath))
            {
                Assert.That(
                    importedObject,
                    Is.Not.TypeOf<Mesh>(),
                    "Frame meshes must not be imported as sub-assets.");
            }
        }

        [Test]
        public void RepositoryJugglingBallImportsWithExpectedNativeRoutingAndMeshFallback()
        {
            LottieAsset asset = LoadRepositoryFixture();

            Assert.That(asset.AnimationId, Is.EqualTo("juggling-ball"));
            Assert.That(asset.SourceVersion, Is.EqualTo("5.12.1"));
            Assert.That(asset.Width, Is.EqualTo(546));
            Assert.That(asset.Height, Is.EqualTo(510));
            Assert.That(asset.FrameRate, Is.EqualTo(30f));
            Assert.That(asset.DurationSeconds, Is.EqualTo(1.6f).Within(0.0001f));
            Assert.That(asset.PreferredRenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(
                asset.NativeFeatures,
                Is.EqualTo(
                    LottieFeature.TrackMattes |
                    LottieFeature.IntegerFrameBakedAnimation));
            Assert.That(asset.BakedFrameCount, Is.EqualTo(48));
            Assert.That(asset.PropertyCount, Is.EqualTo(480));
            Assert.That(asset.TextPlan, Is.Not.Null);
            Assert.That(asset.TextPlan.IsComplete, Is.True);
            Assert.That(asset.TextPlan.HasText, Is.False);
            Assert.That(asset.BakedIr.Length, Is.GreaterThan(64));
            Assert.That(asset.LayerRoutes.Length, Is.EqualTo(6));
            Assert.That(asset.LayerRoutes[0].RenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(asset.LayerRoutes[0].Features, Is.EqualTo(LottieFeature.TrackMattes));
            Assert.That(asset.LayerRoutes[1].RenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(asset.LayerRoutes[1].Features, Is.EqualTo(LottieFeature.TrackMattes));
            Assert.That(asset.LayerRoutes[2].RenderPath, Is.EqualTo(RenderPath.Mesh));
            Assert.That(asset.LayerRoutes[2].Features, Is.EqualTo(LottieFeature.None));
            for (var layerIndex = 3; layerIndex < asset.LayerRoutes.Length; layerIndex++)
            {
                Assert.That(asset.LayerRoutes[layerIndex].RenderPath, Is.EqualTo(RenderPath.Native));
                Assert.That(
                    asset.LayerRoutes[layerIndex].Features,
                    Is.EqualTo(LottieFeature.IntegerFrameBakedAnimation));
            }
            StringAssert.Contains("156 shape items", asset.FeatureReport);
            StringAssert.Contains("track mattes", asset.FeatureReport);
            StringAssert.Contains(
                "Managed fallback baked alpha shape track-matte composition.",
                asset.ImportDiagnostic);
            StringAssert.Contains(
                "Managed fallback uses integer-frame baked sampling",
                asset.ImportDiagnostic);
            StringAssert.DoesNotContain(
                "skips parity compositing for: TrackMattes",
                asset.ImportDiagnostic);
        }

        [Test]
        public void EveryGoldenFrameContainsRenderableGeometryInTheSharedArena()
        {
            LottieAsset asset = LoadRepositoryFixture();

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
            LottieAsset asset = LoadRepositoryFixture();

            var first = asset.AcquireGeometryArena();
            var second = asset.AcquireGeometryArena();
            Assert.That(second, Is.SameAs(first));

            asset.ReleaseGeometryArena(first);
            Assert.That(second.IsCreated, Is.True);
            asset.ReleaseGeometryArena(second);
            Assert.That(second.IsCreated, Is.False);
        }

        [Test]
        public void LeaseTakenBeforeReimportIsReleasedWithoutDisturbingTheNewArena()
        {
            LottieAsset source = LoadRepositoryFixture();
            var asset = ScriptableObject.CreateInstance<LottieAsset>();
            void Import() => asset.SetImportedData(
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
                source.PropertyIr.ToArray());
            try
            {
                Import();
                LottieGeometryArena firstRenderer = asset.AcquireGeometryArena();
                LottieGeometryArena secondRenderer = asset.AcquireGeometryArena();

                Import();
                Assert.That(secondRenderer.IsCreated, Is.False);
                LottieGeometryArena reprepared = asset.AcquireGeometryArena();
                Assert.That(reprepared, Is.Not.SameAs(firstRenderer));

                Assert.DoesNotThrow(() => asset.ReleaseGeometryArena(secondRenderer));
                Assert.DoesNotThrow(() => asset.ReleaseGeometryArena(firstRenderer));
                Assert.That(reprepared.IsCreated, Is.True, "A stale lease released the new arena.");
                asset.ReleaseGeometryArena(reprepared);
                Assert.That(reprepared.IsCreated, Is.False);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(asset);
            }
        }

        [Test]
        public void CorruptSerializedPropertyIrInvalidatesTheAssetAndArenaRejectsIt()
        {
            LottieAsset source = LoadRepositoryFixture();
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
