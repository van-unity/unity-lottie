using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using BabyCheese.Lottie.Editor;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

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
        public void JsonSnifferRequiresCompleteTypedLottieRoot()
        {
            Assert.That(
                LottieContainer.LooksLikeLottieJson(
                    Encoding.UTF8.GetBytes(ValidAnimationJson("Sniffed"))),
                Is.True);

            string[] requiredProperties = { "v", "fr", "ip", "op", "w", "h", "layers" };
            JToken[] wrongTypes =
            {
                new JValue(5.12),
                new JValue("30"),
                new JValue(false),
                new JObject(),
                new JArray(),
                JValue.CreateNull(),
                new JObject()
            };
            for (var index = 0; index < requiredProperties.Length; index++)
            {
                JObject root = JObject.Parse(ValidAnimationJson("Wrong Type"));
                root[requiredProperties[index]] = wrongTypes[index];

                Assert.That(
                    LottieContainer.LooksLikeLottieJson(
                        Encoding.UTF8.GetBytes(root.ToString(Newtonsoft.Json.Formatting.None))),
                    Is.False,
                    $"Property '{requiredProperties[index]}' had the wrong JSON type.");
            }

            Assert.That(
                LottieContainer.LooksLikeLottieJson(
                    Encoding.UTF8.GetBytes(
                        "{\"v\":\"5.12\",\"fr\":30,\"ip\":0,\"layers\":[]}")),
                Is.False,
                "A partial Lottie signature must not be claimed.");
            Assert.That(
                LottieContainer.LooksLikeLottieJson(
                    Encoding.UTF8.GetBytes("{\"unrelated\":true,\"layers\":[]}")),
                Is.False);
        }

        [Test]
        public void JsonSnifferRejectsMalformedAndInvalidUtf8()
        {
            Assert.That(
                LottieContainer.LooksLikeLottieJson(
                    Encoding.UTF8.GetBytes(
                        "{\"v\":\"5.12\",\"fr\":30,\"ip\":0,\"op\":60,\"w\":64," +
                        "\"h\":64,\"layers\":[]")),
                Is.False,
                "Truncated JSON must not be claimed.");
            Assert.That(
                LottieContainer.LooksLikeLottieJson(
                    Encoding.UTF8.GetBytes(ValidAnimationJson("First") + "{}")),
                Is.False,
                "Multiple JSON root values must not be claimed.");

            byte[] invalidUtf8 = Encoding.UTF8.GetBytes(ValidAnimationJson("Invalid UTF-8"));
            int invalidByteIndex = Array.IndexOf(invalidUtf8, (byte)'I');
            Assert.That(invalidByteIndex, Is.GreaterThanOrEqualTo(0));
            invalidUtf8[invalidByteIndex] = 0xff;

            Assert.That(
                LottieContainer.LooksLikeLottieJson(invalidUtf8),
                Is.False,
                "Invalid UTF-8 must not be claimed.");
        }

        [Test]
        public void RawSourceBudgetRejectsOversizedFileBeforeReadingIt()
        {
            string path = Path.Combine(
                Path.GetTempPath(),
                "BabyCheeseLottieOversized-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
                    stream.SetLength(LottieContainer.MaximumSourceBytes + 1L);

                FormatException error = Assert.Throws<FormatException>(() =>
                    LottieContainer.ReadSourceFile(path));

                StringAssert.Contains("raw-source limit", error.Message);
            }
            finally
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
        }

        [Test]
        public void TypedJsonModelCoversPolymorphicLayersShapesAndProperties()
        {
            const string json =
                "{\"v\":\"5.12.2\",\"fr\":30,\"ip\":0,\"op\":60,\"w\":128,\"h\":64," +
                "\"markers\":[{\"cm\":\"beat\",\"tm\":15,\"dr\":2}],\"assets\":[{" +
                "\"id\":\"nested\",\"layers\":[{\"ty\":3,\"ind\":20,\"nm\":\"Nested null\"}]}]," +
                "\"layers\":[" +
                "{\"ty\":0,\"ind\":1,\"refId\":\"nested\"}," +
                "{\"ty\":1,\"ind\":2},{\"ty\":2,\"ind\":3},{\"ty\":3,\"ind\":4}," +
                "{\"ty\":4,\"ind\":5,\"parent\":4,\"ip\":2,\"op\":50,\"st\":1,\"sr\":2," +
                "\"bm\":3,\"tt\":1,\"td\":0,\"ks\":{" +
                "\"p\":{\"s\":true,\"x\":{\"a\":0,\"k\":12},\"y\":{\"a\":0,\"k\":8}}," +
                "\"r\":{\"a\":0,\"k\":15}},\"masksProperties\":[{" +
                "\"nm\":\"clip\",\"mode\":\"a\",\"inv\":true,\"pt\":{\"a\":0,\"k\":{" +
                "\"v\":[[0,0],[10,0]],\"i\":[[0,0],[0,0]],\"o\":[[0,0],[0,0]],\"c\":false}}," +
                "\"o\":{\"a\":0,\"k\":100},\"x\":{\"a\":0,\"k\":0}}],\"shapes\":[{" +
                "\"ty\":\"gr\",\"nm\":\"Group\",\"it\":[" +
                "{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[10,12]},\"s\":{\"a\":1,\"k\":[{" +
                "\"t\":0,\"s\":[10,10],\"e\":[20,20]}]}}," +
                "{\"ty\":\"sh\",\"ks\":{\"a\":0,\"k\":{\"v\":[[0,0]],\"i\":[[0,0]]," +
                "\"o\":[[0,0]],\"c\":false}}}," +
                "{\"ty\":\"gf\",\"g\":{\"p\":2,\"k\":{\"a\":0,\"k\":[0,1,0,0,1,0,0,1]}}," +
                "\"o\":{\"a\":0,\"k\":100}}," +
                "{\"ty\":\"future-shape\",\"custom\":true}]}]}," +
                "{\"ty\":5,\"ind\":6,\"t\":{\"d\":{\"k\":[{\"t\":0,\"s\":{\"t\":\"Hi\"}}]}}}," +
                "{\"ty\":99,\"ind\":7,\"future\":{\"kept\":true}}]}";

            LottieJsonComposition model = LottieJsonComposition.Parse(JObject.Parse(json));

            Assert.That(model.Version, Is.EqualTo("5.12.2"));
            Assert.That(model.Layers.Length, Is.EqualTo(7));
            Assert.That(model.Layers[0].Kind, Is.EqualTo(LottieJsonLayerKind.Precomposition));
            Assert.That(model.Layers[1].Kind, Is.EqualTo(LottieJsonLayerKind.Solid));
            Assert.That(model.Layers[2].Kind, Is.EqualTo(LottieJsonLayerKind.Image));
            Assert.That(model.Layers[3].Kind, Is.EqualTo(LottieJsonLayerKind.Null));
            Assert.That(model.Layers[4].Kind, Is.EqualTo(LottieJsonLayerKind.Shape));
            Assert.That(model.Layers[5].Kind, Is.EqualTo(LottieJsonLayerKind.Text));
            Assert.That(model.Layers[6].Kind, Is.EqualTo(LottieJsonLayerKind.Unknown));
            Assert.That(model.Layers[6].Raw["future"]["kept"].Value<bool>(), Is.True);

            LottieJsonLayer shapeLayer = model.Layers[4];
            Assert.That(shapeLayer.ParentIndex, Is.EqualTo(4));
            Assert.That(shapeLayer.Stretch, Is.EqualTo(2d));
            Assert.That(shapeLayer.Transform.Properties["p"].Kind,
                Is.EqualTo(LottieJsonPropertyKind.SeparatedDimensions));
            Assert.That(shapeLayer.Masks.Length, Is.EqualTo(1));
            Assert.That(shapeLayer.Masks[0].Path.Kind, Is.EqualTo(LottieJsonPropertyKind.Shape));
            LottieJsonShape group = shapeLayer.Shapes[0];
            Assert.That(group.Kind, Is.EqualTo(LottieJsonShapeKind.Group));
            Assert.That(group.Children[0].Properties["p"].Kind,
                Is.EqualTo(LottieJsonPropertyKind.Vector));
            Assert.That(group.Children[0].Properties["s"].Kind,
                Is.EqualTo(LottieJsonPropertyKind.Keyframed));
            Assert.That(group.Children[1].Properties["ks"].Kind,
                Is.EqualTo(LottieJsonPropertyKind.Shape));
            Assert.That(group.Children[2].Properties["g"].Kind,
                Is.EqualTo(LottieJsonPropertyKind.Vector));
            Assert.That(group.Children[3].Kind, Is.EqualTo(LottieJsonShapeKind.Unknown));
            Assert.That(model.Layers[5].TextDocument.Kind,
                Is.EqualTo(LottieJsonPropertyKind.Keyframed));
            Assert.That(model.Assets[0].Layers[0].Kind, Is.EqualTo(LottieJsonLayerKind.Null));
            Assert.That(model.Markers[0].Name, Is.EqualTo("beat"));
        }

        [Test]
        public void TypedJsonModelRejectsMalformedDiscriminatorsAndPropertyShapes()
        {
            const string malformedLayer =
                "{\"v\":\"5.12.2\",\"fr\":30,\"ip\":0,\"op\":1,\"w\":1,\"h\":1," +
                "\"layers\":[{\"ty\":4.5}]}";
            FormatException layerError = Assert.Throws<FormatException>(() =>
                LottieJsonComposition.Parse(JObject.Parse(malformedLayer)));
            StringAssert.Contains("integral 'ty' discriminator", layerError.Message);

            const string malformedProperty =
                "{\"v\":\"5.12.2\",\"fr\":30,\"ip\":0,\"op\":1,\"w\":1,\"h\":1," +
                "\"layers\":[{\"ty\":4,\"ks\":{\"r\":{\"a\":0}}}]}";
            FormatException propertyError = Assert.Throws<FormatException>(() =>
                LottieJsonComposition.Parse(JObject.Parse(malformedProperty)));
            StringAssert.Contains("has no 'k' value", propertyError.Message);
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

        [TestCase("WorldSpacePlayback", "OrbitingCard.tgs")]
        [TestCase("UGUIPlayback", "UGUIPlayback.json")]
        public void SampleSceneReferencesImportedAnimation(string sampleName, string animationFile)
        {
            string samplePath = "Packages/com.babycheese.lottie/Samples~/" + sampleName;
            string sourcePath = samplePath + "/" + animationFile;
            string assetPath = "Assets/__BabyCheeseLottieSampleReference" + Path.GetExtension(animationFile);
            Assert.That(File.Exists(assetPath), Is.False);
            Assert.That(File.Exists(assetPath + ".meta"), Is.False);
            try
            {
                string metadata = File.ReadAllText(sourcePath + ".meta");
                Match guid = Regex.Match(metadata, @"(?m)^guid: ([a-f0-9]{32})$");
                Assert.That(guid.Success, Is.True);
                Match reference = Regex.Match(
                    File.ReadAllText(samplePath + "/" + sampleName + ".unity"),
                    @"\{fileID: (-?\d+), guid: " + guid.Groups[1].Value + @", type: 3\}");
                Assert.That(reference.Success, Is.True, "The scene must reference its sample animation GUID.");

                File.Copy(sourcePath, assetPath);
                File.WriteAllText(
                    assetPath + ".meta",
                    metadata.Replace(guid.Groups[1].Value, Guid.NewGuid().ToString("N")));
                AssetDatabase.ImportAsset(
                    assetPath,
                    ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                var asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(assetPath);
                Assert.That(asset, Is.Not.Null);
                Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
                Assert.That(
                    AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string _, out long fileId),
                    Is.True);
                Assert.That(
                    long.Parse(reference.Groups[1].Value, CultureInfo.InvariantCulture),
                    Is.EqualTo(fileId),
                    "The saved scene file ID must resolve to the imported animation.");
            }
            finally
            {
                AssetDatabase.DeleteAsset(assetPath);
            }
        }

        [Test]
        public void JsonImporterSelectorPersistsMetadataBeforeReimport()
        {
            const string assetPath = "Assets/__BabyCheeseLottieJsonMetadataProbe.json";
            Assert.That(File.Exists(assetPath), Is.False);
            Assert.That(File.Exists(assetPath + ".meta"), Is.False);
            var diagnostics = new List<string>();
            void RecordDiagnostic(string message, string stack, LogType type)
            {
                if (type != LogType.Log)
                    diagnostics.Add(message);
            }
            Application.logMessageReceived += RecordDiagnostic;
            try
            {
                File.WriteAllText(assetPath, ValidAnimationJson("Metadata Probe"), Encoding.UTF8);
                AssetDatabase.ImportAsset(
                    assetPath,
                    ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                var asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(assetPath);
                Assert.That(asset, Is.Not.Null);
                Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
                Assert.That(
                    AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string guid, out long fileId),
                    Is.True);

                // Unity 6000.6 may warn inside SetImporterOverride before the new
                // importer settings can be saved. That first engine warning is disclosed.
                Assert.That(diagnostics.Count, Is.LessThanOrEqualTo(1));
                foreach (string diagnostic in diagnostics)
                    Assert.That(diagnostic, Is.EqualTo(
                        "Serialized file \"" + assetPath + ".meta\" contains a <unknown> object at version 1, " +
                        "below the supported minimum (2). Open and re-save the file to upgrade."));
                diagnostics.Clear();

                AssetDatabase.ImportAsset(
                    assetPath,
                    ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                Assert.That(diagnostics, Is.Empty, "The importer-selection warning must not recur.");
                asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(assetPath);
                Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
                Assert.That(
                    AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string reimportedGuid, out long reimportedFileId),
                    Is.True);
                Assert.That(reimportedGuid, Is.EqualTo(guid));
                Assert.That(reimportedFileId, Is.EqualTo(fileId));
                StringAssert.Contains("ScriptedImporter:", File.ReadAllText(assetPath + ".meta"));
            }
            finally
            {
                Application.logMessageReceived -= RecordDiagnostic;
                AssetDatabase.DeleteAsset(assetPath);
            }
        }

        [Test]
        public void NativeRenderScalePersistsWithoutChangingLogicalDimensionsOrFrameRate()
        {
            const string assetPath = "Assets/__BabyCheeseLottieNativeRenderScaleProbe.json";
            const double sourceFrameRate = 29.9700012207031d;
            const string json =
                "{\"v\":\"5.12.1\",\"fr\":29.9700012207031,\"ip\":0,\"op\":2," +
                "\"w\":101,\"h\":51,\"layers\":[{\"ty\":4,\"ind\":1,\"ip\":0,\"op\":2," +
                "\"ks\":{\"a\":{\"a\":0,\"k\":[0,0]},\"p\":{\"a\":0,\"k\":[0,0]}," +
                "\"s\":{\"a\":0,\"k\":[100,100]},\"r\":{\"a\":0,\"k\":0}," +
                "\"o\":{\"a\":0,\"k\":100}},\"shapes\":[{" +
                "\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[50.5,25.5]}," +
                "\"s\":{\"a\":0,\"k\":[40,20]},\"r\":{\"a\":0,\"k\":0}},{" +
                "\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,0,0,1]}," +
                "\"o\":{\"a\":0,\"k\":100},\"r\":1}]}]}";
            try
            {
                File.WriteAllText(assetPath, json, Encoding.UTF8);
                AssetDatabase.ImportAsset(
                    assetPath,
                    ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);

                var imported = AssetDatabase.LoadAssetAtPath<LottieAsset>(assetPath);
                Assert.That(imported, Is.Not.Null);
                Assert.That(imported.IsValid, Is.True, imported.ImportDiagnostic);
                Assert.That(imported.NativeRenderScale, Is.EqualTo(1f));
                Assert.That(imported.RequestedNativeTextureSize, Is.EqualTo(new Vector2Int(101, 51)));
                AssertLogicalMetadata(imported, sourceFrameRate);

                var importer = AssetImporter.GetAtPath(assetPath) as LottieImporter;
                Assert.That(importer, Is.Not.Null);
                var serialized = new SerializedObject(importer);
                SerializedProperty scale = serialized.FindProperty("nativeRenderScale");
                Assert.That(scale, Is.Not.Null);
                Assert.That(scale.floatValue, Is.EqualTo(1f));
                scale.floatValue = 0.5f;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                importer.SaveAndReimport();

                imported = AssetDatabase.LoadAssetAtPath<LottieAsset>(assetPath);
                Assert.That(imported, Is.Not.Null);
                Assert.That(imported.IsValid, Is.True, imported.ImportDiagnostic);
                Assert.That(imported.NativeRenderScale, Is.EqualTo(0.5f));
                Assert.That(imported.RequestedNativeTextureSize, Is.EqualTo(new Vector2Int(50, 25)));
                AssertLogicalMetadata(imported, sourceFrameRate);

                importer = AssetImporter.GetAtPath(assetPath) as LottieImporter;
                Assert.That(importer, Is.Not.Null);
                serialized = new SerializedObject(importer);
                scale = serialized.FindProperty("nativeRenderScale");
                Assert.That(scale, Is.Not.Null);
                Assert.That(scale.floatValue, Is.EqualTo(0.5f));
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

        private static void AssertLogicalMetadata(LottieAsset imported, double sourceFrameRate)
        {
            Assert.That(imported.Width, Is.EqualTo(101));
            Assert.That(imported.Height, Is.EqualTo(51));
            Assert.That(imported.FrameRate, Is.EqualTo((float)sourceFrameRate));
            JObject root = JObject.Parse(Encoding.UTF8.GetString(imported.SourceJsonUtf8));
            Assert.That(root.Value<int>("w"), Is.EqualTo(101));
            Assert.That(root.Value<int>("h"), Is.EqualTo(51));
            Assert.That(root.Value<double>("fr"), Is.EqualTo(sourceFrameRate));
        }

        [Test]
        public void RequestedNativeTextureSizeKeepsExtremePositiveDimensions()
        {
            var asset = ScriptableObject.CreateInstance<LottieAsset>();
            try
            {
                var serialized = new SerializedObject(asset);
                serialized.FindProperty("width").intValue = int.MaxValue;
                serialized.FindProperty("height").intValue = int.MaxValue - 1;
                SerializedProperty scale = serialized.FindProperty("nativeRenderScale");
                scale.floatValue = 1f;
                serialized.ApplyModifiedPropertiesWithoutUndo();

                Assert.That(
                    asset.RequestedNativeTextureSize,
                    Is.EqualTo(new Vector2Int(int.MaxValue, int.MaxValue - 1)));

                scale.floatValue = 0.5f;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                Assert.That(
                    asset.RequestedNativeTextureSize,
                    Is.EqualTo(new Vector2Int(1073741823, 1073741823)));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(asset);
            }
        }

        [TestCase(200, 0.01f, 2)]
        [TestCase(100, 0.7f, 70)]
        [TestCase(500, 0.9f, 450)]
        public void RequestedNativeTextureSizeUsesInspectorDecimalScale(
            int logicalDimension,
            float scaleValue,
            int expectedDimension)
        {
            var asset = ScriptableObject.CreateInstance<LottieAsset>();
            try
            {
                var serialized = new SerializedObject(asset);
                serialized.FindProperty("width").intValue = logicalDimension;
                serialized.FindProperty("height").intValue = logicalDimension;
                serialized.FindProperty("nativeRenderScale").floatValue = scaleValue;
                serialized.ApplyModifiedPropertiesWithoutUndo();

                Assert.That(
                    asset.RequestedNativeTextureSize,
                    Is.EqualTo(new Vector2Int(expectedDimension, expectedDimension)));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(asset);
            }
        }

        [Test]
        public void NativeRenderScaleRejectsNonFiniteAndOutOfRangeImporterValues()
        {
            const string assetPath = "Assets/__BabyCheeseLottieInvalidNativeRenderScale.json";
            var invalidScales = new[]
            {
                float.NaN,
                float.PositiveInfinity,
                0.009f,
                1.001f
            };
            try
            {
                File.WriteAllText(
                    assetPath,
                    ValidAnimationJson("Invalid Native Render Scale"),
                    Encoding.UTF8);
                AssetDatabase.ImportAsset(
                    assetPath,
                    ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);

                for (var index = 0; index < invalidScales.Length; index++)
                {
                    var importer = AssetImporter.GetAtPath(assetPath) as LottieImporter;
                    Assert.That(importer, Is.Not.Null);
                    var serialized = new SerializedObject(importer);
                    SerializedProperty scale = serialized.FindProperty("nativeRenderScale");
                    Assert.That(scale, Is.Not.Null);
                    scale.floatValue = invalidScales[index];
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                    float storedScale = scale.floatValue;
                    Assert.That(LottieAsset.IsNativeRenderScaleValid(storedScale), Is.False);

                    string diagnostic =
                        "Native Render Scale must be finite and in the inclusive range 0.01 to 1; " +
                        $"received {storedScale.ToString("R", CultureInfo.InvariantCulture)}.";
                    LogAssert.Expect(LogType.Error, diagnostic);
                    importer.SaveAndReimport();

                    LottieAsset imported = AssetDatabase.LoadAssetAtPath<LottieAsset>(assetPath);
                    Assert.That(imported, Is.Not.Null);
                    Assert.That(imported.IsValid, Is.False);
                    Assert.That(imported.ImportDiagnostic, Is.EqualTo(diagnostic));
                }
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
        public void WrongJsonValueKindImportsAsDiagnosedInvalidLottie()
        {
            // "hd" must be a scalar; Newtonsoft reports an array there with InvalidCastException.
            const string assetPath = "Assets/__BabyCheeseLottieWrongValueKind.json";
            const string json =
                "{\"v\":\"5.5.2\",\"fr\":30,\"ip\":0,\"op\":60,\"w\":100,\"h\":100," +
                "\"layers\":[{\"ty\":4,\"ind\":1,\"hd\":[],\"ks\":{},\"shapes\":[]}]}";
            try
            {
                File.WriteAllText(assetPath, json, Encoding.UTF8);
                LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex(".+"));
                AssetDatabase.ImportAsset(
                    assetPath,
                    ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);

                LottieAsset imported = AssetDatabase.LoadAssetAtPath<LottieAsset>(assetPath);
                Assert.That(imported, Is.Not.Null, "The importer threw instead of producing an invalid asset.");
                Assert.That(imported.IsValid, Is.False);
                Assert.That(imported.ImportDiagnostic, Is.Not.Empty);
            }
            finally
            {
                // Clearing the override first would reimport and log the diagnostic again.
                if (File.Exists(assetPath))
                    AssetDatabase.DeleteAsset(assetPath);
            }
        }

        [Test]
        public void NativeRenderScalePropagatesToEveryDotLottieAnimationSubasset()
        {
            const string assetPath = "Assets/__BabyCheeseLottieMultiAnimationScale.lottie";
            const string manifest =
                "{\"version\":\"1\",\"activeAnimationId\":\"two\",\"animations\":[" +
                "{\"id\":\"one\"},{\"id\":\"two\"}]}";
            try
            {
                File.WriteAllBytes(
                    assetPath,
                    CreateZip(
                        manifest,
                        "animations/one.json", ValidAnimationJson("One"),
                        "animations/two.json", ValidAnimationJson("Two")));
                AssetDatabase.ImportAsset(
                    assetPath,
                    ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);

                var importer = AssetImporter.GetAtPath(assetPath) as LottieImporter;
                Assert.That(importer, Is.Not.Null);
                var serialized = new SerializedObject(importer);
                SerializedProperty scale = serialized.FindProperty("nativeRenderScale");
                Assert.That(scale, Is.Not.Null);
                scale.floatValue = 0.5f;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                importer.SaveAndReimport();

                var animationCount = 0;
                UnityEngine.Object[] importedObjects = AssetDatabase.LoadAllAssetsAtPath(assetPath);
                for (var index = 0; index < importedObjects.Length; index++)
                {
                    if (importedObjects[index] is not LottieAsset animation)
                        continue;
                    animationCount++;
                    Assert.That(animation.IsValid, Is.True, animation.ImportDiagnostic);
                    Assert.That(animation.NativeRenderScale, Is.EqualTo(0.5f), animation.AnimationId);
                    Assert.That(
                        animation.RequestedNativeTextureSize,
                        Is.EqualTo(new Vector2Int(32, 32)),
                        animation.AnimationId);
                }
                Assert.That(animationCount, Is.EqualTo(2));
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
        public void TgsContainerRejectsExcessiveCompressionExpansion()
        {
            byte[] expanded = new byte[2 * 1024 * 1024];
            Array.Fill(expanded, (byte)' ');

            FormatException error = Assert.Throws<FormatException>(() =>
                LottieContainer.Read(".tgs", Gzip(expanded)));

            StringAssert.Contains("compression-ratio safety limit", error.Message);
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
        public void DotLottieV1PointZeroUsesV1Directory()
        {
            string manifest =
                "{\"version\":\"1.0\",\"animations\":[{\"id\":\"fire\"}]}";
            byte[] archive = CreateZip(
                manifest,
                "animations/fire.json", ValidAnimationJson("Fire"));

            LottieContainerContent content = LottieContainer.Read(".lottie", archive);

            Assert.That(content.Animations.Count, Is.EqualTo(1));
            Assert.That(content.Animations[0].Id, Is.EqualTo("fire"));
        }

        [TestCase("1.1")]
        [TestCase("2.0")]
        [TestCase("3")]
        public void DotLottieRejectsUnsupportedManifestVersion(string version)
        {
            string manifest =
                $"{{\"version\":\"{version}\",\"animations\":[{{\"id\":\"one\"}}]}}";
            byte[] archive = CreateZip(
                manifest,
                "animations/one.json", ValidAnimationJson("One"));

            FormatException error = Assert.Throws<FormatException>(() =>
                LottieContainer.Read(".lottie", archive));

            StringAssert.Contains($"version '{version}' is unsupported", error.Message);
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
        public void DotLottieRejectsExcessiveEntryCount()
        {
            byte[] archiveBytes;
            using (var output = new MemoryStream())
            {
                using (var archive = new ZipArchive(output, ZipArchiveMode.Create, true))
                {
                    WriteEntry(
                        archive,
                        "manifest.json",
                        "{\"version\":\"1\",\"animations\":[{\"id\":\"safe\"}]}");
                    for (var index = 0; index < 2048; index++)
                        archive.CreateEntry($"unused/{index}.bin");
                }
                archiveBytes = output.ToArray();
            }

            FormatException error = Assert.Throws<FormatException>(() =>
                LottieContainer.Read(".lottie", archiveBytes));

            StringAssert.Contains("more than 2048 entries", error.Message);
        }

        [Test]
        public void DotLottieRejectsExcessiveCompressionRatio()
        {
            byte[] archiveBytes;
            using (var output = new MemoryStream())
            {
                using (var archive = new ZipArchive(output, ZipArchiveMode.Create, true))
                {
                    WriteEntry(
                        archive,
                        "manifest.json",
                        "{\"version\":\"1\",\"animations\":[{\"id\":\"safe\"}]}");
                    ZipArchiveEntry entry = archive.CreateEntry(
                        "unused.bin",
                        System.IO.Compression.CompressionLevel.Optimal);
                    var expanded = new byte[2 * 1024 * 1024];
                    using Stream target = entry.Open();
                    target.Write(expanded, 0, expanded.Length);
                }
                archiveBytes = output.ToArray();
            }

            FormatException error = Assert.Throws<FormatException>(() =>
                LottieContainer.Read(".lottie", archiveBytes));

            StringAssert.Contains("512:1 compression-ratio limit", error.Message);
        }

        [Test]
        public void DotLottieRejectsCompressionRatioJustAboveBoundary()
        {
            byte[] archiveBytes;
            using (var output = new MemoryStream())
            {
                using (var archive = new ZipArchive(output, ZipArchiveMode.Create, true))
                {
                    WriteEntry(
                        archive,
                        "manifest.json",
                        "{\"version\":\"1\",\"animations\":[{\"id\":\"safe\"}]}");
                    WriteEntry(archive, "animations/safe.json", ValidAnimationJson("Safe"));
                    ZipArchiveEntry unused = archive.CreateEntry(
                        "unused.bin",
                        System.IO.Compression.CompressionLevel.Optimal);
                    var repeated = new byte[8192];
                    using Stream target = unused.Open();
                    target.Write(repeated, 0, repeated.Length);
                }
                archiveBytes = output.ToArray();
            }
            SetCentralDirectoryLengthJustAboveRatio(archiveBytes, "unused.bin", 512u);

            FormatException error = Assert.Throws<FormatException>(() =>
                LottieContainer.Read(".lottie", archiveBytes));

            StringAssert.Contains("512:1 compression-ratio limit", error.Message);
        }

        [Test]
        public void CapabilityAnalysisKeepsMeshForSupportedFeatures()
        {
            string json =
                "{\"meta\":{\"x\":\"source-id\"},\"layers\":[" +
                "{\"ty\":3,\"ind\":1,\"ks\":{\"p\":{\"k\":[8,8]}}}," +
                "{\"ty\":4,\"parent\":1,\"bm\":0,\"tt\":0,\"td\":0," +
                "\"ao\":0,\"mb\":0,\"sy\":[],\"masksProperties\":[],\"ef\":[],\"shapes\":[" +
                "{\"ty\":\"gr\",\"it\":[" +
                "{\"ty\":\"rc\"},{\"ty\":\"st\",\"lc\":2,\"lj\":1,\"d\":[]}," +
                "{\"ty\":\"fl\",\"r\":1},{\"ty\":\"tr\"}]}]}]}";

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
                "{\"ty\":4,\"td\":1,\"shapes\":[]},{\"ty\":5},{\"ty\":2}," +
                "{\"ty\":4,\"shapes\":[],\"ks\":{\"r\":{\"a\":0,\"k\":0," +
                "\"x\":\"time * 2\"}}}]}";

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

        [TestCase("{\"ty\":\"rp\"}", LottieFeature.Repeaters)]
        [TestCase("{\"ty\":\"st\",\"lc\":4}", LottieFeature.InvalidStrokeStyles)]
        [TestCase("{\"ty\":\"st\",\"lj\":\"round\"}", LottieFeature.InvalidStrokeStyles)]
        [TestCase("{\"ty\":\"fl\"},{\"ty\":\"rc\"}", LottieFeature.UnsafePaintOrder)]
        [TestCase(
            "{\"ty\":\"rc\"},{\"ty\":\"fl\"},{\"ty\":\"st\"}",
            LottieFeature.UnsafePaintOrder)]
        [TestCase("{\"ty\":\"sr\",\"pt\":3}", LottieFeature.MalformedShapePayloads)]
        [TestCase(
            "{\"ty\":\"sr\",\"pt\":{\"a\":1,\"k\":3}}",
            LottieFeature.MalformedShapePayloads)]
        [TestCase(
            "{\"ty\":\"sr\",\"pt\":{\"a\":1,\"k\":[3]}}",
            LottieFeature.MalformedShapePayloads)]
        [TestCase("{\"ty\":\"gr\"}", LottieFeature.MalformedShapePayloads)]
        [TestCase(
            "{\"ty\":\"sh\",\"ks\":{\"a\":0,\"k\":{" +
            "\"v\":[[],[]],\"i\":[[],[]],\"o\":[[],[]],\"c\":false}}}",
            LottieFeature.MalformedShapePayloads)]
        [TestCase(
            "{\"ty\":\"gr\",\"it\":[" +
            "{\"ty\":\"gr\",\"it\":[{\"ty\":\"rc\"},{\"ty\":\"fl\"}]}," +
            "{\"ty\":\"fl\"}]}",
            LottieFeature.ComplexShapeGroups)]
        [TestCase(
            "{\"ty\":\"sh\",\"ks\":{\"a\":1,\"k\":[{\"t\":0," +
            "\"s\":[{\"v\":[[0,0],[10,0]],\"i\":[[0,0],[0,0]]," +
            "\"o\":[[0,0],[0,0]],\"c\":false}]," +
            "\"e\":[{\"v\":[[0,0],[10,0],[5,10]],\"i\":[[0,0],[0,0],[0,0]]," +
            "\"o\":[[0,0],[0,0],[0,0]],\"c\":false}]}]}}",
            LottieFeature.TopologyChangingPaths)]
        [TestCase(
            "{\"ty\":\"gr\",\"it\":[{\"ty\":\"fl\"},{\"ty\":\"fl\"}]}",
            LottieFeature.ComplexShapeGroups)]
        [TestCase("{\"ty\":\"rd\"}", LottieFeature.UnsupportedShapeTypes)]
        [TestCase("{\"ty\":\"future-shape\"}", LottieFeature.UnknownShapeTypes)]
        public void CapabilityAnalysisRoutesUnsupportedShapeConstruct(
            string shapeJson,
            LottieFeature expectedFeature)
        {
            string json = "{\"layers\":[{\"ty\":4,\"shapes\":[" + shapeJson + "]}]}";

            LottieCapabilityResult result =
                LottieCapabilityAnalysis.AnalyzeJson(Encoding.UTF8.GetBytes(json));

            Assert.That(result.RenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(result.Features, Is.EqualTo(expectedFeature));
        }

        [Test]
        public void CapabilityAnalysisKeepsAdvancedManagedPaintAndGeometryOnMeshLane()
        {
            string json =
                "{\"layers\":[{\"ty\":4,\"shapes\":[" +
                "{\"ty\":\"sr\",\"pt\":{\"a\":0,\"k\":3.5}," +
                "\"os\":{\"a\":0,\"k\":20}}," +
                "{\"ty\":\"gf\",\"r\":2}," +
                "{\"ty\":\"gs\",\"lc\":2,\"lj\":2," +
                "\"ml2\":{\"a\":0,\"k\":4},\"d\":[{" +
                "\"n\":\"d\",\"v\":{\"a\":0,\"k\":4}},{" +
                "\"n\":\"g\",\"v\":{\"a\":0,\"k\":2}}]}," +
                "{\"ty\":\"tm\"}]}]}";

            LottieCapabilityResult result =
                LottieCapabilityAnalysis.AnalyzeJson(Encoding.UTF8.GetBytes(json));

            Assert.That(result.RenderPath, Is.EqualTo(RenderPath.Mesh));
            Assert.That(result.Features, Is.EqualTo(LottieFeature.None));
        }

        [Test]
        public void SubframeRoutingCoversEveryAnimationOutsideManagedLpir()
        {
            const string path =
                "{\"v\":[[0,0],[8,0],[8,8]],\"i\":[[0,0],[0,0],[0,0]]," +
                "\"o\":[[0,0],[0,0],[0,0]],\"c\":true}";
            string animatedPath =
                "{\"ty\":\"sh\",\"ks\":{\"a\":1,\"k\":[{\"t\":0,\"s\":[" + path +
                "],\"e\":[" + path + "]},{\"t\":1,\"s\":[" + path + "]}]}}";
            string animatedScalar =
                "{\"a\":1,\"k\":[{\"t\":0,\"s\":[0],\"e\":[10]}," +
                "{\"t\":1,\"s\":[10]}]}";
            string animatedVector =
                "{\"a\":1,\"k\":[{\"t\":0,\"s\":[8,8],\"e\":[16,16]}," +
                "{\"t\":1,\"s\":[16,16]}]}";
            var cases = new[]
            {
                new[]
                {
                    animatedPath + "," +
                    "{\"ty\":\"sh\",\"ks\":{\"a\":0,\"k\":" + path + "}}," +
                    "{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,0,0,1]}}",
                    "$/layers/0/shapes/0/ks"
                },
                new[]
                {
                    "{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[8,8]},\"s\":" +
                    animatedVector + "},{\"ty\":\"fl\",\"c\":{\"a\":0," +
                    "\"k\":[1,0,0,1]}}",
                    "$/layers/0/shapes/0/s"
                },
                new[]
                {
                    "{\"ty\":\"el\",\"p\":" + animatedVector +
                    ",\"s\":{\"a\":0,\"k\":[8,8]}},{\"ty\":\"fl\",\"c\":" +
                    "{\"a\":0,\"k\":[1,0,0,1]}}",
                    "$/layers/0/shapes/0/p"
                },
                new[]
                {
                    "{\"ty\":\"sr\",\"pt\":{\"a\":0,\"k\":5},\"or\":" +
                    animatedScalar + "},{\"ty\":\"fl\",\"c\":{\"a\":0," +
                    "\"k\":[1,0,0,1]}}",
                    "$/layers/0/shapes/0/or"
                },
                new[]
                {
                    "{\"ty\":\"gr\",\"it\":[{\"ty\":\"rc\"},{\"ty\":\"fl\"}," +
                    "{\"ty\":\"tr\",\"r\":" + animatedScalar + "}]}",
                    "$/layers/0/shapes/0/it/2/r"
                },
                new[]
                {
                    "{\"ty\":\"rc\"},{\"ty\":\"gf\",\"g\":{\"p\":2,\"k\":" +
                    animatedVector + "},\"s\":" + animatedVector + "}",
                    "$/layers/0/shapes/1/g/k"
                },
                new[]
                {
                    "{\"ty\":\"rc\"},{\"ty\":\"fl\",\"c\":{\"a\":0," +
                    "\"k\":[1,0,0,1]},\"o\":" + animatedScalar + "}",
                    "$/layers/0/shapes/1/o"
                },
                new[]
                {
                    "{\"ty\":\"sh\",\"ks\":{\"a\":0,\"k\":" + path + "}}," +
                    "{\"ty\":\"st\",\"c\":{\"a\":0,\"k\":[1,0,0,1]}," +
                    "\"w\":" + animatedScalar + ",\"d\":[{\"n\":\"d\",\"v\":" +
                    animatedScalar + "}]},{\"ty\":\"tm\",\"s\":" + animatedScalar + "}",
                    "$/layers/0/shapes/1/w"
                }
            };

            for (var index = 0; index < cases.Length; index++)
                AssertIntegerFrameShapeRoute(cases[index][0], cases[index][1]);

            JObject multiLayer = JObject.Parse(
                "{\"layers\":[{\"ty\":4,\"shapes\":[" + animatedPath + "," +
                "{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,0,0,1]}}]}," +
                "{\"ty\":4,\"shapes\":[{\"ty\":\"sh\",\"ks\":{\"a\":0," +
                "\"k\":" + path + "}},{\"ty\":\"fl\",\"c\":{\"a\":0," +
                "\"k\":[0,0,1,1]}}]}]}");
            LottieCapabilityResult multiLayerResult =
                LottieCapabilityAnalysis.RouteIntegerFrameBakedAnimation(
                    multiLayer,
                    LottieCapabilityAnalysis.Analyze(multiLayer),
                    false,
                    out string multiLayerDiagnostic);
            Assert.That(multiLayerResult.LayerRoutes[0].RenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(multiLayerResult.LayerRoutes[1].RenderPath, Is.EqualTo(RenderPath.Mesh));
            StringAssert.Contains("$/layers/0/shapes/0/ks", multiLayerDiagnostic);
        }

        [Test]
        public void SubframeRoutingKeepsSafeLpirAndHonorsTheRootLayerLimit()
        {
            const string animatedPosition =
                "{\"a\":1,\"k\":[{\"t\":0,\"s\":[0,0],\"e\":[8,0]}," +
                "{\"t\":1,\"s\":[8,0]}]}";
            const string animatedColor =
                "{\"a\":1,\"k\":[{\"t\":0,\"s\":[1,0,0,1]," +
                "\"e\":[0,0,1,1]},{\"t\":1,\"s\":[0,0,1,1]}]}";
            string safeLayer =
                "{\"ty\":4,\"ks\":{\"p\":" + animatedPosition + "},\"shapes\":[" +
                "{\"ty\":\"rc\"},{\"ty\":\"fl\",\"c\":" + animatedColor + "}]}";
            JObject safeRoot = JObject.Parse("{\"layers\":[" + safeLayer + "]}");
            LottieCapabilityResult safe = LottieCapabilityAnalysis.RouteIntegerFrameBakedAnimation(
                safeRoot,
                LottieCapabilityAnalysis.Analyze(safeRoot),
                false,
                out string safeDiagnostic);

            Assert.That(safe.RenderPath, Is.EqualTo(RenderPath.Mesh));
            Assert.That(safe.Features, Is.EqualTo(LottieFeature.None));
            Assert.That(safeDiagnostic, Is.Empty);

            var layers = new JArray { JObject.Parse(safeLayer) };
            for (var index = 1; index < 17; index++)
                layers.Add(JObject.Parse("{\"ty\":3}"));
            var cappedRoot = new JObject { ["layers"] = layers };
            LottieCapabilityResult capped = LottieCapabilityAnalysis.RouteIntegerFrameBakedAnimation(
                cappedRoot,
                LottieCapabilityAnalysis.Analyze(cappedRoot),
                false,
                out string cappedDiagnostic);

            Assert.That(capped.RenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(
                capped.Features & LottieFeature.IntegerFrameBakedAnimation,
                Is.EqualTo(LottieFeature.IntegerFrameBakedAnimation));
            Assert.That(capped.LayerRoutes[0].RenderPath, Is.EqualTo(RenderPath.Native));
            StringAssert.Contains("managed layer driver limit is 16 root layers", cappedDiagnostic);
            StringAssert.Contains("$/layers/0/ks/p", cappedDiagnostic);
        }

        [Test]
        public void SuccessfulManagedMorphClearsOnlyTheIntegerFrameFeature()
        {
            const LottieFeature integerFrame = LottieFeature.IntegerFrameBakedAnimation;
            var root = JObject.Parse("{\"layers\":[{\"ty\":4,\"shapes\":[]}]}");
            var capability = new LottieCapabilityResult(
                RenderPath.Native,
                LottieFeature.Masks | integerFrame,
                string.Empty,
                new[]
                {
                    new LottieLayerRoute(
                        0,
                        0,
                        "Layer",
                        1,
                        RenderPath.Native,
                        LottieFeature.Masks | integerFrame)
                });

            LottieCapabilityResult result = LottieCapabilityAnalysis.RouteIntegerFrameBakedAnimation(
                root,
                capability,
                true,
                out string diagnostic);

            Assert.That(result.Features, Is.EqualTo(LottieFeature.Masks));
            Assert.That(result.RenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(result.LayerRoutes[0].Features, Is.EqualTo(LottieFeature.Masks));
            Assert.That(diagnostic, Is.Empty);
            Assert.That(
                LottieFeature.TopologyChangingPaths,
                Is.EqualTo(LottieFeature.IntegerFrameBakedAnimation));
        }

        [TestCase("{\"ty\":0}", LottieFeature.Precompositions)]
        [TestCase("{\"ty\":1}", LottieFeature.SolidLayers)]
        [TestCase("{\"ty\":4,\"shapes\":[],\"tm\":{\"k\":0}}", LottieFeature.TimeRemapping)]
        [TestCase("{\"ty\":4,\"shapes\":[],\"ddd\":1}", LottieFeature.ThreeDimensionalLayers)]
        [TestCase("{\"ty\":4,\"shapes\":[],\"ao\":1}", LottieFeature.AutoOrient)]
        [TestCase("{\"ty\":4,\"shapes\":[],\"mb\":1}", LottieFeature.MotionBlur)]
        [TestCase("{\"ty\":4,\"shapes\":[],\"sy\":[{}]}", LottieFeature.LayerStyles)]
        [TestCase("{\"ty\":4}", LottieFeature.MalformedShapePayloads)]
        [TestCase("{\"ty\":6}", LottieFeature.UnsupportedLayerTypes)]
        [TestCase("{\"ty\":99}", LottieFeature.UnknownLayerTypes)]
        public void CapabilityAnalysisRoutesUnsupportedLayerConstruct(
            string layerJson,
            LottieFeature expectedFeature)
        {
            string json = "{\"layers\":[" + layerJson + "]}";

            LottieCapabilityResult result =
                LottieCapabilityAnalysis.AnalyzeJson(Encoding.UTF8.GetBytes(json));

            Assert.That(result.RenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(result.Features, Is.EqualTo(expectedFeature));
        }

        [Test]
        public void CapabilityAnalysisKeepsIndependentPaintedGroupsAndHiddenItemsOnMesh()
        {
            string json =
                "{\"layers\":[{\"ty\":4,\"shapes\":[" +
                "{\"ty\":\"future-shape\",\"hd\":true," +
                "\"ks\":{\"a\":0,\"k\":0,\"x\":\"time * 10\"}}," +
                "{\"ty\":\"gr\",\"it\":[{\"ty\":\"rc\"},{\"ty\":\"fl\"},{\"ty\":\"tr\"}]}," +
                "{\"ty\":\"gr\",\"it\":[{\"ty\":\"el\"},{\"ty\":\"fl\"},{\"ty\":\"tr\"}]}]}]}";

            LottieCapabilityResult result =
                LottieCapabilityAnalysis.AnalyzeJson(Encoding.UTF8.GetBytes(json));

            Assert.That(result.RenderPath, Is.EqualTo(RenderPath.Mesh));
            Assert.That(result.Features, Is.EqualTo(LottieFeature.None));
        }

        [Test]
        public void CapabilityAnalysisKeepsSupportedStrokeOverFillOrderOnMesh()
        {
            const string json =
                "{\"layers\":[{\"ty\":4,\"shapes\":[" +
                "{\"ty\":\"rc\"},{\"ty\":\"st\"},{\"ty\":\"fl\"}]}]}";

            LottieCapabilityResult result =
                LottieCapabilityAnalysis.AnalyzeJson(Encoding.UTF8.GetBytes(json));

            Assert.That(result.RenderPath, Is.EqualTo(RenderPath.Mesh));
            Assert.That(result.Features, Is.EqualTo(LottieFeature.None));
        }

        [Test]
        public void CapabilityAnalysisIgnoresHiddenLayerRenderContent()
        {
            const string json =
                "{\"layers\":[" +
                "{\"ty\":5,\"hd\":true}," +
                "{\"ty\":99,\"hd\":true,\"ef\":[{}]}," +
                "{\"ty\":4,\"shapes\":[{\"ty\":\"rc\"},{\"ty\":\"fl\"}]}]}";

            LottieCapabilityResult result =
                LottieCapabilityAnalysis.AnalyzeJson(Encoding.UTF8.GetBytes(json));

            Assert.That(result.RenderPath, Is.EqualTo(RenderPath.Mesh));
            Assert.That(result.Features, Is.EqualTo(LottieFeature.None));
        }

        [Test]
        public void CapabilityAnalysisKeepsHiddenParentTransformExpressions()
        {
            const string json =
                "{\"layers\":[" +
                "{\"ty\":5,\"hd\":true,\"ind\":1,\"ks\":{" +
                "\"p\":{\"a\":0,\"k\":[0,0],\"x\":\"time * 10\"}}}," +
                "{\"ty\":4,\"parent\":1,\"shapes\":[" +
                "{\"ty\":\"rc\"},{\"ty\":\"fl\"}]}]}";

            LottieCapabilityResult result =
                LottieCapabilityAnalysis.AnalyzeJson(Encoding.UTF8.GetBytes(json));

            Assert.That(result.RenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(result.Features, Is.EqualTo(LottieFeature.Expressions));
        }

        [Test]
        public void CapabilityAnalysisRoutesMalformedHiddenParentTransformExpressions()
        {
            const string json =
                "{\"layers\":[" +
                "{\"hd\":true,\"ind\":1,\"ks\":{" +
                "\"p\":{\"a\":0,\"k\":[0,0],\"x\":\"time * 10\"}}}," +
                "{\"ty\":4,\"parent\":1,\"shapes\":[" +
                "{\"ty\":\"rc\"},{\"ty\":\"fl\"}]}]}";

            LottieCapabilityResult result =
                LottieCapabilityAnalysis.AnalyzeJson(Encoding.UTF8.GetBytes(json));

            Assert.That(result.RenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(
                result.Features,
                Is.EqualTo(LottieFeature.Expressions | LottieFeature.UnknownLayerTypes));
        }

        [Test]
        public void MeshBakerDoesNotInheritLayerParentOpacity()
        {
            const string assetPath = "Assets/__BabyCheeseLottieParentOpacity.json";
            try
            {
                string json =
                    "{\"v\":\"5.12.1\",\"fr\":1,\"w\":64,\"h\":64,\"ip\":0,\"op\":1," +
                    "\"layers\":[" +
                    "{\"ty\":3,\"ind\":1,\"ks\":{\"o\":{\"a\":0,\"k\":50}}}," +
                    "{\"ty\":4,\"parent\":1,\"ip\":0,\"op\":1," +
                    "\"ks\":{\"o\":{\"a\":0,\"k\":100}},\"shapes\":[" +
                    "{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[32,32]}," +
                    "\"s\":{\"a\":0,\"k\":[20,20]},\"r\":{\"a\":0,\"k\":0}}," +
                    "{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,1,1,1]}," +
                    "\"o\":{\"a\":0,\"k\":100}}]}]}";
                File.WriteAllText(assetPath, json, Encoding.UTF8);
                AssetDatabase.ImportAsset(
                    assetPath,
                    ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);

                var imported = AssetDatabase.LoadAssetAtPath<LottieAsset>(assetPath);
                Assert.That(imported, Is.Not.Null);
                Assert.That(imported.PreferredRenderPath, Is.EqualTo(RenderPath.Mesh));
                var arena = imported.AcquireGeometryArena();
                try
                {
                    var frame = LottieBakedIr.ReadFrame(arena.Bytes, arena.Header, 0);
                    Assert.That(frame.VertexCount, Is.GreaterThan(0));
                    var vertexDataOffset = arena.Header.VertexDataOffset + frame.VertexByteOffset;
                    for (var vertexIndex = 0; vertexIndex < frame.VertexCount; vertexIndex++)
                    {
                        var alphaOffset = vertexDataOffset +
                                          vertexIndex * LottieBakedIr.PackedVertexStride + 7;
                        Assert.That(arena.Bytes[alphaOffset], Is.EqualTo(byte.MaxValue));
                    }
                }
                finally
                {
                    imported.ReleaseGeometryArena(arena);
                }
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
        public void MeshBakerEmitsBackShapesBeforeFrontShapes()
        {
            const string assetPath = "Assets/__BabyCheeseLottieShapeOrder.json";
            try
            {
                const string rectangle =
                    "{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[32,32]}," +
                    "\"s\":{\"a\":0,\"k\":[40,40]},\"r\":{\"a\":0,\"k\":0}}";
                string json =
                    "{\"v\":\"5.12.1\",\"fr\":1,\"w\":64,\"h\":64,\"ip\":0,\"op\":1," +
                    "\"layers\":[{\"ty\":4,\"ip\":0,\"op\":1,\"shapes\":[" +
                    "{\"ty\":\"gr\",\"it\":[" + rectangle +
                    ",{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,0,0,1]}," +
                    "\"o\":{\"a\":0,\"k\":100}}]}," +
                    "{\"ty\":\"gr\",\"it\":[" + rectangle +
                    ",{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[0,0,1,1]}," +
                    "\"o\":{\"a\":0,\"k\":100}}]}]}]}";
                File.WriteAllText(assetPath, json, Encoding.UTF8);
                AssetDatabase.ImportAsset(
                    assetPath,
                    ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);

                var imported = AssetDatabase.LoadAssetAtPath<LottieAsset>(assetPath);
                Assert.That(imported, Is.Not.Null);
                Assert.That(imported.PreferredRenderPath, Is.EqualTo(RenderPath.Mesh));
                var arena = imported.AcquireGeometryArena();
                Color32 back;
                Color32 front;
                try
                {
                    var frame = LottieBakedIr.ReadFrame(arena.Bytes, arena.Header, 0);
                    var indexDataOffset = arena.Header.IndexDataOffset + frame.IndexByteOffset;
                    var firstVertex = LottieBakedIr.ReadUInt32(arena.Bytes, indexDataOffset);
                    var lastVertex = LottieBakedIr.ReadUInt32(
                        arena.Bytes,
                        indexDataOffset + (frame.IndexCount - 1) * sizeof(uint));
                    back = ReadPackedColor(arena, frame, firstVertex);
                    front = ReadPackedColor(arena, frame, lastVertex);
                }
                finally
                {
                    imported.ReleaseGeometryArena(arena);
                }

                Assert.That(back.b, Is.EqualTo(byte.MaxValue));
                Assert.That(back.r, Is.Zero);
                Assert.That(front.r, Is.EqualTo(byte.MaxValue));
                Assert.That(front.b, Is.Zero);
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

        private static Color32 ReadPackedColor(
            LottieGeometryArena arena,
            LottieBakedIrFrame frame,
            uint vertexIndex)
        {
            var offset = arena.Header.VertexDataOffset + frame.VertexByteOffset +
                         checked((int)vertexIndex * LottieBakedIr.PackedVertexStride) + 4;
            return new Color32(
                arena.Bytes[offset],
                arena.Bytes[offset + 1],
                arena.Bytes[offset + 2],
                arena.Bytes[offset + 3]);
        }

        [Test]
        public void MeshBakerReportsSkippedShapeConstructsOnceAcrossFrames()
        {
            const string assetPath = "Assets/__BabyCheeseLottieBakerWarnings.json";
            try
            {
                string json =
                    "{\"v\":\"5.12.1\",\"fr\":1,\"w\":64,\"h\":64,\"ip\":0,\"op\":2,\"layers\":[" +
                    "{\"ty\":4,\"ip\":0,\"op\":2,\"ddd\":1,\"tm\":{\"k\":0},\"shapes\":[" +
                    "7,{\"ty\":\"fl\"},{\"ty\":\"fl\"}," +
                    "{\"ty\":\"st\",\"d\":[{}],\"lj\":2}," +
                    "{\"ty\":\"rc\"},{\"ty\":\"el\"}," +
                    "{\"ty\":\"gf\"},{\"ty\":\"gs\"},{\"ty\":\"tm\"},{\"ty\":\"rp\"}," +
                    "{\"ty\":\"mm\"},{\"ty\":\"rd\"},{\"ty\":\"future-shape\"},{}," +
                    "{\"ty\":\"gr\"}]}]}";
                File.WriteAllText(assetPath, json, Encoding.UTF8);
                AssetDatabase.ImportAsset(
                    assetPath,
                    ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);

                var imported = AssetDatabase.LoadAssetAtPath<LottieAsset>(assetPath);
                Assert.That(imported, Is.Not.Null);
                string diagnostic = imported.ImportDiagnostic;

                AssertDiagnosticOccursOnce(
                    diagnostic,
                    "Managed mesh bake skipped an additional fill style in one shape group.");
                AssertDiagnosticOccursOnce(diagnostic, "Managed mesh bake ignored layer time remapping.");
                AssertDiagnosticOccursOnce(diagnostic, "Managed mesh bake ignored 3D layer transforms.");
                AssertDiagnosticOccursOnce(diagnostic, "Managed mesh bake skipped a repeater modifier.");
                AssertDiagnosticOccursOnce(diagnostic, "Managed mesh bake skipped a merge-path modifier.");
                AssertDiagnosticOccursOnce(diagnostic, "Managed mesh bake skipped shape item type 'rd'.");
                AssertDiagnosticOccursOnce(
                    diagnostic,
                    "Managed mesh bake skipped shape item type 'future-shape'.");
                AssertDiagnosticOccursOnce(
                    diagnostic,
                    "Managed mesh bake skipped a shape item with a missing type.");
                AssertDiagnosticOccursOnce(diagnostic, "Managed mesh bake skipped a malformed shape item.");
                AssertDiagnosticOccursOnce(
                    diagnostic,
                    "Managed mesh bake skipped a shape group with a missing item array.");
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

        private static void AssertDiagnosticOccursOnce(string diagnostic, string expected)
        {
            int first = diagnostic.IndexOf(expected, StringComparison.Ordinal);
            Assert.That(first, Is.GreaterThanOrEqualTo(0), $"Missing diagnostic: {expected}");
            Assert.That(
                diagnostic.IndexOf(expected, first + expected.Length, StringComparison.Ordinal),
                Is.EqualTo(-1),
                $"Repeated diagnostic: {expected}");
        }

        private static void AssertIntegerFrameShapeRoute(
            string shapeJson,
            string expectedPath)
        {
            JObject root = JObject.Parse(
                "{\"layers\":[{\"ty\":4,\"shapes\":[" + shapeJson + "]}]}" );
            LottieCapabilityResult result = LottieCapabilityAnalysis.RouteIntegerFrameBakedAnimation(
                root,
                LottieCapabilityAnalysis.Analyze(root),
                false,
                out string diagnostic);

            Assert.That(result.RenderPath, Is.EqualTo(RenderPath.Native), expectedPath);
            Assert.That(
                result.Features & LottieFeature.IntegerFrameBakedAnimation,
                Is.EqualTo(LottieFeature.IntegerFrameBakedAnimation),
                expectedPath);
            Assert.That(result.LayerRoutes.Length, Is.EqualTo(1));
            Assert.That(result.LayerRoutes[0].RenderPath, Is.EqualTo(RenderPath.Native));
            Assert.That(
                result.LayerRoutes[0].Features & LottieFeature.IntegerFrameBakedAnimation,
                Is.EqualTo(LottieFeature.IntegerFrameBakedAnimation));
            StringAssert.Contains("integer-frame baked sampling", diagnostic);
            StringAssert.Contains(expectedPath, diagnostic);
            StringAssert.Contains(
                "animation requiring integer-frame baked sampling",
                result.Summary);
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
            ZipArchiveEntry entry = archive.CreateEntry(
                path,
                System.IO.Compression.CompressionLevel.Optimal);
            byte[] utf8 = Encoding.UTF8.GetBytes(contents);
            using (Stream stream = entry.Open())
                stream.Write(utf8, 0, utf8.Length);
        }

        private static void SetCentralDirectoryLengthJustAboveRatio(
            byte[] archiveBytes,
            string path,
            uint ratio)
        {
            byte[] encodedPath = Encoding.UTF8.GetBytes(path);
            for (var offset = 0; offset <= archiveBytes.Length - 46; offset++)
            {
                if (ReadUInt32(archiveBytes, offset) != 0x02014b50u)
                    continue;

                int nameLength = ReadUInt16(archiveBytes, offset + 28);
                int extraLength = ReadUInt16(archiveBytes, offset + 30);
                int commentLength = ReadUInt16(archiveBytes, offset + 32);
                int recordLength = 46 + nameLength + extraLength + commentLength;
                if (offset > archiveBytes.Length - recordLength)
                    throw new InvalidDataException("ZIP central-directory record is truncated.");

                bool matches = nameLength == encodedPath.Length;
                for (var index = 0; matches && index < encodedPath.Length; index++)
                    matches = archiveBytes[offset + 46 + index] == encodedPath[index];
                if (!matches)
                {
                    offset += recordLength - 1;
                    continue;
                }

                uint compressedLength = ReadUInt32(archiveBytes, offset + 20);
                if (compressedLength == 0u ||
                    compressedLength > (uint.MaxValue - 1u) / ratio)
                {
                    throw new InvalidDataException("ZIP test entry has an unusable compressed size.");
                }
                WriteUInt32(
                    archiveBytes,
                    offset + 24,
                    compressedLength * ratio + 1u);
                return;
            }

            throw new InvalidDataException($"ZIP central-directory entry '{path}' was not found.");
        }

        private static ushort ReadUInt16(byte[] bytes, int offset)
        {
            return (ushort)(bytes[offset] | bytes[offset + 1] << 8);
        }

        private static uint ReadUInt32(byte[] bytes, int offset)
        {
            return (uint)(bytes[offset] |
                bytes[offset + 1] << 8 |
                bytes[offset + 2] << 16 |
                bytes[offset + 3] << 24);
        }

        private static void WriteUInt32(byte[] bytes, int offset, uint value)
        {
            bytes[offset] = (byte)value;
            bytes[offset + 1] = (byte)(value >> 8);
            bytes[offset + 2] = (byte)(value >> 16);
            bytes[offset + 3] = (byte)(value >> 24);
        }
    }
}
