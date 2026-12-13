using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using Unity.Profiling;
using Unity.Properties;
using UnityEngine;
using UnityEngine.UIElements;

namespace BabyCheese.Lottie.UIToolkit
{
    /// <summary>
    /// A UI Toolkit Lottie player. Attach to a panel to acquire rendering resources;
    /// detaching releases them. Runtime playback uses the panel scheduler and scaled time.
    /// </summary>
    [UxmlElement]
    public sealed partial class LottieElement : VisualElement, ILottiePlaybackHost
    {
        public const string UssClassName = "lottie-element";
        private static readonly HashSet<LottieElement> AttachedElements = new HashSet<LottieElement>();
        private static readonly ProfilerMarker UpdateMarker = new ProfilerMarker("Lottie.UIToolkit.Update");
        private static readonly BindingId AssetProperty = nameof(Asset);
        private static readonly BindingId ControllerProperty = nameof(Controller);
        private static readonly BindingId PlayOnEnableProperty = nameof(PlayOnEnable);
        private static readonly BindingId SpeedProperty = nameof(Speed);
        private static readonly BindingId LoopModeProperty = nameof(LoopMode);
        private static readonly BindingId BackendPreferenceProperty = nameof(BackendPreference);
        private static readonly BindingId BackgroundColorProperty = nameof(BackgroundColor);
        private static readonly BindingId PreserveAspectProperty = nameof(PreserveAspect);
        private static readonly BindingId TintProperty = nameof(Tint);

        private LottieAsset asset;
        private LottieAnimatorController controller;
        private bool playOnEnable = true;
        private LottieLoopMode loopMode = LottieLoopMode.Loop;
        private LottieBackendPreference backendPreference;
        private float speed = 1f;
        private Color backgroundColor = Color.clear;
        private bool preserveAspect = true;
        private Color tint = Color.white;
        private string embeddedStateMachineId = string.Empty;
        private LottieOpenUrlPolicy openUrlPolicy = new LottieOpenUrlPolicy();
        private LottiePlaybackRuntime runtime;
        private LottieUIToolkitRenderSurface renderSurface;
        private readonly VisualElement overlayContent;
        private readonly IVisualElementScheduledItem updateItem;
        private readonly Dictionary<int, PointerState> pointers = new Dictionary<int, PointerState>();
        private bool attached;
        private bool releasing;
        private bool wasEnabled;
        private bool wasPlayingMode;
        private double lastUpdateTime;
        private int nativeUploadCount;
        private uint lifecycleRevision;

        private struct PointerState
        {
            internal Vector2 CompositionPoint;
            internal Vector2 PanelPoint;
            internal int LastMoveFrame;
            internal bool OverContent;
            internal bool Pressed;
        }

        private LottiePlaybackRuntime Runtime => runtime ??= new LottiePlaybackRuntime(this);
        private LottieUIToolkitRenderSurface RenderSurface =>
            renderSurface ??= new LottieUIToolkitRenderSurface(this);

        // Public Add/Clear/UXML children must never remove the surface's owned paint nodes.
        public override VisualElement contentContainer => overlayContent;

        public LottieElement()
        {
            AddToClassList(UssClassName);
            overlayContent = new VisualElement { pickingMode = PickingMode.Ignore };
            overlayContent.AddToClassList("lottie-element__content");
            overlayContent.style.position = Position.Absolute;
            overlayContent.style.left = overlayContent.style.top = 0;
            overlayContent.style.right = overlayContent.style.bottom = 0;
            hierarchy.Add(overlayContent);
            RegisterCallback<AttachToPanelEvent>(OnAttached);
            RegisterCallback<DetachFromPanelEvent>(OnDetached);
            RegisterCallback<GeometryChangedEvent>(OnGeometryChanged);
            RegisterCallback<PointerDownEvent>(OnPointerDown);
            RegisterCallback<PointerMoveEvent>(OnPointerMove);
            RegisterCallback<PointerUpEvent>(OnPointerUp);
            RegisterCallback<PointerEnterEvent>(OnPointerEnter);
            RegisterCallback<PointerLeaveEvent>(OnPointerLeave);
            RegisterCallback<PointerCancelEvent>(OnPointerCancel);
            RegisterCallback<PointerCaptureOutEvent>(OnPointerCaptureOut);
            updateItem = schedule.Execute(Tick).Every(0);
            updateItem.Pause();
        }

