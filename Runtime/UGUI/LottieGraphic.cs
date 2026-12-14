using System;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BabyCheese.Lottie.UGUI
{
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LottieGraphic : MaskableGraphic,
        ILottiePlaybackHost,
        IPointerMoveHandler,
        IPointerDownHandler,
        IPointerUpHandler,
        IPointerEnterHandler,
        IPointerExitHandler,
        IPointerClickHandler,
        IBeginDragHandler,
        IDragHandler,
        IEndDragHandler,
        ICancelHandler
    {
#if ENABLE_PROFILER
        private static readonly ProfilerMarker PlaybackEvaluationMarker =
            new ProfilerMarker(
                ProfilerCategory.Scripts,
                "Lottie.UGUI.PlaybackEvaluation");
        private static readonly ProfilerMarker LatePresentationMarker =
            new ProfilerMarker(
                ProfilerCategory.Scripts,
                "Lottie.UGUI.LatePresentation");
        private static int profiledEvaluationCount;
#endif

        [SerializeField] private LottieAsset asset;
        [SerializeField] private LottieAnimatorController controller;
        [SerializeField] private bool playOnEnable = true;
        [SerializeField] private LottieLoopMode loopMode = LottieLoopMode.Loop;
        [SerializeField] private LottieBackendPreference backendPreference;
        [SerializeField] private float speed = 1f;
        [SerializeField] private Color backgroundColor = Color.clear;
        [SerializeField] private bool preserveAspect = true;
        [SerializeField] private string embeddedStateMachineId = string.Empty;
        [SerializeField] private LottieOpenUrlPolicy openUrlPolicy = new LottieOpenUrlPolicy();

        [NonSerialized] private LottiePlaybackRuntime runtime;
        [NonSerialized] private LottieCanvasRenderSurface renderSurface;
        [NonSerialized] private Material warnedMaterialOverride;
        [NonSerialized] private EventPointer[] eventPointers = Array.Empty<EventPointer>();
        [NonSerialized] private int ownerVertexDirtyCount;
        [NonSerialized] private int ownerMaterialDirtyCount;
        [NonSerialized] private int ownerLayoutDirtyCount;

        private struct EventPointer
        {
            internal int PointerId;
            internal bool Active;
            internal bool Pressed;
            internal bool IsOverContent;
            internal Vector2 LastCompositionPoint;
            internal Vector2 LastScreenPosition;
            internal int LastMoveFrame;
        }

        private LottiePlaybackRuntime Runtime =>
            runtime ??= new LottiePlaybackRuntime(this);
        private LottieCanvasRenderSurface RenderSurface =>
            renderSurface ??= new LottieCanvasRenderSurface(this);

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

        public LottieAsset Asset
        {
            get => asset;
            set => Runtime.Asset = value;
        }

        public LottieAnimatorController Controller
        {
            get => controller;
            set => Runtime.Controller = value;
        }

        public bool PlayOnEnable
        {
            get => playOnEnable;
            set => Runtime.PlayOnEnable = value;
        }

        public float Speed
        {
            get => speed;
            set => Runtime.Speed = value;
        }

        public LottieLoopMode LoopMode
        {
            get => loopMode;
            set => Runtime.LoopMode = value;
        }

        public LottieBackendPreference BackendPreference
        {
            get => backendPreference;
            set => Runtime.BackendPreference = value;
        }

        public Color BackgroundColor
        {
            get => backgroundColor;
            set => Runtime.BackgroundColor = value;
        }

        public bool PreserveAspect
        {
            get => preserveAspect;
            set
            {
                if (preserveAspect == value)
                    return;
                preserveAspect = value;
                renderSurface?.ApplyLayout();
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
        public int VertexCount => RenderSurface.VertexCount;

        public override Material material
        {
            get => base.material;
            set
            {
                if (m_Material == value)
                    return;
                base.material = value;
                warnedMaterialOverride = null;
                if (isActiveAndEnabled)
                    Runtime.OnValidate();
            }
        }

        public override Color color
        {
            get => base.color;
            set
            {
                if (base.color == value)
                    return;
                base.color = value;
                renderSurface?.ApplyGraphicState();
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
        public void Advance(float deltaSeconds)
        {
#if ENABLE_PROFILER
            using (PlaybackEvaluationMarker.Auto())
#endif
                Runtime.Advance(deltaSeconds);
            RecordEvaluation();
        }

        public void SeekSeconds(float seconds)
        {
#if ENABLE_PROFILER
            using (PlaybackEvaluationMarker.Auto())
#endif
                Runtime.SeekSeconds(seconds);
            RecordEvaluation();
        }

        public void SeekFrame(float frame)
        {
#if ENABLE_PROFILER
            using (PlaybackEvaluationMarker.Auto())
#endif
                Runtime.SeekFrame(frame);
            RecordEvaluation();
        }

        public void SeekNormalized(float normalized)
        {
#if ENABLE_PROFILER
            using (PlaybackEvaluationMarker.Auto())
#endif
                Runtime.SeekNormalized(normalized);
            RecordEvaluation();
        }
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

        public override bool Raycast(Vector2 screenPoint, Camera eventCamera)
        {
            return base.Raycast(screenPoint, eventCamera) &&
                   TryMapScreenPoint(
                       screenPoint,
                       eventCamera,
                       out _,
                       out bool isOverContent) &&
                   isOverContent;
        }

        public void OnPointerMove(PointerEventData eventData) =>
            RouteEventPointer(eventData, LottiePointerPhase.Move, false);

        public void OnPointerDown(PointerEventData eventData) =>
            RouteEventPointer(eventData, LottiePointerPhase.Down, false);

        public void OnPointerUp(PointerEventData eventData) =>
            RouteEventPointer(eventData, LottiePointerPhase.Up, false);

        public void OnPointerEnter(PointerEventData eventData) =>
            RouteEventPointer(eventData, LottiePointerPhase.Move, false);

        public void OnPointerExit(PointerEventData eventData) =>
            RouteEventPointer(eventData, LottiePointerPhase.Move, true);

        public void OnPointerClick(PointerEventData eventData)
        {
            // The playback owner emits exactly one Click while processing the matching trusted Up.
        }

        public void OnBeginDrag(PointerEventData eventData) { }

        public void OnDrag(PointerEventData eventData) =>
            RouteEventPointer(eventData, LottiePointerPhase.Move, false);

        public void OnEndDrag(PointerEventData eventData) { }

        public void OnCancel(BaseEventData eventData)
        {
            if (eventData is PointerEventData pointerEvent)
                CancelEventPointer(pointerEvent.pointerId);
            else
                CancelEventPointers();
        }

        public override void SetNativeSize()
        {
            if (asset == null || !asset.IsValid || asset.Width <= 0 || asset.Height <= 0)
                return;
            rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, asset.Width);
            rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, asset.Height);
            renderSurface?.ApplyLayout();
        }

        internal Material MaterialOverride => m_Material;
        internal int MeshSubmissionCount => RenderSurface.MeshSubmissionCount;
        internal int VertexUploadCount => RenderSurface.VertexUploadCount;
        internal long VertexUploadBytes => RenderSurface.VertexUploadBytes;
        internal int IndexUploadCount => RenderSurface.IndexUploadCount;
        internal long IndexUploadBytes => RenderSurface.IndexUploadBytes;
        internal int MaterialSubmissionCount => RenderSurface.MaterialSubmissionCount;
        internal int TextureSubmissionCount => RenderSurface.TextureSubmissionCount;
        internal bool HasMorphStagingMesh => RenderSurface.HasMorphStagingMesh;
        internal int CachedFrameCount => RenderSurface.CachedFrameCount;
        internal int CachedFrameMeshCount => RenderSurface.CachedFrameMeshCount;
        internal bool HasSharedFrameMesh => RenderSurface.HasSharedFrameMesh;
        internal int VertexDirtyCount => ownerVertexDirtyCount + RenderSurface.VertexDirtyCount;
        internal int MaterialDirtyCount => ownerMaterialDirtyCount + RenderSurface.MaterialDirtyCount;
        internal int LayoutDirtyCount => ownerLayoutDirtyCount + RenderSurface.LayoutDirtyCount;
        internal int NativeTextureUploadCount => Runtime.NativeTextureUploadCount;
        internal long NativeTextureUploadBytes => Runtime.NativeTextureUploadBytes;
        internal bool NativeEvaluationPending => Runtime.NativeEvaluationPending;
        internal LottieAnimatorController DebugController => Runtime.DebugController;

        internal void WarnIncompatibleMaterial(Material candidate, string failure)
        {
            if (warnedMaterialOverride == candidate)
                return;
            warnedMaterialOverride = candidate;
            Debug.LogWarning(
                $"Lottie UGUI material override '{candidate.name}' is incompatible: {failure}. " +
                "Using the package UGUI material.",
                this);
        }

        protected override void Awake()
        {
            base.Awake();
            Runtime.OnAwake();
        }

        protected override void OnEnable()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.delayCall -= ApplyValidatedProperties;
#endif
            base.OnEnable();
            Runtime.OnEnable();
        }

        protected override void OnDisable()
        {
            CancelEventPointers();
            runtime?.OnDisable();
            renderSurface?.Dispose();
            renderSurface = null;
            base.OnDisable();
        }

        protected override void OnDestroy()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.delayCall -= ApplyValidatedProperties;
#endif
            CancelEventPointers();
            runtime?.OnDestroy();
            renderSurface?.Dispose();
            renderSurface = null;
            base.OnDestroy();
        }

        private void Update()
        {
            if (runtime == null)
                return;
#if ENABLE_PROFILER
            using (PlaybackEvaluationMarker.Auto())
#endif
                runtime.Update();
            RecordEvaluation();
        }

        private void LateUpdate()
        {
            if (runtime != null)
            {
#if ENABLE_PROFILER
                using (LatePresentationMarker.Auto())
#endif
                    runtime.LateUpdate();
            }
            renderSurface?.ApplyGraphicState();
        }

        public override void SetVerticesDirty()
        {
            ownerVertexDirtyCount++;
            base.SetVerticesDirty();
        }

        public override void SetMaterialDirty()
        {
            ownerMaterialDirtyCount++;
            base.SetMaterialDirty();
        }

        public override void SetLayoutDirty()
        {
            ownerLayoutDirtyCount++;
            base.SetLayoutDirty();
        }

        protected override void OnRectTransformDimensionsChange()
        {
            base.OnRectTransformDimensionsChange();
            renderSurface?.ApplyLayout();
        }

        protected override void OnCanvasHierarchyChanged()
        {
            base.OnCanvasHierarchyChanged();
            renderSurface?.EnsureCanvasChannels();
        }

        protected override void OnTransformParentChanged()
        {
            base.OnTransformParentChanged();
            renderSurface?.EnsureCanvasChannels();
        }

        protected override void OnDidApplyAnimationProperties()
        {
            base.OnDidApplyAnimationProperties();
            renderSurface?.ApplyGraphicState();
            renderSurface?.ApplyLayout();
        }

#if UNITY_EDITOR
        protected override void OnValidate()
        {
            base.OnValidate();
            // Backend preparation creates and destroys Unity objects, which is
            // not permitted while Unity validates serialized properties.
            UnityEditor.EditorApplication.delayCall -= ApplyValidatedProperties;
            UnityEditor.EditorApplication.delayCall += ApplyValidatedProperties;
        }

        private void ApplyValidatedProperties()
        {
            UnityEditor.EditorApplication.delayCall -= ApplyValidatedProperties;
            if (this == null)
                return;

            Runtime.OnValidate();
            renderSurface?.ApplyGraphicState();
            renderSurface?.ApplyLayout();
        }
#endif

        protected override void OnPopulateMesh(VertexHelper vertexHelper)
        {
            vertexHelper.Clear();
        }

        internal bool TryMapScreenPoint(
            Vector2 screenPoint,
            Camera eventCamera,
            out Vector2 compositionPoint,
            out bool isOverContent)
        {
            compositionPoint = default;
            isOverContent = false;
            LottieAsset presentedAsset = renderSurface?.PresentedAsset ?? asset;
            if (presentedAsset == null || presentedAsset.Width <= 0 || presentedAsset.Height <= 0 ||
                !IsFinite(screenPoint) ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    rectTransform,
                    screenPoint,
                    eventCamera,
                    out Vector2 localPoint))
            {
                return false;
            }

            Rect rect = rectTransform.rect;
            float scaleX = rect.width / presentedAsset.Width;
            float scaleY = rect.height / presentedAsset.Height;
            if (preserveAspect)
            {
                float scale = Mathf.Min(scaleX, scaleY);
                scaleX = scale;
                scaleY = scale;
            }
            if (!IsFinite(scaleX) || !IsFinite(scaleY) ||
                Mathf.Abs(scaleX) <= 0.000001f || Mathf.Abs(scaleY) <= 0.000001f)
            {
                return false;
            }

            Vector2 centered = localPoint - rect.center;
            compositionPoint = new Vector2(
                centered.x / scaleX + presentedAsset.Width * 0.5f,
                presentedAsset.Height * 0.5f - centered.y / scaleY);
            if (!IsFinite(compositionPoint))
                return false;

            isOverContent = compositionPoint.x >= 0f &&
                            compositionPoint.x <= presentedAsset.Width &&
                            compositionPoint.y >= 0f &&
                            compositionPoint.y <= presentedAsset.Height;
            return true;
        }

        private void RouteEventPointer(
            PointerEventData eventData,
            LottiePointerPhase phase,
            bool forceOutside)
        {
            if (eventData == null || !isActiveAndEnabled || !IsCurrentEventSystem(eventData))
                return;

            int existingIndex = FindEventPointer(eventData.pointerId);
            Camera eventCamera = eventData.pressEventCamera != null
                ? eventData.pressEventCamera
                : eventData.enterEventCamera;
            if (!TryMapScreenPoint(
                    eventData.position,
                    eventCamera,
                    out Vector2 compositionPoint,
                    out bool isOverContent))
            {
                if (existingIndex >= 0)
                    CancelEventPointerAt(existingIndex);
                return;
            }

            isOverContent = !forceOutside && isOverContent && IsRaycastOnThisGraphic(eventData);
            if (phase == LottiePointerPhase.Up &&
                (existingIndex < 0 || !eventPointers[existingIndex].Pressed))
            {
                return;
            }

            int pointerIndex = existingIndex >= 0
                ? existingIndex
                : GetOrCreateEventPointer(eventData.pointerId);
            EventPointer pointer = eventPointers[pointerIndex];
            if (phase == LottiePointerPhase.Move &&
                pointer.LastMoveFrame == Time.frameCount &&
                pointer.LastScreenPosition == eventData.position &&
                pointer.IsOverContent == isOverContent)
            {
                return;
            }

            pointer.LastCompositionPoint = compositionPoint;
            pointer.LastScreenPosition = eventData.position;
            pointer.IsOverContent = isOverContent;
            if (phase == LottiePointerPhase.Move)
                pointer.LastMoveFrame = Time.frameCount;
            if (phase == LottiePointerPhase.Down)
                pointer.Pressed = isOverContent;
            eventPointers[pointerIndex] = pointer;

            bool routed = Runtime.PostTrustedStateMachinePointer(
                eventData.pointerId,
                phase,
                compositionPoint,
                isOverContent);
            if (!routed || this == null || !isActiveAndEnabled)
            {
                int activeIndex = FindEventPointer(eventData.pointerId);
                if (activeIndex >= 0)
                    ReleaseEventPointer(activeIndex);
                return;
            }

            pointerIndex = FindEventPointer(eventData.pointerId);
            if (pointerIndex < 0)
                return;
            pointer = eventPointers[pointerIndex];
            if (phase == LottiePointerPhase.Up)
                pointer.Pressed = false;
            eventPointers[pointerIndex] = pointer;
            if (!pointer.Pressed && !pointer.IsOverContent)
                ReleaseEventPointer(pointerIndex);
        }

        private static bool IsCurrentEventSystem(PointerEventData eventData)
        {
            EventSystem current = EventSystem.current;
            return current != null && current.currentInputModule != null &&
                   eventData.currentInputModule == current.currentInputModule;
        }

        private bool IsRaycastOnThisGraphic(PointerEventData eventData)
        {
            GameObject hit = eventData.pointerCurrentRaycast.gameObject;
            return hit == gameObject || (hit != null && hit.transform.IsChildOf(transform));
        }

        private int FindEventPointer(int pointerId)
        {
            for (var index = 0; index < eventPointers.Length; index++)
            {
                if (eventPointers[index].Active && eventPointers[index].PointerId == pointerId)
                    return index;
            }
            return -1;
        }

        private int GetOrCreateEventPointer(int pointerId)
        {
            for (var index = 0; index < eventPointers.Length; index++)
            {
                if (eventPointers[index].Active)
                    continue;
                eventPointers[index] = new EventPointer
                {
                    PointerId = pointerId,
                    Active = true,
                    LastMoveFrame = int.MinValue
                };
                return index;
            }

            int newIndex = eventPointers.Length;
            Array.Resize(ref eventPointers, Math.Max(4, newIndex * 2));
            eventPointers[newIndex] = new EventPointer
            {
                PointerId = pointerId,
                Active = true,
                LastMoveFrame = int.MinValue
            };
            return newIndex;
        }

        private void CancelEventPointers()
        {
            for (var index = 0; index < eventPointers.Length; index++)
            {
                if (eventPointers[index].Active)
                    CancelEventPointerAt(index);
            }
        }

        private void CancelEventPointer(int pointerId)
        {
            int pointerIndex = FindEventPointer(pointerId);
            if (pointerIndex >= 0)
                CancelEventPointerAt(pointerIndex);
        }

        private void CancelEventPointerAt(int pointerIndex)
        {
            EventPointer pointer = eventPointers[pointerIndex];
            ReleaseEventPointer(pointerIndex);
            runtime?.PostTrustedStateMachinePointer(
                pointer.PointerId,
                LottiePointerPhase.Cancel,
                pointer.LastCompositionPoint,
                false);
        }

        private void ReleaseEventPointer(int pointerIndex)
        {
            eventPointers[pointerIndex] = default;
        }

        private static bool IsFinite(Vector2 value) =>
            IsFinite(value.x) && IsFinite(value.y);

        private static bool IsFinite(float value) =>
            !float.IsNaN(value) && !float.IsInfinity(value);

        [System.Diagnostics.Conditional("ENABLE_PROFILER")]
        private static void RecordEvaluation()
        {
#if ENABLE_PROFILER
            profiledEvaluationCount++;
#endif
        }

        LottieAsset ILottiePlaybackHost.SerializedAsset
        {
            get => asset;
            set => asset = value;
        }

        LottieAnimatorController ILottiePlaybackHost.SerializedController
        {
            get => controller;
            set => controller = value;
        }

        bool ILottiePlaybackHost.SerializedPlayOnEnable
        {
            get => playOnEnable;
            set => playOnEnable = value;
        }

        LottieLoopMode ILottiePlaybackHost.SerializedLoopMode
        {
            get => loopMode;
            set => loopMode = value;
        }

        LottieBackendPreference ILottiePlaybackHost.SerializedBackendPreference
        {
            get => backendPreference;
            set => backendPreference = value;
        }

        float ILottiePlaybackHost.SerializedSpeed
        {
            get => speed;
            set => speed = value;
        }

        Material ILottiePlaybackHost.SerializedMaterialOverride
        {
            get => m_Material;
            set => base.material = value;
        }

        LottieLightingMode ILottiePlaybackHost.SerializedLightingMode
        {
            get => LottieLightingMode.Unlit;
            set { }
        }

        Color ILottiePlaybackHost.SerializedBackgroundColor
        {
            get => backgroundColor;
            set => backgroundColor = value;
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

        bool ILottiePlaybackHost.IsActiveAndEnabled => isActiveAndEnabled;
        UnityEngine.Object ILottiePlaybackHost.Context => this;
        ILottieRenderSurface ILottiePlaybackHost.RenderSurface => RenderSurface;
        void ILottiePlaybackHost.ForgetPreparedMaterial() { }

        internal void ReleaseResourcesForAssemblyReload()
        {
            runtime?.ReleaseResourcesForAssemblyReload();
            renderSurface?.Dispose();
            renderSurface = null;
        }
    }
}
