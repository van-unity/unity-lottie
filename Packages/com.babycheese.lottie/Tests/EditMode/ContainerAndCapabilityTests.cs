using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using BabyCheese.Lottie.Editor;
using NUnit.Framework;
using UnityEditor;

namespace BabyCheese.Lottie.Tests
{
    public sealed class ContainerAndCapabilityTests
    {
        [Test]
        public void JsonContainerAcceptsLottieSchemaAndPreservesBytes()
        {
            byte[] json = Encoding.UTF8.GetBytes(ValidAnimationJson("Direct"));

            LottieContainerContent content = LottieContainer.Read(".json", json);

            Assert.That(content.DefaultAnimationId, Is.EqualTo("animation"));
            Assert.That(content.Animations.Count, Is.EqualTo(1));
            Assert.That(content.Animations[0].Id, Is.EqualTo("animation"));
            CollectionAssert.AreEqual(json, content.Animations[0].JsonUtf8);
        }

        [Test]
        public void JsonContainerRejectsUnrelatedAndMalformedJson()
        {
            FormatException unrelated = Assert.Throws<FormatException>(() =>
                LottieContainer.Read("json", Encoding.UTF8.GetBytes("{}")));
            StringAssert.Contains("property 'v'", unrelated.Message);

            FormatException malformed = Assert.Throws<FormatException>(() =>
                LottieContainer.Read("json", Encoding.UTF8.GetBytes("{\"v\":")));
            StringAssert.Contains("malformed JSON", malformed.Message);
        }

        [Test]
        public void JsonImporterSelectorClaimsLottieAndReleasesUnrelatedJson()
        {
            const string assetPath = "Assets/__BabyCheeseLottieJsonImporterProbe.json";
            try
            {
                File.WriteAllText(assetPath, ValidAnimationJson("Importer Probe"), Encoding.UTF8);
                AssetDatabase.ImportAsset(
                    assetPath,
                    ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);

                Assert.That(AssetDatabase.GetImporterOverride(assetPath), Is.EqualTo(typeof(LottieImporter)));
                var lottieAsset = AssetDatabase.LoadAssetAtPath<LottieAsset>(assetPath);
                Assert.That(lottieAsset, Is.Not.Null);
                Assert.That(lottieAsset.IsValid, Is.True);

                File.WriteAllText(assetPath, "{\"unrelated\":true}", Encoding.UTF8);
                AssetDatabase.ImportAsset(
                    assetPath,
                    ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);

                Assert.That(AssetDatabase.GetImporterOverride(assetPath), Is.Null);
                Assert.That(AssetDatabase.LoadAssetAtPath<UnityEngine.TextAsset>(assetPath), Is.Not.Null);
            }
            finally
            {
                if (File.Exists(assetPath))
                {
                    AssetDatabase.ClearImporterOverride(assetPath);
                    AssetDatabase.DeleteAsset(assetPath);
                }
            }
        }

        [Test]
        public void TgsContainerChecksMagicAndDecodesGzip()
        {
            byte[] json = Encoding.UTF8.GetBytes(ValidAnimationJson("TGS"));
            byte[] compressed = Gzip(json);

            LottieContainerContent content = LottieContainer.Read("TGS", compressed);

            CollectionAssert.AreEqual(json, content.Animations[0].JsonUtf8);
            FormatException error = Assert.Throws<FormatException>(() =>
                LottieContainer.Read(".tgs", new byte[] { 0x50, 0x4b, 0x03, 0x04 }));
            StringAssert.Contains("magic bytes 1F 8B", error.Message);
        }

        [Test]
        public void DotLottieV1ResolvesAllAnimationsAndActiveAnimation()
        {
            string manifest =
                "{\"version\":\"1\",\"activeAnimationId\":\"two\",\"animations\":[" +
                "{\"id\":\"one\"},{\"id\":\"two\"}]}";
            byte[] archive = CreateZip(
                manifest,
                "animations/one.json", ValidAnimationJson("One"),
                "animations/two.json", ValidAnimationJson("Two"));

            LottieContainerContent content = LottieContainer.Read(".lottie", archive);

            Assert.That(content.DefaultAnimationId, Is.EqualTo("two"));
            Assert.That(content.Animations.Count, Is.EqualTo(2));
            Assert.That(content.Animations[0].Id, Is.EqualTo("one"));
            Assert.That(content.Animations[1].Id, Is.EqualTo("two"));
        }

        [Test]
        public void DotLottieV2UsesCompactDirectoryAndInitialAnimation()
        {
            string manifest =
                "{\"version\":\"2\",\"initial\":{\"animation\":\"second\"}," +
                "\"animations\":[{\"id\":\"first\"},{\"id\":\"second\"}]}";
            byte[] archive = CreateZip(
                manifest,
                "a/first.json", ValidAnimationJson("First"),
                "a/second.json", ValidAnimationJson("Second"));

            LottieContainerContent content = LottieContainer.Read(".lottie", archive);

            Assert.That(content.DefaultAnimationId, Is.EqualTo("second"));
            Assert.That(content.Animations.Count, Is.EqualTo(2));
        }

