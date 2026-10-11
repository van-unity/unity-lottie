using System;
using UnityEngine;

namespace BabyCheese.Lottie
{
    public enum LottieLoopMode
    {
        Once = 0,
        Loop = 1,
        PingPong = 2
    }

    public enum LottieBackendPreference
    {
        Auto = 0,
        Managed = 1,
        Native = 2
    }

    public enum LottieLightingMode
    {
        Unlit = 0,
        Lit = 1
    }

    /// <summary>Identifies one host-routed pointer phase.</summary>
    public enum LottiePointerPhase
    {
        Move = 0,
        Down = 1,
        Up = 2,
        Cancel = 3
    }

    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class LottieRenderer : MonoBehaviour, ILottiePlaybackHost
    {
        [SerializeField] private LottieAsset asset;
        [SerializeField] private LottieAnimatorController controller;
        [SerializeField] private bool playOnEnable = true;
        [SerializeField] private LottieLoopMode loopMode = LottieLoopMode.Loop;
        [SerializeField] private LottieBackendPreference backendPreference;
        [SerializeField] private float speed = 1f;
        [SerializeField] private bool billboard;
        [SerializeField] private Material materialOverride;
        [SerializeField] private LottieLightingMode lightingMode;
        [SerializeField] private string sortingLayerName = "Default";
        [SerializeField] private int sortingOrder;
        [SerializeField] private Color backgroundColor = Color.clear;
        [SerializeField] private string embeddedStateMachineId = string.Empty;
        [SerializeField] private LottieOpenUrlPolicy openUrlPolicy = new LottieOpenUrlPolicy();

        [NonSerialized] private LottiePlaybackRuntime runtime;
        [NonSerialized] private LottieWorldRenderSurface worldSurface;

        private LottiePlaybackRuntime Runtime =>
            runtime ??= new LottiePlaybackRuntime(this);
        private LottieWorldRenderSurface WorldSurface =>
            worldSurface ??= new LottieWorldRenderSurface(this);

        internal LottieAsset SerializedAsset
        {
            get => asset;
            set => asset = value;
        }

        internal LottieAnimatorController SerializedController
        {
            get => controller;
            set => controller = value;
        }

        internal bool SerializedPlayOnEnable
        {
            get => playOnEnable;
            set => playOnEnable = value;
        }

        internal LottieLoopMode SerializedLoopMode
        {
            get => loopMode;
            set => loopMode = value;
        }

        internal LottieBackendPreference SerializedBackendPreference
        {
            get => backendPreference;
            set => backendPreference = value;
        }

        internal float SerializedSpeed
        {
            get => speed;
            set => speed = value;
        }

        internal bool SerializedBillboard => billboard;

        internal Material SerializedMaterialOverride
        {
            get => materialOverride;
            set => materialOverride = value;
        }

        internal LottieLightingMode SerializedLightingMode
        {
            get => lightingMode;
            set => lightingMode = value;
        }

        internal string SerializedSortingLayerName => sortingLayerName;
        internal int SerializedSortingOrder => sortingOrder;

        internal Color SerializedBackgroundColor
        {
            get => backgroundColor;
            set => backgroundColor = value;
        }

        internal string SerializedEmbeddedStateMachineId
        {
            get => embeddedStateMachineId;
            set => embeddedStateMachineId = value;
        }

        internal LottieOpenUrlPolicy SerializedOpenUrlPolicy
        {
            get => openUrlPolicy;
            set => openUrlPolicy = value;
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
        public Color BackgroundColor
        {
            get => backgroundColor;
            set => Runtime.BackgroundColor = value;
        }
        public Color EffectiveBackgroundColor => Runtime.EffectiveBackgroundColor;
        public string LastStateMachineError => Runtime.LastStateMachineError;
        public float TimeSeconds => Runtime.TimeSeconds;
        public float NormalizedTime => Runtime.NormalizedTime;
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
        public string ActiveThemeId => Runtime.ActiveThemeId;
        public ReadOnlySpan<LottieTheme> AvailableThemes => Runtime.AvailableThemes;
        public ReadOnlySpan<LottieBinding> AvailableBindings => Runtime.AvailableBindings;
        public bool Billboard
        {
            get => billboard;
            set => billboard = value;
        }
        public Material MaterialOverride
        {
            get => materialOverride;
            set => Runtime.MaterialOverride = value;
        }
        public LottieLightingMode LightingMode
        {
            get => lightingMode;
            set => Runtime.LightingMode = value;
        }
        public string SortingLayerName
        {
            get => sortingLayerName;
            set
            {
                string normalized = string.IsNullOrEmpty(value) ? "Default" : value;
                if (string.Equals(sortingLayerName, normalized, StringComparison.Ordinal))
                    return;
                sortingLayerName = normalized;
                WorldSurface.ApplySettings();
            }
        }
        public int SortingOrder
        {
            get => sortingOrder;
            set
            {
                if (sortingOrder == value)
                    return;
                sortingOrder = value;
                WorldSurface.ApplySettings();
            }
        }
        public RenderPath ActiveRenderPath => Runtime.ActiveRenderPath;

        /// <summary>
        /// Returns the native output texture after completing work currently pending on this
        /// renderer. A previously cached texture is CPU-readable only after LateUpdate (or while
        /// playback is paused); normal GPU rendering remains synchronized by LateUpdate.
        /// </summary>
        public Texture OutputTexture => Runtime.OutputTexture;
        public int VertexCount => WorldSurface.VertexCount;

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
            Runtime.ConfigureOpenUrlPolicy(
                requireUserInteraction,
                allowedPatterns,
                out failure);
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
            Runtime.PostStateMachinePointer(
                pointerId,
                phase,
                compositionPoint,
                isOverRenderer);

        /// <summary>
        /// Projects a world-space ray onto the animation plane and returns top-left-origin
        /// composition coordinates. The transform conversion supports rotation, non-uniform
        /// scale, and mirrored axes.
        /// </summary>
        public bool TryProjectPointerRay(Ray worldRay, out Vector2 compositionPoint)
        {
            compositionPoint = default;
            LottieAsset playbackAsset = asset;
            if (playbackAsset == null || playbackAsset.Width <= 0 || playbackAsset.Height <= 0 ||
                !IsFinite(worldRay.origin) || !IsFinite(worldRay.direction))
            {
                return false;
            }

            Matrix4x4 worldToLocal = transform.worldToLocalMatrix;
            Vector3 localOrigin = worldToLocal.MultiplyPoint3x4(worldRay.origin);
            Vector3 localDirection = worldToLocal.MultiplyVector(worldRay.direction);
            if (!IsFinite(localOrigin) || !IsFinite(localDirection) ||
                Mathf.Abs(localDirection.z) <= 0.000001f)
            {
                return false;
            }

            float distance = -localOrigin.z / localDirection.z;
            if (distance < 0f || float.IsNaN(distance) || float.IsInfinity(distance))
                return false;
            Vector3 localPoint = localOrigin + localDirection * distance;
            compositionPoint = new Vector2(
                localPoint.x * 100f + playbackAsset.Width * 0.5f,
                playbackAsset.Height * 0.5f - localPoint.y * 100f);
            return IsFinite(compositionPoint);
        }

        internal bool PostTrustedStateMachinePointer(
            int pointerId,
            LottiePointerPhase phase,
            Vector2 compositionPoint,
            bool isOverRenderer) =>
            Runtime.PostTrustedStateMachinePointer(
                pointerId,
                phase,
                compositionPoint,
                isOverRenderer);

        public bool TryGetEvaluatedProperty(ulong propertyId, out Vector4 value) =>
            Runtime.TryGetEvaluatedProperty(propertyId, out value);

        public void Play() => Runtime.Play();
        public void Pause() => Runtime.Pause();
        public void Stop() => Runtime.Stop();
        public void SeekSeconds(float seconds) => Runtime.SeekSeconds(seconds);
        public void SeekFrame(float frame) => Runtime.SeekFrame(frame);
        public void SeekNormalized(float normalized) => Runtime.SeekNormalized(normalized);
        public void PlaySegment(float startSeconds, float endSeconds) =>
            Runtime.PlaySegment(startSeconds, endSeconds);
        public bool PlayMarker(string markerName) => Runtime.PlayMarker(markerName);
        /// <summary>Uses the same stable name hash for controller states and parameters.</summary>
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
        public void Advance(float deltaSeconds) => Runtime.Advance(deltaSeconds);

        internal MeshFilter MeshFilter => WorldSurface.MeshFilter;
        internal MeshRenderer MeshRenderer => WorldSurface.MeshRenderer;
        internal ILottieRenderSurface RenderSurface => WorldSurface;
        internal LottiePlaybackRuntime PlaybackRuntime => Runtime;
        internal LottieAnimatorController DebugController => Runtime.DebugController;
        internal LottieAnimatorTransition DebugActiveTransition =>
            Runtime.DebugActiveTransition;
        internal string DebugTweenTargetStateName => Runtime.DebugTweenTargetStateName;

        internal string[] BuildRuntimeTextOverrides(LottieTextPlan plan) =>
            Runtime.BuildRuntimeTextOverrides(plan);
        internal string BuildNativeBindingSlotJson() => Runtime.BuildNativeBindingSlotJson();

        private void Awake()
        {
            Runtime.OnAwake();
        }

        private void OnEnable()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.delayCall -= ApplyValidatedProperties;
#endif
            Runtime.OnEnable();
        }

        private void OnDisable()
        {
            runtime?.OnDisable();
            worldSurface?.ReleaseResources();
        }

        private void OnDestroy()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.delayCall -= ApplyValidatedProperties;
#endif
            runtime?.OnDestroy();
            worldSurface?.ReleaseResources();
        }

