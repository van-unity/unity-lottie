using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using BabyCheese.Lottie.Editor;
using BabyCheese.Lottie.UGUI;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace BabyCheese.Lottie.Tests
{
    public sealed class LottieTextSubsystemTests
    {
        private const string StaticProbePath = "Assets/__BabyCheeseStaticTextProbe.lottie";
        private const string DynamicProbePath = "Assets/__BabyCheeseDynamicTextProbe.lottie";
        private const string ExpressionProbePath = "Assets/__BabyCheeseExpressionTextProbe.tgs";
        private const string FontMapProbePath = "Assets/__BabyCheeseTextFontMap.asset";
        private const string PackageFixturePath =
            "Packages/com.babycheese.lottie/Tests/Fixtures/JugglingBall.json";

        [TearDown]
        public void DeleteImporterProbes()
        {
            if (File.Exists(StaticProbePath))
                AssetDatabase.DeleteAsset(StaticProbePath);
            if (File.Exists(DynamicProbePath))
                AssetDatabase.DeleteAsset(DynamicProbePath);
            if (File.Exists(ExpressionProbePath))
                AssetDatabase.DeleteAsset(ExpressionProbePath);
            if (File.Exists(FontMapProbePath))
                AssetDatabase.DeleteAsset(FontMapProbePath);
            GoldenTestAsset.DeleteGeneratedFixture();
        }

        [Test]
        public void NativeTextShapesComplexScriptsBidiFallbackAndOutlines()
        {
            IReadOnlyList<LottieBundledFont> definitions = LottieBundledNotoCatalog.Load();
            var fonts = new List<LottieNativeFont>();
            try
            {
                for (var index = 0; index < definitions.Count; index++)
                {
                    Assert.That(
                        LottieNativeFont.TryCreate(
                            definitions[index].Bytes,
                            0,
                            out LottieNativeFont font,
                            out string diagnostic),
                        Is.True,
                        diagnostic);
                    fonts.Add(font);
                }

                Assert.That(
                    LottieTextLayout.TryShapeWithFallback(
                        string.Empty,
                        72,
                        LottieTextDirection.Auto,
                        string.Empty,
                        fonts,
                        out LottieShapedRun[] empty,
                        out string emptyDiagnostic),
                    Is.True,
                    emptyDiagnostic);
                Assert.That(empty, Is.Empty);

                Assert.That(
                    LottieTextLayout.TryShapeWithFallback(
                        "first\u0003second",
                        72,
                        LottieTextDirection.Auto,
                        string.Empty,
                        fonts,
                        out LottieShapedRun[] paragraphRuns,
                        out string paragraphDiagnostic),
                    Is.True,
                    paragraphDiagnostic);
                Assert.That(paragraphRuns, Is.Not.Empty);

                Assert.That(
                    fonts[0].TryShape(
                        "office",
                        0,
                        6,
                        72,
                        LottieTextDirection.LeftToRight,
                        0u,
                        "en",
                        out LottieShapedGlyph[] latin,
                        out string latinDiagnostic),
                    Is.True,
                    latinDiagnostic);
                Assert.That(latin, Is.Not.Empty);
                Assert.That(latin.Length, Is.LessThan(6), "Expected an OpenType ligature.");
                Assert.That(
                    fonts[1].TryShape(
                        "السلام عليكم",
                        0,
                        "السلام عليكم".Length,
                        72,
                        LottieTextDirection.RightToLeft,
                        0u,
                        "ar",
                        out LottieShapedGlyph[] arabic,
                        out string arabicDiagnostic),
                    Is.True,
                    arabicDiagnostic);
                Assert.That(arabic, Is.Not.Empty);
                Assert.That(arabic.All(glyph => glyph.GlyphId != 0u), Is.True);
                Assert.That(
                    fonts[2].TryShape(
                        "नमस्ते दुनिया",
                        0,
                        "नमस्ते दुनिया".Length,
                        72,
                        LottieTextDirection.LeftToRight,
                        0u,
                        "hi",
                        out LottieShapedGlyph[] indic,
                        out string indicDiagnostic),
                    Is.True,
                    indicDiagnostic);
                Assert.That(indic, Is.Not.Empty);
                Assert.That(indic.All(glyph => glyph.GlyphId != 0u), Is.True);

                const string mixed = "Latin مرحبا नमस्ते 汉🙂";
                Assert.That(
                    LottieTextLayout.TryShapeWithFallback(
                        mixed,
                        72,
                        LottieTextDirection.Auto,
                        string.Empty,
                        fonts,
                        out LottieShapedRun[] fallbackRuns,
                        out string fallbackDiagnostic),
                    Is.True,
                    fallbackDiagnostic);
                Assert.That(fallbackRuns, Is.Not.Empty);
                Assert.That(
                    fallbackRuns.Select(run => run.FontIndex).Distinct().Count(),
                    Is.GreaterThanOrEqualTo(4),
                    "Expected script-appropriate Noto fallbacks for mixed text.");

                Assert.That(
                    LottieTextUnicodeLayout.TryResolveBidi(
                        "abc (مرحبا) 123",
                        LottieTextDirection.Auto,
                        out LottieBidiRun[] bidi,
                        out LottieBidiMirror[] mirrors,
                        out string bidiDiagnostic),
                    Is.True,
                    bidiDiagnostic);
                Assert.That(bidi.Length, Is.GreaterThan(1));
                Assert.That(
                    LottieTextUnicodeLayout.TryResolveBidi(
                        "(مرحبا)",
                        LottieTextDirection.RightToLeft,
                        out _,
                        out mirrors,
                        out string mirrorDiagnostic),
                    Is.True,
                    mirrorDiagnostic);
                Assert.That(mirrors, Is.Not.Empty);
                Assert.That(
                    LottieTextUnicodeLayout.TryResolveScripts(
                        "abc مرحبا नमस्ते",
                        out LottieScriptRun[] scripts,
                        out string scriptDiagnostic),
                    Is.True,
                    scriptDiagnostic);
                Assert.That(scripts.Length, Is.GreaterThanOrEqualTo(3));

                Assert.That(
                    fonts[0].TryGetOutline(
                        latin[0].GlyphId,
                        72,
                        out LottieGlyphOutlineCommand[] outline,
                        out string outlineDiagnostic),
                    Is.True,
                    outlineDiagnostic);
                Assert.That(outline, Is.Not.Empty);
                float maximum = outline.Max(command => Mathf.Max(
                    Mathf.Abs(command.X1),
                    Mathf.Abs(command.Y1),
                    Mathf.Abs(command.X2),
                    Mathf.Abs(command.Y2),
                    Mathf.Abs(command.X3),
                    Mathf.Abs(command.Y3)));
                Assert.That(maximum, Is.LessThan(500f), "Outline fixed-point scaling is wrong.");
            }
            finally
            {
                for (var index = 0; index < fonts.Count; index++)
                    fonts[index].Dispose();
            }
        }

        [Test]
        public void NativeTextRejectsSurrogateSplittingRangesAndHostileReportedCounts()
        {
            LottieBundledFont definition = LottieBundledNotoCatalog.Load()[0];
            Assert.That(
                LottieNativeFont.TryCreate(
                    definition.Bytes,
                    0,
                    out LottieNativeFont font,
                    out string createDiagnostic),
                Is.True,
                createDiagnostic);
            using (font)
            {
                const string text = "a\U0001F642b";
                Assert.That(
                    font.TryShape(
                        text,
                        2,
                        1,
                        72,
                        LottieTextDirection.LeftToRight,
                        0u,
                        "en",
                        out _,
                        out string lowSurrogateDiagnostic),
                    Is.False);
                StringAssert.Contains("splits a UTF-16 surrogate pair", lowSurrogateDiagnostic);

                Assert.That(
                    font.TryShape(
                        text,
                        0,
                        2,
                        72,
                        LottieTextDirection.LeftToRight,
                        0u,
                        "en",
                        out _,
                        out string highSurrogateDiagnostic),
                    Is.False);
                StringAssert.Contains("splits a UTF-16 surrogate pair", highSurrogateDiagnostic);

                Assert.That(
                    font.TryShape(
                        text,
                        1,
                        2,
                        72,
                        LottieTextDirection.LeftToRight,
                        0u,
                        "en",
                        out _,
                        out string pairDiagnostic),
                    Is.True,
                    pairDiagnostic);
            }

            Assert.That(
                LottieNativeFont.HasSupportedShapedGlyphCount(
                    (uint)LottieNativeFont.MaximumShapedGlyphCount),
                Is.True);
            Assert.That(
                LottieNativeFont.HasSupportedShapedGlyphCount(
                    (uint)LottieNativeFont.MaximumShapedGlyphCount + 1u),
                Is.False);
            Assert.That(
                LottieNativeFont.HasSupportedShapedRunCount(
                    (uint)LottieNativeFont.MaximumShapedRunCount + 1u),
                Is.False);
            Assert.That(
                LottieNativeFont.HasSupportedBidiMirrorCount(
                    (uint)LottieNativeFont.MaximumBidiMirrorCount + 1u),
                Is.False);
            Assert.That(
                LottieNativeFont.HasSupportedOutlineCommandCount(
                    (uint)LottieNativeFont.MaximumOutlineCommandCount + 1u),
                Is.False);
        }

        [Test]
        public void TextPlanBoundsApplyWhenNativeTextIsUnavailable()
        {
            LottieTextBakeResult exactDocument = LottieTextPlanBaker.Bake(
                "text-bound-exact",
                BuildTextFixture(new string('a', LottieTextPlanBaker.MaximumDocumentUtf16Length)),
                Array.Empty<LottieContainerResource>(),
                nativeTextAvailable: false);
            Assert.That(
                Join(exactDocument.Plan.Diagnostics),
                Does.Not.Contain("per-document UTF-16 limit"));

            LottieTextBakeResult overDocument = LottieTextPlanBaker.Bake(
                "text-bound-over",
                BuildTextFixture(new string('a', LottieTextPlanBaker.MaximumDocumentUtf16Length + 1)),
                Array.Empty<LottieContainerResource>(),
                nativeTextAvailable: false);
            StringAssert.Contains("per-document UTF-16 limit", Join(overDocument.Plan.Diagnostics));

            JObject aggregate = BuildTextFixture(new string(
                'a',
                LottieTextPlanBaker.MaximumDocumentUtf16Length));
            JArray aggregateDocuments = (JArray)aggregate["layers"][0]["t"]["d"]["k"];
            for (var index = 1;
                 index < LottieTextPlanBaker.MaximumAggregateTextUtf16Length /
                         LottieTextPlanBaker.MaximumDocumentUtf16Length;
                 index++)
            {
                aggregateDocuments.Add(((JObject)aggregateDocuments[0]).DeepClone());
            }
            LottieTextBakeResult exactAggregate = LottieTextPlanBaker.Bake(
                "text-aggregate-exact",
                aggregate,
                Array.Empty<LottieContainerResource>(),
                nativeTextAvailable: false);
            Assert.That(
                Join(exactAggregate.Plan.Diagnostics),
                Does.Not.Contain("aggregate text UTF-16 limit"));

            JObject overAggregate = (JObject)aggregate.DeepClone();
            ((JArray)overAggregate["layers"][0]["t"]["d"]["k"]).Add(new JObject
            {
                ["t"] = 1,
                ["s"] = new JObject
                {
                    ["s"] = 64,
                    ["f"] = "Missing",
                    ["t"] = "a"
                }
            });
            LottieTextBakeResult aggregateFailure = LottieTextPlanBaker.Bake(
                "text-aggregate-over",
                overAggregate,
                Array.Empty<LottieContainerResource>(),
                nativeTextAvailable: false);
            StringAssert.Contains("aggregate text UTF-16 limit", Join(aggregateFailure.Plan.Diagnostics));

            JObject keyframes = BuildTextFixture(string.Empty);
            JArray documents = (JArray)keyframes["layers"][0]["t"]["d"]["k"];
            for (var index = 1; index < LottieTextPlanBaker.MaximumTextDocumentKeyframes; index++)
                documents.Add(((JObject)documents[0]).DeepClone());
            LottieTextBakeResult exactKeyframes = LottieTextPlanBaker.Bake(
                "keyframe-bound-exact",
                keyframes,
                Array.Empty<LottieContainerResource>(),
                nativeTextAvailable: false);
            Assert.That(
                Join(exactKeyframes.Plan.Diagnostics),
                Does.Not.Contain("text document keyframe limit"));

            documents.Add(((JObject)documents[0]).DeepClone());
            LottieTextBakeResult overKeyframes = LottieTextPlanBaker.Bake(
                "keyframe-bound-over",
                keyframes,
                Array.Empty<LottieContainerResource>(),
                nativeTextAvailable: false);
            StringAssert.Contains("text document keyframe limit", Join(overKeyframes.Plan.Diagnostics));
        }

        [Test]
        public void MappedFontReadsAreBoundedValidatedAndByteSensitive()
        {
            string path = Path.Combine(Path.GetTempPath(), "BabyCheeseLottieMappedFontProbe.ttf");
            var map = ScriptableObject.CreateInstance<LottieFontMapAsset>();
            try
            {
                ConfigureSystemFontMapping(map, "Mapped", path);
                File.WriteAllBytes(path, new byte[] { 0, 1, 0, 0, 1, 2, 3, 4 });
                Assert.That(
                    map.TryResolve("Mapped", string.Empty, string.Empty, out LottieMappedFont mapped, out string diagnostic),
                    Is.True,
                    diagnostic);
                CollectionAssert.AreEqual(
                    new byte[] { 0, 1, 0, 0, 1, 2, 3, 4 },
                    mapped.Bytes);
                string initialFingerprint = map.GetSystemFontDependencyFingerprint();

                File.WriteAllBytes(path, new byte[] { 0, 1, 0, 0, 4, 3, 2, 1 });
                Assert.That(
                    map.GetSystemFontDependencyFingerprint(),
                    Is.Not.EqualTo(initialFingerprint));

                File.WriteAllBytes(path, new byte[] { 1, 2, 3, 4 });
                Assert.That(
                    map.TryResolve("Mapped", string.Empty, string.Empty, out _, out diagnostic),
                    Is.False);
                StringAssert.Contains("supported font signature", diagnostic);

                using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write))
                    stream.SetLength(LottieFontMapping.MaximumMappedFontBytes + 1L);
                Assert.That(
                    map.TryResolve("Mapped", string.Empty, string.Empty, out _, out diagnostic),
                    Is.False);
                StringAssert.Contains("256 MiB size limit", diagnostic);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(map);
                if (File.Exists(path))
                    File.Delete(path);
            }
        }

        [Test]
        public void MappedFontLargerThanSixtyFourMebibytesResolves()
        {
            string path = Path.Combine(
                Path.GetTempPath(),
                "BabyCheeseLottieLargeMappedFontProbe.ttf");
            var map = ScriptableObject.CreateInstance<LottieFontMapAsset>();
            try
            {
                ConfigureSystemFontMapping(map, "Mapped", path);
                using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write))
                {
                    stream.Write(new byte[] { 0, 1, 0, 0 }, 0, 4);
                    stream.SetLength(65L * 1024L * 1024L);
                }
                Assert.That(
                    map.TryResolve(
                        "Mapped",
                        string.Empty,
                        string.Empty,
                        out LottieMappedFont mapped,
                        out string diagnostic),
                    Is.True,
                    diagnostic);
                Assert.That(mapped.Bytes.Length, Is.EqualTo(65L * 1024L * 1024L));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(map);
                if (File.Exists(path))
                    File.Delete(path);
            }
        }

        [Test]
        public void UnchangedLengthAndWriteTimeServeCachedDependencyHash()
        {
            string path = Path.Combine(
                Path.GetTempPath(),
                "BabyCheeseLottieDependencyHashProbe.ttf");
            var map = ScriptableObject.CreateInstance<LottieFontMapAsset>();
            try
            {
                ConfigureSystemFontMapping(map, "Mapped", path);
                // An explicit stamp set through the same API on both writes: restoring a
                // stat-read time is not an exact round-trip on this runtime.
                var stamp = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                File.WriteAllBytes(path, new byte[] { 0, 1, 0, 0, 1, 2, 3, 4 });
                File.SetLastWriteTimeUtc(path, stamp);
                string initialFingerprint = map.GetSystemFontDependencyFingerprint();

                File.WriteAllBytes(path, new byte[] { 0, 1, 0, 0, 9, 9, 9, 9 });
                File.SetLastWriteTimeUtc(path, stamp);
                Assert.That(
                    map.GetSystemFontDependencyFingerprint(),
                    Is.EqualTo(initialFingerprint),
                    "A same-length, same-write-time change must serve the cached hash " +
                    "instead of re-streaming the font.");

                File.SetLastWriteTimeUtc(path, stamp.AddSeconds(2));
                Assert.That(
                    map.GetSystemFontDependencyFingerprint(),
                    Is.Not.EqualTo(initialFingerprint),
                    "A write-time change must re-hash and expose the new bytes.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(map);
                if (File.Exists(path))
                    File.Delete(path);
            }
        }

        [Test]
        public void SystemFontDependencyRegistrationRefreshesOnlyOnHashChange()
        {
            string dependencyName =
                LottieSystemFontDependencies.DependencyPrefix +
                Guid.NewGuid().ToString("N");
            try
            {
                var firstHash = Hash128.Compute("first");
                Assert.That(
                    LottieSystemFontDependencies.EnsureRegistered(dependencyName, firstHash),
                    Is.True,
                    "The first registration of a dependency must schedule a refresh.");
                Assert.That(
                    LottieSystemFontDependencies.EnsureRegistered(dependencyName, firstHash),
                    Is.False,
                    "Re-registering an unchanged hash (a domain reload) must not " +
                    "schedule a refresh.");
                Assert.That(
                    LottieSystemFontDependencies.EnsureRegistered(
                        dependencyName,
                        Hash128.Compute("second")),
                    Is.True,
                    "A changed hash must re-register and schedule a refresh.");
            }
            finally
            {
                AssetDatabase.UnregisterCustomDependencyPrefixFilter(dependencyName);
                SessionState.EraseString(
                    LottieSystemFontDependencies.SessionKeyPrefix + dependencyName);
            }
        }

        [Test]
        public void StaticFontSubsetRetainsShapedGlyphIds()
        {
            LottieBundledFont definition = LottieBundledNotoCatalog.Load()[0];
            Assert.That(
                LottieNativeFont.TryCreate(
                    definition.Bytes,
                    0,
                    out LottieNativeFont original,
                    out string createDiagnostic),
                Is.True,
                createDiagnostic);
            using (original)
            {
                const string text = "office";
                Assert.That(
                    original.TryShape(
                        text,
                        0,
                        text.Length,
                        72,
                        LottieTextDirection.LeftToRight,
                        0u,
                        "en",
                        out LottieShapedGlyph[] before,
                        out string beforeDiagnostic),
                    Is.True,
                    beforeDiagnostic);
                uint[] points = text.Select(character => (uint)character).Distinct().ToArray();
                Assert.That(
                    original.TrySubset(points, out byte[] subsetBytes, out string subsetDiagnostic),
                    Is.True,
                    subsetDiagnostic);
                Assert.That(subsetBytes.Length, Is.LessThan(definition.Bytes.Length));
                Assert.That(
                    LottieTextPlanBaker.TryReadSfntNameIds(
                        definition.Bytes,
                        0,
                        out HashSet<ushort> originalNameIds,
                        out string originalNameDiagnostic),
                    Is.True,
                    originalNameDiagnostic);
                Assert.That(
                    LottieTextPlanBaker.TryReadSfntNameIds(
                        subsetBytes,
                        0,
                        out HashSet<ushort> subsetNameIds,
                        out string subsetNameDiagnostic),
                    Is.True,
                    subsetNameDiagnostic);
                foreach (ushort requiredNameId in new ushort[] { 0, 13, 14 })
                {
                    if (originalNameIds.Contains(requiredNameId))
                    {
                        Assert.That(
                            subsetNameIds.Contains(requiredNameId),
                            Is.True,
                            $"Subset dropped source name-table record {requiredNameId}.");
                    }
                }
                Assert.That(
                    LottieNativeFont.TryCreate(
                        subsetBytes,
                        0,
                        out LottieNativeFont subset,
                        out string subsetCreateDiagnostic),
                    Is.True,
                    subsetCreateDiagnostic);
                using (subset)
                {
                    Assert.That(
                        subset.TryShape(
                            text,
                            0,
                            text.Length,
                            72,
                            LottieTextDirection.LeftToRight,
                            0u,
                            "en",
                            out LottieShapedGlyph[] after,
                            out string afterDiagnostic),
                        Is.True,
                        afterDiagnostic);
                    CollectionAssert.AreEqual(
                        before.Select(glyph => glyph.GlyphId),
                        after.Select(glyph => glyph.GlyphId));
                }
            }
        }

        [Test]
        public void BakerRewritesStaticComplexTextAndIsDeterministic()
        {
            JObject root = BuildTextFixture("office مرحبا नमस्ते 汉🙂");
            LottieTextBakeResult first = LottieTextPlanBaker.Bake(
                "fixture",
                root,
                Array.Empty<LottieContainerResource>());
            LottieTextBakeResult second = LottieTextPlanBaker.Bake(
                "fixture",
                root,
                Array.Empty<LottieContainerResource>());

            Assert.That(first.Plan.IsComplete, Is.True, Join(first.Plan.Diagnostics));
            Assert.That(first.RequiresDedicatedRuntimeText, Is.False, Join(first.Plan.Diagnostics));
            Assert.That(first.Plan.Layers.Length, Is.EqualTo(1));
            Assert.That(first.Plan.Layers[0].Documents[0].Text, Is.EqualTo("office مرحبا नमस्ते 汉🙂"));
            Assert.That(first.Plan.Fonts.Length, Is.GreaterThanOrEqualTo(4));
            Assert.That(first.Plan.Fonts.ToArray().All(font => font.IsSubsetted), Is.True);
            Assert.That(first.RenderRoot["chars"], Is.TypeOf<JArray>());
            Assert.That(((JArray)first.RenderRoot["chars"]).Count, Is.GreaterThan(0));
            string rewritten = first.RenderRoot["layers"]?[0]?["t"]?["d"]?["k"]?[0]?["s"]?
                .Value<string>("t");
            Assert.That(rewritten, Is.Not.EqualTo("office مرحبا नमस्ते 汉🙂"));
            Assert.That(first.RenderRoot.ToString(Formatting.None),
                Is.EqualTo(second.RenderRoot.ToString(Formatting.None)));
            CollectionAssert.AreEqual(
                first.Plan.Fonts.ToArray().Select(font => font.Bytes.Length),
                second.Plan.Fonts.ToArray().Select(font => font.Bytes.Length));
            Assert.That(root["chars"], Is.Null, "The source tree must remain owned by the caller.");
        }

        [Test]
        public void BakerCancellationInterruptsLongTextLayerPreparationWithoutMutation()
        {
            JObject root = BuildTextFixture("cancel me");
            var layers = (JArray)root["layers"];
            JObject template = (JObject)layers[0];
            layers.Clear();
            for (var index = 0; index < 256; index++)
            {
                var layer = (JObject)template.DeepClone();
                layer["ind"] = index + 1;
                layer["nm"] = "Text " + index;
                layers.Add(layer);
            }
            var sourceSnapshot = (JObject)root.DeepClone();
            var layerProbes = 0;

            Assert.Throws<OperationCanceledException>(() => LottieTextPlanBaker.Bake(
                "cancel-text",
                root,
                Array.Empty<LottieContainerResource>(),
                nativeTextAvailable: false,
                cancellation: (_, stage) =>
                {
                    if (!string.Equals(
                            stage,
                            "Validating text while the native text ABI is unavailable",
                            StringComparison.Ordinal))
                    {
                        return false;
                    }
                    layerProbes++;
                    return layerProbes == 4;
                }));

            Assert.That(layerProbes, Is.EqualTo(4));
            Assert.That(JToken.DeepEquals(root, sourceSnapshot), Is.True);
        }

        [TestCase("office")]
        [TestCase("السلام عليكم")]
        [TestCase("नमस्ते दुनिया")]
        public void StaticRewriteRefusesSelectiveCharactersForNonBijectiveShaping(string text)
        {
            JObject root = BuildTextFixture(text);
            AddSelectorAnimator(root, 2, 1, 0f, 1f, "Selective characters");

            LottieTextBakeResult bake = LottieTextPlanBaker.Bake(
                "selector-clusters",
                root,
                Array.Empty<LottieContainerResource>());

            Assert.That(bake.StaticRewriteFailed, Is.True, Join(bake.Plan.Diagnostics));
            Assert.That(bake.RequiresDedicatedRuntimeText, Is.True, Join(bake.Plan.Diagnostics));
            Assert.That(
                Join(bake.Plan.Diagnostics),
                Does.Contain("Selective text animator 'Selective characters'")
                    .And.Contain("based on Characters")
                    .And.Contain("local-glyph rewrite was refused"));
            Assert.That(
                bake.RenderRoot["layers"]?[0]?["t"]?["d"]?["k"]?[0]?["s"]?
                    .Value<string>("t"),
                Is.EqualTo(text));
            Assert.That(((JArray)bake.RenderRoot["chars"]).Count, Is.Zero);
        }

        [Test]
        public void StaticRewritePreservesUniformFullRangeAnimatorAcrossComplexClusters()
        {
            const string text = "office مرحبا नमस्ते 汉🙂";
            JObject root = BuildTextFixture(text);
            AddSelectorAnimator(root, 1, 3, 0f, 100f, "Uniform words");

            LottieTextBakeResult bake = LottieTextPlanBaker.Bake(
                "uniform-selector-clusters",
                root,
                Array.Empty<LottieContainerResource>());

            Assert.That(bake.Plan.IsComplete, Is.True, Join(bake.Plan.Diagnostics));
            Assert.That(bake.StaticRewriteFailed, Is.False, Join(bake.Plan.Diagnostics));
            Assert.That(bake.RequiresDedicatedRuntimeText, Is.False, Join(bake.Plan.Diagnostics));
            Assert.That(
                bake.RenderRoot["layers"]?[0]?["t"]?["d"]?["k"]?[0]?["s"]?
                    .Value<string>("t"),
                Is.Not.EqualTo(text));
        }

        [Test]
        public void StaticRewriteAllowsIndicIndexWordsButRefusesRtlWordReordering()
        {
            JObject indic = BuildTextFixture("नमस्ते दुनिया");
            AddSelectorAnimator(indic, 2, 3, 1f, 2f, "Second word");
            LottieTextBakeResult indicBake = LottieTextPlanBaker.Bake(
                "indic-index-words",
                indic,
                Array.Empty<LottieContainerResource>());

            Assert.That(indicBake.StaticRewriteFailed, Is.False, Join(indicBake.Plan.Diagnostics));
            Assert.That(
                indicBake.RequiresDedicatedRuntimeText,
                Is.False,
                Join(indicBake.Plan.Diagnostics));

            JObject arabic = BuildTextFixture("السلام عليكم");
            AddSelectorAnimator(arabic, 2, 3, 0f, 1f, "First word");
            LottieTextBakeResult arabicBake = LottieTextPlanBaker.Bake(
                "arabic-index-words",
                arabic,
                Array.Empty<LottieContainerResource>());

            Assert.That(arabicBake.StaticRewriteFailed, Is.True, Join(arabicBake.Plan.Diagnostics));
            Assert.That(
                Join(arabicBake.Plan.Diagnostics),
                Does.Contain("based on Words")
                    .And.Contain("maps to synthetic unit"));
        }

        [Test]
        public void StaticRewriteRefusesPercentageWordAndLineGlyphDenominators()
        {
            JObject words = BuildTextFixture("office two");
            AddSelectorAnimator(words, 1, 3, 0f, 50f, "Half the words");
            LottieTextBakeResult wordBake = LottieTextPlanBaker.Bake(
                "percentage-words",
                words,
                Array.Empty<LottieContainerResource>());

            Assert.That(wordBake.StaticRewriteFailed, Is.True, Join(wordBake.Plan.Diagnostics));
            Assert.That(
                Join(wordBake.Plan.Diagnostics),
                Does.Contain("based on Words with Percentage units")
                    .And.Contain("authored selector units"));

            JObject lines = BuildTextFixture("office\rनमस्ते");
            AddSelectorAnimator(lines, 1, 4, 0f, 50f, "First line");
            LottieTextBakeResult lineBake = LottieTextPlanBaker.Bake(
                "percentage-lines",
                lines,
                Array.Empty<LottieContainerResource>());

            Assert.That(lineBake.StaticRewriteFailed, Is.True, Join(lineBake.Plan.Diagnostics));
            Assert.That(
                Join(lineBake.Plan.Diagnostics),
                Does.Contain("based on Lines with Percentage units")
                    .And.Contain("authored selector units"));
        }

        [Test]
        public void StaticRewriteAllowsIndexLinesAcrossComplexClusters()
        {
            JObject root = BuildTextFixture("office\rनमस्ते");
            AddSelectorAnimator(root, 2, 4, 0f, 1f, "First line");

            LottieTextBakeResult bake = LottieTextPlanBaker.Bake(
                "index-lines",
                root,
                Array.Empty<LottieContainerResource>());

            Assert.That(bake.Plan.IsComplete, Is.True, Join(bake.Plan.Diagnostics));
            Assert.That(bake.StaticRewriteFailed, Is.False, Join(bake.Plan.Diagnostics));
            Assert.That(bake.RequiresDedicatedRuntimeText, Is.False, Join(bake.Plan.Diagnostics));
        }

        [Test]
        public void UnavailableNativeTextAbiRetainsSourceAndFallsBackWithoutPretendingParity()
        {
            JObject root = BuildTextFixture("office مرحبا नमस्ते");
            LottieTextBakeResult bake = LottieTextPlanBaker.Bake(
                "unavailable-text",
                root,
                Array.Empty<LottieContainerResource>(),
                nativeTextAvailable: false);

            Assert.That(bake.Plan.IsComplete, Is.False);
            Assert.That(bake.Plan.NativePreparationUnavailable, Is.True);
            Assert.That(bake.Plan.HasText, Is.False);
            Assert.That(bake.Plan.Fonts.Length, Is.Zero);
            Assert.That(bake.Plan.HasRuntimeTemplate, Is.False);
            Assert.That(bake.RequiresDedicatedRuntimeText, Is.False);
            Assert.That(bake.StaticRewriteFailed, Is.False);
            Assert.That(
                Join(bake.Plan.Diagnostics),
                Does.Contain("native text ABI is unavailable")
                    .And.Contain("native playback is disabled")
                    .And.Contain("managed mesh-able subset"));
            Assert.That(JToken.DeepEquals(root, bake.RenderRoot), Is.True);
            Assert.That(bake.RenderRoot, Is.Not.SameAs(root));

#if !(UNITY_EDITOR_OSX || UNITY_EDITOR_WIN || UNITY_EDITOR_LINUX)
            Assert.That(LottieTextNative.IsSupportedPlatform, Is.False);
#endif

            var frame = new LottieBakedMeshFrame(
                new[] { Vector3.zero, Vector3.right, Vector3.up },
                new Color32[] { Color.white, Color.white, Color.white },
                new[] { 0, 1, 2 },
                new Bounds(
                    new Vector3(0.5f, 0.5f, 0f),
                    new Vector3(1f, 1f, 0f)));
            var asset = ScriptableObject.CreateInstance<LottieAsset>();
            asset.name = "Text ABI unavailable";
            asset.SetImportedData(
                "unavailable-text",
                "Unavailable Text",
                "5.12.2",
                512,
                256,
                30f,
                0f,
                60f,
                RenderPath.Native,
                LottieFeature.Text,
                "Native: text.",
                Join(bake.Plan.Diagnostics),
                LottieBakedIrWriter.Write(new[] { frame }),
                Encoding.UTF8.GetBytes(bake.RenderRoot.ToString(Formatting.None)),
                Array.Empty<LottieMarker>(),
                Array.Empty<LottieLayerRouteInfo>(),
                string.Empty,
                Array.Empty<LottieTheme>(),
                Array.Empty<LottieBinding>(),
                Array.Empty<byte>(),
                bake.Plan);
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);

            var renderObject = new GameObject("Unavailable Native Text Fallback");
            renderObject.SetActive(false);
            try
            {
                var renderer = renderObject.AddComponent<LottieRenderer>();
                renderer.BackendPreference = LottieBackendPreference.Native;
                renderer.Asset = asset;
#if UNITY_EDITOR_OSX || UNITY_EDITOR_WIN || UNITY_EDITOR_LINUX
                LogAssert.Expect(
                    LogType.Warning,
                    "Lottie asset 'Text ABI unavailable' requires the native path for Text, but " +
                    "native text preprocessing was unavailable when this asset variant was " +
                    "imported. Reimport it in an editor where the BabyCheese native text ABI " +
                    "is packaged; until then only the managed mesh-able subset can render. " +
                    "Rendering the baked mesh-able subset; parity features are skipped.");
#else
                LogAssert.Expect(
                    LogType.Warning,
                    "Lottie asset 'Text ABI unavailable' requires the native path for Text, but " +
                    "no ThorVG binary is available for this platform. Rendering the baked " +
                    "mesh-able subset; parity features are skipped.");
#endif
                renderObject.SetActive(true);

                Assert.That(renderer.ActiveRenderPath, Is.EqualTo(RenderPath.Mesh));
                Assert.That(renderer.OutputTexture, Is.Null);
                Assert.That(renderer.VertexCount, Is.GreaterThan(0));
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(renderObject);
                UnityEngine.Object.DestroyImmediate(asset);
            }
        }

        [Test]
        public void UnavailableNativeTextAbiDoesNotMaskMalformedTextSource()
        {
            JObject root = BuildTextFixture("Hello");
            ((JObject)root["layers"]?[0]?["t"]?["d"])?.Remove("k");

            LottieTextBakeResult bake = LottieTextPlanBaker.Bake(
                "malformed-unavailable-text",
                root,
                Array.Empty<LottieContainerResource>(),
                nativeTextAvailable: false);

            Assert.That(bake.Plan.IsComplete, Is.False);
            Assert.That(bake.Plan.NativePreparationUnavailable, Is.False);
            Assert.That(
                Join(bake.Plan.Diagnostics),
                Does.Contain("has no supported text-document keys")
                    .And.Contain("native text ABI is unavailable"));
        }

        [Test]
        public void ImporterPersistsStaticMultiscriptPlansForBaseAndThemeAndRendersNativeJson()
        {
            const string text = "office مرحبا नमस्ते 汉🙂";
            const string manifest =
                "{\"version\":\"2\",\"initial\":{\"animation\":\"fixture\"}," +
                "\"animations\":[{\"id\":\"fixture\",\"themes\":[\"night\"]," +
                "\"initialTheme\":\"night\"}]," +
                "\"themes\":[{\"id\":\"night\",\"name\":\"Night\"}]}";
            File.WriteAllBytes(
                StaticProbePath,
                CreateArchive(
                    ("manifest.json", Encoding.UTF8.GetBytes(manifest)),
                    ("a/fixture.json", Encoding.UTF8.GetBytes(
                        BuildTextFixture(text).ToString(Formatting.None))),
                    ("t/night.json", Encoding.UTF8.GetBytes("{\"rules\":[]}"))));
            AssetDatabase.ImportAsset(
                StaticProbePath,
                ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);

            LottieAsset asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(StaticProbePath);
            Assert.That(asset, Is.Not.Null);
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            AssertStaticTextPlan(asset.TextPlan, text);
            Assert.That(asset.Themes.Length, Is.EqualTo(1));
            AssertStaticTextPlan(asset.Themes[0].TextPlan, text);
            Assert.That(
                asset.Themes[0].TextPlan.Layers[0].CompositionSlot,
                Is.EqualTo(asset.TextPlan.Layers[0].CompositionSlot));
            Assert.That(
                asset.Themes[0].TextPlan.Layers[0].SourceArraySlot,
                Is.EqualTo(asset.TextPlan.Layers[0].SourceArraySlot));

            JObject nativeRoot = JObject.Parse(Encoding.UTF8.GetString(asset.SourceJsonUtf8));
            JObject themedNativeRoot = JObject.Parse(
                Encoding.UTF8.GetString(asset.Themes[0].SourceJsonUtf8));
            AssertRewrittenNativeText(nativeRoot, text);
            AssertRewrittenNativeText(themedNativeRoot, text);

#if UNITY_EDITOR_OSX || UNITY_EDITOR_WIN || UNITY_EDITOR_LINUX
            var renderObject = new GameObject("Imported Static Text ThorVG Test");
            try
            {
                var renderer = renderObject.AddComponent<LottieRenderer>();
                renderer.BackendPreference = LottieBackendPreference.Native;
                renderer.Asset = asset;
                Assert.That(renderer.ActiveRenderPath, Is.EqualTo(RenderPath.Native));
                Assert.That(renderer.OutputTexture, Is.TypeOf<Texture2D>());
                Assert.That(
                    ((Texture2D)renderer.OutputTexture).GetPixels32().Any(pixel => pixel.a != 0),
                    Is.True,
                    "The importer-persisted rewritten native JSON rendered a blank frame.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(renderObject);
            }
#endif
        }

        [Test]
        public void ImporterBuildsDynamicMultilayerThemeTemplatesAndRendererReloadsText()
        {
            const string manifest =
                "{\"version\":\"2\",\"initial\":{\"animation\":\"fixture\"}," +
                "\"animations\":[{\"id\":\"fixture\",\"themes\":[\"night\"]}]," +
                "\"themes\":[{\"id\":\"night\",\"name\":\"Night\"}]}";
            JObject dynamicRoot = BuildDynamicTextFixture();
            File.WriteAllBytes(
                DynamicProbePath,
                CreateArchive(
                    ("manifest.json", Encoding.UTF8.GetBytes(manifest)),
                    ("a/fixture.json", Encoding.UTF8.GetBytes(
                        dynamicRoot.ToString(Formatting.None))),
                    ("t/night.json", Encoding.UTF8.GetBytes("{\"rules\":[]}"))));
            AssetDatabase.ImportAsset(
                DynamicProbePath,
                ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);

            var map = ScriptableObject.CreateInstance<LottieFontMapAsset>();
            var mapSerialized = new SerializedObject(map);
            mapSerialized.FindProperty("markAllTextDynamic").boolValue = true;
            mapSerialized.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.CreateAsset(map, FontMapProbePath);

            var importer = AssetImporter.GetAtPath(DynamicProbePath) as LottieImporter;
            Assert.That(importer, Is.Not.Null);
            var importerSerialized = new SerializedObject(importer);
            importerSerialized.FindProperty("fontMap").objectReferenceValue = map;
            importerSerialized.ApplyModifiedPropertiesWithoutUndo();
            importer.SaveAndReimport();

            LottieAsset asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(DynamicProbePath);
            Assert.That(asset, Is.Not.Null);
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            Assert.That(asset.Bindings.Length, Is.EqualTo(1));
            Assert.That(asset.Bindings[0].Id, Is.EqualTo("Text"));
            Assert.That(asset.Bindings[0].ValueKind, Is.EqualTo(LottieBindingValueKind.Text));
            AssertDynamicTextPlan(asset.TextPlan, 2, "Text");
            Assert.That(
                asset.TextPlan.Layers.ToArray().All(layer => layer.Documents.Length == 2),
                Is.True);
            Assert.That(
                asset.TextPlan.Layers.ToArray().All(layer => layer.Animators.Length == 1),
                Is.True);
            Assert.That(asset.Themes.Length, Is.EqualTo(1));
            AssertDynamicTextPlan(asset.Themes[0].TextPlan, 2, "Text");

            const string mixed = "office (مرحبا) नमस्ते 汉🙂";
            AssertRuntimeTemplateMaterializes(
                asset.TextPlan,
                asset.SourceJsonUtf8,
                mixed);
            AssertRuntimeTemplateMaterializes(
                asset.Themes[0].TextPlan,
                asset.Themes[0].SourceJsonUtf8,
                mixed);

#if UNITY_EDITOR_OSX || UNITY_EDITOR_WIN || UNITY_EDITOR_LINUX
            var renderObject = new GameObject("Dynamic Text ThorVG Test");
            try
            {
                var renderer = renderObject.AddComponent<LottieRenderer>();
                renderer.BackendPreference = LottieBackendPreference.Native;
                renderer.Asset = asset;
                Assert.That(renderer.ActiveRenderPath, Is.EqualTo(RenderPath.Native));
                Assert.That(renderer.OutputTexture, Is.TypeOf<Texture2D>());
                renderer.SeekSeconds(0.75f);
                renderer.Play();
                Assert.That(renderer.SetTheme("night"), Is.True);
                Assert.That(renderer.TimeSeconds, Is.EqualTo(0.75f).Within(0.0001f));
                Assert.That(renderer.IsPlaying, Is.True);
                Assert.That(renderer.TrySetText("Text", null), Is.False);
                Assert.That(renderer.TrySetText("Text", "\ud800"), Is.False);
                Assert.That(renderer.TrySetText("missing", mixed), Is.False);

                Assert.That(renderer.TrySetText("Text", mixed), Is.True);
                Assert.That(renderer.ActiveThemeId, Is.EqualTo("night"));
                Assert.That(renderer.TimeSeconds, Is.EqualTo(0.75f).Within(0.0001f));
                Assert.That(renderer.IsPlaying, Is.True);
                Assert.That(renderer.BuildNativeBindingSlotJson(), Is.Empty,
                    "Raw complex text must never be sent through ThorVG's slot/SFNT path.");
                Assert.That(
                    ((Texture2D)renderer.OutputTexture).GetPixels32().Any(pixel => pixel.a != 0),
                    Is.True,
                    "Runtime-shaped mixed-direction text rendered a blank native texture.");

                Assert.That(renderer.TrySetText("Text", string.Empty), Is.True);
                Assert.That(renderer.ResetBinding("Text"), Is.True);
                Assert.That(renderer.TrySetText("Text", "مرحبا 汉🙂"), Is.True);
                renderer.ResetBindings();
                Assert.That(renderer.TimeSeconds, Is.EqualTo(0.75f).Within(0.0001f));
                Assert.That(renderer.IsPlaying, Is.True);
                Assert.That(renderer.ActiveThemeId, Is.EqualTo("night"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(renderObject);
            }

            var canvasObject = new GameObject("Dynamic Text Canvas", typeof(Canvas));
            var graphicObject = new GameObject(
                "Dynamic Text Lottie Graphic",
                typeof(RectTransform),
                typeof(CanvasRenderer));
            try
            {
                graphicObject.transform.SetParent(canvasObject.transform, false);
                var graphic = graphicObject.AddComponent<LottieGraphic>();
                graphic.BackendPreference = LottieBackendPreference.Native;
                graphic.Asset = asset;
                Assert.That(graphic.ActiveRenderPath, Is.EqualTo(RenderPath.Native));
                graphic.SeekSeconds(0.75f);
                graphic.Play();
                Assert.That(graphic.SetTheme("night"), Is.True);
                Assert.That(graphic.TrySetText("Text", mixed), Is.True);
                Assert.That(graphic.ActiveThemeId, Is.EqualTo("night"));
                Assert.That(graphic.TimeSeconds, Is.EqualTo(0.75f).Within(0.0001f));
                Assert.That(graphic.IsPlaying, Is.True);
                Assert.That(
                    ((Texture2D)graphic.OutputTexture).GetPixels32().Any(pixel => pixel.a != 0),
                    Is.True,
                    "Runtime-shaped Canvas text rendered a blank native texture.");
                Assert.That(graphic.ResetBinding("Text"), Is.True);
                Assert.That(graphic.TrySetText("Text", "مرحبا 汉🙂"), Is.True);
                graphic.ResetBindings();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(canvasObject);
            }
#endif
        }

        [Test]
        public void ImporterMapsSourceTextExpressionToDedicatedRuntimeText()
        {
            JObject root = BuildTextFixture("Expression fallback مرحبا");
            var documentProperty = (JObject)root["layers"]?[0]?["t"]?["d"];
            Assert.That(documentProperty, Is.Not.Null);
            documentProperty["x"] = "sourceText";
            File.WriteAllBytes(
                ExpressionProbePath,
                Gzip(Encoding.UTF8.GetBytes(root.ToString(Formatting.None))));
            AssetDatabase.ImportAsset(
                ExpressionProbePath,
                ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);

            LottieAsset asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(ExpressionProbePath);
            Assert.That(asset, Is.Not.Null);
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);
            Assert.That(asset.Bindings.Length, Is.EqualTo(1));
            Assert.That(asset.Bindings[0].Id, Is.EqualTo("animation:$/layers/0/t/d"));
            Assert.That(asset.Bindings[0].PropertyPath, Is.EqualTo("$/layers/0/t/d"));
            Assert.That(asset.Bindings[0].ValueKind, Is.EqualTo(LottieBindingValueKind.Text));
            Assert.That(asset.Bindings[0].TextFallback, Is.EqualTo("Expression fallback مرحبا"));
            AssertDynamicTextPlan(asset.TextPlan, 1, asset.Bindings[0].Id);
            AssertRuntimeTemplateMaterializes(
                asset.TextPlan,
                asset.SourceJsonUtf8,
                "office (مرحبا) नमस्ते 汉🙂");
            Assert.That(
                Encoding.UTF8.GetString(asset.SourceJsonUtf8.ToArray()),
                Does.Not.Contain("\"slots\""),
                "Dedicated runtime text must not create a ThorVG raw-value slot.");
        }

        [Test]
        public void StaticRewriteSupportsMoreThan124AnimatorGlyphsWithPuaSelectors()
        {
            string text = string.Concat(
                Enumerable.Range(0, 130).Select(index => (char)(0x4e00 + index)));
            JObject root = BuildTextFixture(text);
            root["w"] = 4096;
            root["h"] = 256;
            JObject layer = (JObject)root["layers"]?[0];
            JObject document = (JObject)layer?["t"]?["d"]?["k"]?[0]?["s"];
            Assert.That(layer, Is.Not.Null);
            Assert.That(document, Is.Not.Null);
            layer["ks"]["p"]["k"] = new JArray(20, 128, 0);
            document["s"] = 24;
            document["lh"] = 30;
            layer["t"]["a"] = new JArray(
                new JObject
                {
                    ["nm"] = "Last glyph red",
                    ["s"] = new JObject
                    {
                        ["r"] = 2,
                        ["b"] = 1,
                        ["sh"] = 1,
                        ["s"] = new JObject { ["a"] = 0, ["k"] = 129 },
                        ["e"] = new JObject { ["a"] = 0, ["k"] = 130 },
                        ["o"] = new JObject { ["a"] = 0, ["k"] = 0 },
                        ["a"] = new JObject { ["a"] = 0, ["k"] = 100 }
                    },
                    ["a"] = new JObject
                    {
                        ["fc"] = new JObject
                        {
                            ["a"] = 0,
                            ["k"] = new JArray(1, 0, 0)
                        }
                    }
                });

            LottieTextBakeResult bake = LottieTextPlanBaker.Bake(
                "fixture",
                root,
                Array.Empty<LottieContainerResource>());
            Assert.That(bake.Plan.IsComplete, Is.True, Join(bake.Plan.Diagnostics));
            Assert.That(bake.StaticRewriteFailed, Is.False, Join(bake.Plan.Diagnostics));
            Assert.That(bake.RequiresDedicatedRuntimeText, Is.False, Join(bake.Plan.Diagnostics));
            Assert.That(bake.Plan.Layers[0].Animators.Length, Is.EqualTo(1));
            string rewritten = bake.RenderRoot["layers"]?[0]?["t"]?["d"]?["k"]?[0]?["s"]?
                .Value<string>("t");
            Assert.That(rewritten, Is.Not.Null);
            List<uint> selectors = ReadScalars(rewritten);
            Assert.That(selectors.Count, Is.EqualTo(130));
            Assert.That(
                selectors.All(IsPrivateUseScalar),
                Is.True,
                "Every non-space static glyph selector must use private-use Unicode.");
            Assert.That(((JArray)bake.RenderRoot["chars"]).Count, Is.EqualTo(130));
            Assert.That(
                bake.RenderRoot["layers"]?[0]?["t"]?["a"]?[0]?["s"]?.Value<int>("r"),
                Is.EqualTo(2));

#if UNITY_EDITOR_OSX || UNITY_EDITOR_WIN || UNITY_EDITOR_LINUX
            LottieAsset golden = AssetDatabase.LoadAssetAtPath<LottieAsset>(PackageFixturePath);
            Assert.That(
                golden,
                Is.Not.Null,
                $"Missing package test fixture '{PackageFixturePath}'.");
            Assert.That(golden.IsValid, Is.True, golden.ImportDiagnostic);
            var asset = ScriptableObject.CreateInstance<LottieAsset>();
            var renderObject = new GameObject("Large Static Text Selector Test");
            try
            {
                asset.SetImportedData(
                    "large-text-selector",
                    "Large Text Selector",
                    "5.12.2",
                    4096,
                    256,
                    30f,
                    0f,
                    60f,
                    RenderPath.Native,
                    LottieFeature.Text,
                    "text",
                    string.Empty,
                    golden.BakedIr.ToArray(),
                    Encoding.UTF8.GetBytes(bake.RenderRoot.ToString(Formatting.None)),
                    Array.Empty<LottieMarker>(),
                    Array.Empty<LottieLayerRouteInfo>(),
                    string.Empty,
                    Array.Empty<LottieTheme>(),
                    Array.Empty<LottieBinding>(),
                    Array.Empty<byte>(),
                    bake.Plan);
                Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);

                var renderer = renderObject.AddComponent<LottieRenderer>();
                renderer.BackendPreference = LottieBackendPreference.Native;
                renderer.Asset = asset;
                Assert.That(renderer.ActiveRenderPath, Is.EqualTo(RenderPath.Native));
                var texture = renderer.OutputTexture as Texture2D;
                Assert.That(texture, Is.Not.Null);
                Color32[] pixels = texture.GetPixels32();
                int opaqueMinimumX = int.MaxValue;
                int opaqueMaximumX = int.MinValue;
                int redMinimumX = int.MaxValue;
                for (var index = 0; index < pixels.Length; index++)
                {
                    Color32 pixel = pixels[index];
                    if (pixel.a == 0)
                        continue;
                    int x = index % texture.width;
                    opaqueMinimumX = Math.Min(opaqueMinimumX, x);
                    opaqueMaximumX = Math.Max(opaqueMaximumX, x);
                    if (pixel.r > pixel.g + 24 && pixel.r > pixel.b + 24)
                        redMinimumX = Math.Min(redMinimumX, x);
                }
                Assert.That(opaqueMaximumX, Is.GreaterThan(opaqueMinimumX));
                Assert.That(redMinimumX, Is.LessThan(int.MaxValue),
                    "The index selector did not color any rendered glyph red.");
                Assert.That(
                    redMinimumX,
                    Is.GreaterThan(opaqueMinimumX +
                        (opaqueMaximumX - opaqueMinimumX) * 0.8f),
                    "The index selector did not target the final glyph by Unicode codepoint.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(renderObject);
                UnityEngine.Object.DestroyImmediate(asset);
            }
#endif
        }

        [Test]
        public void StaticSyntheticGlyphMetricsRejectNonFiniteBoundaryValues()
        {
            Assert.That(
                LottieSyntheticGlyphWriter.TryValidateFiniteShapedMetrics(
                    10f,
                    1f,
                    -2f,
                    1f,
                    out string validDiagnostic),
                Is.True,
                validDiagnostic);
            Assert.That(
                LottieSyntheticGlyphWriter.TryValidateFiniteShapedMetrics(
                    float.NaN,
                    0f,
                    0f,
                    1f,
                    out string shapedDiagnostic),
                Is.False);
            Assert.That(
                shapedDiagnostic,
                Is.EqualTo("HarfBuzz produced a non-finite glyph advance or offset."));
            Assert.That(
                LottieSyntheticGlyphWriter.TryValidateFiniteShapedMetrics(
                    float.MaxValue,
                    0f,
                    0f,
                    100f,
                    out string overflowDiagnostic),
                Is.False);
            Assert.That(overflowDiagnostic, Is.EqualTo(shapedDiagnostic));

            Assert.That(
                LottieSyntheticGlyphWriter.TryTransformFiniteOutlineCoordinate(
                    float.PositiveInfinity,
                    0f,
                    0f,
                    0f,
                    1f,
                    out _,
                    out string outlineDiagnostic),
                Is.False);
            Assert.That(
                outlineDiagnostic,
                Is.EqualTo("FreeType produced a non-finite glyph coordinate."));
            Assert.That(
                LottieSyntheticGlyphWriter.TryTransformFiniteOutlineCoordinate(
                    float.MaxValue,
                    0f,
                    float.MaxValue,
                    0f,
                    2f,
                    out _,
                    out string outlineOverflowDiagnostic),
                Is.False);
            Assert.That(outlineOverflowDiagnostic, Is.EqualTo(outlineDiagnostic));
        }

#if UNITY_EDITOR_OSX || UNITY_EDITOR_WIN || UNITY_EDITOR_LINUX
        [Test]
        public void StaticComplexBakeRendersNonBlankThroughThorVG()
        {
            LottieTextBakeResult bake = LottieTextPlanBaker.Bake(
                "fixture",
                BuildTextFixture("office مرحبا नमस्ते 汉🙂"),
                Array.Empty<LottieContainerResource>());
            Assert.That(bake.Plan.IsComplete, Is.True, Join(bake.Plan.Diagnostics));
            Assert.That(bake.RequiresDedicatedRuntimeText, Is.False, Join(bake.Plan.Diagnostics));

            LottieAsset golden = AssetDatabase.LoadAssetAtPath<LottieAsset>(PackageFixturePath);
            Assert.That(
                golden,
                Is.Not.Null,
                $"Missing package test fixture '{PackageFixturePath}'.");
            Assert.That(golden.IsValid, Is.True, golden.ImportDiagnostic);
            var asset = ScriptableObject.CreateInstance<LottieAsset>();
            var renderObject = new GameObject("Static Complex Text ThorVG Test");
            try
            {
                asset.SetImportedData(
                    "text-render",
                    "Text Render",
                    "5.12.2",
                    512,
                    256,
                    30f,
                    0f,
                    60f,
                    RenderPath.Native,
                    LottieFeature.Text,
                    "text",
                    string.Empty,
                    golden.BakedIr.ToArray(),
                    Encoding.UTF8.GetBytes(bake.RenderRoot.ToString(Formatting.None)),
                    Array.Empty<LottieMarker>(),
                    Array.Empty<LottieLayerRouteInfo>(),
                    string.Empty,
                    Array.Empty<LottieTheme>(),
                    Array.Empty<LottieBinding>(),
                    Array.Empty<byte>(),
                    bake.Plan);
                Assert.That(asset.IsValid, Is.True);

                var renderer = renderObject.AddComponent<LottieRenderer>();
                renderer.BackendPreference = LottieBackendPreference.Native;
                renderer.Asset = asset;
                Assert.That(renderer.ActiveRenderPath, Is.EqualTo(RenderPath.Native));
                Assert.That(renderer.OutputTexture, Is.TypeOf<Texture2D>());
                Color32[] pixels = ((Texture2D)renderer.OutputTexture).GetPixels32();
                Assert.That(
                    pixels.Any(pixel => pixel.a != 0),
                    Is.True,
                    "ThorVG accepted the rewritten Lottie but rendered a blank text frame.");
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(renderObject);
                UnityEngine.Object.DestroyImmediate(asset);
            }
        }
#endif

        [Test]
        public void DynamicLayerRetainsFullFallbackAndRequiresDedicatedRuntimeText()
        {
            var map = ScriptableObject.CreateInstance<LottieFontMapAsset>();
            try
            {
                var serialized = new SerializedObject(map);
                serialized.FindProperty("markAllTextDynamic").boolValue = true;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                LottieTextBakeResult result = LottieTextPlanBaker.Bake(
                    "fixture",
                    BuildTextFixture("Hello مرحبا"),
                    Array.Empty<LottieContainerResource>(),
                    map);
                Assert.That(result.Plan.IsComplete, Is.True, Join(result.Plan.Diagnostics));
                Assert.That(result.RequiresDedicatedRuntimeText, Is.True);
                Assert.That(result.Plan.Layers[0].SupportsDynamicText, Is.True);
                Assert.That(result.Plan.Layers[0].DynamicTextKey, Is.EqualTo("Text"));
                Assert.That(result.Plan.Fonts.Length, Is.EqualTo(5));
                Assert.That(result.Plan.Fonts.ToArray().All(font => !font.IsSubsetted), Is.True);
                Assert.That(result.Plan.Fonts.ToArray().All(font => font.SupportsDynamicText), Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(map);
            }
        }

        [Test]
        public void RuntimeTemplateRejectsMalformedInputsAndAcceptsFallbackAndEmptyText()
        {
            var map = ScriptableObject.CreateInstance<LottieFontMapAsset>();
            try
            {
                var serialized = new SerializedObject(map);
                serialized.FindProperty("markAllTextDynamic").boolValue = true;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                LottieTextBakeResult bake = LottieTextPlanBaker.Bake(
                    "fixture",
                    BuildTextFixture("Fallback"),
                    Array.Empty<LottieContainerResource>(),
                    map);
                Assert.That(bake.Plan.IsComplete, Is.True, Join(bake.Plan.Diagnostics));
                Assert.That(
                    LottieRuntimeText.TryCreate(
                        bake.Plan,
                        out LottieRuntimeText runtimeText,
                        out string createDiagnostic),
                    Is.True,
                    createDiagnostic);
                using (runtimeText)
                {
                    byte[] source = Encoding.UTF8.GetBytes(
                        bake.RenderRoot.ToString(Formatting.None));
                    Assert.That(
                        runtimeText.TryBuild(
                            source,
                            null,
                            out byte[] fallbackJson,
                            out string fallbackDiagnostic),
                        Is.True,
                        fallbackDiagnostic);
                    Assert.That(() => JObject.Parse(Encoding.UTF8.GetString(fallbackJson)),
                        Throws.Nothing);

                    Assert.That(
                        runtimeText.TryBuild(
                            source,
                            new[] { string.Empty },
                            out byte[] emptyJson,
                            out string emptyDiagnostic),
                        Is.True,
                        emptyDiagnostic);
                    Assert.That(() => JObject.Parse(Encoding.UTF8.GetString(emptyJson)),
                        Throws.Nothing);

                    Assert.That(
                        runtimeText.TryBuild(
                            source,
                            Array.Empty<string>(),
                            out _,
                            out string countDiagnostic),
                        Is.False);
                    Assert.That(countDiagnostic, Does.Contain("override count"));

                    byte[] malformedUtf8 = { 0xff, 0xfe, 0xfd };
                    Assert.That(
                        runtimeText.TryBuild(
                            malformedUtf8,
                            null,
                            out _,
                            out string utf8Diagnostic),
                        Is.False);
                    Assert.That(utf8Diagnostic, Does.Contain("not UTF-8"));

                    string missingMarker = Encoding.UTF8.GetString(source).Replace(
                        "\"" + bake.Plan.RuntimeFontMarker + "\"",
                        "{}");
                    Assert.That(
                        runtimeText.TryBuild(
                            Encoding.UTF8.GetBytes(missingMarker),
                            null,
                            out _,
                            out string markerDiagnostic),
                        Is.False);
                    Assert.That(markerDiagnostic, Does.Contain("font list"));
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(map);
            }
        }

        [Test]
        public void TextAnimatorEvaluatorAppliesSelectorWeight()
        {
            LottieTextTrack Constant(params float[] values)
            {
                var vector = new Vector4(
                    values.Length > 0 ? values[0] : 0f,
                    values.Length > 1 ? values[1] : 0f,
                    values.Length > 2 ? values[2] : 0f,
                    values.Length > 3 ? values[3] : 0f);
                return new LottieTextTrack(
                    Math.Max(1, values.Length),
                    new[]
                    {
                        new LottieTextTrackKeyframe(
                            0f,
                            vector,
                            true,
                            Vector2.zero,
                            Vector2.one)
                    });
            }

            var selector = new LottieTextSelectorPlan(
                LottieTextSelectorUnits.Percentage,
                LottieTextSelectorBasedOn.Characters,
                LottieTextSelectorShape.Square,
                false,
                0,
                Constant(0f),
                Constant(100f),
                null,
                Constant(100f),
                Constant(100f),
                null,
                null);
            var animator = new LottieTextAnimatorPlan(
                "move",
                selector,
                Constant(10f, 20f, 0f),
                null,
                null,
                Constant(50f),
                null,
                null,
                null,
                null);
            var selection = new LottieTextSelectionContext(2, 5, 2, 5, 0, 1, 0, 1);
            var initial = new LottieTextGlyphStyle
            {
                Scale = Vector3.one,
                Opacity = 1f,
                FillColor = Color.white,
                StrokeColor = Color.black
            };
            LottieTextGlyphStyle result = LottieTextAnimatorEvaluator.Evaluate(
                new[] { animator },
                selection,
                0f,
                initial);
            Assert.That(result.Position, Is.EqualTo(new Vector3(10f, 20f, 0f)));
            Assert.That(result.Opacity, Is.EqualTo(0.5f).Within(0.0001f));
        }

        private static JObject BuildTextFixture(string text)
        {
            return JObject.Parse(
                "{" +
                "\"v\":\"5.12.2\",\"fr\":30,\"ip\":0,\"op\":60,\"w\":512,\"h\":256," +
                "\"fonts\":{\"list\":[{\"fName\":\"Missing\",\"fFamily\":\"Missing\",\"fStyle\":\"Regular\"}]}," +
                "\"layers\":[{" +
                "\"ddd\":0,\"ty\":5,\"ind\":1,\"nm\":\"Text\",\"sr\":1,\"st\":0,\"ip\":0,\"op\":60," +
                "\"ks\":{\"o\":{\"a\":0,\"k\":100},\"r\":{\"a\":0,\"k\":0},\"p\":{\"a\":0,\"k\":[48,128,0]},\"a\":{\"a\":0,\"k\":[0,0,0]},\"s\":{\"a\":0,\"k\":[100,100,100]}}," +
                "\"t\":{\"d\":{\"k\":[{\"t\":0,\"s\":{" +
                "\"s\":64,\"f\":\"Missing\",\"t\":" + JToken.FromObject(text).ToString(Formatting.None) + "," +
                "\"j\":0,\"tr\":0,\"lh\":76.8,\"ls\":0,\"fc\":[1,1,1],\"sc\":[0,0,0],\"sw\":0,\"of\":false}}]}," +
                "\"a\":[]}}]}"
            );
        }

        private static void ConfigureSystemFontMapping(
            LottieFontMapAsset map,
            string fontName,
            string path)
        {
            var serialized = new SerializedObject(map);
            SerializedProperty mappings = serialized.FindProperty("mappings");
            mappings.arraySize = 1;
            SerializedProperty mapping = mappings.GetArrayElementAtIndex(0);
            mapping.FindPropertyRelative("lottieFontName").stringValue = fontName;
            mapping.FindPropertyRelative("allowSystemFont").boolValue = true;
            mapping.FindPropertyRelative("systemFontPath").stringValue = path;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void AddSelectorAnimator(
            JObject root,
            int units,
            int basedOn,
            float start,
            float end,
            string name)
        {
            JObject layer = (JObject)root["layers"]?[0];
            Assert.That(layer, Is.Not.Null);
            layer["t"]["a"] = new JArray(
                new JObject
                {
                    ["nm"] = name,
                    ["s"] = new JObject
                    {
                        ["r"] = units,
                        ["b"] = basedOn,
                        ["sh"] = 1,
                        ["rn"] = 0,
                        ["s"] = new JObject { ["a"] = 0, ["k"] = start },
                        ["e"] = new JObject { ["a"] = 0, ["k"] = end },
                        ["o"] = new JObject { ["a"] = 0, ["k"] = 0 },
                        ["a"] = new JObject { ["a"] = 0, ["k"] = 100 }
                    },
                    ["a"] = new JObject
                    {
                        ["o"] = new JObject { ["a"] = 0, ["k"] = 50 }
                    }
                });
        }

        private static JObject BuildDynamicTextFixture()
        {
            JObject root = BuildTextFixture("Fallback مرحبا");
            JObject layer = (JObject)root["layers"]?[0];
            JArray documents = (JArray)layer?["t"]?["d"]?["k"];
            Assert.That(layer, Is.Not.Null);
            Assert.That(documents, Is.Not.Null);
            var secondDocument = (JObject)documents[0].DeepClone();
            secondDocument["t"] = 30;
            secondDocument["s"]["t"] = "Second नमस्ते";
            documents.Add(secondDocument);
            layer["t"]["a"] = new JArray(
                new JObject
                {
                    ["nm"] = "Character fade",
                    ["s"] = new JObject
                    {
                        ["r"] = 1,
                        ["b"] = 1,
                        ["sh"] = 1,
                        ["s"] = new JObject { ["a"] = 0, ["k"] = 0 },
                        ["e"] = new JObject { ["a"] = 0, ["k"] = 100 },
                        ["a"] = new JObject { ["a"] = 0, ["k"] = 100 }
                    },
                    ["a"] = new JObject
                    {
                        ["o"] = new JObject { ["a"] = 0, ["k"] = 85 }
                    }
                });

            var secondLayer = (JObject)layer.DeepClone();
            secondLayer["ind"] = 2;
            secondLayer["ks"]["p"]["k"] = new JArray(48, 220, 0);
            ((JArray)root["layers"]).Add(secondLayer);
            return root;
        }

        private static void AssertDynamicTextPlan(
            LottieTextPlan plan,
            int expectedLayers,
            string dynamicKey)
        {
            Assert.That(plan, Is.Not.Null);
            Assert.That(plan.IsComplete, Is.True, Join(plan.Diagnostics));
            Assert.That(plan.HasDynamicText, Is.True);
            Assert.That(plan.HasRuntimeTemplate, Is.True);
            Assert.That(plan.Layers.Length, Is.EqualTo(expectedLayers));
            Assert.That(plan.Fonts.Length, Is.GreaterThanOrEqualTo(4));
            Assert.That(plan.Fonts.ToArray().All(font => font.Bytes.Length > 0), Is.True);
            Assert.That(plan.Fonts.ToArray().All(font => !font.IsSubsetted), Is.True);
            Assert.That(plan.Fonts.ToArray().All(font => font.SupportsDynamicText), Is.True);
            ReadOnlySpan<LottieTextLayerPlan> layers = plan.Layers;
            for (var index = 0; index < layers.Length; index++)
            {
                Assert.That(layers[index], Is.Not.Null);
                Assert.That(layers[index].SupportsDynamicText, Is.True);
                Assert.That(layers[index].RequiresRuntimeGeneration, Is.True);
                Assert.That(layers[index].DynamicTextKey, Is.EqualTo(dynamicKey));
                Assert.That(layers[index].Documents.Length, Is.GreaterThan(0));
            }
        }

        private static void AssertRuntimeTemplateMaterializes(
            LottieTextPlan plan,
            ReadOnlySpan<byte> sourceTemplate,
            string text)
        {
            Assert.That(
                LottieRuntimeText.TryCreate(
                    plan,
                    out LottieRuntimeText runtimeText,
                    out string createDiagnostic),
                Is.True,
                createDiagnostic);
            byte[] generated;
            using (runtimeText)
            {
                var overrides = new string[plan.Layers.Length];
                ReadOnlySpan<LottieTextLayerPlan> layers = plan.Layers;
                for (var index = 0; index < layers.Length; index++)
                {
                    if (layers[index] != null && layers[index].RequiresRuntimeGeneration)
                        overrides[index] = text;
                }
                Assert.That(
                    runtimeText.TryBuild(
                        sourceTemplate,
                        overrides,
                        out generated,
                        out string buildDiagnostic),
                    Is.True,
                    buildDiagnostic);
            }

            string json = Encoding.UTF8.GetString(generated);
            Assert.That(json, Does.Not.Contain(plan.RuntimeFontMarker));
            Assert.That(json, Does.Not.Contain(plan.RuntimeGlyphMarker));
            ReadOnlySpan<LottieTextLayerPlan> planLayers = plan.Layers;
            for (var layerIndex = 0; layerIndex < planLayers.Length; layerIndex++)
            {
                ReadOnlySpan<LottieTextDocumentKeyframe> documents =
                    planLayers[layerIndex].Documents;
                for (var documentIndex = 0; documentIndex < documents.Length; documentIndex++)
                    Assert.That(json, Does.Not.Contain(documents[documentIndex].RuntimeTextMarker));
            }

            JObject root = JObject.Parse(json);
            var fontList = (JArray)root["fonts"]?["list"];
            var characters = root["chars"] as JArray;
            Assert.That(fontList, Is.Not.Null.And.Not.Empty);
            Assert.That(characters, Is.Not.Null.And.Not.Empty);
            Assert.That(fontList.All(item => item is JObject), Is.True,
                "Runtime font-list marker did not materialize into JSON objects.");
            Assert.That(characters.All(item => item is JObject), Is.True,
                "Runtime glyph marker did not materialize into JSON objects.");
            Assert.That(
                characters.OfType<JObject>().Any(character =>
                    character["data"]?["shapes"] is JArray shapes && shapes.Count != 0),
                Is.True,
                "Runtime template contains no drawable local-glyph outlines.");

            for (var layerIndex = 0; layerIndex < planLayers.Length; layerIndex++)
            {
                LottieTextLayerPlan layerPlan = planLayers[layerIndex];
                JArray layers = GetCompositionLayers(root, layerPlan.CompositionSlot);
                Assert.That(layers, Is.Not.Null);
                Assert.That(layerPlan.SourceArraySlot, Is.InRange(0, layers.Count - 1));
                JObject layer = layers[layerPlan.SourceArraySlot] as JObject;
                JArray documents = layer?["t"]?["d"]?["k"] as JArray;
                Assert.That(documents, Is.Not.Null);
                Assert.That(documents.Count, Is.EqualTo(layerPlan.Documents.Length));
                Assert.That((layer?["t"]?["a"] as JArray)?.Count ?? 0,
                    Is.EqualTo(layerPlan.Animators.Length));
                for (var documentIndex = 0; documentIndex < documents.Count; documentIndex++)
                {
                    string rewritten = documents[documentIndex]?["s"]?.Value<string>("t");
                    Assert.That(rewritten, Is.Not.Null.And.Not.Empty);
                    Assert.That(rewritten, Is.Not.EqualTo(text),
                        "Raw complex text reached the ThorVG source document.");
                    Assert.That(ReadScalars(rewritten).Count, Is.GreaterThan(0));
                }
            }
        }

        private static JArray GetCompositionLayers(JObject root, int compositionSlot)
        {
            if (compositionSlot == 0)
                return root["layers"] as JArray;
            if (root["assets"] is not JArray assets)
                return null;
            var currentSlot = 1;
            for (var index = 0; index < assets.Count; index++)
            {
                if (assets[index]?["layers"] is not JArray layers)
                    continue;
                if (currentSlot == compositionSlot)
                    return layers;
                currentSlot++;
            }
            return null;
        }

        private static List<uint> ReadScalars(string text)
        {
            var result = new List<uint>();
            for (var index = 0; index < text.Length;)
            {
                LottieUnicode.ReadScalar(text, index, out uint scalar, out int width);
                result.Add(scalar);
                index += width;
            }
            return result;
        }

        private static bool IsPrivateUseScalar(uint value)
        {
            return value >= 0xe000u && value <= 0xf8ffu ||
                   value >= 0xf0000u && value <= 0x10fffdu;
        }

        private static void AssertStaticTextPlan(LottieTextPlan plan, string text)
        {
            Assert.That(plan, Is.Not.Null);
            Assert.That(plan.IsComplete, Is.True, Join(plan.Diagnostics));
            Assert.That(plan.HasText, Is.True);
            Assert.That(plan.Layers.Length, Is.EqualTo(1));
            Assert.That(plan.Layers[0].SupportsDynamicText, Is.False);
            Assert.That(plan.Layers[0].Documents.Length, Is.EqualTo(1));
            Assert.That(plan.Layers[0].Documents[0].Text, Is.EqualTo(text));
            Assert.That(plan.Layers[0].Documents[0].ShapedRuns.Length, Is.GreaterThanOrEqualTo(4));
            Assert.That(plan.Fonts.Length, Is.GreaterThanOrEqualTo(4));
            Assert.That(plan.Fonts.ToArray().All(font => font.Bytes.Length > 0), Is.True);
            Assert.That(plan.Fonts.ToArray().All(font => font.IsSubsetted), Is.True);
        }

        private static void AssertRewrittenNativeText(JObject root, string originalText)
        {
            string rewritten = root["layers"]?[0]?["t"]?["d"]?["k"]?[0]?["s"]?
                .Value<string>("t");
            Assert.That(rewritten, Is.Not.Null.And.Not.Empty);
            Assert.That(rewritten, Is.Not.EqualTo(originalText));
            Assert.That(root["chars"], Is.TypeOf<JArray>());
            var characters = (JArray)root["chars"];
            Assert.That(characters.Count, Is.GreaterThan(0));
            Assert.That(
                characters.OfType<JObject>().Any(character =>
                    character["data"]?["shapes"] is JArray shapes && shapes.Count != 0),
                Is.True,
                "Rewritten native JSON contains no drawable local-glyph outlines.");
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
                        System.IO.Compression.CompressionLevel.Optimal);
                    using Stream target = entry.Open();
                    target.Write(entries[index].Bytes, 0, entries[index].Bytes.Length);
                }
            }
            return stream.ToArray();
        }

        private static byte[] Gzip(byte[] source)
        {
            using var stream = new MemoryStream();
            using (var gzip = new GZipStream(
                       stream,
                       System.IO.Compression.CompressionLevel.Optimal,
                       true))
                gzip.Write(source, 0, source.Length);
            return stream.ToArray();
        }

        private static string Join(ReadOnlySpan<string> diagnostics)
        {
            return string.Join(" | ", diagnostics.ToArray());
        }
    }
}
