using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using BabyCheese.Lottie.Editor;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine.TestTools;

namespace BabyCheese.Lottie.Tests
{
    public sealed class LottieImporterOptimizationIntegrationTests
    {
        private const string ProbePath =
            "Assets/__BabyCheeseLottieOptimizationImporterProbe.tgs";
        private const string MultiAnimationProbePath =
            "Assets/__BabyCheeseLottieOptimizationMultiAnimationProbe.lottie";
        private const string ExportFontMapProbePath =
            "Assets/__BabyCheeseLottieOptimizationExportFontMap.asset";
        private static readonly UTF8Encoding Utf8WithoutBom = new UTF8Encoding(false);

        [SetUp]
        public void SetUp()
        {
            DeleteProbe();
            if (File.Exists(MultiAnimationProbePath))
                AssetDatabase.DeleteAsset(MultiAnimationProbePath);
            if (File.Exists(ExportFontMapProbePath))
                AssetDatabase.DeleteAsset(ExportFontMapProbePath);
            WriteProbe("Importer Optimization Probe");
            ImportProbe();
            Assert.That(GetImporter(), Is.Not.Null);
            Assert.That(GetAsset().IsValid, Is.True, GetAsset().ImportDiagnostic);
        }

        [TearDown]
        public void TearDown()
        {
            DeleteProbe();
            if (File.Exists(MultiAnimationProbePath))
                AssetDatabase.DeleteAsset(MultiAnimationProbePath);
            if (File.Exists(ExportFontMapProbePath))
                AssetDatabase.DeleteAsset(ExportFontMapProbePath);
        }

        [Test]
        public void DefaultModeIsSerializedOffAndOffReimportKeepsRuntimePayloadExact()
        {
            byte[] source = File.ReadAllBytes(ProbePath);
            string sourceHash = LottieImporter.ComputeSha256(source);
            LottieImporter importer = GetImporter();
            LottieAsset imported = GetAsset();
            byte[] runtimeJson = imported.SourceJsonUtf8.ToArray();
            byte[] bakedIr = imported.BakedIr.ToArray();
            byte[] propertyIr = imported.PropertyIr.ToArray();
            var serialized = new SerializedObject(importer);

            SerializedProperty mode = serialized.FindProperty("optimizationMode");
            Assert.That(mode, Is.Not.Null);
            Assert.That(
                mode.enumValueIndex,
                Is.EqualTo((int)LottieOptimizationMode.Off));
            Assert.That(importer.OptimizationMode, Is.EqualTo(LottieOptimizationMode.Off));
            Assert.That(
                importer.OptimizationReport.Status,
                Is.EqualTo(LottieOptimizationStatus.Original));
            Assert.That(
                imported.Optimization.Status,
                Is.EqualTo(LottieOptimizationStatus.Original));
            AssertRuntimeOpacity(imported, true);

            importer.SaveAndReimport();

            importer = GetImporter();
            imported = GetAsset();
            Assert.That(importer.OptimizationMode, Is.EqualTo(LottieOptimizationMode.Off));
            Assert.That(
                LottieImporter.ComputeSha256(File.ReadAllBytes(ProbePath)),
                Is.EqualTo(sourceHash));
            CollectionAssert.AreEqual(runtimeJson, imported.SourceJsonUtf8.ToArray());
            CollectionAssert.AreEqual(bakedIr, imported.BakedIr.ToArray());
            CollectionAssert.AreEqual(propertyIr, imported.PropertyIr.ToArray());
            AssertRuntimeOpacity(imported, true);
        }

        [Test]
        public void SystemFontBytesParticipateInImporterDependencyHash()
        {
            string systemFontPath = Path.Combine(
                Path.GetTempPath(),
                "BabyCheeseLottieSystemFontDependencyProbe.ttf");
            try
            {
                File.WriteAllBytes(systemFontPath, new byte[] { 1, 2, 3, 4 });
                var map = UnityEngine.ScriptableObject.CreateInstance<LottieFontMapAsset>();
                var serializedMap = new SerializedObject(map);
                SerializedProperty mappings = serializedMap.FindProperty("mappings");
                mappings.arraySize = 1;
                SerializedProperty mapping = mappings.GetArrayElementAtIndex(0);
                mapping.FindPropertyRelative("lottieFontName").stringValue = "System Probe";
                mapping.FindPropertyRelative("allowSystemFont").boolValue = true;
                mapping.FindPropertyRelative("systemFontPath").stringValue = systemFontPath;
                serializedMap.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.CreateAsset(map, ExportFontMapProbePath);

                LottieImporter importer = GetImporter();
                var serializedImporter = new SerializedObject(importer);
                serializedImporter.FindProperty("fontMap").objectReferenceValue = map;
                serializedImporter.ApplyModifiedPropertiesWithoutUndo();
                string initialHash = importer.GetFontMapDependencyHash();

                File.WriteAllBytes(systemFontPath, new byte[] { 4, 3, 2, 1 });
                string changedHash = importer.GetFontMapDependencyHash();

                Assert.That(initialHash, Is.Not.Empty);
                Assert.That(changedHash, Is.Not.EqualTo(initialHash));
            }
            finally
            {
                if (File.Exists(systemFontPath))
                    File.Delete(systemFontPath);
            }
        }

        [UnityTest]
        [Timeout(20000)]
        public IEnumerator SystemFontByteChangeAutomaticallyReimportsDependentLottie()
        {
            string systemFontPath = Path.Combine(
                Path.GetTempPath(),
                "BabyCheeseLottieSystemFontAutoDependency-" +
                Guid.NewGuid().ToString("N") + ".ttf");
            var stableTimestamp = DateTime.UtcNow.AddMinutes(-5);
            LottieImporterTestImportObserver.Watch(ProbePath);
            try
            {
                File.WriteAllBytes(systemFontPath, new byte[] { 1, 2, 3, 4 });
                File.SetLastWriteTimeUtc(systemFontPath, stableTimestamp);
                var map = UnityEngine.ScriptableObject.CreateInstance<LottieFontMapAsset>();
                var serializedMap = new SerializedObject(map);
                SerializedProperty mappings = serializedMap.FindProperty("mappings");
                mappings.arraySize = 1;
                SerializedProperty mapping = mappings.GetArrayElementAtIndex(0);
                mapping.FindPropertyRelative("lottieFontName").stringValue = "System Probe";
                mapping.FindPropertyRelative("allowSystemFont").boolValue = true;
                mapping.FindPropertyRelative("systemFontPath").stringValue = systemFontPath;
                serializedMap.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.CreateAsset(map, ExportFontMapProbePath);

                LottieImporter importer = GetImporter();
                var serializedImporter = new SerializedObject(importer);
                serializedImporter.FindProperty("fontMap").objectReferenceValue = map;
                serializedImporter.ApplyModifiedPropertiesWithoutUndo();
                importer.SaveAndReimport();

                double registrationDeadline = EditorApplication.timeSinceStartup + 8d;
                while (LottieImporterTestImportObserver.ImportCount < 2 &&
                       EditorApplication.timeSinceStartup < registrationDeadline)
                {
                    yield return null;
                }
                Assert.That(
                    LottieImporterTestImportObserver.ImportCount,
                    Is.GreaterThanOrEqualTo(2),
                    "The initial system-font dependency was not registered and refreshed.");

                importer = GetImporter();
                string initialFontHash = importer.GetFontMapDependencyHash();
                string initialAssetDependencyHash =
                    AssetDatabase.GetAssetDependencyHash(ProbePath).ToString();
                LottieImporterTestImportObserver.ResetCount();

                // The poller's cheap change gate re-hashes on a length or write-time
                // change; a same-length replacement is detected through its new write
                // time, never by re-streaming unchanged stats.
                File.WriteAllBytes(systemFontPath, new byte[] { 4, 3, 2, 1 });
                File.SetLastWriteTimeUtc(systemFontPath, stableTimestamp.AddSeconds(2));
                Assert.That(
                    GetImporter().GetFontMapDependencyHash(),
                    Is.Not.EqualTo(initialFontHash),
                    "A same-length content change with a moved write time must change " +
                    "the font dependency hash.");

                double reimportDeadline = EditorApplication.timeSinceStartup + 8d;
                while (LottieImporterTestImportObserver.ImportCount == 0 &&
                       EditorApplication.timeSinceStartup < reimportDeadline)
                {
                    yield return null;
                }

                Assert.That(
                    LottieImporterTestImportObserver.ImportCount,
                    Is.GreaterThan(0),
                    "Changing only external font bytes did not automatically reimport the dependent Lottie.");
                Assert.That(
                    AssetDatabase.GetAssetDependencyHash(ProbePath).ToString(),
                    Is.Not.EqualTo(initialAssetDependencyHash));
                Assert.That(GetAsset().IsValid, Is.True, GetAsset().ImportDiagnostic);
            }
            finally
            {
                LottieImporterTestImportObserver.StopWatching();
                if (File.Exists(systemFontPath))
                    File.Delete(systemFontPath);
            }
        }

