using System;
using System.Collections.Generic;
using UnityEngine;

namespace BabyCheese.Lottie
{
    public enum LottieOptimizationMode
    {
        Off = 0,
        Safe = 1,
        Performance = 2
    }

    public enum LottieOptimizationStatus
    {
        Original = 0,
        AnalysisAvailable = 1,
        Optimized = 2,
        OptimizationOutdated = 3,
        VerificationFailed = 4,
        UnsupportedForOptimization = 5
    }

    public enum LottieVerificationMode
    {
        Quick = 0,
        Full = 1
    }

    public enum LottieVerificationStrength
    {
        None = 0,
        SemanticOnly = 1,
        SampledNative = 2,
        FullNative = 3,
        SampledManagedAndNative = 4,
        FullManagedAndNative = 5
    }

    [Serializable]
    public struct LottieOptimizationMetrics
    {
        [SerializeField] private int animations;
        [SerializeField] private int layers;
        [SerializeField] private int assets;
        [SerializeField] private int keyframes;
        [SerializeField] private int pathVertices;
        [SerializeField] private int pathSegments;
        [SerializeField] private int images;
        [SerializeField] private int masksAndMattes;
        [SerializeField] private int effects;
        [SerializeField] private int precompositions;

        public readonly int Animations => animations;
        public readonly int Layers => layers;
        public readonly int Assets => assets;
        public readonly int Keyframes => keyframes;
        public readonly int PathVertices => pathVertices;
        public readonly int PathSegments => pathSegments;
        public readonly int Images => images;
        public readonly int MasksAndMattes => masksAndMattes;
        public readonly int Effects => effects;
        public readonly int Precompositions => precompositions;

        internal LottieOptimizationMetrics(
            int animations,
            int layers,
            int assets,
            int keyframes,
            int pathVertices,
            int pathSegments,
            int images,
            int masksAndMattes,
            int effects,
            int precompositions)
        {
            this.animations = animations;
            this.layers = layers;
            this.assets = assets;
            this.keyframes = keyframes;
            this.pathVertices = pathVertices;
            this.pathSegments = pathSegments;
            this.images = images;
            this.masksAndMattes = masksAndMattes;
            this.effects = effects;
            this.precompositions = precompositions;
        }
    }

    [Serializable]
    public struct LottieVisualVerificationStatistics
    {
        [SerializeField] private float maximumPerChannelError;
        [SerializeField] private long changedPixelCount;
        [SerializeField] private long comparedPixelCount;
        [SerializeField] private float changedPixelPercentage;
        [SerializeField] private float meanAbsoluteError;
        [SerializeField] private float maximumChangedPixelPercentage;
        [SerializeField] private float maximumMeanAbsoluteError;
        [SerializeField] private int worstFrame;
        [SerializeField] private int verifiedFrameCount;
        [SerializeField] private int totalFrameCount;
        [SerializeField] private float worstTimeSeconds;
        [SerializeField] private int width;
        [SerializeField] private int height;
        [SerializeField] private bool exactMatch;
        [SerializeField] private bool comparedTransparentRgb;

        /// <summary>Maximum straight-RGBA channel error, normalized to the range zero through one.</summary>
        public readonly float MaximumPerChannelError => maximumPerChannelError;
        public readonly long ChangedPixelCount => changedPixelCount;
        public readonly long ComparedPixelCount => comparedPixelCount;
        public readonly float ChangedPixelPercentage => changedPixelPercentage;
        /// <summary>Mean absolute straight-RGBA channel error, normalized to zero through one.</summary>
        public readonly float MeanAbsoluteError => meanAbsoluteError;
        /// <summary>Largest changed-pixel percentage in any verified frame/backend/theme capture.</summary>
        public readonly float MaximumChangedPixelPercentage => maximumChangedPixelPercentage;
        /// <summary>Largest mean absolute channel error in any verified frame/backend/theme capture.</summary>
        public readonly float MaximumMeanAbsoluteError => maximumMeanAbsoluteError;
        public readonly int WorstFrame => worstFrame;
        public readonly int VerifiedFrameCount => verifiedFrameCount;
        public readonly int TotalFrameCount => totalFrameCount;
        public readonly float WorstTimeSeconds => worstTimeSeconds;
        public readonly int Width => width;
        public readonly int Height => height;
        public readonly bool ExactMatch => exactMatch;
        public readonly bool ComparedTransparentRgb => comparedTransparentRgb;

        internal LottieVisualVerificationStatistics(
            float maximumPerChannelError,
            long changedPixelCount,
            long comparedPixelCount,
            float changedPixelPercentage,
            float meanAbsoluteError,
            int worstFrame,
            int verifiedFrameCount)
            : this(
                maximumPerChannelError,
                changedPixelCount,
                comparedPixelCount,
                changedPixelPercentage,
                meanAbsoluteError,
                worstFrame,
                verifiedFrameCount,
                verifiedFrameCount,
                0f,
                0,
                0,
                maximumPerChannelError == 0f && changedPixelCount == 0,
                true)
        {
        }