        public event Action<LottieMarker> MarkerReached
        {
            add => Runtime.MarkerReached += value;
            remove => Runtime.MarkerReached -= value;
        }

        public event Action<LottieAnimatorState> StateChanged
        {
            add => Runtime.StateChanged += value;
            remove => Runtime.StateChanged -= value;
        }

        public event Action StateMachineStarted
        {
            add => Runtime.StateMachineStarted += value;
            remove => Runtime.StateMachineStarted -= value;
        }

        public event Action StateMachineStopped
        {
            add => Runtime.StateMachineStopped += value;
            remove => Runtime.StateMachineStopped -= value;
        }

        public event Action<string> StateMachineStateEntered
        {
            add => Runtime.StateMachineStateEntered += value;
            remove => Runtime.StateMachineStateEntered -= value;
        }

        public event Action<string> StateMachineStateExited
        {
            add => Runtime.StateMachineStateExited += value;
            remove => Runtime.StateMachineStateExited -= value;
        }

        public event Action<LottieStateMachineTransitionEvent> StateMachineTransitioned
        {
            add => Runtime.StateMachineTransitioned += value;
            remove => Runtime.StateMachineTransitioned -= value;
        }

        public event Action<LottieStateMachineInputChange> StateMachineInputChanged
        {
            add => Runtime.StateMachineInputChanged += value;
            remove => Runtime.StateMachineInputChanged -= value;
        }

        public event Action<string> StateMachineEventFired
        {
            add => Runtime.StateMachineEventFired += value;
            remove => Runtime.StateMachineEventFired -= value;
        }

        public event Action<string> StateMachineCustomEvent
        {
            add => Runtime.StateMachineCustomEvent += value;
            remove => Runtime.StateMachineCustomEvent -= value;
        }

        public event Action<LottieOpenUrlRequest> OpenUrlRequested
        {
            add => Runtime.OpenUrlRequested += value;
            remove => Runtime.OpenUrlRequested -= value;
        }

        public event Action<LottieOpenUrlRequest> OpenUrlBlocked
        {
            add => Runtime.OpenUrlBlocked += value;
            remove => Runtime.OpenUrlBlocked -= value;
        }

        public event Action<string> StateMachineError
        {
            add => Runtime.StateMachineError += value;
            remove => Runtime.StateMachineError -= value;
        }

        [UxmlAttribute("asset"), CreateProperty]
        public LottieAsset Asset
        {
            get => asset;
            set
            {
                if (asset == value && Runtime.DebugController == null)
                    return;
                CancelPointers();
                Runtime.Asset = value;
            }
        }

        [UxmlAttribute("controller"), CreateProperty]
        public LottieAnimatorController Controller
        {
            get => controller;
            set
            {
                if (controller == value)
                    return;
                CancelPointers();
                Runtime.Controller = value;
            }
        }

        [UxmlAttribute("play-on-enable"), CreateProperty]
        public bool PlayOnEnable
        {
            get => playOnEnable;
            set => Runtime.PlayOnEnable = value;
        }

        [UxmlAttribute("speed"), CreateProperty]
        public float Speed
        {
            get => speed;
            set => Runtime.Speed = value;
        }

        [UxmlAttribute("loop-mode"), CreateProperty]
        public LottieLoopMode LoopMode
        {
            get => loopMode;
            set => Runtime.LoopMode = value;
        }

        [UxmlAttribute("backend-preference"), CreateProperty]
        public LottieBackendPreference BackendPreference
        {
            get => backendPreference;
            set => Runtime.BackendPreference = value;
        }