        [Test]
        public void AnalyzeAndOptimizePersistReportsHashesAndSettingsThroughReimport()
        {
            string sourceHash = LottieImporter.ComputeSha256(File.ReadAllBytes(ProbePath));
            LottieImporter importer = GetImporter();
            LottieOptimizationResult analysis = PrepareOptimization(
                importer,
                true,
                out LottieOptimizationSettings analysisSettings,
                out string inputHash);
            string serializedAnalysisReport = JsonConvert.SerializeObject(analysis.Report);

            importer.StoreAnalysis(
                inputHash,
                analysis.Report,
                analysisSettings,
                importer.ComputeCurrentOptimizationDependencyFingerprint());
            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();

            importer = GetImporter();
            LottieAsset imported = GetAsset();
            Assert.That(importer.OptimizationMode, Is.EqualTo(LottieOptimizationMode.Off));
            Assert.That(importer.OptimizationInputHash, Is.EqualTo(inputHash));
            Assert.That(
                JsonConvert.SerializeObject(importer.OptimizationReport),
                Is.EqualTo(serializedAnalysisReport));
            Assert.That(
                importer.OptimizationReport.Status,
                Is.EqualTo(LottieOptimizationStatus.AnalysisAvailable));
            Assert.That(
                importer.OptimizationReport.SettingsHash,
                Is.EqualTo(LottieOptimizer.ComputeSettingsHash(analysisSettings)));
            Assert.That(importer.HasCurrentStoredOptimizationReport(), Is.True);
            Assert.That(
                imported.Optimization.Status,
                Is.EqualTo(LottieOptimizationStatus.AnalysisAvailable));
            AssertRuntimeOpacity(imported, true);

            LottieOptimizationResult optimization = PrepareOptimization(
                importer,
                false,
                out LottieOptimizationSettings optimizationSettings,
                out string optimizedInputHash);
            Assert.That(optimizedInputHash, Is.EqualTo(inputHash));
            Assert.That(optimization.Changed, Is.True);
            Assert.That(optimization.Report.VerificationPassed, Is.True);
            Assert.That(
                optimization.Report.VerificationStrength,
                Is.EqualTo(LottieVerificationStrength.SampledManagedAndNative));
            Assert.That(
                optimization.Report.VisualStatistics.ComparedPixelCount,
                Is.GreaterThan(0));
            Assert.That(
                optimization.Report.VisualStatistics.ComparedTransparentRgb,
                Is.True);
            string proofSettingsHash = LottieImporter.ComputeProofSettingsHash(
                optimization.Report.SettingsHash,
                optimization.Report.OptimizerVersion,
                0,
                0f);
            string serializedOptimizationReport =
                JsonConvert.SerializeObject(optimization.Report);

            importer.StoreVerifiedOptimization(
                optimizedInputHash,
                proofSettingsHash,
                optimizationSettings,
                0,
                0f,
                optimization.Report,
                importer.ComputeCurrentOptimizationDependencyFingerprint());
            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();

            importer = GetImporter();
            imported = GetAsset();
            Assert.That(importer.OptimizationMode, Is.EqualTo(LottieOptimizationMode.Safe));
            Assert.That(
                importer.OptimizationVerificationMode,
                Is.EqualTo(optimizationSettings.VerificationMode));
            Assert.That(
                importer.PathSimplificationTolerance,
                Is.EqualTo(optimizationSettings.PathSimplificationTolerance));
            Assert.That(
                importer.KeyframeReductionTolerance,
                Is.EqualTo(optimizationSettings.KeyframeReductionTolerance));
            Assert.That(importer.NumericPrecision, Is.EqualTo(optimizationSettings.NumericPrecision));
            Assert.That(importer.ReduceNumericPrecision, Is.EqualTo(optimizationSettings.RoundNumbers));
            Assert.That(importer.RecompressImages, Is.EqualTo(optimizationSettings.RecompressImages));
            Assert.That(importer.OptimizationInputHash, Is.EqualTo(optimizedInputHash));
            Assert.That(
                SerializedString(importer, "optimizationProofSettingsHash"),
                Is.EqualTo(proofSettingsHash));
            Assert.That(
                JsonConvert.SerializeObject(importer.OptimizationReport),
                Is.EqualTo(serializedOptimizationReport));
            Assert.That(importer.HasCurrentStoredOptimizationProof(optimizedInputHash), Is.True);
            Assert.That(importer.HasCurrentStoredOptimizationReport(), Is.True);
            Assert.That(imported.Optimization.Status, Is.EqualTo(LottieOptimizationStatus.Optimized));
            Assert.That(imported.Optimization.VerificationPassed, Is.True);
            Assert.That(imported.Optimization.SourceHash, Is.EqualTo(optimizedInputHash));
            Assert.That(
                JsonConvert.SerializeObject(imported.Optimization),
                Is.EqualTo(serializedOptimizationReport));
            AssertRuntimeOpacity(imported, false);
            Assert.That(
                LottieImporter.ComputeSha256(File.ReadAllBytes(ProbePath)),
                Is.EqualTo(sourceHash));
        }

