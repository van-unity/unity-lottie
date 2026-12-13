using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using BabyCheese.Lottie;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace BabyCheese.Lottie.Editor
{
    [ScriptedImporter(17, new[] { "tgs", "lottie" }, new[] { "json" })]
    internal sealed class LottieImporter : ScriptedImporter
    {
        // One import may include several animation/theme variants; keep their expression
        // sampling work bounded together instead of resetting the allowance per variant.
        internal const int MaximumExpressionSampleWork = 16384;
        [SerializeField, Tooltip(
            "Optional deterministic font mappings and dynamic-text declarations used while importing text layers.")]
        private LottieFontMapAsset fontMap;

        [SerializeField, Range(
            LottieAsset.MinimumNativeRenderScale,
            LottieAsset.MaximumNativeRenderScale), Tooltip(
            "Scales the native ThorVG render-target resolution without changing the animation's logical or world size.")]
        private float nativeRenderScale = 1f;

        [SerializeField, HideInInspector]
        private LottieOptimizationMode optimizationMode = LottieOptimizationMode.Off;

        [SerializeField, HideInInspector]
        private LottieVerificationMode optimizationVerificationMode =
            LottieVerificationMode.Quick;

        [SerializeField, HideInInspector, Min(0f)]
        private float pathSimplificationTolerance = 0.5f;

        [SerializeField, HideInInspector, Min(0f)]
        private float keyframeReductionTolerance = 0.1f;

        [SerializeField, HideInInspector, Range(0, 9)]
        private int numericPrecision = 4;

        [SerializeField, HideInInspector]
        private bool reduceNumericPrecision;

        [SerializeField, HideInInspector]
        private bool recompressImages;

        [SerializeField, HideInInspector, Range(0, 255)]
        private int maximumPerChannelError = 8;

        [SerializeField, HideInInspector, Range(0f, 100f)]
        private float maximumChangedPixelPercentage = 1f;

        [SerializeField, HideInInspector]
        private string optimizationInputHash = string.Empty;

        [SerializeField, HideInInspector]
        private string optimizationProofSettingsHash = string.Empty;

        [SerializeField, HideInInspector]
        private string optimizationDependencyFingerprint = string.Empty;

        [SerializeField, HideInInspector]
        private LottieOptimizationReport optimizationReport;

        internal LottieOptimizationMode OptimizationMode => optimizationMode;
        internal LottieVerificationMode OptimizationVerificationMode =>
            optimizationVerificationMode;
        internal float PathSimplificationTolerance => pathSimplificationTolerance;
        internal float KeyframeReductionTolerance => keyframeReductionTolerance;
        internal int NumericPrecision => numericPrecision;
        internal bool ReduceNumericPrecision => reduceNumericPrecision;
        internal bool RecompressImages => recompressImages;
        internal int MaximumPerChannelError => maximumPerChannelError;
        internal float MaximumChangedPixelPercentage => maximumChangedPixelPercentage;
        internal float NativeRenderScale => nativeRenderScale;
        internal bool HasFontMap => fontMap != null;
        internal string OptimizationInputHash => optimizationInputHash ?? string.Empty;
        internal string OptimizationDependencyFingerprint =>
            optimizationDependencyFingerprint ?? string.Empty;
        internal LottieOptimizationReport OptimizationReport =>
            optimizationReport ?? LottieOptimizationReport.Original();

        internal void StoreAnalysis(
            string inputHash,
            LottieOptimizationReport report,
            in LottieOptimizationSettings settings,
            string dependencyFingerprint)
        {
            if (report == null)
                throw new ArgumentNullException(nameof(report));
            if (string.IsNullOrEmpty(dependencyFingerprint))
                throw new ArgumentException(
                    "Optimization evidence requires a source/dependency content fingerprint.",
                    nameof(dependencyFingerprint));
            StoreInactiveSettings(settings);
            optimizationInputHash = inputHash ?? string.Empty;
            optimizationDependencyFingerprint = dependencyFingerprint;
            optimizationReport = report;
            if (optimizationMode == LottieOptimizationMode.Off)
                optimizationProofSettingsHash = string.Empty;
        }

        internal void StoreVerifiedOptimization(
            string inputHash,
            string proofSettingsHash,
            in LottieOptimizationSettings settings,
            int allowedMaximumPerChannelError,
            float allowedChangedPixelPercentage,
            LottieOptimizationReport report,
            string dependencyFingerprint)
        {
            if (report == null)
                throw new ArgumentNullException(nameof(report));
            if (string.IsNullOrEmpty(dependencyFingerprint))
                throw new ArgumentException(
                    "Optimization evidence requires a source/dependency content fingerprint.",
                    nameof(dependencyFingerprint));
            if (!HasAuthoritativeRenderedProof(inputHash, report))
            {
                throw new ArgumentException(
                    "Only an aggregate optimized report backed by coherent Native render " +
                    "verification can authorize an import.",
                    nameof(report));
            }

            int clampedChannelError = Mathf.Clamp(allowedMaximumPerChannelError, 0, 255);
            float clampedChangedPixels = Mathf.Clamp(
                allowedChangedPixelPercentage,
                0f,
                100f);
            float normalizedChannelError = clampedChannelError / 255f;
            string expectedSettingsHash = LottieOptimizer.ComputeSettingsHash(settings);
            string expectedProofSettingsHash = ComputeProofSettingsHash(
                expectedSettingsHash,
                LottieOptimizer.OptimizerVersion,
                clampedChannelError,
                clampedChangedPixels);
            if (report.Mode != settings.Mode ||
                report.VerificationMode != settings.VerificationMode ||
                settings.NativeRenderScale != nativeRenderScale ||
                !string.Equals(report.SettingsHash, expectedSettingsHash, StringComparison.Ordinal) ||
                !string.Equals(
                    report.OptimizerVersion,
                    LottieOptimizer.OptimizerVersion,
                    StringComparison.Ordinal) ||
                !Mathf.Approximately(
                    report.AllowedMaximumPerChannelError,
                    normalizedChannelError) ||
                !Mathf.Approximately(
                    report.AllowedChangedPixelPercentage,
                    clampedChangedPixels) ||
                !Mathf.Approximately(
                    report.AllowedMeanAbsoluteError,
                    normalizedChannelError) ||
                !string.Equals(
                    proofSettingsHash,
                    expectedProofSettingsHash,
                    StringComparison.Ordinal))
            {
                throw new ArgumentException(
                    "The aggregate render report, optimizer settings, visual limits, and proof " +
                    "hash must describe the same candidate.",
                    nameof(report));
            }

            optimizationMode = settings.Mode;
            optimizationVerificationMode = settings.VerificationMode;
            pathSimplificationTolerance = settings.PathSimplificationTolerance;
            keyframeReductionTolerance = settings.KeyframeReductionTolerance;
            numericPrecision = settings.NumericPrecision;
            reduceNumericPrecision = settings.RoundNumbers;
            recompressImages = settings.RecompressImages;
            maximumPerChannelError = clampedChannelError;
            maximumChangedPixelPercentage = clampedChangedPixels;
            optimizationInputHash = inputHash ?? string.Empty;
            optimizationDependencyFingerprint = dependencyFingerprint;
            optimizationProofSettingsHash = proofSettingsHash ?? string.Empty;
            optimizationReport = report;
        }

        internal void StoreVerificationFailure(
            string inputHash,
            LottieOptimizationReport failedReport,
            in LottieOptimizationSettings settings,
            int allowedMaximumPerChannelError,
            float allowedChangedPixelPercentage,
            string dependencyFingerprint)
        {
            if (optimizationMode != LottieOptimizationMode.Off || failedReport == null)
                return;
            if (string.IsNullOrEmpty(dependencyFingerprint))
                throw new ArgumentException(
                    "Optimization evidence requires a source/dependency content fingerprint.",
                    nameof(dependencyFingerprint));
            StoreInactiveSettings(settings);
            maximumPerChannelError = Mathf.Clamp(allowedMaximumPerChannelError, 0, 255);
            maximumChangedPixelPercentage = Mathf.Clamp(
                allowedChangedPixelPercentage,
                0f,
                100f);
            optimizationInputHash = inputHash ?? string.Empty;
            optimizationDependencyFingerprint = dependencyFingerprint;
            optimizationProofSettingsHash = string.Empty;
            optimizationReport = failedReport;
        }

        private void StoreInactiveSettings(in LottieOptimizationSettings settings)
        {
            optimizationVerificationMode = settings.VerificationMode;
            pathSimplificationTolerance = settings.PathSimplificationTolerance;
            keyframeReductionTolerance = settings.KeyframeReductionTolerance;
            numericPrecision = settings.NumericPrecision;
            reduceNumericPrecision = settings.RoundNumbers;
            recompressImages = settings.RecompressImages;
        }

        internal void UseOriginalImport()
        {
            optimizationMode = LottieOptimizationMode.Off;
            optimizationProofSettingsHash = string.Empty;
            if (optimizationReport == null ||
                optimizationReport.Status == LottieOptimizationStatus.Original)
            {
                optimizationReport = LottieOptimizationReport.Original();
                return;
            }

            var noStatistics = default(LottieVisualVerificationStatistics);
            optimizationReport = optimizationReport.WithVerification(
                LottieOptimizationStatus.AnalysisAvailable,
                LottieVerificationStrength.None,
                false,
                noStatistics,
                "Original import selected; the prior candidate is not active.");
        }

        internal LottieOptimizationSettings CreateOptimizationSettings(
            LottieOptimizationMode mode)
        {
            return new LottieOptimizationSettings(
                mode,
                pathSimplificationTolerance,
                keyframeReductionTolerance,
                numericPrecision,
                reduceNumericPrecision,
                recompressImages,
                optimizationVerificationMode,
                nativeRenderScale);
        }

        internal bool HasCurrentOptimizationProof(
            string inputHash,
            LottieOptimizationReport candidateReport)
        {
            if (candidateReport == null ||
                candidateReport.Mode != optimizationMode ||
                !HasCurrentStoredOptimizationProof(inputHash))
            {
                return false;
            }

            string expectedProofHash = ComputeProofSettingsHash(
                candidateReport.SettingsHash,
                candidateReport.OptimizerVersion,
                maximumPerChannelError,
                maximumChangedPixelPercentage);
            return string.Equals(
                optimizationProofSettingsHash,
                expectedProofHash,
                StringComparison.Ordinal);
        }

        internal bool HasCurrentStoredOptimizationProof(string inputHash)
        {
            if (optimizationMode == LottieOptimizationMode.Off ||
                !HasAuthoritativeRenderedProof(inputHash, optimizationReport) ||
                !string.Equals(
                    optimizationInputHash,
                    inputHash,
                    StringComparison.Ordinal))
            {
                return false;
            }

            LottieOptimizationSettings settings = CreateOptimizationSettings(
                optimizationMode);
            string expectedProofHash = ComputeProofSettingsHash(
                LottieOptimizer.ComputeSettingsHash(settings),
                LottieOptimizer.OptimizerVersion,
                maximumPerChannelError,
                maximumChangedPixelPercentage);
            float normalizedChannelError = maximumPerChannelError / 255f;
            return Mathf.Approximately(
                       optimizationReport.AllowedMaximumPerChannelError,
                       normalizedChannelError) &&
                   Mathf.Approximately(
                       optimizationReport.AllowedChangedPixelPercentage,
                       maximumChangedPixelPercentage) &&
                   Mathf.Approximately(
                       optimizationReport.AllowedMeanAbsoluteError,
                       normalizedChannelError) &&
                   string.Equals(
                optimizationProofSettingsHash,
                expectedProofHash,
                StringComparison.Ordinal);
        }

        internal bool HasCurrentStoredOptimizationReport()
        {
            if (optimizationReport == null ||
                optimizationReport.Status == LottieOptimizationStatus.Original)
            {
                return true;
            }
            if (string.IsNullOrEmpty(optimizationInputHash) ||
                string.IsNullOrEmpty(optimizationDependencyFingerprint) ||
                !string.Equals(
                    optimizationDependencyFingerprint,
                    ComputeCurrentOptimizationDependencyFingerprint(),
                    StringComparison.Ordinal) ||
                !string.Equals(
                    optimizationReport.SourceHash,
                    optimizationInputHash,
                    StringComparison.Ordinal) ||
                !string.Equals(
                    optimizationReport.OptimizerVersion,
                    LottieOptimizer.OptimizerVersion,
                    StringComparison.Ordinal))
            {
                return false;
            }

            LottieOptimizationMode reportMode = optimizationReport.Mode ==
                LottieOptimizationMode.Performance
                ? LottieOptimizationMode.Performance
                : LottieOptimizationMode.Safe;
            LottieOptimizationSettings settings = CreateOptimizationSettings(reportMode);
            if (!string.Equals(
                    optimizationReport.SettingsHash,
                    LottieOptimizer.ComputeSettingsHash(settings),
                    StringComparison.Ordinal))
            {
                return false;
            }
            return optimizationMode == LottieOptimizationMode.Off ||
                   HasCurrentStoredOptimizationProof(optimizationInputHash);
        }

        internal string ComputeCurrentOptimizationDependencyFingerprint(
            Func<float, string, bool> cancellation = null)
        {
            var file = new FileInfo(assetPath);
            if (!file.Exists)
                throw new FileNotFoundException("The Lottie source no longer exists.", assetPath);
            return ComputeOptimizationDependencyFingerprintFromSourceHash(
                ComputeFileSha256(
                    file.FullName,
                    cancellation,
                    0f,
                    0.7f,
                    "Hashing the current Lottie source"),
                cancellation);
        }

        internal string ComputeOptimizationDependencyFingerprint(
            byte[] sourceBytes,
            Func<float, string, bool> cancellation = null)
        {
            if (sourceBytes == null)
                throw new ArgumentNullException(nameof(sourceBytes));
            return ComputeOptimizationDependencyFingerprintFromSourceHash(
                ComputeSha256Cancelable(
                    sourceBytes,
                    cancellation,
                    0f,
                    0.7f,
                    "Hashing the prepared Lottie source"),
                cancellation);
        }

        private string ComputeOptimizationDependencyFingerprintFromSourceHash(
            string sourceHash,
            Func<float, string, bool> cancellation)
        {
            var fingerprint = new StringBuilder();
            string[] dependencies = AssetDatabase.GetDependencies(assetPath, false);
            var dependencyHashes = new Dictionary<string, string>(
                dependencies.Length,
                StringComparer.Ordinal);
            for (var index = 0; index < dependencies.Length; index++)
            {
                ThrowIfOptimizationPreparationCancelled(
                    cancellation,
                    ProgressBetween(0.7f, 0.94f, index, dependencies.Length),
                    "Hashing resolved Unity asset dependencies");
                string dependency = dependencies[index].Replace('\\', '/');
                if (string.Equals(dependency, assetPath, StringComparison.Ordinal))
                    continue;
                dependencyHashes.Add(
                    dependency,
                    AssetDatabase.GetAssetDependencyHash(dependency).ToString());
            }
            ThrowIfOptimizationPreparationCancelled(
                cancellation,
                0.95f,
                "Hashing the Lottie font-map dependency");
            fingerprint.Append(BuildOptimizationDependencyFingerprintInput(
                sourceHash,
                dependencyHashes,
                GetFontMapDependencyHash()));
            return ComputeSha256Cancelable(
                Encoding.UTF8.GetBytes(fingerprint.ToString()),
                cancellation,
                0.96f,
                1f,
                "Finalizing the optimization dependency fingerprint");
        }

        internal static string BuildOptimizationDependencyFingerprintInput(
            string sourceHash,
            IReadOnlyDictionary<string, string> dependencyHashesByPath,
            string fontMapDependencyHash)
        {
            if (sourceHash == null)
                throw new ArgumentNullException(nameof(sourceHash));
            if (dependencyHashesByPath == null)
                throw new ArgumentNullException(nameof(dependencyHashesByPath));

            var records = new List<string>(dependencyHashesByPath.Count);
            foreach (KeyValuePair<string, string> dependency in dependencyHashesByPath)
            {
                if (string.IsNullOrEmpty(dependency.Key))
                {
                    throw new ArgumentException(
                        "Optimization dependency paths must not be empty.",
                        nameof(dependencyHashesByPath));
                }
                records.Add(string.Concat(
                    dependency.Key.Replace('\\', '/'),
                    "\0",
                    dependency.Value ?? string.Empty));
            }
            records.Sort(StringComparer.Ordinal);

            var fingerprint = new StringBuilder(sourceHash.Length + 1);
            fingerprint.Append(sourceHash).Append('\n');
            for (var index = 0; index < records.Count; index++)
                fingerprint.Append(records[index]).Append('\n');
            fingerprint.Append(fontMapDependencyHash ?? string.Empty);
            return fingerprint.ToString();
        }

        internal string ComputeCurrentOptimizationDependencyCacheKey()
        {
            var file = new FileInfo(assetPath);
            if (!file.Exists)
                throw new FileNotFoundException("The Lottie source no longer exists.", assetPath);
            string key = string.Concat(
                assetPath.Replace('\\', '/'),
                "\n",
                file.Length.ToString(CultureInfo.InvariantCulture),
                "\n",
                file.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture),
                "\n",
                AssetDatabase.GetAssetDependencyHash(assetPath).ToString(),
                "\n",
                GetFontMapDependencyHash());
            return ComputeSha256(Encoding.UTF8.GetBytes(key));
        }

        internal LottieOptimizationReport ApplyStoredVerification(
            LottieOptimizationReport candidateReport)
        {
            if (candidateReport == null)
                throw new ArgumentNullException(nameof(candidateReport));
            if (!HasAuthoritativeRenderedProof(
                    optimizationInputHash,
                    optimizationReport))
            {
                throw new InvalidOperationException(
                    "The stored optimization report no longer contains authoritative render evidence.");
            }
            return optimizationReport;
        }

        private static bool HasAuthoritativeRenderedProof(
            string inputHash,
            LottieOptimizationReport report)
        {
            if (report == null || string.IsNullOrEmpty(inputHash) ||
                report.Status != LottieOptimizationStatus.Optimized ||
                !report.VerificationPassed ||
                !string.Equals(report.SourceHash, inputHash, StringComparison.Ordinal))
            {
                return false;
            }

            bool coherentStrength = report.VerificationMode switch
            {
                LottieVerificationMode.Quick => report.VerificationStrength is
                    LottieVerificationStrength.SampledNative or
                    LottieVerificationStrength.SampledManagedAndNative,
                LottieVerificationMode.Full => report.VerificationStrength is
                    LottieVerificationStrength.FullNative or
                    LottieVerificationStrength.FullManagedAndNative,
                _ => false
            };
            LottieVisualVerificationStatistics statistics = report.VisualStatistics;
            bool coherentFrameCoverage = statistics.VerifiedFrameCount > 0 &&
                statistics.TotalFrameCount > 0 &&
                statistics.VerifiedFrameCount <= statistics.TotalFrameCount &&
                (report.VerificationMode != LottieVerificationMode.Full ||
                 statistics.VerifiedFrameCount == statistics.TotalFrameCount);
            bool coherentCounts = statistics.ComparedPixelCount > 0 &&
                statistics.ChangedPixelCount >= 0 &&
                statistics.ChangedPixelCount <= statistics.ComparedPixelCount;
            float derivedChangedPercentage = coherentCounts
                ? (float)(statistics.ChangedPixelCount * 100d /
                          statistics.ComparedPixelCount)
                : 0f;
            bool coherentDifference = coherentCounts &&
                Mathf.Abs(
                    statistics.ChangedPixelPercentage - derivedChangedPercentage) <=
                0.0001f + Mathf.Abs(derivedChangedPercentage) * 0.00001f &&
                statistics.MaximumChangedPixelPercentage + 0.0001f >=
                    statistics.ChangedPixelPercentage &&
                statistics.MaximumMeanAbsoluteError + 0.000001f >=
                    statistics.MeanAbsoluteError &&
                (statistics.ChangedPixelCount == 0
                    ? statistics.MaximumPerChannelError == 0f &&
                      statistics.MeanAbsoluteError == 0f &&
                      statistics.ChangedPixelPercentage == 0f &&
                      statistics.MaximumChangedPixelPercentage == 0f &&
                      statistics.MaximumMeanAbsoluteError == 0f
                    : statistics.MaximumPerChannelError > 0f &&
                      statistics.MeanAbsoluteError > 0f &&
                      statistics.ChangedPixelPercentage > 0f &&
                      statistics.MaximumChangedPixelPercentage > 0f &&
                      statistics.MaximumMeanAbsoluteError > 0f) &&
                statistics.ExactMatch ==
                (statistics.MaximumPerChannelError == 0f &&
                 statistics.ChangedPixelCount == 0);
            bool finiteEvidence = IsFiniteInRange(
                    statistics.MaximumPerChannelError,
                    0f,
                    1f) &&
                IsFiniteInRange(statistics.ChangedPixelPercentage, 0f, 100f) &&
                IsFiniteInRange(statistics.MeanAbsoluteError, 0f, 1f) &&
                IsFiniteInRange(
                    statistics.MaximumChangedPixelPercentage,
                    0f,
                    100f) &&
                IsFiniteInRange(statistics.MaximumMeanAbsoluteError, 0f, 1f) &&
                IsFiniteInRange(report.AllowedMaximumPerChannelError, 0f, 1f) &&
                IsFiniteInRange(report.AllowedChangedPixelPercentage, 0f, 100f) &&
                IsFiniteInRange(report.AllowedMeanAbsoluteError, 0f, 1f);
            bool withinAcceptedLimits =
                statistics.MaximumPerChannelError <=
                report.AllowedMaximumPerChannelError &&
                statistics.MaximumChangedPixelPercentage <=
                report.AllowedChangedPixelPercentage &&
                statistics.MaximumMeanAbsoluteError <= report.AllowedMeanAbsoluteError;
            return coherentStrength && coherentFrameCoverage && coherentDifference &&
                   finiteEvidence && withinAcceptedLimits &&
                   statistics.ComparedTransparentRgb;
        }

        private static bool IsFiniteInRange(float value, float minimum, float maximum)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value) &&
                   value >= minimum && value <= maximum;
        }

        internal static string ComputeProofSettingsHash(
            string settingsHash,
            string optimizerVersion,
            int allowedMaximumPerChannelError,
            float allowedChangedPixelPercentage)
        {
            string proof = string.Concat(
                settingsHash ?? string.Empty,
                "\n",
                optimizerVersion ?? string.Empty,
                "\n",
                Mathf.Clamp(allowedMaximumPerChannelError, 0, 255)
                    .ToString(CultureInfo.InvariantCulture),
                "\n",
                Mathf.Clamp(allowedChangedPixelPercentage, 0f, 100f)
                    .ToString("R", CultureInfo.InvariantCulture));
            return ComputeSha256(Encoding.UTF8.GetBytes(proof));
        }

        public override void OnImportAsset(AssetImportContext context)
        {
            if (fontMap != null)
            {
                if (fontMap.TryGetSystemFontCustomDependencyName(
                        out string systemFontDependencyName))
                {
                    context.DependsOnCustomDependency(systemFontDependencyName);
                }
                string fontMapPath = AssetDatabase.GetAssetPath(fontMap);
                if (!string.IsNullOrEmpty(fontMapPath))
                {
                    context.DependsOnSourceAsset(fontMapPath);
                    string[] dependencies = AssetDatabase.GetDependencies(fontMapPath, false);
                    for (var index = 0; index < dependencies.Length; index++)
                        context.DependsOnSourceAsset(dependencies[index]);
                }
            }
            var extension = Path.GetExtension(context.assetPath);
            byte[] sourceBytes;
            try
            {
                sourceBytes = LottieContainer.ReadSourceFile(context.assetPath);
            }
            catch (Exception exception) when (
                exception is FormatException ||
                exception is IOException ||
                exception is UnauthorizedAccessException)
            {
                ImportInvalidLottie(context, exception.Message);
                return;
            }
            LottieContainerContent container;
            try
            {
                container = LottieContainer.Read(extension, sourceBytes);
            }
            catch (FormatException exception)
            {
                if (string.Equals(extension, ".json", StringComparison.OrdinalIgnoreCase) &&
                    !LottieContainer.LooksLikeLottieJson(sourceBytes))
                {
                    ImportUnrelatedJson(context, sourceBytes);
                    return;
                }

                ImportInvalidLottie(context, exception.Message);
                return;
            }
            if (!LottieAsset.IsNativeRenderScaleValid(nativeRenderScale))
            {
                ImportInvalidLottie(
                    context,
                    "Native Render Scale must be finite and in the inclusive range 0.01 to 1; " +
                    $"received {nativeRenderScale.ToString("R", CultureInfo.InvariantCulture)}.");
                return;
            }

            var imported = new Dictionary<string, LottieAsset>(StringComparer.Ordinal);
            var importedInOrder = new List<LottieAsset>(container.Animations.Count);
            var importedControllers =
                new List<LottieAnimatorController>(container.StateMachines.Count);
            var remainingExpressionSampleWork = MaximumExpressionSampleWork;
            try
            {
                bool evaluateOptimization = optimizationMode != LottieOptimizationMode.Off ||
                    optimizationReport != null &&
                    optimizationReport.Status != LottieOptimizationStatus.Original;
                byte[][] preparedRuntimeJson = null;
                string currentOptimizationInputHash = string.Empty;
                if (evaluateOptimization)
                {
                    preparedRuntimeJson = new byte[container.Animations.Count][];
                    for (var animationIndex = 0;
                         animationIndex < container.Animations.Count;
                         animationIndex++)
                    {
                        preparedRuntimeJson[animationIndex] = ResolveOptimizationInput(
                            extension,
                            context.assetPath,
                            container.Animations[animationIndex],
                            container,
                            out string[] referencedImagePaths,
                            registerDependency: context.DependsOnSourceAsset);
                        for (var imageIndex = 0;
                             imageIndex < referencedImagePaths.Length;
                             imageIndex++)
                        {
                            context.DependsOnSourceAsset(referencedImagePaths[imageIndex]);
                        }
                    }
                    currentOptimizationInputHash = ComputeOptimizationInputHash(
                        sourceBytes,
                        preparedRuntimeJson,
                        GetFontMapDependencyHash());
                }

                for (var animationIndex = 0;
                    animationIndex < container.Animations.Count;
                     animationIndex++)
                {
                    var animation = container.Animations[animationIndex];
                    byte[] runtimeJson;
                    if (preparedRuntimeJson != null)
                    {
                        runtimeJson = preparedRuntimeJson[animationIndex];
                    }
                    else
                    {
                        runtimeJson = ResolveOptimizationInput(
                            extension,
                            context.assetPath,
                            animation,
                            container,
                            out string[] referencedImagePaths,
                            registerDependency: context.DependsOnSourceAsset);
                        for (var imageIndex = 0;
                             imageIndex < referencedImagePaths.Length;
                             imageIndex++)
                        {
                            context.DependsOnSourceAsset(referencedImagePaths[imageIndex]);
                        }
                    }
                    LottieOptimizationReport importedOptimizationReport =
                        LottieOptimizationReport.Original();
                    string optimizationDiagnostic = string.Empty;
                    if (evaluateOptimization)
                    {
                        LottieOptimizationMode evaluatedMode = optimizationMode !=
                            LottieOptimizationMode.Off
                            ? optimizationMode
                            : optimizationReport?.Mode == LottieOptimizationMode.Performance
                                ? LottieOptimizationMode.Performance
                                : LottieOptimizationMode.Safe;
                        LottieOptimizationSettings settings =
                            CreateOptimizationSettings(evaluatedMode);
                        bool useCachedTerminalReport = optimizationMode ==
                                                           LottieOptimizationMode.Off &&
                            string.Equals(
                                optimizationInputHash,
                                currentOptimizationInputHash,
                                StringComparison.Ordinal) &&
                            string.Equals(
                                optimizationReport?.SourceHash,
                                currentOptimizationInputHash,
                                StringComparison.Ordinal) &&
                            string.Equals(
                                optimizationReport?.OptimizerVersion,
                                LottieOptimizer.OptimizerVersion,
                                StringComparison.Ordinal) &&
                            string.Equals(
                                optimizationReport?.SettingsHash,
                                LottieOptimizer.ComputeSettingsHash(settings),
                                StringComparison.Ordinal) &&
                            optimizationReport?.Status is
                                LottieOptimizationStatus.VerificationFailed or
                                LottieOptimizationStatus.UnsupportedForOptimization;
                        if (useCachedTerminalReport)
                        {
                            importedOptimizationReport = optimizationReport;
                            optimizationDiagnostic = optimizationReport.Status ==
                                LottieOptimizationStatus.VerificationFailed
                                ? "The last optimization candidate failed verification; Original was imported."
                                : "This source has no currently useful fail-closed optimization; Original was imported.";
                        }
                        else try
                        {
                            bool hasThemes = container.Themes.Count > 0 ||
                                             animation.ThemeIds.Count > 0;
                            LottieOptimizationResult optimization = optimizationMode ==
                                LottieOptimizationMode.Off
                                ? LottieOptimizer.Analyze(runtimeJson, settings, hasThemes)
                                : LottieOptimizer.Optimize(runtimeJson, settings, hasThemes);
                            importedOptimizationReport = optimization.Report;
                            if (optimizationMode != LottieOptimizationMode.Off)
                            {
                                if (HasCurrentOptimizationProof(
                                        currentOptimizationInputHash,
                                        optimization.Report))
                                {
                                    runtimeJson = optimization.JsonUtf8;
                                    importedOptimizationReport = ApplyStoredVerification(
                                        optimization.Report);
                                }
                                else if (!optimization.Changed)
                                {
                                    var noStatistics = default(
                                        LottieVisualVerificationStatistics);
                                    importedOptimizationReport = optimization.Report.WithVerification(
                                        LottieOptimizationStatus.UnsupportedForOptimization,
                                        LottieVerificationStrength.None,
                                        false,
                                        noStatistics,
                                        "No useful deterministic payload or rendering-work reduction was available.");
                                    optimizationDiagnostic =
                                        "Optimization retained Original because no useful change was available.";
                                }
                                else
                                {
                                    var noStatistics = default(
                                        LottieVisualVerificationStatistics);
                                    importedOptimizationReport = optimization.Report.WithVerification(
                                        LottieOptimizationStatus.OptimizationOutdated,
                                        LottieVerificationStrength.None,
                                        false,
                                        noStatistics,
                                        "The source, dependencies, optimizer version, or settings changed; " +
                                        "run optimization again before this candidate can be imported.");
                                    optimizationDiagnostic =
                                        "Optimization proof is outdated; Original was imported.";
                                }
                            }
                        }
                        catch (Exception exception) when (
                            exception is FormatException ||
                            exception is Newtonsoft.Json.JsonException ||
                            exception is ArgumentException ||
                            exception is InvalidOperationException ||
                            exception is OverflowException)
                        {
                            var noStatistics = default(
                                LottieVisualVerificationStatistics);
                            importedOptimizationReport = (optimizationReport ??
                                    LottieOptimizationReport.Original())
                                .WithVerification(
                                    LottieOptimizationStatus.VerificationFailed,
                                    LottieVerificationStrength.None,
                                    false,
                                    noStatistics,
                                    "Optimization failed and Original was retained: " + exception.Message);
                            optimizationDiagnostic =
                                "Optimization failed; Original was imported: " + exception.Message;
                        }
                    }
                    var sourceRoot = JObject.Parse(Encoding.UTF8.GetString(runtimeJson));
                    LottieJsonComposition parsedComposition = LottieJsonComposition.Parse(sourceRoot);
                    LottieThemeBakeResult themeBake = LottieThemeBaker.Bake(
                        animation,
                        sourceRoot,
                        container);
                    var importedBindings = new List<LottieBinding>();
                    PrepareRenderableVariant(
                        animation.Id,
                        string.Empty,
                        themeBake.DefaultRoot,
                        container.Fonts,
                        fontMap,
                        importedBindings,
                        0,
                        ref remainingExpressionSampleWork,
                        out JObject root,
                        out LottieTextBakeResult textBake,
                        out byte[] propertyIr,
                        out string expressionDiagnostic);
                    var capability = LottieCapabilityAnalysis.Analyze(root);
                    var animationName = string.IsNullOrEmpty(parsedComposition.Name)
                        ? animation.Id
                        : parsedComposition.Name;
                    var frames = LottieMeshBaker.Bake(
                        root,
                        out var bakeDiagnostic,
                        out var handledParityFeatures);
                    byte[] morphIr = LottieMorphIrWriter.Write(
                        root,
                        frames,
                        out string morphDiagnostic);
                    capability = LottieCapabilityAnalysis.RouteIntegerFrameBakedAnimation(
                        root,
                        capability,
                        morphIr.Length > 0,
                        out string subframeDiagnostic);
                    var bakedIr = LottieBakedIrWriter.Write(frames, morphIr);
                    LottieTheme[] themes = BakeThemes(
                        animation,
                        sourceRoot,
                        container,
                        themeBake.Variants,
                        importedBindings,
                        propertyIr,
                        container.Fonts,
                        fontMap,
                        ref remainingExpressionSampleWork,
                        out string themeDiagnostic);
                    capability = RouteRuntimeBindingsToNative(
                        capability,
                        importedBindings.Count);
                    var markers = ReadMarkers(parsedComposition);
                    var featureReport = BuildFeatureReport(root, capability);
                    var diagnostic = BuildDiagnostic(
                        capability,
                        bakeDiagnostic,
                        handledParityFeatures);
                    diagnostic = AppendDiagnostic(diagnostic, morphDiagnostic);
                    diagnostic = AppendDiagnostic(diagnostic, subframeDiagnostic);
                    diagnostic = AppendDiagnostic(diagnostic, themeDiagnostic);
                    diagnostic = AppendDiagnostic(diagnostic, expressionDiagnostic);
                    if (importedBindings.Count > 0)
                    {
                        diagnostic = AppendDiagnostic(
                            diagnostic,
                            $"Runtime bindings: Auto routes {importedBindings.Count} imported slot" +
                            $"{(importedBindings.Count == 1 ? string.Empty : "s")} to Native; " +
                            "explicit Managed supports proven render-driven transform/paint channels " +
                            "and bounded runtime-tessellated path paint/geometry channels.");
                    }
                    diagnostic = AppendDiagnostic(
                        diagnostic,
                        BuildTextDiagnostic(textBake.Plan));
                    diagnostic = AppendDiagnostic(diagnostic, optimizationDiagnostic);
                    byte[] importedRuntimeJson = SerializeJson(textBake.RenderRoot);

                    var asset = ScriptableObject.CreateInstance<LottieAsset>();
                    asset.name = animationName;
                    asset.SetImportedData(
                        animation.Id,
                        animationName,
                        parsedComposition.Version,
                        parsedComposition.Width,
                        parsedComposition.Height,
                        (float)parsedComposition.FrameRate,
                        (float)parsedComposition.InFrame,
                        (float)parsedComposition.OutFrame,
                        capability.RenderPath,
                        capability.Features,
                        featureReport,
                        diagnostic,
                        bakedIr,
                        importedRuntimeJson,
                        markers,
                        BuildLayerRoutes(capability),
                        animation.InitialThemeId,
                        themes,
                        importedBindings.ToArray(),
                        propertyIr,
                        textBake.Plan,
                        nativeRenderScale,
                        importedOptimizationReport);

                    imported.Add(animation.Id, asset);
                    importedInOrder.Add(asset);
                }

                for (var machineIndex = 0;
                     machineIndex < container.StateMachines.Count;
                     machineIndex++)
                {
                    LottieContainerStateMachine machine =
                        container.StateMachines[machineIndex];
                    LottieAnimatorController importedController =
                        DotLottieStateMachineImporter.Import(
                            machine,
                            string.Equals(
                                machine.Id,
                                container.InitialStateMachineId,
                                StringComparison.Ordinal),
                            imported,
                            container.Themes);
                    importedControllers.Add(importedController);
                }
            }
            catch (Exception exception) when (
                exception is FormatException ||
                exception is Newtonsoft.Json.JsonException ||
                exception is ArgumentException ||
                exception is InvalidOperationException ||
                exception is InvalidCastException ||
                exception is OverflowException)
            {
                DestroyTransientAssets(importedInOrder, importedControllers);
                ImportInvalidLottie(context, exception.Message);
                return;
            }

            if (!imported.TryGetValue(container.DefaultAnimationId, out var mainAsset))
            {
                DestroyTransientAssets(importedInOrder, importedControllers);
                ImportInvalidLottie(
                    context,
                    $"Container default animation '{container.DefaultAnimationId}' was not imported.");
                return;
            }


            LottieAnimatorController initialController = null;
            for (var index = 0; index < importedControllers.Count; index++)
            {
                if (importedControllers[index].IsManifestInitial)
                {
                    initialController = importedControllers[index];
                    break;
                }
            }
            mainAsset.SetEmbeddedControllers(importedControllers.ToArray(), initialController);

            for (var animationIndex = 0; animationIndex < container.Animations.Count; animationIndex++)
            {
                var animation = container.Animations[animationIndex];
                var asset = importedInOrder[animationIndex];
                context.AddObjectToAsset(AnimationSubassetIdentifier(animation.Id), asset);
                Debug.Log(
                    $"Lottie import '{context.assetPath}' [{animation.Id}]: {asset.FeatureReport}" +
                    (string.IsNullOrEmpty(asset.ImportDiagnostic)
                        ? string.Empty
                        : $" {asset.ImportDiagnostic}"),
                    asset);
            }
            for (var machineIndex = 0; machineIndex < importedControllers.Count; machineIndex++)
            {
                LottieAnimatorController importedController = importedControllers[machineIndex];
                context.AddObjectToAsset(
                    StateMachineSubassetIdentifier(importedController.MachineId),
                    importedController);
                Debug.Log(
                    $"Lottie import '{context.assetPath}' state machine " +
                    $"[{importedController.MachineId}]: imported read-only; " +
                    importedController.ExecutionDiagnostic,
                    importedController);
            }
            context.SetMainObject(mainAsset);
        }

        private static void DestroyTransientAssets(
            List<LottieAsset> assets,
            List<LottieAnimatorController> controllers)
        {
            for (var index = 0; index < controllers.Count; index++)
            {
                if (controllers[index] != null)
                    UnityEngine.Object.DestroyImmediate(controllers[index]);
            }
            for (var index = 0; index < assets.Count; index++)
            {
                if (assets[index] != null)
                    UnityEngine.Object.DestroyImmediate(assets[index]);
            }
        }

        private static string StateMachineSubassetIdentifier(string machineId)
        {
            string hash = ComputeSha256(Encoding.UTF8.GetBytes(machineId ?? string.Empty));
            return "state-machine-" + hash.Substring(0, 32);
        }

        private static string AnimationSubassetIdentifier(string animationId)
        {
            string hash = ComputeSha256(Encoding.UTF8.GetBytes(animationId ?? string.Empty));
            return "animation-" + hash.Substring(0, 32);
        }

        internal string GetFontMapDependencyHash()
        {
            if (fontMap == null)
                return string.Empty;
            string path = AssetDatabase.GetAssetPath(fontMap);
            string assetHash = string.IsNullOrEmpty(path)
                ? string.Empty
                : AssetDatabase.GetAssetDependencyHash(path).ToString();
            string systemFontFingerprint = fontMap.GetSystemFontDependencyFingerprint();
            if (string.IsNullOrEmpty(systemFontFingerprint))
                return assetHash;
            return ComputeSha256(Encoding.UTF8.GetBytes(
                assetHash + "\n" + systemFontFingerprint));
        }

        internal static byte[] ResolveOptimizationInput(
            string extension,
            string assetPath,
            LottieContainerAnimation animation,
            LottieContainerContent container,
            out string[] referencedImagePaths,
            Func<float, string, bool> cancellation = null,
            Action<string> registerDependency = null)
        {
            if (string.Equals(extension, ".json", StringComparison.OrdinalIgnoreCase))
            {
                return LottieNativeJsonResourceResolver.ResolveProjectImages(
                    animation.Id,
                    animation.JsonUtf8,
                    assetPath,
                    out referencedImagePaths,
                    cancellation,
                    registerDependency);
            }

            referencedImagePaths = Array.Empty<string>();
            return container.Images.Count == 0
                ? animation.JsonUtf8
                : LottieNativeJsonResourceResolver.Resolve(
                    animation.Id,
                    animation.JsonUtf8,
                    container,
                    out referencedImagePaths,
                    cancellation);
        }

        internal void PrepareOptimizationVerificationInputs(
            LottieContainerAnimation animation,
            JObject sourceRoot,
            LottieContainerContent container,
            out LottieOptimizationVerificationInput defaultInput,
            out Dictionary<string, LottieOptimizationVerificationInput> themeInputs,
            Func<float, string, bool> cancellation = null)
        {
            // A fresh budget matches a real import only for a single-animation container.
            // Whole-container preparation must thread one budget per prepared side through
            // the ref overload in container order, exactly as OnImportAsset consumes it.
            var remainingExpressionSampleWork = MaximumExpressionSampleWork;
            PrepareOptimizationVerificationInputs(
                animation,
                sourceRoot,
                container,
                ref remainingExpressionSampleWork,
                out defaultInput,
                out themeInputs,
                cancellation);
        }

        internal void PrepareOptimizationVerificationInputs(
            LottieContainerAnimation animation,
            JObject sourceRoot,
            LottieContainerContent container,
            ref int remainingExpressionSampleWork,
            out LottieOptimizationVerificationInput defaultInput,
            out Dictionary<string, LottieOptimizationVerificationInput> themeInputs,
            Func<float, string, bool> cancellation = null)
        {
            if (sourceRoot == null)
                throw new ArgumentNullException(nameof(sourceRoot));
            if (container == null)
                throw new ArgumentNullException(nameof(container));

            ThrowIfOptimizationPreparationCancelled(
                cancellation,
                0f,
                "Resolving themes for visual verification");
            LottieThemeBakeResult themeBake = LottieThemeBaker.Bake(
                animation,
                sourceRoot,
                container);
            ThrowIfOptimizationPreparationCancelled(
                cancellation,
                0.08f,
                "Preparing the default importer render variant");
            int variantCount = checked(themeBake.Variants.Count + 1);
            var ids = new string[variantCount];
            var renderRoots = new JObject[variantCount];
            var managedRoots = new JObject[variantCount];
            var plans = new LottieTextPlan[variantCount];
            var propertySchemas = new byte[variantCount][];
            var bindings = new List<LottieBinding>();

            PrepareRenderableVariant(
                animation.Id,
                string.Empty,
                themeBake.DefaultRoot,
                container.Fonts,
                fontMap,
                bindings,
                0,
                ref remainingExpressionSampleWork,
                out managedRoots[0],
                out LottieTextBakeResult defaultText,
                out propertySchemas[0],
                out _,
                (progress, stage) => cancellation != null && cancellation(
                    0.08f + Mathf.Clamp01(progress) * 0.32f,
                    stage));
            renderRoots[0] = defaultText.RenderRoot;
            plans[0] = defaultText.Plan;

            for (var index = 0; index < themeBake.Variants.Count; index++)
            {
                LottieThemeBakeVariant variant = themeBake.Variants[index];
                int destination = index + 1;
                ids[destination] = variant.Id;
                int firstVariantBinding = bindings.Count;
                float variantStart = 0.4f + 0.5f * index / themeBake.Variants.Count;
                float variantEnd = 0.4f + 0.5f * (index + 1) /
                    themeBake.Variants.Count;
                ThrowIfOptimizationPreparationCancelled(
                    cancellation,
                    variantStart,
                    "Preparing the next themed importer render variant");
                JObject themedRoot = LottieThemeBaker.BakeVariant(
                    animation,
                    sourceRoot,
                    container,
                    variant.Id);
                PrepareRenderableVariant(
                    animation.Id,
                    variant.Id,
                    themedRoot,
                    container.Fonts,
                    fontMap,
                    bindings,
                    firstVariantBinding,
                    ref remainingExpressionSampleWork,
                    out managedRoots[destination],
                    out LottieTextBakeResult textBake,
                    out propertySchemas[destination],
                    out _,
                    (progress, stage) => cancellation != null && cancellation(
                        Mathf.Lerp(variantStart, variantEnd, Mathf.Clamp01(progress)),
                        stage));
                if (!LottiePropertyIr.ArePropertySchemasCompatible(
                        propertySchemas[0],
                        propertySchemas[destination],
                        out string schemaError))
                {
                    throw new FormatException(
                        $"Theme '{variant.Id}' property schema is incompatible: {schemaError}");
                }
                renderRoots[destination] = textBake.RenderRoot;
                plans[destination] = textBake.Plan;
            }

            ThrowIfOptimizationPreparationCancelled(
                cancellation,
                0.92f,
                "Validating importer-prepared binding and text schemas");
            LottieBinding[] preparedBindings = bindings.ToArray();
            defaultInput = CreateOptimizationVerificationInput(
                renderRoots[0],
                managedRoots[0],
                preparedBindings,
                plans[0],
                propertySchemas[0],
                (progress, stage) => cancellation != null && cancellation(
                    0.92f + 0.07f * Mathf.Clamp01(progress) / variantCount,
                    stage));
            themeInputs = new Dictionary<string, LottieOptimizationVerificationInput>(
                themeBake.Variants.Count,
                StringComparer.Ordinal);
            for (var index = 1; index < variantCount; index++)
            {
                themeInputs.Add(
                    ids[index],
                    CreateOptimizationVerificationInput(
                        renderRoots[index],
                        managedRoots[index],
                        preparedBindings,
                        plans[index],
                        propertySchemas[index],
                        (progress, stage) => cancellation != null && cancellation(
                            0.92f + 0.07f *
                            (index + Mathf.Clamp01(progress)) / variantCount,
                            stage)));
            }
            ThrowIfOptimizationPreparationCancelled(
                cancellation,
                1f,
                "Importer render variants are ready for visual verification");
        }

        private LottieOptimizationVerificationInput
            CreateOptimizationVerificationInput(
                JObject renderRoot,
                JObject managedRoot,
                LottieBinding[] bindings,
                LottieTextPlan plan,
                byte[] propertyIr,
                Func<float, string, bool> cancellation)
        {
            return new LottieOptimizationVerificationInput(
                renderRoot,
                managedRoot,
                bindings,
                plan,
                propertyIr,
                ComputeVerificationSchemaFingerprint(bindings, plan, cancellation),
                nativeRenderScale);
        }

        private static string ComputeVerificationSchemaFingerprint(
            IReadOnlyList<LottieBinding> bindings,
            LottieTextPlan plan,
            Func<float, string, bool> cancellation)
        {
            var schema = new StringBuilder("lottie-verification-schema-v1\n");
            schema.Append("bindings=");
            AppendSchemaInt(schema, bindings.Count, '\n');
            for (var index = 0; index < bindings.Count; index++)
            {
                ThrowIfOptimizationPreparationCancelled(
                    cancellation,
                    ProgressBetween(0f, 0.15f, index, bindings.Count),
                    "Fingerprinting prepared runtime bindings");
                LottieBinding binding = bindings[index] ?? throw new FormatException(
                    $"Prepared binding {index} is null.");
                AppendSchemaString(schema, binding.Id);
                AppendSchemaString(schema, binding.PropertyPath);
                AppendSchemaString(schema, binding.SlotId);
                AppendSchemaInt(schema, binding.ExpressionIndex);
                AppendSchemaInt(schema, (int)binding.ValueKind);
                AppendSchemaFloat(schema, binding.NumericFallback.x);
                AppendSchemaFloat(schema, binding.NumericFallback.y);
                AppendSchemaFloat(schema, binding.NumericFallback.z);
                AppendSchemaFloat(schema, binding.NumericFallback.w);
                schema.Append(binding.BooleanFallback ? '1' : '0').Append('|');
                AppendSchemaString(schema, binding.TextFallback);
            }

            if (plan == null)
                throw new FormatException("Prepared text plan is null.");
            schema.Append("text=")
                .Append(plan.IsComplete ? '1' : '0')
                .Append(plan.NativePreparationUnavailable ? '1' : '0')
                .Append(plan.HasRuntimeTemplate ? '1' : '0')
                .Append('\n');
            ReadOnlySpan<LottieTextFontPlan> fonts = plan.Fonts;
            schema.Append("fonts=");
            AppendSchemaInt(schema, fonts.Length, '\n');
            for (var index = 0; index < fonts.Length; index++)
            {
                float fontStart = ProgressBetween(0.15f, 0.45f, index, fonts.Length);
                float fontEnd = ProgressBetween(0.15f, 0.45f, index + 1, fonts.Length);
                ThrowIfOptimizationPreparationCancelled(
                    cancellation,
                    fontStart,
                    "Fingerprinting prepared font payloads");
                LottieTextFontPlan font = fonts[index] ?? throw new FormatException(
                    $"Prepared text font {index} is null.");
                AppendSchemaString(schema, font.Id);
                AppendSchemaString(schema, font.Family);
                AppendSchemaString(schema, font.Style);
                AppendSchemaString(schema, font.SourceReference);
                AppendSchemaInt(schema, (int)font.Source);
                schema.Append(font.IsSubsetted ? '1' : '0')
                    .Append(font.SupportsDynamicText ? '1' : '0').Append('|');
                AppendSchemaInt(schema, font.FaceIndex);
                AppendSchemaString(
                    schema,
                    ComputeSha256Cancelable(
                        font.BytesArray,
                        cancellation,
                        fontStart,
                        fontEnd,
                        $"Hashing prepared font '{font.Id}'"));
            }

            ReadOnlySpan<LottieTextLayerPlan> layers = plan.Layers;
            schema.Append("layers=");
            AppendSchemaInt(schema, layers.Length, '\n');
            for (var layerIndex = 0; layerIndex < layers.Length; layerIndex++)
            {
                float layerProgress = ProgressBetween(
                    0.45f,
                    0.98f,
                    layerIndex,
                    layers.Length);
                ThrowIfOptimizationPreparationCancelled(
                    cancellation,
                    layerProgress,
                    "Fingerprinting prepared text layers");
                LottieTextLayerPlan layer = layers[layerIndex] ?? throw new FormatException(
                    $"Prepared text layer {layerIndex} is null.");
                AppendSchemaInt(schema, layer.CompositionSlot);
                AppendSchemaInt(schema, layer.SourceArraySlot);
                AppendSchemaInt(schema, layer.LayerIndex);
                schema.Append(layer.SupportsDynamicText ? '1' : '0')
                    .Append(layer.RequiresRuntimeGeneration ? '1' : '0').Append('|');
                AppendSchemaString(schema, layer.LayerName);
                AppendSchemaString(schema, layer.DynamicTextKey);
                ReadOnlySpan<LottieTextDocumentKeyframe> documents = layer.Documents;
                schema.Append("documents=");
                AppendSchemaInt(schema, documents.Length);
                for (var documentIndex = 0; documentIndex < documents.Length; documentIndex++)
                {
                    if ((documentIndex & 31) == 0)
                    {
                        ThrowIfOptimizationPreparationCancelled(
                            cancellation,
                            layerProgress,
                            "Fingerprinting prepared text documents");
                    }
                    LottieTextDocumentKeyframe document = documents[documentIndex];
                    AppendSchemaFloat(schema, document.Frame);
                    AppendSchemaString(schema, document.Text);
                    AppendSchemaString(schema, document.FontId);
                    AppendSchemaString(schema, document.ResolvedFontId);
                    AppendSchemaString(schema, document.Language);
                    ReadOnlySpan<LottieTextBakedRun> runs = document.ShapedRuns;
                    schema.Append("runs=");
                    AppendSchemaInt(schema, runs.Length);
                    for (var runIndex = 0; runIndex < runs.Length; runIndex++)
                    {
                        if ((runIndex & 63) == 0)
                        {
                            ThrowIfOptimizationPreparationCancelled(
                                cancellation,
                                layerProgress,
                                "Fingerprinting prepared shaped-text runs");
                        }
                        LottieTextBakedRun run = runs[runIndex];
                        AppendSchemaString(schema, run.FontId);
                        AppendSchemaInt(schema, run.TextOffset);
                        AppendSchemaInt(schema, run.TextLength);
                        AppendSchemaInt(schema, (int)run.Direction);
                        AppendSchemaUInt(schema, run.Iso15924Tag);
                        AppendSchemaInt(schema, run.Glyphs.Length);
                    }
                }

                ReadOnlySpan<LottieTextAnimatorPlan> animators = layer.Animators;
                schema.Append("animators=");
                AppendSchemaInt(schema, animators.Length);
                for (var animatorIndex = 0; animatorIndex < animators.Length; animatorIndex++)
                {
                    LottieTextAnimatorPlan animator = animators[animatorIndex] ??
                        throw new FormatException(
                            $"Prepared text animator {animatorIndex} is null.");
                    AppendSchemaString(schema, animator.Name);
                    LottieTextSelectorPlan selector = animator.Selector;
                    if (selector == null)
                    {
                        schema.Append("selector=null|");
                    }
                    else
                    {
                        schema.Append("selector=");
                        AppendSchemaInt(schema, (int)selector.Units, ',');
                        AppendSchemaInt(schema, (int)selector.BasedOn, ',');
                        AppendSchemaInt(schema, (int)selector.Shape, ',');
                        schema.Append(selector.RandomizeOrder ? '1' : '0').Append('|');
                    }
                    AppendTrackSchema(schema, animator.Position);
                    AppendTrackSchema(schema, animator.Scale);
                    AppendTrackSchema(schema, animator.Rotation);
                    AppendTrackSchema(schema, animator.Opacity);
                    AppendTrackSchema(schema, animator.FillColor);
                    AppendTrackSchema(schema, animator.StrokeColor);
                    AppendTrackSchema(schema, animator.StrokeWidth);
                    AppendTrackSchema(schema, animator.Tracking);
                }
            }
            return ComputeSha256Cancelable(
                Encoding.UTF8.GetBytes(schema.ToString()),
                cancellation,
                0.98f,
                1f,
                "Hashing the prepared verification schema");
        }

        private static void AppendTrackSchema(StringBuilder schema, LottieTextTrack track)
        {
            if (track == null)
            {
                schema.Append("track=null|");
                return;
            }
            schema.Append("track=");
            AppendSchemaInt(schema, track.Dimensions, ',');
            AppendSchemaInt(schema, track.Keyframes.Length);
        }

        private static void AppendSchemaFloat(StringBuilder schema, float value)
        {
            schema.Append(value.ToString("R", CultureInfo.InvariantCulture)).Append('|');
        }

        private static void AppendSchemaString(StringBuilder schema, string value)
        {
            value ??= string.Empty;
            schema.Append(value.Length.ToString(CultureInfo.InvariantCulture))
                .Append(':').Append(value).Append('|');
        }

        private static void AppendSchemaInt(
            StringBuilder schema,
            int value,
            char terminator = '|')
        {
            schema.Append(value.ToString(CultureInfo.InvariantCulture)).Append(terminator);
        }

        private static void AppendSchemaUInt(StringBuilder schema, uint value)
        {
            schema.Append(value.ToString(CultureInfo.InvariantCulture)).Append('|');
        }

        private static void ImportUnrelatedJson(AssetImportContext context, byte[] sourceBytes)
        {
            var text = new TextAsset(Encoding.UTF8.GetString(sourceBytes))
            {
                name = Path.GetFileNameWithoutExtension(context.assetPath)
            };
            context.AddObjectToAsset("text", text);
            context.SetMainObject(text);
        }

        private static void ImportInvalidLottie(AssetImportContext context, string diagnostic)
        {
            var asset = ScriptableObject.CreateInstance<LottieAsset>();
            asset.name = Path.GetFileNameWithoutExtension(context.assetPath);
            asset.SetImportedData(
                "invalid",
                asset.name,
                string.Empty,
                0,
                0,
                0f,
                0f,
                0f,
                RenderPath.Mesh,
                LottieFeature.None,
                string.Empty,
                diagnostic,
                Array.Empty<byte>(),
                Array.Empty<byte>(),
                Array.Empty<LottieMarker>());
            context.AddObjectToAsset("invalid-lottie", asset);
            context.SetMainObject(asset);
            context.LogImportError(diagnostic);
        }

        private static LottieMarker[] ReadMarkers(LottieJsonComposition composition)
        {
            LottieJsonMarker[] source = composition.Markers;
            if (source.Length == 0)
                return Array.Empty<LottieMarker>();
            double frameRate = composition.FrameRate;
            double inFrame = composition.InFrame;
            var markers = new LottieMarker[source.Length];
            for (var i = 0; i < source.Length; i++)
            {
                LottieJsonMarker marker = source[i];
                string name = marker.Name ?? $"Marker {i + 1}";
                double time = ((marker.TimeFrame ?? inFrame) - inFrame) / frameRate;
                double duration = (marker.DurationFrames ?? 0d) / frameRate;
                markers[i] = new LottieMarker(name, (float)time, (float)duration);
            }
            return markers;
        }

        private static LottieLayerRouteInfo[] BuildLayerRoutes(LottieCapabilityResult capability)
        {
            var routes = capability.LayerRoutes;
            var result = new LottieLayerRouteInfo[routes.Length];
            for (var index = 0; index < routes.Length; index++)
            {
                var route = routes[index];
                result[index] = new LottieLayerRouteInfo(
                    route.CompositionSlot,
                    route.SourceArraySlot,
                    route.LayerName,
                    route.LayerIndex,
                    route.RenderPath,
                    route.Features);
            }
            return result;
        }

        private static LottieTheme[] BakeThemes(
            LottieContainerAnimation animation,
            JObject sourceRoot,
            LottieContainerContent container,
            IReadOnlyList<LottieThemeBakeVariant> variants,
            List<LottieBinding> importedBindings,
            byte[] baselinePropertyIr,
            IReadOnlyList<LottieContainerResource> embeddedFonts,
            LottieFontMapAsset fontMap,
            ref int remainingExpressionSampleWork,
            out string diagnostic)
        {
            if (variants.Count == 0)
            {
                diagnostic = string.Empty;
                return Array.Empty<LottieTheme>();
            }

            var themes = new LottieTheme[variants.Count];
            var diagnostics = new StringBuilder();
            for (var index = 0; index < variants.Count; index++)
            {
                LottieThemeBakeVariant variant = variants[index];
                int firstVariantBinding = importedBindings.Count;
                PrepareRenderableVariant(
                    animation.Id,
                    variant.Id,
                    LottieThemeBaker.BakeVariant(animation, sourceRoot, container, variant.Id),
                    embeddedFonts,
                    fontMap,
                    importedBindings,
                    firstVariantBinding,
                    ref remainingExpressionSampleWork,
                    out JObject managedRoot,
                    out LottieTextBakeResult textBake,
                    out byte[] propertyIr,
                    out string expressionDiagnostic);
                if (!LottiePropertyIr.ArePropertySchemasCompatible(
                        baselinePropertyIr,
                        propertyIr,
                        out string schemaError))
                {
                    throw new FormatException(
                        $"Theme '{variant.Id}' property schema is incompatible: {schemaError}");
                }
                var frames = LottieMeshBaker.Bake(
                    managedRoot,
                    out string bakeDiagnostic,
                    out _);
                byte[] morphIr = LottieMorphIrWriter.Write(
                    managedRoot,
                    frames,
                    out string morphDiagnostic);
                themes[index] = new LottieTheme(
                    variant.Id,
                    LottieBakedIrWriter.Write(frames, morphIr),
                    SerializeJson(textBake.RenderRoot),
                    propertyIr,
                    textBake.Plan);
                string variantDiagnostic = AppendDiagnostic(
                    bakeDiagnostic,
                    expressionDiagnostic);
                variantDiagnostic = AppendDiagnostic(
                    variantDiagnostic,
                    morphDiagnostic);
                variantDiagnostic = AppendDiagnostic(
                    variantDiagnostic,
                    BuildTextDiagnostic(textBake.Plan));
                if (!string.IsNullOrEmpty(variantDiagnostic))
                {
                    if (diagnostics.Length > 0)
                        diagnostics.Append(' ');
                    diagnostics.Append("Theme '").Append(variant.Id).Append("': ")
                        .Append(variantDiagnostic);
                }
            }
            diagnostic = diagnostics.ToString();
            return themes;
        }

        private static void PrepareRenderableVariant(
            string animationId,
            string themeId,
            JObject sourceRoot,
            IReadOnlyList<LottieContainerResource> embeddedFonts,
            LottieFontMapAsset fontMap,
            List<LottieBinding> importedBindings,
            int firstBinding,
            ref int remainingExpressionSampleWork,
            out JObject managedRoot,
            out LottieTextBakeResult textBake,
            out byte[] propertyIr,
            out string expressionDiagnostic,
            Func<float, string, bool> cancellation = null)
        {
            ThrowIfOptimizationPreparationCancelled(
                cancellation,
                0f,
                "Baking expressions and runtime bindings");
            JObject nativeRoot = BakeExpressionsAndBindings(
                animationId,
                sourceRoot,
                importedBindings,
                ref remainingExpressionSampleWork,
                out managedRoot,
                out expressionDiagnostic,
                (progress, stage) => cancellation != null && cancellation(
                    Mathf.Clamp01(progress) * 0.35f,
                    stage));
            ThrowIfOptimizationPreparationCancelled(
                cancellation,
                0.35f,
                "Validating runtime binding ownership");
            RejectUnsupportedRuntimeBindings(
                animationId,
                themeId,
                importedBindings,
                firstBinding);
            ThrowIfOptimizationPreparationCancelled(
                cancellation,
                0.45f,
                "Shaping and preparing imported text and fonts");
            textBake = BakeStaticText(
                animationId,
                themeId,
                nativeRoot,
                embeddedFonts,
                fontMap,
                importedBindings,
                (progress, stage) => cancellation != null && cancellation(
                    0.45f + Mathf.Clamp01(progress) * 0.45f,
                    stage));
            ThrowIfOptimizationPreparationCancelled(
                cancellation,
                0.9f,
                "Encoding the importer property schema");
            propertyIr = LottiePropertyIrWriter.Write(managedRoot);
            if (!LottiePropertyIr.TryReadHeader(propertyIr, out _, out string propertyError))
            {
                string context = string.IsNullOrEmpty(themeId)
                    ? $"Animation '{animationId}'"
                    : $"Theme '{themeId}'";
                throw new FormatException($"{context} property IR is invalid: {propertyError}");
            }
            ThrowIfOptimizationPreparationCancelled(
                cancellation,
                1f,
                "Importer render variant preparation complete");
        }

        private static void ThrowIfOptimizationPreparationCancelled(
            Func<float, string, bool> cancellation,
            float progress,
            string stage)
        {
            if (cancellation != null && cancellation(Mathf.Clamp01(progress), stage))
                throw new OperationCanceledException("Lottie visual-verification preparation was cancelled.");
        }

        private static float ProgressBetween(
            float start,
            float end,
            int completed,
            int total)
        {
            if (total <= 0)
                return end;
            float ratio = Mathf.Clamp01(completed / (float)total);
            return Mathf.Lerp(start, end, ratio);
        }

        private static JObject BakeExpressionsAndBindings(
            string animationId,
            JObject sourceRoot,
            List<LottieBinding> importedBindings,
            ref int remainingExpressionSampleWork,
            out JObject managedRoot,
            out string diagnostic,
            Func<float, string, bool> cancellation = null)
        {
            var metadata = new LottieExpressionCompositionMetadata(
                animationId,
                sourceRoot.Value<double>("fr"),
                sourceRoot.Value<double>("ip"),
                sourceRoot.Value<double>("op"));
            LottieExpressionBakeResult result = LottieExpressionBaker.Bake(
                sourceRoot,
                metadata,
                ref remainingExpressionSampleWork,
                cancellation);
            JObject nativeRoot = result.Composition;
            AddBindings(nativeRoot, result.Bindings, result.Diagnostics, importedBindings);
            managedRoot = LottieThemeBaker.ResolveSlots((JObject)nativeRoot.DeepClone());
            diagnostic = BuildExpressionDiagnostic(result);
            return nativeRoot;
        }

        private static LottieTextBakeResult BakeStaticText(
            string animationId,
            string themeId,
            JObject nativeRoot,
            IReadOnlyList<LottieContainerResource> embeddedFonts,
            LottieFontMapAsset fontMap,
            List<LottieBinding> importedBindings,
            Func<float, string, bool> cancellation = null)
        {
            LottieTextBakeResult result = LottieTextPlanBaker.Bake(
                animationId,
                nativeRoot,
                embeddedFonts,
                fontMap,
                importedBindings,
                cancellation: cancellation);
            string context = string.IsNullOrEmpty(themeId)
                ? $"Animation '{animationId}'"
                : $"Animation '{animationId}' theme '{themeId}'";
            string planDiagnostic = BuildTextDiagnostic(result.Plan);
            if (!result.Plan.IsComplete && !result.Plan.NativePreparationUnavailable)
            {
                throw new FormatException(
                    $"{context} text shaping did not complete. {planDiagnostic}");
            }

            if (result.StaticRewriteFailed)
            {
                throw new FormatException(
                    $"{context} contains static text that could not be converted into safe " +
                    "ThorVG local glyphs. Static values must finish import-time rewriting; " +
                    $"simplify or split the failing text layer and reimport. {planDiagnostic}");
            }
            if (!result.Plan.NativePreparationUnavailable)
                EnsureDynamicTextBindings(result.Plan, importedBindings, context);
            return result;
        }

        private static void RejectUnsupportedRuntimeBindings(
            string animationId,
            string themeId,
            List<LottieBinding> bindings,
            int firstBinding)
        {
            for (var index = firstBinding; index < bindings.Count; index++)
            {
                LottieBinding binding = bindings[index];
                string context = string.IsNullOrEmpty(themeId)
                    ? $"Animation '{animationId}'"
                    : $"Animation '{animationId}' theme '{themeId}'";
                if (binding.ValueKind == LottieBindingValueKind.Json)
                {
                    throw new FormatException(
                        $"{context} contains runtime JSON binding '{binding.Id}' at " +
                        $"'{binding.PropertyPath}', but this package has no validated raw-JSON binding API. " +
                        "Rewrite the expression to return a number, vector, color, or boolean value.");
                }
            }
        }

        private static void EnsureDynamicTextBindings(
            LottieTextPlan plan,
            List<LottieBinding> bindings,
            string context)
        {
            ReadOnlySpan<LottieTextLayerPlan> layers = plan.Layers;
            for (var layerIndex = 0; layerIndex < layers.Length; layerIndex++)
            {
                LottieTextLayerPlan layer = layers[layerIndex];
                if (layer == null || !layer.SupportsDynamicText)
                    continue;
                int bindingIndex = FindBinding(bindings, layer.DynamicTextKey);
                if (bindingIndex >= 0)
                {
                    if (bindings[bindingIndex].ValueKind != LottieBindingValueKind.Text)
                    {
                        throw new FormatException(
                            $"{context} dynamic text key '{layer.DynamicTextKey}' conflicts with " +
                            $"an existing {bindings[bindingIndex].ValueKind} binding. Binding ids " +
                            "must have one stable value kind.");
                    }
                    continue;
                }

                string propertyPath = "$text/" +
                    layer.CompositionSlot.ToString(CultureInfo.InvariantCulture) + "/" +
                    layer.SourceArraySlot.ToString(CultureInfo.InvariantCulture);
                string slotId = "bc_text_" +
                    StableBindingHash(layer.DynamicTextKey).ToString("x16");
                string fallback = layer.Documents.Length == 0
                    ? string.Empty
                    : layer.Documents[0].Text;
                bindings.Add(new LottieBinding(
                    layer.DynamicTextKey,
                    propertyPath,
                    slotId,
                    -1,
                    LottieBindingValueKind.Text,
                    Vector4.zero,
                    false,
                    fallback,
                    "Dynamic text is shaped with HarfBuzz, resolved through the imported font " +
                    "fallback chain, converted to local glyph outlines, and reloaded on assignment."));
            }

            for (var bindingIndex = 0; bindingIndex < bindings.Count; bindingIndex++)
            {
                LottieBinding binding = bindings[bindingIndex];
                if (binding.ValueKind != LottieBindingValueKind.Text)
                    continue;
                var mapped = false;
                for (var layerIndex = 0; layerIndex < layers.Length; layerIndex++)
                {
                    LottieTextLayerPlan layer = layers[layerIndex];
                    if (layer != null && layer.SupportsDynamicText &&
                        string.Equals(layer.DynamicTextKey, binding.Id, StringComparison.Ordinal))
                    {
                        mapped = true;
                        break;
                    }
                }
                if (!mapped)
                {
                    throw new FormatException(
                        $"{context} runtime text binding '{binding.Id}' at " +
                        $"'{binding.PropertyPath}' does not map to a dynamic text layer.");
                }
            }
        }

        internal static LottieCapabilityResult RouteRuntimeBindingsToNative(
            in LottieCapabilityResult capability,
            int bindingCount)
        {
            if (bindingCount <= 0)
                return capability;
            ReadOnlySpan<LottieLayerRoute> sourceRoutes = capability.LayerRoutes;
            var routes = new LottieLayerRoute[sourceRoutes.Length];
            for (var index = 0; index < routes.Length; index++)
            {
                LottieLayerRoute route = sourceRoutes[index];
                routes[index] = new LottieLayerRoute(
                    route.CompositionSlot,
                    route.SourceArraySlot,
                    route.LayerName,
                    route.LayerIndex,
                    RenderPath.Native,
                    route.Features);
            }
            string slotLabel = bindingCount == 1 ? "slot" : "slots";
            string verb = bindingCount == 1 ? "requires" : "require";
            string summary = capability.Features == LottieFeature.None
                ? $"Native: {bindingCount} imported runtime binding {slotLabel} {verb} native slot application."
                : capability.Summary +
                  $" Runtime bindings: {bindingCount} imported {slotLabel} {verb} native slot application.";
            return new LottieCapabilityResult(
                RenderPath.Native,
                capability.Features,
                summary,
                routes);
        }

        private static string BuildTextDiagnostic(LottieTextPlan plan)
        {
            if (plan == null || plan.Diagnostics.Length == 0)
                return string.Empty;
            var result = new StringBuilder("Text:");
            ReadOnlySpan<string> diagnostics = plan.Diagnostics;
            for (var index = 0; index < diagnostics.Length; index++)
                result.Append(' ').Append(diagnostics[index]);
            return result.ToString();
        }

        private static void AddBindings(
            JObject root,
            ReadOnlySpan<LottieExpressionBinding> expressions,
            ReadOnlySpan<LottieExpressionDiagnostic> diagnostics,
            List<LottieBinding> destination)
        {
            if (expressions.Length == 0)
                return;
            for (var index = 0; index < expressions.Length; index++)
            {
                LottieExpressionBinding expression = expressions[index];
                JObject property = ResolveObjectPointer(root, expression.PropertyPath);
                string slotId = property.Value<string>("sid");
                if (string.IsNullOrEmpty(slotId))
                    slotId = "bc_expr_" + StableBindingHash(expression.Id).ToString("x16");

                bool runtimeText = TryGetRuntimeTextFallback(expression, out _);
                if (runtimeText)
                {
                    // Dedicated runtime text replaces the imported document marker directly.
                    // Leaving sid here would let ThorVG's raw slot path bypass shaping.
                    property.Remove("sid");
                }
                else
                {
                    JObject slots = root["slots"] as JObject;
                    if (slots == null)
                    {
                        slots = new JObject();
                        root["slots"] = slots;
                    }
                    var fallbackProperty = (JObject)property.DeepClone();
                    fallbackProperty.Remove("sid");
                    fallbackProperty.Remove("x");
                    slots[slotId] = new JObject { ["p"] = fallbackProperty };
                    property["sid"] = slotId;
                }

                if (ContainsBinding(destination, expression.Id))
                    continue;
                destination.Add(ConvertBinding(
                    expression,
                    slotId,
                    FindExpressionDiagnostic(diagnostics, expression.PropertyPath)));
            }
        }

        private static LottieBinding ConvertBinding(
            in LottieExpressionBinding expression,
            string slotId,
            string diagnostic)
        {
            bool runtimeText = TryGetRuntimeTextFallback(expression, out string runtimeTextFallback);
            LottieBindingValueKind kind = runtimeText
                ? LottieBindingValueKind.Text
                : expression.Fallback.Kind switch
            {
                LottieExpressionValueKind.Number => LottieBindingValueKind.Number,
                LottieExpressionValueKind.Vector2 => LottieBindingValueKind.Vector2,
                LottieExpressionValueKind.Vector3 => LottieBindingValueKind.Vector3,
                LottieExpressionValueKind.Vector4 => LottieBindingValueKind.Vector4,
                LottieExpressionValueKind.Boolean => LottieBindingValueKind.Boolean,
                LottieExpressionValueKind.Text => LottieBindingValueKind.Text,
                _ => LottieBindingValueKind.Json
            };
            ReadOnlySpan<double> components = expression.Fallback.Components;
            var numeric = new Vector4(
                components.Length > 0 ? (float)components[0] : 0f,
                components.Length > 1 ? (float)components[1] : 0f,
                components.Length > 2 ? (float)components[2] : 0f,
                components.Length > 3 ? (float)components[3] : 0f);
            string text = kind switch
            {
                LottieBindingValueKind.Text => runtimeTextFallback,
                LottieBindingValueKind.Json => expression.Fallback.Json,
                _ => string.Empty
            };
            return new LottieBinding(
                expression.Id,
                expression.PropertyPath,
                slotId,
                expression.ExpressionIndex,
                kind,
                numeric,
                expression.Fallback.Boolean,
                text,
                diagnostic);
        }

        private static bool TryGetRuntimeTextFallback(
            in LottieExpressionBinding expression,
            out string text)
        {
            text = string.Empty;
            string path = expression.PropertyPath;
            int document = string.IsNullOrEmpty(path)
                ? -1
                : path.LastIndexOf("/t/d", StringComparison.Ordinal);
            if (document < 0 || document + 4 != path.Length)
                return false;
            if (expression.Fallback.Kind == LottieExpressionValueKind.Text)
            {
                text = expression.Fallback.Text ?? string.Empty;
                return true;
            }
            if (expression.Fallback.Kind != LottieExpressionValueKind.Json ||
                string.IsNullOrEmpty(expression.Fallback.Json))
            {
                return false;
            }
            try
            {
                return TryReadDocumentText(
                    JToken.Parse(expression.Fallback.Json),
                    out text);
            }
            catch (Newtonsoft.Json.JsonException)
            {
                return false;
            }
        }

        private static bool TryReadDocumentText(JToken token, out string text)
        {
            text = string.Empty;
            if (token?.Type == JTokenType.String)
            {
                text = token.Value<string>() ?? string.Empty;
                return true;
            }
            if (token is JObject item)
            {
                if (item["t"]?.Type == JTokenType.String)
                {
                    text = item.Value<string>("t") ?? string.Empty;
                    return true;
                }
                return TryReadDocumentText(item["s"] ?? item["k"], out text);
            }
            if (token is JArray array && array.Count != 0)
                return TryReadDocumentText(array[0], out text);
            return false;
        }

        private static JObject ResolveObjectPointer(JObject root, string pointer)
        {
            if (string.IsNullOrEmpty(pointer) || pointer[0] != '$')
                throw new FormatException($"Expression binding path '{pointer}' is not canonical.");
            JToken current = root;
            var offset = 1;
            while (offset < pointer.Length)
            {
                if (pointer[offset] != '/')
                    throw new FormatException($"Expression binding path '{pointer}' is malformed.");
                offset++;
                int end = pointer.IndexOf('/', offset);
                if (end < 0)
                    end = pointer.Length;
                string segment = pointer.Substring(offset, end - offset)
                    .Replace("~1", "/")
                    .Replace("~0", "~");
                if (current is JObject item)
                {
                    current = item[segment];
                }
                else if (current is JArray array &&
                         int.TryParse(segment, out int arrayIndex) &&
                         (uint)arrayIndex < (uint)array.Count)
                {
                    current = array[arrayIndex];
                }
                else
                {
                    current = null;
                }
                if (current == null)
                    throw new FormatException($"Expression binding path '{pointer}' does not resolve.");
                offset = end;
            }
            return current as JObject ?? throw new FormatException(
                $"Expression binding path '{pointer}' does not identify a property object.");
        }

        private static bool ContainsBinding(List<LottieBinding> bindings, string id)
        {
            return FindBinding(bindings, id) >= 0;
        }

        private static int FindBinding(List<LottieBinding> bindings, string id)
        {
            for (var index = 0; index < bindings.Count; index++)
            {
                if (string.Equals(bindings[index].Id, id, StringComparison.Ordinal))
                    return index;
            }
            return -1;
        }

        private static string FindExpressionDiagnostic(
            ReadOnlySpan<LottieExpressionDiagnostic> diagnostics,
            string path)
        {
            for (var index = 0; index < diagnostics.Length; index++)
            {
                if (string.Equals(diagnostics[index].PropertyPath, path, StringComparison.Ordinal))
                    return diagnostics[index].Message;
            }
            return "Expression requires a runtime binding; the imported fallback remains active until assigned.";
        }

        private static string BuildExpressionDiagnostic(in LottieExpressionBakeResult result)
        {
            if (result.Diagnostics.Length == 0)
                return string.Empty;
            var message = new StringBuilder()
                .Append("Expressions: baked ").Append(result.BakedCount)
                .Append(", bindings ").Append(result.BindingCount).Append('.');
            for (var index = 0; index < result.Diagnostics.Length; index++)
            {
                LottieExpressionDiagnostic item = result.Diagnostics[index];
                if (item.Code == LottieExpressionDiagnosticCode.Baked)
                    continue;
                message.Append(" [").Append(item.PropertyPath).Append(": ")
                    .Append(item.Message).Append(']');
            }
            return message.ToString();
        }

        private static ulong StableBindingHash(string value)
        {
            const ulong offset = 14695981039346656037ul;
            const ulong prime = 1099511628211ul;
            ulong hash = offset;
            for (var index = 0; index < value.Length; index++)
            {
                char character = value[index];
                hash = (hash ^ (byte)character) * prime;
                hash = (hash ^ (byte)(character >> 8)) * prime;
            }
            return hash;
        }

        private static byte[] SerializeJson(JObject root)
        {
            return Encoding.UTF8.GetBytes(root.ToString(Newtonsoft.Json.Formatting.None));
        }

        internal static string ComputeOptimizationInputHash(
            byte[] sourceBytes,
            IReadOnlyList<byte[]> resolvedAnimationJson,
            string fontMapDependencyHash,
            Func<float, string, bool> cancellation = null)
        {
            if (sourceBytes == null)
                throw new ArgumentNullException(nameof(sourceBytes));
            if (resolvedAnimationJson == null)
                throw new ArgumentNullException(nameof(resolvedAnimationJson));

            byte[] fontMapBytes = Encoding.UTF8.GetBytes(fontMapDependencyHash ?? string.Empty);
            long totalBytes = checked(
                sourceBytes.LongLength + fontMapBytes.LongLength +
                8L * (resolvedAnimationJson.Count + 2));
            for (var index = 0; index < resolvedAnimationJson.Count; index++)
            {
                totalBytes = checked(
                    totalBytes +
                    (resolvedAnimationJson[index] ?? Array.Empty<byte>()).LongLength);
            }

            using (var algorithm = SHA256.Create())
            {
                using (var hashStream = new CryptoStream(
                           Stream.Null,
                           algorithm,
                           CryptoStreamMode.Write))
                {
                    long processedBytes = 0L;
                    WriteHashSegment(
                        hashStream,
                        sourceBytes,
                        cancellation,
                        ref processedBytes,
                        totalBytes);
                    for (var index = 0; index < resolvedAnimationJson.Count; index++)
                    {
                        WriteHashSegment(
                            hashStream,
                            resolvedAnimationJson[index] ?? Array.Empty<byte>(),
                            cancellation,
                            ref processedBytes,
                            totalBytes);
                    }
                    WriteHashSegment(
                        hashStream,
                        fontMapBytes,
                        cancellation,
                        ref processedBytes,
                        totalBytes);
                    hashStream.FlushFinalBlock();
                    ThrowIfOptimizationPreparationCancelled(
                        cancellation,
                        1f,
                        "Finalizing the optimization input hash");
                }
                return ToLowerHex(algorithm.Hash);
            }
        }

        internal static string ComputeSha256(byte[] bytes)
        {
            if (bytes == null)
                throw new ArgumentNullException(nameof(bytes));
            using (var algorithm = SHA256.Create())
                return ToLowerHex(algorithm.ComputeHash(bytes));
        }

        private static string ComputeSha256Cancelable(
            byte[] bytes,
            Func<float, string, bool> cancellation,
            float progressStart,
            float progressEnd,
            string stage)
        {
            if (bytes == null)
                throw new ArgumentNullException(nameof(bytes));
            using (var algorithm = SHA256.Create())
            {
                const int chunkBytes = 64 * 1024;
                var offset = 0;
                while (offset < bytes.Length)
                {
                    ThrowIfOptimizationPreparationCancelled(
                        cancellation,
                        Mathf.Lerp(
                            progressStart,
                            progressEnd,
                            offset / (float)bytes.Length),
                        stage);
                    int count = Math.Min(chunkBytes, bytes.Length - offset);
                    algorithm.TransformBlock(bytes, offset, count, bytes, offset);
                    offset += count;
                }
                algorithm.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                ThrowIfOptimizationPreparationCancelled(cancellation, progressEnd, stage);
                return ToLowerHex(algorithm.Hash);
            }
        }

        private static string ComputeFileSha256(
            string path,
            Func<float, string, bool> cancellation,
            float progressStart,
            float progressEnd,
            string stage)
        {
            using (var input = new FileStream(
                       path,
                       FileMode.Open,
                       FileAccess.Read,
                       FileShare.ReadWrite | FileShare.Delete))
            using (var algorithm = SHA256.Create())
            {
                var buffer = new byte[64 * 1024];
                long expectedLength = input.Length;
                long processed = 0L;
                while (true)
                {
                    ThrowIfOptimizationPreparationCancelled(
                        cancellation,
                        expectedLength <= 0L
                            ? progressEnd
                            : Mathf.Lerp(
                                progressStart,
                                progressEnd,
                                Mathf.Clamp01(processed / (float)expectedLength)),
                        stage);
                    int read = input.Read(buffer, 0, buffer.Length);
                    if (read == 0)
                        break;
                    algorithm.TransformBlock(buffer, 0, read, buffer, 0);
                    processed += read;
                }
                algorithm.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                ThrowIfOptimizationPreparationCancelled(cancellation, progressEnd, stage);
                return ToLowerHex(algorithm.Hash);
            }
        }

        private static void WriteHashSegment(
            Stream output,
            byte[] bytes,
            Func<float, string, bool> cancellation,
            ref long processedBytes,
            long totalBytes)
        {
            ulong length = (ulong)bytes.LongLength;
            var prefix = new byte[8];
            for (var index = 0; index < prefix.Length; index++)
                prefix[prefix.Length - 1 - index] = (byte)(length >> (index * 8));
            output.Write(prefix, 0, prefix.Length);
            processedBytes += prefix.Length;
            const int chunkBytes = 64 * 1024;
            var offset = 0;
            while (offset < bytes.Length)
            {
                ThrowIfOptimizationPreparationCancelled(
                    cancellation,
                    totalBytes <= 0L
                        ? 1f
                        : Mathf.Clamp01(processedBytes / (float)totalBytes),
                    "Hashing source and resolved animation payloads");
                int count = Math.Min(chunkBytes, bytes.Length - offset);
                output.Write(bytes, offset, count);
                offset += count;
                processedBytes += count;
            }
        }

        private static string ToLowerHex(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0)
                return string.Empty;
            var characters = new char[bytes.Length * 2];
            const string digits = "0123456789abcdef";
            for (var index = 0; index < bytes.Length; index++)
            {
                characters[index * 2] = digits[bytes[index] >> 4];
                characters[index * 2 + 1] = digits[bytes[index] & 0x0f];
            }
            return new string(characters);
        }

        private static string AppendDiagnostic(string first, string second)
        {
            if (string.IsNullOrEmpty(first))
                return second ?? string.Empty;
            if (string.IsNullOrEmpty(second))
                return first;
            return first + " " + second;
        }

        private static string BuildFeatureReport(JObject root, LottieCapabilityResult capability)
        {
            var frameRate = root.Value<float>("fr");
            var duration = (root.Value<float>("op") - root.Value<float>("ip")) / frameRate;
            var layers = root["layers"] as JArray;
            var shapeItems = CountShapeItems(layers);
            return $"{root.Value<int>("w")}x{root.Value<int>("h")}, " +
                   $"{frameRate:0.###} fps, {duration:0.###} s, " +
                   $"{layers?.Count ?? 0} layers, {shapeItems} shape items. {capability.Summary}";
        }

        private static int CountShapeItems(JToken token)
        {
            if (token == null)
                return 0;
            var count = 0;
            if (token is JObject item)
            {
                if (item["ty"]?.Type == JTokenType.String)
                    count++;
                foreach (var property in item.Properties())
                    count += CountShapeItems(property.Value);
                return count;
            }
            if (token is JArray array)
            {
                for (var i = 0; i < array.Count; i++)
                    count += CountShapeItems(array[i]);
            }
            return count;
        }

        private static string BuildDiagnostic(
            LottieCapabilityResult capability,
            string bakeDiagnostic,
            LottieFeature handledParityFeatures)
        {
            LottieFeature skippedFeatures = capability.Features & ~handledParityFeatures &
                                            ~LottieFeature.IntegerFrameBakedAnimation;
            var skipped = skippedFeatures == LottieFeature.None
                ? string.Empty
                : $"Managed fallback skips parity compositing for: {skippedFeatures}.";
            if (string.IsNullOrEmpty(bakeDiagnostic))
                return skipped;
            if (string.IsNullOrEmpty(skipped))
                return bakeDiagnostic;
            return skipped + " " + bakeDiagnostic;
        }
    }

    internal sealed class LottieJsonImporterSelector : AssetPostprocessor
    {
        internal const string ExistingJsonScanSessionKey =
            "BabyCheese.Lottie.JsonImporterSelector.ExistingJsonScan.17";
        internal const int ExistingJsonScanBatchSize = 16;
        private const double ExistingJsonScanTimeSliceSeconds = 0.005d;
        private static string[] existingJsonGuids;
        private static int existingJsonIndex;

        [InitializeOnLoadMethod]
        internal static void ScheduleExistingJsonScan()
        {
            if (SessionState.GetBool(ExistingJsonScanSessionKey, false))
                return;
            EditorApplication.update -= ScanExistingJsonAssets;
            EditorApplication.update += ScanExistingJsonAssets;
        }

        private static void ScanExistingJsonAssets()
        {
            if (SessionState.GetBool(ExistingJsonScanSessionKey, false))
            {
                EditorApplication.update -= ScanExistingJsonAssets;
                return;
            }
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
                return;

            if (existingJsonGuids == null)
            {
                BeginExistingJsonScan(
                    AssetDatabase.FindAssets("t:TextAsset", new[] { "Assets" }));
                return;
            }

            ProcessExistingJsonScanBatch(
                EditorApplication.timeSinceStartup + ExistingJsonScanTimeSliceSeconds);
        }

        internal static void BeginExistingJsonScan(string[] textAssetGuids)
        {
            existingJsonGuids = textAssetGuids ?? Array.Empty<string>();
            existingJsonIndex = 0;
        }

        internal static int ProcessExistingJsonScanBatch(double deadline)
        {
            if (existingJsonGuids == null)
                return 0;

            int startIndex = existingJsonIndex;
            int endIndex = Math.Min(
                existingJsonGuids.Length,
                startIndex + ExistingJsonScanBatchSize);
            while (existingJsonIndex < endIndex)
            {
                string guid = existingJsonGuids[existingJsonIndex++];
                UpdateImporterOverride(AssetDatabase.GUIDToAssetPath(guid));
                if (existingJsonIndex < endIndex &&
                    EditorApplication.timeSinceStartup >= deadline)
                {
                    break;
                }
            }

            int processed = existingJsonIndex - startIndex;
            if (existingJsonIndex >= existingJsonGuids.Length)
                CompleteExistingJsonScan();
            return processed;
        }

        private static void CompleteExistingJsonScan()
        {
            existingJsonGuids = null;
            existingJsonIndex = 0;
            SessionState.SetBool(ExistingJsonScanSessionKey, true);
            EditorApplication.update -= ScanExistingJsonAssets;
        }

        private static void OnPostprocessAllAssets(
            string[] importedAssets,
            string[] deletedAssets,
            string[] movedAssets,
            string[] movedFromAssetPaths)
        {
            UpdateImporterOverrides(importedAssets);
            UpdateImporterOverrides(movedAssets);
        }

        private static void UpdateImporterOverrides(string[] assetPaths)
        {
            for (var i = 0; i < assetPaths.Length; i++)
            {
                UpdateImporterOverride(assetPaths[i]);
            }
        }

        private static void UpdateImporterOverride(string assetPath)
        {
            if (!string.Equals(Path.GetExtension(assetPath), ".json", StringComparison.OrdinalIgnoreCase))
                return;
            // Same scope as the startup scan; package content can be immutable.
            if (!assetPath.StartsWith("Assets/", StringComparison.Ordinal))
                return;

            var usesLottieImporter = AssetDatabase.GetImporterOverride(assetPath) == typeof(LottieImporter);
            bool isLottie;
            try
            {
                byte[] sourceBytes = LottieContainer.ReadSourceFile(assetPath);
                isLottie = LottieContainer.LooksLikeLottieJson(sourceBytes);
            }
            catch (Exception exception) when (
                exception is FormatException ||
                exception is IOException || exception is UnauthorizedAccessException)
            {
                Debug.LogWarning($"Could not inspect JSON asset '{assetPath}' for Lottie content: {exception.Message}");
                return;
            }

            if (isLottie == usesLottieImporter)
                return;
            if (isLottie)
            {
                AssetDatabase.SetImporterOverride<LottieImporter>(assetPath);
                // Unity can retain the previous TextScriptImporter metadata after
                // changing the override, causing a version warning on every import.
                AssetImporter importer = AssetImporter.GetAtPath(assetPath);
                EditorUtility.SetDirty(importer);
                AssetDatabase.WriteImportSettingsIfDirty(assetPath);
            }
            else
                AssetDatabase.ClearImporterOverride(assetPath);
        }
    }
}
