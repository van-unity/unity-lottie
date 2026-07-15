using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace BabyCheese.Lottie.Editor
{
    /// <summary>
    /// Carries one importer-prepared render variant across the visual-verification boundary.
    /// The native root, managed root, bindings, text plan, and property schema must describe
    /// the same imported variant.
    /// </summary>
    internal sealed class LottieOptimizationVerificationInput
    {
        private readonly LottieBinding[] bindings;

        internal JObject Root { get; }
        internal JObject ManagedRoot { get; }
        internal LottieBinding[] Bindings => bindings;
        internal LottieTextPlan TextPlan { get; }
        internal byte[] PropertyIr { get; }
        internal string SchemaFingerprint { get; }
        internal float NativeRenderScale { get; }

        internal LottieOptimizationVerificationInput(
            JObject root,
            JObject managedRoot,
            LottieBinding[] preparedBindings,
            LottieTextPlan textPlan,
            byte[] propertyIr,
            string schemaFingerprint,
            float nativeRenderScale)
        {
            Root = root ?? throw new ArgumentNullException(nameof(root));
            ManagedRoot = managedRoot ?? throw new ArgumentNullException(nameof(managedRoot));
            bindings = preparedBindings ?? throw new ArgumentNullException(nameof(preparedBindings));
            TextPlan = textPlan ?? throw new ArgumentNullException(nameof(textPlan));
            PropertyIr = propertyIr ?? throw new ArgumentNullException(nameof(propertyIr));
            if (PropertyIr.Length == 0)
                throw new ArgumentException("Prepared property IR must not be empty.", nameof(propertyIr));
            if (string.IsNullOrEmpty(schemaFingerprint))
            {
                throw new ArgumentException(
                    "Prepared verification inputs require a deterministic schema fingerprint.",
                    nameof(schemaFingerprint));
            }
            SchemaFingerprint = schemaFingerprint;
            if (!LottieAsset.IsNativeRenderScaleValid(nativeRenderScale))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(nativeRenderScale),
                    "The verification Native Render Scale is outside the supported range.");
            }
            NativeRenderScale = nativeRenderScale;
        }
    }

    internal readonly struct LottieOptimizationVerificationThresholds
    {
        internal static LottieOptimizationVerificationThresholds PixelExact =>
            new LottieOptimizationVerificationThresholds(0f, 0f, 0f);

        internal float MaximumPerChannelError { get; }
        internal float MaximumChangedPixelPercentage { get; }
        internal float MaximumMeanAbsoluteError { get; }
        internal bool RequiresExactMatch =>
            MaximumPerChannelError == 0f &&
            MaximumChangedPixelPercentage == 0f &&
            MaximumMeanAbsoluteError == 0f;

        internal LottieOptimizationVerificationThresholds(
            float maximumPerChannelError,
            float maximumChangedPixelPercentage,
            float maximumMeanAbsoluteError)
        {
            if (!IsFiniteInRange(maximumPerChannelError, 0f, 1f))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maximumPerChannelError),
                    "Maximum per-channel error must be finite and in the inclusive range 0 to 1.");
            }
            if (!IsFiniteInRange(maximumChangedPixelPercentage, 0f, 100f))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maximumChangedPixelPercentage),
                    "Maximum changed-pixel percentage must be finite and in the inclusive range 0 to 100.");
            }
            if (!IsFiniteInRange(maximumMeanAbsoluteError, 0f, 1f))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maximumMeanAbsoluteError),
                    "Maximum mean absolute error must be finite and in the inclusive range 0 to 1.");
            }

            MaximumPerChannelError = maximumPerChannelError;
            MaximumChangedPixelPercentage = maximumChangedPixelPercentage;
            MaximumMeanAbsoluteError = maximumMeanAbsoluteError;
        }

        private static bool IsFiniteInRange(float value, float minimum, float maximum)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value) &&
                   value >= minimum && value <= maximum;
        }
    }

    internal readonly struct LottieOptimizationFrameDifference
    {
        internal float MaximumPerChannelError { get; }
        internal long ChangedPixelCount { get; }
        internal long ComparedPixelCount { get; }
        internal float ChangedPixelPercentage { get; }
        internal float MeanAbsoluteError { get; }
        internal bool ExactMatch => MaximumPerChannelError == 0f && ChangedPixelCount == 0;

        internal LottieOptimizationFrameDifference(
            float maximumPerChannelError,
            long changedPixelCount,
            long comparedPixelCount,
            float changedPixelPercentage,
            float meanAbsoluteError)
        {
            MaximumPerChannelError = maximumPerChannelError;
            ChangedPixelCount = changedPixelCount;
            ComparedPixelCount = comparedPixelCount;
            ChangedPixelPercentage = changedPixelPercentage;
            MeanAbsoluteError = meanAbsoluteError;
        }
    }

    internal readonly struct LottieOptimizationVerificationMeasurement
    {
        internal bool Passed { get; }
        internal bool Cancelled { get; }
        internal bool FullFrameVerification { get; }
        internal bool NativeVerified { get; }
        internal bool ManagedVerified { get; }
        internal bool ManagedEligible { get; }
        internal float MaximumPerChannelError { get; }
        internal long ChangedPixelCount { get; }
        internal long ComparedPixelCount { get; }
        internal float ChangedPixelPercentage { get; }
        internal float MeanAbsoluteError { get; }
        internal float MaximumChangedPixelPercentage { get; }
        internal float MaximumMeanAbsoluteError { get; }
        internal float WorstFrame { get; }
        internal float WorstTimeSeconds { get; }
        internal int SampledFrameCount { get; }
        internal int TotalAuthoredFrameCount { get; }
        internal int Width { get; }
        internal int Height { get; }
        internal string WorstThemeId { get; }
        internal LottieBackendPreference WorstBackend { get; }
        internal string Diagnostic { get; }
        internal bool ExactMatch =>
            ComparedPixelCount > 0 &&
            MaximumPerChannelError == 0f && ChangedPixelCount == 0;

        internal LottieOptimizationVerificationMeasurement(
            bool passed,
            bool cancelled,
            bool fullFrameVerification,
            bool nativeVerified,
            bool managedVerified,
            bool managedEligible,
            float maximumPerChannelError,
            long changedPixelCount,
            long comparedPixelCount,
            float changedPixelPercentage,
            float meanAbsoluteError,
            float maximumChangedPixelPercentage,
            float maximumMeanAbsoluteError,
            float worstFrame,
            float worstTimeSeconds,
            int sampledFrameCount,
            int totalAuthoredFrameCount,
            int width,
            int height,
            string worstThemeId,
            LottieBackendPreference worstBackend,
            string diagnostic)
        {
            Passed = passed;
            Cancelled = cancelled;
            FullFrameVerification = fullFrameVerification;
            NativeVerified = nativeVerified;
            ManagedVerified = managedVerified;
            ManagedEligible = managedEligible;
            MaximumPerChannelError = maximumPerChannelError;
            ChangedPixelCount = changedPixelCount;
            ComparedPixelCount = comparedPixelCount;
            ChangedPixelPercentage = changedPixelPercentage;
            MeanAbsoluteError = meanAbsoluteError;
            MaximumChangedPixelPercentage = maximumChangedPixelPercentage;
            MaximumMeanAbsoluteError = maximumMeanAbsoluteError;
            WorstFrame = worstFrame;
            WorstTimeSeconds = worstTimeSeconds;
            SampledFrameCount = sampledFrameCount;
            TotalAuthoredFrameCount = totalAuthoredFrameCount;
            Width = width;
            Height = height;
            WorstThemeId = worstThemeId ?? string.Empty;
            WorstBackend = worstBackend;
            Diagnostic = diagnostic ?? string.Empty;
        }

        internal LottieVisualVerificationStatistics ToPersistedStatistics()
        {
            return new LottieVisualVerificationStatistics(
                MaximumPerChannelError,
                ChangedPixelCount,
                ComparedPixelCount,
                ChangedPixelPercentage,
                MeanAbsoluteError,
                Mathf.FloorToInt(WorstFrame),
                SampledFrameCount,
                TotalAuthoredFrameCount,
                WorstTimeSeconds,
                Width,
                Height,
                ExactMatch,
                ComparedPixelCount > 0,
                MaximumChangedPixelPercentage,
                MaximumMeanAbsoluteError);
        }
    }

    internal static class LottieOptimizationVerifier
    {
        private const int QuickDistributedFrameCount = 12;
        private const double BoundaryProbeOffset = 0.001d;

        internal static LottieOptimizationReport Verify(
            JObject sourceRoot,
            JObject candidateRoot,
            in LottieOptimizationSettings settings,
            in LottieOptimizationReport report,
            in LottieOptimizationVerificationThresholds thresholds,
            Func<float, string, bool> cancellation = null)
        {
            return Verify(
                sourceRoot,
                candidateRoot,
                null,
                null,
                settings,
                report,
                thresholds,
                cancellation);
        }

        internal static LottieOptimizationReport Verify(
            JObject sourceRoot,
            JObject candidateRoot,
            IReadOnlyDictionary<string, JObject> sourceThemeRoots,
            IReadOnlyDictionary<string, JObject> candidateThemeRoots,
            in LottieOptimizationSettings settings,
            in LottieOptimizationReport report,
            in LottieOptimizationVerificationThresholds thresholds,
            Func<float, string, bool> cancellation = null)
        {
            LottieOptimizationVerificationInput source = PrepareRootOnlyInput(
                sourceRoot,
                settings.NativeRenderScale);
            LottieOptimizationVerificationInput candidate = PrepareRootOnlyInput(
                candidateRoot,
                settings.NativeRenderScale);
            Dictionary<string, LottieOptimizationVerificationInput> sourceThemes =
                PrepareRootOnlyThemes(sourceThemeRoots, settings.NativeRenderScale);
            Dictionary<string, LottieOptimizationVerificationInput> candidateThemes =
                PrepareRootOnlyThemes(candidateThemeRoots, settings.NativeRenderScale);
            return Verify(
                source,
                candidate,
                sourceThemes,
                candidateThemes,
                settings,
                report,
                thresholds,
                cancellation);
        }

        internal static LottieOptimizationReport Verify(
            LottieOptimizationVerificationInput source,
            LottieOptimizationVerificationInput candidate,
            IReadOnlyDictionary<string, LottieOptimizationVerificationInput> sourceThemes,
            IReadOnlyDictionary<string, LottieOptimizationVerificationInput> candidateThemes,
            in LottieOptimizationSettings settings,
            in LottieOptimizationReport report,
            in LottieOptimizationVerificationThresholds thresholds,
            Func<float, string, bool> cancellation = null)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));
            if (settings.NativeRenderScale != source.NativeRenderScale)
            {
                throw new InvalidOperationException(
                    "Optimization settings and prepared verification inputs use different Native Render Scales.");
            }
            LottieOptimizationVerificationMeasurement measurement = Measure(
                source,
                candidate,
                sourceThemes,
                candidateThemes,
                settings.VerificationMode == LottieVerificationMode.Full,
                thresholds,
                cancellation);
            LottieVerificationStrength strength = ResolveStrength(measurement);
            LottieOptimizationStatus status = measurement.Passed
                ? LottieOptimizationStatus.Optimized
                : LottieOptimizationStatus.VerificationFailed;
            LottieVisualVerificationStatistics statistics =
                measurement.ToPersistedStatistics();
            return report.WithVerification(
                status,
                strength,
                measurement.Passed,
                statistics,
                measurement.Diagnostic,
                thresholds.MaximumPerChannelError,
                thresholds.MaximumChangedPixelPercentage,
                thresholds.MaximumMeanAbsoluteError);
        }

        internal static LottieOptimizationVerificationMeasurement Measure(
            JObject sourceRoot,
            JObject candidateRoot,
            bool fullFrameVerification,
            in LottieOptimizationVerificationThresholds thresholds,
            Func<float, string, bool> cancellation = null)
        {
            return Measure(
                sourceRoot,
                candidateRoot,
                null,
                null,
                fullFrameVerification,
                thresholds,
                cancellation);
        }

        internal static LottieOptimizationVerificationMeasurement Measure(
            JObject sourceRoot,
            JObject candidateRoot,
            IReadOnlyDictionary<string, JObject> sourceThemeRoots,
            IReadOnlyDictionary<string, JObject> candidateThemeRoots,
            bool fullFrameVerification,
            in LottieOptimizationVerificationThresholds thresholds,
            Func<float, string, bool> cancellation = null)
        {
            LottieOptimizationVerificationInput source = PrepareRootOnlyInput(sourceRoot);
            LottieOptimizationVerificationInput candidate = PrepareRootOnlyInput(candidateRoot);
            Dictionary<string, LottieOptimizationVerificationInput> sourceThemes =
                PrepareRootOnlyThemes(sourceThemeRoots);
            Dictionary<string, LottieOptimizationVerificationInput> candidateThemes =
                PrepareRootOnlyThemes(candidateThemeRoots);
            return Measure(
                source,
                candidate,
                sourceThemes,
                candidateThemes,
                fullFrameVerification,
                thresholds,
                cancellation);
        }

        internal static LottieOptimizationVerificationMeasurement Measure(
            LottieOptimizationVerificationInput source,
            LottieOptimizationVerificationInput candidate,
            IReadOnlyDictionary<string, LottieOptimizationVerificationInput> sourceThemes,
            IReadOnlyDictionary<string, LottieOptimizationVerificationInput> candidateThemes,
            bool fullFrameVerification,
            in LottieOptimizationVerificationThresholds thresholds,
            Func<float, string, bool> cancellation = null)
        {
            var aggregate = new VerificationAggregate(fullFrameVerification);
            try
            {
                List<VerificationVariant> variants = BuildVariants(
                    source,
                    candidate,
                    sourceThemes,
                    candidateThemes);
                var plans = new VerificationPlan[variants.Count];
                float activeNativeRenderScale = source.NativeRenderScale;
                bool verifyDistinctActiveScale = activeNativeRenderScale != 1f;
                aggregate.ActiveNativeRenderScale = activeNativeRenderScale;
                var totalCaptures = 0;
                for (var index = 0; index < variants.Count; index++)
                {
                    VerificationVariant variant = variants[index];
                    if (variant.Source.NativeRenderScale != activeNativeRenderScale)
                    {
                        throw new InvalidOperationException(
                            "Prepared theme inputs use different Native Render Scales.");
                    }
                    bool sourceManagedEligible = IsManagedEligible(variant.Source);
                    bool candidateManagedEligible = IsManagedEligible(variant.Candidate);
                    if (sourceManagedEligible != candidateManagedEligible)
                    {
                        throw new InvalidOperationException(
                            "Managed verification eligibility differs between the original " +
                            "and optimized candidates. The optimization changed runtime routing.");
                    }
                    ValidatePreparedInputs(variant.Source, variant.Candidate);
                    double[] frames = SelectFrames(variant.Source.Root, fullFrameVerification);
                    int authoredFrames = CountAuthoredFrames(variant.Source.Root);
                    bool managedEligible = sourceManagedEligible;
                    plans[index] = new VerificationPlan(
                        variant,
                        frames,
                        authoredFrames,
                        managedEligible);
                    aggregate.RegisterPlan(authoredFrames, managedEligible);
                    int backendCaptures = (managedEligible ? 2 : 1) +
                                          (verifyDistinctActiveScale ? 1 : 0);
                    totalCaptures = checked(totalCaptures + frames.Length * backendCaptures);
                }

                if (ShouldCancel(cancellation, 0f, "Preparing native visual verification"))
                    return aggregate.Cancel("Visual verification was cancelled before rendering began.");

                var completedCaptures = 0;
                for (var planIndex = 0; planIndex < plans.Length; planIndex++)
                {
                    VerificationPlan plan = plans[planIndex];
                    string themeLabel = string.IsNullOrEmpty(plan.Variant.ThemeId)
                        ? "default theme"
                        : $"theme '{plan.Variant.ThemeId}'";
                    using (var canonicalSession = new LottieOptimizationComparisonSession(
                               plan.Variant.Source,
                               plan.Variant.Candidate,
                               1f,
                               themeLabel + " at canonical 1x",
                               stage => ShouldCancel(
                                   cancellation,
                                   totalCaptures > 0
                                       ? completedCaptures / (float)totalCaptures
                                       : 0f,
                                   stage)))
                    {
                        aggregate.Width = verifyDistinctActiveScale
                            ? 0
                            : canonicalSession.Width;
                        aggregate.Height = verifyDistinctActiveScale
                            ? 0
                            : canonicalSession.Height;

                        if (canonicalSession.SupportsManaged != plan.ManagedEligible)
                        {
                            throw new InvalidOperationException(
                                "Managed verification eligibility changed while the transient assets were prepared.");
                        }

                        VerifyBackend(
                            canonicalSession,
                            plan,
                            LottieBackendPreference.Native,
                            cancellation,
                            totalCaptures,
                            ref completedCaptures,
                            aggregate);

                        if (plan.ManagedEligible)
                        {
                            VerifyBackend(
                                canonicalSession,
                                plan,
                                LottieBackendPreference.Managed,
                                cancellation,
                                totalCaptures,
                                ref completedCaptures,
                                aggregate);
                        }
                    }

                    if (verifyDistinctActiveScale)
                    {
                        using var activeSession = new LottieOptimizationComparisonSession(
                            plan.Variant.Source,
                            plan.Variant.Candidate,
                            activeNativeRenderScale,
                            themeLabel + " at active Native Render Scale",
                            stage => ShouldCancel(
                                cancellation,
                                totalCaptures > 0
                                    ? completedCaptures / (float)totalCaptures
                                    : 0f,
                                stage));
                        if (activeSession.SupportsManaged != plan.ManagedEligible)
                        {
                            throw new InvalidOperationException(
                                "Managed verification eligibility changed at the active Native Render Scale.");
                        }
                        VerifyBackend(
                            activeSession,
                            plan,
                            LottieBackendPreference.Native,
                            cancellation,
                            totalCaptures,
                            ref completedCaptures,
                            aggregate);
                    }
                    aggregate.CompletePlan(plan.Frames.Length);
                }

                aggregate.NativeVerified = true;
                aggregate.ManagedVerified = aggregate.ManagedEligible;

                bool passed = aggregate.IsWithinThresholds(thresholds);
                return aggregate.Finish(passed, thresholds);
            }
            catch (OperationCanceledException exception)
            {
                return aggregate.Cancel(exception.Message);
            }
            catch (Exception exception)
            {
                return aggregate.Fail(
                    "Visual verification could not authorize the optimized candidate: " +
                    exception.Message);
            }
        }

        internal static double[] SelectFrames(JObject root, bool fullFrameVerification)
        {
            if (root == null)
                throw new ArgumentNullException(nameof(root));
            LottieJsonComposition.Parse(root);
            double inFrame = root.Value<double>("ip");
            int frameCount = CountAuthoredFrames(root);
            if (fullFrameVerification)
            {
                var everyFrame = new double[frameCount];
                for (var index = 0; index < everyFrame.Length; index++)
                    everyFrame[index] = inFrame + index;
                return everyFrame;
            }

            double lastFrame = inFrame + frameCount - 1d;
            var selected = new SortedSet<double>();
            AddFrame(selected, inFrame, inFrame, lastFrame);
            AddFrame(selected, lastFrame, inFrame, lastFrame);

            int spreadCount = Math.Min(QuickDistributedFrameCount, frameCount);
            if (spreadCount == 1)
            {
                AddFrame(selected, inFrame, inFrame, lastFrame);
            }
            else
            {
                for (var index = 0; index < spreadCount; index++)
                {
                    int frameOffset = (int)Math.Round(
                        index * (frameCount - 1d) / (spreadCount - 1d),
                        MidpointRounding.AwayFromZero);
                    AddFrame(selected, inFrame + frameOffset, inFrame, lastFrame);
                }
            }

            if (root["markers"] is JArray markers)
            {
                for (var index = 0; index < markers.Count; index++)
                {
                    if (markers[index] is not JObject marker ||
                        !TryFiniteNumber(marker["tm"], out double markerFrame))
                    {
                        continue;
                    }
                    AddFrame(selected, markerFrame, inFrame, lastFrame);
                    if (TryFiniteNumber(marker["dr"], out double duration) && duration > 0d)
                        AddFrame(selected, markerFrame + duration, inFrame, lastFrame);
                }
            }

            CollectAnimationBoundaries(root, selected, inFrame, lastFrame);
            var result = new double[selected.Count];
            selected.CopyTo(result);
            return result;
        }

        internal static LottieAsset CreateTransientAsset(
            JObject root,
            string displayName,
            out LottieCapabilityResult capability,
            Func<string, bool> cancellation = null)
        {
            return CreateTransientAsset(
                PrepareRootOnlyInput(root),
                displayName,
                out capability,
                cancellation);
        }

        internal static LottieAsset CreateTransientAsset(
            LottieOptimizationVerificationInput input,
            string displayName,
            out LottieCapabilityResult capability,
            Func<string, bool> cancellation = null)
        {
            if (input == null)
                throw new ArgumentNullException(nameof(input));
            return CreateTransientAsset(
                input,
                displayName,
                out capability,
                input.NativeRenderScale,
                cancellation);
        }

        internal static LottieAsset CreateTransientAsset(
            LottieOptimizationVerificationInput input,
            string displayName,
            out LottieCapabilityResult capability,
            float nativeRenderScale,
            Func<string, bool> cancellation = null)
        {
            if (input == null)
                throw new ArgumentNullException(nameof(input));
            if (!LottieAsset.IsNativeRenderScaleValid(nativeRenderScale))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(nativeRenderScale),
                    "The transient Native Render Scale is outside the supported range.");
            }
            ThrowIfCancelled(cancellation, "Validating importer-prepared Lottie data");

            LottieJsonComposition composition = ValidatePreparedInput(input, "transient");
            JObject managedRoot = input.ManagedRoot;
            capability = LottieCapabilityAnalysis.Analyze(managedRoot);
            ThrowIfCancelled(cancellation, "Validating transient property data");
            if (!LottiePropertyIr.TryReadHeader(
                    input.PropertyIr,
                    out _,
                    out string propertyFailure))
            {
                throw new FormatException("Transient property IR is invalid: " + propertyFailure);
            }
            ThrowIfCancelled(cancellation, "Baking transient managed geometry");
            LottieBakedMeshFrame[] frames = LottieMeshBaker.Bake(
                managedRoot,
                out string bakeDiagnostic,
                out _,
                () => cancellation != null &&
                      cancellation("Baking transient managed geometry"));
            ThrowIfCancelled(cancellation, "Encoding transient morph and baked data");
            byte[] morphIr = LottieMorphIrWriter.Write(
                managedRoot,
                frames,
                out string morphDiagnostic);
            capability = LottieCapabilityAnalysis.RouteIntegerFrameBakedAnimation(
                managedRoot,
                capability,
                morphIr.Length > 0,
                out string subframeDiagnostic);
            capability = LottieImporter.RouteRuntimeBindingsToNative(
                capability,
                input.Bindings.Length);
            byte[] bakedIr = LottieBakedIrWriter.Write(frames, morphIr);
            byte[] runtimeJson = Encoding.UTF8.GetBytes(
                input.Root.ToString(Formatting.None));
            var asset = ScriptableObject.CreateInstance<LottieAsset>();
            asset.hideFlags = HideFlags.HideAndDontSave;
            asset.name = string.IsNullOrEmpty(displayName)
                ? "Lottie verification asset"
                : displayName;
            try
            {
                asset.SetImportedData(
                    "visual-verification",
                    asset.name,
                    composition.Version,
                    composition.Width,
                    composition.Height,
                    (float)composition.FrameRate,
                    (float)composition.InFrame,
                    (float)composition.OutFrame,
                    capability.RenderPath,
                    capability.Features,
                    capability.Summary,
                    JoinDiagnostics(bakeDiagnostic, morphDiagnostic, subframeDiagnostic),
                    bakedIr,
                    runtimeJson,
                    ReadMarkers(composition),
                    BuildLayerRoutes(capability),
                    string.Empty,
                    Array.Empty<LottieTheme>(),
                    input.Bindings,
                    input.PropertyIr,
                    input.TextPlan,
                    nativeRenderScale);
                if (!asset.IsValid)
                {
                    throw new InvalidOperationException(
                        "Importer-prepared transient Lottie data produced an invalid asset; " +
                        "its root, bindings, text plan, or property schema are incoherent.");
                }
                return asset;
            }
            catch
            {
                UnityEngine.Object.DestroyImmediate(asset);
                throw;
            }
        }

        private static void VerifyBackend(
            LottieOptimizationComparisonSession session,
            in VerificationPlan plan,
            LottieBackendPreference backend,
            Func<float, string, bool> cancellation,
            int totalCaptures,
            ref int completedCaptures,
            VerificationAggregate aggregate)
        {
            string backendName = backend == LottieBackendPreference.Native
                ? "Native"
                : "Managed";
            string themeName = string.IsNullOrEmpty(plan.Variant.ThemeId)
                ? "default theme"
                : $"theme {plan.Variant.ThemeId}";
            for (var frameIndex = 0; frameIndex < plan.Frames.Length; frameIndex++)
            {
                float progress = totalCaptures > 0
                    ? completedCaptures / (float)totalCaptures
                    : 0f;
                string stage = $"{backendName} verification, {themeName}, " +
                               $"frame {plan.Frames[frameIndex].ToString("0.###", CultureInfo.InvariantCulture)}";
                if (ShouldCancel(cancellation, progress, stage))
                    throw new OperationCanceledException("Visual verification was cancelled.");

                float frame = (float)plan.Frames[frameIndex];
                LottieOptimizationFrameDifference difference =
                    session.EvaluateDifference(frame, backend);
                aggregate.Add(
                    difference,
                    frame,
                    session.FrameRate > 0f
                        ? (frame - session.InFrame) / session.FrameRate
                        : 0f,
                    plan.Variant.ThemeId,
                    backend);
                completedCaptures++;
            }
        }

        internal static LottieOptimizationVerificationInput PrepareRootOnlyInput(
            JObject root,
            float nativeRenderScale = 1f)
        {
            if (root == null)
                throw new ArgumentNullException(nameof(root));
            RejectUnsupportedTransientFeatures(root);
            var nativeRoot = (JObject)root.DeepClone();
            JObject managedRoot = LottieThemeBaker.ResolveSlots((JObject)root.DeepClone());
            byte[] propertyIr = LottiePropertyIrWriter.Write(managedRoot);
            if (!LottiePropertyIr.TryReadHeader(propertyIr, out _, out string failure))
                throw new FormatException("Transient property IR is invalid: " + failure);
            string schemaFingerprint = LottieOptimizer.ComputeSha256(
                Encoding.UTF8.GetBytes("root-only\nbindings=0\ntext=0"));
            return new LottieOptimizationVerificationInput(
                nativeRoot,
                managedRoot,
                Array.Empty<LottieBinding>(),
                LottieTextPlan.Empty(),
                propertyIr,
                schemaFingerprint,
                nativeRenderScale);
        }

        private static Dictionary<string, LottieOptimizationVerificationInput>
            PrepareRootOnlyThemes(
                IReadOnlyDictionary<string, JObject> roots,
                float nativeRenderScale = 1f)
        {
            var prepared = new Dictionary<string, LottieOptimizationVerificationInput>(
                StringComparer.Ordinal);
            if (roots == null)
                return prepared;
            foreach (KeyValuePair<string, JObject> root in roots)
                prepared.Add(root.Key, PrepareRootOnlyInput(root.Value, nativeRenderScale));
            return prepared;
        }

        private static List<VerificationVariant> BuildVariants(
            LottieOptimizationVerificationInput source,
            LottieOptimizationVerificationInput candidate,
            IReadOnlyDictionary<string, LottieOptimizationVerificationInput> sourceThemes,
            IReadOnlyDictionary<string, LottieOptimizationVerificationInput> candidateThemes)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));
            if (candidate == null)
                throw new ArgumentNullException(nameof(candidate));
            var variants = new List<VerificationVariant>
            {
                new VerificationVariant(string.Empty, source, candidate)
            };
            int sourceThemeCount = sourceThemes?.Count ?? 0;
            int candidateThemeCount = candidateThemes?.Count ?? 0;
            if (sourceThemeCount != candidateThemeCount)
            {
                throw new InvalidOperationException(
                    "Source and candidate prepared theme counts do not match; every imported theme must be verified.");
            }
            if (sourceThemeCount == 0)
                return variants;

            var themeIds = new List<string>(sourceThemeCount);
            foreach (KeyValuePair<string, LottieOptimizationVerificationInput> theme in sourceThemes)
            {
                if (string.IsNullOrEmpty(theme.Key) || theme.Value == null)
                {
                    throw new ArgumentException(
                        "Prepared theme inputs require non-empty ids and non-null values.",
                        nameof(sourceThemes));
                }
                themeIds.Add(theme.Key);
            }
            themeIds.Sort(StringComparer.Ordinal);
            for (var index = 0; index < themeIds.Count; index++)
            {
                string themeId = themeIds[index];
                if (!candidateThemes.TryGetValue(
                        themeId,
                        out LottieOptimizationVerificationInput candidateTheme) ||
                    candidateTheme == null)
                {
                    throw new InvalidOperationException(
                        $"Candidate prepared inputs do not contain source theme '{themeId}'.");
                }
                variants.Add(new VerificationVariant(
                    themeId,
                    sourceThemes[themeId],
                    candidateTheme));
            }
            return variants;
        }

        internal static void ValidatePreparedInputs(
            LottieOptimizationVerificationInput sourceInput,
            LottieOptimizationVerificationInput candidateInput)
        {
            if (sourceInput == null)
                throw new ArgumentNullException(nameof(sourceInput));
            if (candidateInput == null)
                throw new ArgumentNullException(nameof(candidateInput));
            LottieJsonComposition source = ValidatePreparedInput(sourceInput, "source");
            LottieJsonComposition candidate = ValidatePreparedInput(candidateInput, "candidate");
            if (source.Width != candidate.Width || source.Height != candidate.Height)
                throw new InvalidOperationException("Optimized dimensions differ from the source dimensions.");
            if (sourceInput.NativeRenderScale != candidateInput.NativeRenderScale)
            {
                throw new InvalidOperationException(
                    "Original and optimized verification inputs use different Native Render Scales.");
            }
            if (source.FrameRate != candidate.FrameRate ||
                source.InFrame != candidate.InFrame ||
                source.OutFrame != candidate.OutFrame)
            {
                throw new InvalidOperationException(
                    "Optimized frame rate or timing differs from the source animation.");
            }
            if (!string.Equals(
                    sourceInput.SchemaFingerprint,
                    candidateInput.SchemaFingerprint,
                    StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "Importer-prepared binding or text schemas differ between source and candidate.");
            }
            if (!LottiePropertyIr.ArePropertySchemasCompatible(
                    sourceInput.PropertyIr,
                    candidateInput.PropertyIr,
                    out string schemaFailure))
            {
                throw new InvalidOperationException(
                    "Importer-prepared property schemas differ between source and candidate: " +
                    schemaFailure);
            }
        }

        private static LottieJsonComposition ValidatePreparedInput(
            LottieOptimizationVerificationInput input,
            string label)
        {
            if (!LottieAsset.IsNativeRenderScaleValid(input.NativeRenderScale))
            {
                throw new InvalidOperationException(
                    $"The importer-prepared {label} Native Render Scale is invalid.");
            }
            LottieJsonComposition native = LottieJsonComposition.Parse(input.Root);
            LottieJsonComposition managed = LottieJsonComposition.Parse(input.ManagedRoot);
            if (native.Width != managed.Width || native.Height != managed.Height ||
                native.FrameRate != managed.FrameRate || native.InFrame != managed.InFrame ||
                native.OutFrame != managed.OutFrame)
            {
                throw new InvalidOperationException(
                    $"The importer-prepared {label} native and managed roots have different metadata.");
            }
            LottieCapabilityResult nativeCapability = LottieCapabilityAnalysis.Analyze(input.Root);
            LottieCapabilityResult managedCapability = LottieCapabilityAnalysis.Analyze(
                input.ManagedRoot);
            if ((nativeCapability.Features & LottieFeature.Expressions) != 0 ||
                (managedCapability.Features & LottieFeature.Expressions) != 0)
            {
                throw new InvalidOperationException(
                    $"The importer-prepared {label} input still contains raw expressions.");
            }
            if (HasUnresolvedImages(input.Root) || HasUnresolvedImages(input.ManagedRoot))
            {
                throw new InvalidOperationException(
                    $"The importer-prepared {label} input still contains unresolved images.");
            }
            if (!LottiePropertyIr.TryReadHeader(
                    input.PropertyIr,
                    out _,
                    out string propertyFailure))
            {
                throw new InvalidOperationException(
                    $"The importer-prepared {label} property schema is invalid: {propertyFailure}");
            }
            return native;
        }

        private static int CountAuthoredFrames(JObject root)
        {
            double inFrame = root.Value<double>("ip");
            double outFrame = root.Value<double>("op");
            double duration = outFrame - inFrame;
            if (duration <= 0d || duration > int.MaxValue)
                throw new FormatException("Lottie frame range cannot be represented for verification.");
            return Math.Max(1, (int)Math.Ceiling(duration));
        }

        private static bool IsManagedEligible(LottieOptimizationVerificationInput input)
        {
            LottieCapabilityResult capability = LottieCapabilityAnalysis.Analyze(
                input.ManagedRoot);
            capability = LottieImporter.RouteRuntimeBindingsToNative(
                capability,
                input.Bindings.Length);
            return capability.RenderPath == RenderPath.Mesh;
        }

        private static void CollectAnimationBoundaries(
            JToken root,
            SortedSet<double> selected,
            double inFrame,
            double lastFrame)
        {
            var pending = new Stack<JToken>();
            pending.Push(root);
            while (pending.Count > 0)
            {
                JToken token = pending.Pop();
                if (token is JObject item)
                {
                    if (TryFiniteNumber(item["t"], out double frame))
                    {
                        AddFrame(selected, frame, inFrame, lastFrame);
                        if (IsHoldKeyframe(item) || IsTopologyBoundary(item))
                        {
                            AddFrame(
                                selected,
                                frame - BoundaryProbeOffset,
                                inFrame,
                                lastFrame);
                            AddFrame(
                                selected,
                                frame + BoundaryProbeOffset,
                                inFrame,
                                lastFrame);
                        }
                    }
                    foreach (JProperty property in item.Properties())
                        pending.Push(property.Value);
                    continue;
                }
                if (token is not JArray array)
                    continue;
                for (var index = array.Count - 1; index >= 0; index--)
                    pending.Push(array[index]);
            }
        }

        private static bool IsHoldKeyframe(JObject item)
        {
            return TryFiniteNumber(item["h"], out double hold) && hold != 0d;
        }

        private static bool IsTopologyBoundary(JObject item)
        {
            int startCount = ReadShapeVertexCount(item["s"]);
            int endCount = ReadShapeVertexCount(item["e"]);
            return startCount >= 0 && endCount >= 0 && startCount != endCount;
        }

        private static int ReadShapeVertexCount(JToken token)
        {
            if (token is JArray wrapper && wrapper.Count == 1)
                token = wrapper[0];
            return token is JObject shape && shape["v"] is JArray vertices
                ? vertices.Count
                : -1;
        }

        private static void AddFrame(
            SortedSet<double> selected,
            double frame,
            double inFrame,
            double lastFrame)
        {
            if (double.IsNaN(frame) || double.IsInfinity(frame))
                return;
            double clamped = Math.Max(inFrame, Math.Min(lastFrame, frame));
            selected.Add(Math.Round(clamped, 6, MidpointRounding.AwayFromZero));
        }

        private static bool TryFiniteNumber(JToken token, out double value)
        {
            value = 0d;
            if (token == null || token.Type is not (JTokenType.Integer or JTokenType.Float))
                return false;
            value = token.Value<double>();
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static void RejectUnsupportedTransientFeatures(JObject root)
        {
            LottieCapabilityResult capability = LottieCapabilityAnalysis.Analyze(root);
            if ((capability.Features & LottieFeature.Expressions) != 0)
            {
                throw new NotSupportedException(
                    "Visual verification requires importer-baked expression roots; raw expressions " +
                    "cannot be evaluated by the transient verifier.");
            }
            if ((capability.Features & LottieFeature.Text) != 0)
            {
                throw new NotSupportedException(
                    "Visual verification requires importer-shaped text roots and font plans; raw text " +
                    "cannot be prepared by the transient verifier.");
            }
            if (HasUnresolvedImages(root))
            {
                throw new NotSupportedException(
                    "Visual verification requires external images to be resolved to embedded data " +
                    "before transient preparation.");
            }
        }

        private static bool HasUnresolvedImages(JObject root)
        {
            if (root["assets"] is not JArray assets)
                return false;
            for (var index = 0; index < assets.Count; index++)
            {
                if (assets[index] is not JObject asset || asset["p"]?.Type != JTokenType.String)
                    continue;
                string path = asset.Value<string>("p") ?? string.Empty;
                if (path.Length > 0 && !path.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static LottieMarker[] ReadMarkers(LottieJsonComposition composition)
        {
            LottieJsonMarker[] source = composition.Markers;
            if (source.Length == 0)
                return Array.Empty<LottieMarker>();
            var markers = new LottieMarker[source.Length];
            for (var index = 0; index < source.Length; index++)
            {
                LottieJsonMarker marker = source[index];
                string name = marker.Name ?? $"Marker {index + 1}";
                double time = ((marker.TimeFrame ?? composition.InFrame) - composition.InFrame) /
                              composition.FrameRate;
                double duration = (marker.DurationFrames ?? 0d) / composition.FrameRate;
                markers[index] = new LottieMarker(name, (float)time, (float)duration);
            }
            return markers;
        }

        private static LottieLayerRouteInfo[] BuildLayerRoutes(
            in LottieCapabilityResult capability)
        {
            ReadOnlySpan<LottieLayerRoute> routes = capability.LayerRoutes;
            var result = new LottieLayerRouteInfo[routes.Length];
            for (var index = 0; index < routes.Length; index++)
            {
                LottieLayerRoute route = routes[index];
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

        private static string JoinDiagnostics(params string[] diagnostics)
        {
            var result = new StringBuilder();
            for (var index = 0; index < diagnostics.Length; index++)
            {
                if (string.IsNullOrWhiteSpace(diagnostics[index]))
                    continue;
                if (result.Length > 0)
                    result.Append(' ');
                result.Append(diagnostics[index].Trim());
            }
            return result.ToString();
        }

        private static bool ShouldCancel(
            Func<float, string, bool> cancellation,
            float progress,
            string stage)
        {
            return cancellation != null && cancellation(Mathf.Clamp01(progress), stage);
        }

        private static void ThrowIfCancelled(Func<string, bool> cancellation, string stage)
        {
            if (cancellation != null && cancellation(stage))
                throw new OperationCanceledException("Visual verification was cancelled.");
        }

        private static LottieVerificationStrength ResolveStrength(
            in LottieOptimizationVerificationMeasurement measurement)
        {
            if (!measurement.NativeVerified)
                return LottieVerificationStrength.None;
            if (measurement.FullFrameVerification)
            {
                return measurement.ManagedEligible && measurement.ManagedVerified
                    ? LottieVerificationStrength.FullManagedAndNative
                    : LottieVerificationStrength.FullNative;
            }
            return measurement.ManagedEligible && measurement.ManagedVerified
                ? LottieVerificationStrength.SampledManagedAndNative
                : LottieVerificationStrength.SampledNative;
        }

        private readonly struct VerificationVariant
        {
            internal string ThemeId { get; }
            internal LottieOptimizationVerificationInput Source { get; }
            internal LottieOptimizationVerificationInput Candidate { get; }

            internal VerificationVariant(
                string themeId,
                LottieOptimizationVerificationInput source,
                LottieOptimizationVerificationInput candidate)
            {
                ThemeId = themeId ?? string.Empty;
                Source = source;
                Candidate = candidate;
            }
        }

        private readonly struct VerificationPlan
        {
            internal VerificationVariant Variant { get; }
            internal double[] Frames { get; }
            internal int AuthoredFrames { get; }
            internal bool ManagedEligible { get; }

            internal VerificationPlan(
                in VerificationVariant variant,
                double[] frames,
                int authoredFrames,
                bool managedEligible)
            {
                Variant = variant;
                Frames = frames;
                AuthoredFrames = authoredFrames;
                ManagedEligible = managedEligible;
            }
        }

        private sealed class VerificationAggregate
        {
            private double absoluteErrorSum;
            private long comparedChannelCount;
            private float worstMeanAbsoluteError;
            private float worstChangedPixelPercentage;
            private int backendComparisonCount;

            internal bool FullFrameVerification { get; }
            internal bool NativeVerified { get; set; }
            internal bool ManagedVerified { get; set; }
            internal bool ManagedEligible { get; set; }
            internal float MaximumPerChannelError { get; private set; }
            internal long ChangedPixelCount { get; private set; }
            internal long ComparedPixelCount { get; private set; }
            internal float ChangedPixelPercentage => ComparedPixelCount > 0
                ? ChangedPixelCount * 100f / ComparedPixelCount
                : 0f;
            internal float MeanAbsoluteError => comparedChannelCount > 0
                ? (float)(absoluteErrorSum / comparedChannelCount)
                : 0f;
            internal float MaximumChangedPixelPercentage { get; private set; }
            internal float MaximumMeanAbsoluteError { get; private set; }
            internal float WorstFrame { get; private set; }
            internal float WorstTimeSeconds { get; private set; }
            internal int SampledFrameCount { get; private set; }
            internal int TotalAuthoredFrameCount { get; set; }
            internal int Width { get; set; }
            internal int Height { get; set; }
            internal float ActiveNativeRenderScale { get; set; } = 1f;
            internal string WorstThemeId { get; private set; } = string.Empty;
            internal LottieBackendPreference WorstBackend { get; private set; } =
                LottieBackendPreference.Native;

            internal VerificationAggregate(bool fullFrameVerification)
            {
                FullFrameVerification = fullFrameVerification;
            }

            internal void RegisterPlan(
                int authoredFrames,
                bool managedEligible)
            {
                TotalAuthoredFrameCount = checked(TotalAuthoredFrameCount + authoredFrames);
                ManagedEligible |= managedEligible;
            }

            internal void CompletePlan(int sampledFrames)
            {
                SampledFrameCount = checked(SampledFrameCount + sampledFrames);
            }

            internal void Add(
                in LottieOptimizationFrameDifference difference,
                float frame,
                float timeSeconds,
                string themeId,
                LottieBackendPreference backend)
            {
                bool isWorse = difference.MaximumPerChannelError > MaximumPerChannelError ||
                    difference.MaximumPerChannelError == MaximumPerChannelError &&
                    (difference.MeanAbsoluteError > worstMeanAbsoluteError ||
                     difference.MeanAbsoluteError == worstMeanAbsoluteError &&
                     difference.ChangedPixelPercentage > worstChangedPixelPercentage);
                if (backendComparisonCount == 0 || isWorse)
                {
                    WorstFrame = frame;
                    WorstTimeSeconds = timeSeconds;
                    WorstThemeId = themeId ?? string.Empty;
                    WorstBackend = backend;
                    worstMeanAbsoluteError = difference.MeanAbsoluteError;
                    worstChangedPixelPercentage = difference.ChangedPixelPercentage;
                }
                MaximumPerChannelError = Mathf.Max(
                    MaximumPerChannelError,
                    difference.MaximumPerChannelError);
                ChangedPixelCount = checked(ChangedPixelCount + difference.ChangedPixelCount);
                ComparedPixelCount = checked(ComparedPixelCount + difference.ComparedPixelCount);
                comparedChannelCount = checked(
                    comparedChannelCount + difference.ComparedPixelCount * 4L);
                absoluteErrorSum +=
                    difference.MeanAbsoluteError * difference.ComparedPixelCount * 4d;
                MaximumChangedPixelPercentage = Mathf.Max(
                    MaximumChangedPixelPercentage,
                    difference.ChangedPixelPercentage);
                MaximumMeanAbsoluteError = Mathf.Max(
                    MaximumMeanAbsoluteError,
                    difference.MeanAbsoluteError);
                backendComparisonCount++;
            }

            internal bool IsWithinThresholds(
                in LottieOptimizationVerificationThresholds thresholds)
            {
                return backendComparisonCount > 0 &&
                       MaximumPerChannelError <= thresholds.MaximumPerChannelError &&
                       MaximumChangedPixelPercentage <=
                           thresholds.MaximumChangedPixelPercentage &&
                       MaximumMeanAbsoluteError <= thresholds.MaximumMeanAbsoluteError;
            }

            internal LottieOptimizationVerificationMeasurement Finish(
                bool passed,
                in LottieOptimizationVerificationThresholds thresholds)
            {
                string strength = FullFrameVerification
                    ? "every integer authored frame"
                    : "deterministic samples including markers, keyframes, holds, and topology boundaries";
                string nativeScaleEvidence = ActiveNativeRenderScale == 1f
                    ? "at 1x"
                    : "at canonical 1x and active " +
                      ActiveNativeRenderScale.ToString("R", CultureInfo.InvariantCulture) +
                      "x";
                string backend = ManagedEligible
                    ? $"Native output {nativeScaleEvidence} and managed-eligible output were verified"
                    : $"Native output was verified {nativeScaleEvidence}; the source is not managed-eligible";
                string verdict = passed
                    ? thresholds.RequiresExactMatch
                        ? FullFrameVerification
                            ? "The candidate is pixel-identical at every authored integer frame tested."
                            : "No pixel differences were observed in the sampled frames; this is not a complete-frame claim."
                        : "The candidate is within the caller's visual error thresholds."
                    : "The candidate exceeds the caller's visual error thresholds and was rejected.";
                string diagnostic =
                    $"{backend} using {strength}. {verdict} Straight RGBA was compared; " +
                    "fully transparent RGB bytes were included and managed camera output was " +
                    "unpremultiplied wherever alpha was nonzero. " +
                    $"Sampled frames across variants: {SampledFrameCount}; backend comparisons: " +
                    $"{backendComparisonCount}; authored frames across variants: {TotalAuthoredFrameCount}. " +
                    $"Worst-capture changed pixels: {MaximumChangedPixelPercentage.ToString("R", CultureInfo.InvariantCulture)}%; " +
                    $"worst-capture mean error: {MaximumMeanAbsoluteError.ToString("R", CultureInfo.InvariantCulture)}. " +
                    $"Worst backend: {WorstBackend}; worst theme: " +
                    $"{(string.IsNullOrEmpty(WorstThemeId) ? "default" : WorstThemeId)}.";
                return CreateMeasurement(passed, false, diagnostic);
            }

            internal LottieOptimizationVerificationMeasurement Cancel(string diagnostic)
            {
                return CreateMeasurement(false, true, diagnostic);
            }

            internal LottieOptimizationVerificationMeasurement Fail(string diagnostic)
            {
                return CreateMeasurement(false, false, diagnostic);
            }

            private LottieOptimizationVerificationMeasurement CreateMeasurement(
                bool passed,
                bool cancelled,
                string diagnostic)
            {
                return new LottieOptimizationVerificationMeasurement(
                    passed,
                    cancelled,
                    FullFrameVerification,
                    NativeVerified,
                    ManagedVerified,
                    ManagedEligible,
                    MaximumPerChannelError,
                    ChangedPixelCount,
                    ComparedPixelCount,
                    ChangedPixelPercentage,
                    MeanAbsoluteError,
                    MaximumChangedPixelPercentage,
                    MaximumMeanAbsoluteError,
                    WorstFrame,
                    WorstTimeSeconds,
                    SampledFrameCount,
                    TotalAuthoredFrameCount,
                    Width,
                    Height,
                    WorstThemeId,
                    WorstBackend,
                    diagnostic);
            }
        }
    }

    internal sealed class LottieOptimizationComparisonSession : IDisposable
    {
        private const int SourceLayer = 30;
        private const int CandidateLayer = 31;
        private static readonly Vector3 CaptureOrigin = new Vector3(100000f, 100000f, 0f);

        private LottieAsset sourceAsset;
        private LottieAsset candidateAsset;
        private GameObject sourceObject;
        private GameObject candidateObject;
        private LottieRenderer sourceRenderer;
        private LottieRenderer candidateRenderer;
        private GameObject cameraObject;
        private Camera captureCamera;
        private RenderTexture renderTarget;
        private Texture2D sourceReadback;
        private Texture2D candidateReadback;
        private LottieBackendPreference preparedBackend = LottieBackendPreference.Auto;
        private bool disposed;

        internal int Width => sourceAsset != null ? sourceAsset.Width : 0;
        internal int Height => sourceAsset != null ? sourceAsset.Height : 0;
        internal float FrameRate => sourceAsset != null ? sourceAsset.FrameRate : 0f;
        internal float InFrame => sourceAsset != null ? sourceAsset.InFrame : 0f;
        internal float OutFrame => sourceAsset != null ? sourceAsset.OutFrame : 0f;
        internal float DurationSeconds => sourceAsset != null ? sourceAsset.DurationSeconds : 0f;
        internal bool SupportsManaged { get; }

        internal Vector2Int CaptureSize(LottieBackendPreference backend)
        {
            if (backend == LottieBackendPreference.Native)
            {
                return sourceAsset != null
                    ? sourceAsset.RequestedNativeTextureSize
                    : Vector2Int.zero;
            }
            if (backend == LottieBackendPreference.Managed)
                return new Vector2Int(Width, Height);
            throw new ArgumentOutOfRangeException(
                nameof(backend),
                "Comparison capture size requires Native or Managed output.");
        }

        internal LottieOptimizationComparisonSession(
            JObject sourceRoot,
            JObject candidateRoot,
            string displayName = null,
            Func<string, bool> cancellation = null)
            : this(
                LottieOptimizationVerifier.PrepareRootOnlyInput(sourceRoot),
                LottieOptimizationVerifier.PrepareRootOnlyInput(candidateRoot),
                displayName,
                cancellation)
        {
        }

        internal LottieOptimizationComparisonSession(
            LottieOptimizationVerificationInput source,
            LottieOptimizationVerificationInput candidate,
            string displayName = null,
            Func<string, bool> cancellation = null)
            : this(
                source,
                candidate,
                source?.NativeRenderScale ?? 1f,
                displayName,
                cancellation)
        {
        }

        internal LottieOptimizationComparisonSession(
            LottieOptimizationVerificationInput source,
            LottieOptimizationVerificationInput candidate,
            float nativeRenderScale,
            string displayName = null,
            Func<string, bool> cancellation = null)
        {
            LottieOptimizationVerifier.ValidatePreparedInputs(source, candidate);

            string label = string.IsNullOrEmpty(displayName) ? "Lottie comparison" : displayName;
            try
            {
                sourceAsset = LottieOptimizationVerifier.CreateTransientAsset(
                    source,
                    label + " original",
                    out LottieCapabilityResult sourceCapability,
                    nativeRenderScale,
                    cancellation);
                candidateAsset = LottieOptimizationVerifier.CreateTransientAsset(
                    candidate,
                    label + " optimized",
                    out LottieCapabilityResult candidateCapability,
                    nativeRenderScale,
                    cancellation);
                SupportsManaged = sourceCapability.RenderPath == RenderPath.Mesh &&
                                  candidateCapability.RenderPath == RenderPath.Mesh &&
                                  sourceAsset.MaximumBakedVertexCount > 0 &&
                                  sourceAsset.MaximumBakedIndexCount > 0 &&
                                  candidateAsset.MaximumBakedVertexCount > 0 &&
                                  candidateAsset.MaximumBakedIndexCount > 0;
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal LottieOptimizationFrameDifference EvaluateDifference(
            float frame,
            LottieBackendPreference backend)
        {
            Evaluate(frame, backend);
            if (backend == LottieBackendPreference.Native)
            {
                Texture2D sourceTexture = RequireNativeTexture(sourceRenderer, "source");
                Texture2D candidateTexture = RequireNativeTexture(candidateRenderer, "candidate");
                var sourcePixels = sourceTexture.GetRawTextureData<Color32>();
                var candidatePixels = candidateTexture.GetRawTextureData<Color32>();
                var difference = new DifferenceAccumulator(sourcePixels.Length);
                for (var index = 0; index < sourcePixels.Length; index++)
                {
                    difference.Add(
                        CanonicalStraight(sourcePixels[index], false),
                        CanonicalStraight(candidatePixels[index], false));
                }
                return difference.Finish();
            }

            var managedSource = sourceReadback.GetRawTextureData<Color32>();
            var managedCandidate = candidateReadback.GetRawTextureData<Color32>();
            var managedDifference = new DifferenceAccumulator(managedSource.Length);
            for (var index = 0; index < managedSource.Length; index++)
                managedDifference.Add(managedSource[index], managedCandidate[index]);
            return managedDifference.Finish();
        }

        internal LottieOptimizationFrameDifference Capture(
            float frame,
            LottieBackendPreference backend,
            out Color32[] sourcePixels,
            out Color32[] candidatePixels)
        {
            LottieOptimizationFrameDifference difference = EvaluateDifference(frame, backend);
            Vector2Int captureSize = CaptureSize(backend);
            int pixelCount = checked(captureSize.x * captureSize.y);
            sourcePixels = new Color32[pixelCount];
            candidatePixels = new Color32[pixelCount];
            if (backend == LottieBackendPreference.Native)
            {
                CopyNativeForDisplay(
                    RequireNativeTexture(sourceRenderer, "source"),
                    sourcePixels);
                CopyNativeForDisplay(
                    RequireNativeTexture(candidateRenderer, "candidate"),
                    candidatePixels);
            }
            else
            {
                var source = sourceReadback.GetRawTextureData<Color32>();
                var candidate = candidateReadback.GetRawTextureData<Color32>();
                for (var index = 0; index < pixelCount; index++)
                {
                    sourcePixels[index] = source[index];
                    candidatePixels[index] = candidate[index];
                }
            }
            return difference;
        }

        internal static Color32[] CreateDifferenceHeatmap(
            Color32[] source,
            Color32[] candidate)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));
            if (candidate == null)
                throw new ArgumentNullException(nameof(candidate));
            if (source.Length != candidate.Length)
                throw new ArgumentException("Difference images must contain the same number of pixels.");
            var result = new Color32[source.Length];
            for (var index = 0; index < result.Length; index++)
            {
                Color32 left = source[index];
                Color32 right = candidate[index];
                int error = Math.Max(
                    Math.Max(Math.Abs(left.r - right.r), Math.Abs(left.g - right.g)),
                    Math.Max(Math.Abs(left.b - right.b), Math.Abs(left.a - right.a)));
                result[index] = Heatmap(error);
            }
            return result;
        }

        private void Evaluate(float frame, LottieBackendPreference backend)
        {
            ThrowIfDisposed();
            if (backend is not (LottieBackendPreference.Native or LottieBackendPreference.Managed))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(backend),
                    "Visual comparison requires an explicitly forced Native or Managed backend.");
            }
            if (backend == LottieBackendPreference.Managed && !SupportsManaged)
                throw new NotSupportedException("This animation is not eligible for managed visual verification.");
            if (float.IsNaN(frame) || float.IsInfinity(frame) || frame < InFrame || frame >= OutFrame)
                throw new ArgumentOutOfRangeException(nameof(frame), "Comparison frame is outside the source range.");

            EnsureRenderers(backend);
            sourceRenderer.SeekFrame(frame);
            candidateRenderer.SeekFrame(frame);
            if (backend == LottieBackendPreference.Native)
            {
                RequireNativeTexture(sourceRenderer, "source");
                RequireNativeTexture(candidateRenderer, "candidate");
                return;
            }

            EnsureManagedCapture();
            CaptureManaged(sourceRenderer, SourceLayer, sourceReadback);
            CaptureManaged(candidateRenderer, CandidateLayer, candidateReadback);
        }

        private void EnsureRenderers(LottieBackendPreference backend)
        {
            if (backend == LottieBackendPreference.Native && !ThorVGNative.IsSupportedPlatform)
            {
                throw new PlatformNotSupportedException(
                    "The ThorVG native backend is not available on the current Editor platform.");
            }
            if (sourceRenderer == null)
            {
                sourceRenderer = CreateRenderer(
                    sourceAsset,
                    "Lottie verification original",
                    SourceLayer,
                    backend,
                    out sourceObject);
                try
                {
                    candidateRenderer = CreateRenderer(
                        candidateAsset,
                        "Lottie verification candidate",
                        CandidateLayer,
                        backend,
                        out candidateObject);
                    ApplyFallbackBindings(sourceRenderer, sourceAsset.Bindings);
                    ApplyFallbackBindings(candidateRenderer, sourceAsset.Bindings);
                }
                catch
                {
                    if (candidateObject != null)
                        UnityEngine.Object.DestroyImmediate(candidateObject);
                    UnityEngine.Object.DestroyImmediate(sourceObject);
                    candidateObject = null;
                    sourceObject = null;
                    sourceRenderer = null;
                    candidateRenderer = null;
                    throw;
                }
                preparedBackend = backend;
            }
            else if (preparedBackend != backend)
            {
                sourceRenderer.BackendPreference = backend;
                candidateRenderer.BackendPreference = backend;
                preparedBackend = backend;
            }

            if (backend == LottieBackendPreference.Native)
            {
                if (sourceRenderer.ActiveRenderPath != RenderPath.Native ||
                    candidateRenderer.ActiveRenderPath != RenderPath.Native)
                {
                    throw new InvalidOperationException(
                        "Forced Native verification fell back to Managed; the candidate cannot be authorized.");
                }
                RequireNativeTexture(sourceRenderer, "source");
                RequireNativeTexture(candidateRenderer, "candidate");
            }
            else if (sourceRenderer.ActiveRenderPath != RenderPath.Mesh ||
                     candidateRenderer.ActiveRenderPath != RenderPath.Mesh ||
                     sourceRenderer.VertexCount <= 0 || candidateRenderer.VertexCount <= 0)
            {
                throw new InvalidOperationException(
                    "Forced Managed verification could not prepare renderable managed geometry.");
            }
        }

        private static LottieRenderer CreateRenderer(
            LottieAsset asset,
            string name,
            int layer,
            LottieBackendPreference backend,
            out GameObject gameObject)
        {
            gameObject = new GameObject(name)
            {
                hideFlags = HideFlags.HideAndDontSave,
                layer = layer
            };
            gameObject.SetActive(false);
            gameObject.transform.position = CaptureOrigin;
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.PlayOnEnable = false;
            renderer.BackendPreference = backend;
            renderer.Asset = asset;
            gameObject.SetActive(true);
            return renderer;
        }

        private static void ApplyFallbackBindings(
            LottieRenderer renderer,
            ReadOnlySpan<LottieBinding> sourceBindings)
        {
            for (var index = 0; index < sourceBindings.Length; index++)
            {
                LottieBinding binding = sourceBindings[index];
                bool applied = binding.ValueKind switch
                {
                    LottieBindingValueKind.Number =>
                        renderer.TrySetBinding(binding.Id, binding.NumericFallback.x),
                    LottieBindingValueKind.Vector2 =>
                        renderer.TrySetBinding(binding.Id, new Vector2(
                            binding.NumericFallback.x,
                            binding.NumericFallback.y)),
                    LottieBindingValueKind.Vector3 =>
                        renderer.TrySetBinding(binding.Id, new Vector3(
                            binding.NumericFallback.x,
                            binding.NumericFallback.y,
                            binding.NumericFallback.z)),
                    LottieBindingValueKind.Vector4 =>
                        renderer.TrySetBinding(binding.Id, binding.NumericFallback),
                    LottieBindingValueKind.Boolean =>
                        renderer.TrySetBinding(binding.Id, binding.BooleanFallback),
                    LottieBindingValueKind.Text =>
                        renderer.TrySetText(binding.Id, binding.TextFallback),
                    _ => false
                };
                if (!applied)
                {
                    throw new InvalidOperationException(
                        $"The importer-prepared {binding.ValueKind} binding '{binding.Id}' " +
                        "could not be applied through the runtime renderer.");
                }
            }
        }

        private void EnsureManagedCapture()
        {
            if (captureCamera != null)
                return;
            cameraObject = new GameObject("Lottie verification camera")
            {
                hideFlags = HideFlags.HideAndDontSave
            };
            captureCamera = cameraObject.AddComponent<Camera>();
            captureCamera.enabled = false;
            captureCamera.clearFlags = CameraClearFlags.SolidColor;
            captureCamera.backgroundColor = Color.clear;
            captureCamera.orthographic = true;
            captureCamera.orthographicSize = Height / 200f;
            captureCamera.aspect = Width / (float)Height;
            captureCamera.nearClipPlane = 0.1f;
            captureCamera.farClipPlane = 20f;
            captureCamera.allowHDR = false;
            captureCamera.allowMSAA = false;
            cameraObject.transform.position = CaptureOrigin + new Vector3(0f, 0f, -10f);

            renderTarget = new RenderTexture(
                Width,
                Height,
                24,
                RenderTextureFormat.ARGB32,
                RenderTextureReadWrite.Linear)
            {
                name = "Lottie verification target",
                hideFlags = HideFlags.HideAndDontSave,
                antiAliasing = 1,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            if (!renderTarget.Create())
                throw new InvalidOperationException("Unity could not create the managed verification target.");
            captureCamera.targetTexture = renderTarget;
            sourceReadback = CreateReadback("Lottie verification original readback");
            candidateReadback = CreateReadback("Lottie verification candidate readback");
        }

        private Texture2D CreateReadback(string name)
        {
            return new Texture2D(Width, Height, TextureFormat.RGBA32, false, true)
            {
                name = name,
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
        }

        private void CaptureManaged(LottieRenderer renderer, int layer, Texture2D readback)
        {
            if (renderer == null || readback == null)
                throw new InvalidOperationException("Managed capture resources are incomplete.");
            captureCamera.cullingMask = 1 << layer;
            RenderTexture previous = RenderTexture.active;
            try
            {
                captureCamera.Render();
                RenderTexture.active = renderTarget;
                readback.ReadPixels(new Rect(0f, 0f, Width, Height), 0, 0, false);
                readback.Apply(false, false);
                var pixels = readback.GetRawTextureData<Color32>();
                for (var index = 0; index < pixels.Length; index++)
                    pixels[index] = CanonicalStraight(pixels[index], true);
            }
            finally
            {
                RenderTexture.active = previous;
            }
        }

        private Texture2D RequireNativeTexture(LottieRenderer renderer, string label)
        {
            if (renderer?.OutputTexture is not Texture2D texture)
            {
                throw new InvalidOperationException(
                    $"The {label} Native renderer did not expose a readable RGBA texture.");
            }
            Vector2Int expected = CaptureSize(LottieBackendPreference.Native);
            if (texture.width != expected.x || texture.height != expected.y ||
                texture.format != TextureFormat.RGBA32)
            {
                throw new InvalidOperationException(
                    $"The {label} Native renderer produced {texture.width}x{texture.height} " +
                    $"{texture.format}, expected {expected.x}x{expected.y} RGBA32.");
            }
            return texture;
        }

        private void CopyNativeForDisplay(Texture2D texture, Color32[] destination)
        {
            var source = texture.GetRawTextureData<Color32>();
            for (var y = 0; y < texture.height; y++)
            {
                int sourceRow = y * texture.width;
                int destinationRow = (texture.height - 1 - y) * texture.width;
                for (var x = 0; x < texture.width; x++)
                {
                    destination[destinationRow + x] =
                        CanonicalStraight(source[sourceRow + x], false);
                }
            }
        }

        private static Color32 CanonicalStraight(Color32 pixel, bool premultiplied)
        {
            if (pixel.a == 0)
                return pixel;
            if (!premultiplied || pixel.a == 255)
                return pixel;
            return new Color32(
                Unpremultiply(pixel.r, pixel.a),
                Unpremultiply(pixel.g, pixel.a),
                Unpremultiply(pixel.b, pixel.a),
                pixel.a);
        }

        private static byte Unpremultiply(byte channel, byte alpha)
        {
            int straight = (channel * 255 + alpha / 2) / alpha;
            return (byte)Math.Min(255, straight);
        }

        private static Color32 Heatmap(int error)
        {
            if (error <= 0)
                return new Color32(0, 0, 0, 255);
            if (error < 64)
                return new Color32(0, (byte)(error * 4), 255, 255);
            if (error < 128)
                return new Color32((byte)((error - 64) * 4), 255, (byte)(255 - (error - 64) * 4), 255);
            return new Color32(255, (byte)Math.Max(0, 255 - (error - 128) * 2), 0, 255);
        }

        private void ThrowIfDisposed()
        {
            if (disposed)
                throw new ObjectDisposedException(nameof(LottieOptimizationComparisonSession));
        }

        public void Dispose()
        {
            if (disposed)
                return;
            disposed = true;
            if (captureCamera != null)
                captureCamera.targetTexture = null;
            if (sourceObject != null)
                UnityEngine.Object.DestroyImmediate(sourceObject);
            if (candidateObject != null)
                UnityEngine.Object.DestroyImmediate(candidateObject);
            if (cameraObject != null)
                UnityEngine.Object.DestroyImmediate(cameraObject);
            if (sourceReadback != null)
                UnityEngine.Object.DestroyImmediate(sourceReadback);
            if (candidateReadback != null)
                UnityEngine.Object.DestroyImmediate(candidateReadback);
            if (renderTarget != null)
            {
                renderTarget.Release();
                UnityEngine.Object.DestroyImmediate(renderTarget);
            }
            if (sourceAsset != null)
                UnityEngine.Object.DestroyImmediate(sourceAsset);
            if (candidateAsset != null)
                UnityEngine.Object.DestroyImmediate(candidateAsset);
            sourceObject = null;
            candidateObject = null;
            cameraObject = null;
            sourceRenderer = null;
            candidateRenderer = null;
            captureCamera = null;
            sourceReadback = null;
            candidateReadback = null;
            renderTarget = null;
            sourceAsset = null;
            candidateAsset = null;
        }

        private struct DifferenceAccumulator
        {
            private readonly int pixelCount;
            private int maximum;
            private long changed;
            private long absoluteError;

            internal DifferenceAccumulator(int pixelCount)
            {
                this.pixelCount = pixelCount;
                maximum = 0;
                changed = 0;
                absoluteError = 0;
            }

            internal void Add(Color32 source, Color32 candidate)
            {
                int red = Math.Abs(source.r - candidate.r);
                int green = Math.Abs(source.g - candidate.g);
                int blue = Math.Abs(source.b - candidate.b);
                int alpha = Math.Abs(source.a - candidate.a);
                int pixelMaximum = Math.Max(Math.Max(red, green), Math.Max(blue, alpha));
                maximum = Math.Max(maximum, pixelMaximum);
                if (pixelMaximum != 0)
                    changed++;
                absoluteError = checked(absoluteError + red + green + blue + alpha);
            }

            internal LottieOptimizationFrameDifference Finish()
            {
                return new LottieOptimizationFrameDifference(
                    maximum / 255f,
                    changed,
                    pixelCount,
                    pixelCount > 0 ? changed * 100f / pixelCount : 0f,
                    pixelCount > 0 ? absoluteError / (pixelCount * 4f * 255f) : 0f);
            }
        }
    }
}
