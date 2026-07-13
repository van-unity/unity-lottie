using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using BabyCheese.Lottie.Editor;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BabyCheese.Lottie.Tests
{
    public sealed class LottieTextSubsystemTests
    {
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

#if UNITY_EDITOR_OSX
        [Test]
        public void StaticComplexBakeRendersNonBlankThroughThorVG()
        {
            LottieTextBakeResult bake = LottieTextPlanBaker.Bake(
                "fixture",
                BuildTextFixture("office مرحبا नमस्ते 汉🙂"),
                Array.Empty<LottieContainerResource>());
            Assert.That(bake.Plan.IsComplete, Is.True, Join(bake.Plan.Diagnostics));
            Assert.That(bake.RequiresDedicatedRuntimeText, Is.False, Join(bake.Plan.Diagnostics));

            const string goldenPath = "Assets/TestLottie/Juggling ball.lottie";
            LottieAsset golden = AssetDatabase.LoadAssetAtPath<LottieAsset>(goldenPath);
            Assert.That(golden, Is.Not.Null, $"Golden asset was not found at '{goldenPath}'.");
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
                    Array.Empty<LottieMarker>());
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

        private static string Join(ReadOnlySpan<string> diagnostics)
        {
            return string.Join(" | ", diagnostics.ToArray());
        }
    }
}
