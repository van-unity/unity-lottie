using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using BabyCheese.Lottie.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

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

            Assert.That(
                LottieContainer.LooksLikeLottieJson(
                    Encoding.UTF8.GetBytes("{\"v\":\"5.12\",\"fr\":30,\"ip\":0,\"layers\":[]}")),
                Is.True);
            Assert.That(
                LottieContainer.LooksLikeLottieJson(
                    Encoding.UTF8.GetBytes("{\"v\":\"5.12\",\"fr\":30,\"ip\":")),
                Is.True);
            Assert.That(
                LottieContainer.LooksLikeLottieJson(
                    Encoding.UTF8.GetBytes("{\"unrelated\":true,\"layers\":[]}")),
                Is.False);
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

        [TestCase("{\"ty\":\"gf\"}", LottieFeature.Gradients)]
        [TestCase("{\"ty\":\"tm\"}", LottieFeature.TrimPaths)]
        [TestCase("{\"ty\":\"rp\"}", LottieFeature.Repeaters)]
        [TestCase("{\"ty\":\"st\",\"d\":[{}]}", LottieFeature.DashedStrokes)]
        [TestCase("{\"ty\":\"st\",\"lj\":2}", LottieFeature.UnsupportedLineJoins)]
        [TestCase("{\"ty\":\"st\",\"lj\":3}", LottieFeature.UnsupportedLineJoins)]
        [TestCase("{\"ty\":\"fl\",\"r\":2}", LottieFeature.EvenOddFills)]
        [TestCase(
            "{\"ty\":\"sr\",\"pt\":{\"a\":0,\"k\":5},\"os\":{\"a\":0,\"k\":20}}",
            LottieFeature.PolystarRoundness)]
        [TestCase("{\"ty\":\"sr\",\"pt\":{\"a\":0,\"k\":3.5}}", LottieFeature.PolystarRoundness)]
        [TestCase(
            "{\"ty\":\"sr\",\"pt\":{\"a\":1,\"k\":[" +
            "{\"t\":0,\"s\":[3],\"e\":[4]},{\"t\":10,\"s\":[4]}]}}",
            LottieFeature.PolystarRoundness)]
        [TestCase("{\"ty\":\"st\",\"ml2\":{\"a\":0,\"k\":4}}", LottieFeature.AnimatedMiterLimits)]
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
        [TestCase(
            "{\"ty\":\"gr\",\"it\":[{\"ty\":\"rc\"},{\"ty\":\"el\"},{\"ty\":\"fl\"}]}",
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
                AssertDiagnosticOccursOnce(
                    diagnostic,
                    "Managed mesh bake rendered a dashed stroke as a solid stroke.");
                AssertDiagnosticOccursOnce(
                    diagnostic,
                    "Managed mesh bake approximated round stroke joins without join arcs.");
                AssertDiagnosticOccursOnce(
                    diagnostic,
                    "Managed mesh bake rendered multiple shapes independently instead of as one compound paint scope.");
                AssertDiagnosticOccursOnce(diagnostic, "Managed mesh bake skipped a gradient fill style.");
                AssertDiagnosticOccursOnce(diagnostic, "Managed mesh bake skipped a gradient stroke style.");
                AssertDiagnosticOccursOnce(diagnostic, "Managed mesh bake skipped a trim-path modifier.");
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
    }
}
