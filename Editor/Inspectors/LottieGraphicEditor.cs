using BabyCheese.Lottie.UGUI;
using UnityEditor;
using UnityEngine;

namespace BabyCheese.Lottie.Editor
{
    [CustomEditor(typeof(LottieGraphic))]
    public sealed class LottieGraphicEditor : UnityEditor.Editor
    {
        private SerializedProperty assetProperty;
        private SerializedProperty controllerProperty;
        private SerializedProperty playOnEnableProperty;
        private SerializedProperty loopModeProperty;
        private SerializedProperty backendPreferenceProperty;
        private SerializedProperty speedProperty;
        private SerializedProperty backgroundColorProperty;
        private SerializedProperty preserveAspectProperty;
        private SerializedProperty embeddedStateMachineIdProperty;
        private SerializedProperty openUrlPolicyProperty;
        private SerializedProperty colorProperty;
        private SerializedProperty materialProperty;
        private SerializedProperty raycastTargetProperty;
        private SerializedProperty maskableProperty;

        private bool previewPlaying;
        private float previewSeconds;
        private double previewClock;
        private double lastUpdateTime;

        private void OnEnable()
        {
            assetProperty = serializedObject.FindProperty("asset");
            controllerProperty = serializedObject.FindProperty("controller");
            playOnEnableProperty = serializedObject.FindProperty("playOnEnable");
            loopModeProperty = serializedObject.FindProperty("loopMode");
            backendPreferenceProperty = serializedObject.FindProperty("backendPreference");
            speedProperty = serializedObject.FindProperty("speed");
            backgroundColorProperty = serializedObject.FindProperty("backgroundColor");
            preserveAspectProperty = serializedObject.FindProperty("preserveAspect");
            embeddedStateMachineIdProperty =
                serializedObject.FindProperty("embeddedStateMachineId");
            openUrlPolicyProperty = serializedObject.FindProperty("openUrlPolicy");
            colorProperty = serializedObject.FindProperty("m_Color");
            materialProperty = serializedObject.FindProperty("m_Material");
            raycastTargetProperty = serializedObject.FindProperty("m_RaycastTarget");
            maskableProperty = serializedObject.FindProperty("m_Maskable");

            if (target is LottieGraphic graphic)
            {
                previewSeconds = graphic.TimeSeconds;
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
            if (!(target is LottieGraphic graphic))
                return;

            serializedObject.Update();

            EditorGUILayout.LabelField("Playback", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(
                controllerProperty,
                new GUIContent(
                    "Controller (Explicit)",
                    "An explicit controller takes precedence over an embedded machine."));
            bool explicitController = controllerProperty.objectReferenceValue != null;
            using (new EditorGUI.DisabledScope(explicitController))
                EditorGUILayout.PropertyField(assetProperty);
            DrawEmbeddedMachineSelector(assetProperty.objectReferenceValue as LottieAsset);
            bool stateMachineMode = explicitController ||
                                    !string.IsNullOrEmpty(
                                        embeddedStateMachineIdProperty.stringValue);
            EditorGUILayout.PropertyField(playOnEnableProperty);
            using (new EditorGUI.DisabledScope(stateMachineMode))
                EditorGUILayout.PropertyField(loopModeProperty);
            EditorGUILayout.PropertyField(speedProperty);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Canvas Rendering", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(backendPreferenceProperty);
            EditorGUILayout.PropertyField(preserveAspectProperty);
            EditorGUILayout.PropertyField(colorProperty, new GUIContent("Tint"));
            EditorGUILayout.PropertyField(backgroundColorProperty, new GUIContent("Background"));
            EditorGUILayout.PropertyField(materialProperty, new GUIContent("Material Override"));
            EditorGUILayout.PropertyField(raycastTargetProperty);
            EditorGUILayout.PropertyField(maskableProperty);
            if (GUILayout.Button("Set Native Size"))
            {
                Undo.RecordObject(graphic.rectTransform, "Set native Lottie size");
                graphic.SetNativeSize();
                EditorUtility.SetDirty(graphic.rectTransform);
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Trusted URL Policy", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(openUrlPolicyProperty, true);

            bool propertiesChanged = serializedObject.ApplyModifiedProperties();
            if (propertiesChanged)
            {
                EditorUtility.SetDirty(graphic);
                PrefabUtility.RecordPrefabInstancePropertyModifications(graphic);
            }

            LottieAnimatorController activeController = graphic.DebugController;
            if (activeController != null)
            {
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("State Machine", EditorStyles.boldLabel);
                using (new EditorGUI.DisabledScope(true))
                {
                    EditorGUILayout.TextField("Machine", activeController.name);
                    EditorGUILayout.EnumPopup("Status", graphic.StateMachineStatus);
                    EditorGUILayout.TextField(
                        "Current State",
                        string.IsNullOrEmpty(graphic.CurrentStateName)
                            ? "Not running"
                            : graphic.CurrentStateName);
                }
                if (GUILayout.Button("Open Lottie Animator"))
                    LottieAnimatorWindow.Open(activeController);
            }
            else
            {
                DrawPreview(graphic);
            }
        }

        private void DrawEmbeddedMachineSelector(LottieAsset source)
        {
            string[] labels = LottieRendererEditor.BuildEmbeddedMachineOptions(
                source,
                out string[] machineIds);
            int selectedIndex = 0;
            for (var index = 1; index < machineIds.Length; index++)
            {
                if (machineIds[index] != embeddedStateMachineIdProperty.stringValue)
                    continue;
                selectedIndex = index;
                break;
            }
            using (new EditorGUI.DisabledScope(
                       controllerProperty.objectReferenceValue != null || labels.Length <= 1))
            {
                int nextIndex = EditorGUILayout.Popup(
                    new GUIContent(
                        "Embedded Machine",
                        "Direct Animation opts out of imported state-machine playback."),
                    selectedIndex,
                    labels);
                if (nextIndex != selectedIndex)
                    embeddedStateMachineIdProperty.stringValue = machineIds[nextIndex];
            }
        }

        private void DrawPreview(LottieGraphic graphic)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Edit Mode Preview", EditorStyles.boldLabel);
            LottieAsset source = graphic.Asset;
            bool validAsset = source != null && source.IsValid && source.DurationSeconds > 0f;
            bool editMode = !EditorApplication.isPlayingOrWillChangePlaymode;
            bool canPreview = validAsset && editMode && graphic.isActiveAndEnabled;

            if (validAsset)
            {
                using (new EditorGUI.DisabledScope(true))
                {
                    EditorGUILayout.TextField("Dimensions", $"{source.Width} × {source.Height}");
                    EditorGUILayout.FloatField("Duration", source.DurationSeconds);
                }
            }
            else
            {
                EditorGUILayout.HelpBox(
                    "Assign a valid imported Lottie asset to preview it.",
                    MessageType.Info);
            }

            using (new EditorGUI.DisabledScope(!canPreview))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Play"))
                    {
                        previewPlaying = true;
                        lastUpdateTime = EditorApplication.timeSinceStartup;
                    }
                    if (GUILayout.Button("Pause"))
                        previewPlaying = false;
                    if (GUILayout.Button("Stop"))
                    {
                        previewPlaying = false;
                        Scrub(graphic, 0f);
                    }
                }
                if (validAsset)
                {
                    EditorGUI.BeginChangeCheck();
                    float seconds = EditorGUILayout.Slider(
                        "Seconds",
                        previewSeconds,
                        0f,
                        source.DurationSeconds);
                    if (EditorGUI.EndChangeCheck())
                    {
                        previewPlaying = false;
                        Scrub(graphic, seconds);
                    }
                }
            }
        }