        private void Update()
        {
            runtime?.Update();
        }

        private void LateUpdate()
        {
            runtime?.LateUpdate();
            worldSurface?.ApplyBillboard();
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            // Rebuilding the backend creates and destroys Unity objects, which is
            // not permitted while Unity is validating serialized properties.
            UnityEditor.EditorApplication.delayCall -= ApplyValidatedProperties;
            UnityEditor.EditorApplication.delayCall += ApplyValidatedProperties;
        }

        private void ApplyValidatedProperties()
        {
            UnityEditor.EditorApplication.delayCall -= ApplyValidatedProperties;
            if (this == null)
                return;

            Runtime.OnValidate();
        }
#endif

        internal static bool IsCompatibleMaterial(Material candidate, out string failure)
        {
            return LottieWorldRenderSurface.IsCompatibleMaterial(candidate, out failure);
        }

        internal void ForgetPreparedMaterial()
        {
            WorldSurface.ForgetPreparedMaterial();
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
            get => materialOverride;
            set => materialOverride = value;
        }

        LottieLightingMode ILottiePlaybackHost.SerializedLightingMode
        {
            get => lightingMode;
            set => lightingMode = value;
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
        ILottieRenderSurface ILottiePlaybackHost.RenderSurface => WorldSurface;
        void ILottiePlaybackHost.ForgetPreparedMaterial() =>
            WorldSurface.ForgetPreparedMaterial();

        internal void ReleaseResourcesForAssemblyReload()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.delayCall -= ApplyValidatedProperties;
#endif
            runtime?.ReleaseResourcesForAssemblyReload();
            worldSurface?.ReleaseResources();
        }

        private static bool IsFinite(Vector3 value)
        {
            return !float.IsNaN(value.x) && !float.IsInfinity(value.x) &&
                   !float.IsNaN(value.y) && !float.IsInfinity(value.y) &&
                   !float.IsNaN(value.z) && !float.IsInfinity(value.z);
        }

        private static bool IsFinite(Vector2 value)
        {
            return !float.IsNaN(value.x) && !float.IsInfinity(value.x) &&
                   !float.IsNaN(value.y) && !float.IsInfinity(value.y);
        }
    }
}