        internal LottieVisualVerificationStatistics(
            float maximumPerChannelError,
            long changedPixelCount,
            long comparedPixelCount,
            float changedPixelPercentage,
            float meanAbsoluteError,
            int worstFrame,
            int verifiedFrameCount,
            int totalFrameCount,
            float worstTimeSeconds,
            int width,
            int height,
            bool exactMatch,
            bool comparedTransparentRgb,
            float maximumChangedPixelPercentage = -1f,
            float maximumMeanAbsoluteError = -1f)
        {
            this.maximumPerChannelError = maximumPerChannelError;
            this.changedPixelCount = changedPixelCount;
            this.comparedPixelCount = comparedPixelCount;
            this.changedPixelPercentage = changedPixelPercentage;
            this.meanAbsoluteError = meanAbsoluteError;
            this.maximumChangedPixelPercentage = maximumChangedPixelPercentage < 0f
                ? changedPixelPercentage
                : maximumChangedPixelPercentage;
            this.maximumMeanAbsoluteError = maximumMeanAbsoluteError < 0f
                ? meanAbsoluteError
                : maximumMeanAbsoluteError;
            this.worstFrame = worstFrame;
            this.verifiedFrameCount = verifiedFrameCount;
            this.totalFrameCount = totalFrameCount;
            this.worstTimeSeconds = worstTimeSeconds;
            this.width = width;
            this.height = height;
            this.exactMatch = exactMatch;
            this.comparedTransparentRgb = comparedTransparentRgb;
        }
    }

    /// <summary>Small persisted evidence describing an offline import optimization.</summary>
    [Serializable]
    public sealed class LottieOptimizationReport
    {
        [SerializeField] private string sourceHash = string.Empty;
        [SerializeField] private string settingsHash = string.Empty;
        [SerializeField] private string optimizerVersion = string.Empty;
        [SerializeField] private LottieOptimizationMode mode;
        [SerializeField] private LottieOptimizationStatus status;
        [SerializeField] private LottieVerificationMode verificationMode;
        [SerializeField] private LottieVerificationStrength verificationStrength;
        [SerializeField] private bool verificationPassed;
        [SerializeField] private LottieOptimizationMetrics beforeMetrics;
        [SerializeField] private LottieOptimizationMetrics afterMetrics;
        [SerializeField] private int originalByteSize;
        [SerializeField] private int optimizedByteSize;
        [SerializeField] private string[] appliedOptimizations = Array.Empty<string>();
        [SerializeField] private string[] skippedOptimizations = Array.Empty<string>();
        [SerializeField] private string[] warnings = Array.Empty<string>();
        [SerializeField] private LottieVisualVerificationStatistics visualStatistics;
        [SerializeField] private float allowedMaximumPerChannelError;
        [SerializeField] private float allowedChangedPixelPercentage;
        [SerializeField] private float allowedMeanAbsoluteError;

        public string SourceHash => sourceHash ?? string.Empty;
        public string SettingsHash => settingsHash ?? string.Empty;
        public string OptimizerVersion => optimizerVersion ?? string.Empty;
        public LottieOptimizationMode Mode => mode;
        public LottieOptimizationStatus Status => status;
        public LottieVerificationMode VerificationMode => verificationMode;
        public LottieVerificationStrength VerificationStrength => verificationStrength;
        public bool VerificationPassed => verificationPassed;
        public LottieOptimizationMetrics BeforeMetrics => beforeMetrics;
        public LottieOptimizationMetrics AfterMetrics => afterMetrics;
        public int OriginalByteSize => originalByteSize;
        public int OptimizedByteSize => optimizedByteSize;
        public IReadOnlyList<string> AppliedOptimizations =>
            appliedOptimizations ?? Array.Empty<string>();
        public IReadOnlyList<string> SkippedOptimizations =>
            skippedOptimizations ?? Array.Empty<string>();
        public IReadOnlyList<string> Warnings => warnings ?? Array.Empty<string>();
        public LottieVisualVerificationStatistics VisualStatistics => visualStatistics;
        /// <summary>Maximum accepted straight-RGBA channel error, normalized to zero through one.</summary>
        public float AllowedMaximumPerChannelError => allowedMaximumPerChannelError;
        public float AllowedChangedPixelPercentage => allowedChangedPixelPercentage;
        /// <summary>Maximum accepted mean absolute straight-RGBA channel error.</summary>
        public float AllowedMeanAbsoluteError => allowedMeanAbsoluteError;

