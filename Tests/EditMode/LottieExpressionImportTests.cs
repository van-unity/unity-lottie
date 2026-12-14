using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using BabyCheese.Lottie.Editor;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine.TestTools;

namespace BabyCheese.Lottie.Tests
{
    public sealed class LottieExpressionImportTests
    {
        private const string ProbePath = "Assets/__BabyCheeseExpressionProbe.tgs";

        [TearDown]
        public void DeleteProbe()
        {
            if (File.Exists(ProbePath))
                AssetDatabase.DeleteAsset(ProbePath);
        }

        [Test]
        public void PureTimeExpressionBakesDenseKeyframesAndRoutesIntegerFrameGeometryToNative()
        {
            LottieAsset asset = Import("[time * 30, 16]");

            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            Assert.That(asset.PreferredRenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(
                asset.NativeFeatures,
                Is.EqualTo(LottieFeature.IntegerFrameBakedAnimation));
            Assert.That(asset.LayerRoutes.Length, Is.EqualTo(1));
            Assert.That(asset.LayerRoutes[0].RenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(
                asset.LayerRoutes[0].Features,
                Is.EqualTo(LottieFeature.IntegerFrameBakedAnimation));
            Assert.That(asset.Bindings.Length, Is.Zero);
            StringAssert.Contains("Expressions: baked 1, bindings 0.", asset.ImportDiagnostic);
            StringAssert.Contains("integer-frame baked sampling", asset.ImportDiagnostic);
            StringAssert.Contains("$/layers/0/shapes/0/p", asset.ImportDiagnostic);
            JObject root = JObject.Parse(Encoding.UTF8.GetString(asset.SourceJsonUtf8));
            var position = (JObject)root["layers"][0]["shapes"][0]["p"];
            Assert.That(position["x"], Is.Null);
            Assert.That(position.Value<int>("a"), Is.EqualTo(1));
            Assert.That(((JArray)position["k"]).Count, Is.EqualTo(2));
        }

        [Test]
        public void RuntimeExpressionEmitsTypedSyntheticSlotBindingAndFallback()
        {
            LottieAsset asset = Import("data.position");

            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            Assert.That(asset.PreferredRenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(asset.Bindings.Length, Is.EqualTo(1));
            LottieBinding binding = asset.Bindings[0];
            Assert.That(binding.Id, Is.EqualTo("animation:$/layers/0/shapes/0/p"));
            Assert.That(binding.PropertyPath, Is.EqualTo("$/layers/0/shapes/0/p"));
            Assert.That(binding.ValueKind, Is.EqualTo(LottieBindingValueKind.Vector2));
            Assert.That(binding.NumericFallback.x, Is.EqualTo(16f));
            Assert.That(binding.NumericFallback.y, Is.EqualTo(16f));
            StringAssert.Contains("bindings 1", asset.ImportDiagnostic);
            StringAssert.Contains("Auto routes 1 imported slot to Native", asset.ImportDiagnostic);

            JObject root = JObject.Parse(Encoding.UTF8.GetString(asset.SourceJsonUtf8));
            var property = (JObject)root["layers"][0]["shapes"][0]["p"];
            Assert.That(property["x"], Is.Null);
            Assert.That(property.Value<string>("sid"), Does.StartWith("bc_expr_"));
            Assert.That(root["slots"][property.Value<string>("sid")]["p"], Is.Not.Null);
        }

        [Test]
        public void RuntimeJsonExpressionIsRejectedWithActionableDiagnostic()
        {
            const string pathValue =
                "{\"v\":[[4,4],[28,4],[28,28],[4,28]]," +
                "\"i\":[[0,0],[0,0],[0,0],[0,0]]," +
                "\"o\":[[0,0],[0,0],[0,0],[0,0]],\"c\":true}";
            string json =
                "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":2,\"w\":32,\"h\":32," +
                "\"layers\":[{\"ty\":4,\"ind\":1,\"ip\":0,\"op\":2," +
                "\"ks\":{\"o\":{\"a\":0,\"k\":100},\"r\":{\"a\":0,\"k\":0}," +
                "\"p\":{\"a\":0,\"k\":[0,0]},\"a\":{\"a\":0,\"k\":[0,0]}," +
                "\"s\":{\"a\":0,\"k\":[100,100]}}," +
                "\"shapes\":[{\"ty\":\"sh\",\"ks\":{\"a\":0,\"k\":" +
                pathValue + ",\"x\":\"data.path\"}}," +
                "{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,0,0,1]}," +
                "\"o\":{\"a\":0,\"k\":100},\"r\":1}]}]}";
            File.WriteAllBytes(ProbePath, Gzip(Encoding.UTF8.GetBytes(json)));
            const string diagnostic =
                "Animation 'animation' contains runtime JSON binding " +
                "'animation:$/layers/0/shapes/0/ks' at '$/layers/0/shapes/0/ks', but this package " +
                "has no validated raw-JSON binding API. Rewrite the expression to return a number, " +
                "vector, color, or boolean value.";
            LogAssert.Expect(UnityEngine.LogType.Error, diagnostic);
            AssetDatabase.ImportAsset(
                ProbePath,
                ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            LottieAsset asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(ProbePath);

            Assert.That(asset, Is.Not.Null);
            Assert.That(asset.IsValid, Is.False);
            StringAssert.Contains("runtime JSON binding", asset.ImportDiagnostic);
            StringAssert.Contains("no validated raw-JSON binding API", asset.ImportDiagnostic);
        }

        [Test]
        public void VerificationPreparationDrainsTheCallerThreadedExpressionBudget()
        {
            LottieAsset asset = Import("[time * 30, 16]");
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            var importer = (LottieImporter)AssetImporter.GetAtPath(ProbePath);
            Assert.That(importer, Is.Not.Null);
            LottieContainerContent container = LottieContainer.Read(
                ".tgs",
                File.ReadAllBytes(ProbePath));
            Assert.That(container.Animations.Count, Is.EqualTo(1));
            LottieContainerAnimation animation = container.Animations[0];
            byte[] resolvedJson = LottieImporter.ResolveOptimizationInput(
                ".tgs",
                ProbePath,
                animation,
                container,
                out _);

            var exhaustedBudget = 0;
            importer.PrepareOptimizationVerificationInputs(
                animation,
                JObject.Parse(Encoding.UTF8.GetString(resolvedJson)),
                container,
                ref exhaustedBudget,
                out LottieOptimizationVerificationInput demoted,
                out Dictionary<string, LottieOptimizationVerificationInput> _);
            Assert.That(
                demoted.Bindings.Length,
                Is.EqualTo(1),
                "An exhausted caller budget must demote the expression to a runtime " +
                "binding, matching what a real import with a drained container budget does.");

            var sharedBudget = LottieImporter.MaximumExpressionSampleWork;
            importer.PrepareOptimizationVerificationInputs(
                animation,
                JObject.Parse(Encoding.UTF8.GetString(resolvedJson)),
                container,
                ref sharedBudget,
                out LottieOptimizationVerificationInput baked,
                out Dictionary<string, LottieOptimizationVerificationInput> _);
            Assert.That(baked.Bindings.Length, Is.Zero, "A funded budget must bake.");
            Assert.That(
                sharedBudget,
                Is.LessThan(LottieImporter.MaximumExpressionSampleWork),
                "Preparation must drain the caller's shared budget so later animations " +
                "in the container see the same remaining budget as a real import.");
        }

        private static LottieAsset Import(string expression)
        {
            string json =
                "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":2,\"w\":32,\"h\":32," +
                "\"layers\":[{\"ty\":4,\"ind\":1,\"ip\":0,\"op\":2,\"st\":0," +
                "\"ks\":{\"o\":{\"a\":0,\"k\":100},\"r\":{\"a\":0,\"k\":0}," +
                "\"p\":{\"a\":0,\"k\":[0,0]},\"a\":{\"a\":0,\"k\":[0,0]}," +
                "\"s\":{\"a\":0,\"k\":[100,100]}}," +
                "\"shapes\":[{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[16,16],\"x\":" +
                JToken.FromObject(expression).ToString(Newtonsoft.Json.Formatting.None) +
                "},\"s\":{\"a\":0,\"k\":[16,16]},\"r\":{\"a\":0,\"k\":0}}," +
                "{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,0,0,1]}," +
                "\"o\":{\"a\":0,\"k\":100},\"r\":1}]}]}";
            File.WriteAllBytes(ProbePath, Gzip(Encoding.UTF8.GetBytes(json)));
            AssetDatabase.ImportAsset(
                ProbePath,
                ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            LottieAsset asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(ProbePath);
            Assert.That(asset, Is.Not.Null);
            return asset;
        }

        private static byte[] Gzip(byte[] source)
        {
            using var stream = new MemoryStream();
            using (var gzip = new GZipStream(stream, CompressionLevel.Optimal, true))
                gzip.Write(source, 0, source.Length);
            return stream.ToArray();
        }
    }
}