        [Test]
        public void VerifiedMultiAnimationImportAppliesAggregateProofToChangedAndUnchangedCandidates()
        {
            RequireMetalVerification();
            WriteMultiAnimationProbe();
            AssetDatabase.ImportAsset(
                MultiAnimationProbePath,
                ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            var importer = AssetImporter.GetAtPath(MultiAnimationProbePath) as LottieImporter;
            Assert.That(importer, Is.Not.Null);

            byte[] sourceBytes = File.ReadAllBytes(MultiAnimationProbePath);
            LottieContainerContent container = LottieContainer.Read(".lottie", sourceBytes);
            Assert.That(container.Animations.Count, Is.EqualTo(2));
            var resolved = new byte[container.Animations.Count][];
            var verified = new LottieOptimizationResult[container.Animations.Count];
            LottieOptimizationSettings settings = importer.CreateOptimizationSettings(
                LottieOptimizationMode.Safe);
            for (var index = 0; index < container.Animations.Count; index++)
            {
                LottieContainerAnimation animation = container.Animations[index];
                resolved[index] = LottieImporter.ResolveOptimizationInput(
                    ".lottie",
                    MultiAnimationProbePath,
                    animation,
                    container,
                    out string[] referencedImages);
                Assert.That(referencedImages, Is.Empty);
                LottieOptimizationResult optimized = LottieOptimizer.Optimize(
                    resolved[index],
                    settings,
                    false);
                JObject sourceRoot = JObject.Parse(
                    Utf8WithoutBom.GetString(resolved[index]));
                JObject candidateRoot = JObject.Parse(
                    Utf8WithoutBom.GetString(optimized.JsonUtf8));
                importer.PrepareOptimizationVerificationInputs(
                    animation,
                    sourceRoot,
                    container,
                    out LottieOptimizationVerificationInput sourceDefault,
                    out Dictionary<string, LottieOptimizationVerificationInput> sourceThemes);
                importer.PrepareOptimizationVerificationInputs(
                    animation,
                    candidateRoot,
                    container,
                    out LottieOptimizationVerificationInput candidateDefault,
                    out Dictionary<string, LottieOptimizationVerificationInput> candidateThemes);
                LottieOptimizationReport report = LottieOptimizationVerifier.Verify(
                    sourceDefault,
                    candidateDefault,
                    sourceThemes,
                    candidateThemes,
                    settings,
                    optimized.Report,
                    LottieOptimizationVerificationThresholds.PixelExact);
                Assert.That(report.VerificationPassed, Is.True,
                    report.Warnings.Count > 0 ? report.Warnings[0] : animation.Id);
                verified[index] = new LottieOptimizationResult(
                    optimized.JsonUtf8,
                    report,
                    optimized.Changed);
            }
            Assert.That(verified[0].Changed, Is.True, container.Animations[0].Id);
            Assert.That(verified[1].Changed, Is.False, container.Animations[1].Id);

            string inputHash = LottieImporter.ComputeOptimizationInputHash(
                sourceBytes,
                resolved,
                importer.GetFontMapDependencyHash());
            const BindingFlags privateStatic = BindingFlags.Static | BindingFlags.NonPublic;
            MethodInfo aggregateStatisticsMethod = typeof(LottieImporterEditor).GetMethod(
                "AggregateStatistics",
                privateStatic);
            MethodInfo aggregateStrengthMethod = typeof(LottieImporterEditor).GetMethod(
                "AggregateStrength",
                privateStatic);
            MethodInfo combineReportsMethod = typeof(LottieImporterEditor).GetMethod(
                "CombineReports",
                privateStatic);
            Assert.That(aggregateStatisticsMethod, Is.Not.Null);
            Assert.That(aggregateStrengthMethod, Is.Not.Null);
            Assert.That(combineReportsMethod, Is.Not.Null);
            var statistics = (LottieVisualVerificationStatistics)
                aggregateStatisticsMethod.Invoke(null, new object[] { verified });
            var strength = (LottieVerificationStrength)
                aggregateStrengthMethod.Invoke(null, new object[] { verified });
            var aggregate = (LottieOptimizationReport)combineReportsMethod.Invoke(
                null,
                new object[]
                {
                    container,
                    verified,
                    inputHash,
                    LottieOptimizationStatus.Optimized,
                    strength,
                    true,
                    statistics,
                    null
                });
            string proofSettingsHash = LottieImporter.ComputeProofSettingsHash(
                aggregate.SettingsHash,
                aggregate.OptimizerVersion,
                0,
                0f);

            importer.StoreVerifiedOptimization(
                inputHash,
                proofSettingsHash,
                settings,
                0,
                0f,
                aggregate,
                importer.ComputeCurrentOptimizationDependencyFingerprint());
            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();

            importer = AssetImporter.GetAtPath(MultiAnimationProbePath) as LottieImporter;
            Assert.That(importer, Is.Not.Null);
            Assert.That(importer.HasCurrentStoredOptimizationProof(inputHash), Is.True);
            LottieAsset[] imported = AssetDatabase.LoadAllAssetsAtPath(MultiAnimationProbePath)
                .OfType<LottieAsset>()
                .OrderBy(asset => asset.AnimationId, StringComparer.Ordinal)
                .ToArray();
            Assert.That(imported.Length, Is.EqualTo(2));
            for (var index = 0; index < imported.Length; index++)
            {
                Assert.That(imported[index].IsValid, Is.True, imported[index].ImportDiagnostic);
                Assert.That(
                    imported[index].Optimization.Status,
                    Is.EqualTo(LottieOptimizationStatus.Optimized),
                    imported[index].AnimationId);
                Assert.That(imported[index].Optimization.SourceHash, Is.EqualTo(inputHash));
                Assert.That(
                    JsonConvert.SerializeObject(imported[index].Optimization),
                    Is.EqualTo(JsonConvert.SerializeObject(aggregate)),
                    imported[index].AnimationId);
            }
        }

        [Test]
        public void PreparedVerifierAppliesExpressionBindingFallbackOnMetal()
        {
            JObject root = JObject.Parse(ProbeJson("Expression binding verification"));
            var position = (JObject)root.SelectToken("layers[0].ks.p");
            Assert.That(position, Is.Not.Null);
            position["k"] = new JArray(32, 32);
            position["x"] = "data.position";

            LottieOptimizationReport report = VerifyPreparedProbe(
                root,
                out LottieOptimizationVerificationInput source,
                out LottieOptimizationVerificationInput candidate);

            Assert.That(source.Bindings.Length, Is.EqualTo(1));
            Assert.That(source.Bindings[0].ValueKind, Is.EqualTo(LottieBindingValueKind.Vector2));
            Assert.That(source.Root.SelectToken("layers[0].ks.p.x"), Is.Null);
            Assert.That(candidate.Root.SelectToken("layers[0].ks.p.x"), Is.Null);
            Assert.That(source.ManagedRoot.SelectToken("layers[0].ks.p.x"), Is.Null);
            Assert.That(candidate.ManagedRoot.SelectToken("layers[0].ks.p.x"), Is.Null);
            Assert.That(candidate.SchemaFingerprint, Is.EqualTo(source.SchemaFingerprint));
            Assert.That(
                report.VerificationPassed,
                Is.True,
                report.Warnings.Count > 0 ? report.Warnings[0] : string.Empty);
            Assert.That(
                report.VerificationStrength,
                Is.EqualTo(LottieVerificationStrength.SampledNative));
            Assert.That(report.VisualStatistics.ExactMatch, Is.True);
            Assert.That(report.VisualStatistics.ComparedPixelCount, Is.GreaterThan(0));
        }

        [Test]
        public void PreparedVerificationCancellationStopsBeforeTextPreparationWithoutMutation()
        {
            LottieImporter importer = GetImporter();
            byte[] sourceBytes = File.ReadAllBytes(ProbePath);
            LottieContainerContent container = LottieContainer.Read(".tgs", sourceBytes);
            LottieContainerAnimation animation = container.Animations[0];
            JObject root = JObject.Parse(Utf8WithoutBom.GetString(animation.JsonUtf8));
            var snapshot = (JObject)root.DeepClone();
            var progress = new List<float>();

            Assert.That(
                () => importer.PrepareOptimizationVerificationInputs(
                    animation,
                    root,
                    container,
                    out _,
                    out _,
                    (value, stage) =>
                    {
                        progress.Add(value);
                        return stage.IndexOf(
                            "Shaping and preparing",
                            StringComparison.Ordinal) >= 0;
                    }),
                Throws.TypeOf<OperationCanceledException>());

            Assert.That(progress.Count, Is.GreaterThan(2));
            for (var index = 1; index < progress.Count; index++)
                Assert.That(progress[index], Is.GreaterThanOrEqualTo(progress[index - 1]));
            Assert.That(JToken.DeepEquals(snapshot, root), Is.True);
            Assert.That(importer.OptimizationMode, Is.EqualTo(LottieOptimizationMode.Off));
        }

        [TestCase(false, TestName = "PreparedVerifierCoversStaticTextOnMetal")]
        [TestCase(true, TestName = "PreparedVerifierCoversDynamicExpressionTextOnMetal")]
        public void PreparedVerifierCoversImporterTextPreparationOnMetal(bool dynamic)
        {
            JObject root = BuildVerificationTextFixture(
                dynamic ? "Dynamic fallback مرحبا" : "Static office مرحبا");
            if (dynamic)
            {
                var documentProperty = (JObject)root.SelectToken("layers[0].t.d");
                Assert.That(documentProperty, Is.Not.Null);
                documentProperty["x"] = "sourceText";
            }

            LottieOptimizationReport report = VerifyPreparedProbe(
                root,
                out LottieOptimizationVerificationInput source,
                out LottieOptimizationVerificationInput candidate);

            Assert.That(source.TextPlan.IsComplete, Is.True);
            Assert.That(source.TextPlan.HasText, Is.True);
            Assert.That(source.TextPlan.HasDynamicText, Is.EqualTo(dynamic));
            Assert.That(candidate.TextPlan.HasDynamicText, Is.EqualTo(dynamic));
            Assert.That(source.Bindings.Length, Is.EqualTo(dynamic ? 1 : 0));
            if (dynamic)
            {
                Assert.That(source.Bindings[0].ValueKind, Is.EqualTo(LottieBindingValueKind.Text));
                Assert.That(source.TextPlan.HasRuntimeTemplate, Is.True);
                Assert.That(candidate.TextPlan.HasRuntimeTemplate, Is.True);
            }
            Assert.That(candidate.SchemaFingerprint, Is.EqualTo(source.SchemaFingerprint));
            Assert.That(
                report.VerificationPassed,
                Is.True,
                report.Warnings.Count > 0 ? report.Warnings[0] : string.Empty);
            Assert.That(
                report.VerificationStrength,
                Is.EqualTo(LottieVerificationStrength.SampledNative));
            Assert.That(report.VisualStatistics.ExactMatch, Is.True);
            Assert.That(report.VisualStatistics.ComparedPixelCount, Is.GreaterThan(0));
        }

        [Test]
        public void StoredProofRejectsSemanticOnlyMismatchedAggregateAndToleranceEvidence()
        {
            LottieImporter importer = GetImporter();
            LottieOptimizationResult verified = PrepareOptimization(
                importer,
                false,
                out LottieOptimizationSettings settings,
                out string inputHash);
            string proofSettingsHash = LottieImporter.ComputeProofSettingsHash(
                verified.Report.SettingsHash,
                verified.Report.OptimizerVersion,
                0,
                0f);
            LottieOptimizationReport semanticOnly = verified.Report.WithVerification(
                LottieOptimizationStatus.Optimized,
                LottieVerificationStrength.SemanticOnly,
                true,
                verified.Report.VisualStatistics);
            LottieOptimizationReport mismatchedHash = CopyReportWithSourceHash(
                verified.Report,
                inputHash + "-different");
            string mismatchedToleranceProof = LottieImporter.ComputeProofSettingsHash(
                verified.Report.SettingsHash,
                verified.Report.OptimizerVersion,
                1,
                0f);
            var outOfToleranceStatistics = new LottieVisualVerificationStatistics(
                0.1f,
                1,
                100,
                1f,
                0.01f,
                0,
                1,
                2,
                0f,
                64,
                64,
                false,
                true);
            LottieOptimizationReport outOfTolerance = CopyReportWithEvidence(
                verified.Report,
                verified.Report.SettingsHash,
                LottieVerificationMode.Quick,
                LottieVerificationStrength.SampledManagedAndNative,
                outOfToleranceStatistics);
            var fullSettings = new LottieOptimizationSettings(
                settings.Mode,
                settings.PathSimplificationTolerance,
                settings.KeyframeReductionTolerance,
                settings.NumericPrecision,
                settings.RoundNumbers,
                settings.RecompressImages,
                LottieVerificationMode.Full);
            string fullSettingsHash = LottieOptimizer.ComputeSettingsHash(fullSettings);
            string fullProof = LottieImporter.ComputeProofSettingsHash(
                fullSettingsHash,
                verified.Report.OptimizerVersion,
                0,
                0f);
            var incompleteFullStatistics = new LottieVisualVerificationStatistics(
                0f,
                0,
                100,
                0f,
                0f,
                0,
                1,
                2,
                0f,
                64,
                64,
                true,
                true);
            LottieOptimizationReport incompleteFull = CopyReportWithEvidence(
                verified.Report,
                fullSettingsHash,
                LottieVerificationMode.Full,
                LottieVerificationStrength.FullManagedAndNative,
                incompleteFullStatistics);
            var corruptExactStatistics = new LottieVisualVerificationStatistics(
                0f,
                1,
                100,
                0f,
                0f,
                0,
                1,
                1,
                0f,
                64,
                64,
                true,
                true);
            LottieOptimizationReport corruptExact = CopyReportWithEvidence(
                verified.Report,
                verified.Report.SettingsHash,
                LottieVerificationMode.Quick,
                LottieVerificationStrength.SampledManagedAndNative,
                corruptExactStatistics);
            string dependencyFingerprint =
                importer.ComputeCurrentOptimizationDependencyFingerprint();

            Assert.That(
                () => importer.StoreVerifiedOptimization(
                    inputHash,
                    proofSettingsHash,
                    settings,
                    0,
                    0f,
                    semanticOnly,
                    dependencyFingerprint),
                Throws.TypeOf<System.ArgumentException>());
            Assert.That(
                () => importer.StoreVerifiedOptimization(
                    inputHash,
                    proofSettingsHash,
                    settings,
                    0,
                    0f,
                    mismatchedHash,
                    dependencyFingerprint),
                Throws.TypeOf<System.ArgumentException>());
            Assert.That(
                () => importer.StoreVerifiedOptimization(
                    inputHash,
                    mismatchedToleranceProof,
                    settings,
                    1,
                    0f,
                    verified.Report,
                    dependencyFingerprint),
                Throws.TypeOf<System.ArgumentException>());
            Assert.That(
                () => importer.StoreVerifiedOptimization(
                    inputHash,
                    proofSettingsHash,
                    settings,
                    0,
                    0f,
                    outOfTolerance,
                    dependencyFingerprint),
                Throws.TypeOf<System.ArgumentException>());
            Assert.That(
                () => importer.StoreVerifiedOptimization(
                    inputHash,
                    fullProof,
                    fullSettings,
                    0,
                    0f,
                    incompleteFull,
                    dependencyFingerprint),
                Throws.TypeOf<System.ArgumentException>());
            Assert.That(
                () => importer.StoreVerifiedOptimization(
                    inputHash,
                    proofSettingsHash,
                    settings,
                    0,
                    0f,
                    corruptExact,
                    dependencyFingerprint),
                Throws.TypeOf<System.ArgumentException>());
            Assert.That(importer.OptimizationMode, Is.EqualTo(LottieOptimizationMode.Off));
            Assert.That(
                importer.OptimizationReport.Status,
                Is.EqualTo(LottieOptimizationStatus.Original));
        }

        [TestCase(false, TestName = "StoredProofBecomesOutdatedAfterSettingsChange")]
        [TestCase(true, TestName = "StoredProofBecomesOutdatedAfterSourceChange")]
        public void StoredProofBecomesOutdatedWithoutApplyingCandidate(bool changeSource)
        {
            string originalSourceHash =
                LottieImporter.ComputeSha256(File.ReadAllBytes(ProbePath));
            StoreVerifiedOptimization(
                out string storedInputHash,
                out string storedProofSettingsHash);
            LottieImporter importer = GetImporter();
            Assert.That(importer.HasCurrentStoredOptimizationProof(storedInputHash), Is.True);
            Assert.That(importer.HasCurrentStoredOptimizationReport(), Is.True);
            AssertRuntimeOpacity(GetAsset(), false);

            if (changeSource)
            {
                WriteProbe("Changed Source");
                ImportProbe();
            }
            else
            {
                var serialized = new SerializedObject(importer);
                SerializedProperty tolerance =
                    serialized.FindProperty("pathSimplificationTolerance");
                Assert.That(tolerance, Is.Not.Null);
                tolerance.floatValue += 0.25f;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                importer.SaveAndReimport();
            }

            importer = GetImporter();
            LottieAsset imported = GetAsset();
            string currentInputHash = ComputeCurrentInputHash(importer);
            Assert.That(importer.OptimizationReport.Status, Is.EqualTo(LottieOptimizationStatus.Optimized));
            Assert.That(importer.HasCurrentStoredOptimizationProof(currentInputHash), Is.False);
            Assert.That(importer.HasCurrentStoredOptimizationReport(), Is.False);
            Assert.That(
                SerializedString(importer, "optimizationProofSettingsHash"),
                Is.EqualTo(storedProofSettingsHash));
            Assert.That(
                imported.Optimization.Status,
                Is.EqualTo(LottieOptimizationStatus.OptimizationOutdated));
            Assert.That(imported.Optimization.VerificationPassed, Is.False);
            Assert.That(imported.ImportDiagnostic, Does.Contain("proof is outdated"));
            AssertRuntimeOpacity(imported, true);

            if (changeSource)
            {
                Assert.That(currentInputHash, Is.Not.EqualTo(storedInputHash));
                Assert.That(
                    LottieImporter.ComputeSha256(File.ReadAllBytes(ProbePath)),
                    Is.Not.EqualTo(originalSourceHash));
            }
            else
            {
                Assert.That(currentInputHash, Is.EqualTo(storedInputHash));
                Assert.That(
                    LottieImporter.ComputeSha256(File.ReadAllBytes(ProbePath)),
                    Is.EqualTo(originalSourceHash));
            }
        }

        [Test]
        public void StoredProofBecomesOutdatedAfterNativeRenderScaleChange()
        {
            string sourceHash = LottieImporter.ComputeSha256(File.ReadAllBytes(ProbePath));
            StoreVerifiedOptimization(out string storedInputHash, out string storedProofHash);
            LottieImporter importer = GetImporter();
            Assert.That(importer.HasCurrentStoredOptimizationProof(storedInputHash), Is.True);
            Assert.That(importer.HasCurrentStoredOptimizationReport(), Is.True);

            var serialized = new SerializedObject(importer);
            SerializedProperty renderScale = serialized.FindProperty("nativeRenderScale");
            Assert.That(renderScale, Is.Not.Null);
            renderScale.floatValue = 0.5f;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            importer.SaveAndReimport();

            importer = GetImporter();
            LottieAsset imported = GetAsset();
            Assert.That(importer.NativeRenderScale, Is.EqualTo(0.5f));
            Assert.That(imported.NativeRenderScale, Is.EqualTo(0.5f));
            Assert.That(ComputeCurrentInputHash(importer), Is.EqualTo(storedInputHash));
            Assert.That(importer.HasCurrentStoredOptimizationProof(storedInputHash), Is.False);
            Assert.That(importer.HasCurrentStoredOptimizationReport(), Is.False);
            Assert.That(importer.OptimizationReport.Status, Is.EqualTo(LottieOptimizationStatus.Optimized));
            Assert.That(imported.Optimization.Status, Is.EqualTo(LottieOptimizationStatus.OptimizationOutdated));
            Assert.That(imported.Optimization.VerificationPassed, Is.False);
            Assert.That(imported.ImportDiagnostic, Does.Contain("proof is outdated"));
            Assert.That(
                SerializedString(importer, "optimizationProofSettingsHash"),
                Is.EqualTo(storedProofHash));
            AssertRuntimeOpacity(imported, true);
            Assert.That(
                LottieImporter.ComputeSha256(File.ReadAllBytes(ProbePath)),
                Is.EqualTo(sourceHash));
        }

        [Test]
        public void DependencyFingerprintUsesContentNotTimestampOrFileLength()
        {
            LottieImporter importer = GetImporter();
            LottieOptimizationResult analysis = PrepareOptimization(
                importer,
                true,
                out LottieOptimizationSettings settings,
                out string inputHash);
            importer.StoreAnalysis(
                inputHash,
                analysis.Report,
                settings,
                importer.ComputeCurrentOptimizationDependencyFingerprint());
            string storedFingerprint = importer.OptimizationDependencyFingerprint;
            Assert.That(importer.HasCurrentStoredOptimizationReport(), Is.True);

            File.SetLastWriteTimeUtc(ProbePath, DateTime.UtcNow.AddMinutes(-5));
            DateTime replacementTimestamp = File.GetLastWriteTimeUtc(ProbePath);
            Assert.That(
                importer.ComputeCurrentOptimizationDependencyFingerprint(),
                Is.EqualTo(storedFingerprint),
                "A timestamp-only touch must not invalidate content evidence.");
            Assert.That(importer.HasCurrentStoredOptimizationReport(), Is.True);

            byte[] replacement = File.ReadAllBytes(ProbePath);
            int originalLength = replacement.Length;
            replacement[4] = unchecked((byte)(replacement[4] + 1));
            File.WriteAllBytes(ProbePath, replacement);
            File.SetLastWriteTimeUtc(ProbePath, replacementTimestamp);

            Assert.That(new FileInfo(ProbePath).Length, Is.EqualTo(originalLength));
            Assert.That(File.GetLastWriteTimeUtc(ProbePath), Is.EqualTo(replacementTimestamp));
            Assert.That(
                importer.ComputeCurrentOptimizationDependencyFingerprint(),
                Is.Not.EqualTo(storedFingerprint),
                "Same-length content replacement with the same timestamp must invalidate evidence.");
            Assert.That(importer.HasCurrentStoredOptimizationReport(), Is.False);
        }

        [Test]
        public void DependencyFingerprintBindsEachHashToItsNormalizedAssetPath()
        {
            var firstOrder = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Assets/Images/first.png"] = "hash-a",
                ["Assets\\Images\\second.png"] = "hash-b"
            };
            var reverseOrder = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Assets/Images/second.png"] = "hash-b",
                ["Assets/Images/first.png"] = "hash-a"
            };
            var swappedContents = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Assets/Images/first.png"] = "hash-b",
                ["Assets/Images/second.png"] = "hash-a"
            };