        internal LottieOptimizationReport(
            string sourceHash,
            string settingsHash,
            string optimizerVersion,
            LottieOptimizationMode mode,
            LottieOptimizationStatus status,
            LottieVerificationMode verificationMode,
            LottieVerificationStrength verificationStrength,
            bool verificationPassed,
            in LottieOptimizationMetrics beforeMetrics,
            in LottieOptimizationMetrics afterMetrics,
            int originalByteSize,
            int optimizedByteSize,
            string[] appliedOptimizations,
            string[] skippedOptimizations,
            string[] warnings,
            in LottieVisualVerificationStatistics visualStatistics,
            float allowedMaximumPerChannelError = 0f,
            float allowedChangedPixelPercentage = 0f,
            float allowedMeanAbsoluteError = 0f)
        {
            this.sourceHash = sourceHash ?? string.Empty;
            this.settingsHash = settingsHash ?? string.Empty;
            this.optimizerVersion = optimizerVersion ?? string.Empty;
            this.mode = mode;
            this.status = status;
            this.verificationMode = verificationMode;
            this.verificationStrength = verificationStrength;
            this.verificationPassed = verificationPassed;
            this.beforeMetrics = beforeMetrics;
            this.afterMetrics = afterMetrics;
            this.originalByteSize = Math.Max(0, originalByteSize);
            this.optimizedByteSize = Math.Max(0, optimizedByteSize);
            this.appliedOptimizations = CopyOrEmpty(appliedOptimizations);
            this.skippedOptimizations = CopyOrEmpty(skippedOptimizations);
            this.warnings = CopyOrEmpty(warnings);
            this.visualStatistics = visualStatistics;
            this.allowedMaximumPerChannelError = ClampFinite(
                allowedMaximumPerChannelError,
                0f,
                1f);
            this.allowedChangedPixelPercentage = ClampFinite(
                allowedChangedPixelPercentage,
                0f,
                100f);
            this.allowedMeanAbsoluteError = ClampFinite(
                allowedMeanAbsoluteError,
                0f,
                1f);
        }

        internal static LottieOptimizationReport Original()
        {
            var metrics = default(LottieOptimizationMetrics);
            return Original(string.Empty, string.Empty, string.Empty, LottieVerificationMode.Quick, metrics, 0);
        }

        internal static LottieOptimizationReport Original(
            string sourceHash,
            string settingsHash,
            string optimizerVersion,
            LottieVerificationMode verificationMode,
            in LottieOptimizationMetrics metrics,
            int originalByteSize)
        {
            var statistics = default(LottieVisualVerificationStatistics);
            return new LottieOptimizationReport(
                sourceHash,
                settingsHash,
                optimizerVersion,
                LottieOptimizationMode.Off,
                LottieOptimizationStatus.Original,
                verificationMode,
                LottieVerificationStrength.None,
                false,
                metrics,
                metrics,
                originalByteSize,
                originalByteSize,
                Array.Empty<string>(),
                Array.Empty<string>(),
                Array.Empty<string>(),
                statistics);
        }

        internal LottieOptimizationReport WithVerification(
            LottieOptimizationStatus verifiedStatus,
            LottieVerificationStrength strength,
            bool passed,
            in LottieVisualVerificationStatistics statistics,
            string warning = null,
            float? allowedMaximumPerChannelError = null,
            float? allowedChangedPixelPercentage = null,
            float? allowedMeanAbsoluteError = null)
        {
            string[] nextWarnings = warnings ?? Array.Empty<string>();
            if (!string.IsNullOrWhiteSpace(warning))
            {
                var append = true;
                for (var index = 0; index < nextWarnings.Length; index++)
                    append &= !string.Equals(nextWarnings[index], warning, StringComparison.Ordinal);
                if (append)
                {
                    var expanded = new string[nextWarnings.Length + 1];
                    Array.Copy(nextWarnings, expanded, nextWarnings.Length);
                    expanded[nextWarnings.Length] = warning;
                    nextWarnings = expanded;
                }
            }

            return new LottieOptimizationReport(
                sourceHash,
                settingsHash,
                optimizerVersion,
                mode,
                verifiedStatus,
                verificationMode,
                strength,
                passed,
                beforeMetrics,
                afterMetrics,
                originalByteSize,
                optimizedByteSize,
                appliedOptimizations,
                skippedOptimizations,
                nextWarnings,
                statistics,
                allowedMaximumPerChannelError ?? this.allowedMaximumPerChannelError,
                allowedChangedPixelPercentage ?? this.allowedChangedPixelPercentage,
                allowedMeanAbsoluteError ?? this.allowedMeanAbsoluteError);
        }

        private static float ClampFinite(float value, float minimum, float maximum)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                return minimum;
            return Mathf.Clamp(value, minimum, maximum);
        }

        private static string[] CopyOrEmpty(string[] values)
        {
            if (values == null || values.Length == 0)
                return Array.Empty<string>();
            var copy = new string[values.Length];
            Array.Copy(values, copy, values.Length);
            for (var index = 0; index < copy.Length; index++)
                copy[index] ??= string.Empty;
            return copy;
        }
    }
}
