using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using BabyCheese.Lottie.Editor;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;

namespace BabyCheese.Lottie.Tests
{
    public sealed class LottieThemeTests
    {
        private const string ProbePath = "Assets/__BabyCheeseThemeProbe.lottie";

        [TearDown]
        public void DeleteProbe()
        {
            if (!File.Exists(ProbePath))
                return;
            AssetDatabase.ClearImporterOverride(ProbePath);
            AssetDatabase.DeleteAsset(ProbePath);
        }

        [Test]
        public void ResolvesDefaultAndScopedThemeSlotValuesWithoutMutatingSource()
        {
            JObject source = JObject.Parse(AnimationJson());
            var animation = new LottieContainerAnimation(
                "hero",
                Utf8(AnimationJson()),
                "night",
                new[] { "night" });
            var content = new LottieContainerContent(
                "hero",
                new[] { animation },
                Array.Empty<LottieContainerResource>(),
                new[]
                {
                    new LottieContainerResource(
                        "night",
                        "t/night.json",
                        Utf8("{\"rules\":[" +
                             "{\"id\":\"brand\",\"type\":\"Color\",\"value\":[0,0,1,1]}," +
                             "{\"id\":\"ignored\",\"type\":\"Scalar\",\"animations\":[\"other\"],\"value\":25}" +
                             "]}"),
                        new[] { "hero" })
                },
                Array.Empty<LottieContainerResource>());

            LottieThemeBakeResult result = LottieThemeBaker.Bake(animation, source, content);
            JObject defaultRoot = LottieThemeBaker.ResolveSlots(
                (JObject)result.DefaultRoot.DeepClone());
            JObject nightRoot = LottieThemeBaker.ResolveSlots(
                LottieThemeBaker.BakeVariant(animation, source, content, result.Variants[0].Id));

            CollectionAssert.AreEqual(
                new[] { 1d, 0d, 0d, 1d },
                FillColor(defaultRoot));
            Assert.That(defaultRoot["slots"], Is.Null);
            Assert.That(result.Variants.Count, Is.EqualTo(1));
            Assert.That(result.Variants[0].Id, Is.EqualTo("night"));
            CollectionAssert.AreEqual(
                new[] { 0d, 0d, 1d, 1d },
                FillColor(nightRoot));
            Assert.That(source["slots"], Is.Not.Null, "The caller-owned source tree was mutated.");
        }

        [Test]
        public void RejectsThemeRulesTargetingUnknownApplicableSlots()
        {
            var animation = new LottieContainerAnimation(
                "hero",
                Utf8(AnimationJson()),
                null,
                new[] { "broken" });
            var content = new LottieContainerContent(
                "hero",
                new[] { animation },
                Array.Empty<LottieContainerResource>(),
                new[]
                {
                    new LottieContainerResource(
                        "broken",
                        "t/broken.json",
                        Utf8("{\"rules\":[{\"id\":\"missing\",\"type\":\"Color\",\"value\":[0,1,0,1]}]}"),
                        new[] { "hero" })
                },
                Array.Empty<LottieContainerResource>());

            FormatException error = Assert.Throws<FormatException>(() =>
                LottieThemeBaker.BakeVariant(
                    animation,
                    JObject.Parse(AnimationJson()),
                    content,
                    "broken"));

            StringAssert.Contains("unknown or malformed Lottie slot", error.Message);
        }