        [UxmlAttribute("background-color"), CreateProperty]
        public Color BackgroundColor
        {
            get => backgroundColor;
            set => Runtime.BackgroundColor = value;
        }

        [UxmlAttribute("preserve-aspect"), CreateProperty]
        public bool PreserveAspect
        {
            get => preserveAspect;
            set
            {
                if (preserveAspect == value)
                    return;
                preserveAspect = value;
                renderSurface?.Invalidate();
                NotifyPropertyChanged(PreserveAspectProperty);
            }
        }

        public LottieAnimatorState CurrentState => Runtime.CurrentState;
        public string CurrentStateName => Runtime.CurrentStateName;
        public string CurrentStateId => Runtime.CurrentStateId;
        public ReadOnlySpan<LottieAnimatorParameter> AnimatorParameters =>
            Runtime.AnimatorParameters;
        public bool IsPlaying => Runtime.IsPlaying;
        public bool IsStateMachineRunning => Runtime.IsStateMachineRunning;
        public LottieStateMachineStatus StateMachineStatus => Runtime.StateMachineStatus;
        public string ActiveStateMachineId => Runtime.ActiveStateMachineId;
        public string SelectedEmbeddedStateMachineId => Runtime.SelectedEmbeddedStateMachineId;
        public bool OpenUrlRequiresUserInteraction => Runtime.OpenUrlRequiresUserInteraction;
        public int OpenUrlAllowedPatternCount => Runtime.OpenUrlAllowedPatternCount;
        public ReadOnlySpan<string> OpenUrlAllowedPatterns => Runtime.OpenUrlAllowedPatterns;
        public bool HasStateBackgroundColor => Runtime.HasStateBackgroundColor;
        public uint StateBackgroundColor => Runtime.StateBackgroundColor;
        public Color EffectiveBackgroundColor => Runtime.EffectiveBackgroundColor;
        public string LastStateMachineError => Runtime.LastStateMachineError;
        public float TimeSeconds => Runtime.TimeSeconds;
        public float NormalizedTime => Runtime.NormalizedTime;
        public string ActiveThemeId => Runtime.ActiveThemeId;
        public ReadOnlySpan<LottieTheme> AvailableThemes => Runtime.AvailableThemes;
        public ReadOnlySpan<LottieBinding> AvailableBindings => Runtime.AvailableBindings;
        public RenderPath ActiveRenderPath => Runtime.ActiveRenderPath;
        public Texture OutputTexture => Runtime.OutputTexture;
        public int VertexCount => renderSurface?.VertexCount ?? 0;

        /// <summary>Multiplies animation colors. USS opacity is applied by UI Toolkit.</summary>
        [UxmlAttribute("tint"), CreateProperty]
        public Color Tint
        {
            get => tint;
            set
            {
                if (tint == value)
                    return;
                tint = value;
                renderSurface?.Invalidate();
                NotifyPropertyChanged(TintProperty);
            }
        }