        private void OnEditorUpdate()
        {
            double now = EditorApplication.timeSinceStartup;
            double deltaSeconds = now - lastUpdateTime;
            lastUpdateTime = now;
            if (!previewPlaying || EditorApplication.isPlayingOrWillChangePlaymode ||
                !(target is LottieGraphic graphic) || graphic.DebugController != null)
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode)
                    previewPlaying = false;
                return;
            }

            LottieAsset source = graphic.Asset;
            if (source == null || !source.IsValid || source.DurationSeconds <= 0f ||
                !graphic.isActiveAndEnabled)
            {
                previewPlaying = false;
                return;
            }

            previewClock += deltaSeconds * graphic.Speed;
            switch (graphic.LoopMode)
            {
                case LottieLoopMode.Once:
                    previewClock = Mathf.Clamp((float)previewClock, 0f, source.DurationSeconds);
                    previewSeconds = (float)previewClock;
                    if (previewSeconds <= 0f || previewSeconds >= source.DurationSeconds)
                        previewPlaying = false;
                    break;
                case LottieLoopMode.Loop:
                    previewSeconds = Mathf.Repeat((float)previewClock, source.DurationSeconds);
                    previewClock = previewSeconds;
                    break;
                case LottieLoopMode.PingPong:
                    float period = source.DurationSeconds * 2f;
                    float phase = Mathf.Repeat((float)previewClock, period);
                    previewClock = phase;
                    previewSeconds = phase <= source.DurationSeconds
                        ? phase
                        : period - phase;
                    break;
            }
            graphic.SeekSeconds(previewSeconds);
            Repaint();
            SceneView.RepaintAll();
        }

        private void Scrub(LottieGraphic graphic, float seconds)
        {
            LottieAsset source = graphic.Asset;
            previewSeconds = source != null
                ? Mathf.Clamp(seconds, 0f, source.DurationSeconds)
                : 0f;
            previewClock = previewSeconds;
            graphic.SeekSeconds(previewSeconds);
            Repaint();
            SceneView.RepaintAll();
        }
    }
}