        [Test]
        public void ImporterRetainsInitialThemeAsValidatedBakedRuntimeVariant()
        {
            const string manifest =
                "{\"version\":\"2\",\"initial\":{\"animation\":\"hero\"}," +
                "\"animations\":[{\"id\":\"hero\",\"themes\":[\"night\"],\"initialTheme\":\"night\"}]," +
                "\"themes\":[{\"id\":\"night\",\"name\":\"Night\"}]}";
            const string theme =
                "{\"rules\":[{\"id\":\"brand\",\"type\":\"Color\",\"value\":[0,0,1,1]}]}";
            File.WriteAllBytes(
                ProbePath,
                CreateArchive(
                    ("manifest.json", Utf8(manifest)),
                    ("a/hero.json", Utf8(AnimationJson())),
                    ("t/night.json", Utf8(theme))));
            AssetDatabase.ImportAsset(
                ProbePath,
                ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);

            LottieAsset imported = AssetDatabase.LoadAssetAtPath<LottieAsset>(ProbePath);

            Assert.That(imported, Is.Not.Null);
            Assert.That(imported.IsValid, Is.True, imported.ImportDiagnostic);
            Assert.That(imported.InitialThemeId, Is.EqualTo("night"));
            Assert.That(imported.HasTheme("night"), Is.True);
            Assert.That(imported.HasTheme("Night"), Is.False);
            Assert.That(imported.Themes.Length, Is.EqualTo(1));
            Assert.That(imported.Themes[0].Id, Is.EqualTo("night"));
            Assert.That(imported.TextPlan, Is.Not.Null);
            Assert.That(imported.TextPlan.IsComplete, Is.True);
            Assert.That(imported.TextPlan.HasText, Is.False);
            Assert.That(imported.Themes[0].TextPlan, Is.Not.Null);
            Assert.That(imported.Themes[0].TextPlan.IsComplete, Is.True);
            Assert.That(imported.Themes[0].TextPlan.HasText, Is.False);
            Assert.That(imported.PropertyCount, Is.GreaterThan(0));
            Assert.That(imported.PropertyIr.Length, Is.GreaterThan(0));
            Assert.That(imported.Themes[0].PropertyIr.Length, Is.GreaterThan(0));
            Assert.That(
                LottiePropertyIr.ArePropertySchemasCompatible(
                    imported.PropertyIr,
                    imported.Themes[0].PropertyIr,
                    out string schemaError),
                Is.True,
                schemaError);
            CollectionAssert.AreEqual(
                new[] { 0d, 0d, 1d, 1d },
                SlotColor(JObject.Parse(Encoding.UTF8.GetString(
                    imported.Themes[0].SourceJsonUtf8))));
            CollectionAssert.AreNotEqual(
                imported.BakedIr.ToArray(),
                imported.Themes[0].BakedIr.ToArray(),
                "A color theme must produce a distinct baked vertex-color stream.");

            byte[] incompatiblePropertyIr = LottiePropertyIrWriter.WriteJson(
                "{\"layers\":[{\"ks\":{\"r\":{\"a\":0,\"k\":0}}}]}" );
            var invalid = UnityEngine.ScriptableObject.CreateInstance<LottieAsset>();
            invalid.SetImportedData(
                imported.AnimationId,
                imported.AnimationName,
                imported.SourceVersion,
                imported.Width,
                imported.Height,
                imported.FrameRate,
                imported.InFrame,
                imported.OutFrame,
                RenderPath.Mesh,
                LottieFeature.None,
                "test",
                string.Empty,
                imported.BakedIr.ToArray(),
                imported.SourceJsonUtf8.ToArray(),
                Array.Empty<LottieMarker>(),
                Array.Empty<LottieLayerRouteInfo>(),
                "broken",
                new[]
                {
                    new LottieTheme(
                        "broken",
                        imported.Themes[0].BakedIr.ToArray(),
                        imported.Themes[0].SourceJsonUtf8.ToArray(),
                        incompatiblePropertyIr)
                },
                Array.Empty<LottieBinding>(),
                imported.PropertyIr.ToArray());
            Assert.That(invalid.IsValid, Is.False, "An incompatible theme LPIR schema was accepted.");
            UnityEngine.Object.DestroyImmediate(invalid);
        }

        private static double[] FillColor(JObject root)
        {
            var color = (JArray)root["layers"][0]["shapes"][1]["c"]["k"];
            var values = new double[color.Count];
            for (var index = 0; index < values.Length; index++)
                values[index] = color[index].Value<double>();
            return values;
        }

        private static double[] SlotColor(JObject root)
        {
            var color = (JArray)root["slots"]["brand"]["p"]["k"];
            var values = new double[color.Count];
            for (var index = 0; index < values.Length; index++)
                values[index] = color[index].Value<double>();
            return values;
        }

        private static string AnimationJson()
        {
            return "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":2,\"w\":32,\"h\":32," +
                   "\"slots\":{\"brand\":{\"p\":{\"a\":0,\"k\":[1,0,0,1]}}," +
                   "\"ignored\":{\"p\":{\"a\":0,\"k\":100}}}," +
                   "\"layers\":[{\"ty\":4,\"ind\":1,\"ip\":0,\"op\":2,\"st\":0," +
                   "\"ks\":{\"o\":{\"a\":0,\"k\":100},\"r\":{\"a\":0,\"k\":0}," +
                   "\"p\":{\"a\":0,\"k\":[0,0]},\"a\":{\"a\":0,\"k\":[0,0]}," +
                   "\"s\":{\"a\":0,\"k\":[100,100]}}," +
                   "\"shapes\":[{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[16,16]}," +
                   "\"s\":{\"a\":0,\"k\":[16,16]},\"r\":{\"a\":0,\"k\":0}}," +
                   "{\"ty\":\"fl\",\"c\":{\"sid\":\"brand\"},\"o\":{\"a\":0,\"k\":100},\"r\":1}]}]}";
        }

        private static byte[] CreateArchive(params (string Path, byte[] Bytes)[] entries)
        {
            using var stream = new MemoryStream();
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, true))
            {
                for (var index = 0; index < entries.Length; index++)
                {
                    ZipArchiveEntry entry = archive.CreateEntry(
                        entries[index].Path,
                        CompressionLevel.Optimal);
                    using Stream target = entry.Open();
                    target.Write(entries[index].Bytes, 0, entries[index].Bytes.Length);
                }
            }
            return stream.ToArray();
        }

        private static byte[] Utf8(string value)
        {
            return Encoding.UTF8.GetBytes(value);
        }
    }
}