        public bool SelectEmbeddedStateMachine(string machineId) =>
            Runtime.SelectEmbeddedStateMachine(machineId);
        public bool LoadEmbeddedStateMachine(string machineId) =>
            Runtime.LoadEmbeddedStateMachine(machineId);
        public bool SelectInitialEmbeddedStateMachine() =>
            Runtime.SelectInitialEmbeddedStateMachine();
        public bool LoadInitialEmbeddedStateMachine() =>
            Runtime.LoadInitialEmbeddedStateMachine();
        public void ClearEmbeddedStateMachine() => Runtime.ClearEmbeddedStateMachine();
        public bool StartStateMachine() => Runtime.StartStateMachine();
        public void StopStateMachine() => Runtime.StopStateMachine();
        public bool ConfigureOpenUrlPolicy(
            bool requireUserInteraction,
            string[] allowedPatterns,
            out string failure) =>
            Runtime.ConfigureOpenUrlPolicy(requireUserInteraction, allowedPatterns, out failure);
        public bool OverrideState(string stateName, bool evaluateTransitions = false) =>
            Runtime.OverrideState(stateName, evaluateTransitions);
        public bool OverrideCurrentState(string stateName, bool evaluateTransitions = false) =>
            Runtime.OverrideCurrentState(stateName, evaluateTransitions);
        public bool SetNumericInput(string inputName, double value) =>
            Runtime.SetNumericInput(inputName, value);
        public bool TryGetNumericInput(string inputName, out double value) =>
            Runtime.TryGetNumericInput(inputName, out value);
        public bool SetStringInput(string inputName, string value) =>
            Runtime.SetStringInput(inputName, value);
        public bool TryGetStringInput(string inputName, out string value) =>
            Runtime.TryGetStringInput(inputName, out value);
        public bool SetBooleanInput(string inputName, bool value) =>
            Runtime.SetBooleanInput(inputName, value);
        public bool TryGetBooleanInput(string inputName, out bool value) =>
            Runtime.TryGetBooleanInput(inputName, out value);
        public bool FireEvent(string inputName) => Runtime.FireEvent(inputName);
        public bool PostStateMachineEvent(
            LottieAnimatorInteractionType type,
            Vector2 compositionPoint,
            string exactLayerName = null) =>
            Runtime.PostStateMachineEvent(type, compositionPoint, exactLayerName);
        public bool PostStateMachinePointer(
            int pointerId,
            LottiePointerPhase phase,
            Vector2 compositionPoint,
            bool isOverRenderer) =>
            Runtime.PostStateMachinePointer(pointerId, phase, compositionPoint, isOverRenderer);
        public bool TryGetEvaluatedProperty(ulong propertyId, out Vector4 value) =>
            Runtime.TryGetEvaluatedProperty(propertyId, out value);

        public void Play() => Runtime.Play();
        public void Pause() => Runtime.Pause();
        public void Stop() => Runtime.Stop();
        public void Advance(float deltaSeconds) => Runtime.Advance(deltaSeconds);
        public void SeekSeconds(float seconds) => Runtime.SeekSeconds(seconds);
        public void SeekFrame(float frame) => Runtime.SeekFrame(frame);
        public void SeekNormalized(float normalized) => Runtime.SeekNormalized(normalized);
        public void PlaySegment(float startSeconds, float endSeconds) =>
            Runtime.PlaySegment(startSeconds, endSeconds);
        public bool PlayMarker(string markerName) => Runtime.PlayMarker(markerName);
        public static int StringToHash(string value) =>
            LottieAnimatorController.StringToHash(value);
        public bool HasState(string stateName) => Runtime.HasState(stateName);
        public bool HasState(int stateNameHash) => Runtime.HasState(stateNameHash);
        public bool IsInState(string stateName) => Runtime.IsInState(stateName);
        public bool IsInState(int stateNameHash) => Runtime.IsInState(stateNameHash);
        public bool Play(string stateName, float normalizedTime = float.NegativeInfinity) =>
            Runtime.Play(stateName, normalizedTime);
        public bool Play(int stateNameHash, float normalizedTime = float.NegativeInfinity) =>
            Runtime.Play(stateNameHash, normalizedTime);
        public bool SetFloat(string parameterName, float value) =>
            Runtime.SetFloat(parameterName, value);
        public bool SetFloat(int parameterNameHash, float value) =>
            Runtime.SetFloat(parameterNameHash, value);
        public bool TryGetFloat(string parameterName, out float value) =>
            Runtime.TryGetFloat(parameterName, out value);
        public bool TryGetFloat(int parameterNameHash, out float value) =>
            Runtime.TryGetFloat(parameterNameHash, out value);
        public bool SetInteger(string parameterName, int value) =>
            Runtime.SetInteger(parameterName, value);
        public bool SetInteger(int parameterNameHash, int value) =>
            Runtime.SetInteger(parameterNameHash, value);
        public bool TryGetInteger(string parameterName, out int value) =>
            Runtime.TryGetInteger(parameterName, out value);
        public bool TryGetInteger(int parameterNameHash, out int value) =>
            Runtime.TryGetInteger(parameterNameHash, out value);
        public bool SetBool(string parameterName, bool value) =>
            Runtime.SetBool(parameterName, value);
        public bool SetBool(int parameterNameHash, bool value) =>
            Runtime.SetBool(parameterNameHash, value);
        public bool TryGetBool(string parameterName, out bool value) =>
            Runtime.TryGetBool(parameterName, out value);
        public bool TryGetBool(int parameterNameHash, out bool value) =>
            Runtime.TryGetBool(parameterNameHash, out value);
        public bool SetTrigger(string parameterName) => Runtime.SetTrigger(parameterName);
        public bool SetTrigger(int parameterNameHash) => Runtime.SetTrigger(parameterNameHash);
        public bool ResetTrigger(string parameterName) => Runtime.ResetTrigger(parameterName);
        public bool ResetTrigger(int parameterNameHash) => Runtime.ResetTrigger(parameterNameHash);
        public bool SetTheme(string themeId) => Runtime.SetTheme(themeId);
        public void ClearTheme() => Runtime.ClearTheme();
        public bool TrySetBinding(string bindingId, float value) =>
            Runtime.TrySetBinding(bindingId, value);
        public bool TrySetBinding(string bindingId, Vector2 value) =>
            Runtime.TrySetBinding(bindingId, value);
        public bool TrySetBinding(string bindingId, Vector3 value) =>
            Runtime.TrySetBinding(bindingId, value);
        public bool TrySetBinding(string bindingId, Vector4 value) =>
            Runtime.TrySetBinding(bindingId, value);
        public bool TrySetBinding(string bindingId, Color value) =>
            Runtime.TrySetBinding(bindingId, value);
        public bool TrySetBinding(string bindingId, bool value) =>
            Runtime.TrySetBinding(bindingId, value);
        public bool TrySetText(string bindingId, string value) =>
            Runtime.TrySetText(bindingId, value);
        public bool ResetBinding(string bindingId) => Runtime.ResetBinding(bindingId);
        public void ResetBindings() => Runtime.ResetBindings();