        [Test]
        public void DotLottieRejectsTraversalEntry()
        {
            string manifest = "{\"version\":\"1\",\"animations\":[{\"id\":\"safe\"}]}";
            byte[] archive = CreateZip(
                manifest,
                "animations/safe.json", ValidAnimationJson("Safe"),
                "../escape.json", ValidAnimationJson("Escape"));

            FormatException error = Assert.Throws<FormatException>(() =>
                LottieContainer.Read(".lottie", archive));

            StringAssert.Contains("unsafe path", error.Message);
        }

        [Test]
        public void DotLottieRejectsMissingDeclaredAnimation()
        {
            string manifest = "{\"version\":\"2\",\"animations\":[{\"id\":\"missing\"}]}";
            byte[] archive = CreateZip(manifest);

            FormatException error = Assert.Throws<FormatException>(() =>
                LottieContainer.Read(".lottie", archive));

            StringAssert.Contains("'a/missing.json'", error.Message);
        }

        [Test]
        public void CapabilityAnalysisKeepsMeshForSupportedFeatures()
        {
            string json =
                "{\"layers\":[{\"ty\":4,\"bm\":0,\"tt\":0,\"td\":0," +
                "\"masksProperties\":[],\"ef\":[],\"ks\":{\"p\":{\"i\":{\"x\":0.5}}}}]}";

            LottieCapabilityResult result =
                LottieCapabilityAnalysis.AnalyzeJson(Encoding.UTF8.GetBytes(json));

            Assert.That(result.RenderPath, Is.EqualTo(RenderPath.Mesh));
            Assert.That(result.Features, Is.EqualTo(LottieFeature.None));
            Assert.That(result.Summary, Is.EqualTo("Mesh: no parity-lane features detected."));
        }

        [Test]
        public void CapabilityAnalysisRecursivelyRoutesEveryParityFeature()
        {
            string json =
                "{\"layers\":[" +
                "{\"ty\":4,\"masksProperties\":[{}],\"tt\":1,\"bm\":1,\"ef\":[{}]," +
                "\"shapes\":[{\"ty\":\"gr\",\"it\":[{\"ty\":\"mm\"}]}]}," +
                "{\"ty\":4,\"td\":1},{\"ty\":5},{\"ty\":2}," +
                "{\"ty\":4,\"ks\":{\"r\":{\"x\":\"time * 2\"}}}]}";

            LottieCapabilityResult result =
                LottieCapabilityAnalysis.AnalyzeJson(Encoding.UTF8.GetBytes(json));

            LottieFeature allParityFeatures =
                LottieFeature.Masks |
                LottieFeature.TrackMattes |
                LottieFeature.MergePaths |
                LottieFeature.BlendModes |
                LottieFeature.Effects |
                LottieFeature.Text |
                LottieFeature.Images |
                LottieFeature.Expressions;
            Assert.That(result.RenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(result.Features, Is.EqualTo(allParityFeatures));
            Assert.That(
                result.Summary,
                Is.EqualTo(
                    "Native: masks, track mattes, merge paths, blend modes, effects, text, images, expressions."));
        }

        private static string ValidAnimationJson(string name)
        {
            return
                "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":48,\"w\":64,\"h\":64," +
                "\"layers\":[],\"nm\":\"" +
                name + "\"}";
        }

        private static byte[] Gzip(byte[] source)
        {
            using (var output = new MemoryStream())
            {
                using (var gzip = new GZipStream(output, CompressionMode.Compress, true))
                    gzip.Write(source, 0, source.Length);
                return output.ToArray();
            }
        }

        private static byte[] CreateZip(string manifest, params string[] entryPathAndContent)
        {
            if (entryPathAndContent.Length % 2 != 0)
                throw new ArgumentException("ZIP entries require path/content pairs.");

            using (var output = new MemoryStream())
            {
                using (var archive = new ZipArchive(output, ZipArchiveMode.Create, true))
                {
                    WriteEntry(archive, "manifest.json", manifest);
                    for (int index = 0; index < entryPathAndContent.Length; index += 2)
                        WriteEntry(archive, entryPathAndContent[index], entryPathAndContent[index + 1]);
                }

                return output.ToArray();
            }
        }

        private static void WriteEntry(ZipArchive archive, string path, string contents)
        {
            ZipArchiveEntry entry = archive.CreateEntry(path, CompressionLevel.Optimal);
            byte[] utf8 = Encoding.UTF8.GetBytes(contents);
            using (Stream stream = entry.Open())
                stream.Write(utf8, 0, utf8.Length);
        }
    }
}
