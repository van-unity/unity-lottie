using System;
using UnityEngine;
using UnityEngine.UI;

namespace BabyCheese.Lottie.UGUI
{
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class LottieGraphic : MaskableGraphic, ILottiePlaybackHost
    {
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
        internal int NativeTextureUploadCount => Runtime.NativeTextureUploadCount;
        internal long NativeTextureUploadBytes => Runtime.NativeTextureUploadBytes;
        internal bool NativeEvaluationPending => Runtime.NativeEvaluationPending;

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
            base.OnEnable();
            Runtime.OnEnable();
        }

        protected override void OnDisable()
        {
            runtime?.OnDisable();
            renderSurface?.Dispose();
            renderSurface = null;
            base.OnDisable();
        }

        protected override void OnDestroy()
        {
            runtime?.OnDestroy();
            renderSurface?.Dispose();
            renderSurface = null;
            base.OnDestroy();
        }

        private void Update()
        {
            runtime?.Update();
        }

        private void LateUpdate()
        {
            runtime?.LateUpdate();
        }

        protected override void OnRectTransformDimensionsChange()
        {
            base.OnRectTransformDimensionsChange();
            renderSurface?.ApplyLayout();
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
            Runtime.OnValidate();
            renderSurface?.ApplyGraphicState();
            renderSurface?.ApplyLayout();
        }
#endif

        protected override void OnPopulateMesh(VertexHelper vertexHelper)
        {
            vertexHelper.Clear();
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
