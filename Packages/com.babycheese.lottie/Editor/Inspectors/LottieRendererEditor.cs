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

        private bool previewPlaying;
        private float previewSeconds;
        private double previewClock;
        private double lastUpdateTime;
        private double nextControllerRepaint;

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

            if (target is LottieRenderer renderer)
            {
                previewSeconds = renderer.TimeSeconds;
                previewClock = previewSeconds;
            }

            lastUpdateTime = EditorApplication.timeSinceStartup;
            EditorApplication.update -= OnEditorUpdate;
            EditorApplication.update += OnEditorUpdate;
        }

        private void OnDisable()
        {
            previewPlaying = false;
            EditorApplication.update -= OnEditorUpdate;
        }

        public override void OnInspectorGUI()
        {
            if (!(target is LottieRenderer renderer))
                return;

            serializedObject.Update();
            LottieAsset previousAsset = renderer.Asset;
            LottieAnimatorController previousController = renderer.Controller;
            LottieLoopMode previousLoopMode = renderer.LoopMode;

            EditorGUILayout.LabelField("Playback", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(controllerProperty);
            bool controllerMode = controllerProperty.objectReferenceValue != null;
            using (new EditorGUI.DisabledScope(controllerMode))
                EditorGUILayout.PropertyField(assetProperty);
            if (controllerMode)
            {
                EditorGUILayout.HelpBox(
                    "Controller mode: each state chooses its Lottie motion, speed, and loop mode. " +
                    "The component Speed remains a global multiplier.",
                    MessageType.Info);
                if (GUILayout.Button("Open Lottie Animator"))
                {
                    LottieAnimatorWindow.Open(
                        controllerProperty.objectReferenceValue as LottieAnimatorController);
                }
            }
            EditorGUILayout.PropertyField(playOnEnableProperty);
            using (new EditorGUI.DisabledScope(controllerMode))
                EditorGUILayout.PropertyField(loopModeProperty);
            EditorGUILayout.PropertyField(backendPreferenceProperty);
            EditorGUILayout.PropertyField(speedProperty);
            EditorGUILayout.PropertyField(billboardProperty);
            EditorGUILayout.PropertyField(materialOverrideProperty);
            EditorGUILayout.PropertyField(lightingModeProperty);
            EditorGUILayout.PropertyField(sortingLayerNameProperty);
            EditorGUILayout.PropertyField(sortingOrderProperty);

            bool propertiesChanged = serializedObject.ApplyModifiedProperties();
            if (renderer.Controller != previousController)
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
            else if (propertiesChanged && renderer.Controller == null)
            {
                // OnValidate rebuilds the backend; restore the inspected preview frame.
                if (renderer.LoopMode != previousLoopMode)
                    previewClock = previewSeconds;
                renderer.SeekSeconds(previewSeconds);
            }

            if (renderer.Controller != null)
                DrawControllerDetails(renderer);
            else
            {
                DrawAssetDetails(renderer.Asset);
                DrawPreview(renderer);
            }
        }

        private static void DrawControllerDetails(LottieRenderer renderer)
        {
            LottieAnimatorController controller = renderer.Controller;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Lottie Animator", EditorStyles.boldLabel);
            if (controller == null)
                return;

            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.IntField("States", controller.States.Length);
                EditorGUILayout.IntField("Parameters", controller.Parameters.Length);
                EditorGUILayout.IntField("Transitions", controller.Transitions.Length);
                EditorGUILayout.TextField(
                    EditorApplication.isPlaying ? "Current State" : "Default State",
                    EditorApplication.isPlaying
                        ? (string.IsNullOrEmpty(renderer.CurrentStateName)
                            ? "Not running"
                            : renderer.CurrentStateName)
                        : (controller.DefaultState != null
                            ? controller.DefaultState.Name
                            : "None"));
            }

            if (!controller.TryValidate(out string failure))
                EditorGUILayout.HelpBox(failure, MessageType.Warning);
            else if (EditorApplication.isPlaying && !string.IsNullOrEmpty(renderer.CurrentStateName))
                EditorGUILayout.HelpBox($"Playing {renderer.CurrentStateName}", MessageType.Info);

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
                liveRenderer.Controller != null)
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

            if (renderer.Controller != null)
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