            string expected = LottieImporter.BuildOptimizationDependencyFingerprintInput(
                "source",
                firstOrder,
                "font-map");
            Assert.That(
                LottieImporter.BuildOptimizationDependencyFingerprintInput(
                    "source",
                    reverseOrder,
                    "font-map"),
                Is.EqualTo(expected),
                "Dependency enumeration order must not affect currentness.");
            Assert.That(
                LottieImporter.BuildOptimizationDependencyFingerprintInput(
                    "source",
                    swappedContents,
                    "font-map"),
                Is.Not.EqualTo(expected),
                "Exchanging bytes between two dependency paths must invalidate evidence.");
        }

        [Test]
        public void PortableExportRejectsUnverifiedScaleAndNonPortableFontMapContext()
        {
            WriteMultiAnimationProbe();
            AssetDatabase.ImportAsset(
                MultiAnimationProbePath,
                ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            LottieImporter source = GetImporter();
            var destination = AssetImporter.GetAtPath(MultiAnimationProbePath) as LottieImporter;
            Assert.That(destination, Is.Not.Null);

            SetSerializedFloat(source, "nativeRenderScale", 0.25f);
            SetSerializedFloat(destination, "nativeRenderScale", 0.5f);
            Assert.That(
                () => LottieImporterEditor.ValidatePortableExportImporterContext(
                    source,
                    destination,
                    true,
                    false,
                    0.25f,
                    false,
                    string.Empty),
                Throws.TypeOf<InvalidOperationException>()
                    .With.Message.Contains("verified only at canonical 1x and active 0.25x"));

            SetSerializedFloat(destination, "nativeRenderScale", 1f);
            Assert.That(
                () => LottieImporterEditor.ValidatePortableExportImporterContext(
                    source,
                    destination,
                    true,
                    false,
                    0.25f,
                    false,
                    string.Empty),
                Throws.Nothing);

            var map = UnityEngine.ScriptableObject.CreateInstance<LottieFontMapAsset>();
            AssetDatabase.CreateAsset(map, ExportFontMapProbePath);
            var serialized = new SerializedObject(source);
            SerializedProperty fontMap = serialized.FindProperty("fontMap");
            Assert.That(fontMap, Is.Not.Null);
            fontMap.objectReferenceValue = map;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            Assert.That(source.HasFontMap, Is.True);

            Assert.That(
                () => LottieImporterEditor.ValidatePortableExportImporterContext(
                    source,
                    null,
                    false,
                    false,
                    0.25f,
                    true,
                    source.GetFontMapDependencyHash()),
                Throws.TypeOf<InvalidOperationException>()
                    .With.Message.Contains("cannot inherit this source's Unity font map"));
        }

        [Test]
        public void AnalysisSnapshotNeverAdoptsAChangedSourcesLaterFingerprint()
        {
            LottieImporter importer = GetImporter();
            LottieOptimizationResult analysis = PrepareOptimization(
                importer,
                true,
                out LottieOptimizationSettings settings,
                out string inputHash);
            string preparedFingerprint =
                importer.ComputeCurrentOptimizationDependencyFingerprint();

            WriteProbe("Changed after analysis preparation");
            ImportProbe();
            importer = GetImporter();
            Assert.That(
                importer.ComputeCurrentOptimizationDependencyFingerprint(),
                Is.Not.EqualTo(preparedFingerprint));

            importer.StoreAnalysis(
                inputHash,
                analysis.Report,
                settings,
                preparedFingerprint);
            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();

            importer = GetImporter();
            Assert.That(
                importer.OptimizationDependencyFingerprint,
                Is.EqualTo(preparedFingerprint));
            Assert.That(importer.HasCurrentStoredOptimizationReport(), Is.False);
            Assert.That(
                importer.ComputeCurrentOptimizationDependencyFingerprint(),
                Is.Not.EqualTo(importer.OptimizationDependencyFingerprint));
        }

        [Test]
        public void UseOriginalClearsActiveProofAndRestoresExactOriginalRuntimePayload()
        {
            string sourceHash = LottieImporter.ComputeSha256(File.ReadAllBytes(ProbePath));
            LottieAsset original = GetAsset();
            byte[] originalRuntimeJson = original.SourceJsonUtf8.ToArray();
            byte[] originalBakedIr = original.BakedIr.ToArray();
            byte[] originalPropertyIr = original.PropertyIr.ToArray();
            StoreVerifiedOptimization(out string inputHash, out _);
            AssertRuntimeOpacity(GetAsset(), false);

            LottieImporter importer = GetImporter();
            importer.UseOriginalImport();
            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();

            importer = GetImporter();
            LottieAsset restored = GetAsset();
            Assert.That(importer.OptimizationMode, Is.EqualTo(LottieOptimizationMode.Off));
            Assert.That(
                SerializedString(importer, "optimizationProofSettingsHash"),
                Is.Empty);
            Assert.That(importer.HasCurrentStoredOptimizationProof(inputHash), Is.False);
            Assert.That(
                importer.OptimizationReport.Status,
                Is.EqualTo(LottieOptimizationStatus.AnalysisAvailable));
            Assert.That(importer.OptimizationReport.VerificationPassed, Is.False);
            Assert.That(
                importer.OptimizationReport.Warnings.Any(
                    warning => warning.Contains("Original import selected")),
                Is.True);
            Assert.That(
                restored.Optimization.Status,
                Is.EqualTo(LottieOptimizationStatus.AnalysisAvailable));
            CollectionAssert.AreEqual(originalRuntimeJson, restored.SourceJsonUtf8.ToArray());
            CollectionAssert.AreEqual(originalBakedIr, restored.BakedIr.ToArray());
            CollectionAssert.AreEqual(originalPropertyIr, restored.PropertyIr.ToArray());
            AssertRuntimeOpacity(restored, true);
            Assert.That(
                LottieImporter.ComputeSha256(File.ReadAllBytes(ProbePath)),
                Is.EqualTo(sourceHash));
        }

        [UnityTest]
        public IEnumerator UndoCommittedUseOriginalRestoresVerifiedImporterAndAsset()
        {
            string sourceHash = LottieImporter.ComputeSha256(File.ReadAllBytes(ProbePath));
            StoreVerifiedOptimization(out string inputHash, out _);
            LottieImporter importer = GetImporter();
            Assert.That(importer.OptimizationMode, Is.EqualTo(LottieOptimizationMode.Safe));
            Assert.That(importer.HasCurrentStoredOptimizationReport(), Is.True);
            AssertRuntimeOpacity(GetAsset(), false);

            Undo.ClearAll();
            bool undoEventRaised = false;
            void MarkUndoEventRaised()
            {
                undoEventRaised = true;
            }
            Undo.undoRedoPerformed += MarkUndoEventRaised;
            UnityEditor.Editor editor = null;
            try
            {
                CommitOptimizationMutation(
                    importer,
                    "Use original Lottie import test",
                    current => current.UseOriginalImport());
                Undo.FlushUndoRecordObjects();

                importer = GetImporter();
                LottieAsset original = GetAsset();
                Assert.That(importer.OptimizationMode, Is.EqualTo(LottieOptimizationMode.Off));
                Assert.That(
                    importer.OptimizationReport.Status,
                    Is.EqualTo(LottieOptimizationStatus.AnalysisAvailable));
                Assert.That(original.IsValid, Is.True, original.ImportDiagnostic);
                AssertRuntimeOpacity(original, true);

                editor = UnityEditor.Editor.CreateEditor(
                    importer,
                    typeof(LottieImporterEditor));
                Undo.PerformUndo();
                for (var frame = 0; frame < 30; frame++)
                {
                    yield return null;
                    if (GetAsset().Optimization.Status == LottieOptimizationStatus.Optimized)
                        break;
                }
                Assert.That(undoEventRaised, Is.True, "Unity did not publish the Undo event.");

                importer = GetImporter();
                LottieAsset restored = GetAsset();
                Assert.That(importer.OptimizationMode, Is.EqualTo(LottieOptimizationMode.Safe));
                Assert.That(
                    importer.OptimizationReport.Status,
                    Is.EqualTo(LottieOptimizationStatus.Optimized));
                Assert.That(importer.OptimizationInputHash, Is.EqualTo(inputHash));
                Assert.That(importer.HasCurrentStoredOptimizationProof(inputHash), Is.True);
                Assert.That(importer.HasCurrentStoredOptimizationReport(), Is.True);
                Assert.That(restored.IsValid, Is.True, restored.ImportDiagnostic);
                Assert.That(
                    restored.Optimization.Status,
                    Is.EqualTo(LottieOptimizationStatus.Optimized));
                Assert.That(restored.Optimization.SourceHash, Is.EqualTo(inputHash));
                AssertRuntimeOpacity(restored, false);
                Assert.That(
                    LottieImporter.ComputeSha256(File.ReadAllBytes(ProbePath)),
                    Is.EqualTo(sourceHash));
            }
            finally
            {
                Undo.undoRedoPerformed -= MarkUndoEventRaised;
                if (editor != null)
                    UnityEngine.Object.DestroyImmediate(editor);
                Undo.ClearAll();
            }
        }

        [Test]
        public void FailedCommittedReimportRestoresPriorImporterAndValidAsset()
        {
            string sourceHash = LottieImporter.ComputeSha256(File.ReadAllBytes(ProbePath));
            LottieImporter importer = GetImporter();
            LottieOptimizationResult verified = PrepareOptimization(
                importer,
                false,
                out LottieOptimizationSettings settings,
                out string inputHash);

            InvalidOperationException failure = Assert.Throws<InvalidOperationException>(
                () => CommitOptimizationMutation(
                    importer,
                    "Force Lottie importer rollback test",
                    current => current.StoreAnalysis(
                        inputHash,
                        verified.Report,
                        settings,
                        current.ComputeCurrentOptimizationDependencyFingerprint())));

            Assert.That(failure.Message, Does.Contain("prior importer state was restored"));
            importer = GetImporter();
            LottieAsset restored = GetAsset();
            Assert.That(importer.OptimizationMode, Is.EqualTo(LottieOptimizationMode.Off));
            Assert.That(
                importer.OptimizationReport.Status,
                Is.EqualTo(LottieOptimizationStatus.Original));
            Assert.That(importer.OptimizationInputHash, Is.Empty);
            Assert.That(importer.HasCurrentStoredOptimizationReport(), Is.True);
            Assert.That(restored.IsValid, Is.True, restored.ImportDiagnostic);
            Assert.That(
                restored.Optimization.Status,
                Is.EqualTo(LottieOptimizationStatus.Original));
            AssertRuntimeOpacity(restored, true);
            Assert.That(
                LottieImporter.ComputeSha256(File.ReadAllBytes(ProbePath)),
                Is.EqualTo(sourceHash));
        }

        [Test]
        public void ImporterInspectorDoesNotMaterializeTheImportedObject()
        {
            LottieImporter importer = GetImporter();
            UnityEditor.Editor editor = UnityEditor.Editor.CreateEditor(
                importer,
                typeof(LottieImporterEditor));
            try
            {
                Assert.That(editor, Is.TypeOf<LottieImporterEditor>());
                Assert.That(((LottieImporterEditor)editor).showImportedObject, Is.False);
            }
            finally
            {
                if (editor != null)
                    UnityEngine.Object.DestroyImmediate(editor);
            }
        }

        private static void StoreVerifiedOptimization(
            out string inputHash,
            out string proofSettingsHash)
        {
            LottieImporter importer = GetImporter();
            LottieOptimizationResult optimization = PrepareOptimization(
                importer,
                false,
                out LottieOptimizationSettings settings,
                out inputHash);
            Assert.That(optimization.Changed, Is.True);
            Assert.That(optimization.Report.VerificationPassed, Is.True);
            proofSettingsHash = LottieImporter.ComputeProofSettingsHash(
                optimization.Report.SettingsHash,
                optimization.Report.OptimizerVersion,
                0,
                0f);
            importer.StoreVerifiedOptimization(
                inputHash,
                proofSettingsHash,
                settings,
                0,
                0f,
                optimization.Report,
                importer.ComputeCurrentOptimizationDependencyFingerprint());
            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();
        }

        private static LottieOptimizationResult PrepareOptimization(
            LottieImporter importer,
            bool analysisOnly,
            out LottieOptimizationSettings settings,
            out string inputHash)
        {
            byte[] sourceBytes = File.ReadAllBytes(ProbePath);
            LottieContainerContent container = LottieContainer.Read(".tgs", sourceBytes);
            Assert.That(container.Animations.Count, Is.EqualTo(1));
            LottieContainerAnimation animation = container.Animations[0];
            byte[] resolved = LottieImporter.ResolveOptimizationInput(
                ".tgs",
                ProbePath,
                animation,
                container,
                out string[] referencedImages);
            Assert.That(referencedImages, Is.Empty);
            inputHash = LottieImporter.ComputeOptimizationInputHash(
                sourceBytes,
                new[] { resolved },
                importer.GetFontMapDependencyHash());
            settings = importer.CreateOptimizationSettings(LottieOptimizationMode.Safe);
            bool hasThemes = container.Themes.Count > 0 || animation.ThemeIds.Count > 0;
            LottieOptimizationResult result = analysisOnly
                ? LottieOptimizer.Analyze(resolved, settings, hasThemes)
                : LottieOptimizer.Optimize(resolved, settings, hasThemes);
            if (!analysisOnly)
            {
                RequireMetalVerification();
                JObject sourceRoot = JObject.Parse(
                    Utf8WithoutBom.GetString(resolved));
                JObject candidateRoot = JObject.Parse(
                    Utf8WithoutBom.GetString(result.JsonUtf8));
                importer.PrepareOptimizationVerificationInputs(
                    animation,
                    sourceRoot,
                    container,
                    out LottieOptimizationVerificationInput sourceDefault,
                    out Dictionary<string, LottieOptimizationVerificationInput> sourceThemes);
                importer.PrepareOptimizationVerificationInputs(
                    animation,
                    candidateRoot,
                    container,
                    out LottieOptimizationVerificationInput candidateDefault,
                    out Dictionary<string, LottieOptimizationVerificationInput> candidateThemes);
                LottieOptimizationReport verified = LottieOptimizationVerifier.Verify(
                    sourceDefault,
                    candidateDefault,
                    sourceThemes,
                    candidateThemes,
                    settings,
                    result.Report,
                    LottieOptimizationVerificationThresholds.PixelExact);
                Assert.That(
                    verified.VerificationPassed,
                    Is.True,
                    verified.Warnings.Count > 0 ? verified.Warnings[0] : string.Empty);
                result = new LottieOptimizationResult(
                    result.JsonUtf8,
                    verified,
                    result.Changed);
            }

            return new LottieOptimizationResult(
                result.JsonUtf8,
                CopyReportWithSourceHash(result.Report, inputHash),
                result.Changed);
        }

        private static LottieOptimizationReport VerifyPreparedProbe(
            JObject root,
            out LottieOptimizationVerificationInput sourceInput,
            out LottieOptimizationVerificationInput candidateInput)
        {
            RequireMetalVerification();
            byte[] sourceJson = Utf8WithoutBom.GetBytes(
                "\n" + root.ToString(Formatting.Indented) + "\n");
            File.WriteAllBytes(ProbePath, Gzip(sourceJson));
            ImportProbe();
            LottieImporter importer = GetImporter();
            LottieAsset asset = GetAsset();
            Assert.That(importer, Is.Not.Null);
            Assert.That(asset.IsValid, Is.True, asset.ImportDiagnostic);

            byte[] sourceBytes = File.ReadAllBytes(ProbePath);
            LottieContainerContent container = LottieContainer.Read(".tgs", sourceBytes);
            Assert.That(container.Animations.Count, Is.EqualTo(1));
            LottieContainerAnimation animation = container.Animations[0];
            byte[] resolved = LottieImporter.ResolveOptimizationInput(
                ".tgs",
                ProbePath,
                animation,
                container,
                out string[] referencedImages);
            Assert.That(referencedImages, Is.Empty);
            LottieOptimizationSettings settings = importer.CreateOptimizationSettings(
                LottieOptimizationMode.Safe);
            LottieOptimizationResult optimized = LottieOptimizer.Optimize(
                resolved,
                settings,
                false);
            Assert.That(optimized.Changed, Is.True);

            JObject sourceRoot = JObject.Parse(Utf8WithoutBom.GetString(resolved));
            JObject candidateRoot = JObject.Parse(
                Utf8WithoutBom.GetString(optimized.JsonUtf8));
            importer.PrepareOptimizationVerificationInputs(
                animation,
                sourceRoot,
                container,
                out sourceInput,
                out Dictionary<string, LottieOptimizationVerificationInput> sourceThemes);
            importer.PrepareOptimizationVerificationInputs(
                animation,
                candidateRoot,
                container,
                out candidateInput,
                out Dictionary<string, LottieOptimizationVerificationInput> candidateThemes);
            Assert.That(sourceThemes, Is.Empty);
            Assert.That(candidateThemes, Is.Empty);
            return LottieOptimizationVerifier.Verify(
                sourceInput,
                candidateInput,
                sourceThemes,
                candidateThemes,
                settings,
                optimized.Report,
                LottieOptimizationVerificationThresholds.PixelExact);
        }

        private static LottieOptimizationReport CopyReportWithSourceHash(
            LottieOptimizationReport report,
            string sourceHash)
        {
            return new LottieOptimizationReport(
                sourceHash,
                report.SettingsHash,
                report.OptimizerVersion,
                report.Mode,
                report.Status,
                report.VerificationMode,
                report.VerificationStrength,
                report.VerificationPassed,
                report.BeforeMetrics,
                report.AfterMetrics,
                report.OriginalByteSize,
                report.OptimizedByteSize,
                report.AppliedOptimizations.ToArray(),
                report.SkippedOptimizations.ToArray(),
                report.Warnings.ToArray(),
                report.VisualStatistics,
                report.AllowedMaximumPerChannelError,
                report.AllowedChangedPixelPercentage,
                report.AllowedMeanAbsoluteError);
        }

        private static LottieOptimizationReport CopyReportWithEvidence(
            LottieOptimizationReport report,
            string settingsHash,
            LottieVerificationMode verificationMode,
            LottieVerificationStrength verificationStrength,
            in LottieVisualVerificationStatistics statistics)
        {
            return new LottieOptimizationReport(
                report.SourceHash,
                settingsHash,
                report.OptimizerVersion,
                report.Mode,
                LottieOptimizationStatus.Optimized,
                verificationMode,
                verificationStrength,
                true,
                report.BeforeMetrics,
                report.AfterMetrics,
                report.OriginalByteSize,
                report.OptimizedByteSize,
                report.AppliedOptimizations.ToArray(),
                report.SkippedOptimizations.ToArray(),
                report.Warnings.ToArray(),
                statistics,
                0f,
                0f,
                0f);
        }

        private static void CommitOptimizationMutation(
            LottieImporter importer,
            string undoName,
            Action<LottieImporter> mutation)
        {
            MethodInfo method = typeof(LottieImporterEditor).GetMethod(
                "CommitImporterMutation",
                BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null);
            try
            {
                method.Invoke(null, new object[] { importer, undoName, mutation });
            }
            catch (TargetInvocationException exception)
            {
                throw exception.InnerException ?? exception;
            }
        }

        private static void RequireMetalVerification()
        {
#if !UNITY_EDITOR_OSX
            Assert.Ignore("Importer proof integration requires the macOS Native verifier.");
#endif
            if (UnityEngine.SystemInfo.graphicsDeviceType !=
                UnityEngine.Rendering.GraphicsDeviceType.Metal)
            {
                Assert.Ignore(
                    "Importer proof integration requires Unity's Metal graphics device.");
            }
        }

        private static string ComputeCurrentInputHash(LottieImporter importer)
        {
            PrepareOptimization(importer, true, out _, out string inputHash);
            return inputHash;
        }

        private static void AssertRuntimeOpacity(LottieAsset asset, bool animated)
        {
            JObject root = JObject.Parse(
                Utf8WithoutBom.GetString(asset.SourceJsonUtf8.ToArray()));
            Assert.That(
                root.SelectToken("layers[0].ks.o.a")?.Value<int>(),
                Is.EqualTo(animated ? 1 : 0));
        }

        private static string SerializedString(LottieImporter importer, string propertyName)
        {
            var serialized = new SerializedObject(importer);
            SerializedProperty property = serialized.FindProperty(propertyName);
            Assert.That(property, Is.Not.Null, propertyName);
            return property.stringValue;
        }

        private static void SetSerializedFloat(
            LottieImporter importer,
            string propertyName,
            float value)
        {
            var serialized = new SerializedObject(importer);
            SerializedProperty property = serialized.FindProperty(propertyName);
            Assert.That(property, Is.Not.Null, propertyName);
            property.floatValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static LottieImporter GetImporter()
        {
            return AssetImporter.GetAtPath(ProbePath) as LottieImporter;
        }

        private static LottieAsset GetAsset()
        {
            LottieAsset asset = AssetDatabase.LoadAssetAtPath<LottieAsset>(ProbePath);
            Assert.That(asset, Is.Not.Null);
            return asset;
        }

        private static void WriteProbe(string name)
        {
            File.WriteAllBytes(
                ProbePath,
                Gzip(Utf8WithoutBom.GetBytes(ProbeJson(name))));
        }

        private static void WriteMultiAnimationProbe()
        {
            const string manifest =
                "{\"version\":\"1\",\"activeAnimationId\":\"changed\",\"animations\":[" +
                "{\"id\":\"changed\"},{\"id\":\"unchanged\"}]}";
            JObject unchanged = JObject.Parse(ProbeJson("Unchanged candidate"));
            unchanged.SelectToken("layers[0].ks.o")?.Replace(
                JObject.Parse("{\"a\":0,\"k\":100}"));
            using (var output = new MemoryStream())
            {
                using (var archive = new ZipArchive(output, ZipArchiveMode.Create, true))
                {
                    WriteArchiveEntry(
                        archive,
                        "manifest.json",
                        Utf8WithoutBom.GetBytes(manifest));
                    WriteArchiveEntry(
                        archive,
                        "animations/changed.json",
                        Utf8WithoutBom.GetBytes(ProbeJson("Changed candidate")));
                    WriteArchiveEntry(
                        archive,
                        "animations/unchanged.json",
                        Utf8WithoutBom.GetBytes(
                            unchanged.ToString(Formatting.None)));
                }
                File.WriteAllBytes(MultiAnimationProbePath, output.ToArray());
            }
        }

        private static void WriteArchiveEntry(
            ZipArchive archive,
            string path,
            byte[] bytes)
        {
            ZipArchiveEntry entry = archive.CreateEntry(path, CompressionLevel.Optimal);
            using (Stream stream = entry.Open())
                stream.Write(bytes, 0, bytes.Length);
        }

        private static void ImportProbe()
        {
            AssetDatabase.ImportAsset(
                ProbePath,
                ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
        }

        private static void DeleteProbe()
        {
            if (File.Exists(ProbePath))
                AssetDatabase.DeleteAsset(ProbePath);
        }

        private static byte[] Gzip(byte[] bytes)
        {
            using (var output = new MemoryStream())
            {
                using (var gzip = new GZipStream(
                           output,
                           CompressionLevel.Optimal,
                           true))
                {
                    gzip.Write(bytes, 0, bytes.Length);
                }
                return output.ToArray();
            }
        }

        private static string ProbeJson(string name)
        {
            return
                "{\"v\":\"5.12.1\",\"nm\":\"" + name + "\",\"fr\":30," +
                "\"ip\":0,\"op\":2,\"w\":64,\"h\":64,\"layers\":[{" +
                "\"ty\":4,\"ind\":1,\"ip\":0,\"op\":2,\"st\":0," +
                "\"ks\":{\"a\":{\"a\":0,\"k\":[0,0]}," +
                "\"p\":{\"a\":0,\"k\":[0,0]}," +
                "\"s\":{\"a\":0,\"k\":[100,100]}," +
                "\"r\":{\"a\":0,\"k\":0}," +
                "\"o\":{\"a\":1,\"k\":[" +
                "{\"t\":0,\"s\":[100],\"e\":[100]}," +
                "{\"t\":1,\"s\":[100],\"e\":[100]},{\"t\":2}]}}," +
                "\"shapes\":[" +
                "{\"ty\":\"rc\",\"p\":{\"a\":0,\"k\":[32,32]}," +
                "\"s\":{\"a\":0,\"k\":[24,18]},\"r\":{\"a\":0,\"k\":0}}," +
                "{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[1,0.2,0.1,1]}," +
                "\"o\":{\"a\":0,\"k\":100},\"r\":1}," +
                "{\"ty\":\"tr\",\"a\":{\"a\":0,\"k\":[0,0]}," +
                "\"p\":{\"a\":0,\"k\":[0,0]}," +
                "\"s\":{\"a\":0,\"k\":[100,100]}," +
                "\"r\":{\"a\":0,\"k\":0},\"o\":{\"a\":0,\"k\":100}}]}]}";
        }

        private static JObject BuildVerificationTextFixture(string text)
        {
            return JObject.Parse(
                "{" +
                "\"v\":\"5.12.2\",\"fr\":30,\"ip\":0,\"op\":2,\"w\":256,\"h\":96," +
                "\"fonts\":{\"list\":[{\"fName\":\"Missing\",\"fFamily\":\"Missing\"," +
                "\"fStyle\":\"Regular\"}]}," +
                "\"layers\":[{" +
                "\"ddd\":0,\"ty\":5,\"ind\":1,\"nm\":\"Text\",\"sr\":1,\"st\":0," +
                "\"ip\":0,\"op\":2," +
                "\"ks\":{\"o\":{\"a\":0,\"k\":100},\"r\":{\"a\":0,\"k\":0}," +
                "\"p\":{\"a\":0,\"k\":[12,64,0]},\"a\":{\"a\":0,\"k\":[0,0,0]}," +
                "\"s\":{\"a\":0,\"k\":[100,100,100]}}," +
                "\"t\":{\"d\":{\"k\":[{\"t\":0,\"s\":{" +
                "\"s\":32,\"f\":\"Missing\",\"t\":" +
                JToken.FromObject(text).ToString(Formatting.None) + "," +
                "\"j\":0,\"tr\":0,\"lh\":38.4,\"ls\":0,\"fc\":[1,1,1]," +
                "\"sc\":[0,0,0],\"sw\":0,\"of\":false}}]},\"a\":[]}}]}"
            );
        }
    }

    internal sealed class LottieImporterTestImportObserver : AssetPostprocessor
    {
        private static string watchedPath = string.Empty;

        internal static int ImportCount { get; private set; }

        internal static void Watch(string assetPath)
        {
            watchedPath = assetPath ?? string.Empty;
            ImportCount = 0;
        }

        internal static void ResetCount()
        {
            ImportCount = 0;
        }

        internal static void StopWatching()
        {
            watchedPath = string.Empty;
            ImportCount = 0;
        }

        private static void OnPostprocessAllAssets(
            string[] importedAssets,
            string[] deletedAssets,
            string[] movedAssets,
            string[] movedFromAssetPaths)
        {
            for (var index = 0; index < importedAssets.Length; index++)
            {
                if (string.Equals(
                        importedAssets[index],
                        watchedPath,
                        StringComparison.Ordinal))
                {
                    ImportCount++;
                    return;
                }
            }
        }
    }
}