        /// <summary>Sets the layout width and height to the composition's pixel dimensions.</summary>
        public void SetNativeSize()
        {
            LottieAsset presented = renderSurface?.PresentedAsset ?? asset;
            if (presented == null || !presented.IsValid)
                return;
            style.width = presented.Width;
            style.height = presented.Height;
        }

        internal Rect DrawingRect
        {
            get
            {
                Rect rect = contentRect;
                LottieAsset presented = renderSurface?.PresentedAsset ?? asset;
                if (presented == null || presented.Width <= 0 || presented.Height <= 0 ||
                    !IsFinite(rect.width) || !IsFinite(rect.height) ||
                    rect.width <= 0f || rect.height <= 0f)
                {
                    return Rect.zero;
                }
                if (!preserveAspect)
                    return rect;
                float scale = Mathf.Min(rect.width / presented.Width, rect.height / presented.Height);
                Vector2 size = new Vector2(presented.Width * scale, presented.Height * scale);
                return new Rect(rect.center - size * 0.5f, size);
            }
        }

        /// <summary>
        /// Maps an element-local point to Lottie's top-left-origin composition coordinates.
        /// Points in aspect-fit margins map successfully with isOverContent set to false.
        /// </summary>
        public bool TryMapLocalPoint(
            Vector2 localPoint, out Vector2 compositionPoint, out bool isOverContent)
        {
            compositionPoint = default;
            isOverContent = false;
            LottieAsset presented = renderSurface?.PresentedAsset ?? asset;
            Rect rect = DrawingRect;
            if (presented == null || !presented.IsValid || rect.width <= 0f || rect.height <= 0f ||
                !IsFinite(localPoint.x) || !IsFinite(localPoint.y))
            {
                return false;
            }
            compositionPoint = new Vector2(
                (localPoint.x - rect.x) * presented.Width / rect.width,
                (localPoint.y - rect.y) * presented.Height / rect.height);
            if (!IsFinite(compositionPoint.x) || !IsFinite(compositionPoint.y))
                return false;
            isOverContent = compositionPoint.x >= 0f && compositionPoint.x <= presented.Width &&
                            compositionPoint.y >= 0f && compositionPoint.y <= presented.Height;
            return true;
        }

