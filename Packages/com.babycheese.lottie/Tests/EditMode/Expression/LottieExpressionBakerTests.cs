using System;
using System.Globalization;
using BabyCheese.Lottie.Editor;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace BabyCheese.Lottie.Tests
{
    [TestFixture]
    internal sealed class LottieExpressionBakerTests
    {
        [Test]
        public void Bake_PureMath_ProducesDenseSourceFrameKeyframesOnOwnedClone()
        {
            var source = JObject.Parse(
                @"{""p"":{""a"":0,""k"":0,""ix"":11,""x"":""time * 10 + frame + Math.sin(0)""}}");

            var result = LottieExpressionBaker.Bake(
                source,
                Metadata("pure", 10d, 2.5d, 5.1d));

            Assert.That(result.BakedCount, Is.EqualTo(1));
            Assert.That(result.BindingCount, Is.Zero);
            Assert.That(result.Diagnostics.Length, Is.EqualTo(1));
            Assert.That(result.Diagnostics[0].Code, Is.EqualTo(LottieExpressionDiagnosticCode.Baked));

            var property = (JObject)result.Composition["p"];
            var keyframes = (JArray)property["k"];
            Assert.That(keyframes.Count, Is.EqualTo(3));
            Assert.That(keyframes[0]["t"].Value<double>(), Is.EqualTo(2.5d));
            Assert.That(keyframes[1]["t"].Value<double>(), Is.EqualTo(3.5d));
            Assert.That(keyframes[2]["t"].Value<double>(), Is.EqualTo(4.5d));
            Assert.That(keyframes[0]["s"][0].Value<double>(), Is.EqualTo(5d));
            Assert.That(keyframes[1]["s"][0].Value<double>(), Is.EqualTo(7d));
            Assert.That(keyframes[2]["s"][0].Value<double>(), Is.EqualTo(9d));
            Assert.That(keyframes[0]["i"]["x"][0].Value<double>(), Is.EqualTo(0.6666667d));
            Assert.That(keyframes[0]["o"]["y"][0].Value<double>(), Is.EqualTo(0.3333333d));
            Assert.That(keyframes[2].Value<int>("h"), Is.EqualTo(1));
            Assert.That(property.Value<int>("ix"), Is.EqualTo(11));
            Assert.That(property["x"], Is.Null);
            Assert.That(source["p"]["x"], Is.Not.Null, "The caller-owned JObject must not be mutated.");
        }

        [Test]
        public void Bake_TopLevelLexicalDeclarations_BakeAcrossMultipleSamples()
        {
            var source = JObject.Parse(
                @"{""p"":{""a"":0,""k"":0,""x"":""const scaled = frame * 2; let offset = 1; scaled + offset""}}");

            var result = LottieExpressionBaker.Bake(
                source,
                Metadata("lexical", 30d, 0d, 3d));

            Assert.That(result.BakedCount, Is.EqualTo(1));
            Assert.That(result.BindingCount, Is.Zero);
            Assert.That(result.Diagnostics[0].Code, Is.EqualTo(LottieExpressionDiagnosticCode.Baked));

            var keyframes = (JArray)result.Composition["p"]["k"];
            Assert.That(keyframes.Count, Is.EqualTo(3));
            Assert.That(keyframes[0]["s"][0].Value<double>(), Is.EqualTo(1d));
            Assert.That(keyframes[1]["s"][0].Value<double>(), Is.EqualTo(3d));
            Assert.That(keyframes[2]["s"][0].Value<double>(), Is.EqualTo(5d));
        }

        [Test]
        public void Bake_CancellationInterruptsSourceFrameSamplingWithoutMutatingInput()
        {
            var source = JObject.Parse(
                @"{""p"":{""a"":0,""k"":0,""ix"":11,""x"":""time * 10 + frame""}}");
            var samplingProbes = 0;

            Assert.Throws<OperationCanceledException>(() => LottieExpressionBaker.Bake(
                source,
                Metadata("cancel", 30d, 0d, 2048d),
                (_, stage) =>
                {
                    if (!stage.StartsWith("Sampling expression source frame", StringComparison.Ordinal))
                        return false;
                    samplingProbes++;
                    return samplingProbes == 3;
                }));

            Assert.That(samplingProbes, Is.EqualTo(3));
            Assert.That(source["p"]?["x"]?.Value<string>(), Is.EqualTo("time * 10 + frame"));
            Assert.That(source["p"]?["k"]?.Value<int>(), Is.Zero);
        }

        [Test]
        public void Bake_ConsumesOneSharedImporterWorkAllowanceAcrossVariants()
        {
            var source = JObject.Parse(
                "{\"p\":{\"a\":0,\"k\":0,\"x\":\"frame\"}}");
            var remainingWork = 8192;

            LottieExpressionBakeResult first = LottieExpressionBaker.Bake(
                source,
                Metadata("first", 30d, 0d, 4096d),
                ref remainingWork);
            LottieExpressionBakeResult second = LottieExpressionBaker.Bake(
                source,
                Metadata("second", 30d, 0d, 4096d),
                ref remainingWork);

            Assert.That(first.BakedCount, Is.EqualTo(1));
            Assert.That(second.BakedCount, Is.EqualTo(1));
            Assert.That(remainingWork, Is.Zero);

            LottieExpressionBakeResult exhausted = LottieExpressionBaker.Bake(
                source,
                Metadata("third", 30d, 0d, 1d),
                ref remainingWork);

            Assert.That(exhausted.BakedCount, Is.Zero);
            Assert.That(exhausted.BindingCount, Is.EqualTo(1));
            Assert.That(
                exhausted.Diagnostics[0].Code,
                Is.EqualTo(LottieExpressionDiagnosticCode.SampleBudgetExhausted));
            Assert.That(remainingWork, Is.Zero);
        }

        [Test]
        public void Bake_Wiggle_UsesAeSignatureDeterministicVectorsAndStablePropertyIdentity()
        {
            var source = JObject.Parse(
                @"{""p"":{""a"":0,""k"":[10,20],""x"":""seedRandom(42, true); wiggle(2, 3, 2, 0.5)""}}");
            var metadata = Metadata("wiggle", 4d, 0d, 8d);
            var originalCulture = CultureInfo.CurrentCulture;
            var originalUiCulture = CultureInfo.CurrentUICulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("fr-FR");
                var french = LottieExpressionBaker.Bake(source, metadata)
                    .Composition.ToString(Formatting.None);

                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
                var english = LottieExpressionBaker.Bake(source, metadata)
                    .Composition.ToString(Formatting.None);

                Assert.That(english, Is.EqualTo(french));
            }
            finally
            {
                CultureInfo.CurrentCulture = originalCulture;
                CultureInfo.CurrentUICulture = originalUiCulture;
            }

            var first = LottieExpressionBaker.Bake(source, metadata);
            Assert.That(first.BakedCount, Is.EqualTo(1));
            Assert.That(first.BindingCount, Is.Zero);
            Assert.That(Sample(first.Composition, "p", 0, 0), Is.EqualTo(13.4183229d).Within(0.0000001d));
            Assert.That(Sample(first.Composition, "p", 0, 1), Is.EqualTo(19.6879137d).Within(0.0000001d));
            Assert.That(Sample(first.Composition, "p", 1, 0), Is.EqualTo(9.6059924d).Within(0.0000001d));
            Assert.That(Sample(first.Composition, "p", 2, 1), Is.EqualTo(17.7901696d).Within(0.0000001d));
            Assert.That(Sample(first.Composition, "p", 3, 0), Is.EqualTo(9.5425463d).Within(0.0000001d));

            var differentSeedSource = (JObject)source.DeepClone();
            differentSeedSource["p"]["x"] = "seedRandom(43, true); wiggle(2, 3, 2, 0.5)";
            var differentSeed = LottieExpressionBaker.Bake(differentSeedSource, metadata);
            Assert.That(
                Sample(first.Composition, "p", 0, 0),
                Is.Not.EqualTo(Sample(differentSeed.Composition, "p", 0, 0)));

            var differentPathSource = JObject.Parse(
                @"{""q"":{""a"":0,""k"":[10,20],""x"":""seedRandom(42, true); wiggle(2, 3, 2, 0.5)""}}");
            var differentPath = LottieExpressionBaker.Bake(differentPathSource, metadata);
            Assert.That(
                Sample(first.Composition, "p", 0, 0),
                Is.Not.EqualTo(Sample(differentPath.Composition, "q", 0, 0)));
        }

        [Test]
        public void Bake_Links_ResolveBeforeEvaluationRegardlessOfJsonOrder()
        {
            var source = JObject.Parse(
                @"{
                    ""dependent"":{""a"":0,""k"":0,""x"":""link('$/source') + 1""},
                    ""source"":{""a"":0,""k"":0,""x"":""frame * 2""}
                }");

            var result = LottieExpressionBaker.Bake(source, Metadata("links", 30d, 0d, 3d));

            Assert.That(result.BakedCount, Is.EqualTo(2));
            Assert.That(result.BindingCount, Is.Zero);
            Assert.That(Sample(result.Composition, "dependent", 0), Is.EqualTo(1d));
            Assert.That(Sample(result.Composition, "dependent", 1), Is.EqualTo(3d));
            Assert.That(Sample(result.Composition, "dependent", 2), Is.EqualTo(5d));
        }

        [Test]
        public void Bake_AeLayerTransformReferences_ResolveToDeterministicDependencies()
        {
            var source = new JObject
            {
                ["layers"] = new JArray(
                    new JObject
                    {
                        ["ind"] = 10,
                        ["nm"] = "Control",
                        ["ks"] = new JObject
                        {
                            ["o"] = new JObject
                            {
                                ["a"] = 1,
                                ["k"] = new JArray(
                                    LinearKeyframe(0d, 20d, 60d),
                                    new JObject
                                    {
                                        ["t"] = 2d,
                                        ["s"] = new JArray(60d)
                                    })
                            },
                            ["p"] = new JObject
                            {
                                ["a"] = 0,
                                ["k"] = new JArray(4d, 8d)
                            }
                        }
                    },
                    new JObject
                    {
                        ["ind"] = 20,
                        ["nm"] = "Child",
                        ["parent"] = 10,
                        ["ks"] = new JObject
                        {
                            ["o"] = ExpressionProperty(
                                "thisComp.layer('Control').transform.opacity.value / 2"),
                            ["r"] = ExpressionProperty("parent.transform.opacity + frame"),
                            ["sk"] = ExpressionProperty("thisLayer.transform.opacity + 1"),
                            ["sa"] = ExpressionProperty("transform.rotation + 2"),
                            ["rx"] = ExpressionProperty("thisComp.layer(1).transform.opacity"),
                            ["ry"] = ExpressionProperty(
                                "thisComp.layer('Control').transform.position[1] + frame")
                        }
                    })
            };

            LottieExpressionBakeResult result = LottieExpressionBaker.Bake(
                source,
                Metadata("ae-links", 1d, 0d, 3d));

            Assert.That(result.BakedCount, Is.EqualTo(6), DiagnosticMessages(result));
            Assert.That(result.BindingCount, Is.Zero, DiagnosticMessages(result));
            JObject transform = (JObject)result.Composition["layers"][1]["ks"];
            Assert.That(SampleProperty(transform, "o", 0), Is.EqualTo(10d));
            Assert.That(SampleProperty(transform, "o", 1), Is.EqualTo(20d));
            Assert.That(SampleProperty(transform, "o", 2), Is.EqualTo(30d));
            Assert.That(SampleProperty(transform, "r", 1), Is.EqualTo(41d));
            Assert.That(SampleProperty(transform, "sk", 2), Is.EqualTo(31d));
            Assert.That(SampleProperty(transform, "sa", 2), Is.EqualTo(64d));
            Assert.That(SampleProperty(transform, "rx", 1), Is.EqualTo(40d));
            Assert.That(SampleProperty(transform, "ry", 2), Is.EqualTo(10d));
        }

        [Test]
        public void Bake_AeLayerTransformReferences_DoNotCaptureShadowingLocals()
        {
            var source = new JObject
            {
                ["layers"] = new JArray(
                    new JObject
                    {
                        ["ind"] = 10,
                        ["nm"] = "Control",
                        ["ks"] = new JObject
                        {
                            ["o"] = new JObject { ["a"] = 0, ["k"] = 40 }
                        }
                    },
                    new JObject
                    {
                        ["ind"] = 20,
                        ["nm"] = "Child",
                        ["parent"] = 10,
                        ["ks"] = new JObject
                        {
                            ["o"] = ExpressionProperty(
                                "var parent = null; parent.transform.opacity"),
                            ["r"] = ExpressionProperty(
                                "var thisLayer = null; thisLayer.transform.opacity"),
                            ["sk"] = ExpressionProperty(
                                "var transform = null; transform.opacity"),
                            ["sa"] = ExpressionProperty(
                                "var thisComp = null; thisComp.layer(1).transform.opacity")
                        }
                    })
            };

            LottieExpressionBakeResult result = LottieExpressionBaker.Bake(
                source,
                Metadata("ae-shadowed-links", 1d, 0d, 1d));

            Assert.That(result.BakedCount, Is.Zero, DiagnosticMessages(result));
            Assert.That(result.BindingCount, Is.EqualTo(4), DiagnosticMessages(result));
            for (var index = 0; index < result.Bindings.Length; index++)
            {
                Assert.That(
                    result.Bindings[index].Reason,
                    Is.EqualTo(LottieExpressionDiagnosticCode.RuntimeReference),
                    DiagnosticMessages(result));
            }
        }

        [Test]
        public void Bake_AeLayerTransformReferences_RejectAmbiguousAndSeparatedTargetsPrecisely()
        {
            var source = JObject.Parse(@"{
                'layers':[
                    {'ind':1,'nm':'Duplicate','ks':{'o':{'a':0,'k':100}}},
                    {'ind':2,'nm':'Duplicate','ks':{'o':{'a':0,'k':50}}},
                    {'ind':3,'nm':'Consumer','ks':{
                        'p':{'s':true,'x':{'a':0,'k':10},'y':{'a':0,'k':20}},
                        'o':{'a':0,'k':0,'x':" +
                            "\"thisComp.layer('Duplicate').transform.opacity\"" + @"},
                        'r':{'a':0,'k':0,'x':'thisLayer.transform.position[0]'}
                    }}
                ]
            }");

            LottieExpressionBakeResult result = LottieExpressionBaker.Bake(
                source,
                Metadata("ae-invalid-links", 30d, 0d, 1d));

            Assert.That(result.BindingCount, Is.EqualTo(2));
            Assert.That(result.Bindings[0].Reason, Is.EqualTo(LottieExpressionDiagnosticCode.InvalidLink));
            Assert.That(result.Bindings[1].Reason, Is.EqualTo(LottieExpressionDiagnosticCode.InvalidLink));
            StringAssert.Contains("ambiguous", result.Diagnostics[0].Message);
            StringAssert.Contains("separated position dimensions", result.Diagnostics[1].Message);
        }

        [Test]
        public void Bake_Links_BindAmbiguousIndexesCyclesAndBoundDependencies()
        {
            var ambiguous = JObject.Parse(
                @"{
                    ""dependent"":{""a"":0,""k"":0,""x"":""link(7)""},
                    ""left"":{""a"":0,""k"":1,""ix"":7},
                    ""right"":{""a"":0,""k"":2,""ix"":7}
                }");
            var ambiguousResult = LottieExpressionBaker.Bake(
                ambiguous,
                Metadata("ambiguous", 30d, 0d, 1d));
            Assert.That(ambiguousResult.BindingCount, Is.EqualTo(1));
            Assert.That(
                ambiguousResult.Bindings[0].Reason,
                Is.EqualTo(LottieExpressionDiagnosticCode.InvalidLink));
            StringAssert.Contains("ambiguous", ambiguousResult.Diagnostics[0].Message);

            var cycle = JObject.Parse(
                @"{
                    ""a"":{""a"":0,""k"":1,""x"":""link('$/b')""},
                    ""b"":{""a"":0,""k"":2,""x"":""link('$/a')""}
                }");
            var cycleResult = LottieExpressionBaker.Bake(cycle, Metadata("cycle", 30d, 0d, 1d));
            Assert.That(cycleResult.BindingCount, Is.EqualTo(2));
            Assert.That(cycleResult.Bindings[0].Reason, Is.EqualTo(LottieExpressionDiagnosticCode.DependencyCycle));
            Assert.That(cycleResult.Bindings[1].Reason, Is.EqualTo(LottieExpressionDiagnosticCode.DependencyCycle));

            var boundDependency = JObject.Parse(
                @"{
                    ""dependent"":{""a"":0,""k"":3,""x"":""link('$/runtime')""},
                    ""runtime"":{""a"":0,""k"":4,""x"":""effect('Slider')""}
                }");
            var dependencyResult = LottieExpressionBaker.Bake(
                boundDependency,
                Metadata("dependency", 30d, 0d, 1d));
            Assert.That(dependencyResult.BindingCount, Is.EqualTo(2));
            Assert.That(
                dependencyResult.Bindings[0].Reason,
                Is.EqualTo(LottieExpressionDiagnosticCode.DependencyBinding));
            Assert.That(
                dependencyResult.Bindings[1].Reason,
                Is.EqualTo(LottieExpressionDiagnosticCode.RuntimeReference));
        }

        [Test]
        public void Bake_LoopInAndOut_CycleOriginalKeyframesAcrossBothBoundaries()
        {
            var source = new JObject
            {
                ["in"] = AnimatedCycleProperty("loopIn('cycle')"),
                ["out"] = AnimatedCycleProperty("loopOut()")
            };

            var result = LottieExpressionBaker.Bake(source, Metadata("loops", 30d, -2d, 5d));

            Assert.That(result.BakedCount, Is.EqualTo(2));
            Assert.That(Sample(result.Composition, "in", 0), Is.EqualTo(10d));
            Assert.That(Sample(result.Composition, "in", 1), Is.EqualTo(5d));
            Assert.That(Sample(result.Composition, "out", 5), Is.EqualTo(5d));
            Assert.That(Sample(result.Composition, "out", 6), Is.EqualTo(0d));
        }

        [Test]
        public void Bake_SamplingPrefersModernNextStartOverDeprecatedEnd()
        {
            var source = JObject.Parse(@"{
                'p': {
                    'a': 1,
                    'k': [
                        {
                            't': 0,
                            's': [0],
                            'e': [100],
                            'o': { 'x': 0.3333333, 'y': 0.3333333 },
                            'i': { 'x': 0.6666667, 'y': 0.6666667 }
                        },
                        { 't': 2, 's': [20] }
                    ],
                    'x': 'value'
                }
            }");

            var result = LottieExpressionBaker.Bake(
                source,
                Metadata("modern", 1d, 0d, 3d));

            Assert.That(result.BakedCount, Is.EqualTo(1));
            Assert.That(result.BindingCount, Is.Zero);
            var samples = (JArray)result.Composition["p"]["k"];
            Assert.That(samples[1]["s"][0].Value<double>(), Is.EqualTo(10d).Within(0.000001d));
            Assert.That(samples[2]["s"][0].Value<double>(), Is.EqualTo(20d).Within(0.000001d));
        }

        [Test]
        public void Bake_SamplingRepairsLegacyFinalValueFromPreviousEnd()
        {
            var source = JObject.Parse(@"{
                'p': {
                    'a': 1,
                    'k': [
                        {
                            't': 0,
                            's': [0],
                            'e': [20],
                            'o': { 'x': 0.3333333, 'y': 0.3333333 },
                            'i': { 'x': 0.6666667, 'y': 0.6666667 }
                        },
                        { 't': 2 }
                    ],
                    'x': 'value'
                }
            }");

            var result = LottieExpressionBaker.Bake(
                source,
                Metadata("legacy", 1d, 0d, 3d));

            Assert.That(result.BakedCount, Is.EqualTo(1));
            Assert.That(result.BindingCount, Is.Zero);
            var samples = (JArray)result.Composition["p"]["k"];
            Assert.That(samples[2]["s"][0].Value<double>(), Is.EqualTo(20d).Within(0.000001d));
        }

        [Test]
        public void Bake_LoopModesAndKeyframeCounts_MatchDocumentedReferenceVectors()
        {
            var source = new JObject
            {
                ["inCycle"] = AnimatedLoopProperty("loopIn('cycle', 1)"),
                ["inPingpong"] = AnimatedLoopProperty("loopIn('pingpong', 1)"),
                ["inOffset"] = AnimatedLoopProperty("loopIn('offset', 1)"),
                ["inContinue"] = AnimatedLoopProperty("loopIn('continue')"),
                ["outCycle"] = AnimatedLoopProperty("loopOut('cycle', 1)"),
                ["outPingpong"] = AnimatedLoopProperty("loopOut('pingpong', 1)"),
                ["outOffset"] = AnimatedLoopProperty("loopOut('offset', 1)"),
                ["outContinue"] = AnimatedLoopProperty("loopOut('continue')")
            };

            var result = LottieExpressionBaker.Bake(source, Metadata("loop-modes", 1d, -4d, 9d));

            Assert.That(result.BakedCount, Is.EqualTo(8));
            Assert.That(result.BindingCount, Is.Zero);
            Assert.That(Sample(result.Composition, "inCycle", 0), Is.EqualTo(10d));
            Assert.That(Sample(result.Composition, "inPingpong", 0), Is.EqualTo(0d));
            Assert.That(Sample(result.Composition, "inOffset", 0), Is.EqualTo(-20d));
            Assert.That(Sample(result.Composition, "inContinue", 0), Is.EqualTo(-20d).Within(0.0001d));

            const int sourceFrameEight = 12;
            Assert.That(Sample(result.Composition, "outCycle", sourceFrameEight), Is.EqualTo(10d));
            Assert.That(Sample(result.Composition, "outPingpong", sourceFrameEight), Is.EqualTo(30d));
            Assert.That(Sample(result.Composition, "outOffset", sourceFrameEight), Is.EqualTo(70d));
            Assert.That(Sample(result.Composition, "outContinue", sourceFrameEight), Is.EqualTo(70d).Within(0.0001d));
        }

        [Test]
        public void Bake_UnsupportedExpressionArguments_AreBindingsWithPreciseFallbacks()
        {
            var source = new JObject
            {
                ["loop"] = AnimatedCycleProperty("loopOut(frame > 1 ? 'cycle' : 'offset')"),
                ["time"] = new JObject
                {
                    ["a"] = 0,
                    ["k"] = 5,
                    ["x"] = "wiggle(2, 3, 1, 0.5, 0)"
                },
                ["seed"] = new JObject
                {
                    ["a"] = 0,
                    ["k"] = 6,
                    ["x"] = "seedRandom(7, frame > 0); wiggle(2, 3)"
                }
            };
            var originalFallback = (JObject)source.DeepClone();

            var result = LottieExpressionBaker.Bake(source, Metadata("loop-mode", 30d, 0d, 3d));

            Assert.That(result.BindingCount, Is.EqualTo(3));
            for (var i = 0; i < result.Bindings.Length; i++)
                Assert.That(result.Bindings[i].Reason, Is.EqualTo(LottieExpressionDiagnosticCode.UnsupportedReference));
            StringAssert.Contains("mode must be a literal", result.Diagnostics[0].Message);
            StringAssert.Contains("current time", result.Diagnostics[1].Message);
            StringAssert.Contains("literal boolean", result.Diagnostics[2].Message);
            foreach (var property in result.Composition.Properties())
            {
                Assert.That(property.Value["x"], Is.Null, property.Name);
                Assert.That(
                    JToken.DeepEquals(property.Value["k"], originalFallback[property.Name]["k"]),
                    Is.True,
                    property.Name);
            }
        }

        [Test]
        public void Bake_BigIntAndRegExpLiterals_BindInsteadOfEvaluating()
        {
            // A single BigInt statement is never interrupted by the statement or time limits.
            var source = JObject.Parse(
                @"{
                    ""bigint"":{""a"":0,""k"":1,""x"":""var a = 7n ** 300000n; 0""},
                    ""regexp"":{""a"":0,""k"":2,""x"":""var r = /a+/; 0""}
                }");

            var result = LottieExpressionBaker.Bake(source, Metadata("literals", 30d, 0d, 2d));

            Assert.That(result.BakedCount, Is.Zero);
            Assert.That(result.BindingCount, Is.EqualTo(2));
            Assert.That(result.Bindings[0].Reason, Is.EqualTo(LottieExpressionDiagnosticCode.UnsupportedSyntax));
            Assert.That(result.Bindings[1].Reason, Is.EqualTo(LottieExpressionDiagnosticCode.UnsupportedSyntax));
            Assert.That(result.Composition["bigint"]["k"].Value<int>(), Is.EqualTo(1));
            Assert.That(result.Composition["regexp"]["k"].Value<int>(), Is.EqualTo(2));
        }

        [Test]
        public void Bake_RuntimeUnsafeSyntaxAndNonFiniteCases_PreserveFallbacksWithoutExpressions()
        {
            var source = JObject.Parse(
                @"{
                    ""runtime"":{""a"":0,""k"":1,""x"":""effect('Slider')""},
                    ""random"":{""a"":0,""k"":2,""x"":""Math.random()""},
                    ""syntax"":{""a"":0,""k"":3,""x"":""(""},
                    ""nonfinite"":{""a"":0,""k"":4,""x"":""0 / 0""},
                    ""loop"":{""a"":0,""k"":5,""x"":""while (true) {}""},
                    ""text"":{""a"":0,""k"":""hello"",""x"":""sourceText""}
                }");
            var fallbacks = (JObject)source.DeepClone();

            var result = LottieExpressionBaker.Bake(source, Metadata("failures", 30d, 4d, 5d));

            Assert.That(result.BakedCount, Is.Zero);
            Assert.That(result.BindingCount, Is.EqualTo(6));
            Assert.That(result.Bindings[0].Reason, Is.EqualTo(LottieExpressionDiagnosticCode.RuntimeReference));
            Assert.That(result.Bindings[1].Reason, Is.EqualTo(LottieExpressionDiagnosticCode.UnsupportedReference));
            Assert.That(result.Bindings[2].Reason, Is.EqualTo(LottieExpressionDiagnosticCode.UnsupportedSyntax));
            Assert.That(result.Bindings[3].Reason, Is.EqualTo(LottieExpressionDiagnosticCode.OutputTypeMismatch));
            Assert.That(result.Bindings[4].Reason, Is.EqualTo(LottieExpressionDiagnosticCode.UnsupportedSyntax));
            Assert.That(result.Bindings[5].Reason, Is.EqualTo(LottieExpressionDiagnosticCode.RuntimeReference));
            Assert.That(result.Bindings[5].Fallback.Kind, Is.EqualTo(LottieExpressionValueKind.Text));
            Assert.That(result.Bindings[5].Fallback.Text, Is.EqualTo("hello"));
            Assert.That(result.Diagnostics[3].SourceFrame, Is.EqualTo(4d));

            foreach (var property in result.Composition.Properties())
            {
                Assert.That(property.Value["x"], Is.Null, property.Name);
                Assert.That(
                    JToken.DeepEquals(property.Value["k"], fallbacks[property.Name]["k"]),
                    Is.True,
                    property.Name);
            }
        }

        [Test]
        public void Bake_NestedDiscovery_IgnoresSeparatedDimensionsEasingHandlesAndBlankFields()
        {
            var source = JObject.Parse(
                @"{
                    ""ks"":{
                        ""p"":{
                            ""s"":true,
                            ""x"":{""a"":0,""k"":10},
                            ""y"":{""a"":0,""k"":20}
                        }
                    },
                    ""easing"":{""o"":{""x"":[0.33],""y"":[0.33]}},
                    ""blank"":{""a"":0,""k"":2,""x"":""  ""},
                    ""layers"":[{""shapes"":[{""v"":{""a"":0,""k"":0,""ix"":9,""x"":""frame""}}]}]
                }");

            var result = LottieExpressionBaker.Bake(source, Metadata("discovery", 30d, 0d, 2d));

            Assert.That(result.BakedCount, Is.EqualTo(1));
            Assert.That(result.BindingCount, Is.Zero);
            Assert.That(result.Diagnostics.Length, Is.EqualTo(1));
            Assert.That(result.Diagnostics[0].PropertyPath, Is.EqualTo("$/layers/0/shapes/0/v"));
            Assert.That(result.Diagnostics[0].ExpressionIndex, Is.EqualTo(9));
            Assert.That(result.Composition["ks"]["p"]["x"], Is.TypeOf<JObject>());
            Assert.That(result.Composition["easing"]["o"]["x"], Is.TypeOf<JArray>());
        }

        [Test]
        public void Bake_BindingCarriesTypedFallbackStableIdentityAndPreciseFailureFrame()
        {
            var source = JObject.Parse(
                @"{""p"":{""a"":0,""k"":[1,2,3],""ix"":9,""x"":""[1 / (frame - 4), 2, 3]""}}");

            var result = LottieExpressionBaker.Bake(source, Metadata("identity", 30d, 4d, 6d));

            Assert.That(result.BindingCount, Is.EqualTo(1));
            var binding = result.Bindings[0];
            Assert.That(binding.Id, Is.EqualTo("identity:$/p"));
            Assert.That(binding.PropertyPath, Is.EqualTo("$/p"));
            Assert.That(binding.ExpressionIndex, Is.EqualTo(9));
            Assert.That(binding.Fallback.Kind, Is.EqualTo(LottieExpressionValueKind.Vector3));
            Assert.That(binding.Fallback.Components.ToArray(), Is.EqualTo(new[] { 1d, 2d, 3d }));
            Assert.That(binding.Reason, Is.EqualTo(LottieExpressionDiagnosticCode.OutputTypeMismatch));
            Assert.That(result.Diagnostics[0].SourceFrame, Is.EqualTo(4d));
            StringAssert.Contains("not finite", result.Diagnostics[0].Message);
        }

        [Test]
        public void Bake_InvalidMetadata_FailsBeforeCloningOrEvaluation()
        {
            var source = JObject.Parse(@"{""p"":{""a"":0,""k"":0,""x"":""time""}}");

            Assert.Throws<ArgumentException>(() => LottieExpressionBaker.Bake(
                source,
                Metadata(string.Empty, 30d, 0d, 1d)));
            Assert.Throws<ArgumentOutOfRangeException>(() => LottieExpressionBaker.Bake(
                source,
                Metadata("bad-rate", 0d, 0d, 1d)));
            Assert.Throws<ArgumentOutOfRangeException>(() => LottieExpressionBaker.Bake(
                source,
                Metadata("bad-range", 30d, 1d, 1d)));
        }

        [Test]
        public void Bake_OverBudgetSamplingDegradesToRuntimeBindingInsteadOfFailing()
        {
            var sampled = JObject.Parse(
                @"{""p"":{""a"":0,""k"":0,""x"":""frame""}}");
            LottieExpressionBakeResult result = LottieExpressionBaker.Bake(
                sampled,
                Metadata("sample-budget", 30d, 0d, 4097d));

            Assert.That(result.BakedCount, Is.Zero);
            Assert.That(result.BindingCount, Is.EqualTo(1));
            Assert.That(
                result.Diagnostics[0].Code,
                Is.EqualTo(LottieExpressionDiagnosticCode.SampleBudgetExhausted));
            StringAssert.Contains(
                "remaining import sampling budget",
                result.Diagnostics[0].Message);
        }

        [Test]
        public void Bake_ChargesSamplingBudgetOnlyForExpressionsThatActuallySample()
        {
            // Ten demoted expressions would have charged 10x4096 samples up front;
            // only the one legitimate expression may consume the budget.
            var source = new JObject();
            for (var index = 0; index < 10; index++)
            {
                source["u" + index.ToString(CultureInfo.InvariantCulture)] = new JObject
                {
                    ["a"] = 0,
                    ["k"] = 0,
                    ["x"] = "this is not an expression"
                };
            }
            source["legit"] = new JObject
            {
                ["a"] = 0,
                ["k"] = 0,
                ["x"] = "frame"
            };

            LottieExpressionBakeResult result = LottieExpressionBaker.Bake(
                source,
                Metadata("charged-work", 30d, 0d, 4096d));

            Assert.That(result.BakedCount, Is.EqualTo(1));
            Assert.That(result.BindingCount, Is.EqualTo(10));
            foreach (LottieExpressionDiagnostic diagnostic in result.Diagnostics)
            {
                Assert.That(
                    diagnostic.Code,
                    Is.Not.EqualTo(LottieExpressionDiagnosticCode.SampleBudgetExhausted),
                    diagnostic.Message);
            }
        }

        [Test]
        public void Bake_DependencyDepthBudgetFailsBeforeEvaluation()
        {
            var dependencies = new JObject();
            for (var index = 0; index < 65; index++)
            {
                dependencies["p" + index] = new JObject
                {
                    ["a"] = 0,
                    ["k"] = index,
                    ["x"] = index == 64 ? "frame" : $"link('$/p{index + 1}')"
                };
            }
            FormatException dependencyError = Assert.Throws<FormatException>(() =>
                LottieExpressionBaker.Bake(
                    dependencies,
                    Metadata("dependency-budget", 30d, 0d, 1d)));
            StringAssert.Contains("64 property limit", dependencyError.Message);
        }

        private static LottieExpressionCompositionMetadata Metadata(
            string animationId,
            double frameRate,
            double inFrame,
            double outFrame)
        {
            return new LottieExpressionCompositionMetadata(animationId, frameRate, inFrame, outFrame);
        }

        private static JObject AnimatedCycleProperty(string expression)
        {
            return new JObject
            {
                ["a"] = 1,
                ["k"] = new JArray(
                    new JObject
                    {
                        ["t"] = 0,
                        ["s"] = new JArray(0),
                        ["e"] = new JArray(10)
                    },
                    new JObject
                    {
                        ["t"] = 2,
                        ["s"] = new JArray(10)
                    }),
                ["x"] = expression
            };
        }

        private static JObject AnimatedLoopProperty(string expression)
        {
            return new JObject
            {
                ["a"] = 1,
                ["k"] = new JArray(
                    LinearKeyframe(0d, 0d, 10d),
                    LinearKeyframe(2d, 10d, 30d),
                    new JObject
                    {
                        ["t"] = 4d,
                        ["s"] = new JArray(30d)
                    }),
                ["x"] = expression
            };
        }

        private static JObject LinearKeyframe(double time, double start, double end)
        {
            return new JObject
            {
                ["t"] = time,
                ["s"] = new JArray(start),
                ["e"] = new JArray(end),
                ["o"] = new JObject
                {
                    ["x"] = new JArray(0.3333333d),
                    ["y"] = new JArray(0.3333333d)
                },
                ["i"] = new JObject
                {
                    ["x"] = new JArray(0.6666667d),
                    ["y"] = new JArray(0.6666667d)
                }
            };
        }

        private static JObject ExpressionProperty(string expression)
        {
            return new JObject
            {
                ["a"] = 0,
                ["k"] = 0,
                ["x"] = expression
            };
        }

        private static double SampleProperty(JObject owner, string propertyName, int frame)
        {
            return owner[propertyName]["k"][frame]["s"][0].Value<double>();
        }

        private static string DiagnosticMessages(in LottieExpressionBakeResult result)
        {
            var messages = new string[result.Diagnostics.Length];
            for (var index = 0; index < messages.Length; index++)
            {
                messages[index] = result.Diagnostics[index].PropertyPath + ": " +
                    result.Diagnostics[index].Code + " - " +
                    result.Diagnostics[index].Message;
            }
            return string.Join(" | ", messages);
        }

        private static double Sample(JObject composition, string propertyName, int frame, int component = 0)
        {
            return composition[propertyName]["k"][frame]["s"][component].Value<double>();
        }
    }
}
