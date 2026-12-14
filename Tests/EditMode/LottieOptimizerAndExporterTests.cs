using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using BabyCheese.Lottie.Editor;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace BabyCheese.Lottie.Tests
{
    public sealed class LottieOptimizerAndExporterTests
    {
        private static readonly UTF8Encoding Utf8WithoutBom = new UTF8Encoding(false);

        [Test]
        public void OptimizerDefaultsToOffAndPreservesExactSourceBytes()
        {
            byte[] source = Utf8(" \n" + Utf8WithoutBom.GetString(AnimationJson("Original")) + "\n");
            byte[] snapshot = Clone(source);
            LottieOptimizationSettings settings = LottieOptimizationSettings.Default;

            LottieOptimizationResult optimized = LottieOptimizer.Optimize(
                source,
                settings,
                false);
            LottieOptimizationResult analyzed = LottieOptimizer.Analyze(
                source,
                settings,
                false);

            Assert.That(settings.Mode, Is.EqualTo(LottieOptimizationMode.Off));
            Assert.That(optimized.Changed, Is.False);
            Assert.That(ReferenceEquals(source, optimized.JsonUtf8), Is.False);
            CollectionAssert.AreEqual(source, optimized.JsonUtf8);
            Assert.That(optimized.Report.Status, Is.EqualTo(LottieOptimizationStatus.Original));
            Assert.That(optimized.Report.Mode, Is.EqualTo(LottieOptimizationMode.Off));
            Assert.That(optimized.Report.OriginalByteSize, Is.EqualTo(source.Length));
            Assert.That(optimized.Report.OptimizedByteSize, Is.EqualTo(source.Length));
            Assert.That(
                optimized.Report.SourceHash,
                Is.EqualTo(LottieOptimizer.ComputeSha256(source)));

            Assert.That(analyzed.Changed, Is.False);
            CollectionAssert.AreEqual(source, analyzed.JsonUtf8);
            Assert.That(
                analyzed.Report.Status,
                Is.EqualTo(LottieOptimizationStatus.AnalysisAvailable));
            Assert.That(
                analyzed.Report.SkippedOptimizations,
                Does.Contain("Optimization mode is Off; analysis did not create a candidate."));
            CollectionAssert.AreEqual(snapshot, source);
        }

        [Test]
        public void SettingsHashBindsNativeRenderScaleWithoutChangingTheSource()
        {
            var canonical = new LottieOptimizationSettings(
                LottieOptimizationMode.Safe,
                0.25f,
                0.01f,
                3,
                false,
                false,
                LottieVerificationMode.Quick,
                1f);
            var scaled = new LottieOptimizationSettings(
                LottieOptimizationMode.Safe,
                0.25f,
                0.01f,
                3,
                false,
                false,
                LottieVerificationMode.Quick,
                0.5f);

            Assert.That(
                LottieOptimizer.ComputeSettingsHash(scaled),
                Is.Not.EqualTo(LottieOptimizer.ComputeSettingsHash(canonical)));
            Assert.That(canonical.NativeRenderScale, Is.EqualTo(1f));
            Assert.That(scaled.NativeRenderScale, Is.EqualTo(0.5f));
        }

        [Test]
        public void AnalyzeAndOptimizeProduceDeterministicBytesAndReports()
        {
            byte[] source = SafeOptimizationJson(false);
            byte[] snapshot = Clone(source);
            var settings = new LottieOptimizationSettings(
                LottieOptimizationMode.Safe,
                0.25f,
                0.01f,
                3,
                false,
                false,
                LottieVerificationMode.Quick);

            LottieOptimizationResult firstAnalysis = LottieOptimizer.Analyze(
                source,
                settings,
                false);
            LottieOptimizationResult secondAnalysis = LottieOptimizer.Analyze(
                source,
                settings,
                false);
            LottieOptimizationResult firstOptimization = LottieOptimizer.Optimize(
                source,
                settings,
                false);
            LottieOptimizationResult secondOptimization = LottieOptimizer.Optimize(
                source,
                settings,
                false);

            CollectionAssert.AreEqual(source, firstAnalysis.JsonUtf8);
            CollectionAssert.AreEqual(firstAnalysis.JsonUtf8, secondAnalysis.JsonUtf8);
            AssertReportsEqual(firstAnalysis.Report, secondAnalysis.Report);
            CollectionAssert.AreEqual(
                firstOptimization.JsonUtf8,
                secondOptimization.JsonUtf8);
            AssertReportsEqual(firstOptimization.Report, secondOptimization.Report);
            Assert.That(firstAnalysis.Changed, Is.False);
            Assert.That(firstOptimization.Changed, Is.EqualTo(secondOptimization.Changed));
            Assert.That(
                firstOptimization.Report.SettingsHash,
                Is.EqualTo(LottieOptimizer.ComputeSettingsHash(settings)));
            CollectionAssert.AreEqual(snapshot, source);
        }

        [Test]
        public void SafeOptimizationCollapsesOnlyExactlyEquivalentKeyframes()
        {
            byte[] source = SafeOptimizationJson(false);
            byte[] snapshot = Clone(source);
            JObject original = Parse(source);
            var settings = new LottieOptimizationSettings(
                LottieOptimizationMode.Safe,
                0.25f,
                0.01f,
                3,
                false,
                false,
                LottieVerificationMode.Quick);

            LottieOptimizationResult result = LottieOptimizer.Optimize(
                source,
                settings,
                false);
            JObject optimized = Parse(result.JsonUtf8);
            var exact = (JObject)optimized.SelectToken("layers[0].ks.o");
            var easingMismatch = (JObject)optimized.SelectToken("layers[0].ks.r");

            Assert.That(exact["a"]?.Value<int>(), Is.EqualTo(0));
            Assert.That(JToken.DeepEquals(exact["k"], new JArray(50)), Is.True);
            Assert.That(easingMismatch["a"]?.Value<int>(), Is.EqualTo(1));
            Assert.That(((JArray)easingMismatch["k"]).Count, Is.EqualTo(3));
            Assert.That(
                result.Report.AppliedOptimizations.Any(
                    value => value.Contains("exact constant properties")),
                Is.True);
            Assert.That(result.Report.BeforeMetrics.Keyframes, Is.EqualTo(6));
            Assert.That(result.Report.AfterMetrics.Keyframes, Is.EqualTo(3));
            Assert.That(result.Report.VerificationPassed, Is.True);
            Assert.That(
                result.Report.VerificationStrength,
                Is.EqualTo(LottieVerificationStrength.SemanticOnly));
            AssertCompositionFieldsPreserved(original, optimized);
            CollectionAssert.AreEqual(snapshot, source);
        }

        [Test]
        public void UnknownRootDataIsPreservedAndSemanticPassesFailClosed()
        {
            byte[] source = SafeOptimizationJson(true);
            byte[] snapshot = Clone(source);
            JObject original = Parse(source);
            var settings = new LottieOptimizationSettings(
                LottieOptimizationMode.Safe,
                0.25f,
                0.01f,
                3,
                false,
                false,
                LottieVerificationMode.Quick);

            LottieOptimizationResult result = LottieOptimizer.Optimize(
                source,
                settings,
                false);
            JObject optimized = Parse(result.JsonUtf8);
            var constantProperty = (JObject)optimized.SelectToken("layers[0].ks.o");

            Assert.That(JToken.DeepEquals(original["vendor"], optimized["vendor"]), Is.True);
            string[] failClosedRootDefaults = { "ddd", "assets", "chars", "fonts" };
            foreach (string member in failClosedRootDefaults)
            {
                Assert.That(
                    JToken.DeepEquals(original[member], optimized[member]),
                    Is.True,
                    member);
            }
            Assert.That(constantProperty["a"]?.Value<int>(), Is.EqualTo(1));
            Assert.That(((JArray)constantProperty["k"]).Count, Is.EqualTo(3));
            Assert.That(
                result.Report.SkippedOptimizations.Any(
                    value => value.Contains("unknown root member 'vendor'")),
                Is.True);
            AssertCompositionFieldsPreserved(original, optimized);
            CollectionAssert.AreEqual(snapshot, source);
        }

        [TestCase("props")]
        [TestCase("cm")]
        public void UnknownNestedMemberInSiblingLayerRestrictsEveryTransform(
            string extensionName)
        {
            JObject sourceRoot = Parse(PerformanceOptimizationJson(false));
            JObject safeRoot = Parse(SafeOptimizationJson(false));
            var cleanLayer = (JObject)sourceRoot.SelectToken("layers[0]");
            var cleanTransforms = (JObject)cleanLayer["ks"];
            cleanTransforms["o"] = safeRoot.SelectToken("layers[0].ks.o").DeepClone();
            ((JArray)sourceRoot["layers"]).Add(new JObject
            {
                ["ty"] = 4,
                ["ind"] = 2,
                [extensionName] = new JObject
                {
                    ["payload"] = new JArray(1, 2, 3)
                }
            });
            byte[] compactSource = LottieOptimizer.SerializeDeterministic(sourceRoot);
            byte[] source = Utf8(" \n" + Utf8WithoutBom.GetString(compactSource) + "\n");
            byte[] snapshot = Clone(source);
            JObject original = Parse(source);
            var settings = new LottieOptimizationSettings(
                LottieOptimizationMode.Performance,
                0f,
                0f,
                3,
                false,
                false,
                LottieVerificationMode.Full);

            LottieOptimizationResult result = LottieOptimizer.Optimize(
                source,
                settings,
                false);
            JObject optimized = Parse(result.JsonUtf8);
            var opacity = (JObject)optimized.SelectToken("layers[0].ks.o");
            var animatedPaths = (JArray)optimized.SelectToken("layers[0].shapes[0].ks.k");
            var numericFrames = (JArray)optimized.SelectToken("layers[0].ks.p.k");

            Assert.That(opacity["a"]?.Value<int>(), Is.EqualTo(1));
            Assert.That(((JArray)opacity["k"]).Count, Is.EqualTo(3));
            foreach (JObject frame in animatedPaths.Children<JObject>())
            {
                if (frame["s"] is JArray start && start.Count > 0)
                    Assert.That(((JArray)start[0]["v"]).Count, Is.EqualTo(4));
                if (frame["e"] is JArray end && end.Count > 0)
                    Assert.That(((JArray)end[0]["v"]).Count, Is.EqualTo(4));
            }
            Assert.That(numericFrames.Count, Is.EqualTo(4));
            Assert.That(
                JToken.DeepEquals(
                    original.SelectToken("layers[1]." + extensionName),
                    optimized.SelectToken("layers[1]." + extensionName)),
                Is.True);
            Assert.That(
                result.Report.SkippedOptimizations.Any(
                    value => value.Contains(
                        "unknown nested member '" + extensionName + "'")),
                Is.True);
            Assert.That(
                result.Report.SkippedOptimizations.Any(
                    value => value.Contains("Safe semantic transforms")),
                Is.True);
            Assert.That(
                result.Report.SkippedOptimizations.Any(
                    value => value.Contains("Performance transforms")),
                Is.True);
            Assert.That(
                result.Report.AppliedOptimizations,
                Does.Contain("Deterministic JSON compaction"));
            Assert.That(result.Changed, Is.True);
            Assert.That(JToken.DeepEquals(original, optimized), Is.True);
            CollectionAssert.AreEqual(snapshot, source);
        }

        [Test]
        public void MemberKnownOnlyOnAnotherShapeTypeRestrictsEveryTransform()
        {
            JObject sourceRoot = Parse(SafeOptimizationJson(false));
            var extension = new JObject
            {
                ["p"] = 2,
                ["k"] = new JObject
                {
                    ["a"] = 1,
                    ["k"] = new JArray(
                        new JObject
                        {
                            ["t"] = 5,
                            ["s"] = new JArray(25),
                            ["e"] = new JArray(25)
                        },
                        new JObject
                        {
                            ["t"] = 15,
                            ["s"] = new JArray(25),
                            ["e"] = new JArray(25)
                        },
                        new JObject { ["t"] = 25 })
                }
            };
            ((JObject)sourceRoot.SelectToken("layers[0]"))["shapes"] = new JArray(
                new JObject
                {
                    ["ty"] = "rc",
                    ["p"] = new JObject { ["a"] = 0, ["k"] = new JArray(0, 0) },
                    ["s"] = new JObject { ["a"] = 0, ["k"] = new JArray(10, 10) },
                    ["r"] = new JObject { ["a"] = 0, ["k"] = 0 },
                    ["g"] = extension
                });
            byte[] source = Utf8(
                " \n" +
                Utf8WithoutBom.GetString(LottieOptimizer.SerializeDeterministic(sourceRoot)) +
                "\n");
            JObject original = Parse(source);
            var settings = new LottieOptimizationSettings(
                LottieOptimizationMode.Safe,
                0f,
                0f,
                3,
                false,
                false,
                LottieVerificationMode.Full);

            LottieOptimizationResult result = LottieOptimizer.Optimize(
                source,
                settings,
                false);
            JObject optimized = Parse(result.JsonUtf8);

            Assert.That(
                JToken.DeepEquals(
                    original.SelectToken("layers[0].shapes[0].g"),
                    optimized.SelectToken("layers[0].shapes[0].g")),
                Is.True);
            Assert.That(
                ((JArray)optimized.SelectToken("layers[0].ks.o.k")).Count,
                Is.EqualTo(3));
            Assert.That(
                ((JArray)optimized.SelectToken("layers[0].shapes[0].g.k.k")).Count,
                Is.EqualTo(3));
            Assert.That(
                result.Report.SkippedOptimizations.Any(
                    value => value.Contains("unknown nested member 'g'")),
                Is.True);
            AssertCompositionFieldsPreserved(original, optimized);
        }

        [Test]
        public void PropertyLikeTransformExtensionRestrictsEveryTransform()
        {
            JObject sourceRoot = Parse(SafeOptimizationJson(false));
            var transform = (JObject)sourceRoot.SelectToken("layers[0].ks");
            transform["a"] = sourceRoot.SelectToken("layers[0].ks.o").DeepClone();
            transform["k"] = 7;
            byte[] source = Utf8(
                " \n" +
                Utf8WithoutBom.GetString(LottieOptimizer.SerializeDeterministic(sourceRoot)) +
                "\n");
            JObject original = Parse(source);
            var settings = new LottieOptimizationSettings(
                LottieOptimizationMode.Safe,
                0f,
                0f,
                3,
                false,
                false,
                LottieVerificationMode.Full);

            LottieOptimizationResult result = LottieOptimizer.Optimize(
                source,
                settings,
                false);
            JObject optimized = Parse(result.JsonUtf8);

            Assert.That(
                JToken.DeepEquals(
                    original.SelectToken("layers[0].ks"),
                    optimized.SelectToken("layers[0].ks")),
                Is.True);
            Assert.That(
                ((JArray)optimized.SelectToken("layers[0].ks.a.k")).Count,
                Is.EqualTo(3));
            Assert.That(
                result.Report.SkippedOptimizations.Any(
                    value => value.Contains("unknown nested member 'k'")),
                Is.True);
            AssertCompositionFieldsPreserved(original, optimized);
        }

        [Test]
        public void PerformanceOptimizationUsesOneTopologyForEveryAnimatedPathSnapshot()
        {
            byte[] source = PerformanceOptimizationJson(false);
            byte[] snapshot = Clone(source);
            JObject original = Parse(source);
            var settings = new LottieOptimizationSettings(
                LottieOptimizationMode.Performance,
                0f,
                0f,
                3,
                false,
                false,
                LottieVerificationMode.Full);

            LottieOptimizationResult result = LottieOptimizer.Optimize(
                source,
                settings,
                false);
            JObject optimized = Parse(result.JsonUtf8);
            var animatedFrames = (JArray)optimized.SelectToken("layers[0].shapes[0].ks.k");
            var snapshotCounts = new List<int>();
            foreach (JObject frame in animatedFrames.Children<JObject>())
            {
                AddPathVertexCount(frame["s"], snapshotCounts);
                AddPathVertexCount(frame["e"], snapshotCounts);
            }
            var staticPath = (JObject)optimized.SelectToken("layers[0].shapes[1].ks.k");
            var reducedNumericFrames = (JArray)optimized.SelectToken("layers[0].ks.p.k");

            CollectionAssert.AreEqual(new[] { 2, 2, 2, 2 }, snapshotCounts);
            AssertPathTopology(staticPath, 2, false);
            Assert.That(reducedNumericFrames.Count, Is.EqualTo(2));
            Assert.That(
                result.Report.AppliedOptimizations.Any(
                    value => value.Contains("cubic paths")),
                Is.True);
            Assert.That(
                result.Report.AppliedOptimizations.Any(
                    value => value.Contains("temporal numeric keyframes")),
                Is.True);
            Assert.That(
                result.Report.AfterMetrics.PathVertices,
                Is.LessThan(result.Report.BeforeMetrics.PathVertices));
            Assert.That(
                result.Report.AfterMetrics.Keyframes,
                Is.LessThan(result.Report.BeforeMetrics.Keyframes));
            AssertCompositionFieldsPreserved(original, optimized);
            CollectionAssert.AreEqual(snapshot, source);
        }

        [Test]
        public void PerformanceOptimizationSkipsInconsistentAnimatedPathTopology()
        {
            byte[] source = PerformanceOptimizationJson(true);
            byte[] snapshot = Clone(source);
            JObject original = Parse(source);
            var settings = new LottieOptimizationSettings(
                LottieOptimizationMode.Performance,
                100f,
                0f,
                3,
                false,
                false,
                LottieVerificationMode.Quick);

            LottieOptimizationResult result = LottieOptimizer.Optimize(
                source,
                settings,
                false);
            JObject optimized = Parse(result.JsonUtf8);

            Assert.That(JToken.DeepEquals(original, optimized), Is.True);
            Assert.That(result.Changed, Is.False);
            Assert.That(
                result.Report.SkippedOptimizations.Any(
                    value => value.Contains(
                        "path topology or members were not uniformly understood")),
                Is.True);
            CollectionAssert.AreEqual(snapshot, source);
        }

        [Test]
        public void OptimizerRejectsMalformedAndOverDeepJsonWithoutMutatingInputs()
        {
            var settings = new LottieOptimizationSettings(
                LottieOptimizationMode.Safe,
                0.25f,
                0.01f,
                3,
                false,
                false,
                LottieVerificationMode.Quick);
            byte[] malformed = Utf8("{\"v\":");
            byte[] malformedSnapshot = Clone(malformed);
            byte[] invalidUtf8 = { 0xc3, 0x28 };
            byte[] invalidUtf8Snapshot = Clone(invalidUtf8);
            byte[] duplicate = Utf8("{\"v\":\"5.12.1\",\"v\":\"5.12.2\"}");
            byte[] overDeep = Utf8(
                "{\"v\":" + new string('[', 257) + "0" + new string(']', 257) + "}");

            Assert.That(
                () => LottieOptimizer.Optimize(Array.Empty<byte>(), settings, false),
                Throws.TypeOf<FormatException>());
            Assert.That(
                () => LottieOptimizer.Optimize(malformed, settings, false),
                Throws.TypeOf<FormatException>());
            Assert.That(
                () => LottieOptimizer.Optimize(invalidUtf8, settings, false),
                Throws.TypeOf<FormatException>());
            Assert.That(
                () => LottieOptimizer.Optimize(duplicate, settings, false),
                Throws.TypeOf<FormatException>());
            Assert.That(
                () => LottieOptimizer.Optimize(Utf8("[]"), settings, false),
                Throws.TypeOf<FormatException>());
            Assert.That(
                () => LottieOptimizer.Optimize(overDeep, settings, false),
                Throws.TypeOf<FormatException>());
            CollectionAssert.AreEqual(malformedSnapshot, malformed);
            CollectionAssert.AreEqual(invalidUtf8Snapshot, invalidUtf8);
        }

        [Test]
        public void OptimizerCancellationInterruptsMidWalkAndLeavesDeterministicSourceUntouched()
        {
            byte[] source = LargeSafeOptimizationJson();
            byte[] snapshot = Clone(source);
            var settings = new LottieOptimizationSettings(
                LottieOptimizationMode.Safe,
                0.25f,
                0.01f,
                3,
                false,
                false,
                LottieVerificationMode.Quick);
            var safeWalkCallbacks = 0;

            Assert.That(
                () => LottieOptimizer.Optimize(
                    source,
                    settings,
                    false,
                    (progress, stage) =>
                    {
                        if (stage != "Applying safe optimizations")
                            return false;
                        safeWalkCallbacks++;
                        return safeWalkCallbacks == 2;
                    }),
                Throws.TypeOf<OperationCanceledException>());

            Assert.That(
                safeWalkCallbacks,
                Is.EqualTo(2),
                "The second safe-stage callback is a periodic probe inside the object walk.");
            CollectionAssert.AreEqual(snapshot, source);

            LottieOptimizationResult withoutCallback = LottieOptimizer.Optimize(
                source,
                settings,
                false);
            var observedProgress = new List<float>();
            LottieOptimizationResult withCallback = LottieOptimizer.Optimize(
                source,
                settings,
                false,
                (progress, stage) =>
                {
                    observedProgress.Add(progress);
                    return false;
                });

            CollectionAssert.AreEqual(withoutCallback.JsonUtf8, withCallback.JsonUtf8);
            AssertReportsEqual(withoutCallback.Report, withCallback.Report);
            Assert.That(observedProgress, Is.Not.Empty);
            for (var index = 1; index < observedProgress.Count; index++)
            {
                Assert.That(
                    observedProgress[index],
                    Is.GreaterThanOrEqualTo(observedProgress[index - 1]));
            }
            Assert.That(observedProgress[observedProgress.Count - 1], Is.EqualTo(1f));
            CollectionAssert.AreEqual(snapshot, source);
        }

        [Test]
        public void OptimizerCancellationInterruptsJsonReaderInsideLargeSingleToken()
        {
            byte[] source = Utf8(
                "{\"v\":\"5.12.1\",\"nm\":\"" + new string('x', 1024 * 1024) +
                "\",\"fr\":30,\"ip\":0,\"op\":1,\"w\":1,\"h\":1,\"layers\":[]}");
            byte[] snapshot = Clone(source);
            var settings = new LottieOptimizationSettings(
                LottieOptimizationMode.Safe,
                0.25f,
                0.01f,
                3,
                false,
                false,
                LottieVerificationMode.Quick);
            var parsingCallbacks = 0;
            var observedProgress = new List<float>();

            Assert.That(
                () => LottieOptimizer.Optimize(
                    source,
                    settings,
                    false,
                    (progress, stage) =>
                    {
                        observedProgress.Add(progress);
                        if (stage != "Validating source JSON")
                            return false;
                        parsingCallbacks++;
                        return parsingCallbacks == 3;
                    }),
                Throws.TypeOf<OperationCanceledException>());

            Assert.That(
                parsingCallbacks,
                Is.EqualTo(3),
                "Periodic reader probes must cancel before JToken.Load finishes the string token.");
            for (var index = 1; index < observedProgress.Count; index++)
            {
                Assert.That(
                    observedProgress[index],
                    Is.GreaterThanOrEqualTo(observedProgress[index - 1]));
            }
            CollectionAssert.AreEqual(snapshot, source);
        }

        [Test]
        public void VerifierSelectsEveryFullFrameAndQuickTransitionBoundaries()
        {
            JObject root = Parse(VerificationSamplingJson());

            double[] full = LottieOptimizationVerifier.SelectFrames(root, true);
            double[] quick = LottieOptimizationVerifier.SelectFrames(root, false);

            CollectionAssert.AreEqual(
                Enumerable.Range(5, 20).Select(value => (double)value).ToArray(),
                full);
            CollectionAssert.AreEqual(
                quick.OrderBy(value => value).Distinct().ToArray(),
                quick,
                "Quick samples must remain sorted and unique.");
            Assert.That(quick, Does.Contain(5d));
            Assert.That(quick, Does.Contain(24d));
            Assert.That(quick, Does.Contain(8d), "Marker start");
            Assert.That(quick, Does.Contain(10d), "Marker end");
            Assert.That(quick, Does.Contain(11.999d), "Pre-hold boundary probe");
            Assert.That(quick, Does.Contain(12.001d), "Post-hold boundary probe");
            Assert.That(quick, Does.Contain(15.999d), "Pre-topology boundary probe");
            Assert.That(quick, Does.Contain(16.001d), "Post-topology boundary probe");
            Assert.That(quick.Length, Is.LessThan(full.Length));
        }

        [Test]
        public void VerifierCancellationStopsBeforeRenderingAndPreservesInputs()
        {
            JObject source = Parse(AnimationJson("Cancellation"));
            var candidate = (JObject)source.DeepClone();
            var sourceSnapshot = (JObject)source.DeepClone();
            var candidateSnapshot = (JObject)candidate.DeepClone();
            var stages = new List<string>();

            LottieOptimizationVerificationMeasurement measurement =
                LottieOptimizationVerifier.Measure(
                    source,
                    candidate,
                    false,
                    LottieOptimizationVerificationThresholds.PixelExact,
                    (progress, stage) =>
                    {
                        stages.Add(stage);
                        return true;
                    });

            Assert.That(measurement.Cancelled, Is.True);
            Assert.That(measurement.Passed, Is.False);
            Assert.That(measurement.NativeVerified, Is.False);
            Assert.That(measurement.ManagedVerified, Is.False);
            Assert.That(measurement.Diagnostic, Does.Contain("cancelled"));
            Assert.That(stages, Does.Contain("Preparing native visual verification"));
            Assert.That(JToken.DeepEquals(sourceSnapshot, source), Is.True);
            Assert.That(JToken.DeepEquals(candidateSnapshot, candidate), Is.True);
        }

        [Test]
        public void TransientPreparationCanCancelInsideManagedMeshBake()
        {
            JObject root = Parse(ManagedVerificationJson());
            var snapshot = (JObject)root.DeepClone();
            var bakeProbes = 0;

            Assert.That(
                () => LottieOptimizationVerifier.CreateTransientAsset(
                    root,
                    "Cancellation probe",
                    out _,
                    stage =>
                    {
                        if (stage != "Baking transient managed geometry")
                            return false;
                        bakeProbes++;
                        return bakeProbes == 2;
                    }),
                Throws.TypeOf<OperationCanceledException>());

            Assert.That(
                bakeProbes,
                Is.EqualTo(2),
                "The second probe is inside the frame/layer mesh-bake loop.");
            Assert.That(JToken.DeepEquals(snapshot, root), Is.True);
        }

        [Test]
        public void VerifierRejectsManagedEligibilityChangesInEitherDirection()
        {
            JObject managed = Parse(ManagedVerificationJson());
            var native = (JObject)managed.DeepClone();
            ((JObject)native.SelectToken("layers[0]"))["bm"] = 1;

            LottieOptimizationVerificationMeasurement managedToNative =
                LottieOptimizationVerifier.Measure(
                    managed,
                    native,
                    false,
                    LottieOptimizationVerificationThresholds.PixelExact);
            LottieOptimizationVerificationMeasurement nativeToManaged =
                LottieOptimizationVerifier.Measure(
                    native,
                    managed,
                    false,
                    LottieOptimizationVerificationThresholds.PixelExact);

            Assert.That(managedToNative.Passed, Is.False);
            Assert.That(nativeToManaged.Passed, Is.False);
            Assert.That(managedToNative.SampledFrameCount, Is.Zero);
            Assert.That(nativeToManaged.SampledFrameCount, Is.Zero);
            Assert.That(
                managedToNative.Diagnostic,
                Does.Contain("Managed verification eligibility differs"));
            Assert.That(
                nativeToManaged.Diagnostic,
                Does.Contain("Managed verification eligibility differs"));
        }

        [Test]
        public void VerifierSourceComparisonPassesManagedAndNativeAndPersistsLimitsOnMacOs()
        {
#if UNITY_EDITOR_OSX || UNITY_EDITOR_WIN || UNITY_EDITOR_LINUX
            if (UnityEngine.SystemInfo.graphicsDeviceType ==
                UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                Assert.Ignore("Managed visual verification requires a graphics device.");
            }
            byte[] sourceBytes = ManagedVerificationJson();
            byte[] sourceSnapshot = Clone(sourceBytes);
            JObject source = Parse(sourceBytes);
            var candidate = (JObject)source.DeepClone();
            var sourceRootSnapshot = (JObject)source.DeepClone();
            var candidateRootSnapshot = (JObject)candidate.DeepClone();
            var settings = new LottieOptimizationSettings(
                LottieOptimizationMode.Safe,
                0.25f,
                0.01f,
                3,
                false,
                false,
                LottieVerificationMode.Quick);
            LottieOptimizationReport analysis = LottieOptimizer.Analyze(
                sourceBytes,
                settings,
                false).Report;
            var thresholds = new LottieOptimizationVerificationThresholds(
                8f / 255f,
                1.25f,
                8f / 255f);

            LottieOptimizationReport verified = LottieOptimizationVerifier.Verify(
                source,
                candidate,
                settings,
                analysis,
                thresholds);

            Assert.That(verified.Status, Is.EqualTo(LottieOptimizationStatus.Optimized));
            Assert.That(verified.VerificationPassed, Is.True);
            Assert.That(
                verified.VerificationStrength,
                Is.EqualTo(LottieVerificationStrength.SampledManagedAndNative));
            Assert.That(verified.VisualStatistics.ExactMatch, Is.True);
            Assert.That(verified.VisualStatistics.MaximumPerChannelError, Is.Zero);
            Assert.That(verified.VisualStatistics.ChangedPixelCount, Is.Zero);
            Assert.That(verified.VisualStatistics.MeanAbsoluteError, Is.Zero);
            Assert.That(verified.VisualStatistics.VerifiedFrameCount, Is.GreaterThan(0));
            Assert.That(verified.VisualStatistics.ComparedTransparentRgb, Is.True);
            Assert.That(
                verified.AllowedMaximumPerChannelError,
                Is.EqualTo(thresholds.MaximumPerChannelError));
            Assert.That(
                verified.AllowedChangedPixelPercentage,
                Is.EqualTo(thresholds.MaximumChangedPixelPercentage));
            Assert.That(
                verified.AllowedMeanAbsoluteError,
                Is.EqualTo(thresholds.MaximumMeanAbsoluteError));
            Assert.That(JToken.DeepEquals(sourceRootSnapshot, source), Is.True);
            Assert.That(JToken.DeepEquals(candidateRootSnapshot, candidate), Is.True);
            CollectionAssert.AreEqual(sourceSnapshot, sourceBytes);
#else
            Assert.Ignore("Native visual verification coverage runs on the macOS Editor.");
#endif
        }

        [Test]
        public void VerifierUsesCanonicalAndActiveNativeSizesButOneLogicalManagedSize()
        {
#if UNITY_EDITOR_OSX || UNITY_EDITOR_WIN || UNITY_EDITOR_LINUX
            if (UnityEngine.SystemInfo.graphicsDeviceType ==
                UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                Assert.Ignore("Native-scale verification requires a graphics device.");
            }
            JObject sourceRoot = Parse(ManagedVerificationJson());
            var candidateRoot = (JObject)sourceRoot.DeepClone();
            LottieOptimizationVerificationInput source =
                LottieOptimizationVerifier.PrepareRootOnlyInput(sourceRoot, 0.5f);
            LottieOptimizationVerificationInput candidate =
                LottieOptimizationVerifier.PrepareRootOnlyInput(candidateRoot, 0.5f);

            LottieOptimizationVerificationMeasurement measurement =
                LottieOptimizationVerifier.Measure(
                    source,
                    candidate,
                    null,
                    null,
                    false,
                    LottieOptimizationVerificationThresholds.PixelExact);

            Assert.That(measurement.Passed, Is.True, measurement.Diagnostic);
            Assert.That(measurement.NativeVerified, Is.True);
            Assert.That(measurement.ManagedVerified, Is.True);
            Assert.That(measurement.SampledFrameCount, Is.EqualTo(2));
            Assert.That(measurement.Width, Is.Zero);
            Assert.That(measurement.Height, Is.Zero);
            Assert.That(
                measurement.ComparedPixelCount,
                Is.EqualTo(2L * (64L * 64L + 32L * 32L + 64L * 64L)),
                "Each frame must compare canonical Native, active-scale Native, and logical Managed pixels.");
            Assert.That(measurement.Diagnostic, Does.Contain("canonical 1x and active 0.5x"));
#else
            Assert.Ignore("Native-scale verification coverage runs on the macOS Editor.");
#endif
        }

        [Test]
        public void VerifierRejectsOneFailingCaptureInsteadOfDilutingItWithExactFrames()
        {
#if UNITY_EDITOR_OSX || UNITY_EDITOR_WIN || UNITY_EDITOR_LINUX
            if (UnityEngine.SystemInfo.graphicsDeviceType ==
                UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                Assert.Ignore("Per-capture verification requires a graphics device.");
            }
            JObject sourceRoot = Parse(ManagedVerificationJson());
            var candidateRoot = (JObject)sourceRoot.DeepClone();
            ((JObject)candidateRoot.SelectToken("layers[0].ks"))["o"] = JObject.Parse(
                "{\"a\":1,\"k\":[" +
                "{\"t\":0,\"s\":[0],\"e\":[100],\"h\":1}," +
                "{\"t\":1,\"s\":[100],\"e\":[100]}," +
                "{\"t\":2}]}");
            var permissive = new LottieOptimizationVerificationThresholds(1f, 100f, 1f);

            LottieOptimizationVerificationMeasurement measured =
                LottieOptimizationVerifier.Measure(
                    sourceRoot,
                    candidateRoot,
                    false,
                    permissive);
            Assert.That(measured.Passed, Is.True, measured.Diagnostic);
            Assert.That(
                measured.MaximumChangedPixelPercentage,
                Is.GreaterThan(measured.ChangedPixelPercentage),
                "An exact frame/backend must lower the pooled percentage without changing the worst capture.");
            float maskedLimit = (measured.MaximumChangedPixelPercentage +
                                 measured.ChangedPixelPercentage) * 0.5f;
            var bounded = new LottieOptimizationVerificationThresholds(
                1f,
                maskedLimit,
                1f);

            LottieOptimizationVerificationMeasurement rejected =
                LottieOptimizationVerifier.Measure(
                    sourceRoot,
                    candidateRoot,
                    false,
                    bounded);

            Assert.That(rejected.ChangedPixelPercentage, Is.LessThan(maskedLimit));
            Assert.That(
                rejected.MaximumChangedPixelPercentage,
                Is.GreaterThan(maskedLimit));
            Assert.That(rejected.Passed, Is.False, rejected.Diagnostic);
#else
            Assert.Ignore("Per-capture verification coverage runs on the macOS Editor.");
#endif
        }

        [Test]
        public void ExporterBuildsDeterministicJsonAndTgsWithoutMutatingSource()
        {
            byte[] sourceJson = AnimationJson("Source");
            byte[] sourceJsonSnapshot = Clone(sourceJson);
            byte[] optimizedJson = WithProperty(sourceJson, "optimized", true);
            var replacements = new Dictionary<string, byte[]>
            {
                ["animation"] = optimizedJson
            };

            byte[] firstJson = LottieOptimizationExporter.Build(
                ".json",
                sourceJson,
                replacements);
            byte[] secondJson = LottieOptimizationExporter.Build(
                "json",
                sourceJson,
                replacements);
            CollectionAssert.AreEqual(firstJson, secondJson);
            CollectionAssert.AreEqual(sourceJsonSnapshot, sourceJson);
            Assert.That(
                JObject.Parse(Utf8WithoutBom.GetString(firstJson))["optimized"]?.Value<bool>(),
                Is.True);

            byte[] sourceTgs = Gzip(sourceJson);
            byte[] sourceTgsSnapshot = Clone(sourceTgs);
            byte[] firstTgs = LottieOptimizationExporter.Build(
                ".tgs",
                sourceTgs,
                replacements);
            byte[] secondTgs = LottieOptimizationExporter.Build(
                ".tgs",
                sourceTgs,
                replacements);
            CollectionAssert.AreEqual(firstTgs, secondTgs);
            CollectionAssert.AreEqual(sourceTgsSnapshot, sourceTgs);
            CollectionAssert.AreEqual(new byte[4], firstTgs.Skip(4).Take(4).ToArray());
            LottieContainerContent tgs = LottieContainer.Read(".tgs", firstTgs);
            Assert.That(
                JObject.Parse(Utf8WithoutBom.GetString(tgs.Animations[0].JsonUtf8))
                    ["optimized"]?.Value<bool>(),
                Is.True);
        }

        [TestCase("1")]
        [TestCase("2")]
        public void DotLottieExportPreservesManifestResourcesUnknownEntriesAndAnimationOrder(
            string version)
        {
            DotLottieFixture fixture = CreateDotLottieFixture(version);
            byte[] sourceSnapshot = Clone(fixture.Bytes);
            byte[] optimizedSecond = WithProperty(
                fixture.SecondAnimation,
                "optimized",
                true);
            var replacements = new Dictionary<string, byte[]>
            {
                ["second"] = optimizedSecond
            };

            byte[] first = LottieOptimizationExporter.Build(
                ".lottie",
                fixture.Bytes,
                replacements);
            byte[] second = LottieOptimizationExporter.Build(
                ".lottie",
                fixture.Bytes,
                replacements);

            CollectionAssert.AreEqual(first, second);
            CollectionAssert.AreEqual(sourceSnapshot, fixture.Bytes);
            AssertArchivePreservedExcept(
                fixture.Bytes,
                first,
                fixture.SecondAnimationPath);
            LottieContainerContent exported = LottieContainer.Read(".lottie", first);
            Assert.That(exported.DefaultAnimationId, Is.EqualTo("second"));
            Assert.That(
                exported.PackagedResourceCount,
                Is.EqualTo(3),
                "Image, license, and vendor entries are all reportable packaged resources.");
            CollectionAssert.AreEqual(
                new[] { "second", "first" },
                exported.Animations.Select(animation => animation.Id).ToArray());
            CollectionAssert.AreEqual(
                fixture.FirstAnimation,
                exported.Animations[1].JsonUtf8,
                "An animation without an optimized candidate must be preserved exactly.");
            Assert.That(
                JObject.Parse(Utf8WithoutBom.GetString(exported.Animations[0].JsonUtf8))
                    ["optimized"]?.Value<bool>(),
                Is.True);
        }

        [Test]
        public void ExporterRejectsMalformedAndBoundedInputsWithoutMutatingSource()
        {
            byte[] source = AnimationJson("Source");
            byte[] snapshot = Clone(source);

            Assert.That(
                () => LottieOptimizationExporter.Build(
                    ".json",
                    source,
                    new Dictionary<string, byte[]> { ["animation"] = Utf8("{") }),
                Throws.TypeOf<FormatException>());
            Assert.That(
                () => LottieOptimizationExporter.Build(
                    ".json",
                    source,
                    new Dictionary<string, byte[]> { ["missing"] = source }),
                Throws.TypeOf<ArgumentException>());
            Assert.That(
                () => LottieOptimizationExporter.Build(
                    ".json",
                    Utf8("not lottie"),
                    new Dictionary<string, byte[]>()),
                Throws.TypeOf<FormatException>());
            Assert.That(
                () => LottieOptimizationExporter.Build(
                    ".lottie",
                    CreateArchiveOverEntryLimit(),
                    new Dictionary<string, byte[]>()),
                Throws.TypeOf<FormatException>());
            CollectionAssert.AreEqual(snapshot, source);
        }

        [Test]
        public void FilesystemExportRequiresOverwriteConsentAndCommitsOnlyValidatedBytes()
        {
            byte[] source = AnimationJson("Source");
            byte[] sourceSnapshot = Clone(source);
            byte[] optimized = WithProperty(source, "optimized", true);
            var replacements = new Dictionary<string, byte[]>
            {
                ["animation"] = optimized
            };
            string directory = Path.Combine(
                Path.GetTempPath(),
                "BabyCheeseLottieExporterTests-" + Guid.NewGuid().ToString("N"));
            string destination = Path.Combine(directory, "optimized.json");
            byte[] existing = Utf8("existing destination");
            Directory.CreateDirectory(directory);
            File.WriteAllBytes(destination, existing);
            try
            {
                Assert.That(
                    () => LottieOptimizationExporter.Export(
                        ".json",
                        source,
                        replacements,
                        destination,
                        null),
                    Throws.TypeOf<IOException>());
                CollectionAssert.AreEqual(existing, File.ReadAllBytes(destination));

                Assert.That(
                    () => LottieOptimizationExporter.Export(
                        ".json",
                        source,
                        new Dictionary<string, byte[]>
                        {
                            ["animation"] = Utf8("{")
                        },
                        destination,
                        existing),
                    Throws.TypeOf<FormatException>());
                CollectionAssert.AreEqual(existing, File.ReadAllBytes(destination));

                LottieOptimizationExporter.Export(
                    ".json",
                    source,
                    replacements,
                    destination,
                    existing);
                CollectionAssert.AreEqual(optimized, File.ReadAllBytes(destination));
                LottieContainer.Read(".json", File.ReadAllBytes(destination));
                CollectionAssert.AreEqual(sourceSnapshot, source);
            }
            finally
            {
                if (Directory.Exists(directory))
                    Directory.Delete(directory, true);
            }
        }

        [Test]
        public void FilesystemExportPreservesDestinationCreatedAfterItsInitialExistenceCheck()
        {
            byte[] source = AnimationJson("Source");
            byte[] optimized = WithProperty(source, "optimized", true);
            byte[] concurrentBytes = Utf8("concurrent destination");
            string directory = Path.Combine(
                Path.GetTempPath(),
                "BabyCheeseLottieExporterRaceTests-" + Guid.NewGuid().ToString("N"));
            string destination = Path.Combine(directory, "optimized.json");
            Directory.CreateDirectory(directory);
            try
            {
                var replacements = new DestinationCreatingCandidates(
                    destination,
                    concurrentBytes,
                    "animation",
                    optimized);

                Assert.That(
                    () => LottieOptimizationExporter.Export(
                        ".json",
                        source,
                        replacements,
                        destination,
                        null),
                    Throws.TypeOf<IOException>());
                CollectionAssert.AreEqual(
                    concurrentBytes,
                    File.ReadAllBytes(destination));
            }
            finally
            {
                if (Directory.Exists(directory))
                    Directory.Delete(directory, true);
            }
        }

        [Test]
        public void FilesystemExportRestoresDestinationChangedAfterOverwriteSnapshot()
        {
            byte[] source = AnimationJson("Source");
            byte[] optimized = WithProperty(source, "optimized", true);
            byte[] expectedExisting = Utf8("confirmed destination");
            byte[] concurrentBytes = Utf8("concurrent replacement");
            string directory = Path.Combine(
                Path.GetTempPath(),
                "BabyCheeseLottieOverwriteRaceTests-" + Guid.NewGuid().ToString("N"));
            string destination = Path.Combine(directory, "optimized.json");
            Directory.CreateDirectory(directory);
            File.WriteAllBytes(destination, expectedExisting);
            try
            {
                var replacements = new DestinationCreatingCandidates(
                    destination,
                    concurrentBytes,
                    "animation",
                    optimized);

                Assert.That(
                    () => LottieOptimizationExporter.Export(
                        ".json",
                        source,
                        replacements,
                        destination,
                        expectedExisting),
                    Throws.TypeOf<IOException>());
                CollectionAssert.AreEqual(
                    concurrentBytes,
                    File.ReadAllBytes(destination));
                Assert.That(
                    Directory.GetFiles(directory, "*.displaced").Length,
                    Is.EqualTo(0));
                Assert.That(
                    Directory.GetFiles(directory, "*.current-recovery").Length,
                    Is.EqualTo(0));
            }
            finally
            {
                if (Directory.Exists(directory))
                    Directory.Delete(directory, true);
            }
        }

        [Test]
        public void PostCommitRollbackNeverOverwritesAConcurrentReplacement()
        {
            byte[] committed = AnimationJson("Committed");
            byte[] previous = AnimationJson("Previous");
            byte[] concurrent = AnimationJson("Concurrent");
            string directory = Path.Combine(
                Path.GetTempPath(),
                "BabyCheeseLottieRollbackRaceTests-" + Guid.NewGuid().ToString("N"));
            string destination = Path.Combine(directory, "optimized.json");
            Directory.CreateDirectory(directory);
            try
            {
                File.WriteAllBytes(destination, committed);
                Assert.That(
                    () => LottieOptimizationExporter.EnsureCommittedExportMatches(
                        destination,
                        committed),
                    Throws.Nothing);
                LottieOptimizationExporter.RollbackCommittedExport(
                    destination,
                    committed,
                    previous);
                CollectionAssert.AreEqual(previous, File.ReadAllBytes(destination));

                File.WriteAllBytes(destination, concurrent);
                Assert.That(
                    () => LottieOptimizationExporter.EnsureCommittedExportMatches(
                        destination,
                        committed),
                    Throws.TypeOf<IOException>());
                Assert.That(
                    () => LottieOptimizationExporter.RollbackCommittedExport(
                        destination,
                        committed,
                        previous),
                    Throws.TypeOf<IOException>());
                CollectionAssert.AreEqual(concurrent, File.ReadAllBytes(destination));

                byte[] invalidConcurrent = Utf8("invalid concurrent destination");
                File.WriteAllBytes(destination, invalidConcurrent);
                Assert.That(
                    () => LottieOptimizationExporter.EnsureCommittedExportMatches(
                        destination,
                        committed),
                    Throws.TypeOf<IOException>());
                Assert.That(
                    () => LottieOptimizationExporter.RollbackCommittedExport(
                        destination,
                        committed,
                        previous),
                    Throws.TypeOf<IOException>());
                CollectionAssert.AreEqual(
                    invalidConcurrent,
                    File.ReadAllBytes(destination));

                File.WriteAllBytes(destination, committed);
                LottieOptimizationExporter.RollbackCommittedExport(
                    destination,
                    committed,
                    null);
                Assert.That(File.Exists(destination), Is.False);
                Assert.That(
                    Directory.GetFiles(directory, "*.rollback").Length,
                    Is.EqualTo(0));
                Assert.That(
                    Directory.GetFiles(directory, "*.restore").Length,
                    Is.EqualTo(0));
            }
            finally
            {
                if (Directory.Exists(directory))
                    Directory.Delete(directory, true);
            }
        }

        [Test]
        public void ComparisonSelectionRecreatesItsSessionBeforeReturningToTheGuiPass()
        {
            var first = JObject.Parse(Utf8WithoutBom.GetString(AnimationJson("First")));
            var second = JObject.Parse(Utf8WithoutBom.GetString(AnimationJson("Second")));
            var sourceThemes = new[]
            {
                new Dictionary<string, JObject>(StringComparer.Ordinal),
                new Dictionary<string, JObject>(StringComparer.Ordinal)
                {
                    ["night"] = (JObject)second.DeepClone()
                }
            };
            var candidateThemes = new[]
            {
                new Dictionary<string, JObject>(StringComparer.Ordinal),
                new Dictionary<string, JObject>(StringComparer.Ordinal)
                {
                    ["night"] = (JObject)second.DeepClone()
                }
            };
            LottieOptimizationComparisonWindow window =
                UnityEngine.ScriptableObject.CreateInstance<
                    LottieOptimizationComparisonWindow>();
            const BindingFlags instancePrivate = BindingFlags.Instance | BindingFlags.NonPublic;
            try
            {
                MethodInfo setAnimations = typeof(LottieOptimizationComparisonWindow).GetMethod(
                    "SetAnimations",
                    instancePrivate);
                MethodInfo ensureSession = typeof(LottieOptimizationComparisonWindow).GetMethod(
                    "EnsureSession",
                    instancePrivate);
                MethodInfo recreateSession = typeof(LottieOptimizationComparisonWindow).GetMethod(
                    "RecreateSession",
                    instancePrivate);
                FieldInfo sessionField = typeof(LottieOptimizationComparisonWindow).GetField(
                    "session",
                    instancePrivate);
                FieldInfo selectedAnimationField =
                    typeof(LottieOptimizationComparisonWindow).GetField(
                        "selectedAnimation",
                        instancePrivate);
                FieldInfo selectedThemeField = typeof(LottieOptimizationComparisonWindow).GetField(
                    "selectedTheme",
                    instancePrivate);
                Assert.That(setAnimations, Is.Not.Null);
                Assert.That(ensureSession, Is.Not.Null);
                Assert.That(recreateSession, Is.Not.Null);
                Assert.That(sessionField, Is.Not.Null);
                Assert.That(selectedAnimationField, Is.Not.Null);
                Assert.That(selectedThemeField, Is.Not.Null);

                setAnimations.Invoke(
                    window,
                    new object[]
                    {
                        new[] { "first", "second" },
                        new[] { first, second },
                        new[] { (JObject)first.DeepClone(), (JObject)second.DeepClone() },
                        sourceThemes,
                        candidateThemes,
                        null
                    });
                Assert.That((bool)ensureSession.Invoke(window, null), Is.True);
                object initialSession = sessionField.GetValue(window);
                Assert.That(initialSession, Is.Not.Null);

                selectedAnimationField.SetValue(window, 1);
                selectedThemeField.SetValue(window, 0);
                recreateSession.Invoke(window, null);
                object animationSession = sessionField.GetValue(window);
                Assert.That(animationSession, Is.Not.Null);
                Assert.That(animationSession, Is.Not.SameAs(initialSession));

                selectedThemeField.SetValue(window, 1);
                recreateSession.Invoke(window, null);
                object themeSession = sessionField.GetValue(window);
                Assert.That(themeSession, Is.Not.Null);
                Assert.That(themeSession, Is.Not.SameAs(animationSession));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(window);
            }
        }

        [Test]
        public void MissingExportCandidatesPreserveEverySourceFormatByteForByte()
        {
            byte[] json = AnimationJson("Source");
            byte[] tgs = Gzip(json);
            byte[] dotLottie = CreateDotLottieFixture("2").Bytes;
            var none = new Dictionary<string, byte[]>();

            CollectionAssert.AreEqual(
                json,
                LottieOptimizationExporter.Build(".json", json, none));
            CollectionAssert.AreEqual(
                tgs,
                LottieOptimizationExporter.Build(".tgs", tgs, none));
            CollectionAssert.AreEqual(
                dotLottie,
                LottieOptimizationExporter.Build(".lottie", dotLottie, none));
        }

        private static byte[] VerificationSamplingJson()
        {
            string fourVertexPath = OpenLinePath(4, 0);
            string threeVertexPath = OpenLinePath(3, 0);
            return Utf8(
                "{\"v\":\"5.12.1\",\"nm\":\"Verification Sampling\",\"fr\":30," +
                "\"ip\":5,\"op\":25,\"w\":64,\"h\":64," +
                "\"markers\":[{\"cm\":\"segment\",\"tm\":8,\"dr\":2}]," +
                "\"layers\":[{\"ty\":4," +
                "\"ks\":{\"o\":{\"a\":1,\"k\":[" +
                "{\"t\":5,\"s\":[100],\"e\":[100]}," +
                "{\"t\":12,\"s\":[100],\"e\":[100],\"h\":1}," +
                "{\"t\":25}]}}," +
                "\"shapes\":[{\"ty\":\"sh\",\"ks\":{\"a\":1,\"k\":[" +
                "{\"t\":5,\"s\":[" + fourVertexPath + "]," +
                "\"e\":[" + fourVertexPath + "]}," +
                "{\"t\":16,\"s\":[" + fourVertexPath + "]," +
                "\"e\":[" + threeVertexPath + "]}," +
                "{\"t\":25}]}}]}]}");
        }

        private static byte[] ManagedVerificationJson()
        {
            return Utf8(
                "{\"v\":\"5.12.1\",\"nm\":\"Managed verification\",\"fr\":30," +
                "\"ip\":0,\"op\":2,\"w\":64,\"h\":64,\"layers\":[{" +
                "\"ty\":4,\"ind\":1,\"ip\":0,\"op\":2,\"st\":0," +
                "\"ks\":{\"a\":{\"a\":0,\"k\":[0,0]}," +
                "\"p\":{\"a\":0,\"k\":[0,0]}," +
                "\"s\":{\"a\":0,\"k\":[100,100]}," +
                "\"r\":{\"a\":0,\"k\":0},\"o\":{\"a\":0,\"k\":100}}," +
                "\"shapes\":[" +
                "{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[32,32]}," +
                "\"s\":{\"a\":0,\"k\":[24,18]},\"r\":{\"a\":0,\"k\":0}}," +
                "{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,0.2,0.1,1]}," +
                "\"o\":{\"a\":0,\"k\":100},\"r\":1}," +
                "{\"ty\":\"tr\",\"a\":{\"a\":0,\"k\":[0,0]}," +
                "\"p\":{\"a\":0,\"k\":[0,0]}," +
                "\"s\":{\"a\":0,\"k\":[100,100]}," +
                "\"r\":{\"a\":0,\"k\":0},\"o\":{\"a\":0,\"k\":100}}]}]}");
        }

        private static byte[] SafeOptimizationJson(bool includeUnknownRootMember)
        {
            const string firstEasing =
                "\"i\":{\"x\":[0.5],\"y\":[0.5]}," +
                "\"o\":{\"x\":[0.5],\"y\":[0.5]},\"h\":0";
            const string mismatchedEasing =
                "\"i\":{\"x\":[0.5],\"y\":[0.5]}," +
                "\"o\":{\"x\":[0.5],\"y\":[0.6]},\"h\":0";
            string unknown = includeUnknownRootMember
                ? ",\"ddd\":0,\"assets\":[],\"chars\":[]," +
                  "\"fonts\":{\"list\":[]}," +
                  "\"vendor\":{\"preserve\":true,\"nested\":[1,{\"future\":\"value\"}]}"
                : string.Empty;
            return Utf8(
                "{\"v\":\"5.12.1\",\"nm\":\"Safe Fixture\",\"fr\":29.97," +
                "\"ip\":5,\"op\":65.5,\"w\":321,\"h\":123," +
                "\"markers\":[{\"cm\":\"beat\",\"tm\":12.5,\"dr\":0.25}]," +
                "\"layers\":[{\"ty\":4,\"ks\":{" +
                "\"o\":{\"a\":1,\"k\":[" +
                "{\"t\":5,\"s\":[50],\"e\":[50]," + firstEasing + "}," +
                "{\"t\":15,\"s\":[50],\"e\":[50]," + firstEasing + "}," +
                "{\"t\":25}]}," +
                "\"r\":{\"a\":1,\"k\":[" +
                "{\"t\":5,\"s\":[10],\"e\":[10]," + firstEasing + "}," +
                "{\"t\":15,\"s\":[10],\"e\":[10]," + mismatchedEasing + "}," +
                "{\"t\":25}]}}}]" + unknown + "}");
        }

        private static byte[] LargeSafeOptimizationJson()
        {
            var layers = new JArray();
            for (var index = 0; index < 192; index++)
            {
                layers.Add(new JObject
                {
                    ["ty"] = 4,
                    ["ind"] = index + 1,
                    ["ks"] = new JObject
                    {
                        ["o"] = new JObject
                        {
                            ["a"] = 1,
                            ["k"] = new JArray(
                                new JObject
                                {
                                    ["t"] = 0,
                                    ["s"] = new JArray(50),
                                    ["e"] = new JArray(50)
                                },
                                new JObject
                                {
                                    ["t"] = 1,
                                    ["s"] = new JArray(50),
                                    ["e"] = new JArray(50)
                                },
                                new JObject { ["t"] = 2 })
                        }
                    }
                });
            }

            return LottieOptimizer.SerializeDeterministic(new JObject
            {
                ["v"] = "5.12.1",
                ["nm"] = "Large cancellation fixture",
                ["fr"] = 30,
                ["ip"] = 0,
                ["op"] = 3,
                ["w"] = 64,
                ["h"] = 64,
                ["layers"] = layers
            });
        }

        private static byte[] PerformanceOptimizationJson(bool inconsistentTopology)
        {
            string pathAtZero = OpenLinePath(4, 0);
            string pathAtOne = OpenLinePath(4, 1);
            string pathAtTwo = OpenLinePath(inconsistentTopology ? 3 : 4, 2);
            string animatedPath =
                "{\"ty\":\"sh\",\"ks\":{\"a\":1,\"k\":[" +
                "{\"t\":5,\"s\":[" + pathAtZero + "],\"e\":[" + pathAtOne + "]}," +
                "{\"t\":15,\"s\":[" + pathAtOne + "],\"e\":[" + pathAtTwo + "]}," +
                "{\"t\":25}]}}";
            string optionalPerformanceCandidates = inconsistentTopology
                ? string.Empty
                : "," +
                  "{\"ty\":\"sh\",\"ks\":{\"a\":0,\"k\":" + pathAtZero + "}}";
            string optionalLayerTransforms = inconsistentTopology
                ? string.Empty
                : ",\"ks\":{\"p\":{\"a\":1,\"k\":[" +
                  "{\"t\":5,\"s\":[0,0],\"e\":[5,5]}," +
                  "{\"t\":10,\"s\":[5,5],\"e\":[10,10]}," +
                  "{\"t\":15,\"s\":[10,10],\"e\":[15,15]}," +
                  "{\"t\":20,\"s\":[15,15],\"e\":[15,15]}]}}";
            return Utf8(
                "{\"v\":\"5.12.1\",\"nm\":\"Performance Fixture\",\"fr\":29.97," +
                "\"ip\":5,\"op\":65.5,\"w\":321,\"h\":123," +
                "\"markers\":[{\"cm\":\"beat\",\"tm\":12.5,\"dr\":0.25}]," +
                "\"layers\":[{\"ty\":4,\"shapes\":[" +
                animatedPath + optionalPerformanceCandidates + "]" +
                optionalLayerTransforms + "}]}");
        }

        private static string OpenLinePath(int vertexCount, int verticalOffset)
        {
            var vertices = new string[vertexCount];
            var tangents = new string[vertexCount];
            for (var index = 0; index < vertexCount; index++)
            {
                vertices[index] =
                    "[" + index.ToString(CultureInfo.InvariantCulture) + "," +
                    verticalOffset.ToString(CultureInfo.InvariantCulture) + "]";
                tangents[index] = "[0,0]";
            }
            string serializedTangents = string.Join(",", tangents);
            return "{\"i\":[" + serializedTangents + "],\"o\":[" +
                   serializedTangents + "],\"v\":[" + string.Join(",", vertices) +
                   "],\"c\":false}";
        }

        private static void AddPathVertexCount(JToken token, List<int> counts)
        {
            if (token == null)
                return;
            Assert.That(token, Is.TypeOf<JArray>());
            var wrapper = (JArray)token;
            Assert.That(wrapper.Count, Is.EqualTo(1));
            Assert.That(wrapper[0], Is.TypeOf<JObject>());
            var path = (JObject)wrapper[0];
            int vertexCount = ((JArray)path["v"]).Count;
            AssertPathTopology(path, vertexCount, false);
            counts.Add(vertexCount);
        }

        private static void AssertPathTopology(JObject path, int vertexCount, bool closed)
        {
            Assert.That(((JArray)path["v"]).Count, Is.EqualTo(vertexCount));
            Assert.That(((JArray)path["i"]).Count, Is.EqualTo(vertexCount));
            Assert.That(((JArray)path["o"]).Count, Is.EqualTo(vertexCount));
            Assert.That(path["c"]?.Value<bool>(), Is.EqualTo(closed));
        }

        private static void AssertCompositionFieldsPreserved(JObject before, JObject after)
        {
            string[] fields = { "v", "nm", "fr", "ip", "op", "w", "h", "markers" };
            foreach (string field in fields)
            {
                Assert.That(
                    JToken.DeepEquals(before[field], after[field]),
                    Is.True,
                    field);
            }
        }

        private static void AssertReportsEqual(
            LottieOptimizationReport expected,
            LottieOptimizationReport actual)
        {
            Assert.That(
                JsonConvert.SerializeObject(actual),
                Is.EqualTo(JsonConvert.SerializeObject(expected)));
        }

        private static JObject Parse(byte[] jsonUtf8)
        {
            return JObject.Parse(Utf8WithoutBom.GetString(jsonUtf8));
        }

        private static DotLottieFixture CreateDotLottieFixture(string version)
        {
            bool versionTwo = version == "2";
            string animationDirectory = versionTwo ? "a/" : "animations/";
            string imageDirectory = versionTwo ? "i/" : "images/";
            string defaultSelection = versionTwo
                ? "\"initial\":{\"animation\":\"second\"},"
                : "\"activeAnimationId\":\"second\",";
            string manifest =
                "{\"version\":\"" + version + "\"," + defaultSelection +
                "\"author\":\"Fixture Author\",\"license\":\"Fixture License\"," +
                "\"vendor\":{\"preserve\":true}," +
                "\"animations\":[{\"id\":\"second\"},{\"id\":\"first\"}]}";
            byte[] firstAnimation = AnimationJson("First");
            byte[] secondAnimation = AnimationJson("Second");
            string secondAnimationPath = animationDirectory + "second.json";
            var entries = new[]
            {
                new ArchiveEntry("LICENSE.txt", Utf8("licensed fixture"), 0x20),
                new ArchiveEntry("manifest.json", Utf8(manifest), 0x21),
                new ArchiveEntry(imageDirectory + "unused.png", new byte[] { 1, 2, 3 }, 0x22),
                new ArchiveEntry(secondAnimationPath, secondAnimation, 0x23),
                new ArchiveEntry("vendor/custom.bin", new byte[] { 9, 8, 7 }, 0x24),
                new ArchiveEntry(animationDirectory + "first.json", firstAnimation, 0x25)
            };
            return new DotLottieFixture(
                CreateArchive(entries),
                firstAnimation,
                secondAnimation,
                secondAnimationPath);
        }

        private static void AssertArchivePreservedExcept(
            byte[] source,
            byte[] exported,
            string replacedPath)
        {
            using (var sourceArchive = new ZipArchive(
                       new MemoryStream(source, false),
                       ZipArchiveMode.Read,
                       false))
            using (var exportedArchive = new ZipArchive(
                       new MemoryStream(exported, false),
                       ZipArchiveMode.Read,
                       false))
            {
                CollectionAssert.AreEqual(
                    sourceArchive.Entries.Select(entry => entry.FullName).ToArray(),
                    exportedArchive.Entries.Select(entry => entry.FullName).ToArray());
                for (var index = 0; index < sourceArchive.Entries.Count; index++)
                {
                    ZipArchiveEntry before = sourceArchive.Entries[index];
                    ZipArchiveEntry after = exportedArchive.Entries[index];
                    Assert.That(after.LastWriteTime.Year, Is.EqualTo(1980), after.FullName);
                    Assert.That(
                        after.ExternalAttributes,
                        Is.EqualTo(before.ExternalAttributes),
                        after.FullName);
                    if (!string.Equals(before.FullName, replacedPath, StringComparison.Ordinal))
                    {
                        CollectionAssert.AreEqual(
                            ReadEntry(before),
                            ReadEntry(after),
                            before.FullName);
                    }
                }
            }
        }

        private static byte[] CreateArchiveOverEntryLimit()
        {
            var entries = new List<ArchiveEntry>
            {
                new ArchiveEntry(
                    "manifest.json",
                    Utf8("{\"version\":\"2\",\"animations\":[{\"id\":\"animation\"}]}"),
                    0),
                new ArchiveEntry("a/animation.json", AnimationJson("Bounded"), 0)
            };
            for (var index = 0; index < 2047; index++)
            {
                entries.Add(new ArchiveEntry(
                    "unknown/" + index.ToString("D4") + ".bin",
                    Array.Empty<byte>(),
                    0));
            }
            return CreateArchive(entries);
        }

        private static byte[] CreateArchive(IEnumerable<ArchiveEntry> entries)
        {
            using (var output = new MemoryStream())
            {
                using (var archive = new ZipArchive(output, ZipArchiveMode.Create, true))
                {
                    foreach (ArchiveEntry item in entries)
                    {
                        ZipArchiveEntry entry = archive.CreateEntry(
                            item.Path,
                            item.Bytes.Length == 0
                                ? CompressionLevel.NoCompression
                                : CompressionLevel.Optimal);
                        entry.ExternalAttributes = item.ExternalAttributes;
                        entry.LastWriteTime = new DateTimeOffset(
                            2024,
                            2,
                            3,
                            4,
                            5,
                            6,
                            TimeSpan.Zero);
                        using (Stream stream = entry.Open())
                            stream.Write(item.Bytes, 0, item.Bytes.Length);
                    }
                }
                return output.ToArray();
            }
        }

        private static byte[] AnimationJson(string name)
        {
            return Utf8(
                "{\"v\":\"5.12.1\",\"nm\":\"" + name + "\",\"fr\":30," +
                "\"ip\":0,\"op\":60,\"w\":64,\"h\":64,\"layers\":[]," +
                "\"markers\":[{\"cm\":\"middle\",\"tm\":30,\"dr\":0}]}");
        }

        private static byte[] WithProperty(byte[] source, string name, object value)
        {
            JObject root = JObject.Parse(Utf8WithoutBom.GetString(source));
            root[name] = JToken.FromObject(value);
            return Utf8(root.ToString(Formatting.None));
        }

        private static byte[] Gzip(byte[] value)
        {
            using (var output = new MemoryStream())
            {
                using (var gzip = new GZipStream(
                           output,
                           CompressionLevel.Optimal,
                           true))
                {
                    gzip.Write(value, 0, value.Length);
                }
                return output.ToArray();
            }
        }

        private static byte[] ReadEntry(ZipArchiveEntry entry)
        {
            using (Stream input = entry.Open())
            using (var output = new MemoryStream())
            {
                input.CopyTo(output);
                return output.ToArray();
            }
        }

        private static byte[] Utf8(string value)
        {
            return Utf8WithoutBom.GetBytes(value);
        }

        private static byte[] Clone(byte[] source)
        {
            var copy = new byte[source.Length];
            Buffer.BlockCopy(source, 0, copy, 0, source.Length);
            return copy;
        }

        private readonly struct ArchiveEntry
        {
            internal string Path { get; }
            internal byte[] Bytes { get; }
            internal int ExternalAttributes { get; }

            internal ArchiveEntry(string path, byte[] bytes, int externalAttributes)
            {
                Path = path;
                Bytes = bytes;
                ExternalAttributes = externalAttributes;
            }
        }

        private sealed class DestinationCreatingCandidates :
            IReadOnlyDictionary<string, byte[]>
        {
            private readonly string destination;
            private readonly byte[] destinationBytes;
            private readonly Dictionary<string, byte[]> candidates;
            private bool destinationCreated;

            internal DestinationCreatingCandidates(
                string destination,
                byte[] destinationBytes,
                string animationId,
                byte[] candidate)
            {
                this.destination = destination;
                this.destinationBytes = destinationBytes;
                candidates = new Dictionary<string, byte[]>(StringComparer.Ordinal)
                {
                    [animationId] = candidate
                };
            }

            public int Count => candidates.Count;
            public IEnumerable<string> Keys => candidates.Keys;
            public IEnumerable<byte[]> Values => candidates.Values;
            public byte[] this[string key] => candidates[key];

            public bool ContainsKey(string key)
            {
                return candidates.ContainsKey(key);
            }

            public bool TryGetValue(string key, out byte[] value)
            {
                return candidates.TryGetValue(key, out value);
            }

            public IEnumerator<KeyValuePair<string, byte[]>> GetEnumerator()
            {
                if (!destinationCreated)
                {
                    File.WriteAllBytes(destination, destinationBytes);
                    destinationCreated = true;
                }
                return candidates.GetEnumerator();
            }

            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator()
            {
                return GetEnumerator();
            }
        }

        private readonly struct DotLottieFixture
        {
            internal byte[] Bytes { get; }
            internal byte[] FirstAnimation { get; }
            internal byte[] SecondAnimation { get; }
            internal string SecondAnimationPath { get; }

            internal DotLottieFixture(
                byte[] bytes,
                byte[] firstAnimation,
                byte[] secondAnimation,
                string secondAnimationPath)
            {
                Bytes = bytes;
                FirstAnimation = firstAnimation;
                SecondAnimation = secondAnimation;
                SecondAnimationPath = secondAnimationPath;
            }
        }
    }
}