        private void OnAttached(AttachToPanelEvent evt)
        {
            if (evt.target != this)
                return;
            AttachedElements.Add(this);
            attached = true;
            if (releasing)
                return;
            lifecycleRevision++;
            wasEnabled = enabledInHierarchy;
            wasPlayingMode = Application.isPlaying;
            lastUpdateTime = Time.timeAsDouble;
            try
            {
                Runtime.OnAwake();
                Runtime.OnEnable();
            }
            catch (Exception exception)
            {
                // Escaping an attach callback aborts Toolkit's structural panel insertion.
                Debug.LogException(exception, asset);
            }
            if (attached)
                updateItem.Resume();
        }

        private void OnDetached(DetachFromPanelEvent evt)
        {
            if (evt.target != this)
                return;
            attached = false;
            AttachedElements.Remove(this);
            try
            {
                try
                {
                    ReleaseResources();
                }
                finally
                {
                    // A stop callback may have attached the element to another panel.
                    if (attached)
                    {
                        lastUpdateTime = Time.timeAsDouble;
                        Runtime.OnEnable();
                        if (attached)
                            updateItem.Resume();
                    }
                }
            }
            catch (Exception exception)
            {
                // Escaping a detach callback aborts Toolkit's structural panel removal.
                Debug.LogException(exception, asset);
            }
        }

        private void ReleaseResources()
        {
            if (releasing)
                return;
            lifecycleRevision++;
            releasing = true;
            updateItem.Pause();
            try
            {
                try
                {
                    CancelPointers();
                }
                finally
                {
                    runtime?.OnDisable();
                }
            }
            finally
            {
                try
                {
                    // A user stop callback must not prevent native-job/resource cleanup.
                    runtime?.ReleaseResourcesForAssemblyReload();
                }
                finally
                {
                    renderSurface?.Dispose();
                    renderSurface = null;
                    nativeUploadCount = 0;
                    releasing = false;
                }
            }
        }

        internal static void ReleaseResourcesForAssemblyReload()
        {
            // Stop callbacks can remove another element from its panel.
            var elements = new LottieElement[AttachedElements.Count];
            AttachedElements.CopyTo(elements);
            foreach (LottieElement element in elements)
            {
                try
                {
                    element.ReleaseResources();
                }
                catch (Exception exception)
                {
                    // Continue draining other native owners even if a user callback throws.
                    Debug.LogException(exception, element.asset);
                }
            }
        }

        private void OnGeometryChanged(GeometryChangedEvent evt) => renderSurface?.Invalidate();

        private void Tick()
        {
            try
            {
                AdvanceScheduled();
            }
            catch (Exception exception)
            {
                // The panel scheduler does not advance past a throwing item, which would
                // stop every later scheduled item on this panel.
                Debug.LogException(exception, asset);
            }
        }

        private void AdvanceScheduled()
        {
            using var marker = UpdateMarker.Auto();
            if (!attached || releasing)
                return;
            if (wasPlayingMode != Application.isPlaying)
            {
                ReleaseResources();
                if (!attached)
                    return;
                wasPlayingMode = Application.isPlaying;
                lastUpdateTime = Time.timeAsDouble;
                Runtime.OnEnable();
                if (attached)
                    updateItem.Resume();
            }
            double now = Time.timeAsDouble;
            float elapsed = (float)Math.Max(0d, now - lastUpdateTime);
            lastUpdateTime = now;
            if (!enabledInHierarchy)
            {
                if (wasEnabled)
                    CancelPointers();
                wasEnabled = false;
            }
            else
            {
                // Enabling resumes from the retained frame, without charging disabled time.
                if (Application.isPlaying && wasEnabled)
                    runtime?.Update(elapsed);
                wasEnabled = true;
            }
            if (!attached || releasing)
                return;
            runtime?.LateUpdate();
            int uploads = runtime?.NativeTextureUploadCount ?? 0;
            if (uploads != nativeUploadCount)
            {
                nativeUploadCount = uploads;
                renderSurface?.Invalidate();
            }
        }

