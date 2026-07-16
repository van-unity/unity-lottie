using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BabyCheese.Lottie.Editor
{
    [CustomEditor(typeof(LottieRenderer))]
    public sealed class LottieRendererEditor : UnityEditor.Editor
    {
        private SerializedProperty assetProperty;
        private SerializedProperty controllerProperty;
        private SerializedProperty playOnEnableProperty;
        private SerializedProperty loopModeProperty;
        private SerializedProperty backendPreferenceProperty;
        private SerializedProperty speedProperty;
        private SerializedProperty billboardProperty;
        private SerializedProperty materialOverrideProperty;
        private SerializedProperty lightingModeProperty;
        private SerializedProperty sortingLayerNameProperty;
        private SerializedProperty sortingOrderProperty;
        private SerializedProperty backgroundColorProperty;
        private SerializedProperty embeddedStateMachineIdProperty;

        private bool previewPlaying;
        private float previewSeconds;
        private double previewClock;
        private double lastUpdateTime;
        private double nextControllerRepaint;
        private bool urlPolicyDraftInitialized;
        private bool urlPolicyRequireInteraction;
        private string[] urlPolicyPatterns = Array.Empty<string>();
        private string urlPolicyDiagnostic = string.Empty;
        private string embeddedSelectionDiagnostic = string.Empty;
        private string runtimeControlDiagnostic = string.Empty;

        private void OnEnable()
        {
            assetProperty = serializedObject.FindProperty("asset");
            controllerProperty = serializedObject.FindProperty("controller");
            playOnEnableProperty = serializedObject.FindProperty("playOnEnable");
            loopModeProperty = serializedObject.FindProperty("loopMode");
            backendPreferenceProperty = serializedObject.FindProperty("backendPreference");
            speedProperty = serializedObject.FindProperty("speed");
            billboardProperty = serializedObject.FindProperty("billboard");
            materialOverrideProperty = serializedObject.FindProperty("materialOverride");
            lightingModeProperty = serializedObject.FindProperty("lightingMode");
            sortingLayerNameProperty = serializedObject.FindProperty("sortingLayerName");
            sortingOrderProperty = serializedObject.FindProperty("sortingOrder");
            backgroundColorProperty = serializedObject.FindProperty("backgroundColor");
            embeddedStateMachineIdProperty =
                serializedObject.FindProperty("embeddedStateMachineId");

            if (target is LottieRenderer renderer)
            {
                previewSeconds = renderer.TimeSeconds;
                previewClock = previewSeconds;
                SyncUrlPolicyDraft(renderer);
            }

            lastUpdateTime = EditorApplication.timeSinceStartup;
            EditorApplication.update -= OnEditorUpdate;
            EditorApplication.update += OnEditorUpdate;
            Undo.undoRedoPerformed -= OnUndoRedo;
            Undo.undoRedoPerformed += OnUndoRedo;
        }

        private void OnDisable()
        {
            previewPlaying = false;
            EditorApplication.update -= OnEditorUpdate;
            Undo.undoRedoPerformed -= OnUndoRedo;
        }

        public override void OnInspectorGUI()
        {
            if (!(target is LottieRenderer renderer))
                return;

            serializedObject.Update();
            LottieAsset previousAsset = renderer.Asset;
            LottieAnimatorController previousController = renderer.Controller;
            LottieAnimatorController previousActiveController = renderer.DebugController;
            LottieLoopMode previousLoopMode = renderer.LoopMode;

            EditorGUILayout.LabelField("Playback", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(
                controllerProperty,
                new GUIContent(
                    "Controller (Explicit)",
                    "An explicit controller always has precedence over an embedded machine."));
            bool explicitController = controllerProperty.objectReferenceValue != null;
            using (new EditorGUI.DisabledScope(explicitController))
                EditorGUILayout.PropertyField(assetProperty);

            string pendingEmbeddedMachineId = null;
            bool embeddedSelectionChanged = DrawEmbeddedMachineSelector(
                assetProperty.objectReferenceValue as LottieAsset,
                out pendingEmbeddedMachineId);
            bool embeddedSelected = !string.IsNullOrEmpty(
                embeddedStateMachineIdProperty.stringValue);
            bool stateMachineMode = explicitController || embeddedSelected;

            if (explicitController)
            {
                EditorGUILayout.HelpBox(
                    "The explicit Controller owns playback. Any embedded-machine selection is " +
                    "retained only as a fallback for when the explicit Controller is cleared.",
                    MessageType.Info);
            }
            else if (embeddedSelected)
            {
                EditorGUILayout.HelpBox(
                    "The selected embedded machine owns playback. Choose Direct Animation to " +
                    "opt out and use the imported animation normally.",
                    MessageType.Info);
            }
            EditorGUILayout.PropertyField(playOnEnableProperty);
            using (new EditorGUI.DisabledScope(stateMachineMode))
                EditorGUILayout.PropertyField(loopModeProperty);
            EditorGUILayout.PropertyField(speedProperty);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Rendering", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(backendPreferenceProperty);
            EditorGUILayout.PropertyField(billboardProperty);
            EditorGUILayout.PropertyField(materialOverrideProperty);
            EditorGUILayout.PropertyField(lightingModeProperty);
            EditorGUILayout.PropertyField(sortingLayerNameProperty);
            EditorGUILayout.PropertyField(sortingOrderProperty);
            EditorGUILayout.PropertyField(
                backgroundColorProperty,
                new GUIContent(
                    "Background",
                    "The component background restored whenever the active state has no backgroundColor."));

            bool propertiesChanged = serializedObject.ApplyModifiedProperties();
            if (embeddedSelectionChanged)
            {
                Undo.RecordObject(renderer, "Select embedded Lottie state machine");
                if (!ApplyEmbeddedMachineSelection(renderer, pendingEmbeddedMachineId))
                {
                    embeddedSelectionDiagnostic =
                        "The selected embedded machine is no longer available on this asset.";
                }
                else
                {
                    embeddedSelectionDiagnostic = string.Empty;
                    RecordRuntimeConfigurationChange(renderer);
                }
                serializedObject.Update();
            }

            if (renderer.Controller != previousController ||
                renderer.DebugController != previousActiveController)
            {
                previewPlaying = false;
                previewSeconds = 0f;
                previewClock = 0d;
            }
            else if (renderer.Asset != previousAsset)
            {
                previewPlaying = false;
                previewSeconds = 0f;
                previewClock = 0d;
                renderer.SeekSeconds(0f);
            }
            else if (propertiesChanged && renderer.DebugController == null)
            {
                // OnValidate rebuilds the backend; restore the inspected preview frame.
                if (renderer.LoopMode != previousLoopMode)
                    previewClock = previewSeconds;
                renderer.SeekSeconds(previewSeconds);
            }

            if (!string.IsNullOrEmpty(embeddedSelectionDiagnostic))
                EditorGUILayout.HelpBox(embeddedSelectionDiagnostic, MessageType.Warning);

            if (renderer.DebugController != null)
                DrawControllerDetails(renderer);
            else
            {
                DrawAssetDetails(renderer.Asset);
                DrawPreview(renderer);
            }

            DrawOpenUrlPolicy(renderer);
        }

        private void DrawControllerDetails(LottieRenderer renderer)
        {
            LottieAnimatorController controller = renderer.DebugController;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("State Machine", EditorStyles.boldLabel);
            if (controller == null)
                return;

            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.TextField(
                    "Playback Owner",
                    renderer.Controller != null ? "Explicit Controller" : "Embedded Machine");
                if (!string.IsNullOrEmpty(controller.MachineId))
                    EditorGUILayout.TextField("Machine ID", controller.MachineId);
                EditorGUILayout.IntField("States", controller.States.Length);
                EditorGUILayout.IntField("Parameters", controller.Parameters.Length);
                EditorGUILayout.IntField("Transitions", controller.Transitions.Length);
                EditorGUILayout.EnumPopup("Status", renderer.StateMachineStatus);
                EditorGUILayout.TextField(
                    EditorApplication.isPlaying ? "Current State" : "Default State",
                    EditorApplication.isPlaying
                        ? (string.IsNullOrEmpty(renderer.CurrentStateName)
                            ? "Not running"
                            : renderer.CurrentStateName)
                        : (controller.DefaultState != null
                            ? controller.DefaultState.Name
                            : "None"));

                LottieAnimatorTransition activeTween = renderer.DebugActiveTransition;
                string tween = activeTween != null
                    ? $"{activeTween.SourceStateId} → {renderer.DebugTweenTargetStateName} " +
                      $"({activeTween.Duration:0.###} s)"
                    : "None";
                EditorGUILayout.TextField("Active Tween", tween);
            }

            bool validController = controller.TryValidate(out string failure);
            if (!validController)
                EditorGUILayout.HelpBox(failure, MessageType.Warning);
            else if (EditorApplication.isPlaying && !string.IsNullOrEmpty(renderer.CurrentStateName))
                EditorGUILayout.HelpBox($"Playing {renderer.CurrentStateName}", MessageType.Info);

            if (!string.IsNullOrEmpty(renderer.LastStateMachineError))
                EditorGUILayout.HelpBox(renderer.LastStateMachineError, MessageType.Error);

            if (GUILayout.Button("Open Lottie Animator"))
                LottieAnimatorWindow.Open(controller);

            if (validController &&
                controller.SemanticMode == LottieAnimatorSemanticMode.DotLottieV2)
            {
                DrawRuntimeStateMachineControls(renderer);
            }
        }

        private bool DrawEmbeddedMachineSelector(
            LottieAsset source,
            out string pendingMachineId)
        {
            string[] labels = BuildEmbeddedMachineOptions(source, out string[] machineIds);
            int selectedIndex = FindMachineOption(
                machineIds,
                embeddedStateMachineIdProperty.stringValue);
            using (new EditorGUI.DisabledScope(labels.Length <= 1))
            {
                int nextIndex = EditorGUILayout.Popup(
                    new GUIContent(
                        "Embedded Machine",
                        "Direct Animation is the opt-out. Embedded state machines never start implicitly."),
                    selectedIndex,
                    labels);
                if (nextIndex != selectedIndex)
                {
                    pendingMachineId = machineIds[nextIndex];
                    return true;
                }
            }

            pendingMachineId = null;
            if (source != null && labels.Length == 1)
            {
                EditorGUILayout.HelpBox(
                    "This asset contains no embedded state machines.",
                    MessageType.None);
            }
            return false;
        }

        internal static string[] BuildEmbeddedMachineOptions(
            LottieAsset source,
            out string[] machineIds)
        {
            var labels = new List<string> { "Direct Animation (No State Machine)" };
            var ids = new List<string> { string.Empty };
            if (source != null)
            {
                ReadOnlySpan<LottieAnimatorController> controllers = source.EmbeddedControllers;
                for (var index = 0; index < controllers.Length; index++)
                {
                    LottieAnimatorController controller = controllers[index];
                    if (controller == null || string.IsNullOrEmpty(controller.MachineId))
                        continue;

                    string name = string.IsNullOrEmpty(controller.MachineName)
                        ? controller.MachineId
                        : controller.MachineName;
                    string label = string.Equals(
                        name,
                        controller.MachineId,
                        StringComparison.Ordinal)
                        ? name
                        : $"{name} ({controller.MachineId})";
                    if (controller == source.InitialEmbeddedController)
                        label += " — Initial";
                    labels.Add(label);
                    ids.Add(controller.MachineId);
                }
            }

            machineIds = ids.ToArray();
            return labels.ToArray();
        }

        internal static bool ApplyEmbeddedMachineSelection(
            LottieRenderer renderer,
            string machineId)
        {
            if (renderer == null)
                return false;
            if (string.IsNullOrEmpty(machineId))
            {
                renderer.ClearEmbeddedStateMachine();
                return true;
            }
            return renderer.SelectEmbeddedStateMachine(machineId);
        }

        private static int FindMachineOption(string[] machineIds, string selectedId)
        {
            for (var index = 1; index < machineIds.Length; index++)
            {
                if (string.Equals(machineIds[index], selectedId, StringComparison.Ordinal))
                    return index;
            }
            return 0;
        }

        private void DrawRuntimeStateMachineControls(LottieRenderer renderer)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Runtime Controls", EditorStyles.boldLabel);
            if (!EditorApplication.isPlaying)
            {
                EditorGUILayout.HelpBox(
                    "State-machine inputs and events are available in Play Mode.",
                    MessageType.Info);
                return;
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(renderer.IsStateMachineRunning))
                {
                    if (GUILayout.Button("Start"))
                    {
                        runtimeControlDiagnostic = renderer.StartStateMachine()
                            ? string.Empty
                            : RuntimeFailure(renderer, "The state machine could not start.");
                    }
                }
                using (new EditorGUI.DisabledScope(!renderer.IsStateMachineRunning))
                {
                    if (GUILayout.Button("Stop"))
                    {
                        renderer.StopStateMachine();
                        runtimeControlDiagnostic = string.Empty;
                    }
                }
            }

            ReadOnlySpan<LottieAnimatorParameter> parameters = renderer.AnimatorParameters;
            var supportedInputCount = 0;
            for (var index = 0; index < parameters.Length; index++)
            {
                LottieAnimatorParameter input = parameters[index];
                if (input == null)
                    continue;
                switch (input.Type)
                {
                    case LottieAnimatorParameterType.Numeric:
                        supportedInputCount++;
                        if (renderer.TryGetNumericInput(input.Name, out double numeric))
                        {
                            EditorGUI.BeginChangeCheck();
                            double nextNumeric = EditorGUILayout.DoubleField(input.Name, numeric);
                            if (EditorGUI.EndChangeCheck() &&
                                !renderer.SetNumericInput(input.Name, nextNumeric))
                            {
                                runtimeControlDiagnostic =
                                    $"Numeric input '{input.Name}' rejected the value.";
                            }
                        }
                        break;

                    case LottieAnimatorParameterType.String:
                        supportedInputCount++;
                        if (renderer.TryGetStringInput(input.Name, out string text))
                        {
                            EditorGUI.BeginChangeCheck();
                            string nextText = EditorGUILayout.TextField(input.Name, text);
                            if (EditorGUI.EndChangeCheck() &&
                                !renderer.SetStringInput(input.Name, nextText))
                            {
                                runtimeControlDiagnostic =
                                    $"String input '{input.Name}' rejected the value.";
                            }
                        }
                        break;

                    case LottieAnimatorParameterType.Boolean:
                        supportedInputCount++;
                        if (renderer.TryGetBooleanInput(input.Name, out bool boolean))
                        {
                            EditorGUI.BeginChangeCheck();
                            bool nextBoolean = EditorGUILayout.Toggle(input.Name, boolean);
                            if (EditorGUI.EndChangeCheck() &&
                                !renderer.SetBooleanInput(input.Name, nextBoolean))
                            {
                                runtimeControlDiagnostic =
                                    $"Boolean input '{input.Name}' rejected the value.";
                            }
                        }
                        break;

                    case LottieAnimatorParameterType.Event:
                        supportedInputCount++;
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            EditorGUILayout.PrefixLabel(input.Name);
                            if (GUILayout.Button("Fire") && !renderer.FireEvent(input.Name))
                            {
                                runtimeControlDiagnostic =
                                    $"Event input '{input.Name}' could not be fired.";
                            }
                        }
                        break;
                }
            }

            if (supportedInputCount == 0)
                EditorGUILayout.HelpBox("This machine has no runtime inputs.", MessageType.None);
            if (!string.IsNullOrEmpty(runtimeControlDiagnostic))
                EditorGUILayout.HelpBox(runtimeControlDiagnostic, MessageType.Warning);
        }

        private void DrawOpenUrlPolicy(LottieRenderer renderer)
        {
            if (!urlPolicyDraftInitialized ||
                string.IsNullOrEmpty(urlPolicyDiagnostic) && !UrlPolicyDraftMatches(renderer))
            {
                SyncUrlPolicyDraft(renderer);
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Open URL Security", EditorStyles.boldLabel);
            bool changed = false;
            bool requireInteraction = EditorGUILayout.Toggle(
                new GUIContent(
                    "Require Interaction",
                    "Only requests carrying trusted Click or PointerDown provenance are eligible."),
                urlPolicyRequireInteraction);
            if (requireInteraction != urlPolicyRequireInteraction)
            {
                urlPolicyRequireInteraction = requireInteraction;
                changed = true;
            }

            for (var index = 0; index < urlPolicyPatterns.Length; index++)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    string next = EditorGUILayout.TextField(
                        $"Allowed Pattern {index + 1}",
                        urlPolicyPatterns[index] ?? string.Empty);
                    if (!string.Equals(next, urlPolicyPatterns[index], StringComparison.Ordinal))
                    {
                        urlPolicyPatterns[index] = next;
                        changed = true;
                    }
                    if (GUILayout.Button("−", GUILayout.Width(24f)))
                    {
                        RemoveUrlPattern(index);
                        changed = true;
                        break;
                    }
                }
            }

            if (GUILayout.Button("Add Allowed Pattern"))
            {
                Array.Resize(ref urlPolicyPatterns, urlPolicyPatterns.Length + 1);
                urlPolicyPatterns[urlPolicyPatterns.Length - 1] = string.Empty;
                changed = true;
            }

            if (changed)
                CommitUrlPolicyDraft(renderer);

            if (!string.IsNullOrEmpty(urlPolicyDiagnostic))
            {
                EditorGUILayout.HelpBox(
                    $"Not applied: {urlPolicyDiagnostic} The last valid policy remains active.",
                    MessageType.Error);
            }
            else if (renderer.OpenUrlAllowedPatternCount == 0)
            {
                EditorGUILayout.HelpBox(
                    "The allowlist is empty, so every OpenUrl action is blocked.",
                    MessageType.Warning);
            }
            else
            {
                EditorGUILayout.HelpBox(
                    "Allowed requests are emitted to the host; the package never opens a URL directly.",
                    MessageType.Info);
            }
        }

        private void CommitUrlPolicyDraft(LottieRenderer renderer)
        {
            var candidate = new LottieOpenUrlPolicy();
            if (!candidate.TryConfigure(
                    urlPolicyRequireInteraction,
                    urlPolicyPatterns,
                    out urlPolicyDiagnostic))
            {
                return;
            }

            Undo.RecordObject(renderer, "Configure Lottie Open URL policy");
            if (!renderer.ConfigureOpenUrlPolicy(
                    urlPolicyRequireInteraction,
                    urlPolicyPatterns,
                    out urlPolicyDiagnostic))
            {
                return;
            }

            RecordRuntimeConfigurationChange(renderer);
            urlPolicyDiagnostic = string.Empty;
            SyncUrlPolicyDraft(renderer);
            serializedObject.Update();
        }

        private void SyncUrlPolicyDraft(LottieRenderer renderer)
        {
            urlPolicyRequireInteraction = renderer.OpenUrlRequiresUserInteraction;
            ReadOnlySpan<string> patterns = renderer.OpenUrlAllowedPatterns;
            urlPolicyPatterns = patterns.Length == 0
                ? Array.Empty<string>()
                : patterns.ToArray();
            urlPolicyDraftInitialized = true;
        }

        private bool UrlPolicyDraftMatches(LottieRenderer renderer)
        {
            if (urlPolicyRequireInteraction != renderer.OpenUrlRequiresUserInteraction)
                return false;
            ReadOnlySpan<string> patterns = renderer.OpenUrlAllowedPatterns;
            if (patterns.Length != urlPolicyPatterns.Length)
                return false;
            for (var index = 0; index < patterns.Length; index++)
            {
                if (!string.Equals(
                        patterns[index],
                        urlPolicyPatterns[index],
                        StringComparison.Ordinal))
                {
                    return false;
                }
            }
            return true;
        }

        private void RemoveUrlPattern(int removeIndex)
        {
            var next = new string[urlPolicyPatterns.Length - 1];
            if (removeIndex > 0)
                Array.Copy(urlPolicyPatterns, 0, next, 0, removeIndex);
            if (removeIndex < next.Length)
            {
                Array.Copy(
                    urlPolicyPatterns,
                    removeIndex + 1,
                    next,
                    removeIndex,
                    next.Length - removeIndex);
            }
            urlPolicyPatterns = next;
        }

        private static string RuntimeFailure(LottieRenderer renderer, string fallback)
        {
            return string.IsNullOrEmpty(renderer.LastStateMachineError)
                ? fallback
                : renderer.LastStateMachineError;
        }

        private static void RecordRuntimeConfigurationChange(LottieRenderer renderer)
        {
            EditorUtility.SetDirty(renderer);
            PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
        }

        private void OnUndoRedo()
        {
            if (target is LottieRenderer renderer)
            {
                urlPolicyDiagnostic = string.Empty;
                SyncUrlPolicyDraft(renderer);
                serializedObject.UpdateIfRequiredOrScript();
                Repaint();
            }
        }

        private void DrawAssetDetails(LottieAsset asset)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Imported Animation", EditorStyles.boldLabel);
            if (asset == null)
            {
                EditorGUILayout.HelpBox("Assign an imported Lottie asset to inspect and preview it.", MessageType.Info);
                return;
            }

            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.TextField("Name", asset.AnimationName);
                EditorGUILayout.TextField("Animation ID", asset.AnimationId);
                EditorGUILayout.TextField("Lottie Version", asset.SourceVersion);
                EditorGUILayout.TextField("Dimensions", $"{asset.Width} × {asset.Height}");
                EditorGUILayout.FloatField("Frame Rate", asset.FrameRate);
                EditorGUILayout.FloatField("Duration (seconds)", asset.DurationSeconds);
                EditorGUILayout.TextField("Frame Range", $"{asset.InFrame:0.###} – {asset.OutFrame:0.###}");
                EditorGUILayout.IntField("Baked Frames", asset.BakedFrameCount);
                EditorGUILayout.EnumPopup("Preferred Route", asset.PreferredRenderPath);
                EditorGUILayout.EnumFlagsField("Native Features", asset.NativeFeatures);
            }

            if (asset.PreferredRenderPath == RenderPath.Native)
            {
                EditorGUILayout.HelpBox(
                    $"This asset prefers the native backend for: {asset.NativeFeatures}. " +
                    "The runtime uses ThorVG when a compatible plugin is available and otherwise warns before rendering its baked mesh-able subset.",
                    MessageType.Warning);
            }

            if (!string.IsNullOrWhiteSpace(asset.FeatureReport))
                EditorGUILayout.HelpBox(asset.FeatureReport, MessageType.Info);

            if (!string.IsNullOrWhiteSpace(asset.ImportDiagnostic))
            {
                EditorGUILayout.HelpBox(
                    asset.ImportDiagnostic,
                    asset.IsValid ? MessageType.Info : MessageType.Error);
            }
            else if (!asset.IsValid)
            {
                EditorGUILayout.HelpBox("The imported asset is invalid and cannot be previewed.", MessageType.Error);
            }
        }

        private void DrawPreview(LottieRenderer renderer)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Edit Mode Preview", EditorStyles.boldLabel);

            LottieAsset asset = renderer.Asset;
            bool validAsset = asset != null && asset.IsValid && asset.DurationSeconds > 0f;
            bool editMode = !EditorApplication.isPlayingOrWillChangePlaymode;
            bool canPreview = validAsset && editMode && renderer.isActiveAndEnabled;

            if (validAsset && !renderer.isActiveAndEnabled)
                EditorGUILayout.HelpBox("Enable the component and its GameObject to preview the runtime render path.", MessageType.Warning);
            if (!editMode)
                EditorGUILayout.HelpBox("Edit Mode preview controls are disabled while entering or running Play Mode.", MessageType.Info);

            using (new EditorGUI.DisabledScope(!canPreview))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(previewPlaying))
                    {
                        if (GUILayout.Button("Play"))
                        {
                            if (renderer.LoopMode == LottieLoopMode.Once)
                            {
                                if (renderer.Speed >= 0f && previewSeconds >= asset.DurationSeconds)
                                    Scrub(renderer, 0f);
                                else if (renderer.Speed < 0f && previewSeconds <= 0f)
                                    Scrub(renderer, asset.DurationSeconds);
                            }

                            previewPlaying = true;
                            lastUpdateTime = EditorApplication.timeSinceStartup;
                        }
                    }

                    using (new EditorGUI.DisabledScope(!previewPlaying))
                    {
                        if (GUILayout.Button("Pause"))
                            previewPlaying = false;
                    }

                    if (GUILayout.Button("Stop"))
                    {
                        previewPlaying = false;
                        Scrub(renderer, 0f);
                    }
                }

                if (validAsset)
                {
                    EditorGUI.BeginChangeCheck();
                    float seconds = EditorGUILayout.Slider(
                        "Seconds",
                        previewSeconds,
                        0f,
                        asset.DurationSeconds);
                    if (EditorGUI.EndChangeCheck())
                    {
                        previewPlaying = false;
                        Scrub(renderer, seconds);
                    }

                    float currentFrame = asset.InFrame + previewSeconds * asset.FrameRate;
                    EditorGUI.BeginChangeCheck();
                    float frame = EditorGUILayout.Slider(
                        "Frame",
                        currentFrame,
                        asset.InFrame,
                        asset.OutFrame);
                    if (EditorGUI.EndChangeCheck())
                    {
                        previewPlaying = false;
                        Scrub(renderer, (frame - asset.InFrame) / asset.FrameRate);
                    }
                }
            }
        }

        private void OnEditorUpdate()
        {
            double now = EditorApplication.timeSinceStartup;
            double deltaSeconds = now - lastUpdateTime;
            lastUpdateTime = now;

            if (EditorApplication.isPlaying && target is LottieRenderer liveRenderer &&
                liveRenderer.DebugController != null)
            {
                previewPlaying = false;
                if (now >= nextControllerRepaint)
                {
                    nextControllerRepaint = now + 0.1d;
                    Repaint();
                }
                return;
            }

            if (!previewPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode)
                    previewPlaying = false;
                return;
            }

            if (!(target is LottieRenderer renderer))
            {
                previewPlaying = false;
                return;
            }

            if (renderer.DebugController != null)
            {
                previewPlaying = false;
                return;
            }

            LottieAsset asset = renderer.Asset;
            if (asset == null || !asset.IsValid || asset.DurationSeconds <= 0f || !renderer.isActiveAndEnabled)
            {
                previewPlaying = false;
                return;
            }

            float duration = asset.DurationSeconds;
            previewClock += deltaSeconds * renderer.Speed;

            switch (renderer.LoopMode)
            {
                case LottieLoopMode.Once:
                    if (previewClock <= 0d)
                    {
                        previewClock = 0d;
                        previewPlaying = false;
                    }
                    else if (previewClock >= duration)
                    {
                        previewClock = duration;
                        previewPlaying = false;
                    }
                    previewSeconds = (float)previewClock;
                    break;

                case LottieLoopMode.Loop:
                    previewSeconds = Mathf.Repeat((float)previewClock, duration);
                    previewClock = previewSeconds;
                    break;

                case LottieLoopMode.PingPong:
                    float period = duration * 2f;
                    float phase = Mathf.Repeat((float)previewClock, period);
                    previewClock = phase;
                    previewSeconds = phase <= duration ? phase : period - phase;
                    break;
            }

            renderer.SeekSeconds(previewSeconds);
            Repaint();
            SceneView.RepaintAll();
        }

        private void Scrub(LottieRenderer renderer, float seconds)
        {
            LottieAsset asset = renderer.Asset;
            previewSeconds = asset != null
                ? Mathf.Clamp(seconds, 0f, asset.DurationSeconds)
                : 0f;
            previewClock = previewSeconds;
            renderer.SeekSeconds(previewSeconds);
            Repaint();
            SceneView.RepaintAll();
        }
    }
}
