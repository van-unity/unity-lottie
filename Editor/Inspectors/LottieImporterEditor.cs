using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace BabyCheese.Lottie.Editor
{
    [CustomEditor(typeof(LottieImporter))]
    internal sealed class LottieImporterEditor : ScriptedImporterEditor
    {
        private static readonly Dictionary<string, string> TrackedUndoFingerprints =
            new(StringComparer.Ordinal);

        private bool inspectMissingFontSlots;
        private bool showOptimizationDetails;
        private string currentnessFingerprint = string.Empty;
        private string dependencyFingerprintCacheKey = string.Empty;
        private string dependencyFingerprintCacheValue = string.Empty;
        private bool cachedReportCurrent = true;
        private string currentnessFailure = string.Empty;

        static LottieImporterEditor()
        {
            Undo.undoRedoPerformed -= ReimportTrackedUndoChanges;
            Undo.undoRedoPerformed += ReimportTrackedUndoChanges;
        }

        // The imported object contains large baked buffers that must not be materialized just
        // because its importer settings are visible.
        public override bool showImportedObject => false;

        protected override bool useAssetDrawPreview => false;

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            SerializedProperty fontMapProperty = serializedObject.FindProperty("fontMap");
            SerializedProperty nativeRenderScaleProperty =
                serializedObject.FindProperty("nativeRenderScale");
            EditorGUILayout.PropertyField(nativeRenderScaleProperty);
            EditorGUILayout.PropertyField(fontMapProperty);
            serializedObject.ApplyModifiedProperties();

            if (targets.Length == 1 && target is LottieImporter importer)
            {
                DrawEmbeddedStateMachines(importer);
                DrawOptimization(importer);
                DrawMissingFontSlots(importer, fontMapProperty);
            }
            else
            {
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("Optimization", EditorStyles.boldLabel);
                EditorGUILayout.HelpBox(
                    "Optimization actions are transactional per source. Select one Lottie asset " +
                    "to Analyze, Optimize, Compare, restore Original, or Export. Apply/Revert " +
                    "for shared importer fields remains available below.",
                    MessageType.Info);
            }

            ApplyRevertGUI();
        }

        private static void DrawEmbeddedStateMachines(LottieImporter importer)
        {
            LottieAsset main = AssetDatabase.LoadAssetAtPath<LottieAsset>(importer.assetPath);
            if (main == null || main.EmbeddedControllers.Length == 0)
                return;

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Embedded State Machines", EditorStyles.boldLabel);
            ReadOnlySpan<LottieAnimatorController> controllers = main.EmbeddedControllers;
            for (var index = 0; index < controllers.Length; index++)
            {
                LottieAnimatorController controller = controllers[index];
                if (controller == null)
                    continue;
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    string initial = controller.IsManifestInitial ? "  •  Initial" : string.Empty;
                    EditorGUILayout.LabelField(
                        $"{controller.MachineName}{initial}",
                        EditorStyles.boldLabel);
                    EditorGUILayout.LabelField("ID", controller.MachineId);
                    bool valid = controller.TryValidate(out string failure);
                    EditorGUILayout.LabelField(
                        "Status",
                        valid
                            ? controller.IsRunnable ? "Runnable" : "Valid • Runtime unavailable"
                            : "Invalid");
                    if (!valid)
                        EditorGUILayout.HelpBox(failure, MessageType.Error);
                    else if (!controller.IsRunnable)
                        EditorGUILayout.HelpBox(controller.ExecutionDiagnostic, MessageType.Info);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button("Open"))
                            LottieAnimatorWindow.Open(controller);
                        if (GUILayout.Button("Extract Editable Copy…"))
                            LottieAnimatorWindow.ExtractEditableCopyWithDialog(controller);
                    }
                }
            }
        }

        private static void ReimportTrackedUndoChanges()
        {
            var paths = new string[TrackedUndoFingerprints.Count];
            TrackedUndoFingerprints.Keys.CopyTo(paths, 0);
            for (var index = 0; index < paths.Length; index++)
            {
                string path = paths[index];
                var current = AssetImporter.GetAtPath(path) as LottieImporter;
                if (current == null)
                    continue;
                string currentFingerprint = EditorJsonUtility.ToJson(current);
                if (string.Equals(
                        currentFingerprint,
                        TrackedUndoFingerprints[path],
                        StringComparison.Ordinal))
                {
                    continue;
                }
                current.SaveAndReimport();
                current = AssetImporter.GetAtPath(path) as LottieImporter;
                if (current != null)
                    TrackedUndoFingerprints[path] = EditorJsonUtility.ToJson(current);
            }
        }

        private void DrawOptimization(LottieImporter importer)
        {
            LottieOptimizationReport report = importer.OptimizationReport;
            bool reportCurrent = IsReportCurrent(importer, report);
            LottieOptimizationStatus displayedStatus =
                report.Status != LottieOptimizationStatus.Original && !reportCurrent
                    ? LottieOptimizationStatus.OptimizationOutdated
                    : report.Status;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Optimization", EditorStyles.boldLabel);

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField(
                    StatusLabel(displayedStatus),
                    EditorStyles.boldLabel);
                EditorGUILayout.LabelField(
                    "Current import mode",
                    displayedStatus == LottieOptimizationStatus.OptimizationOutdated
                        ? "Original (stored proof is outdated)"
                        : importer.OptimizationMode == LottieOptimizationMode.Off
                        ? "Original (Off)"
                        : importer.OptimizationMode.ToString());
                EditorGUILayout.LabelField(
                    "Verification",
                    VerificationLabel(report));
                DrawSizeRow(report);
                DrawStatusExplanation(displayedStatus, report, currentnessFailure);
            }

            DrawMetrics(report.BeforeMetrics, report.AfterMetrics);

            if (report.AppliedOptimizations.Count > 0 ||
                report.SkippedOptimizations.Count > 0 ||
                report.Warnings.Count > 0 ||
                report.VisualStatistics.ComparedPixelCount > 0)
            {
                showOptimizationDetails = EditorGUILayout.Foldout(
                    showOptimizationDetails,
                    "Pass details and limits",
                    true);
                if (showOptimizationDetails)
                    DrawOptimizationDetails(report);
            }

            bool hasPendingImporterChanges = HasModified();
            if (hasPendingImporterChanges)
            {
                EditorGUILayout.HelpBox(
                    "Apply or Revert the pending Native Render Scale or Font Map change before " +
                    "running an optimization action. This keeps the two importer transactions separate.",
                    MessageType.Info);
            }
            using (new EditorGUI.DisabledScope(hasPendingImporterChanges))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Analyze"))
                        RunAnalysis(importer);
                    if (GUILayout.Button("Optimize Safely"))
                    {
                        LottieOptimizationSettings settings =
                            importer.CreateOptimizationSettings(LottieOptimizationMode.Safe);
                        RunOptimization(
                            importer,
                            settings,
                            0,
                            0f);
                    }
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Advanced Optimization…"))
                        LottieAdvancedOptimizationWindow.Open(importer);
                    using (new EditorGUI.DisabledScope(
                               importer.OptimizationMode == LottieOptimizationMode.Off))
                    {
                        if (GUILayout.Button("Use Original"))
                            UseOriginal(importer);
                    }
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    bool canUseCandidate = importer.OptimizationMode !=
                                               LottieOptimizationMode.Off &&
                                           reportCurrent &&
                                           report.VerificationPassed &&
                                           report.Status == LottieOptimizationStatus.Optimized;
                    using (new EditorGUI.DisabledScope(!canUseCandidate))
                    {
                        if (GUILayout.Button("Compare…"))
                            OpenComparison(importer);
                        if (GUILayout.Button("Export Optimized Copy…"))
                            ExportOptimizedCopy(importer);
                    }
                }
            }
        }

        private static string StatusLabel(LottieOptimizationStatus status)
        {
            return status switch
            {
                LottieOptimizationStatus.Original => "Original",
                LottieOptimizationStatus.AnalysisAvailable => "Analysis available",
                LottieOptimizationStatus.Optimized => "Optimized",
                LottieOptimizationStatus.OptimizationOutdated => "Optimization outdated",
                LottieOptimizationStatus.VerificationFailed => "Verification failed",
                LottieOptimizationStatus.UnsupportedForOptimization =>
                    "Unsupported for optimization",
                _ => status.ToString()
            };
        }

        private static string VerificationLabel(LottieOptimizationReport report)
        {
            if (report.VerificationStrength == LottieVerificationStrength.None)
                return "Not verified";
            string scope = report.VerificationMode == LottieVerificationMode.Full
                ? "Full (every integer source frame)"
                : "Quick (sampled)";
            return $"{scope} — {report.VerificationStrength}";
        }

        private static void DrawSizeRow(LottieOptimizationReport report)
        {
            if (report.OriginalByteSize <= 0)
                return;
            string after = EditorUtility.FormatBytes(report.OptimizedByteSize);
            string before = EditorUtility.FormatBytes(report.OriginalByteSize);
            long saved = Math.Max(0L, report.OriginalByteSize - report.OptimizedByteSize);
            string suffix = saved > 0
                ? $" (−{EditorUtility.FormatBytes(saved)})"
                : string.Empty;
            EditorGUILayout.LabelField("Runtime JSON", $"{before} → {after}{suffix}");
        }

        private static void DrawStatusExplanation(
            LottieOptimizationStatus displayedStatus,
            LottieOptimizationReport report,
            string currentnessFailure)
        {
            string message = displayedStatus switch
            {
                LottieOptimizationStatus.Original =>
                    "Optimization is Off. Analyze is read-only and never changes the source or active runtime data.",
                LottieOptimizationStatus.AnalysisAvailable =>
                    "The source remains Original. Review the work metrics, then choose Safe or Advanced optimization.",
                LottieOptimizationStatus.Optimized =>
                    report.VerificationMode == LottieVerificationMode.Full
                        ? "The current candidate passed every authored integer frame on the reported backend paths."
                        : "The current candidate passed deterministic sampled verification; this is not a full-frame claim.",
                LottieOptimizationStatus.OptimizationOutdated =>
                    "The source, a resolved resource, the optimizer version, or a setting changed. Original is imported until verification runs again.",
                LottieOptimizationStatus.VerificationFailed =>
                    "The candidate was rejected or could not be verified. The last valid import remains active.",
                LottieOptimizationStatus.UnsupportedForOptimization =>
                    "No useful fail-closed transformation is available for this input. See skipped passes below.",
                _ => string.Empty
            };
            if (displayedStatus == LottieOptimizationStatus.OptimizationOutdated &&
                !string.IsNullOrEmpty(currentnessFailure))
            {
                message += " Currentness check: " + currentnessFailure;
            }
            if (!string.IsNullOrEmpty(message))
            {
                MessageType type = displayedStatus is
                    LottieOptimizationStatus.VerificationFailed or
                    LottieOptimizationStatus.OptimizationOutdated
                    ? MessageType.Warning
                    : MessageType.Info;
                EditorGUILayout.HelpBox(message, type);
            }
        }

        private bool IsReportCurrent(
            LottieImporter importer,
            LottieOptimizationReport report)
        {
            if (report.Status == LottieOptimizationStatus.Original ||
                string.IsNullOrEmpty(importer.OptimizationInputHash))
            {
                currentnessFailure = string.Empty;
                return true;
            }

            string fingerprint;
            try
            {
                LottieOptimizationMode reportMode = importer.OptimizationMode ==
                    LottieOptimizationMode.Off
                    ? report.Mode == LottieOptimizationMode.Performance
                        ? LottieOptimizationMode.Performance
                        : LottieOptimizationMode.Safe
                    : importer.OptimizationMode;
                string dependencyCacheKey =
                    importer.ComputeCurrentOptimizationDependencyCacheKey();
                if (!string.Equals(
                        dependencyCacheKey,
                        dependencyFingerprintCacheKey,
                        StringComparison.Ordinal))
                {
                    string dependencyFingerprint =
                        importer.ComputeCurrentOptimizationDependencyFingerprint();
                    dependencyFingerprintCacheKey = dependencyCacheKey;
                    dependencyFingerprintCacheValue = dependencyFingerprint;
                }
                fingerprint = string.Concat(
                    dependencyFingerprintCacheValue,
                    "|",
                    importer.OptimizationDependencyFingerprint,
                    "|",
                    importer.OptimizationMode.ToString(),
                    "|",
                    report.Status.ToString(),
                    "|",
                    report.SourceHash,
                    "|",
                    report.SettingsHash,
                    "|",
                    report.OptimizerVersion,
                    "|",
                    LottieOptimizer.ComputeSettingsHash(
                        importer.CreateOptimizationSettings(reportMode)),
                    "|",
                    importer.MaximumPerChannelError.ToString(
                        System.Globalization.CultureInfo.InvariantCulture),
                    "|",
                    importer.MaximumChangedPixelPercentage.ToString(
                        "R",
                        System.Globalization.CultureInfo.InvariantCulture));
            }
            catch (Exception exception) when (IsExpectedOptimizationFailure(exception))
            {
                currentnessFailure = exception.Message;
                return false;
            }
            if (string.Equals(
                    fingerprint,
                    currentnessFingerprint,
                    StringComparison.Ordinal))
            {
                return cachedReportCurrent;
            }

            currentnessFingerprint = fingerprint;
            try
            {
                cachedReportCurrent = importer.HasCurrentStoredOptimizationReport();
                currentnessFailure = cachedReportCurrent
                    ? string.Empty
                    : "source/dependency content, optimizer version, settings, or proof hash differs";
            }
            catch (Exception exception) when (IsExpectedOptimizationFailure(exception))
            {
                cachedReportCurrent = false;
                currentnessFailure = exception.Message;
            }
            return cachedReportCurrent;
        }

        private static void DrawMetrics(
            LottieOptimizationMetrics before,
            LottieOptimizationMetrics after)
        {
            EditorGUILayout.Space(2f);
            EditorGUILayout.LabelField("Structural work", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(string.Empty, GUILayout.MinWidth(120f));
                EditorGUILayout.LabelField("Before", EditorStyles.miniBoldLabel, GUILayout.Width(64f));
                EditorGUILayout.LabelField("After", EditorStyles.miniBoldLabel, GUILayout.Width(64f));
                EditorGUILayout.LabelField("Removed", EditorStyles.miniBoldLabel, GUILayout.Width(64f));
            }
            DrawMetric("Animations", before.Animations, after.Animations);
            DrawMetric("Layers", before.Layers, after.Layers);
            DrawMetric("Assets / resources", before.Assets, after.Assets);
            DrawMetric("Keyframes", before.Keyframes, after.Keyframes);
            DrawMetric("Path vertices", before.PathVertices, after.PathVertices);
            DrawMetric("Path segments", before.PathSegments, after.PathSegments);
            DrawMetric("Images", before.Images, after.Images);
            DrawMetric("Masks / mattes", before.MasksAndMattes, after.MasksAndMattes);
            DrawMetric("Effects", before.Effects, after.Effects);
            DrawMetric("Precompositions", before.Precompositions, after.Precompositions);
        }

        private static void DrawMetric(string label, int before, int after)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(label, GUILayout.MinWidth(120f));
                EditorGUILayout.LabelField(before.ToString(), GUILayout.Width(64f));
                EditorGUILayout.LabelField(after.ToString(), GUILayout.Width(64f));
                EditorGUILayout.LabelField(Math.Max(0, before - after).ToString(), GUILayout.Width(64f));
            }
        }

        private static void DrawOptimizationDetails(LottieOptimizationReport report)
        {
            DrawVerificationEvidence(report);
            DrawMessages("Applied", report.AppliedOptimizations, MessageType.Info);
            DrawMessages("Skipped", report.SkippedOptimizations, MessageType.Info);
            DrawMessages("Warnings", report.Warnings, MessageType.Warning);
            EditorGUILayout.HelpBox(
                "License not evaluated. Optimize or export only content you own or are licensed " +
                "to modify; an optimized derivative remains governed by the source license.",
                MessageType.Warning);
        }

        private static void DrawVerificationEvidence(LottieOptimizationReport report)
        {
            LottieVisualVerificationStatistics statistics = report.VisualStatistics;
            if (statistics.ComparedPixelCount <= 0)
                return;
            EditorGUILayout.LabelField("Rendered evidence", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(
                "Frames",
                $"{statistics.VerifiedFrameCount:N0} / {statistics.TotalFrameCount:N0}");
            EditorGUILayout.LabelField(
                "Maximum channel error",
                $"{statistics.MaximumPerChannelError * 255f:0.###} / 255 " +
                $"(allowed {report.AllowedMaximumPerChannelError * 255f:0.###} / 255)");
            EditorGUILayout.LabelField(
                "Changed pixels",
                $"{statistics.ChangedPixelCount:N0} / {statistics.ComparedPixelCount:N0} " +
                $"({statistics.ChangedPixelPercentage:0.####}% aggregate; " +
                $"{statistics.MaximumChangedPixelPercentage:0.####}% maximum capture; " +
                $"allowed {report.AllowedChangedPixelPercentage:0.####}%)");
            EditorGUILayout.LabelField(
                "Mean absolute error",
                $"{statistics.MeanAbsoluteError:0.######} aggregate; " +
                $"{statistics.MaximumMeanAbsoluteError:0.######} maximum capture " +
                $"(allowed {report.AllowedMeanAbsoluteError:0.######})");
            EditorGUILayout.LabelField(
                "Worst frame",
                $"{statistics.WorstFrame:N0} at {statistics.WorstTimeSeconds:0.###} s");
        }

        private static void DrawMessages(
            string heading,
            IReadOnlyList<string> messages,
            MessageType type)
        {
            if (messages.Count == 0)
                return;
            var text = new StringBuilder(heading).Append(':');
            for (var index = 0; index < messages.Count; index++)
                text.Append("\n• ").Append(messages[index]);
            EditorGUILayout.HelpBox(text.ToString(), type);
        }

        private static void RunAnalysis(LottieImporter importer)
        {
            LottieOptimizationMode mode = importer.OptimizationReport.Mode ==
                LottieOptimizationMode.Performance
                ? LottieOptimizationMode.Performance
                : LottieOptimizationMode.Safe;
            LottieOptimizationSettings settings = importer.CreateOptimizationSettings(mode);
            try
            {
                if (!TryPrepare(
                        importer,
                        settings,
                        true,
                        out byte[] sourceBytes,
                        out LottieContainerContent container,
                        out byte[][] resolvedJson,
                        out LottieOptimizationResult[] results,
                        out string inputHash,
                        out string dependencyFingerprint,
                        out bool cancelled))
                {
                    if (!cancelled)
                    {
                        EditorUtility.DisplayDialog(
                            "Lottie optimization analysis",
                            "The source could not be analyzed. See the Console for the precise import diagnostic.",
                            "OK");
                    }
                    return;
                }

                LottieOptimizationReport report = CombineReports(
                    container,
                    results,
                    inputHash,
                    LottieOptimizationStatus.AnalysisAvailable,
                    LottieVerificationStrength.None,
                    false,
                    default);
                if (importer.OptimizationMode != LottieOptimizationMode.Off)
                {
                    Debug.Log(
                        $"Lottie analysis '{importer.assetPath}' completed without changing the " +
                        $"active {importer.OptimizationMode} proof: " +
                        $"{report.BeforeMetrics.PathVertices} → " +
                        $"{report.AfterMetrics.PathVertices} path vertices, " +
                        $"{report.BeforeMetrics.Keyframes} → " +
                        $"{report.AfterMetrics.Keyframes} keyframes.",
                        importer);
                    EditorUtility.DisplayDialog(
                        "Analysis complete",
                        "The active verified optimization was left unchanged. Its inspector report " +
                        "already describes the imported candidate; the fresh prospective analysis " +
                        "was written to the Console.",
                        "OK");
                    return;
                }
                CommitImporterMutation(
                    importer,
                    "Analyze Lottie optimization",
                    current => current.StoreAnalysis(
                        inputHash,
                        report,
                        settings,
                        dependencyFingerprint));
                Debug.Log(
                    $"Lottie analysis '{importer.assetPath}': {sourceBytes.Length} source bytes; " +
                    $"{resolvedJson.Length} animation{(resolvedJson.Length == 1 ? string.Empty : "s")}.",
                    importer);
                GUIUtility.ExitGUI();
            }
            catch (Exception exception) when (IsExpectedOptimizationFailure(exception))
            {
                Debug.LogError(
                    $"Lottie analysis '{importer.assetPath}' failed without changing importer state: " +
                    exception.Message,
                    importer);
                EditorUtility.DisplayDialog(
                    "Lottie optimization analysis failed",
                    exception.Message,
                    "OK");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        private static bool TryPrepare(
            LottieImporter importer,
            in LottieOptimizationSettings settings,
            bool analysisOnly,
            out byte[] sourceBytes,
            out LottieContainerContent container,
            out byte[][] resolvedJson,
            out LottieOptimizationResult[] results,
            out string inputHash,
            out string dependencyFingerprint,
            out bool cancelled)
        {
            sourceBytes = Array.Empty<byte>();
            container = null;
            resolvedJson = Array.Empty<byte[]>();
            results = Array.Empty<LottieOptimizationResult>();
            inputHash = string.Empty;
            dependencyFingerprint = string.Empty;
            cancelled = false;

            string extension = Path.GetExtension(importer.assetPath);
            sourceBytes = ReadOptimizationSourceBytes(
                importer.assetPath,
                analysisOnly,
                out cancelled,
                0f,
                0.03f,
                "Reading the source without modifying it");
            if (cancelled)
                return false;
            string progressTitle = analysisOnly
                ? "Analyzing Lottie"
                : "Optimizing Lottie";
            try
            {
                dependencyFingerprint =
                    importer.ComputeOptimizationDependencyFingerprint(
                        sourceBytes,
                        (progress, stage) => EditorUtility.DisplayCancelableProgressBar(
                            progressTitle,
                            stage,
                            0.03f + 0.02f * Mathf.Clamp01(progress)));
                container = LottieContainer.Read(
                    extension,
                    sourceBytes,
                    (progress, stage) => EditorUtility.DisplayCancelableProgressBar(
                        progressTitle,
                        stage,
                        0.05f + 0.1f * Mathf.Clamp01(progress)));
                resolvedJson = new byte[container.Animations.Count][];
                results = new LottieOptimizationResult[container.Animations.Count];
                for (var index = 0; index < container.Animations.Count; index++)
                {
                    float progress = container.Animations.Count == 0
                        ? 0.15f
                        : 0.15f + 0.77f * index / container.Animations.Count;
                    if (EditorUtility.DisplayCancelableProgressBar(
                            progressTitle,
                            $"Preparing animation '{container.Animations[index].Id}'",
                            progress))
                    {
                        cancelled = true;
                        return false;
                    }

                    LottieContainerAnimation animation = container.Animations[index];
                    int animationCount = container.Animations.Count;
                    string animationId = animation.Id;
                    resolvedJson[index] = LottieImporter.ResolveOptimizationInput(
                        extension,
                        importer.assetPath,
                        animation,
                        container,
                        out _,
                        (operationProgress, stage) =>
                        {
                            float local = 0.15f * Mathf.Clamp01(operationProgress);
                            float overall = 0.15f + 0.77f *
                                (index + local) / animationCount;
                            return EditorUtility.DisplayCancelableProgressBar(
                                progressTitle,
                                $"{animationId}: {stage}",
                                overall);
                        });
                    bool hasThemes = container.Themes.Count > 0 || animation.ThemeIds.Count > 0;
                    bool CancelOptimization(float operationProgress, string stage)
                    {
                        float local = 0.15f + 0.85f * Mathf.Clamp01(operationProgress);
                        float overall = 0.15f + 0.77f *
                            (index + local) / animationCount;
                        return EditorUtility.DisplayCancelableProgressBar(
                            progressTitle,
                            $"{animationId}: {stage}",
                            overall);
                    }

                    results[index] = analysisOnly
                        ? LottieOptimizer.Analyze(
                            resolvedJson[index],
                            settings,
                            hasThemes,
                            CancelOptimization)
                        : LottieOptimizer.Optimize(
                            resolvedJson[index],
                            settings,
                            hasThemes,
                            CancelOptimization);
                }

                inputHash = LottieImporter.ComputeOptimizationInputHash(
                    sourceBytes,
                    resolvedJson,
                    importer.GetFontMapDependencyHash(),
                    (progress, stage) => EditorUtility.DisplayCancelableProgressBar(
                        progressTitle,
                        stage,
                        0.92f + 0.03f * Mathf.Clamp01(progress)));
                string currentFingerprint =
                    importer.ComputeCurrentOptimizationDependencyFingerprint(
                        (progress, stage) => EditorUtility.DisplayCancelableProgressBar(
                            progressTitle,
                            stage,
                            0.95f + 0.015f * Mathf.Clamp01(progress)));
                if (!string.Equals(
                        dependencyFingerprint,
                        currentFingerprint,
                        StringComparison.Ordinal))
                {
                    throw new IOException(
                        "The Lottie source or one of its resolved dependencies changed during " +
                        "preparation. No optimization state was committed; run the action again.");
                }
                string currentInputHash = ComputeCurrentResolvedOptimizationInputHash(
                    importer,
                    extension,
                    analysisOnly,
                    progressTitle,
                    out cancelled);
                if (cancelled)
                    return false;
                if (!string.Equals(inputHash, currentInputHash, StringComparison.Ordinal))
                {
                    throw new IOException(
                        "The exact resolved Lottie input changed during preparation. No " +
                        "optimization state was committed; run the action again.");
                }
                return true;
            }
            catch (OperationCanceledException)
            {
                cancelled = true;
                return false;
            }
        }

        private static byte[] ReadOptimizationSourceBytes(
            string path,
            bool analysisOnly,
            out bool cancelled,
            float progressStart,
            float progressSpan,
            string stage)
        {
            cancelled = false;
            using var input = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            if (input.Length > int.MaxValue)
                throw new IOException("The Lottie source is too large to load into an Editor byte array.");
            var bytes = new byte[(int)input.Length];
            var offset = 0;
            while (offset < bytes.Length)
            {
                int read = input.Read(bytes, offset, Math.Min(64 * 1024, bytes.Length - offset));
                if (read == 0)
                    throw new EndOfStreamException("The Lottie source changed while it was being read.");
                offset += read;
                if (EditorUtility.DisplayCancelableProgressBar(
                        analysisOnly ? "Analyzing Lottie" : "Optimizing Lottie",
                        stage,
                        progressStart + (bytes.Length == 0
                            ? progressSpan
                            : progressSpan * offset / bytes.Length)))
                {
                    cancelled = true;
                    return Array.Empty<byte>();
                }
            }
            if (input.ReadByte() >= 0)
                throw new IOException("The Lottie source changed while it was being read.");
            return bytes;
        }

        private static string ComputeCurrentResolvedOptimizationInputHash(
            LottieImporter importer,
            string extension,
            bool analysisOnly,
            string progressTitle,
            out bool cancelled)
        {
            byte[] currentSource = ReadOptimizationSourceBytes(
                importer.assetPath,
                analysisOnly,
                out cancelled,
                0.965f,
                0.005f,
                "Re-reading the source to confirm the exact prepared input");
            if (cancelled)
                return string.Empty;

            LottieContainerContent currentContainer = LottieContainer.Read(
                extension,
                currentSource,
                (progress, stage) => EditorUtility.DisplayCancelableProgressBar(
                    progressTitle,
                    stage,
                    0.97f + 0.01f * Mathf.Clamp01(progress)));
            var currentResolvedJson = new byte[currentContainer.Animations.Count][];
            for (var index = 0; index < currentContainer.Animations.Count; index++)
            {
                int animationIndex = index;
                int animationCount = currentContainer.Animations.Count;
                LottieContainerAnimation animation = currentContainer.Animations[index];
                currentResolvedJson[index] = LottieImporter.ResolveOptimizationInput(
                    extension,
                    importer.assetPath,
                    animation,
                    currentContainer,
                    out _,
                    (progress, stage) => EditorUtility.DisplayCancelableProgressBar(
                        progressTitle,
                        $"Confirming {animation.Id}: {stage}",
                        0.98f + 0.015f *
                        (animationIndex + Mathf.Clamp01(progress)) /
                        Math.Max(1, animationCount)));
            }
            return LottieImporter.ComputeOptimizationInputHash(
                currentSource,
                currentResolvedJson,
                importer.GetFontMapDependencyHash(),
                (progress, stage) => EditorUtility.DisplayCancelableProgressBar(
                    progressTitle,
                    stage,
                    0.995f + 0.005f * Mathf.Clamp01(progress)));
        }

        private static LottieOptimizationReport CombineReports(
            LottieContainerContent container,
            IReadOnlyList<LottieOptimizationResult> results,
            string inputHash,
            LottieOptimizationStatus status,
            LottieVerificationStrength verificationStrength,
            bool verificationPassed,
            in LottieVisualVerificationStatistics statistics,
            string additionalWarning = null)
        {
            if (container == null)
                throw new ArgumentNullException(nameof(container));
            if (results == null || results.Count != container.Animations.Count ||
                results.Count == 0)
            {
                throw new ArgumentException(
                    "Every container animation requires one optimization result.",
                    nameof(results));
            }

            var before = default(LottieOptimizationMetrics);
            var after = default(LottieOptimizationMetrics);
            var applied = new List<string>();
            var skipped = new List<string>();
            var warnings = new List<string>();
            long originalBytes = 0L;
            long optimizedBytes = 0L;
            for (var index = 0; index < results.Count; index++)
            {
                LottieOptimizationReport report = results[index].Report;
                before = AddMetrics(before, report.BeforeMetrics);
                after = AddMetrics(after, report.AfterMetrics);
                originalBytes = checked(originalBytes + report.OriginalByteSize);
                optimizedBytes = checked(optimizedBytes + report.OptimizedByteSize);
                string prefix = results.Count == 1
                    ? string.Empty
                    : $"{container.Animations[index].Id}: ";
                AppendDistinct(applied, report.AppliedOptimizations, prefix);
                AppendDistinct(skipped, report.SkippedOptimizations, prefix);
                AppendDistinct(warnings, report.Warnings, prefix);
            }
            if (!string.IsNullOrWhiteSpace(additionalWarning))
                AppendDistinct(warnings, new[] { additionalWarning }, string.Empty);

            int containerResourceCount = container.PackagedResourceCount;
            before = WithContainerCounts(
                before,
                container.Animations.Count,
                containerResourceCount);
            after = WithContainerCounts(
                after,
                container.Animations.Count,
                containerResourceCount);
            LottieOptimizationReport first = results[0].Report;
            return new LottieOptimizationReport(
                inputHash,
                first.SettingsHash,
                first.OptimizerVersion,
                first.Mode,
                status,
                first.VerificationMode,
                verificationStrength,
                verificationPassed,
                before,
                after,
                checked((int)Math.Min(int.MaxValue, originalBytes)),
                checked((int)Math.Min(int.MaxValue, optimizedBytes)),
                applied.ToArray(),
                skipped.ToArray(),
                warnings.ToArray(),
                statistics,
                first.AllowedMaximumPerChannelError,
                first.AllowedChangedPixelPercentage,
                first.AllowedMeanAbsoluteError);
        }

        private static LottieOptimizationMetrics AddMetrics(
            in LottieOptimizationMetrics left,
            in LottieOptimizationMetrics right)
        {
            return new LottieOptimizationMetrics(
                checked(left.Animations + right.Animations),
                checked(left.Layers + right.Layers),
                checked(left.Assets + right.Assets),
                checked(left.Keyframes + right.Keyframes),
                checked(left.PathVertices + right.PathVertices),
                checked(left.PathSegments + right.PathSegments),
                checked(left.Images + right.Images),
                checked(left.MasksAndMattes + right.MasksAndMattes),
                checked(left.Effects + right.Effects),
                checked(left.Precompositions + right.Precompositions));
        }

        private static LottieOptimizationMetrics WithContainerCounts(
            in LottieOptimizationMetrics metrics,
            int animationCount,
            int containerResourceCount)
        {
            return new LottieOptimizationMetrics(
                animationCount,
                metrics.Layers,
                checked(metrics.Assets + containerResourceCount),
                metrics.Keyframes,
                metrics.PathVertices,
                metrics.PathSegments,
                metrics.Images,
                metrics.MasksAndMattes,
                metrics.Effects,
                metrics.Precompositions);
        }

        private static void AppendDistinct(
            List<string> destination,
            IReadOnlyList<string> source,
            string prefix)
        {
            for (var index = 0; index < source.Count; index++)
            {
                string value = prefix + source[index];
                if (!destination.Contains(value))
                    destination.Add(value);
            }
        }

        private static bool IsExpectedOptimizationFailure(Exception exception)
        {
            return exception is FormatException ||
                   exception is Newtonsoft.Json.JsonException ||
                   exception is ArgumentException ||
                   exception is InvalidOperationException ||
                   exception is IOException ||
                   exception is UnauthorizedAccessException ||
                   exception is OverflowException;
        }

        private static void CommitImporterMutation(
            LottieImporter importer,
            string undoName,
            Action<LottieImporter> mutation)
        {
            if (importer == null)
                throw new ArgumentNullException(nameof(importer));
            if (mutation == null)
                throw new ArgumentNullException(nameof(mutation));
            string assetPath = importer.assetPath;
            string priorState = EditorJsonUtility.ToJson(importer);
            Undo.RecordObject(importer, undoName);
            try
            {
                mutation(importer);
                LottieOptimizationMode expectedMode = importer.OptimizationMode;
                LottieOptimizationStatus expectedStatus =
                    importer.OptimizationReport.Status;
                string expectedInputHash = importer.OptimizationInputHash;
                EditorUtility.SetDirty(importer);
                importer.SaveAndReimport();
                ValidateCommittedImporterState(
                    assetPath,
                    expectedMode,
                    expectedStatus,
                    expectedInputHash);
                var committed = AssetImporter.GetAtPath(assetPath) as LottieImporter;
                if (committed != null)
                {
                    TrackedUndoFingerprints[assetPath] =
                        EditorJsonUtility.ToJson(committed);
                }
            }
            catch (Exception commitFailure)
            {
                try
                {
                    var current = AssetImporter.GetAtPath(assetPath) as LottieImporter;
                    if (current == null)
                    {
                        throw new InvalidOperationException(
                            $"The Lottie importer at '{assetPath}' is unavailable for rollback.");
                    }
                    EditorJsonUtility.FromJsonOverwrite(priorState, current);
                    EditorUtility.SetDirty(current);
                    current.SaveAndReimport();
                    ValidateRestoredImporterState(assetPath);
                }
                catch (Exception rollbackFailure)
                {
                    throw new InvalidOperationException(
                        "The optimization action failed and its importer rollback also failed. " +
                        "The source file was not written; inspect the importer diagnostics before continuing. " +
                        "Commit cause: " + commitFailure.Message +
                        " Rollback cause: " + rollbackFailure.Message,
                        new AggregateException(commitFailure, rollbackFailure));
                }
                throw new InvalidOperationException(
                    "The optimization action failed during reimport. The prior importer state was " +
                    "restored. Cause: " + commitFailure.Message,
                    commitFailure);
            }
        }

        private static void ValidateCommittedImporterState(
            string assetPath,
            LottieOptimizationMode expectedMode,
            LottieOptimizationStatus expectedStatus,
            string expectedInputHash)
        {
            var committed = AssetImporter.GetAtPath(assetPath) as LottieImporter;
            if (committed == null)
                throw new InvalidOperationException("The committed Lottie importer could not be reloaded.");
            if (committed.OptimizationMode != expectedMode ||
                committed.OptimizationReport.Status != expectedStatus)
            {
                throw new InvalidOperationException(
                    "The reloaded importer did not retain the requested optimization state.");
            }
            if (expectedStatus != LottieOptimizationStatus.Original &&
                (!string.Equals(
                     committed.OptimizationInputHash,
                     expectedInputHash,
                     StringComparison.Ordinal) ||
                 !committed.HasCurrentStoredOptimizationReport()))
            {
                throw new InvalidOperationException(
                    "The source or a resolved dependency changed before the importer commit " +
                    "completed; the prepared optimization report is already outdated.");
            }

            UnityEngine.Object[] imported = AssetDatabase.LoadAllAssetsAtPath(assetPath);
            var lottieAssets = 0;
            for (var index = 0; index < imported.Length; index++)
            {
                if (imported[index] is not LottieAsset asset)
                    continue;
                lottieAssets++;
                if (!asset.IsValid)
                {
                    throw new InvalidOperationException(
                        $"Reimport produced an invalid animation '{asset.name}': " +
                        asset.ImportDiagnostic);
                }
                if (asset.Optimization.Status != expectedStatus)
                {
                    throw new InvalidOperationException(
                        $"Reimported animation '{asset.name}' reported " +
                        $"{asset.Optimization.Status}, expected {expectedStatus}.");
                }
                if (expectedStatus == LottieOptimizationStatus.Optimized &&
                    !string.Equals(
                        asset.Optimization.SourceHash,
                        expectedInputHash,
                        StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(
                        $"Reimported animation '{asset.name}' did not retain the aggregate proof hash.");
                }
            }
            if (lottieAssets == 0)
                throw new InvalidOperationException("Reimport did not produce a LottieAsset.");
        }

        private static void ValidateRestoredImporterState(string assetPath)
        {
            UnityEngine.Object[] imported = AssetDatabase.LoadAllAssetsAtPath(assetPath);
            var lottieAssets = 0;
            for (var index = 0; index < imported.Length; index++)
            {
                if (imported[index] is not LottieAsset asset)
                    continue;
                lottieAssets++;
                if (!asset.IsValid)
                {
                    throw new InvalidOperationException(
                        $"Rollback reimport produced an invalid animation '{asset.name}': " +
                        asset.ImportDiagnostic);
                }
            }
            if (lottieAssets == 0)
                throw new InvalidOperationException("Rollback reimport did not restore a LottieAsset.");
        }

        internal static void RunOptimization(
            LottieImporter importer,
            in LottieOptimizationSettings settings,
            int allowedMaximumPerChannelError,
            float allowedChangedPixelPercentage)
        {
            try
            {
                if (settings.Mode == LottieOptimizationMode.Off)
                    throw new ArgumentException("Choose Safe or Performance optimization.", nameof(settings));
                if (!TryPrepare(
                        importer,
                        settings,
                        false,
                        out _,
                        out LottieContainerContent container,
                        out byte[][] resolvedJson,
                        out LottieOptimizationResult[] results,
                        out string inputHash,
                        out string dependencyFingerprint,
                        out bool cancelled))
                {
                    if (!cancelled)
                    {
                        EditorUtility.DisplayDialog(
                            "Lottie optimization",
                            "The candidate could not be prepared. The importer was not changed.",
                            "OK");
                    }
                    return;
                }

                bool anyChanged = false;
                for (var index = 0; index < results.Length; index++)
                    anyChanged |= results[index].Changed;
                if (!anyChanged)
                {
                    LottieOptimizationReport unavailable = CombineReports(
                        container,
                        results,
                        inputHash,
                        LottieOptimizationStatus.UnsupportedForOptimization,
                        LottieVerificationStrength.None,
                        false,
                        default,
                        "No useful payload or rendering-work reduction was available; Original remains active.");
                    if (importer.OptimizationMode == LottieOptimizationMode.Off)
                    {
                        LottieOptimizationSettings inactiveSettings = settings;
                        CommitImporterMutation(
                            importer,
                            "Record Lottie optimization analysis",
                            current => current.StoreAnalysis(
                                inputHash,
                                unavailable,
                                inactiveSettings,
                                dependencyFingerprint));
                        GUIUtility.ExitGUI();
                    }
                    EditorUtility.DisplayDialog(
                        "No useful optimization",
                        "The fail-closed passes found no useful change. Review the skipped-pass reasons in the inspector.",
                        "OK");
                    return;
                }

                float normalizedChannelError = settings.Mode == LottieOptimizationMode.Safe
                    ? 0f
                    : Mathf.Clamp(allowedMaximumPerChannelError, 0, 255) / 255f;
                float changedPixelLimit = settings.Mode == LottieOptimizationMode.Safe
                    ? 0f
                    : Mathf.Clamp(allowedChangedPixelPercentage, 0f, 100f);
                var thresholds = new LottieOptimizationVerificationThresholds(
                    normalizedChannelError,
                    changedPixelLimit,
                    normalizedChannelError);
                var verified = new LottieOptimizationResult[results.Length];
                bool verificationCancelled = false;
                // One expression sample budget per prepared side, consumed across the
                // whole container in import order, mirroring OnImportAsset.
                var sourceExpressionBudget = LottieImporter.MaximumExpressionSampleWork;
                var candidateExpressionBudget = LottieImporter.MaximumExpressionSampleWork;
                for (var index = 0; index < results.Length; index++)
                {
                    LottieOptimizationResult result = results[index];
                    JObject sourceRoot = JObject.Parse(Encoding.UTF8.GetString(resolvedJson[index]));
                    JObject candidateRoot = JObject.Parse(
                        Encoding.UTF8.GetString(result.JsonUtf8));
                    LottieContainerAnimation animation = container.Animations[index];
                    int animationIndex = index;
                    LottieOptimizationVerificationInput sourceDefault;
                    LottieOptimizationVerificationInput candidateDefault;
                    Dictionary<string, LottieOptimizationVerificationInput> sourceThemes;
                    Dictionary<string, LottieOptimizationVerificationInput> candidateThemes;
                    try
                    {
                        importer.PrepareOptimizationVerificationInputs(
                            animation,
                            sourceRoot,
                            container,
                            ref sourceExpressionBudget,
                            out sourceDefault,
                            out sourceThemes,
                            (progress, stage) =>
                            {
                                float phase = Mathf.Clamp01(progress) * 0.15f;
                                float overall = (animationIndex + phase) / results.Length;
                                verificationCancelled =
                                    EditorUtility.DisplayCancelableProgressBar(
                                        "Verifying optimized Lottie",
                                        stage,
                                        overall);
                                return verificationCancelled;
                            });
                        importer.PrepareOptimizationVerificationInputs(
                            animation,
                            candidateRoot,
                            container,
                            ref candidateExpressionBudget,
                            out candidateDefault,
                            out candidateThemes,
                            (progress, stage) =>
                            {
                                float phase = 0.15f + Mathf.Clamp01(progress) * 0.15f;
                                float overall = (animationIndex + phase) / results.Length;
                                verificationCancelled =
                                    EditorUtility.DisplayCancelableProgressBar(
                                        "Verifying optimized Lottie",
                                        stage,
                                        overall);
                                return verificationCancelled;
                            });
                    }
                    catch (OperationCanceledException)
                    {
                        verificationCancelled = true;
                        return;
                    }
                    LottieOptimizationReport verifiedReport =
                        LottieOptimizationVerifier.Verify(
                            sourceDefault,
                            candidateDefault,
                            sourceThemes,
                            candidateThemes,
                            settings,
                            result.Report,
                            thresholds,
                            (progress, stage) =>
                            {
                                float phase = 0.3f + Mathf.Clamp01(progress) * 0.7f;
                                float overall = (animationIndex + phase) / results.Length;
                                verificationCancelled = EditorUtility.DisplayCancelableProgressBar(
                                    "Verifying optimized Lottie",
                                    stage,
                                    overall);
                                return verificationCancelled;
                            });

                    verified[index] = new LottieOptimizationResult(
                        result.JsonUtf8,
                        verifiedReport,
                        result.Changed);
                    if (verificationCancelled)
                        return;
                    if (!verifiedReport.VerificationPassed)
                    {
                        for (var remaining = index + 1;
                             remaining < verified.Length;
                             remaining++)
                        {
                            verified[remaining] = results[remaining];
                        }
                        LottieOptimizationReport failed = CombineReports(
                            container,
                            verified,
                            inputHash,
                            LottieOptimizationStatus.VerificationFailed,
                            LottieVerificationStrength.None,
                            false,
                            AggregateStatistics(verified),
                            "The candidate was rejected; the last valid import remains active.");
                        if (importer.OptimizationMode == LottieOptimizationMode.Off)
                        {
                            LottieOptimizationSettings failedSettings = settings;
                            int failedChannelError = settings.Mode ==
                                LottieOptimizationMode.Safe
                                ? 0
                                : allowedMaximumPerChannelError;
                            float failedChangedPixels = settings.Mode ==
                                LottieOptimizationMode.Safe
                                ? 0f
                                : allowedChangedPixelPercentage;
                            CommitImporterMutation(
                                importer,
                                "Record Lottie verification failure",
                                current => current.StoreVerificationFailure(
                                    inputHash,
                                    failed,
                                    failedSettings,
                                    failedChannelError,
                                    failedChangedPixels,
                                    dependencyFingerprint));
                            GUIUtility.ExitGUI();
                        }
                        EditorUtility.DisplayDialog(
                            "Lottie verification failed",
                            FirstWarning(verifiedReport) ??
                            "The candidate did not pass the selected visual limits. Original remains active.",
                            "OK");
                        return;
                    }
                }

                LottieVisualVerificationStatistics aggregateStatistics =
                    AggregateStatistics(verified);
                LottieVerificationStrength aggregateStrength =
                    AggregateStrength(verified);
                LottieOptimizationReport accepted = CombineReports(
                    container,
                    verified,
                    inputHash,
                    LottieOptimizationStatus.Optimized,
                    aggregateStrength,
                    true,
                    aggregateStatistics,
                    "License not evaluated. The optimized derivative remains governed by the source license.");
                string proofSettingsHash = LottieImporter.ComputeProofSettingsHash(
                    accepted.SettingsHash,
                    accepted.OptimizerVersion,
                    settings.Mode == LottieOptimizationMode.Safe
                        ? 0
                        : allowedMaximumPerChannelError,
                    settings.Mode == LottieOptimizationMode.Safe
                        ? 0f
                        : allowedChangedPixelPercentage);

                LottieOptimizationSettings committedSettings = settings;
                int committedChannelError = settings.Mode == LottieOptimizationMode.Safe
                    ? 0
                    : allowedMaximumPerChannelError;
                float committedChangedPixels = settings.Mode == LottieOptimizationMode.Safe
                    ? 0f
                    : allowedChangedPixelPercentage;
                CommitImporterMutation(
                    importer,
                    $"Apply {settings.Mode} Lottie optimization",
                    current => current.StoreVerifiedOptimization(
                        inputHash,
                        proofSettingsHash,
                        committedSettings,
                        committedChannelError,
                        committedChangedPixels,
                        accepted,
                        dependencyFingerprint));
                GUIUtility.ExitGUI();
            }
            catch (Exception exception) when (IsExpectedOptimizationFailure(exception))
            {
                Debug.LogError(
                    $"Lottie optimization '{importer.assetPath}' failed without replacing the last valid import: " +
                    exception.Message,
                    importer);
                EditorUtility.DisplayDialog(
                    "Lottie optimization failed",
                    exception.Message + "\n\nThe importer and source were not changed.",
                    "OK");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        private static LottieVisualVerificationStatistics AggregateStatistics(
            IReadOnlyList<LottieOptimizationResult> results)
        {
            float maximum = 0f;
            float worstMean = 0f;
            float worstChangedPercentage = 0f;
            float maximumChangedPercentage = 0f;
            float maximumMean = 0f;
            long changed = 0L;
            long compared = 0L;
            double weightedMean = 0d;
            int worstFrame = 0;
            int verifiedFrames = 0;
            int totalFrames = 0;
            float worstTime = 0f;
            int width = 0;
            int height = 0;
            bool exact = true;
            bool transparentRgb = true;
            bool hasRenderedEvidence = false;
            for (var index = 0; index < results.Count; index++)
            {
                LottieVisualVerificationStatistics statistics =
                    results[index].Report.VisualStatistics;
                if (statistics.ComparedPixelCount > 0)
                {
                    bool isWorse = !hasRenderedEvidence ||
                        statistics.MaximumPerChannelError > maximum ||
                        statistics.MaximumPerChannelError == maximum &&
                        (statistics.MaximumMeanAbsoluteError > worstMean ||
                         statistics.MaximumMeanAbsoluteError == worstMean &&
                         statistics.MaximumChangedPixelPercentage >
                             worstChangedPercentage);
                    if (isWorse)
                    {
                        maximum = statistics.MaximumPerChannelError;
                        worstMean = statistics.MaximumMeanAbsoluteError;
                        worstChangedPercentage =
                            statistics.MaximumChangedPixelPercentage;
                        worstFrame = statistics.WorstFrame;
                        worstTime = statistics.WorstTimeSeconds;
                    }
                    if (!hasRenderedEvidence)
                    {
                        width = statistics.Width;
                        height = statistics.Height;
                    }
                    else if (width != statistics.Width || height != statistics.Height)
                    {
                        width = 0;
                        height = 0;
                    }
                    exact &= statistics.ExactMatch;
                    transparentRgb &= statistics.ComparedTransparentRgb;
                    maximumChangedPercentage = Mathf.Max(
                        maximumChangedPercentage,
                        statistics.MaximumChangedPixelPercentage);
                    maximumMean = Mathf.Max(
                        maximumMean,
                        statistics.MaximumMeanAbsoluteError);
                    hasRenderedEvidence = true;
                }
                changed = checked(changed + statistics.ChangedPixelCount);
                compared = checked(compared + statistics.ComparedPixelCount);
                weightedMean += statistics.MeanAbsoluteError *
                                statistics.ComparedPixelCount;
                verifiedFrames = checked(verifiedFrames + statistics.VerifiedFrameCount);
                totalFrames = checked(totalFrames + statistics.TotalFrameCount);
            }
            float mean = compared > 0 ? (float)(weightedMean / compared) : 0f;
            float changedPercentage = compared > 0
                ? changed * 100f / compared
                : 0f;
            return new LottieVisualVerificationStatistics(
                maximum,
                changed,
                compared,
                changedPercentage,
                mean,
                worstFrame,
                verifiedFrames,
                totalFrames,
                worstTime,
                width,
                height,
                hasRenderedEvidence && exact,
                hasRenderedEvidence && transparentRgb,
                maximumChangedPercentage,
                maximumMean);
        }

        private static LottieVerificationStrength AggregateStrength(
            IReadOnlyList<LottieOptimizationResult> results)
        {
            var renderedStrength = (LottieVerificationStrength)int.MaxValue;
            bool rendered = false;
            for (var index = 0; index < results.Count; index++)
            {
                LottieVerificationStrength strength =
                    results[index].Report.VerificationStrength;
                if (strength == LottieVerificationStrength.SemanticOnly)
                    continue;
                if (strength == LottieVerificationStrength.None)
                    return LottieVerificationStrength.None;
                rendered = true;
                if ((int)strength < (int)renderedStrength)
                    renderedStrength = strength;
            }
            return rendered
                ? renderedStrength
                : LottieVerificationStrength.SemanticOnly;
        }

        private static string FirstWarning(LottieOptimizationReport report)
        {
            return report.Warnings.Count > 0 ? report.Warnings[0] : null;
        }

        private static void UseOriginal(LottieImporter importer)
        {
            CommitImporterMutation(
                importer,
                "Use original Lottie import",
                current => current.UseOriginalImport());
            GUIUtility.ExitGUI();
        }

        private static void OpenComparison(LottieImporter importer)
        {
            try
            {
                LottieOptimizationSettings settings = importer.CreateOptimizationSettings(
                    importer.OptimizationMode);
                if (!TryPrepare(
                        importer,
                        settings,
                        false,
                        out _,
                        out LottieContainerContent container,
                        out byte[][] resolvedJson,
                        out LottieOptimizationResult[] results,
                        out string inputHash,
                        out _,
                        out bool cancelled) || cancelled)
                {
                    return;
                }
                for (var index = 0; index < results.Length; index++)
                {
                    if (!importer.HasCurrentOptimizationProof(inputHash, results[index].Report))
                    {
                        EditorUtility.DisplayDialog(
                            "Optimization outdated",
                            "The source, a dependency, the optimizer version, or settings changed. " +
                            "Run optimization again before comparing this candidate.",
                            "OK");
                        return;
                    }
                }

                int defaultIndex = FindAnimationIndex(
                    container,
                    container.DefaultAnimationId);
                int animationCount = container.Animations.Count;
                var animationIds = new string[animationCount];
                var sourceRoots = new LottieOptimizationVerificationInput[animationCount];
                var candidateRoots = new LottieOptimizationVerificationInput[animationCount];
                var sourceThemeRoots =
                    new Dictionary<string, LottieOptimizationVerificationInput>[animationCount];
                var candidateThemeRoots =
                    new Dictionary<string, LottieOptimizationVerificationInput>[animationCount];
                // Prepare in container (import) order so the shared per-side expression
                // sample budgets drain exactly as OnImportAsset drains its own; results
                // land in display order (default animation first).
                var sourceExpressionBudget = LottieImporter.MaximumExpressionSampleWork;
                var candidateExpressionBudget = LottieImporter.MaximumExpressionSampleWork;
                for (var sourceIndex = 0;
                     sourceIndex < animationCount;
                     sourceIndex++)
                {
                    int displayIndex = sourceIndex == defaultIndex
                        ? 0
                        : sourceIndex < defaultIndex
                            ? sourceIndex + 1
                            : sourceIndex;
                    int progressIndex = sourceIndex;

                    LottieContainerAnimation animation =
                        container.Animations[sourceIndex];
                    JObject sourceRoot = JObject.Parse(
                        Encoding.UTF8.GetString(resolvedJson[sourceIndex]));
                    JObject candidateRoot = JObject.Parse(
                        Encoding.UTF8.GetString(results[sourceIndex].JsonUtf8));
                    importer.PrepareOptimizationVerificationInputs(
                        animation,
                        sourceRoot,
                        container,
                        ref sourceExpressionBudget,
                        out sourceRoots[displayIndex],
                        out sourceThemeRoots[displayIndex],
                        (progress, stage) => EditorUtility.DisplayCancelableProgressBar(
                            "Preparing Lottie comparison",
                            stage,
                            (progressIndex * 2f + Mathf.Clamp01(progress)) /
                            (animationCount * 2f)));
                    importer.PrepareOptimizationVerificationInputs(
                        animation,
                        candidateRoot,
                        container,
                        ref candidateExpressionBudget,
                        out candidateRoots[displayIndex],
                        out candidateThemeRoots[displayIndex],
                        (progress, stage) => EditorUtility.DisplayCancelableProgressBar(
                            "Preparing Lottie comparison",
                            stage,
                            (progressIndex * 2f + 1f + Mathf.Clamp01(progress)) /
                            (animationCount * 2f)));
                    animationIds[displayIndex] = animation.Id;
                }
                LottieOptimizationComparisonWindow.Open(
                    animationIds,
                    sourceRoots,
                    candidateRoots,
                    sourceThemeRoots,
                    candidateThemeRoots,
                    importer.OptimizationReport,
                    Path.GetFileName(importer.assetPath) + " — Optimization Comparison");
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception exception) when (IsExpectedOptimizationFailure(exception))
            {
                Debug.LogError(
                    $"Could not open Lottie comparison for '{importer.assetPath}': {exception.Message}",
                    importer);
                EditorUtility.DisplayDialog(
                    "Lottie comparison unavailable",
                    exception.Message,
                    "OK");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        private static void ExportOptimizedCopy(LottieImporter importer)
        {
            try
            {
                LottieOptimizationSettings settings = importer.CreateOptimizationSettings(
                    importer.OptimizationMode);
                if (!TryPrepare(
                        importer,
                        settings,
                        false,
                        out byte[] sourceBytes,
                        out LottieContainerContent container,
                        out byte[][] verifiedResolvedJson,
                        out LottieOptimizationResult[] resolvedResults,
                        out string inputHash,
                        out _,
                        out bool cancelled) || cancelled)
                {
                    return;
                }
                for (var index = 0; index < resolvedResults.Length; index++)
                {
                    if (!importer.HasCurrentOptimizationProof(
                            inputHash,
                            resolvedResults[index].Report))
                    {
                        EditorUtility.DisplayDialog(
                            "Optimization outdated",
                            "Run optimization again before exporting. Original remains unchanged.",
                            "OK");
                        return;
                    }
                }
                float verifiedNativeRenderScale = settings.NativeRenderScale;
                bool verifiedHasFontMap = importer.HasFontMap;
                string verifiedFontMapHash = importer.GetFontMapDependencyHash();

                if (!EditorUtility.DisplayDialog(
                        "Export optimized derivative",
                        "The package cannot evaluate the source license. Export only content you own " +
                        "or are licensed to modify. The optimized copy remains governed by the source " +
                        "license, including notice, attribution, share-alike, or redistribution terms.",
                        "Choose Destination",
                        "Cancel"))
                {
                    return;
                }

                string extension = Path.GetExtension(importer.assetPath).ToLowerInvariant();
                string directory = Path.GetDirectoryName(importer.assetPath)?.Replace('\\', '/') ??
                                   "Assets";
                if (directory != "Assets" && !directory.StartsWith("Assets/", StringComparison.Ordinal))
                    directory = "Assets";
                string sourceName = Path.GetFileNameWithoutExtension(importer.assetPath);
                string proposed = AssetDatabase.GenerateUniqueAssetPath(
                    $"{directory}/{sourceName} Optimized{extension}");
                string destination = EditorUtility.SaveFilePanelInProject(
                    "Export Optimized Lottie Copy",
                    Path.GetFileNameWithoutExtension(proposed),
                    extension.TrimStart('.'),
                    "Choose a project path for the validated optimized derivative.",
                    Path.GetDirectoryName(proposed));
                if (string.IsNullOrEmpty(destination))
                    return;

                bool replacesSource = string.Equals(
                    destination,
                    importer.assetPath,
                    StringComparison.OrdinalIgnoreCase);
                if (replacesSource && !EditorUtility.DisplayDialog(
                        "Replace original source?",
                        "You selected the original source path. This is separate from normal optimization " +
                        "and will replace the file only after the exported container validates. Continue?",
                        "Replace Original",
                        "Cancel"))
                {
                    return;
                }

                string projectDirectory = Path.GetDirectoryName(Application.dataPath);
                string absoluteDestination = Path.GetFullPath(
                    Path.Combine(projectDirectory, destination));
                bool existed = File.Exists(absoluteDestination);
                if (replacesSource && !existed)
                {
                    throw new IOException(
                        "The original source disappeared after it was prepared. The verified " +
                        "candidate was not written.");
                }
                byte[] priorBytes = null;
                if (existed)
                {
                    priorBytes = replacesSource
                        ? sourceBytes
                        : File.ReadAllBytes(absoluteDestination);
                    if (replacesSource)
                    {
                        LottieOptimizationExporter.EnsureCommittedExportMatches(
                            absoluteDestination,
                            sourceBytes);
                    }
                    else if (!EditorUtility.DisplayDialog(
                                 "Replace existing file?",
                                 $"'{destination}' already exists. Replace it after validation?",
                                 "Replace",
                                 "Cancel"))
                    {
                        return;
                    }
                }
                ValidatePortableExportImporterContext(
                    importer,
                    existed
                        ? AssetImporter.GetAtPath(destination) as LottieImporter
                        : null,
                    existed,
                    replacesSource,
                    verifiedNativeRenderScale,
                    verifiedHasFontMap,
                    verifiedFontMapHash);

                var candidates = new Dictionary<string, byte[]>(StringComparer.Ordinal);
                for (var index = 0; index < container.Animations.Count; index++)
                {
                    LottieContainerAnimation animation = container.Animations[index];
                    LottieOptimizationResult rawResult = LottieOptimizer.Optimize(
                        animation.JsonUtf8,
                        settings,
                        container.Themes.Count > 0 || animation.ThemeIds.Count > 0);
                    if (rawResult.Changed)
                        candidates.Add(animation.Id, rawResult.JsonUtf8);
                }
                if (candidates.Count == 0)
                {
                    EditorUtility.DisplayDialog(
                        "Nothing to export",
                        "The portable source payload has no optimized change. Original remains unchanged.",
                        "OK");
                    return;
                }

                byte[] portableCandidate = LottieOptimizationExporter.Build(
                    extension,
                    sourceBytes,
                    candidates);
                ValidatePortableExportMatchesVerifiedCandidate(
                    extension,
                    destination,
                    portableCandidate,
                    container,
                    verifiedResolvedJson,
                    resolvedResults);

                bool exportCommitted = false;
                try
                {
                    LottieOptimizationExporter.Export(
                        extension,
                        sourceBytes,
                        candidates,
                        absoluteDestination,
                        priorBytes);
                    exportCommitted = true;
                    LottieOptimizationExporter.EnsureCommittedExportMatches(
                        absoluteDestination,
                        portableCandidate);
                    AssetDatabase.ImportAsset(
                        destination,
                        ImportAssetOptions.ForceSynchronousImport |
                        ImportAssetOptions.ForceUpdate);
                    LottieImporter currentSourceImporter =
                        AssetImporter.GetAtPath(importer.assetPath) as LottieImporter;
                    LottieImporter importedDestination =
                        AssetImporter.GetAtPath(destination) as LottieImporter;
                    ValidatePortableExportImporterContext(
                        currentSourceImporter,
                        importedDestination,
                        existed,
                        replacesSource,
                        verifiedNativeRenderScale,
                        verifiedHasFontMap,
                        verifiedFontMapHash);
                    UnityEngine.Object[] imported = AssetDatabase.LoadAllAssetsAtPath(destination);
                    var validLottieCount = 0;
                    for (var index = 0; index < imported.Length; index++)
                    {
                        if (imported[index] is not LottieAsset asset)
                            continue;
                        if (!asset.IsValid)
                            throw new InvalidOperationException(
                                $"Exported animation '{asset.name}' reimported as invalid: " +
                                asset.ImportDiagnostic);
                        validLottieCount++;
                    }
                    if (validLottieCount != container.Animations.Count)
                    {
                        throw new InvalidOperationException(
                            $"The exported copy reimported {validLottieCount} valid animation" +
                            $"{(validLottieCount == 1 ? string.Empty : "s")}; expected " +
                            $"{container.Animations.Count}.");
                    }
                    LottieOptimizationExporter.EnsureCommittedExportMatches(
                        absoluteDestination,
                        portableCandidate);
                    Selection.activeObject = AssetDatabase.LoadMainAssetAtPath(destination);
                    Debug.Log($"Exported validated optimized Lottie copy to '{destination}'.");
                }
                catch (Exception commitFailure)
                {
                    if (exportCommitted)
                    {
                        try
                        {
                            LottieOptimizationExporter.RollbackCommittedExport(
                                absoluteDestination,
                                portableCandidate,
                                priorBytes);
                            if (priorBytes != null)
                            {
                                AssetDatabase.ImportAsset(
                                    destination,
                                    ImportAssetOptions.ForceSynchronousImport |
                                    ImportAssetOptions.ForceUpdate);
                            }
                            else
                            {
                                AssetDatabase.Refresh(
                                    ImportAssetOptions.ForceSynchronousImport |
                                    ImportAssetOptions.ForceUpdate);
                            }
                        }
                        catch (Exception rollbackFailure)
                        {
                            throw new InvalidOperationException(
                                "The optimized export failed after commit, and rollback could " +
                                "not safely restore the prior destination. No newer destination " +
                                "was overwritten. Commit cause: " + commitFailure.Message +
                                " Rollback cause: " + rollbackFailure.Message,
                                new AggregateException(commitFailure, rollbackFailure));
                        }
                    }
                    throw;
                }
            }
            catch (Exception exception) when (IsExpectedOptimizationFailure(exception))
            {
                Debug.LogError(
                    $"Lottie optimized export failed: {exception.Message}",
                    importer);
                EditorUtility.DisplayDialog(
                    "Lottie export failed",
                    exception.Message +
                    "\n\nNo newer destination is intentionally overwritten. If automatic " +
                    "recovery could not finish, the message above names the retained recovery " +
                    "paths; inspect them before continuing.",
                    "OK");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        internal static void ValidatePortableExportImporterContext(
            LottieImporter sourceImporter,
            LottieImporter destinationImporter,
            bool destinationExisted,
            bool replacesSource,
            float verifiedNativeRenderScale,
            bool verifiedHasFontMap,
            string verifiedFontMapHash)
        {
            if (sourceImporter == null ||
                sourceImporter.NativeRenderScale != verifiedNativeRenderScale ||
                sourceImporter.HasFontMap != verifiedHasFontMap ||
                !string.Equals(
                    sourceImporter.GetFontMapDependencyHash(),
                    verifiedFontMapHash ?? string.Empty,
                    StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "The source importer Native Render Scale or font map changed after visual " +
                    "verification. Run optimization again before exporting.");
            }

            if (replacesSource &&
                (destinationImporter == null ||
                 !string.Equals(
                     destinationImporter.assetPath,
                     sourceImporter.assetPath,
                     StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException(
                    "The source importer context could not be retained for source replacement.");
            }

            if (!destinationExisted)
            {
                if (verifiedHasFontMap)
                {
                    throw new InvalidOperationException(
                        "A new exported asset cannot inherit this source's Unity font map. Export " +
                        "to an existing Lottie asset with the same font map, or remove the project " +
                        "font-map dependency and optimize again.");
                }
                if (destinationImporter != null &&
                    (destinationImporter.NativeRenderScale != 1f ||
                     destinationImporter.HasFontMap))
                {
                    throw new InvalidOperationException(
                        "The new exported asset did not retain the verified default importer context.");
                }
                return;
            }

            if (destinationImporter == null)
            {
                throw new InvalidOperationException(
                    "The existing export destination is not imported by the Lottie importer.");
            }
            float destinationScale = destinationImporter.NativeRenderScale;
            if (destinationScale != 1f && destinationScale != verifiedNativeRenderScale)
            {
                throw new InvalidOperationException(
                    "The existing export destination uses Native Render Scale " +
                    destinationScale.ToString("R", CultureInfo.InvariantCulture) +
                    "x, but the candidate was verified only at canonical 1x and active " +
                    verifiedNativeRenderScale.ToString("R", CultureInfo.InvariantCulture) +
                    "x.");
            }
            if (destinationImporter.HasFontMap != verifiedHasFontMap ||
                !string.Equals(
                    destinationImporter.GetFontMapDependencyHash(),
                    verifiedFontMapHash ?? string.Empty,
                    StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "The export destination uses a different Unity font-map context from the " +
                    "candidate that passed visual verification.");
            }
        }

        private static void ValidatePortableExportMatchesVerifiedCandidate(
            string extension,
            string destinationAssetPath,
            byte[] portableCandidate,
            LottieContainerContent sourceContainer,
            IReadOnlyList<byte[]> verifiedResolvedJson,
            IReadOnlyList<LottieOptimizationResult> verifiedResults)
        {
            LottieContainerContent exported = LottieContainer.Read(
                extension,
                portableCandidate);
            if (exported.Animations.Count != sourceContainer.Animations.Count ||
                verifiedResolvedJson.Count != sourceContainer.Animations.Count ||
                verifiedResults.Count != sourceContainer.Animations.Count)
            {
                throw new InvalidOperationException(
                    "Portable export validation did not receive one verified candidate per animation.");
            }

            for (var sourceIndex = 0;
                 sourceIndex < sourceContainer.Animations.Count;
                 sourceIndex++)
            {
                LottieContainerAnimation sourceAnimation =
                    sourceContainer.Animations[sourceIndex];
                int exportedIndex = FindAnimationIndex(exported, sourceAnimation.Id);
                byte[] resolvedPortable = LottieImporter.ResolveOptimizationInput(
                    extension,
                    destinationAssetPath,
                    exported.Animations[exportedIndex],
                    exported,
                    out _);
                JObject portableRoot = JObject.Parse(
                    Encoding.UTF8.GetString(resolvedPortable));
                JObject verifiedRoot = JObject.Parse(
                    Encoding.UTF8.GetString(verifiedResults[sourceIndex].JsonUtf8));
                if (!JToken.DeepEquals(portableRoot, verifiedRoot))
                {
                    throw new InvalidOperationException(
                        $"Portable animation '{sourceAnimation.Id}' does not resolve to the " +
                        "candidate that passed visual verification. The destination was not written.");
                }

                JObject verifiedSourceRoot = JObject.Parse(
                    Encoding.UTF8.GetString(verifiedResolvedJson[sourceIndex]));
                LottieJsonComposition sourceComposition =
                    LottieJsonComposition.Parse(verifiedSourceRoot);
                LottieJsonComposition portableComposition =
                    LottieJsonComposition.Parse(portableRoot);
                if (sourceComposition.Width != portableComposition.Width ||
                    sourceComposition.Height != portableComposition.Height ||
                    sourceComposition.FrameRate != portableComposition.FrameRate ||
                    sourceComposition.InFrame != portableComposition.InFrame ||
                    sourceComposition.OutFrame != portableComposition.OutFrame)
                {
                    throw new InvalidOperationException(
                        $"Portable animation '{sourceAnimation.Id}' changed dimensions, FPS, or timing.");
                }
            }
        }

        private static int FindAnimationIndex(
            LottieContainerContent container,
            string animationId)
        {
            for (var index = 0; index < container.Animations.Count; index++)
            {
                if (string.Equals(
                        container.Animations[index].Id,
                        animationId,
                        StringComparison.Ordinal))
                {
                    return index;
                }
            }
            throw new InvalidOperationException(
                $"Container default animation '{animationId}' was not found.");
        }

        private void DrawMissingFontSlots(
            LottieImporter importer,
            SerializedProperty fontMapProperty)
        {
            if (!inspectMissingFontSlots)
            {
                if (!GUILayout.Button("Inspect Missing Font Slots"))
                    return;
                inspectMissingFontSlots = true;
            }

            var imported = AssetDatabase.LoadAssetAtPath<LottieAsset>(importer.assetPath);
            string[] missingFonts = FindMissingFonts(imported);
            if (missingFonts.Length == 0)
                return;

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Missing Lottie Fonts", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "These source font names currently use bundled Noto fallback. Assign a project " +
                "font to preserve the intended typeface deterministically on every target.",
                MessageType.Warning);

            var fontMap = fontMapProperty.objectReferenceValue as LottieFontMapAsset;
            if (fontMap == null)
            {
                if (GUILayout.Button("Create Font Map And Assign"))
                    CreateAndAssignFontMap(importer, fontMapProperty);
                return;
            }

            for (var index = 0; index < missingFonts.Length; index++)
            {
                string fontName = missingFonts[index];
                UnityEngine.Object current = fontMap.GetAssignedFontAsset(fontName);
                EditorGUI.BeginChangeCheck();
                UnityEngine.Object assigned = EditorGUILayout.ObjectField(
                    fontName,
                    current,
                    typeof(UnityEngine.Object),
                    false);
                if (!EditorGUI.EndChangeCheck())
                    continue;
                if (assigned != null && !IsSupportedFontAsset(assigned, out string failure))
                {
                    Debug.LogError(
                        $"Lottie font '{fontName}' was not assigned: {failure}",
                        importer);
                    continue;
                }

                Undo.RecordObject(fontMap, $"Assign Lottie font {fontName}");
                fontMap.AssignFontAsset(fontName, assigned);
                EditorUtility.SetDirty(fontMap);
                AssetDatabase.SaveAssetIfDirty(fontMap);
                importer.SaveAndReimport();
                GUIUtility.ExitGUI();
            }
        }

        private void CreateAndAssignFontMap(
            LottieImporter importer,
            SerializedProperty fontMapProperty)
        {
            string sourceDirectory = Path.GetDirectoryName(importer.assetPath)?.Replace(
                '\\', '/') ?? "Assets";
            if (!sourceDirectory.Equals("Assets", StringComparison.Ordinal) &&
                !sourceDirectory.StartsWith("Assets/", StringComparison.Ordinal))
            {
                sourceDirectory = "Assets";
            }
            string sourceName = Path.GetFileNameWithoutExtension(importer.assetPath);
            string mapPath = AssetDatabase.GenerateUniqueAssetPath(
                $"{sourceDirectory}/{sourceName} Font Map.asset");
            var map = CreateInstance<LottieFontMapAsset>();
            map.name = sourceName + " Font Map";
            AssetDatabase.CreateAsset(map, mapPath);

            Undo.RecordObject(importer, "Assign Lottie font map");
            fontMapProperty.objectReferenceValue = map;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssetIfDirty(map);
            importer.SaveAndReimport();
            Selection.activeObject = map;
            GUIUtility.ExitGUI();
        }

        internal static string[] FindMissingFonts(LottieAsset asset)
        {
            return FindMissingFonts(asset?.TextPlan);
        }

        internal static string[] FindMissingFonts(LottieTextPlan plan)
        {
            if (plan == null)
                return Array.Empty<string>();

            var missing = new HashSet<string>(StringComparer.Ordinal);
            ReadOnlySpan<LottieTextLayerPlan> layers = plan.Layers;
            for (var layerIndex = 0; layerIndex < layers.Length; layerIndex++)
            {
                LottieTextLayerPlan layer = layers[layerIndex];
                if (layer == null)
                    continue;
                ReadOnlySpan<LottieTextDocumentKeyframe> documents = layer.Documents;
                for (var documentIndex = 0; documentIndex < documents.Length; documentIndex++)
                {
                    string requestedId = documents[documentIndex].FontId;
                    string resolvedId = documents[documentIndex].ResolvedFontId;
                    if (string.IsNullOrWhiteSpace(requestedId) ||
                        string.Equals(requestedId, resolvedId, StringComparison.Ordinal))
                    {
                        continue;
                    }
                    if (UsesBundledFallback(plan, resolvedId))
                        missing.Add(requestedId);
                }
            }

            var result = new string[missing.Count];
            missing.CopyTo(result);
            Array.Sort(result, StringComparer.Ordinal);
            return result;
        }

        private static bool UsesBundledFallback(LottieTextPlan plan, string resolvedId)
        {
            ReadOnlySpan<LottieTextFontPlan> fonts = plan.Fonts;
            for (var index = 0; index < fonts.Length; index++)
            {
                LottieTextFontPlan font = fonts[index];
                if (font != null &&
                    font.Source == LottieFontSource.BundledNoto &&
                    string.Equals(font.Id, resolvedId, StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool IsSupportedFontAsset(
            UnityEngine.Object candidate,
            out string failure)
        {
            string path = AssetDatabase.GetAssetPath(candidate);
            string extension = Path.GetExtension(path).ToLowerInvariant();
            if (!string.IsNullOrEmpty(path) &&
                extension is ".ttf" or ".otf" or ".ttc" or ".bytes")
            {
                failure = string.Empty;
                return true;
            }

            failure = "choose a project .ttf, .otf, .ttc, or raw .bytes font asset";
            return false;
        }
    }

    internal sealed class LottieAdvancedOptimizationWindow : EditorWindow
    {
        [SerializeField] private LottieImporter importer;
        [SerializeField] private LottieOptimizationMode mode =
            LottieOptimizationMode.Performance;
        [SerializeField] private float pathTolerance = 0.5f;
        [SerializeField] private float keyframeTolerance = 0.1f;
        [SerializeField] private bool reduceNumericPrecision;
        [SerializeField] private int numericPrecision = 4;
        [SerializeField] private LottieVerificationMode verificationMode =
            LottieVerificationMode.Quick;
        [SerializeField] private int maximumPerChannelError = 8;
        [SerializeField] private float maximumChangedPixelPercentage = 1f;
        [SerializeField] private string importerStateAtOpen = string.Empty;
        private Vector2 scroll;

        internal static void Open(LottieImporter sourceImporter)
        {
            var window = GetWindow<LottieAdvancedOptimizationWindow>(
                true,
                "Advanced Lottie Optimization",
                true);
            window.importer = sourceImporter;
            window.mode = sourceImporter.OptimizationMode == LottieOptimizationMode.Safe
                ? LottieOptimizationMode.Safe
                : LottieOptimizationMode.Performance;
            window.pathTolerance = sourceImporter.PathSimplificationTolerance;
            window.keyframeTolerance = sourceImporter.KeyframeReductionTolerance;
            window.reduceNumericPrecision = sourceImporter.ReduceNumericPrecision;
            window.numericPrecision = sourceImporter.NumericPrecision;
            window.verificationMode = sourceImporter.OptimizationVerificationMode;
            window.maximumPerChannelError = sourceImporter.MaximumPerChannelError;
            window.maximumChangedPixelPercentage =
                sourceImporter.MaximumChangedPixelPercentage;
            window.importerStateAtOpen = LottieImporter.ComputeSha256(
                Encoding.UTF8.GetBytes(EditorJsonUtility.ToJson(sourceImporter)));
            window.minSize = new Vector2(480f, 500f);
            window.Show();
        }

        private void OnGUI()
        {
            if (importer == null)
            {
                EditorGUILayout.HelpBox(
                    "The selected Lottie importer is no longer available.",
                    MessageType.Warning);
                if (GUILayout.Button("Close"))
                    Close();
                return;
            }

            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.LabelField("Advanced Optimization", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(importer.assetPath, EditorStyles.miniLabel);
            EditorGUILayout.Space();

            int modeIndex = mode == LottieOptimizationMode.Safe ? 0 : 1;
            modeIndex = EditorGUILayout.Popup(
                new GUIContent(
                    "Optimization goal",
                    "Safe applies only proven-equivalent transformations. Performance permits " +
                    "visually bounded geometric and temporal reduction."),
                modeIndex,
                new[] { "Safe — exact", "Performance — visually bounded" });
            mode = modeIndex == 0
                ? LottieOptimizationMode.Safe
                : LottieOptimizationMode.Performance;
            EditorGUILayout.HelpBox(
                mode == LottieOptimizationMode.Safe
                    ? "Recommended. Safe mode requires exact straight-RGBA output at every tested frame and skips any pass whose semantics are not proven."
                    : "Performance mode can remove path and keyframe work. It is accepted only when real-backend output stays within the limits below.",
                mode == LottieOptimizationMode.Safe
                    ? MessageType.Info
                    : MessageType.Warning);

            bool performance = mode == LottieOptimizationMode.Performance;
            using (new EditorGUI.DisabledScope(!performance))
            {
                pathTolerance = Mathf.Max(0f, EditorGUILayout.FloatField(
                    new GUIContent(
                        "Shape detail tolerance",
                        "Maximum logical-pixel deviation permitted while consistently simplifying " +
                        "compatible Bezier paths. Lower values retain more points and work."),
                    pathTolerance));
                EditorGUILayout.HelpBox(
                    "Measured in authored logical pixels. Animated paths are simplified with one " +
                    "compatible topology across keyframes or skipped.",
                    MessageType.None);

                keyframeTolerance = Mathf.Max(0f, EditorGUILayout.FloatField(
                    new GUIContent(
                        "Motion reconstruction tolerance",
                        "Maximum numeric reconstruction error allowed when removing a compatible " +
                        "linear keyframe. Holds, easing, spatial tangents, and timing are retained."),
                    keyframeTolerance));
                EditorGUILayout.HelpBox(
                    "This never lowers source FPS or changes frame times. It only removes a middle " +
                    "keyframe when the remaining curve reconstructs it within this value.",
                    MessageType.None);

                reduceNumericPrecision = EditorGUILayout.Toggle(
                    new GUIContent(
                        "Reduce numeric precision",
                        "Rounds known rendering values before visual verification. Potentially lossy."),
                    reduceNumericPrecision);
                using (new EditorGUI.DisabledScope(!reduceNumericPrecision))
                {
                    numericPrecision = EditorGUILayout.IntSlider(
                        new GUIContent(
                            "Decimal places",
                            "More places preserve numeric detail but save fewer bytes."),
                        numericPrecision,
                        0,
                        9);
                }
            }

            using (new EditorGUI.DisabledScope(true))
                EditorGUILayout.Toggle("Recompress embedded images", false);
            EditorGUILayout.HelpBox(
                "Image recompression is unavailable: metadata-preserving, deterministic image " +
                "verification is not implemented, so images are retained byte-for-byte.",
                MessageType.Info);

            verificationMode = (LottieVerificationMode)EditorGUILayout.EnumPopup(
                new GUIContent(
                    "Visual verification",
                    "Quick samples boundaries and distributed frames. Full checks every integer source frame."),
                verificationMode);
            EditorGUILayout.HelpBox(
                verificationMode == LottieVerificationMode.Full
                    ? "Full verifies every integer source frame for the default theme, every imported theme, Native, and managed output when eligible."
                    : "Quick is sampled: first/last, markers, keyframe/hold/topology boundaries, and deterministic distributed frames. It is not a complete-frame claim.",
                MessageType.Info);

            using (new EditorGUI.DisabledScope(!performance))
            {
                maximumPerChannelError = EditorGUILayout.IntSlider(
                    new GUIContent(
                        "Maximum channel error",
                        "Largest allowed 8-bit straight-RGBA difference in any tested pixel channel."),
                    maximumPerChannelError,
                    0,
                    255);
                maximumChangedPixelPercentage = EditorGUILayout.Slider(
                    new GUIContent(
                        "Maximum changed pixels (%)",
                        "Largest percentage in any tested frame/backend/theme/scale capture with an RGBA difference."),
                    maximumChangedPixelPercentage,
                    0f,
                    100f);
            }
            if (!performance)
            {
                EditorGUILayout.HelpBox(
                    "Safe mode locks both visual limits to zero.",
                    MessageType.None);
            }

            EditorGUILayout.Space();
            EditorGUILayout.HelpBox(
                "Optimization never changes logical dimensions, world size, source FPS, frame " +
                "range, duration, markers, or Native Render Scale. Cancel or a failed proof leaves " +
                "the importer unchanged.",
                MessageType.Info);
            EditorGUILayout.EndScrollView();

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Cancel"))
                {
                    Close();
                    return;
                }
                if (GUILayout.Button("Verify and Optimize", GUILayout.Height(28f)))
                {
                    string currentImporterState = LottieImporter.ComputeSha256(
                        Encoding.UTF8.GetBytes(EditorJsonUtility.ToJson(importer)));
                    if (!string.Equals(
                            currentImporterState,
                            importerStateAtOpen,
                            StringComparison.Ordinal))
                    {
                        EditorUtility.DisplayDialog(
                            "Importer settings changed",
                            "Apply or Revert the importer changes, then reopen Advanced " +
                            "Optimization so the proof uses one coherent settings snapshot.",
                            "OK");
                        return;
                    }
                    var settings = new LottieOptimizationSettings(
                        mode,
                        pathTolerance,
                        keyframeTolerance,
                        numericPrecision,
                        performance && reduceNumericPrecision,
                        false,
                        verificationMode,
                        importer.NativeRenderScale);
                    int channelError = performance ? maximumPerChannelError : 0;
                    float changedPixels = performance
                        ? maximumChangedPixelPercentage
                        : 0f;
                    LottieImporter selectedImporter = importer;
                    Close();
                    LottieImporterEditor.RunOptimization(
                        selectedImporter,
                        settings,
                        channelError,
                        changedPixels);
                }
            }
        }
    }
}