        private void OnPointerDown(PointerDownEvent evt)
        {
            if (evt.button == 0)
                RoutePointer(evt, LottiePointerPhase.Down, false, evt.target);
        }

        private void OnPointerMove(PointerMoveEvent evt) =>
            RoutePointer(evt, LottiePointerPhase.Move, false, evt.target);
        private void OnPointerUp(PointerUpEvent evt)
        {
            if (evt.button == 0)
                RoutePointer(evt, LottiePointerPhase.Up, false, evt.target);
        }
        private void OnPointerEnter(PointerEnterEvent evt) =>
            RoutePointer(evt, LottiePointerPhase.Move, false, evt.target);
        private void OnPointerLeave(PointerLeaveEvent evt) =>
            RoutePointer(evt, LottiePointerPhase.Move, true, evt.target);
        private void OnPointerCancel(PointerCancelEvent evt) => CancelPointer(evt.pointerId);
        private void OnPointerCaptureOut(PointerCaptureOutEvent evt)
        {
            if (pointers.TryGetValue(evt.pointerId, out PointerState pointer) && pointer.Pressed)
                CancelPointer(evt.pointerId);
        }

        private void RoutePointer(
            IPointerEvent evt, LottiePointerPhase phase, bool forceOutside, IEventHandler target)
        {
            if (!attached || releasing || !enabledInHierarchy)
                return;
            bool tracked = pointers.TryGetValue(evt.pointerId, out PointerState pointer);
            if (target != this)
            {
                // Entering an interactive child does not leave this ancestor's bounds.
                // End animation hover while allowing that child to own its clicks.
                if (phase != LottiePointerPhase.Move || !tracked)
                    return;
                forceOutside = true;
            }
            if (phase == LottiePointerPhase.Up && (!tracked || !pointer.Pressed))
                return;
            if (!TryMapLocalPoint(this.WorldToLocal(evt.position), out Vector2 point, out bool over))
            {
                CancelPointer(evt.pointerId);
                return;
            }
            // Picking includes ancestor clipping and occluding siblings, even during capture.
            over = over && !forceOutside && visible && panel.Pick(evt.position) == this;
            if (!tracked && !over)
                return;
            if (!tracked)
                pointer.LastMoveFrame = -1;
            if (phase == LottiePointerPhase.Move && pointer.LastMoveFrame == Time.frameCount &&
                pointer.PanelPoint == (Vector2)evt.position && pointer.OverContent == over)
            {
                return;
            }
            pointer.CompositionPoint = point;
            pointer.PanelPoint = evt.position;
            pointer.OverContent = over;
            if (phase == LottiePointerPhase.Move)
                pointer.LastMoveFrame = Time.frameCount;
            if (phase == LottiePointerPhase.Down)
                pointer.Pressed = over;
            else if (phase == LottiePointerPhase.Up)
                pointer.Pressed = false;
            pointers[evt.pointerId] = pointer;
            uint revision = lifecycleRevision;
            bool routed = Runtime.PostTrustedStateMachinePointer(evt.pointerId, phase, point, over);
            if (revision != lifecycleRevision || !attached || !enabledInHierarchy || !routed)
            {
                CancelPointer(evt.pointerId);
                return;
            }
            if (!pointers.TryGetValue(evt.pointerId, out pointer))
                return;
            if (phase == LottiePointerPhase.Down && pointer.Pressed)
                this.CapturePointer(evt.pointerId);
            if (phase == LottiePointerPhase.Up)
            {
                // Retain hover after release so a subsequent leave delivers PointerExit.
                // Pressed is already false, so losing Toolkit capture cannot cancel the hover.
                if (!over)
                    pointers.Remove(evt.pointerId);
                if (this.HasPointerCapture(evt.pointerId))
                    this.ReleasePointer(evt.pointerId);
            }
            else if (!pointer.Pressed && !over)
                pointers.Remove(evt.pointerId);
        }

