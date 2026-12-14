using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace BabyCheese.Lottie.Editor
{
    internal sealed class LottieOptimizationComparisonWindow : EditorWindow
    {
        private enum ComparisonView
        {
            Original,
            Optimized,
            Split,
            Difference
        }

        private readonly struct ThemeRoots
        {
            internal string Id { get; }
            internal LottieOptimizationVerificationInput Source { get; }
            internal LottieOptimizationVerificationInput Candidate { get; }

            internal ThemeRoots(
                string id,
                LottieOptimizationVerificationInput source,
                LottieOptimizationVerificationInput candidate)
            {
                Id = id ?? string.Empty;
                Source = source;
                Candidate = candidate;
            }
        }

        private sealed class AnimationRoots
        {
            internal string Id { get; }
            internal List<ThemeRoots> Themes { get; }

            internal AnimationRoots(string id, List<ThemeRoots> themes)
            {
                Id = id ?? string.Empty;
                Themes = themes ?? throw new ArgumentNullException(nameof(themes));
            }
        }

        private List<AnimationRoots> animationRoots;
        private LottieOptimizationReport verificationReport;
        private LottieOptimizationComparisonSession session;
        private Texture2D originalTexture;
        private Texture2D optimizedTexture;
        private Texture2D differenceTexture;
        private LottieOptimizationFrameDifference currentDifference;
        private int selectedAnimation;
        private int selectedTheme;
        private float frame;
        private float capturedFrame = float.NaN;
        private float split = 0.5f;
        private LottieBackendPreference backend = LottieBackendPreference.Native;
        private LottieBackendPreference capturedBackend = LottieBackendPreference.Auto;
        private ComparisonView view = ComparisonView.Split;
        private string failure = string.Empty;
        private bool preparationFailed;

        internal static LottieOptimizationComparisonWindow Open(
            JObject sourceRoot,
            JObject candidateRoot,
            LottieOptimizationReport report = null,
            string title = null)
        {
            return Open(sourceRoot, candidateRoot, null, null, report, title);
        }

        internal static LottieOptimizationComparisonWindow Open(
            JObject sourceRoot,
            JObject candidateRoot,
            IReadOnlyDictionary<string, JObject> sourceThemeRoots,
            IReadOnlyDictionary<string, JObject> candidateThemeRoots,
            LottieOptimizationReport report = null,
            string title = null)
        {
            if (sourceRoot == null)
                throw new ArgumentNullException(nameof(sourceRoot));
            if (candidateRoot == null)
                throw new ArgumentNullException(nameof(candidateRoot));
            var window = GetWindow<LottieOptimizationComparisonWindow>();
            window.titleContent = new GUIContent(
                string.IsNullOrWhiteSpace(title) ? "Lottie Comparison" : title);
            window.minSize = new Vector2(520f, 420f);
            window.SetRoots(
                sourceRoot,
                candidateRoot,
                sourceThemeRoots,
                candidateThemeRoots,
                report);
            window.Show();
            return window;
        }

        internal static LottieOptimizationComparisonWindow Open(
            string[] animationIds,
            LottieOptimizationVerificationInput[] sourceInputs,
            LottieOptimizationVerificationInput[] candidateInputs,
            Dictionary<string, LottieOptimizationVerificationInput>[] sourceThemeInputs,
            Dictionary<string, LottieOptimizationVerificationInput>[] candidateThemeInputs,
            LottieOptimizationReport report = null,
            string title = null)
        {
            if (animationIds == null)
                throw new ArgumentNullException(nameof(animationIds));
            if (sourceInputs == null)
                throw new ArgumentNullException(nameof(sourceInputs));
            if (candidateInputs == null)
                throw new ArgumentNullException(nameof(candidateInputs));
            if (sourceThemeInputs == null)
                throw new ArgumentNullException(nameof(sourceThemeInputs));
            if (candidateThemeInputs == null)
                throw new ArgumentNullException(nameof(candidateThemeInputs));
            int count = animationIds.Length;
            if (count == 0 || sourceInputs.Length != count || candidateInputs.Length != count ||
                sourceThemeInputs.Length != count || candidateThemeInputs.Length != count)
            {
                throw new ArgumentException(
                    "Container comparison requires matching non-empty prepared animation arrays.");
            }

            var window = GetWindow<LottieOptimizationComparisonWindow>();
            window.titleContent = new GUIContent(
                string.IsNullOrWhiteSpace(title) ? "Lottie Comparison" : title);
            window.minSize = new Vector2(520f, 420f);
            window.SetPreparedAnimations(
                animationIds,
                sourceInputs,
                candidateInputs,
                sourceThemeInputs,
                candidateThemeInputs,
                report);
            window.Show();
            return window;
        }

        internal static LottieOptimizationComparisonWindow Open(
            string[] animationIds,
            JObject[] sourceRoots,
            JObject[] candidateRoots,
            Dictionary<string, JObject>[] sourceThemeRoots,
            Dictionary<string, JObject>[] candidateThemeRoots,
            LottieOptimizationReport report = null,
            string title = null)
        {
            if (animationIds == null)
                throw new ArgumentNullException(nameof(animationIds));
            if (sourceRoots == null)
                throw new ArgumentNullException(nameof(sourceRoots));
            if (candidateRoots == null)
                throw new ArgumentNullException(nameof(candidateRoots));
            if (sourceThemeRoots == null)
                throw new ArgumentNullException(nameof(sourceThemeRoots));
            if (candidateThemeRoots == null)
                throw new ArgumentNullException(nameof(candidateThemeRoots));
            int count = animationIds.Length;
            if (count == 0 || sourceRoots.Length != count || candidateRoots.Length != count ||
                sourceThemeRoots.Length != count || candidateThemeRoots.Length != count)
            {
                throw new ArgumentException(
                    "Container comparison requires matching non-empty animation arrays.");
            }

            var window = GetWindow<LottieOptimizationComparisonWindow>();
            window.titleContent = new GUIContent(
                string.IsNullOrWhiteSpace(title) ? "Lottie Comparison" : title);
            window.minSize = new Vector2(520f, 420f);
            window.SetAnimations(
                animationIds,
                sourceRoots,
                candidateRoots,
                sourceThemeRoots,
                candidateThemeRoots,
                report);
            window.Show();
            return window;
        }

        private void SetRoots(
            JObject sourceRoot,
            JObject candidateRoot,
            IReadOnlyDictionary<string, JObject> sourceThemeRoots,
            IReadOnlyDictionary<string, JObject> candidateThemeRoots,
            LottieOptimizationReport report)
        {
            SetAnimations(
                new[] { string.Empty },
                new[] { sourceRoot },
                new[] { candidateRoot },
                new[] { CopyThemes(sourceThemeRoots) },
                new[] { CopyThemes(candidateThemeRoots) },
                report);
        }

        private void SetAnimations(
            string[] animationIds,
            JObject[] sourceRoots,
            JObject[] candidateRoots,
            Dictionary<string, JObject>[] sourceThemeRoots,
            Dictionary<string, JObject>[] candidateThemeRoots,
            LottieOptimizationReport report)
        {
            int count = animationIds.Length;
            var sourceInputs = new LottieOptimizationVerificationInput[count];
            var candidateInputs = new LottieOptimizationVerificationInput[count];
            var sourceThemeInputs =
                new Dictionary<string, LottieOptimizationVerificationInput>[count];
            var candidateThemeInputs =
                new Dictionary<string, LottieOptimizationVerificationInput>[count];
            for (var index = 0; index < count; index++)
            {
                sourceInputs[index] = LottieOptimizationVerifier.PrepareRootOnlyInput(
                    sourceRoots[index]);
                candidateInputs[index] = LottieOptimizationVerifier.PrepareRootOnlyInput(
                    candidateRoots[index]);
                sourceThemeInputs[index] = PrepareRootOnlyThemes(sourceThemeRoots[index]);
                candidateThemeInputs[index] = PrepareRootOnlyThemes(candidateThemeRoots[index]);
            }
            SetPreparedAnimations(
                animationIds,
                sourceInputs,
                candidateInputs,
                sourceThemeInputs,
                candidateThemeInputs,
                report);
        }

        private void SetPreparedAnimations(
            string[] animationIds,
            LottieOptimizationVerificationInput[] sourceInputs,
            LottieOptimizationVerificationInput[] candidateInputs,
            Dictionary<string, LottieOptimizationVerificationInput>[] sourceThemeInputs,
            Dictionary<string, LottieOptimizationVerificationInput>[] candidateThemeInputs,
            LottieOptimizationReport report)
        {
            ReleaseMaterializedState();
            animationRoots = new List<AnimationRoots>(animationIds.Length);
            var uniqueIds = new HashSet<string>(StringComparer.Ordinal);
            for (var animationIndex = 0;
                 animationIndex < animationIds.Length;
                 animationIndex++)
            {
                if (sourceInputs[animationIndex] == null ||
                    candidateInputs[animationIndex] == null)
                {
                    throw new ArgumentException("Prepared animation comparison inputs cannot be null.");
                }
                string id = animationIds[animationIndex] ?? string.Empty;
                if (!uniqueIds.Add(id))
                    throw new ArgumentException($"Duplicate comparison animation id '{id}'.");
                List<ThemeRoots> themes = BuildThemeRoots(
                    sourceInputs[animationIndex],
                    candidateInputs[animationIndex],
                    sourceThemeInputs[animationIndex],
                    candidateThemeInputs[animationIndex]);
                animationRoots.Add(new AnimationRoots(id, themes));
            }
            verificationReport = report;
            selectedAnimation = 0;
            selectedTheme = 0;
            backend = LottieBackendPreference.Native;
            view = ComparisonView.Split;
            split = 0.5f;
            frame = 0f;
            capturedFrame = float.NaN;
            capturedBackend = LottieBackendPreference.Auto;
            failure = string.Empty;
            preparationFailed = false;
            Repaint();
        }

        private static List<ThemeRoots> BuildThemeRoots(
            LottieOptimizationVerificationInput source,
            LottieOptimizationVerificationInput candidate,
            IReadOnlyDictionary<string, LottieOptimizationVerificationInput> sourceThemes,
            IReadOnlyDictionary<string, LottieOptimizationVerificationInput> candidateThemes)
        {
            var result = new List<ThemeRoots>
            {
                new ThemeRoots(string.Empty, source, candidate)
            };
            int sourceCount = sourceThemes?.Count ?? 0;
            int candidateCount = candidateThemes?.Count ?? 0;
            if (sourceCount != candidateCount)
            {
                throw new ArgumentException(
                    "Source and candidate prepared inputs must contain the same themes.");
            }
            if (sourceCount == 0)
                return result;

            var ids = new List<string>(sourceCount);
            foreach (KeyValuePair<string, LottieOptimizationVerificationInput> pair in sourceThemes)
            {
                if (string.IsNullOrEmpty(pair.Key) || pair.Value == null)
                    throw new ArgumentException("Theme comparison inputs require non-empty ids and values.");
                ids.Add(pair.Key);
            }
            ids.Sort(StringComparer.Ordinal);
            for (var index = 0; index < ids.Count; index++)
            {
                string id = ids[index];
                if (!candidateThemes.TryGetValue(
                        id,
                        out LottieOptimizationVerificationInput candidateTheme) ||
                    candidateTheme == null)
                {
                    throw new ArgumentException(
                        $"Candidate comparison inputs do not contain theme '{id}'.");
                }
                result.Add(new ThemeRoots(
                    id,
                    sourceThemes[id],
                    candidateTheme));
            }
            return result;
        }

        private static Dictionary<string, LottieOptimizationVerificationInput>
            PrepareRootOnlyThemes(IReadOnlyDictionary<string, JObject> roots)
        {
            var prepared = new Dictionary<string, LottieOptimizationVerificationInput>(
                StringComparer.Ordinal);
            if (roots == null)
                return prepared;
            foreach (KeyValuePair<string, JObject> pair in roots)
            {
                prepared.Add(
                    pair.Key,
                    LottieOptimizationVerifier.PrepareRootOnlyInput(pair.Value));
            }
            return prepared;
        }

        private static Dictionary<string, JObject> CopyThemes(
            IReadOnlyDictionary<string, JObject> themes)
        {
            if (themes == null || themes.Count == 0)
                return new Dictionary<string, JObject>(StringComparer.Ordinal);
            var copy = new Dictionary<string, JObject>(themes.Count, StringComparer.Ordinal);
            foreach (KeyValuePair<string, JObject> pair in themes)
                copy.Add(pair.Key, pair.Value);
            return copy;
        }

        private void OnDisable()
        {
            ReleaseMaterializedState();
        }

        private void OnGUI()
        {
            if (animationRoots == null || animationRoots.Count == 0)
            {
                EditorGUILayout.HelpBox(
                    "Comparison roots are no longer available after the Editor domain reloaded. " +
                    "Reopen this window from the Lottie importer.",
                    MessageType.Info);
                return;
            }
            if (!EnsureSession())
            {
                EditorGUILayout.HelpBox(failure, MessageType.Error);
                return;
            }

            DrawControls();
            if (!RefreshCapture())
            {
                EditorGUILayout.HelpBox(failure, MessageType.Error);
                return;
            }
            DrawEvidence();
            DrawPreview();
        }

        private void DrawControls()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (animationRoots.Count > 1)
                {
                    var animationNames = new string[animationRoots.Count];
                    for (var index = 0; index < animationNames.Length; index++)
                    {
                        animationNames[index] = string.IsNullOrEmpty(animationRoots[index].Id)
                            ? $"Animation {index + 1}"
                            : animationRoots[index].Id;
                    }
                    int nextAnimation = EditorGUILayout.Popup(
                        selectedAnimation,
                        animationNames,
                        EditorStyles.toolbarPopup,
                        GUILayout.Width(170f));
                    if (nextAnimation != selectedAnimation)
                    {
                        selectedAnimation = nextAnimation;
                        selectedTheme = 0;
                        RecreateSession();
                    }
                }

                List<ThemeRoots> themeRoots = animationRoots[selectedAnimation].Themes;
                if (themeRoots.Count > 1)
                {
                    string[] names = new string[themeRoots.Count];
                    names[0] = "Default theme";
                    for (var index = 1; index < names.Length; index++)
                        names[index] = themeRoots[index].Id;
                    int nextTheme = EditorGUILayout.Popup(
                        selectedTheme,
                        names,
                        EditorStyles.toolbarPopup,
                        GUILayout.Width(170f));
                    if (nextTheme != selectedTheme)
                    {
                        selectedTheme = nextTheme;
                        RecreateSession();
                    }
                }
                else
                {
                    GUILayout.Label("Default theme", EditorStyles.miniLabel, GUILayout.Width(100f));
                }

                if (session == null && !EnsureSession())
                    return;
                string[] backendNames = session.SupportsManaged
                    ? new[] { "Native", "Managed" }
                    : new[] { "Native" };
                int backendIndex = backend == LottieBackendPreference.Managed ? 1 : 0;
                int nextBackend = EditorGUILayout.Popup(
                    backendIndex,
                    backendNames,
                    EditorStyles.toolbarPopup,
                    GUILayout.Width(90f));
                LottieBackendPreference nextPreference = nextBackend == 1
                    ? LottieBackendPreference.Managed
                    : LottieBackendPreference.Native;
                if (nextPreference != backend)
                {
                    backend = nextPreference;
                    capturedBackend = LottieBackendPreference.Auto;
                }
                GUILayout.FlexibleSpace();
            }

            float lastFrame = Mathf.Max(session.InFrame, session.OutFrame - 1f);
            if (frame < session.InFrame || frame > lastFrame)
                frame = session.InFrame;
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Frame", GUILayout.Width(42f));
                float nextFrame = GUILayout.HorizontalSlider(frame, session.InFrame, lastFrame);
                if (!Mathf.Approximately(nextFrame, frame))
                    frame = nextFrame;
                frame = EditorGUILayout.FloatField(frame, GUILayout.Width(72f));
                frame = Mathf.Clamp(frame, session.InFrame, lastFrame);
                float seconds = session.FrameRate > 0f
                    ? (frame - session.InFrame) / session.FrameRate
                    : 0f;
                GUILayout.Label($"{seconds:0.###} s", EditorStyles.miniLabel, GUILayout.Width(60f));
            }

            view = (ComparisonView)GUILayout.Toolbar(
                (int)view,
                new[] { "Original", "Optimized", "Split", "Difference" });
            if (view == ComparisonView.Split)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label("Split", GUILayout.Width(42f));
                    split = GUILayout.HorizontalSlider(split, 0f, 1f);
                    GUILayout.Label($"{split * 100f:0}%", EditorStyles.miniLabel, GUILayout.Width(38f));
                }
            }
        }

        private void DrawEvidence()
        {
            string current =
                $"Current: max {currentDifference.MaximumPerChannelError * 255f:0.##}/255, " +
                $"changed {currentDifference.ChangedPixelCount:N0} px " +
                $"({currentDifference.ChangedPixelPercentage:0.####}%), " +
                $"mean {currentDifference.MeanAbsoluteError * 255f:0.####}/255.";
            EditorGUILayout.LabelField(current, EditorStyles.miniLabel);

            if (verificationReport == null ||
                verificationReport.VerificationStrength == LottieVerificationStrength.None)
            {
                EditorGUILayout.LabelField(
                    "Maximum: no completed verification report was supplied.",
                    EditorStyles.miniLabel);
                EditorGUILayout.HelpBox(
                    "This window shows an on-demand frame comparison; it does not imply complete verification.",
                    MessageType.Info);
                return;
            }

            LottieVisualVerificationStatistics maximum = verificationReport.VisualStatistics;
            string maximumScope = animationRoots.Count > 1
                ? "Container maximum"
                : "Maximum";
            EditorGUILayout.LabelField(
                $"{maximumScope}: max {maximum.MaximumPerChannelError * 255f:0.##}/255, " +
                $"changed {maximum.ChangedPixelCount:N0} px " +
                $"({maximum.ChangedPixelPercentage:0.####}% aggregate; " +
                $"{maximum.MaximumChangedPixelPercentage:0.####}% worst capture), " +
                $"mean {maximum.MeanAbsoluteError * 255f:0.####}/255 aggregate " +
                $"({maximum.MaximumMeanAbsoluteError * 255f:0.####}/255 worst capture) at frame " +
                $"{maximum.WorstFrame} ({maximum.WorstTimeSeconds:0.###} s).",
                EditorStyles.miniLabel);
            bool full = verificationReport.VerificationMode == LottieVerificationMode.Full;
            EditorGUILayout.HelpBox(
                full
                    ? $"Full verification: every integer authored frame was tested " +
                      $"({maximum.VerifiedFrameCount}/{maximum.TotalFrameCount} comparisons reported)."
                    : $"Sampled verification: deterministic spread plus markers, keyframe boundaries, " +
                      $"holds, and topology transitions was tested " +
                      $"({maximum.VerifiedFrameCount} comparisons; {maximum.TotalFrameCount} authored frames).",
                verificationReport.VerificationPassed ? MessageType.Info : MessageType.Warning);
            if (animationRoots.Count > 1)
            {
                EditorGUILayout.LabelField(
                    "The persisted maximum aggregates every container animation, theme, and tested backend.",
                    EditorStyles.miniLabel);
            }
        }

        private void DrawPreview()
        {
            float availableHeight = Mathf.Max(160f, position.height - 205f);
            Rect canvas = GUILayoutUtility.GetRect(
                100f,
                10000f,
                availableHeight,
                availableHeight,
                GUILayout.ExpandWidth(true));
            DrawCheckerboard(canvas);
            Vector2Int captureSize = session.CaptureSize(backend);
            Rect fitted = AspectFit(canvas, captureSize.x, captureSize.y);
            switch (view)
            {
                case ComparisonView.Original:
                    GUI.DrawTexture(fitted, originalTexture, ScaleMode.StretchToFill, true);
                    break;
                case ComparisonView.Optimized:
                    GUI.DrawTexture(fitted, optimizedTexture, ScaleMode.StretchToFill, true);
                    break;
                case ComparisonView.Split:
                    DrawSplit(fitted);
                    break;
                case ComparisonView.Difference:
                    GUI.DrawTexture(fitted, differenceTexture, ScaleMode.StretchToFill, false);
                    break;
            }
            EditorGUI.DrawRect(new Rect(fitted.x, fitted.y, fitted.width, 1f), new Color(0f, 0f, 0f, 0.55f));
            EditorGUI.DrawRect(new Rect(fitted.x, fitted.yMax - 1f, fitted.width, 1f), new Color(0f, 0f, 0f, 0.55f));
            EditorGUI.DrawRect(new Rect(fitted.x, fitted.y, 1f, fitted.height), new Color(0f, 0f, 0f, 0.55f));
            EditorGUI.DrawRect(new Rect(fitted.xMax - 1f, fitted.y, 1f, fitted.height), new Color(0f, 0f, 0f, 0.55f));
        }

        private void DrawSplit(Rect rect)
        {
            float divider = rect.x + rect.width * split;
            Rect left = new Rect(rect.x, rect.y, Mathf.Max(0f, divider - rect.x), rect.height);
            Rect right = new Rect(divider, rect.y, Mathf.Max(0f, rect.xMax - divider), rect.height);
            if (left.width > 0f)
            {
                GUI.BeginGroup(left);
                GUI.DrawTexture(
                    new Rect(0f, 0f, rect.width, rect.height),
                    originalTexture,
                    ScaleMode.StretchToFill,
                    true);
                GUI.EndGroup();
            }
            if (right.width > 0f)
            {
                GUI.BeginGroup(right);
                GUI.DrawTexture(
                    new Rect(-(divider - rect.x), 0f, rect.width, rect.height),
                    optimizedTexture,
                    ScaleMode.StretchToFill,
                    true);
                GUI.EndGroup();
            }
            EditorGUI.DrawRect(new Rect(divider - 1f, rect.y, 2f, rect.height), Color.white);
        }

        private bool EnsureSession()
        {
            if (session != null)
                return true;
            if (preparationFailed)
                return false;
            try
            {
                List<ThemeRoots> themes = animationRoots[selectedAnimation].Themes;
                ThemeRoots roots = themes[selectedTheme];
                string theme = string.IsNullOrEmpty(roots.Id) ? "default theme" : roots.Id;
                session = new LottieOptimizationComparisonSession(
                    roots.Source,
                    roots.Candidate,
                    "Comparison " + theme);
                frame = session.InFrame;
                capturedFrame = float.NaN;
                capturedBackend = LottieBackendPreference.Auto;
                backend = LottieBackendPreference.Native;
                failure = string.Empty;
                return true;
            }
            catch (Exception exception)
            {
                failure = "Comparison could not be prepared: " + exception.Message;
                ReleaseMaterializedState();
                preparationFailed = true;
                return false;
            }
        }

        private bool RefreshCapture()
        {
            if (session == null)
                return false;
            if (Mathf.Approximately(capturedFrame, frame) && capturedBackend == backend &&
                originalTexture != null && optimizedTexture != null && differenceTexture != null)
            {
                return true;
            }
            try
            {
                currentDifference = session.Capture(
                    frame,
                    backend,
                    out Color32[] original,
                    out Color32[] optimized);
                Color32[] difference =
                    LottieOptimizationComparisonSession.CreateDifferenceHeatmap(original, optimized);
                ReplaceTexture(ref originalTexture, original, "Lottie original preview", backend == LottieBackendPreference.Managed);
                ReplaceTexture(ref optimizedTexture, optimized, "Lottie optimized preview", backend == LottieBackendPreference.Managed);
                ReplaceTexture(ref differenceTexture, difference, "Lottie difference heatmap", true);
                capturedFrame = frame;
                capturedBackend = backend;
                failure = string.Empty;
                return true;
            }
            catch (Exception exception)
            {
                failure = "Frame capture failed: " + exception.Message;
                return false;
            }
        }

        private void ReplaceTexture(
            ref Texture2D texture,
            Color32[] pixels,
            string name,
            bool linear)
        {
            if (texture != null)
                DestroyImmediate(texture);
            Vector2Int captureSize = session.CaptureSize(backend);
            texture = new Texture2D(
                captureSize.x,
                captureSize.y,
                TextureFormat.RGBA32,
                false,
                linear)
            {
                name = name,
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
        }

        private void RecreateSession()
        {
            ReleaseMaterializedState();
            capturedFrame = float.NaN;
            capturedBackend = LottieBackendPreference.Auto;
            failure = string.Empty;
            preparationFailed = false;
            EnsureSession();
        }

        private void ReleaseMaterializedState()
        {
            session?.Dispose();
            session = null;
            if (originalTexture != null)
                DestroyImmediate(originalTexture);
            if (optimizedTexture != null)
                DestroyImmediate(optimizedTexture);
            if (differenceTexture != null)
                DestroyImmediate(differenceTexture);
            originalTexture = null;
            optimizedTexture = null;
            differenceTexture = null;
        }

        private static Rect AspectFit(Rect bounds, int width, int height)
        {
            if (width <= 0 || height <= 0)
                return bounds;
            float sourceAspect = width / (float)height;
            float boundsAspect = bounds.width / Mathf.Max(1f, bounds.height);
            if (boundsAspect > sourceAspect)
            {
                float fittedWidth = bounds.height * sourceAspect;
                return new Rect(
                    bounds.x + (bounds.width - fittedWidth) * 0.5f,
                    bounds.y,
                    fittedWidth,
                    bounds.height);
            }
            float fittedHeight = bounds.width / sourceAspect;
            return new Rect(
                bounds.x,
                bounds.y + (bounds.height - fittedHeight) * 0.5f,
                bounds.width,
                fittedHeight);
        }

        private static void DrawCheckerboard(Rect rect)
        {
            EditorGUI.DrawRect(rect, new Color(0.28f, 0.28f, 0.28f));
            const float cell = 16f;
            Color light = new Color(0.42f, 0.42f, 0.42f);
            int columns = Mathf.CeilToInt(rect.width / cell);
            int rows = Mathf.CeilToInt(rect.height / cell);
            for (var y = 0; y < rows; y++)
            {
                for (var x = y & 1; x < columns; x += 2)
                {
                    EditorGUI.DrawRect(
                        new Rect(
                            rect.x + x * cell,
                            rect.y + y * cell,
                            Mathf.Min(cell, rect.xMax - (rect.x + x * cell)),
                            Mathf.Min(cell, rect.yMax - (rect.y + y * cell))),
                        light);
                }
            }
        }
    }
}
