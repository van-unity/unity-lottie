using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.Experimental.GraphView;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace BabyCheese.Lottie.Editor
{
    internal sealed class LottieAnimatorWindow : EditorWindow
    {
        private const float ParametersWidth = 230f;
        private const float InspectorWidth = 300f;
        private const string RuntimeValueLabelName = "lottie-runtime-input-value";

        [SerializeField] private LottieAnimatorController controller;

        private ObjectField controllerField;
        private ToolbarButton saveButton;
        private ToolbarMenu parameterAddMenu;
        private VisualElement readOnlyBanner;
        private Label readOnlyLabel;
        private Label statusLabel;
        private Label liveStateLabel;
        private ScrollView parametersScroll;
        private ScrollView inspectorScroll;
        private LottieAnimatorGraphView graphView;
        private string selectedStateId = string.Empty;
        private string selectedTransitionId = string.Empty;
        private string selectedParameterId = string.Empty;
        private int observedRevision;
        private double nextLiveStateRefresh;
        private bool refreshQueued;

        [MenuItem("Window/Animation/Lottie Animator")]
        private static void OpenFromMenu()
        {
            LottieAnimatorController selected = Selection.activeObject as LottieAnimatorController;
            Open(selected);
        }

        internal static LottieAnimatorWindow Open(LottieAnimatorController source)
        {
            var window = GetWindow<LottieAnimatorWindow>();
            window.titleContent = new GUIContent("Lottie Animator");
            window.minSize = new Vector2(840f, 420f);
            window.Show();
            if (source != null)
                window.SetController(source, true);
            return window;
        }

        [OnOpenAsset]
        private static bool OpenControllerAsset(int instanceId, int line)
        {
#pragma warning disable CS0618
            if (EditorUtility.InstanceIDToObject(instanceId) is not LottieAnimatorController source)
#pragma warning restore CS0618
                return false;
            Open(source);
            return true;
        }

        private void OnEnable()
        {
            Undo.undoRedoPerformed -= OnUndoRedo;
            Undo.undoRedoPerformed += OnUndoRedo;
            EditorApplication.update -= OnEditorUpdate;
            EditorApplication.update += OnEditorUpdate;
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= OnUndoRedo;
            EditorApplication.update -= OnEditorUpdate;
        }

        public void CreateGUI()
        {
            rootVisualElement.Clear();
            rootVisualElement.style.flexDirection = FlexDirection.Column;

            BuildToolbar();
            BuildReadOnlyBanner();

            var workspace = new VisualElement();
            workspace.style.flexDirection = FlexDirection.Row;
            workspace.style.flexGrow = 1f;
            workspace.style.minHeight = 0f;
            rootVisualElement.Add(workspace);

            workspace.Add(BuildParametersRail());

            graphView = new LottieAnimatorGraphView(this);
            graphView.style.flexGrow = 1f;
            graphView.style.minWidth = 280f;
            workspace.Add(graphView);

            workspace.Add(BuildInspectorRail());

            if (controller != null)
                observedRevision = controller.Revision;
            RefreshAll();
            if (controller != null)
                graphView.schedule.Execute(() => graphView.FrameAll());
        }

        private void BuildToolbar()
        {
            var toolbar = new Toolbar();
            toolbar.style.flexShrink = 0f;

            controllerField = new ObjectField("Controller")
            {
                objectType = typeof(LottieAnimatorController),
                allowSceneObjects = false
            };
            controllerField.style.width = 360f;
            controllerField.SetValueWithoutNotify(controller);
            controllerField.RegisterValueChangedCallback(
                evt => SetController(evt.newValue as LottieAnimatorController, true));
            toolbar.Add(controllerField);

            var createButton = new ToolbarButton(CreateController) { text = "Create" };
            createButton.tooltip = "Create a Lottie Animator Controller asset.";
            toolbar.Add(createButton);

            saveButton = new ToolbarButton(SaveController) { text = "Save" };
            saveButton.tooltip = "Save the selected controller asset.";
            toolbar.Add(saveButton);

            var spacer = new VisualElement();
            spacer.style.flexGrow = 1f;
            toolbar.Add(spacer);

            liveStateLabel = new Label();
            liveStateLabel.style.unityTextAlign = TextAnchor.MiddleRight;
            liveStateLabel.style.marginRight = 8f;
            toolbar.Add(liveStateLabel);

            statusLabel = new Label();
            statusLabel.style.unityTextAlign = TextAnchor.MiddleRight;
            statusLabel.style.marginRight = 6f;
            toolbar.Add(statusLabel);

            rootVisualElement.Add(toolbar);
        }

        private void BuildReadOnlyBanner()
        {
            readOnlyBanner = new VisualElement();
            readOnlyBanner.style.flexDirection = FlexDirection.Column;
            readOnlyBanner.style.alignItems = Align.Stretch;
            readOnlyBanner.style.paddingLeft = 10f;
            readOnlyBanner.style.paddingRight = 8f;
            readOnlyBanner.style.paddingTop = 6f;
            readOnlyBanner.style.paddingBottom = 6f;
            readOnlyBanner.style.backgroundColor = EditorGUIUtility.isProSkin
                ? new Color(0.34f, 0.24f, 0.08f)
                : new Color(1f, 0.82f, 0.45f);
            readOnlyLabel = new Label();
            readOnlyLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            readOnlyLabel.style.minWidth = 0f;
            readOnlyLabel.style.whiteSpace = WhiteSpace.Normal;
            readOnlyBanner.Add(readOnlyLabel);
            var extract = new Button(ExtractEditableCopy) { text = "Extract Editable Copy…" };
            extract.style.alignSelf = Align.FlexEnd;
            extract.style.marginTop = 4f;
            extract.tooltip = "Create an independent standalone controller that reimport will not overwrite.";
            readOnlyBanner.Add(extract);
            rootVisualElement.Add(readOnlyBanner);
        }

        private VisualElement BuildParametersRail()
        {
            var rail = CreateRail(ParametersWidth, true);

            var header = new Toolbar();
            var label = new Label("Parameters");
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
            label.style.flexGrow = 1f;
            label.style.unityTextAlign = TextAnchor.MiddleLeft;
            label.style.marginLeft = 4f;
            header.Add(label);

            parameterAddMenu = new ToolbarMenu { text = "+" };
            parameterAddMenu.tooltip = "Add a parameter.";
            parameterAddMenu.menu.AppendAction("Float", _ => AddParameter(LottieAnimatorParameterType.Float));
            parameterAddMenu.menu.AppendAction("Integer", _ => AddParameter(LottieAnimatorParameterType.Integer));
            parameterAddMenu.menu.AppendAction("Bool", _ => AddParameter(LottieAnimatorParameterType.Bool));
            parameterAddMenu.menu.AppendAction("Trigger", _ => AddParameter(LottieAnimatorParameterType.Trigger));
            header.Add(parameterAddMenu);
            rail.Add(header);

            parametersScroll = new ScrollView(ScrollViewMode.Vertical);
            parametersScroll.style.flexGrow = 1f;
            rail.Add(parametersScroll);
            return rail;
        }

        private VisualElement BuildInspectorRail()
        {
            var rail = CreateRail(InspectorWidth, false);
            var header = new Toolbar();
            var label = new Label("Inspector");
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
            label.style.marginLeft = 4f;
            header.Add(label);
            rail.Add(header);

            inspectorScroll = new ScrollView(ScrollViewMode.Vertical);
            inspectorScroll.style.flexGrow = 1f;
            inspectorScroll.style.paddingLeft = 8f;
            inspectorScroll.style.paddingRight = 8f;
            inspectorScroll.style.paddingTop = 8f;
            inspectorScroll.style.paddingBottom = 8f;
            rail.Add(inspectorScroll);
            return rail;
        }

        private static VisualElement CreateRail(float width, bool rightBorder)
        {
            var rail = new VisualElement();
            rail.style.width = width;
            rail.style.flexShrink = 0f;
            rail.style.backgroundColor = EditorGUIUtility.isProSkin
                ? new Color(0.18f, 0.18f, 0.18f)
                : new Color(0.78f, 0.78f, 0.78f);
            Color border = EditorGUIUtility.isProSkin
                ? new Color(0.10f, 0.10f, 0.10f)
                : new Color(0.55f, 0.55f, 0.55f);
            if (rightBorder)
            {
                rail.style.borderRightWidth = 1f;
                rail.style.borderRightColor = border;
            }
            else
            {
                rail.style.borderLeftWidth = 1f;
                rail.style.borderLeftColor = border;
            }
            return rail;
        }

        private void SetController(LottieAnimatorController value, bool frameGraph)
        {
            controller = value;
            if (controllerField != null)
                controllerField.SetValueWithoutNotify(value);
            observedRevision = value != null ? value.Revision : 0;
            selectedStateId = string.Empty;
            selectedTransitionId = string.Empty;
            selectedParameterId = string.Empty;
            RefreshAll();
            if (frameGraph && graphView != null && value != null)
                graphView.schedule.Execute(() => graphView.FrameAll());
        }

        private void CreateController()
        {
            string path = EditorUtility.SaveFilePanelInProject(
                "Create Lottie Animator Controller",
                "LottieAnimatorController",
                "asset",
                "Choose where to save the controller.");
            if (string.IsNullOrEmpty(path))
                return;

            var created = CreateInstance<LottieAnimatorController>();
            AssetDatabase.CreateAsset(created, path);
            AssetDatabase.SaveAssetIfDirty(created);
            Selection.activeObject = created;
            SetController(created, true);
        }

        private void SaveController()
        {
            if (controller != null)
                AssetDatabase.SaveAssetIfDirty(controller);
            UpdateStatus();
        }

        private void OnUndoRedo()
        {
            if (controller != null)
                observedRevision = controller.Revision;
            RefreshAll();
        }

        private void OnEditorUpdate()
        {
            if (controller != null && controller.Revision != observedRevision)
            {
                observedRevision = controller.Revision;
                RefreshAll();
            }

            if (EditorApplication.timeSinceStartup < nextLiveStateRefresh)
                return;
            nextLiveStateRefresh = EditorApplication.timeSinceStartup + 0.1d;
            RefreshLiveState();
        }

        private void RefreshLiveState()
        {
            string activeStateId = string.Empty;
            string activeStateName = string.Empty;
            string activeTransitionId = string.Empty;
            string tweenTargetStateId = string.Empty;
            string tweenTargetStateName = string.Empty;
            bool waitingForSelection = false;
            LottieRenderer renderer = null;
            if (EditorApplication.isPlaying && controller != null)
            {
                if (Selection.activeGameObject != null)
                {
                    LottieRenderer selectedRenderer =
                        Selection.activeGameObject.GetComponent<LottieRenderer>();
                    if (selectedRenderer != null && selectedRenderer.DebugController == controller)
                        renderer = selectedRenderer;
                }

                if (renderer != null)
                {
                    activeStateId = renderer.CurrentStateId;
                    activeStateName = renderer.CurrentStateName;
                    activeTransitionId = renderer.DebugActiveTransition?.Id ?? string.Empty;
                    tweenTargetStateName = renderer.DebugTweenTargetStateName;
                    tweenTargetStateId = controller.FindStateByName(tweenTargetStateName)?.Id ??
                                         string.Empty;
                }
                else
                {
                    waitingForSelection = true;
                }
            }

            graphView?.SetLiveState(activeStateId, activeTransitionId, tweenTargetStateId);
            RefreshLiveInputValues(renderer);
            if (liveStateLabel != null)
            {
                liveStateLabel.text = !string.IsNullOrEmpty(tweenTargetStateName)
                    ? $"Tween: {activeStateName} → {tweenTargetStateName}"
                    : !string.IsNullOrEmpty(activeStateName)
                    ? $"{renderer.StateMachineStatus}: {activeStateName}"
                    : waitingForSelection
                        ? "Select a matching renderer for live state"
                        : string.Empty;
            }
        }

        private void RefreshLiveInputValues(LottieRenderer renderer)
        {
            if (parametersScroll == null || controller == null)
                return;
            foreach (VisualElement row in parametersScroll.Children())
            {
                if (row.userData is not string parameterId)
                    continue;
                LottieAnimatorParameter parameter = controller.FindParameterById(parameterId);
                Label valueLabel = row.Q<Label>(RuntimeValueLabelName);
                if (parameter == null || valueLabel == null)
                    continue;

                valueLabel.text = FormatInputValue(parameter, renderer, out bool isLive);
                valueLabel.tooltip = isLive
                    ? "Current runtime value from the selected LottieRenderer."
                    : "Serialized input default.";
                valueLabel.style.unityFontStyleAndWeight = isLive
                    ? FontStyle.Bold
                    : FontStyle.Normal;
            }
        }

        private static string FormatInputValue(
            LottieAnimatorParameter parameter,
            LottieRenderer renderer,
            out bool isLive)
        {
            isLive = renderer != null && renderer.IsStateMachineRunning;
            if (isLive)
            {
                switch (parameter.Type)
                {
                    case LottieAnimatorParameterType.Numeric
                        when renderer.TryGetNumericInput(parameter.Name, out double numeric):
                        return numeric.ToString("R");
                    case LottieAnimatorParameterType.String
                        when renderer.TryGetStringInput(parameter.Name, out string text):
                        return text;
                    case LottieAnimatorParameterType.Boolean
                        when renderer.TryGetBooleanInput(parameter.Name, out bool boolean):
                        return boolean.ToString();
                    case LottieAnimatorParameterType.Event:
                        return "Event";
                    default:
                        isLive = false;
                        break;
                }
            }

            return parameter.Type switch
            {
                LottieAnimatorParameterType.Numeric => parameter.DefaultNumeric.ToString("R"),
                LottieAnimatorParameterType.String => parameter.DefaultString,
                LottieAnimatorParameterType.Boolean => parameter.DefaultBool.ToString(),
                LottieAnimatorParameterType.Event => "Event",
                _ => string.Empty
            };
        }

        private void RefreshAll()
        {
            if (graphView == null || parametersScroll == null || inspectorScroll == null)
                return;
            graphView.Populate(controller, selectedStateId, selectedTransitionId);
            RebuildParameters();
            RebuildInspector();
            parameterAddMenu?.SetEnabled(CanEditGraphStructure);
            UpdateStatus();
            RefreshLiveState();
        }

        private void QueueRefresh()
        {
            if (refreshQueued || rootVisualElement == null)
                return;
            refreshQueued = true;
            rootVisualElement.schedule.Execute(() =>
            {
                refreshQueued = false;
                RefreshAll();
            });
        }

        private void UpdateStatus()
        {
            if (saveButton != null)
                saveButton.SetEnabled(
                    controller != null && !IsReadOnly && EditorUtility.IsDirty(controller));
            UpdateReadOnlyBanner();
            if (statusLabel == null)
                return;
            if (controller == null)
            {
                statusLabel.text = "Select a controller";
                statusLabel.style.color = StyleKeyword.Null;
                return;
            }

            if (controller.TryValidate(out string failure))
            {
                statusLabel.text = !controller.IsRunnable
                    ? "Imported • Runtime unavailable"
                    : EditorUtility.IsDirty(controller)
                    ? "Ready • Unsaved"
                    : "Ready";
                statusLabel.style.color = EditorGUIUtility.isProSkin
                    ? new Color(0.45f, 0.85f, 0.55f)
                    : new Color(0.05f, 0.45f, 0.15f);
            }
            else
            {
                statusLabel.text = EditorUtility.IsDirty(controller)
                    ? $"{failure} • Unsaved"
                    : failure;
                statusLabel.style.color = EditorGUIUtility.isProSkin
                    ? new Color(1f, 0.72f, 0.30f)
                    : new Color(0.62f, 0.30f, 0.02f);
            }
        }

        private void RebuildParameters()
        {
            parametersScroll.Clear();
            if (controller == null)
            {
                parametersScroll.Add(MessageLabel("Select or create a controller to edit parameters."));
                return;
            }

            ReadOnlySpan<LottieAnimatorParameter> parameters = controller.Parameters;
            if (parameters.Length == 0)
            {
                parametersScroll.Add(MessageLabel("No parameters. Use + to add one."));
                return;
            }

            for (var index = 0; index < parameters.Length; index++)
                parametersScroll.Add(CreateParameterRow(parameters[index]));
        }

        private VisualElement CreateParameterRow(LottieAnimatorParameter parameter)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.height = 28f;
            row.style.paddingLeft = 4f;
            row.style.paddingRight = 3f;
            row.style.marginTop = 1f;
            row.style.marginBottom = 1f;
            row.userData = parameter.Id;
            if (string.Equals(selectedParameterId, parameter.Id, StringComparison.Ordinal))
            {
                row.style.backgroundColor = EditorGUIUtility.isProSkin
                    ? new Color(0.20f, 0.36f, 0.55f)
                    : new Color(0.48f, 0.68f, 0.90f);
            }
            row.RegisterCallback<PointerDownEvent>(_ => SelectParameter(parameter.Id));

            var type = new Label(ParameterTypeGlyph(parameter.Type));
            type.tooltip = parameter.Type.ToString();
            type.style.width = 20f;
            type.style.unityTextAlign = TextAnchor.MiddleCenter;
            type.style.unityFontStyleAndWeight = FontStyle.Bold;
            row.Add(type);

            if (controller.SemanticMode == LottieAnimatorSemanticMode.DotLottieV2)
            {
                var importedName = new Label(parameter.Name);
                importedName.style.flexGrow = 1f;
                importedName.style.unityTextAlign = TextAnchor.MiddleLeft;
                row.Add(importedName);
                var importedValue = new Label(FormatInputValue(parameter, null, out _))
                {
                    name = RuntimeValueLabelName
                };
                importedValue.style.maxWidth = 80f;
                row.Add(importedValue);
                return row;
            }

            var name = new TextField { value = parameter.Name, isDelayed = true };
            name.style.flexGrow = 1f;
            name.RegisterValueChangedCallback(evt =>
            {
                SelectParameter(parameter.Id);
                ChangeController(
                    "Rename Lottie Animator parameter",
                    () => controller.TryRenameParameter(parameter.Id, evt.newValue));
            });
            row.Add(name);

            VisualElement defaultEditor = CreateParameterDefaultEditor(parameter, false);
            if (defaultEditor != null)
                row.Add(defaultEditor);

            var remove = new Button(() => RemoveParameter(parameter.Id)) { text = "×" };
            remove.tooltip = "Delete parameter and its transition conditions.";
            remove.style.width = 22f;
            remove.style.height = 20f;
            row.Add(remove);
            return row;
        }

        private VisualElement CreateParameterDefaultEditor(
            LottieAnimatorParameter parameter,
            bool labeled)
        {
            switch (parameter.Type)
            {
                case LottieAnimatorParameterType.Float:
                {
                    var field = new FloatField(labeled ? "Default" : string.Empty)
                    {
                        value = parameter.DefaultFloat,
                        isDelayed = true
                    };
                    if (!labeled)
                        field.style.width = 58f;
                    field.RegisterValueChangedCallback(evt => ChangeController(
                        "Change Lottie Animator parameter default",
                        () => controller.SetParameterDefault(parameter.Id, evt.newValue)));
                    return field;
                }
                case LottieAnimatorParameterType.Integer:
                {
                    var field = new IntegerField(labeled ? "Default" : string.Empty)
                    {
                        value = parameter.DefaultInteger,
                        isDelayed = true
                    };
                    if (!labeled)
                        field.style.width = 58f;
                    field.RegisterValueChangedCallback(evt => ChangeController(
                        "Change Lottie Animator parameter default",
                        () => controller.SetParameterDefault(parameter.Id, evt.newValue)));
                    return field;
                }
                case LottieAnimatorParameterType.Bool:
                {
                    var field = new Toggle(labeled ? "Default" : string.Empty)
                    {
                        value = parameter.DefaultBool
                    };
                    if (!labeled)
                        field.style.width = 22f;
                    field.RegisterValueChangedCallback(evt => ChangeController(
                        "Change Lottie Animator parameter default",
                        () => controller.SetParameterDefault(parameter.Id, evt.newValue)));
                    return field;
                }
                case LottieAnimatorParameterType.Trigger:
                default:
                    return null;
            }
        }

        private void RebuildInspector()
        {
            inspectorScroll.Clear();
            if (controller == null)
            {
                inspectorScroll.Add(MessageLabel("Select a controller to begin."));
                return;
            }

            LottieAnimatorState state = controller.FindStateById(selectedStateId);
            if (state != null)
            {
                DrawStateInspector(state);
                return;
            }

            LottieAnimatorTransition transition =
                controller.FindTransitionById(selectedTransitionId);
            if (transition != null)
            {
                DrawTransitionInspector(transition);
                return;
            }

            LottieAnimatorParameter parameter =
                controller.FindParameterById(selectedParameterId);
            if (parameter != null)
            {
                DrawParameterInspector(parameter);
                return;
            }

            DrawGraphOverview();
        }

        private void DrawGraphOverview()
        {
            if (controller.SemanticMode == LottieAnimatorSemanticMode.DotLottieV2)
            {
                DrawDotLottieOverview();
                return;
            }
            AddInspectorTitle("Controller", controller.name);
            inspectorScroll.Add(Help(
                "Select a state, transition, or parameter to edit it. Any State transitions are listed here so overlapping paths always remain accessible.",
                HelpBoxMessageType.Info));
            DrawOutgoingTransitions(string.Empty, "Any State Transitions");
        }

        private void DrawStateInspector(LottieAnimatorState state)
        {
            if (controller.SemanticMode == LottieAnimatorSemanticMode.DotLottieV2)
            {
                DrawDotLottieStateInspector(state);
                return;
            }
            AddInspectorTitle("State", state.Name);

            var name = new TextField("Name") { value = state.Name, isDelayed = true };
            name.RegisterValueChangedCallback(evt => ChangeController(
                "Rename Lottie Animator state",
                () => controller.TryRenameState(state.Id, evt.newValue)));
            inspectorScroll.Add(name);

            var motion = new ObjectField("Motion")
            {
                objectType = typeof(LottieAsset),
                allowSceneObjects = false,
                value = state.Motion
            };
            motion.RegisterValueChangedCallback(evt => ChangeController(
                "Change Lottie Animator state motion",
                () => controller.SetStateMotion(state.Id, evt.newValue as LottieAsset)));
            inspectorScroll.Add(motion);

            var speed = new FloatField("Speed") { value = state.Speed, isDelayed = true };
            speed.RegisterValueChangedCallback(evt => ChangeController(
                "Change Lottie Animator state playback",
                () => controller.SetStatePlayback(state.Id, evt.newValue, state.LoopMode)));
            inspectorScroll.Add(speed);

            var loopMode = new EnumField("Loop Mode", state.LoopMode);
            loopMode.RegisterValueChangedCallback(evt => ChangeController(
                "Change Lottie Animator state playback",
                () => controller.SetStatePlayback(
                    state.Id,
                    state.Speed,
                    (LottieLoopMode)evt.newValue)));
            inspectorScroll.Add(loopMode);

            if (state.Motion == null || !state.Motion.IsValid)
            {
                inspectorScroll.Add(Help(
                    "Assign a valid imported Lottie asset before using this controller at runtime.",
                    HelpBoxMessageType.Warning));
            }

            bool isDefault = string.Equals(
                controller.DefaultStateId,
                state.Id,
                StringComparison.Ordinal);
            var setDefault = new Button(() => SetDefaultState(state.Id))
            {
                text = isDefault ? "Default State" : "Set as Default"
            };
            setDefault.SetEnabled(!isDefault);
            setDefault.style.marginTop = 10f;
            inspectorScroll.Add(setDefault);

            DrawOutgoingTransitions(state.Id, "Transitions");

            var delete = DestructiveButton("Delete State", () => RemoveState(state.Id));
            inspectorScroll.Add(delete);
        }

        private void DrawParameterInspector(LottieAnimatorParameter parameter)
        {
            if (controller.SemanticMode == LottieAnimatorSemanticMode.DotLottieV2)
            {
                DrawDotLottieInputInspector(parameter);
                return;
            }
            AddInspectorTitle("Parameter", parameter.Name);

            var name = new TextField("Name") { value = parameter.Name, isDelayed = true };
            name.RegisterValueChangedCallback(evt => ChangeController(
                "Rename Lottie Animator parameter",
                () => controller.TryRenameParameter(parameter.Id, evt.newValue)));
            inspectorScroll.Add(name);

            var type = new TextField("Type") { value = parameter.Type.ToString() };
            type.SetEnabled(false);
            inspectorScroll.Add(type);

            VisualElement defaultEditor = CreateParameterDefaultEditor(parameter, true);
            if (defaultEditor != null)
                inspectorScroll.Add(defaultEditor);
            else
                inspectorScroll.Add(Help("Triggers have no persistent default value.", HelpBoxMessageType.Info));

            inspectorScroll.Add(
                DestructiveButton("Delete Parameter", () => RemoveParameter(parameter.Id)));
        }

        private void DrawTransitionInspector(LottieAnimatorTransition transition)
        {
            if (controller.SemanticMode == LottieAnimatorSemanticMode.DotLottieV2)
            {
                DrawDotLottieTransitionInspector(transition);
                return;
            }
            string sourceName = transition.IsAnyState
                ? "Any State"
                : StateName(transition.SourceStateId);
            string destinationName = StateName(transition.DestinationStateId);
            AddInspectorTitle("Transition", $"{sourceName} → {destinationName}");

            var source = new TextField("Source") { value = sourceName };
            source.SetEnabled(false);
            inspectorScroll.Add(source);
            var destination = new TextField("Destination") { value = destinationName };
            destination.SetEnabled(false);
            inspectorScroll.Add(destination);

            AddTransitionPriority(transition);

            var hasExitTime = new Toggle("Has Exit Time") { value = transition.HasExitTime };
            hasExitTime.RegisterValueChangedCallback(evt => ChangeController(
                "Change Lottie Animator transition timing",
                () => controller.SetTransitionTiming(
                    transition.Id,
                    evt.newValue,
                    transition.ExitTime)));
            inspectorScroll.Add(hasExitTime);

            var exitTime = new Slider("Exit Time", 0f, 1f)
            {
                value = transition.ExitTime,
                showInputField = true
            };
            exitTime.SetEnabled(transition.HasExitTime);
            exitTime.RegisterValueChangedCallback(evt => ChangeController(
                "Change Lottie Animator transition timing",
                () => controller.SetTransitionTiming(transition.Id, transition.HasExitTime, evt.newValue)));
            inspectorScroll.Add(exitTime);

            if (transition.IsAnyState)
            {
                var self = new Toggle("Can Transition To Self")
                {
                    value = transition.CanTransitionToSelf
                };
                self.RegisterValueChangedCallback(evt => ChangeController(
                    "Change Lottie Animator self transition",
                    () => controller.SetTransitionCanTransitionToSelf(
                        transition.Id,
                        evt.newValue)));
                inspectorScroll.Add(self);
            }

            AddSectionLabel("Conditions");
            ReadOnlySpan<LottieAnimatorCondition> conditions = transition.Conditions;
            if (conditions.Length == 0)
            {
                inspectorScroll.Add(Help(
                    transition.HasExitTime
                        ? "This transition uses exit time only."
                        : "Add a condition or enable exit time to avoid an immediate transition.",
                    transition.HasExitTime ? HelpBoxMessageType.Info : HelpBoxMessageType.Warning));
            }
            for (var index = 0; index < conditions.Length; index++)
                DrawCondition(transition, index, conditions[index]);

            var addCondition = new ToolbarMenu { text = "Add Condition" };
            ReadOnlySpan<LottieAnimatorParameter> parameters = controller.Parameters;
            if (parameters.Length == 0)
            {
                addCondition.SetEnabled(false);
                addCondition.tooltip = "Create a parameter first.";
            }
            else
            {
                for (var index = 0; index < parameters.Length; index++)
                {
                    LottieAnimatorParameter parameter = parameters[index];
                    addCondition.menu.AppendAction(
                        $"{parameter.Name} ({parameter.Type})",
                        _ => AddCondition(transition.Id, parameter.Id));
                }
            }
            inspectorScroll.Add(addCondition);

            inspectorScroll.Add(
                DestructiveButton("Delete Transition", () => RemoveTransition(transition.Id)));
        }

        private void DrawDotLottieOverview()
        {
            AddInspectorTitle("dotLottie v2", controller.MachineName);
            AddReadOnlyLine("Machine ID", controller.MachineId);
            AddReadOnlyLine("Initial Machine", controller.IsManifestInitial ? "Yes" : "No");
            AddReadOnlyLine("Ownership", IsReadOnly ? "Imported package data (read-only)" : "Editable copy");
            AddReadOnlyLine("Package Asset", AssetDatabase.GetAssetPath(controller));
            AddReadOnlyLine("Source", controller.SourcePath);
            AddReadOnlyLine("SHA-256", controller.SourceHash);
            AddReadOnlyLine("Source Bytes", controller.SourceJsonUtf8.Length.ToString());
            inspectorScroll.Add(controller.IsRunnable
                ? Help("Runnable with the current imported data.", HelpBoxMessageType.Info)
                : Help(controller.ExecutionDiagnostic, HelpBoxMessageType.Warning));
            if (!string.IsNullOrEmpty(controller.SourceDiagnostic))
                inspectorScroll.Add(Help(controller.SourceDiagnostic, HelpBoxMessageType.Info));

            AddSectionLabel("Interactions");
            if (!IsReadOnly)
            {
                var serialized = new SerializedObject(controller);
                SerializedProperty interactionsProperty = serialized.FindProperty("interactions");
                AddSerializedInspector(
                    "Edit dotLottie interactions",
                    serialized,
                    () => EditorGUILayout.PropertyField(
                        interactionsProperty,
                        new GUIContent("Ordered Interactions"),
                        true));
                AddCurrentValidationMessage();
                return;
            }

            ReadOnlySpan<LottieAnimatorInteraction> interactions = controller.Interactions;
            if (interactions.Length == 0)
                inspectorScroll.Add(Help("No interactions.", HelpBoxMessageType.None));
            for (var index = 0; index < interactions.Length; index++)
            {
                LottieAnimatorInteraction interaction = interactions[index];
                string scope = interaction.HasLayerName
                    ? " • Layer " + interaction.LayerName
                    : !string.IsNullOrEmpty(interaction.StateName)
                        ? " • State " + interaction.StateName
                        : string.Empty;
                AddReadOnlyLine($"{index + 1}. {interaction.Type}", scope.TrimStart(' ', '•'));
                DrawDotLottieActions(interaction.Actions, "  Action");
            }
        }

        private void DrawDotLottieStateInspector(LottieAnimatorState state)
        {
            AddInspectorTitle(state.Kind.ToString(), state.Name);
            AddReadOnlyLine("State ID", state.Id);
            if (!IsReadOnly)
            {
                var serialized = new SerializedObject(controller);
                SerializedProperty stateProperty = FindSerializedElement(
                    serialized,
                    "states",
                    state.Id);
                if (stateProperty == null)
                {
                    inspectorScroll.Add(Help(
                        "The selected state no longer exists in the serialized graph.",
                        HelpBoxMessageType.Warning));
                    return;
                }

                AddSerializedInspector(
                    "Edit dotLottie playback state",
                    serialized,
                    () => DrawDotLottieStateProperties(stateProperty));
                inspectorScroll.Add(Help(
                    "State identity is fixed so transition, initial-state, and completion references remain exact. " +
                    "Playback and ordered action data are editable.",
                    HelpBoxMessageType.Info));
                DrawOutgoingTransitions(state.Id, "Ordered Transitions");
                AddCurrentValidationMessage();
                return;
            }

            AddReadOnlyLine("Animation ID", state.AnimationId);
            AddReadOnlyLine(
                "Resolved Motion",
                state.Motion != null ? state.Motion.AnimationName : "Current animation compatibility");
            AddOptionalLine("Loop", state.HasLoop, state.Loop.ToString());
            AddOptionalLine("Loop Count", state.HasLoopCount, state.LoopCount.ToString());
            AddOptionalLine("Autoplay", state.HasAutoplay, state.Autoplay.ToString());
            AddOptionalLine("Final", state.HasFinal, state.Final.ToString());
            AddOptionalLine("Mode", state.HasPlaybackMode, state.PlaybackMode.ToString());
            AddOptionalLine("Speed", state.HasV2Speed, state.V2Speed.ToString("R"));
            AddOptionalLine("Segment", state.HasSegment, state.Segment);
            AddOptionalLine(
                "Background RGBA",
                state.HasBackgroundColor,
                "0x" + state.BackgroundColor.ToString("X8"));
            AddSectionLabel("Entry Actions");
            DrawDotLottieActions(state.EntryActions, "Action");
            AddSectionLabel("Exit Actions");
            DrawDotLottieActions(state.ExitActions, "Action");
            DrawOutgoingTransitions(state.Id, "Ordered Transitions");
        }

        private void DrawDotLottieInputInspector(LottieAnimatorParameter input)
        {
            AddInspectorTitle("Input", input.Name);
            AddReadOnlyLine("Type", input.Type.ToString());
            if (!IsReadOnly)
            {
                var serialized = new SerializedObject(controller);
                SerializedProperty inputProperty = FindSerializedElement(
                    serialized,
                    "parameters",
                    input.Id);
                if (inputProperty == null)
                {
                    inspectorScroll.Add(Help(
                        "The selected input no longer exists in the serialized graph.",
                        HelpBoxMessageType.Warning));
                    return;
                }

                AddSerializedInspector(
                    "Edit dotLottie input default",
                    serialized,
                    () =>
                    {
                        switch (input.Type)
                        {
                            case LottieAnimatorParameterType.Numeric:
                                EditorGUILayout.PropertyField(
                                    inputProperty.FindPropertyRelative("defaultNumeric"),
                                    new GUIContent("Initial Value"));
                                break;
                            case LottieAnimatorParameterType.String:
                                EditorGUILayout.PropertyField(
                                    inputProperty.FindPropertyRelative("defaultString"),
                                    new GUIContent("Initial Value"));
                                break;
                            case LottieAnimatorParameterType.Boolean:
                                EditorGUILayout.PropertyField(
                                    inputProperty.FindPropertyRelative("defaultBool"),
                                    new GUIContent("Initial Value"));
                                break;
                            case LottieAnimatorParameterType.Event:
                                EditorGUILayout.HelpBox(
                                    "Event inputs have no persistent initial value.",
                                    MessageType.Info);
                                break;
                        }
                    });
                inspectorScroll.Add(Help(
                    "Input name and type are fixed so guards, actions, and input references remain exact.",
                    HelpBoxMessageType.Info));
                AddCurrentValidationMessage();
                return;
            }

            switch (input.Type)
            {
                case LottieAnimatorParameterType.Numeric:
                    AddReadOnlyLine("Initial Value", input.DefaultNumeric.ToString("R"));
                    break;
                case LottieAnimatorParameterType.String:
                    AddReadOnlyLine("Initial Value", input.DefaultString);
                    break;
                case LottieAnimatorParameterType.Boolean:
                    AddReadOnlyLine("Initial Value", input.DefaultBool.ToString());
                    break;
                case LottieAnimatorParameterType.Event:
                    AddReadOnlyLine("Initial Value", "Event slot (unset)");
                    break;
            }
        }

        private void DrawDotLottieTransitionInspector(LottieAnimatorTransition transition)
        {
            AddInspectorTitle(
                transition.Kind.ToString(),
                $"{StateName(transition.SourceStateId)} → {StateName(transition.DestinationStateId)}");
            AddReadOnlyLine("Source", StateName(transition.SourceStateId));
            AddReadOnlyLine("Destination", StateName(transition.DestinationStateId));
            if (!IsReadOnly)
            {
                var serialized = new SerializedObject(controller);
                SerializedProperty transitionProperty = FindSerializedElement(
                    serialized,
                    "transitions",
                    transition.Id);
                if (transitionProperty == null)
                {
                    inspectorScroll.Add(Help(
                        "The selected transition no longer exists in the serialized graph.",
                        HelpBoxMessageType.Warning));
                    return;
                }

                AddTransitionPriority(transition);
                AddSerializedInspector(
                    "Edit dotLottie transition",
                    serialized,
                    () => DrawDotLottieTransitionProperties(transitionProperty));
                inspectorScroll.Add(Help(
                    "Transition endpoints are fixed so state references remain exact. Use the priority arrows " +
                    "to change evaluation order.",
                    HelpBoxMessageType.Info));
                AddCurrentValidationMessage();
                return;
            }

            if (transition.Kind == LottieAnimatorTransitionKind.Tweened)
            {
                AddReadOnlyLine("Duration", transition.Duration.ToString("R") + " s");
                ReadOnlySpan<double> easing = transition.Easing;
                AddReadOnlyLine(
                    "Easing",
                    $"[{easing[0]:R}, {easing[1]:R}, {easing[2]:R}, {easing[3]:R}]");
            }
            AddSectionLabel("Ordered Guards (AND)");
            ReadOnlySpan<LottieAnimatorCondition> guards = transition.Conditions;
            if (guards.Length == 0)
                inspectorScroll.Add(Help("Guardless fallback.", HelpBoxMessageType.Info));
            for (var index = 0; index < guards.Length; index++)
            {
                LottieAnimatorCondition guard = guards[index];
                string operand = guard.GuardKind == LottieAnimatorGuardKind.Event
                    ? "event"
                    : FormatOperand(guard.CompareTo);
                AddReadOnlyLine(
                    $"{index + 1}. {guard.GuardKind}",
                    $"{guard.InputName} {guard.Comparison} {operand}");
            }
        }

        private void DrawDotLottieActions(
            ReadOnlySpan<LottieAnimatorAction> actions,
            string label)
        {
            if (actions.Length == 0)
            {
                inspectorScroll.Add(Help("None.", HelpBoxMessageType.None));
                return;
            }
            for (var index = 0; index < actions.Length; index++)
            {
                LottieAnimatorAction action = actions[index];
                string detail = !string.IsNullOrEmpty(action.InputName)
                    ? action.InputName
                    : action.Type == LottieAnimatorActionType.OpenUrl
                        ? FormatOperand(action.Url) + " " + action.Target
                        : action.Value != null
                            ? FormatOperand(action.Value)
                            : string.Empty;
                AddReadOnlyLine($"{label} {index + 1}: {action.Type}", detail);
            }
        }

        private static string FormatOperand(LottieAnimatorOperand operand)
        {
            if (operand == null)
                return "(none)";
            return operand.Kind switch
            {
                LottieAnimatorOperandKind.NumericLiteral => operand.NumericValue.ToString("R"),
                LottieAnimatorOperandKind.StringLiteral => "\"" + operand.StringValue + "\"",
                LottieAnimatorOperandKind.BooleanLiteral => operand.BooleanValue.ToString(),
                LottieAnimatorOperandKind.InputReference => "$" + operand.InputName,
                _ => "(none)"
            };
        }

        private void DrawDotLottieStateProperties(SerializedProperty stateProperty)
        {
            SerializedProperty animationId = stateProperty.FindPropertyRelative("animationId");
            SerializedProperty motion = stateProperty.FindPropertyRelative("motion");
            string nextAnimationId = EditorGUILayout.DelayedTextField(
                "Animation ID",
                animationId.stringValue);
            if (!string.Equals(nextAnimationId, animationId.stringValue, StringComparison.Ordinal))
            {
                animationId.stringValue = nextAnimationId ?? string.Empty;
                if (motion.objectReferenceValue is LottieAsset currentMotion &&
                    !string.Equals(
                        currentMotion.AnimationId,
                        animationId.stringValue,
                        StringComparison.Ordinal))
                {
                    motion.objectReferenceValue = null;
                }
            }

            var nextMotion = (LottieAsset)EditorGUILayout.ObjectField(
                "Resolved Motion",
                motion.objectReferenceValue,
                typeof(LottieAsset),
                false);
            if (nextMotion != motion.objectReferenceValue)
            {
                motion.objectReferenceValue = nextMotion;
                if (nextMotion != null)
                    animationId.stringValue = nextMotion.AnimationId;
            }

            DrawOptionalSerializedField(stateProperty, "hasLoop", "loop", "Loop");
            DrawOptionalSerializedField(
                stateProperty,
                "hasLoopCount",
                "loopCount",
                "Loop Count");
            DrawOptionalSerializedField(
                stateProperty,
                "hasAutoplay",
                "autoplay",
                "Autoplay");
            DrawOptionalSerializedField(stateProperty, "hasFinal", "final", "Final");
            DrawOptionalSerializedField(
                stateProperty,
                "hasPlaybackMode",
                "playbackMode",
                "Playback Mode");
            DrawOptionalSerializedField(
                stateProperty,
                "hasV2Speed",
                "v2Speed",
                "Speed");
            DrawOptionalSerializedField(
                stateProperty,
                "hasSegment",
                "segment",
                "Segment");
            DrawOptionalSerializedField(
                stateProperty,
                "hasBackgroundColor",
                "backgroundColor",
                "Background RGBA (u32)");

            EditorGUILayout.Space(5f);
            EditorGUILayout.PropertyField(
                stateProperty.FindPropertyRelative("entryActions"),
                new GUIContent("Entry Actions (ordered)"),
                true);
            EditorGUILayout.PropertyField(
                stateProperty.FindPropertyRelative("exitActions"),
                new GUIContent("Exit Actions (ordered)"),
                true);
        }

        private static void DrawDotLottieTransitionProperties(
            SerializedProperty transitionProperty)
        {
            SerializedProperty kind = transitionProperty.FindPropertyRelative("kind");
            SerializedProperty duration = transitionProperty.FindPropertyRelative("duration");
            SerializedProperty easing = transitionProperty.FindPropertyRelative("easing");
            int previousKind = kind.enumValueIndex;
            EditorGUILayout.PropertyField(kind, new GUIContent("Transition Type"));
            if (kind.enumValueIndex == (int)LottieAnimatorTransitionKind.Tweened)
            {
                if (previousKind != kind.enumValueIndex && easing.arraySize != 4)
                {
                    easing.arraySize = 4;
                    easing.GetArrayElementAtIndex(0).doubleValue = 0d;
                    easing.GetArrayElementAtIndex(1).doubleValue = 0d;
                    easing.GetArrayElementAtIndex(2).doubleValue = 1d;
                    easing.GetArrayElementAtIndex(3).doubleValue = 1d;
                }
                EditorGUILayout.PropertyField(duration, new GUIContent("Duration (seconds)"));
                EditorGUILayout.PropertyField(easing, new GUIContent("Cubic Bezier Easing"), true);
            }

            EditorGUILayout.Space(5f);
            EditorGUILayout.PropertyField(
                transitionProperty.FindPropertyRelative("conditions"),
                new GUIContent("Ordered Guards (AND)"),
                true);
        }

        private static void DrawOptionalSerializedField(
            SerializedProperty owner,
            string hasPropertyName,
            string valuePropertyName,
            string label)
        {
            SerializedProperty hasValue = owner.FindPropertyRelative(hasPropertyName);
            SerializedProperty value = owner.FindPropertyRelative(valuePropertyName);
            EditorGUILayout.PropertyField(hasValue, new GUIContent("Override " + label));
            using (new EditorGUI.DisabledScope(!hasValue.boolValue))
            {
                EditorGUI.indentLevel++;
                EditorGUILayout.PropertyField(value, new GUIContent(label), true);
                EditorGUI.indentLevel--;
            }
        }

        private void AddSerializedInspector(
            string undoName,
            SerializedObject serialized,
            Action drawProperties)
        {
            var container = new IMGUIContainer(() =>
            {
                if (controller == null || IsReadOnly || serialized.targetObject == null)
                    return;
                serialized.UpdateIfRequiredOrScript();
                EditorGUI.BeginChangeCheck();
                drawProperties();
                if (!EditorGUI.EndChangeCheck())
                    return;

                Undo.SetCurrentGroupName(undoName);
                if (!serialized.ApplyModifiedProperties())
                    return;
                EditorUtility.SetDirty(controller);
                UpdateStatus();
                graphView?.schedule.Execute(() =>
                    graphView.Populate(controller, selectedStateId, selectedTransitionId));
                parametersScroll?.schedule.Execute(RebuildParameters);
                Repaint();
            });
            container.style.marginTop = 2f;
            container.style.marginBottom = 2f;
            inspectorScroll.Add(container);
        }

        private static SerializedProperty FindSerializedElement(
            SerializedObject serialized,
            string arrayPropertyName,
            string id)
        {
            SerializedProperty array = serialized.FindProperty(arrayPropertyName);
            if (array == null || !array.isArray)
                return null;
            for (var index = 0; index < array.arraySize; index++)
            {
                SerializedProperty element = array.GetArrayElementAtIndex(index);
                SerializedProperty elementId = element.FindPropertyRelative("id");
                if (elementId != null && string.Equals(
                        elementId.stringValue,
                        id,
                        StringComparison.Ordinal))
                {
                    return element;
                }
            }
            return null;
        }

        private void AddCurrentValidationMessage()
        {
            if (!controller.TryValidate(out string failure))
                inspectorScroll.Add(Help(failure, HelpBoxMessageType.Warning));
        }

        private void AddOptionalLine(string label, bool present, string value)
        {
            AddReadOnlyLine(label, present ? value : "(omitted)");
        }

        private void AddReadOnlyLine(string label, string value)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.marginBottom = 3f;
            var heading = new Label(label);
            heading.style.width = 118f;
            heading.style.unityFontStyleAndWeight = FontStyle.Bold;
            row.Add(heading);
            var content = new Label(value ?? string.Empty);
            content.style.flexGrow = 1f;
            content.style.whiteSpace = WhiteSpace.Normal;
            row.Add(content);
            inspectorScroll.Add(row);
        }

        private void DrawOutgoingTransitions(string sourceStateId, string heading)
        {
            AddSectionLabel(heading);
            ReadOnlySpan<LottieAnimatorTransition> transitions = controller.Transitions;
            var priority = 0;
            for (var index = 0; index < transitions.Length; index++)
            {
                LottieAnimatorTransition transition = transitions[index];
                if (transition == null || !string.Equals(
                        transition.SourceStateId,
                        sourceStateId,
                        StringComparison.Ordinal))
                {
                    continue;
                }

                priority++;
                int conditionCount = transition.Conditions.Length;
                string exit = transition.HasExitTime
                    ? $" • Exit {transition.ExitTime:0.##}"
                    : string.Empty;
                string conditions = conditionCount > 0
                    ? $" • {conditionCount} condition{(conditionCount == 1 ? string.Empty : "s")}"
                    : string.Empty;
                string transitionId = transition.Id;
                var button = new Button(() => SelectTransition(transitionId))
                {
                    text = $"{priority}.  → {StateName(transition.DestinationStateId)}{exit}{conditions}"
                };
                button.tooltip = "Select and edit this transition.";
                button.style.unityTextAlign = TextAnchor.MiddleLeft;
                button.style.marginTop = 2f;
                inspectorScroll.Add(button);
            }

            if (priority == 0)
            {
                inspectorScroll.Add(Help(
                    "No outgoing transitions.",
                    HelpBoxMessageType.None));
            }
        }

        private void AddTransitionPriority(LottieAnimatorTransition transition)
        {
            ReadOnlySpan<LottieAnimatorTransition> transitions = controller.Transitions;
            var priority = 0;
            var count = 0;
            for (var index = 0; index < transitions.Length; index++)
            {
                if (!string.Equals(
                        transitions[index].SourceStateId,
                        transition.SourceStateId,
                        StringComparison.Ordinal))
                {
                    continue;
                }
                if (string.Equals(transitions[index].Id, transition.Id, StringComparison.Ordinal))
                    priority = count;
                count++;
            }

            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.marginTop = 4f;
            row.style.marginBottom = 4f;
            var label = new Label($"Priority {priority + 1} of {count}");
            label.style.flexGrow = 1f;
            row.Add(label);

            var up = new Button(() => MoveTransition(transition.Id, -1)) { text = "↑" };
            up.tooltip = "Evaluate this outgoing transition earlier.";
            up.SetEnabled(priority > 0);
            row.Add(up);
            var down = new Button(() => MoveTransition(transition.Id, 1)) { text = "↓" };
            down.tooltip = "Evaluate this outgoing transition later.";
            down.SetEnabled(priority + 1 < count);
            row.Add(down);
            inspectorScroll.Add(row);
        }

        private void DrawCondition(
            LottieAnimatorTransition transition,
            int conditionIndex,
            LottieAnimatorCondition condition)
        {
            LottieAnimatorParameter selected =
                controller.FindParameterById(condition.ParameterId);
            if (selected == null)
                return;

            var box = new VisualElement();
            box.style.marginTop = 3f;
            box.style.marginBottom = 3f;
            box.style.paddingLeft = 5f;
            box.style.paddingRight = 5f;
            box.style.paddingTop = 5f;
            box.style.paddingBottom = 5f;
            box.style.backgroundColor = EditorGUIUtility.isProSkin
                ? new Color(0.23f, 0.23f, 0.23f)
                : new Color(0.86f, 0.86f, 0.86f);

            var parameterChoices = new List<string>();
            var parameterNames = new Dictionary<string, string>(StringComparer.Ordinal);
            ReadOnlySpan<LottieAnimatorParameter> parameters = controller.Parameters;
            var selectedIndex = 0;
            for (var index = 0; index < parameters.Length; index++)
            {
                parameterChoices.Add(parameters[index].Id);
                parameterNames.Add(parameters[index].Id, parameters[index].Name);
                if (string.Equals(parameters[index].Id, condition.ParameterId, StringComparison.Ordinal))
                    selectedIndex = index;
            }
            var parameterField = new PopupField<string>(
                "Parameter",
                parameterChoices,
                selectedIndex,
                value => parameterNames[value],
                value => parameterNames[value]);
            parameterField.RegisterValueChangedCallback(evt =>
            {
                LottieAnimatorParameter next = controller.FindParameterById(evt.newValue);
                if (next == null)
                    return;
                ChangeController(
                    "Change Lottie Animator condition parameter",
                    () => controller.SetCondition(
                        transition.Id,
                        conditionIndex,
                        next.Id,
                        LottieAnimatorController.DefaultConditionMode(next.Type),
                        0f));
            });
            box.Add(parameterField);

            List<LottieAnimatorConditionMode> modes = ConditionModes(selected.Type);
            int modeIndex = Math.Max(0, modes.IndexOf(condition.Mode));
            var modeField = new PopupField<LottieAnimatorConditionMode>(
                "Mode",
                modes,
                modeIndex);
            modeField.RegisterValueChangedCallback(evt => ChangeController(
                "Change Lottie Animator condition mode",
                () => controller.SetCondition(
                    transition.Id,
                    conditionIndex,
                    condition.ParameterId,
                    evt.newValue,
                    condition.Threshold)));
            box.Add(modeField);

            if (selected.Type is LottieAnimatorParameterType.Float or
                LottieAnimatorParameterType.Integer)
            {
                var threshold = new FloatField("Threshold")
                {
                    value = condition.Threshold,
                    isDelayed = true
                };
                threshold.RegisterValueChangedCallback(evt => ChangeController(
                    "Change Lottie Animator condition threshold",
                    () => controller.SetCondition(
                        transition.Id,
                        conditionIndex,
                        condition.ParameterId,
                        condition.Mode,
                        selected.Type == LottieAnimatorParameterType.Integer
                            ? Mathf.Round(evt.newValue)
                            : evt.newValue)));
                box.Add(threshold);
            }

            var remove = new Button(() => RemoveCondition(transition.Id, conditionIndex))
            {
                text = "Remove Condition"
            };
            box.Add(remove);
            inspectorScroll.Add(box);
        }

        private static List<LottieAnimatorConditionMode> ConditionModes(
            LottieAnimatorParameterType type)
        {
            switch (type)
            {
                case LottieAnimatorParameterType.Float:
                    return new List<LottieAnimatorConditionMode>
                    {
                        LottieAnimatorConditionMode.Greater,
                        LottieAnimatorConditionMode.Less
                    };
                case LottieAnimatorParameterType.Integer:
                    return new List<LottieAnimatorConditionMode>
                    {
                        LottieAnimatorConditionMode.Greater,
                        LottieAnimatorConditionMode.Less,
                        LottieAnimatorConditionMode.Equals,
                        LottieAnimatorConditionMode.NotEqual
                    };
                case LottieAnimatorParameterType.Bool:
                    return new List<LottieAnimatorConditionMode>
                    {
                        LottieAnimatorConditionMode.If,
                        LottieAnimatorConditionMode.IfNot
                    };
                case LottieAnimatorParameterType.Trigger:
                    return new List<LottieAnimatorConditionMode>
                    {
                        LottieAnimatorConditionMode.If
                    };
                default:
                    throw new ArgumentOutOfRangeException(nameof(type));
            }
        }

        private void AddInspectorTitle(string kind, string name)
        {
            var kindLabel = new Label(kind.ToUpperInvariant());
            kindLabel.style.fontSize = 10f;
            kindLabel.style.opacity = 0.7f;
            inspectorScroll.Add(kindLabel);
            var title = new Label(name);
            title.style.fontSize = 16f;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.marginBottom = 8f;
            inspectorScroll.Add(title);
        }

        private void AddSectionLabel(string text)
        {
            var label = new Label(text);
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
            label.style.marginTop = 10f;
            label.style.marginBottom = 3f;
            inspectorScroll.Add(label);
        }

        private static HelpBox Help(string message, HelpBoxMessageType type)
        {
            var help = new HelpBox(message, type);
            help.style.marginTop = 5f;
            help.style.marginBottom = 5f;
            return help;
        }

        private static Label MessageLabel(string message)
        {
            var label = new Label(message);
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.paddingLeft = 8f;
            label.style.paddingRight = 8f;
            label.style.paddingTop = 8f;
            label.style.opacity = 0.75f;
            return label;
        }

        private static Button DestructiveButton(string text, Action action)
        {
            var button = new Button(action) { text = text };
            button.style.marginTop = 10f;
            return button;
        }

        private string StateName(string stateId)
        {
            LottieAnimatorState state = controller.FindStateById(stateId);
            return state != null ? state.Name : "Missing State";
        }

        private static string ParameterTypeGlyph(LottieAnimatorParameterType type)
        {
            return type switch
            {
                LottieAnimatorParameterType.Float => "F",
                LottieAnimatorParameterType.Integer => "I",
                LottieAnimatorParameterType.Bool => "B",
                LottieAnimatorParameterType.Trigger => "T",
                LottieAnimatorParameterType.Numeric => "N",
                LottieAnimatorParameterType.String => "S",
                LottieAnimatorParameterType.Boolean => "B",
                LottieAnimatorParameterType.Event => "E",
                _ => "?"
            };
        }

        private void SelectParameter(string parameterId)
        {
            selectedParameterId = parameterId ?? string.Empty;
            selectedStateId = string.Empty;
            selectedTransitionId = string.Empty;
            graphView?.ClearSelectionWithoutNotification();
            UpdateParameterSelectionStyles();
            RebuildInspector();
        }

        private void SelectTransition(string transitionId)
        {
            selectedParameterId = string.Empty;
            selectedStateId = string.Empty;
            selectedTransitionId = transitionId ?? string.Empty;
            graphView?.SelectTransitionWithoutNotification(selectedTransitionId);
            UpdateParameterSelectionStyles();
            RebuildInspector();
        }

        private void UpdateParameterSelectionStyles()
        {
            if (parametersScroll == null)
                return;
            foreach (VisualElement row in parametersScroll.Children())
            {
                bool selected = row.userData is string parameterId &&
                    string.Equals(parameterId, selectedParameterId, StringComparison.Ordinal);
                row.style.backgroundColor = selected
                    ? EditorGUIUtility.isProSkin
                        ? new Color(0.20f, 0.36f, 0.55f)
                        : new Color(0.48f, 0.68f, 0.90f)
                    : StyleKeyword.Null;
            }
        }

        internal void SelectGraphElement(GraphElement element)
        {
            selectedParameterId = string.Empty;
            selectedStateId = element is LottieStateNode stateNode
                ? stateNode.StateId
                : string.Empty;
            selectedTransitionId = element is LottieTransitionEdge edge
                ? edge.TransitionId
                : string.Empty;
            UpdateParameterSelectionStyles();
            RebuildInspector();
        }

        internal LottieAnimatorController Controller => controller;
        internal bool IsReadOnly => IsImporterOwnedController(controller);
        internal bool CanEditGraphStructure =>
            controller != null &&
            !IsReadOnly &&
            controller.SemanticMode == LottieAnimatorSemanticMode.UnityAuthored;

        internal static bool IsImporterOwnedController(LottieAnimatorController source)
        {
            if (source == null || !source.IsImporterOwned || !AssetDatabase.IsSubAsset(source))
                return false;
            string path = AssetDatabase.GetAssetPath(source);
            return !string.IsNullOrEmpty(path) &&
                   AssetImporter.GetAtPath(path) is LottieImporter;
        }

        internal static bool TryExtractEditableCopy(
            LottieAnimatorController source,
            string path,
            out LottieAnimatorController extracted,
            out string failure)
        {
            extracted = null;
            failure = string.Empty;
            if (source == null)
            {
                failure = "No controller was supplied for extraction.";
                return false;
            }
            if (string.IsNullOrEmpty(path))
            {
                failure = "Extraction was cancelled.";
                return false;
            }
            if (AssetDatabase.LoadMainAssetAtPath(path) != null)
            {
                failure = $"An asset already exists at '{path}'.";
                return false;
            }

            LottieAnimatorController copy = Instantiate(source);
            copy.name = System.IO.Path.GetFileNameWithoutExtension(path);
            copy.ClearImporterOwnership();
            if (!copy.TryValidate(out failure))
            {
                DestroyImmediate(copy);
                extracted = null;
                return false;
            }

            var created = false;
            try
            {
                AssetDatabase.CreateAsset(copy, path);
                created = true;
                AssetDatabase.SaveAssetIfDirty(copy);
                extracted = copy;
                return true;
            }
            catch (Exception exception)
            {
                failure = exception.Message;
                if (created)
                    AssetDatabase.DeleteAsset(path);
                else if (copy != null)
                    DestroyImmediate(copy);
                extracted = null;
                return false;
            }
        }

        internal static void ExtractEditableCopyWithDialog(LottieAnimatorController source)
        {
            if (source == null)
                return;
            string defaultName = string.IsNullOrEmpty(source.MachineName)
                ? source.name
                : source.MachineName;
            string path = EditorUtility.SaveFilePanelInProject(
                "Extract Editable Lottie Controller",
                defaultName,
                "asset",
                "Choose where to save the independent controller copy.");
            if (string.IsNullOrEmpty(path))
                return;
            if (!TryExtractEditableCopy(source, path, out LottieAnimatorController copy, out string failure))
            {
                EditorUtility.DisplayDialog("Extract Editable Copy", failure, "OK");
                return;
            }
            Selection.activeObject = copy;
            Open(copy);
        }

        private void ExtractEditableCopy()
        {
            ExtractEditableCopyWithDialog(controller);
        }

        private void UpdateReadOnlyBanner()
        {
            if (readOnlyBanner == null)
                return;
            bool readOnly = IsReadOnly;
            readOnlyBanner.style.display = readOnly ? DisplayStyle.Flex : DisplayStyle.None;
            if (readOnly && readOnlyLabel != null)
            {
                string initial = controller.IsManifestInitial ? " • INITIAL" : string.Empty;
                string packagePath = AssetDatabase.GetAssetPath(controller);
                string machineName = string.IsNullOrEmpty(controller.MachineName)
                    ? controller.MachineId
                    : controller.MachineName;
                string runtime = controller.IsRunnable
                    ? "Runnable"
                    : "Not runnable: " + controller.ExecutionDiagnostic;
                readOnlyLabel.text =
                    $"dotLottie v2 • {machineName} ({controller.MachineId}){initial} • Imported read-only\n" +
                    $"{packagePath} → {controller.SourcePath} • {runtime}";
            }
        }

        internal void AddState(LottieAsset motion, Vector2 position)
        {
            if (!CanEditGraphStructure)
                return;
            LottieAnimatorState state = null;
            ChangeController(
                "Create Lottie Animator state",
                () =>
                {
                    state = controller.AddState(motion, position);
                    return state != null;
                },
                false);
            if (state == null)
                return;
            selectedStateId = state.Id;
            selectedTransitionId = string.Empty;
            selectedParameterId = string.Empty;
            QueueRefresh();
        }

        internal void AddTransition(string sourceStateId, string destinationStateId)
        {
            if (!CanEditGraphStructure)
                return;
            LottieAnimatorTransition transition = null;
            ChangeController(
                "Create Lottie Animator transition",
                () =>
                {
                    transition = controller.AddTransition(sourceStateId, destinationStateId);
                    return transition != null;
                },
                false);
            if (transition == null)
                return;
            selectedTransitionId = transition.Id;
            selectedStateId = string.Empty;
            selectedParameterId = string.Empty;
            QueueRefresh();
        }

        internal void RemoveState(string stateId)
        {
            if (!CanEditGraphStructure)
                return;
            selectedStateId = string.Empty;
            ChangeController(
                "Delete Lottie Animator state",
                () => controller.RemoveState(stateId));
        }

        internal void RemoveTransition(string transitionId)
        {
            if (!CanEditGraphStructure)
                return;
            selectedTransitionId = string.Empty;
            ChangeController(
                "Delete Lottie Animator transition",
                () => controller.RemoveTransition(transitionId));
        }

        internal void SetDefaultState(string stateId)
        {
            if (!CanEditGraphStructure)
                return;
            ChangeController(
                "Set default Lottie Animator state",
                () => controller.SetDefaultState(stateId));
        }

        internal void SetStatePosition(string stateId, Vector2 position)
        {
            ChangeController(
                "Move Lottie Animator state",
                () => controller.SetStatePosition(stateId, position),
                false);
        }

        internal void SetEntryPosition(Vector2 position)
        {
            if (controller == null || IsReadOnly)
                return;
            Undo.RecordObject(controller, "Move Lottie Animator Entry");
            controller.SetEntryPosition(position);
            MarkControllerDirty(false);
        }

        internal void SetAnyStatePosition(Vector2 position)
        {
            if (!CanEditGraphStructure)
                return;
            Undo.RecordObject(controller, "Move Lottie Animator Any State");
            controller.SetAnyStatePosition(position);
            MarkControllerDirty(false);
        }

        private void AddParameter(LottieAnimatorParameterType type)
        {
            if (!CanEditGraphStructure)
                return;
            LottieAnimatorParameter parameter = null;
            ChangeController(
                "Create Lottie Animator parameter",
                () =>
                {
                    parameter = controller.AddParameter(type);
                    return parameter != null;
                },
                false);
            if (parameter == null)
                return;
            selectedParameterId = parameter.Id;
            selectedStateId = string.Empty;
            selectedTransitionId = string.Empty;
            QueueRefresh();
        }

        private void RemoveParameter(string parameterId)
        {
            if (!CanEditGraphStructure)
                return;
            if (string.Equals(selectedParameterId, parameterId, StringComparison.Ordinal))
                selectedParameterId = string.Empty;
            ChangeController(
                "Delete Lottie Animator parameter",
                () => controller.RemoveParameter(parameterId));
        }

        private void AddCondition(string transitionId, string parameterId)
        {
            if (!CanEditGraphStructure)
                return;
            ChangeController(
                "Add Lottie Animator condition",
                () => controller.AddCondition(transitionId, parameterId));
        }

        private void RemoveCondition(string transitionId, int conditionIndex)
        {
            if (!CanEditGraphStructure)
                return;
            ChangeController(
                "Delete Lottie Animator condition",
                () => controller.RemoveCondition(transitionId, conditionIndex));
        }

        private void MoveTransition(string transitionId, int direction)
        {
            ChangeController(
                "Reorder Lottie Animator transition",
                () => controller.MoveTransition(transitionId, direction));
        }

        private void ChangeController(
            string undoName,
            Func<bool> mutation,
            bool queueRefresh = true)
        {
            if (controller == null || mutation == null || IsReadOnly)
                return;
            Undo.RecordObject(controller, undoName);
            if (!mutation())
            {
                QueueRefresh();
                return;
            }
            MarkControllerDirty(queueRefresh);
        }

        private void MarkControllerDirty(bool queueRefresh)
        {
            EditorUtility.SetDirty(controller);
            observedRevision = controller.Revision;
            UpdateStatus();
            if (queueRefresh)
                QueueRefresh();
        }
    }

    internal sealed class LottieAnimatorGraphView : GraphView
    {
        private readonly LottieAnimatorWindow owner;
        private readonly Dictionary<string, LottieStateNode> stateNodes =
            new(StringComparer.Ordinal);
        private LottieEntryNode entryNode;
        private LottieAnyStateNode anyStateNode;
        private bool suppressChanges;
        private string activeStateId = string.Empty;
        private string activeTransitionId = string.Empty;
        private string tweenTargetStateId = string.Empty;

        internal LottieAnimatorWindow Window => owner;

        internal LottieAnimatorGraphView(LottieAnimatorWindow window)
        {
            owner = window;
            name = "Lottie Animator Graph";

            var grid = new GridBackground();
            Insert(0, grid);
            grid.StretchToParentSize();

            SetupZoom(ContentZoomer.DefaultMinScale, ContentZoomer.DefaultMaxScale);
            this.AddManipulator(new ContentDragger());
            this.AddManipulator(new SelectionDragger());
            this.AddManipulator(new RectangleSelector());

            graphViewChanged = OnGraphViewChanged;
            RegisterCallback<DragUpdatedEvent>(OnDragUpdated);
            RegisterCallback<DragPerformEvent>(OnDragPerform);
        }

        internal void Populate(
            LottieAnimatorController controller,
            string selectedStateId,
            string selectedTransitionId)
        {
            suppressChanges = true;
            ClearGraph();
            stateNodes.Clear();
            entryNode = null;
            anyStateNode = null;

            if (controller != null)
            {
                entryNode = new LottieEntryNode();
                entryNode.SetReadOnly(owner.IsReadOnly);
                entryNode.SetStructureEditable(owner.CanEditGraphStructure);
                entryNode.SetPosition(new Rect(controller.EntryPosition, new Vector2(130f, 72f)));
                AddElement(entryNode);

                if (controller.SemanticMode == LottieAnimatorSemanticMode.UnityAuthored)
                {
                    anyStateNode = new LottieAnyStateNode(this);
                    anyStateNode.SetReadOnly(owner.IsReadOnly);
                    anyStateNode.SetPosition(new Rect(controller.AnyStatePosition, new Vector2(150f, 72f)));
                    AddElement(anyStateNode);
                }

                ReadOnlySpan<LottieAnimatorState> states = controller.States;
                for (var index = 0; index < states.Length; index++)
                {
                    LottieAnimatorState state = states[index];
                    if (state == null)
                        continue;
                    var node = new LottieStateNode(this, state);
                    node.SetReadOnly(owner.IsReadOnly);
                    node.SetStructureEditable(owner.CanEditGraphStructure);
                    node.SetPosition(new Rect(state.Position, new Vector2(190f, 86f)));
                    stateNodes.Add(state.Id, node);
                    AddElement(node);
                }

                ReadOnlySpan<LottieAnimatorTransition> transitions = controller.Transitions;
                for (var index = 0; index < transitions.Length; index++)
                {
                    LottieAnimatorTransition transition = transitions[index];
                    if (transition == null ||
                        !stateNodes.TryGetValue(
                            transition.DestinationStateId,
                            out LottieStateNode destination))
                    {
                        continue;
                    }
                    Port output;
                    if (transition.IsAnyState)
                    {
                        if (anyStateNode == null)
                            continue;
                        output = anyStateNode.Output;
                    }
                    else if (stateNodes.TryGetValue(
                                 transition.SourceStateId,
                                 out LottieStateNode source))
                    {
                        output = source.Output;
                    }
                    else
                    {
                        continue;
                    }

                    var edge = new LottieTransitionEdge(transition)
                    {
                        output = output,
                        input = destination.Input
                    };
                    if (!owner.CanEditGraphStructure)
                        edge.capabilities &= ~Capabilities.Deletable;
                    ConnectAndAdd(edge);
                }

                string defaultStateId = controller.DefaultState?.Id ?? controller.DefaultStateId;
                if (stateNodes.TryGetValue(
                        defaultStateId,
                        out LottieStateNode defaultState))
                {
                    var entryEdge = new LottieEntryEdge
                    {
                        output = entryNode.Output,
                        input = defaultState.Input
                    };
                    entryEdge.capabilities = (Capabilities)0;
                    ConnectAndAdd(entryEdge);
                }

                foreach (KeyValuePair<string, LottieStateNode> pair in stateNodes)
                {
                    pair.Value.SetAppearance(
                        string.Equals(
                            defaultStateId,
                            pair.Key,
                            StringComparison.Ordinal),
                        string.Equals(activeStateId, pair.Key, StringComparison.Ordinal),
                        string.Equals(tweenTargetStateId, pair.Key, StringComparison.Ordinal));
                }

                foreach (LottieTransitionEdge edge in graphElements.OfType<LottieTransitionEdge>())
                {
                    edge.SetLiveAppearance(string.Equals(
                        activeTransitionId,
                        edge.TransitionId,
                        StringComparison.Ordinal));
                }

                if (stateNodes.TryGetValue(selectedStateId, out LottieStateNode selectedState))
                    AddToSelection(selectedState);
                else if (!string.IsNullOrEmpty(selectedTransitionId))
                {
                    LottieTransitionEdge selectedEdge = graphElements
                        .OfType<LottieTransitionEdge>()
                        .FirstOrDefault(edge => string.Equals(
                            edge.TransitionId,
                            selectedTransitionId,
                            StringComparison.Ordinal));
                    if (selectedEdge != null)
                        AddToSelection(selectedEdge);
                }
            }
            suppressChanges = false;
        }

        private void ClearGraph()
        {
            List<GraphElement> existing = graphElements.ToList();
            for (var index = 0; index < existing.Count; index++)
            {
                if (existing[index] is not Edge edge)
                    continue;
                edge.input?.Disconnect(edge);
                edge.output?.Disconnect(edge);
                RemoveElement(edge);
            }
            for (var index = 0; index < existing.Count; index++)
            {
                if (existing[index] is not Edge)
                    RemoveElement(existing[index]);
            }
            ClearSelection();
        }

        internal void SetLiveState(
            string stateId,
            string transitionId,
            string targetStateId)
        {
            string normalizedState = stateId ?? string.Empty;
            string normalizedTransition = transitionId ?? string.Empty;
            string normalizedTarget = targetStateId ?? string.Empty;
            if (string.Equals(activeStateId, normalizedState, StringComparison.Ordinal) &&
                string.Equals(
                    activeTransitionId,
                    normalizedTransition,
                    StringComparison.Ordinal) &&
                string.Equals(tweenTargetStateId, normalizedTarget, StringComparison.Ordinal))
            {
                return;
            }
            activeStateId = normalizedState;
            activeTransitionId = normalizedTransition;
            tweenTargetStateId = normalizedTarget;
            LottieAnimatorController controller = owner.Controller;
            string defaultStateId = controller?.DefaultState?.Id ?? controller?.DefaultStateId;
            foreach (KeyValuePair<string, LottieStateNode> pair in stateNodes)
            {
                pair.Value.SetAppearance(
                    controller != null && string.Equals(
                        defaultStateId,
                        pair.Key,
                        StringComparison.Ordinal),
                    string.Equals(activeStateId, pair.Key, StringComparison.Ordinal),
                    string.Equals(tweenTargetStateId, pair.Key, StringComparison.Ordinal));
            }
            foreach (LottieTransitionEdge edge in graphElements.OfType<LottieTransitionEdge>())
            {
                edge.SetLiveAppearance(string.Equals(
                    activeTransitionId,
                    edge.TransitionId,
                    StringComparison.Ordinal));
            }
        }

        internal void ClearSelectionWithoutNotification()
        {
            suppressChanges = true;
            ClearSelection();
            suppressChanges = false;
        }

        internal void SelectTransitionWithoutNotification(string transitionId)
        {
            suppressChanges = true;
            ClearSelection();
            LottieTransitionEdge edge = graphElements
                .OfType<LottieTransitionEdge>()
                .FirstOrDefault(candidate => string.Equals(
                    candidate.TransitionId,
                    transitionId,
                    StringComparison.Ordinal));
            if (edge != null)
                AddToSelection(edge);
            suppressChanges = false;
        }

        public override void AddToSelection(ISelectable selectable)
        {
            base.AddToSelection(selectable);
            NotifySelection();
        }

        public override void RemoveFromSelection(ISelectable selectable)
        {
            base.RemoveFromSelection(selectable);
            NotifySelection();
        }

        public override void ClearSelection()
        {
            base.ClearSelection();
            NotifySelection();
        }

        private void NotifySelection()
        {
            if (suppressChanges)
                return;
            owner.SelectGraphElement(selection.OfType<GraphElement>().FirstOrDefault());
        }

        public override List<Port> GetCompatiblePorts(Port startPort, NodeAdapter nodeAdapter)
        {
            var compatible = new List<Port>();
            if (!owner.CanEditGraphStructure)
                return compatible;
            foreach (Port port in ports)
            {
                if (port == startPort || port.direction == startPort.direction)
                    continue;
                Port input = startPort.direction == Direction.Input ? startPort : port;
                Port output = startPort.direction == Direction.Output ? startPort : port;
                if (input.node is not LottieStateNode)
                    continue;
                if (output.node is LottieStateNode or LottieAnyStateNode)
                    compatible.Add(port);
            }
            return compatible;
        }

        public override void BuildContextualMenu(ContextualMenuPopulateEvent evt)
        {
            base.BuildContextualMenu(evt);
            if (!owner.CanEditGraphStructure || evt.target is GraphElement)
                return;

            Vector2 graphPosition = contentViewContainer.WorldToLocal(evt.mousePosition);
            evt.menu.AppendAction("Create State/Empty", _ => owner.AddState(null, graphPosition));
            if (Selection.activeObject is LottieAsset selectedMotion)
            {
                evt.menu.AppendAction(
                    $"Create State/{selectedMotion.name}",
                    _ => owner.AddState(selectedMotion, graphPosition));
            }
            evt.menu.AppendSeparator();
            evt.menu.AppendAction("Frame All", _ => FrameAll());
        }

        internal void AppendTransitionMenu(DropdownMenu menu, string sourceStateId)
        {
            LottieAnimatorController controller = owner.Controller;
            if (controller == null || !owner.CanEditGraphStructure)
                return;
            ReadOnlySpan<LottieAnimatorState> states = controller.States;
            for (var index = 0; index < states.Length; index++)
            {
                LottieAnimatorState destination = states[index];
                if (destination == null)
                    continue;
                menu.AppendAction(
                    $"Make Transition/{destination.Name}",
                    _ => owner.AddTransition(sourceStateId, destination.Id));
            }
        }

        private GraphViewChange OnGraphViewChanged(GraphViewChange change)
        {
            if (suppressChanges || owner.Controller == null)
                return change;
            if (owner.IsReadOnly)
            {
                change.edgesToCreate?.Clear();
                change.elementsToRemove?.Clear();
                change.movedElements?.Clear();
                return change;
            }
            if (!owner.CanEditGraphStructure)
            {
                change.edgesToCreate?.Clear();
                change.elementsToRemove?.Clear();
            }

            if (change.edgesToCreate != null)
            {
                for (var index = change.edgesToCreate.Count - 1; index >= 0; index--)
                {
                    if (change.edgesToCreate[index] is not LottieTransitionEdge edge ||
                        edge.input?.node is not LottieStateNode destination)
                    {
                        change.edgesToCreate.RemoveAt(index);
                        continue;
                    }
                    string sourceId;
                    if (edge.output?.node is LottieStateNode source)
                        sourceId = source.StateId;
                    else if (edge.output?.node is LottieAnyStateNode)
                        sourceId = string.Empty;
                    else
                    {
                        change.edgesToCreate.RemoveAt(index);
                        continue;
                    }

                    LottieAnimatorTransition transition = null;
                    Undo.RecordObject(owner.Controller, "Create Lottie Animator transition");
                    transition = owner.Controller.AddTransition(sourceId, destination.StateId);
                    if (transition == null)
                    {
                        change.edgesToCreate.RemoveAt(index);
                        continue;
                    }
                    edge.TransitionId = transition.Id;
                    EditorUtility.SetDirty(owner.Controller);
                }
            }

            if (change.elementsToRemove != null)
            {
                var recordedUndo = false;
                foreach (GraphElement element in change.elementsToRemove)
                {
                    if (element is LottieStateNode state)
                    {
                        if (!recordedUndo)
                        {
                            Undo.RecordObject(owner.Controller, "Delete Lottie Animator graph elements");
                            recordedUndo = true;
                        }
                        owner.Controller.RemoveState(state.StateId);
                    }
                    else if (element is LottieTransitionEdge edge &&
                             !string.IsNullOrEmpty(edge.TransitionId))
                    {
                        if (!recordedUndo)
                        {
                            Undo.RecordObject(owner.Controller, "Delete Lottie Animator graph elements");
                            recordedUndo = true;
                        }
                        owner.Controller.RemoveTransition(edge.TransitionId);
                    }
                }
                if (recordedUndo)
                    EditorUtility.SetDirty(owner.Controller);
            }

            if (change.movedElements != null)
            {
                foreach (GraphElement element in change.movedElements)
                {
                    Vector2 position = element.GetPosition().position;
                    if (element is LottieStateNode state)
                        owner.SetStatePosition(state.StateId, position);
                    else if (element is LottieEntryNode)
                        owner.SetEntryPosition(position);
                    else if (element is LottieAnyStateNode)
                        owner.SetAnyStatePosition(position);
                }
            }
            return change;
        }

        private void OnDragUpdated(DragUpdatedEvent evt)
        {
            if (!owner.CanEditGraphStructure ||
                !DragAndDrop.objectReferences.OfType<LottieAsset>().Any())
                return;
            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            evt.StopPropagation();
        }

        private void OnDragPerform(DragPerformEvent evt)
        {
            if (!owner.CanEditGraphStructure)
                return;
            LottieAsset[] motions = DragAndDrop.objectReferences.OfType<LottieAsset>().ToArray();
            if (motions.Length == 0)
                return;
            DragAndDrop.AcceptDrag();
            Vector2 graphPosition = contentViewContainer.WorldToLocal(evt.mousePosition);
            for (var index = 0; index < motions.Length; index++)
                owner.AddState(motions[index], graphPosition + new Vector2(index * 24f, index * 24f));
            evt.StopPropagation();
        }

        private void ConnectAndAdd(Edge edge)
        {
            edge.output.Connect(edge);
            edge.input.Connect(edge);
            AddElement(edge);
        }
    }

    internal sealed class LottieStateNode : Node
    {
        private readonly LottieAnimatorGraphView graph;
        private readonly Label motionLabel;
        private readonly Label liveBadge;

        internal string StateId { get; }
        internal Port Input { get; }
        internal Port Output { get; }

        internal LottieStateNode(LottieAnimatorGraphView owner, LottieAnimatorState state)
        {
            graph = owner;
            StateId = state.Id;
            title = state.Kind == LottieAnimatorStateKind.Global
                ? "GLOBAL / " + state.Name
                : state.Name;
            viewDataKey = state.Id;

            Input = Port.Create<LottieTransitionEdge>(
                Orientation.Horizontal,
                Direction.Input,
                Port.Capacity.Multi,
                typeof(bool));
            Input.portName = string.Empty;
            inputContainer.Add(Input);

            Output = Port.Create<LottieTransitionEdge>(
                Orientation.Horizontal,
                Direction.Output,
                Port.Capacity.Multi,
                typeof(bool));
            Output.portName = string.Empty;
            outputContainer.Add(Output);

            string stateKind = state.Kind == LottieAnimatorStateKind.Global
                ? "GLOBAL / ANY"
                : state.HasFinal && state.Final
                    ? "FINAL PLAYBACK"
                    : "PLAYBACK";
            var kindLabel = new Label(stateKind);
            kindLabel.style.fontSize = 9f;
            kindLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            kindLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            kindLabel.style.opacity = 0.65f;
            extensionContainer.Add(kindLabel);

            motionLabel = new Label(state.Kind == LottieAnimatorStateKind.Global
                ? "Compatibility overrides"
                : state.Motion != null
                    ? state.Motion.AnimationName
                    : string.IsNullOrEmpty(state.AnimationId)
                        ? "Current Animation"
                        : "Unresolved Motion");
            motionLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            motionLabel.style.opacity = state.Motion != null ? 0.75f : 0.55f;
            motionLabel.style.whiteSpace = WhiteSpace.NoWrap;
            motionLabel.style.overflow = Overflow.Hidden;
            extensionContainer.Add(motionLabel);

            liveBadge = new Label();
            liveBadge.style.display = DisplayStyle.None;
            liveBadge.style.fontSize = 9f;
            liveBadge.style.unityFontStyleAndWeight = FontStyle.Bold;
            liveBadge.style.unityTextAlign = TextAnchor.MiddleCenter;
            liveBadge.style.marginTop = 2f;
            extensionContainer.Add(liveBadge);
            RefreshExpandedState();
            RefreshPorts();
        }

        public override void BuildContextualMenu(ContextualMenuPopulateEvent evt)
        {
            if (!graph.Window.CanEditGraphStructure)
                return;
            evt.menu.AppendAction(
                "Set as Default",
                _ => graph.Window.SetDefaultState(StateId));
            graph.AppendTransitionMenu(evt.menu, StateId);
            evt.menu.AppendSeparator();
            evt.menu.AppendAction("Delete", _ => graph.Window.RemoveState(StateId));
        }

        internal void SetAppearance(bool isDefault, bool isActive, bool isTweenTarget)
        {
            Color titleColor;
            if (isActive)
            {
                titleColor = EditorGUIUtility.isProSkin
                    ? new Color(0.16f, 0.48f, 0.78f)
                    : new Color(0.18f, 0.52f, 0.86f);
            }
            else if (isDefault)
            {
                titleColor = EditorGUIUtility.isProSkin
                    ? new Color(0.76f, 0.42f, 0.12f)
                    : new Color(0.88f, 0.55f, 0.18f);
            }
            else
            {
                titleColor = EditorGUIUtility.isProSkin
                    ? new Color(0.28f, 0.28f, 0.28f)
                    : new Color(0.58f, 0.58f, 0.58f);
            }
            titleContainer.style.backgroundColor = titleColor;
            float border = isActive ? 3f : isTweenTarget ? 2f : 1f;
            style.borderTopWidth = border;
            style.borderBottomWidth = border;
            style.borderLeftWidth = border;
            style.borderRightWidth = border;
            Color borderColor = isActive
                ? new Color(0.35f, 0.78f, 1f)
                : isTweenTarget
                    ? new Color(0.72f, 0.56f, 1f)
                    : new Color(0f, 0f, 0f, 0.35f);
            style.borderTopColor = borderColor;
            style.borderBottomColor = borderColor;
            style.borderLeftColor = borderColor;
            style.borderRightColor = borderColor;
            liveBadge.text = isActive ? "CURRENT" : isTweenTarget ? "TWEEN TARGET" : string.Empty;
            liveBadge.style.display = isActive || isTweenTarget
                ? DisplayStyle.Flex
                : DisplayStyle.None;
        }

        internal void SetReadOnly(bool readOnly)
        {
            if (!readOnly)
                return;
            capabilities &= ~(Capabilities.Movable | Capabilities.Deletable | Capabilities.Copiable);
            Input.SetEnabled(false);
            Output.SetEnabled(false);
        }

        internal void SetStructureEditable(bool editable)
        {
            if (editable)
                return;
            capabilities &= ~(Capabilities.Deletable | Capabilities.Copiable);
            Input.SetEnabled(false);
            Output.SetEnabled(false);
        }
    }

    internal sealed class LottieEntryNode : Node
    {
        internal Port Output { get; }

        internal LottieEntryNode()
        {
            title = "Entry";
            capabilities = Capabilities.Selectable | Capabilities.Movable;
            titleContainer.style.backgroundColor = new Color(0.20f, 0.55f, 0.28f);
            Output = Port.Create<LottieEntryEdge>(
                Orientation.Horizontal,
                Direction.Output,
                Port.Capacity.Single,
                typeof(bool));
            Output.portName = string.Empty;
            outputContainer.Add(Output);
            RefreshPorts();
        }

        internal void SetReadOnly(bool readOnly)
        {
            if (!readOnly)
                return;
            capabilities &= ~Capabilities.Movable;
            Output.SetEnabled(false);
        }

        internal void SetStructureEditable(bool editable)
        {
            if (!editable)
                Output.SetEnabled(false);
        }
    }

    internal sealed class LottieAnyStateNode : Node
    {
        private readonly LottieAnimatorGraphView graph;
        internal Port Output { get; }

        internal LottieAnyStateNode(LottieAnimatorGraphView owner)
        {
            graph = owner;
            title = "Any State";
            capabilities = Capabilities.Selectable | Capabilities.Movable;
            titleContainer.style.backgroundColor = new Color(0.18f, 0.47f, 0.52f);
            Output = Port.Create<LottieTransitionEdge>(
                Orientation.Horizontal,
                Direction.Output,
                Port.Capacity.Multi,
                typeof(bool));
            Output.portName = string.Empty;
            outputContainer.Add(Output);
            RefreshPorts();
        }

        public override void BuildContextualMenu(ContextualMenuPopulateEvent evt)
        {
            if (graph.Window.IsReadOnly)
                return;
            graph.AppendTransitionMenu(evt.menu, string.Empty);
        }

        internal void SetReadOnly(bool readOnly)
        {
            if (!readOnly)
                return;
            capabilities &= ~Capabilities.Movable;
            Output.SetEnabled(false);
        }
    }

    internal sealed class LottieTransitionEdge : Edge
    {
        private Label kindBadge;
        private string kindText = string.Empty;

        internal string TransitionId { get; set; }

        public LottieTransitionEdge()
        {
        }

        internal LottieTransitionEdge(string transitionId)
        {
            TransitionId = transitionId;
        }

        internal LottieTransitionEdge(LottieAnimatorTransition transition)
        {
            TransitionId = transition.Id;
            kindText = transition.Kind == LottieAnimatorTransitionKind.Tweened
                ? $"TWEEN {transition.Duration:0.###}s"
                : "IMMEDIATE";
            tooltip = transition.Kind == LottieAnimatorTransitionKind.Tweened
                ? $"Tweened transition ({transition.Duration:R} seconds)"
                : "Immediate transition";
            kindBadge = new Label(kindText);
            kindBadge.pickingMode = PickingMode.Ignore;
            kindBadge.style.position = Position.Absolute;
            kindBadge.style.left = 4f;
            kindBadge.style.top = 4f;
            kindBadge.style.fontSize = 8f;
            kindBadge.style.unityFontStyleAndWeight = FontStyle.Bold;
            kindBadge.style.paddingLeft = 3f;
            kindBadge.style.paddingRight = 3f;
            kindBadge.style.backgroundColor = EditorGUIUtility.isProSkin
                ? new Color(0.12f, 0.12f, 0.12f, 0.88f)
                : new Color(0.88f, 0.88f, 0.88f, 0.92f);
            Add(kindBadge);
            SetLiveAppearance(false);
        }

        internal void SetLiveAppearance(bool active)
        {
            style.opacity = active ? 1f : 0.82f;
            if (kindBadge == null)
                return;
            kindBadge.text = active ? "ACTIVE • " + kindText : kindText;
            if (active)
                kindBadge.style.color = new Color(0.35f, 0.78f, 1f);
            else
                kindBadge.style.color = StyleKeyword.Null;
        }
    }

    internal sealed class LottieEntryEdge : Edge
    {
    }

    [CustomEditor(typeof(LottieAnimatorController))]
    internal sealed class LottieAnimatorControllerEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var source = (LottieAnimatorController)target;
            bool importerOwned = LottieAnimatorWindow.IsImporterOwnedController(source);
            if (importerOwned)
            {
                EditorGUILayout.HelpBox(
                    $"Imported dotLottie v2 • {source.MachineId} • Read-only",
                    MessageType.Warning);
            }
            if (GUILayout.Button("Open Lottie Animator", GUILayout.Height(28f)))
                LottieAnimatorWindow.Open(source);
            if (importerOwned && GUILayout.Button("Extract Editable Copy…", GUILayout.Height(24f)))
                LottieAnimatorWindow.ExtractEditableCopyWithDialog(source);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("States", source.States.Length.ToString());
            EditorGUILayout.LabelField("Parameters", source.Parameters.Length.ToString());
            EditorGUILayout.LabelField("Transitions", source.Transitions.Length.ToString());
            EditorGUILayout.LabelField("Interactions", source.Interactions.Length.ToString());
            EditorGUILayout.LabelField(
                "Default State",
                source.DefaultState != null ? source.DefaultState.Name : "None");
            if (!source.TryValidate(out string failure))
                EditorGUILayout.HelpBox(failure, MessageType.Warning);
            else if (!source.IsRunnable)
                EditorGUILayout.HelpBox(source.ExecutionDiagnostic, MessageType.Info);
            else
                EditorGUILayout.HelpBox("Controller is ready for runtime playback.", MessageType.Info);
        }
    }
}