        private void CancelPointer(int pointerId)
        {
            if (!pointers.TryGetValue(pointerId, out PointerState pointer))
                return;
            pointers.Remove(pointerId);
            if (this.HasPointerCapture(pointerId))
                this.ReleasePointer(pointerId);
            runtime?.PostStateMachinePointer(
                pointerId, LottiePointerPhase.Cancel, pointer.CompositionPoint, false);
        }

        private void CancelPointers()
        {
            ExceptionDispatchInfo failure = null;
            while (pointers.Count > 0)
            {
                using Dictionary<int, PointerState>.Enumerator enumerator = pointers.GetEnumerator();
                enumerator.MoveNext();
                try
                {
                    CancelPointer(enumerator.Current.Key);
                }
                catch (Exception exception)
                {
                    // Drain other captures before surfacing a user interaction callback failure.
                    failure ??= ExceptionDispatchInfo.Capture(exception);
                }
            }
            failure?.Throw();
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        LottieAsset ILottiePlaybackHost.SerializedAsset
        {
            get => asset;
            set
            {
                if (asset == value)
                    return;
                asset = value;
                NotifyPropertyChanged(AssetProperty);
            }
        }

        LottieAnimatorController ILottiePlaybackHost.SerializedController
        {
            get => controller;
            set
            {
                if (controller == value)
                    return;
                controller = value;
                NotifyPropertyChanged(ControllerProperty);
            }
        }

        bool ILottiePlaybackHost.SerializedPlayOnEnable
        {
            get => playOnEnable;
            set
            {
                if (playOnEnable == value)
                    return;
                playOnEnable = value;
                NotifyPropertyChanged(PlayOnEnableProperty);
            }
        }

        LottieLoopMode ILottiePlaybackHost.SerializedLoopMode
        {
            get => loopMode;
            set
            {
                if (loopMode == value)
                    return;
                loopMode = value;
                NotifyPropertyChanged(LoopModeProperty);
            }
        }

        LottieBackendPreference ILottiePlaybackHost.SerializedBackendPreference
        {
            get => backendPreference;
            set
            {
                if (backendPreference == value)
                    return;
                backendPreference = value;
                NotifyPropertyChanged(BackendPreferenceProperty);
            }
        }

        float ILottiePlaybackHost.SerializedSpeed
        {
            get => speed;
            set
            {
                if (speed == value)
                    return;
                speed = value;
                NotifyPropertyChanged(SpeedProperty);
            }
        }

        Color ILottiePlaybackHost.SerializedBackgroundColor
        {
            get => backgroundColor;
            set
            {
                if (backgroundColor == value)
                    return;
                backgroundColor = value;
                NotifyPropertyChanged(BackgroundColorProperty);
            }
        }

        Material ILottiePlaybackHost.SerializedMaterialOverride { get => null; set { } }
        LottieLightingMode ILottiePlaybackHost.SerializedLightingMode
        {
            get => LottieLightingMode.Unlit;
            set { }
        }
        string ILottiePlaybackHost.SerializedEmbeddedStateMachineId
        {
            get => embeddedStateMachineId;
            set => embeddedStateMachineId = value;
        }
        LottieOpenUrlPolicy ILottiePlaybackHost.SerializedOpenUrlPolicy
        {
            get => openUrlPolicy;
            set => openUrlPolicy = value;
        }
        bool ILottiePlaybackHost.IsActiveAndEnabled => attached && !releasing;
        UnityEngine.Object ILottiePlaybackHost.Context => asset;
        ILottieRenderSurface ILottiePlaybackHost.RenderSurface => RenderSurface;
        void ILottiePlaybackHost.ForgetPreparedMaterial() { }
    }
}
