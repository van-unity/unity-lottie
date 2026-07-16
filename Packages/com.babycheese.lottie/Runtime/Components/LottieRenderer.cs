using System;
using System.Globalization;
using System.Text;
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
    public sealed class LottieRenderer : MonoBehaviour
    {
        private const string DefaultUnlitMaterialResourcePath = "BabyCheese/LottieDefault";
        private const string DefaultLitMaterialResourcePath = "BabyCheese/LottieLit";
        private const string CompatibleShaderName = "BabyCheese/Lottie/Unlit";
        private const string LitShaderKeyword = "_LOTTIE_LIT";
        private const int MaxMarkerTraversalsPerAdvance = 1024;
        private const int RejectedControllerRetryFrames = 60;

        private static readonly int OpacityPropertyId = Shader.PropertyToID("_Opacity");
        private static readonly int MainTexturePropertyId = Shader.PropertyToID("_MainTex");
        private static readonly int UseTexturePropertyId = Shader.PropertyToID("_UseTexture");
        private static readonly int LitPropertyId = Shader.PropertyToID("_LottieLit");
        private static readonly int GradientAtlasPropertyId =
            Shader.PropertyToID("_LottieGradientAtlas");
        private static readonly int FramePropertyId = Shader.PropertyToID("_LottieFrame");
        private static readonly int FrameSelectionPropertyId =
            Shader.PropertyToID("_LottieUseFrameSelection");
        private static readonly int[] BackgroundTriangles = { 0, 2, 1, 0, 3, 2 };
        private static readonly Vector2[] BackgroundUvs =
        {
            new Vector2(0f, 1f),
            new Vector2(1f, 1f),
            new Vector2(1f, 0f),
            new Vector2(0f, 0f)
        };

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

        private MeshFilter meshFilter;
        private MeshRenderer meshRenderer;
        private ILottieRenderBackend backend;
        private Material preparedMaterial;
        private bool ownsPreparedMaterial;
        private Material warnedMaterialOverride;
        private float timeSeconds;
        private float segmentStart;
        private float segmentEnd;
        private bool playing;
        private bool pingPongForward = true;
        private bool warnedAboutFallback;
        private bool warnedAboutMarkerReplayLimit;
        private LottieAsset preparedAsset;
        private string activeThemeId = string.Empty;
        private LottieAsset bindingAsset;
        private Vector4[] bindingNumericValues = Array.Empty<Vector4>();
        private bool[] bindingBooleanValues = Array.Empty<bool>();
        private string[] bindingTextValues = Array.Empty<string>();
        private byte[] assignedBindings = Array.Empty<byte>();
        private bool warnedAboutManagedBindings;
        private ulong playbackRevision;
        private bool advanceInProgress;
        private LottieAnimatorRuntime animatorRuntime;
        private bool animatorRunning;
        private bool animatorForward = true;
        private bool pendingAnimatorEntry;
        private float pendingAnimatorNormalizedTime;
        private LottieAnimatorController rejectedController;
        private int rejectedControllerRevision;
        private int rejectedControllerRetryFrame;
        private LottieAnimatorController failedEntryController;
        private int failedEntryControllerRevision;
        private string failedEntryStateId = string.Empty;
        private LottieAsset failedEntryMotion;
        private LottieBackendPreference failedEntryBackendPreference;
        private Material failedEntryMaterialOverride;
        private LottieLightingMode failedEntryLightingMode;
        private int failedEntryRetryFrame;
        private LottieAnimatorController selectedEmbeddedController;
        private LottieAsset embeddedControllerSourceAsset;
        private ulong stateMachineGeneration;
        private ulong pointerRoutingRevision;
        private bool stateMachinePipelineInProgress;
        private bool stateMachinePipelineRequested;
        private bool stateMachinePipelineRequestedTrustedUserInteraction;
        private bool hasStateBackgroundColor;
        private uint stateBackgroundColor;
        private string lastStateMachineError = string.Empty;
        private PointerRoutingState[] pointerRoutingStates = Array.Empty<PointerRoutingState>();
        private GameObject backgroundObject;
        private Mesh backgroundMesh;
        private MeshRenderer backgroundRenderer;
        private MaterialPropertyBlock backgroundProperties;
        private readonly Vector3[] backgroundVertices = new Vector3[4];
        private readonly Color32[] backgroundVertexColors = new Color32[4];
        private int backgroundAssetWidth = -1;
        private int backgroundAssetHeight = -1;
        private Color32 appliedBackgroundColor;
        private bool hasAppliedBackgroundColor;

        private struct PointerRoutingState
        {
            internal int PointerId;
            internal bool IsTracked;
            internal bool IsOverRenderer;
            internal bool IsCaptured;
            internal bool PressedOverRenderer;
            internal bool PressedTrustedUserInteraction;
            internal Vector2 CompositionPoint;
            internal string HoveredLayerName;
            internal ulong[] CurrentLayerHits;
            internal int[] BoundaryLayerSequence;
        }

        private LottieAnimatorController ActiveController =>
            controller != null ? controller : selectedEmbeddedController;
        private bool IsDotLottieV2Runtime =>
            animatorRuntime != null && animatorRuntime.IsDotLottieV2;

        public event Action<LottieMarker> MarkerReached;
        public event Action<LottieAnimatorState> StateChanged;
        public event Action StateMachineStarted;
        public event Action StateMachineStopped;
        public event Action<string> StateMachineStateEntered;
        public event Action<string> StateMachineStateExited;
        public event Action<LottieStateMachineTransitionEvent> StateMachineTransitioned;
        public event Action<LottieStateMachineInputChange> StateMachineInputChanged;
        public event Action<string> StateMachineEventFired;
        public event Action<string> StateMachineCustomEvent;
        public event Action<LottieOpenUrlRequest> OpenUrlRequested;
        public event Action<LottieOpenUrlRequest> OpenUrlBlocked;
        public event Action<string> StateMachineError;

        public LottieAsset Asset
        {
            get => asset;
            set
            {
                if (asset == value && ActiveController == null)
                    return;
                stateMachineGeneration++;
                ulong generation = stateMachineGeneration;
                if (IsDotLottieV2Runtime &&
                    animatorRuntime.Status != LottieStateMachineStatus.Stopped)
                {
                    StateMachineStopped?.Invoke();
                    if (generation != stateMachineGeneration)
                        return;
                }
                bool leavingControllerMode = ActiveController != null;
                controller = null;
                selectedEmbeddedController = null;
                embeddedControllerSourceAsset = null;
                embeddedStateMachineId = string.Empty;
                animatorRuntime = null;
                animatorRunning = false;
                ResetPointerRouting();
                ResetStateBackground();
                ClearPendingAnimatorEntry();
                ClearAnimatorFailureCaches();
                SetPlaybackAsset(value, leavingControllerMode);
            }
        }

        public LottieAnimatorController Controller
        {
            get => controller;
            set
            {
                if (controller == value)
                    return;
                stateMachineGeneration++;
                ulong generation = stateMachineGeneration;
                if (IsDotLottieV2Runtime &&
                    animatorRuntime.Status != LottieStateMachineStatus.Stopped)
                {
                    StateMachineStopped?.Invoke();
                    if (generation != stateMachineGeneration)
                        return;
                }
                bool shouldPlay = animatorRuntime != null ? animatorRunning : playing;
                controller = value;
                animatorRuntime = null;
                animatorRunning = false;
                ResetPointerRouting();
                ResetStateBackground();
                ClearPendingAnimatorEntry();
                ClearAnimatorFailureCaches();
                playbackRevision++;
                if (controller == null && selectedEmbeddedController != null &&
                    embeddedControllerSourceAsset != null)
                {
                    SetPlaybackAsset(embeddedControllerSourceAsset, true);
                }
                if (!isActiveAndEnabled)
                    return;
                if (Application.isPlaying && ActiveController != null)
                    InitializeAnimator(shouldPlay);
                else
                    Prepare();
            }
        }

        public LottieAnimatorState CurrentState => animatorRuntime?.CurrentState;
        public string CurrentStateName => animatorRuntime?.CurrentState?.Name ?? string.Empty;
        public string CurrentStateId => animatorRuntime?.CurrentState?.Id ?? string.Empty;
        public ReadOnlySpan<LottieAnimatorParameter> AnimatorParameters =>
            ActiveController != null
                ? ActiveController.Parameters
                : ReadOnlySpan<LottieAnimatorParameter>.Empty;

        public bool IsPlaying => playing;
        public bool IsStateMachineRunning =>
            Application.isPlaying && isActiveAndEnabled && animatorRuntime != null && animatorRunning;
        public LottieStateMachineStatus StateMachineStatus =>
            animatorRuntime?.Status ?? LottieStateMachineStatus.Stopped;
        public string ActiveStateMachineId => ActiveController?.MachineId ?? string.Empty;
        public string SelectedEmbeddedStateMachineId => embeddedStateMachineId ?? string.Empty;
        public bool OpenUrlRequiresUserInteraction =>
            (openUrlPolicy ?? (openUrlPolicy = new LottieOpenUrlPolicy())).RequireUserInteraction;
        public int OpenUrlAllowedPatternCount =>
            (openUrlPolicy ?? (openUrlPolicy = new LottieOpenUrlPolicy())).AllowedPatternCount;
        public ReadOnlySpan<string> OpenUrlAllowedPatterns =>
            (openUrlPolicy ?? (openUrlPolicy = new LottieOpenUrlPolicy())).AllowedPatterns;
        public bool HasStateBackgroundColor => hasStateBackgroundColor;
        public uint StateBackgroundColor => stateBackgroundColor;
        public Color BackgroundColor
        {
            get => backgroundColor;
            set
            {
                if (backgroundColor == value)
                    return;
                backgroundColor = value;
                UpdateBackgroundVisual();
            }
        }
        public Color EffectiveBackgroundColor => hasStateBackgroundColor
            ? DecodeRgba(stateBackgroundColor)
            : backgroundColor;
        public string LastStateMachineError => lastStateMachineError ?? string.Empty;
        public float TimeSeconds => timeSeconds;
        public float NormalizedTime => asset != null && asset.DurationSeconds > 0f
            ? Mathf.Clamp01(timeSeconds / asset.DurationSeconds)
            : 0f;
        public bool PlayOnEnable { get => playOnEnable; set => playOnEnable = value; }
        public float Speed { get => speed; set => speed = value; }
        public LottieLoopMode LoopMode
        {
            get => loopMode;
            set
            {
                if (ActiveController != null)
                    return;
                if (loopMode == value)
                    return;
                loopMode = value;
                playbackRevision++;
            }
        }
        public LottieBackendPreference BackendPreference
        {
            get => backendPreference;
            set
            {
                if (backendPreference == value)
                    return;
                backendPreference = value;
                ClearAnimatorEntryFailure();
                playbackRevision++;
                if (isActiveAndEnabled)
                    ReprepareVariantPreservingPlayback();
            }
        }
        public string ActiveThemeId => activeThemeId;
        public ReadOnlySpan<LottieTheme> AvailableThemes =>
            asset != null ? asset.Themes : ReadOnlySpan<LottieTheme>.Empty;
        public ReadOnlySpan<LottieBinding> AvailableBindings =>
            asset != null ? asset.Bindings : ReadOnlySpan<LottieBinding>.Empty;
        public bool Billboard { get => billboard; set => billboard = value; }
        public Material MaterialOverride
        {
            get => materialOverride;
            set
            {
                if (materialOverride == value)
                    return;
                materialOverride = value;
                ClearAnimatorEntryFailure();
                warnedMaterialOverride = null;
                playbackRevision++;
                if (isActiveAndEnabled)
                    ReprepareVariantPreservingPlayback();
            }
        }
        public LottieLightingMode LightingMode
        {
            get => lightingMode;
            set
            {
                if (lightingMode == value)
                    return;
                lightingMode = value;
                ClearAnimatorEntryFailure();
                playbackRevision++;
                if (isActiveAndEnabled)
                    ReprepareVariantPreservingPlayback();
            }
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
                CacheComponents();
                ApplyRendererSettings();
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
                CacheComponents();
                ApplyRendererSettings();
            }
        }
        public RenderPath ActiveRenderPath => backend is ThorVGBackend ? RenderPath.Native : RenderPath.Mesh;
        /// <summary>
        /// Returns the native output texture after completing work currently pending on this
        /// renderer. A previously cached texture is CPU-readable only after LateUpdate (or while
        /// playback is paused); normal GPU rendering remains synchronized by LateUpdate.
        /// </summary>
        public Texture OutputTexture => (backend as ThorVGBackend)?.OutputTexture;
        public int VertexCount => meshFilter != null && meshFilter.sharedMesh != null
            ? meshFilter.sharedMesh.vertexCount
            : 0;

        /// <summary>
        /// Selects an embedded machine by exact manifest id. An explicitly assigned Controller
        /// remains authoritative until it is cleared.
        /// </summary>
        public bool SelectEmbeddedStateMachine(string machineId)
        {
            if (string.IsNullOrEmpty(machineId))
                return false;
            LottieAsset source = embeddedControllerSourceAsset != null
                ? embeddedControllerSourceAsset
                : asset;
            if (source == null)
                return false;
            ReadOnlySpan<LottieAnimatorController> embedded = source.EmbeddedControllers;
            for (var index = 0; index < embedded.Length; index++)
            {
                LottieAnimatorController candidate = embedded[index];
                if (candidate == null || !string.Equals(
                        candidate.MachineId,
                        machineId,
                        StringComparison.Ordinal))
                {
                    continue;
                }
                return SetSelectedEmbeddedController(source, candidate);
            }
            return false;
        }

        public bool LoadEmbeddedStateMachine(string machineId)
        {
            return SelectEmbeddedStateMachine(machineId);
        }

        /// <summary>Selects the manifest initial machine without enabling machines implicitly.</summary>
        public bool SelectInitialEmbeddedStateMachine()
        {
            LottieAsset source = embeddedControllerSourceAsset != null
                ? embeddedControllerSourceAsset
                : asset;
            return source != null && source.InitialEmbeddedController != null &&
                   SetSelectedEmbeddedController(source, source.InitialEmbeddedController);
        }

        public bool LoadInitialEmbeddedStateMachine()
        {
            return SelectInitialEmbeddedStateMachine();
        }

        /// <summary>Returns to explicit-controller or direct-animation precedence.</summary>
        public void ClearEmbeddedStateMachine()
        {
            if (selectedEmbeddedController == null && string.IsNullOrEmpty(embeddedStateMachineId))
                return;
            bool wasActive = controller == null;
            selectedEmbeddedController = null;
            embeddedStateMachineId = string.Empty;
            LottieAsset source = embeddedControllerSourceAsset;
            embeddedControllerSourceAsset = null;
            stateMachineGeneration++;
            ResetPointerRouting();
            ResetStateBackground();
            if (!wasActive)
                return;
            animatorRuntime = null;
            animatorRunning = false;
            ClearPendingAnimatorEntry();
            ClearAnimatorFailureCaches();
            if (source != null)
                SetPlaybackAsset(source, true);
        }

        public bool StartStateMachine()
        {
            stateMachineGeneration++;
            if (ActiveController == null || !EnsureAnimatorRuntime())
                return false;
            if (!IsDotLottieV2Runtime)
            {
                Play();
                return true;
            }
            return StartDotLottieStateMachine(true);
        }

        public void StopStateMachine()
        {
            stateMachineGeneration++;
            StopDotLottieStateMachine(true);
        }

        /// <summary>
        /// Replaces the URL request policy atomically. Patterns are validated before the active
        /// policy changes, so a failed update retains the last valid configuration.
        /// </summary>
        public bool ConfigureOpenUrlPolicy(
            bool requireUserInteraction,
            string[] allowedPatterns,
            out string failure)
        {
            var candidate = new LottieOpenUrlPolicy();
            if (!candidate.TryConfigure(requireUserInteraction, allowedPatterns, out failure))
                return false;
            openUrlPolicy = candidate;
            return true;
        }

        public bool OverrideState(string stateName, bool evaluateTransitions = false)
        {
            stateMachineGeneration++;
            if (!EnsureAnimatorRuntime() || !IsDotLottieV2Runtime ||
                string.IsNullOrEmpty(stateName) ||
                animatorRuntime.Status == LottieStateMachineStatus.Tweening)
            {
                return false;
            }
            LottieAnimatorState state = ActiveController.FindStateByName(stateName);
            if (state == null || !TryEnterDotLottieState(state, null, false, false))
                return false;
            return !evaluateTransitions || RunDotLottiePipeline(stateMachineGeneration);
        }

        public bool OverrideCurrentState(string stateName, bool evaluateTransitions = false)
        {
            return OverrideState(stateName, evaluateTransitions);
        }

        public bool SetNumericInput(string inputName, double value)
        {
            stateMachineGeneration++;
            if (!EnsureAnimatorRuntime() || !IsDotLottieV2Runtime ||
                !animatorRuntime.SetNumeric(inputName, value, out LottieStateMachineInputChange change))
            {
                return false;
            }
            ulong generation = stateMachineGeneration;
            ulong revision = playbackRevision;
            if (!NotifyInputChange(change, generation, revision))
                return true;
            RunDotLottiePipeline(generation);
            return true;
        }

        public bool TryGetNumericInput(string inputName, out double value)
        {
            if (EnsureAnimatorRuntime() && IsDotLottieV2Runtime)
                return animatorRuntime.TryGetNumeric(inputName, out value);
            value = 0d;
            return false;
        }

        public bool SetStringInput(string inputName, string value)
        {
            stateMachineGeneration++;
            if (!EnsureAnimatorRuntime() || !IsDotLottieV2Runtime ||
                !animatorRuntime.SetString(inputName, value, out LottieStateMachineInputChange change))
            {
                return false;
            }
            ulong generation = stateMachineGeneration;
            ulong revision = playbackRevision;
            if (!NotifyInputChange(change, generation, revision))
                return true;
            RunDotLottiePipeline(generation);
            return true;
        }

        public bool TryGetStringInput(string inputName, out string value)
        {
            if (EnsureAnimatorRuntime() && IsDotLottieV2Runtime)
                return animatorRuntime.TryGetString(inputName, out value);
            value = string.Empty;
            return false;
        }

        public bool SetBooleanInput(string inputName, bool value)
        {
            stateMachineGeneration++;
            if (!EnsureAnimatorRuntime() || !IsDotLottieV2Runtime ||
                !animatorRuntime.SetBoolean(
                    inputName,
                    value,
                    out LottieStateMachineInputChange change))
            {
                return false;
            }
            ulong generation = stateMachineGeneration;
            ulong revision = playbackRevision;
            if (!NotifyInputChange(change, generation, revision))
                return true;
            RunDotLottiePipeline(generation);
            return true;
        }

        public bool TryGetBooleanInput(string inputName, out bool value)
        {
            if (EnsureAnimatorRuntime() && IsDotLottieV2Runtime)
                return animatorRuntime.TryGetBoolean(inputName, out value);
            value = false;
            return false;
        }

        public bool FireEvent(string inputName)
        {
            stateMachineGeneration++;
            if (!EnsureAnimatorRuntime() || !IsDotLottieV2Runtime ||
                !animatorRuntime.FireEvent(inputName))
            {
                return false;
            }
            ulong generation = stateMachineGeneration;
            ulong revision = playbackRevision;
            StateMachineEventFired?.Invoke(inputName);
            if (!HasStateMachineAuthority(generation, revision))
                return true;
            RunDotLottiePipeline(generation);
            return true;
        }

        /// <summary>
        /// Posts an exact host-routed pointer interaction in composition coordinates. Layer-scoped
        /// interactions run only when exactLayerName is supplied with matching casing.
        /// </summary>
        public bool PostStateMachineEvent(
            LottieAnimatorInteractionType type,
            Vector2 compositionPoint,
            string exactLayerName = null)
        {
            stateMachineGeneration++;
            if (!EnsureAnimatorRuntime() || !IsDotLottieV2Runtime ||
                type == LottieAnimatorInteractionType.OnComplete ||
                type == LottieAnimatorInteractionType.OnLoopComplete ||
                float.IsNaN(compositionPoint.x) || float.IsInfinity(compositionPoint.x) ||
                float.IsNaN(compositionPoint.y) || float.IsInfinity(compositionPoint.y))
            {
                return false;
            }
            return ExecuteDotLottieInteractions(
                type,
                exactLayerName,
                null,
                stateMachineGeneration);
        }

        /// <summary>
        /// Routes a host pointer in animation composition coordinates. The renderer owns
        /// capture and exact layer enter/exit state. Host-routed events are intentionally not
        /// treated as trusted operating-system gestures for URL authorization.
        /// </summary>
        public bool PostStateMachinePointer(
            int pointerId,
            LottiePointerPhase phase,
            Vector2 compositionPoint,
            bool isOverRenderer)
        {
            return PostStateMachinePointerInternal(
                pointerId,
                phase,
                compositionPoint,
                isOverRenderer,
                false);
        }

        /// <summary>
        /// Projects a world-space ray onto the animation plane and returns top-left-origin
        /// composition coordinates. The transform conversion supports rotation, non-uniform
        /// scale, and mirrored axes.
        /// </summary>
        public bool TryProjectPointerRay(Ray worldRay, out Vector2 compositionPoint)
        {
            compositionPoint = default;
            if (asset == null || asset.Width <= 0 || asset.Height <= 0 ||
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
                localPoint.x * 100f + asset.Width * 0.5f,
                asset.Height * 0.5f - localPoint.y * 100f);
            return IsFinite(compositionPoint);
        }

        internal bool PostTrustedStateMachinePointer(
            int pointerId,
            LottiePointerPhase phase,
            Vector2 compositionPoint,
            bool isOverRenderer)
        {
            return PostStateMachinePointerInternal(
                pointerId,
                phase,
                compositionPoint,
                isOverRenderer,
                true);
        }

        /// <summary>
        /// Reads the currently evaluated value for a stable property id on the managed backend.
        /// Encoded static and topology-stable morph geometry/style channels also drive the
        /// managed render directly; channels outside those bounded lanes retain baked rendering.
        /// </summary>
        public bool TryGetEvaluatedProperty(ulong propertyId, out Vector4 value)
        {
            if (backend is ManagedMeshBackend managed)
                return managed.TryGetEvaluatedProperty(propertyId, out value);
            value = default;
            return false;
        }

        internal MeshFilter MeshFilter => meshFilter;
        internal MeshRenderer MeshRenderer => meshRenderer;
        internal LottieAnimatorController DebugController => ActiveController;
        internal LottieAnimatorTransition DebugActiveTransition => animatorRuntime?.TweenTransition;
        internal string DebugTweenTargetStateName =>
            animatorRuntime?.TweenTargetState?.Name ?? string.Empty;

        private void Awake()
        {
            CacheComponents();
            RestoreEmbeddedStateMachineSelection();
        }

        private void OnEnable()
        {
            CacheComponents();
            RestoreEmbeddedStateMachineSelection();
            ApplyRendererSettings();
            if (Application.isPlaying && ActiveController != null)
            {
                bool shouldPlay = animatorRuntime != null &&
                                  animatorRuntime.Controller == ActiveController &&
                                  animatorRuntime.ControllerRevision == ActiveController.Revision
                    ? animatorRunning
                    : playOnEnable;
                InitializeAnimator(shouldPlay);
            }
            else
            {
                Prepare();
                if (Application.isPlaying && playOnEnable)
                    Play();
            }
            UpdateBackgroundVisual();
        }

        private void OnDisable()
        {
            stateMachineGeneration++;
            if (IsDotLottieV2Runtime &&
                animatorRuntime.Status != LottieStateMachineStatus.Stopped)
            {
                StateMachineStopped?.Invoke();
            }
            playbackRevision++;
            playing = false;
            animatorRunning = false;
            animatorRuntime = null;
            ResetPointerRouting();
            hasStateBackgroundColor = false;
            stateBackgroundColor = 0u;
            ClearPendingAnimatorEntry();
            ClearAnimatorFailureCaches();
            ReleaseBackend();
            ReleasePreparedMaterial();
            ReleaseBackgroundVisual();
        }

        private void OnDestroy()
        {
            stateMachineGeneration++;
            if (IsDotLottieV2Runtime &&
                animatorRuntime.Status != LottieStateMachineStatus.Stopped)
            {
                StateMachineStopped?.Invoke();
            }
            playbackRevision++;
            animatorRunning = false;
            animatorRuntime = null;
            ResetPointerRouting();
            hasStateBackgroundColor = false;
            stateBackgroundColor = 0u;
            ClearPendingAnimatorEntry();
            ClearAnimatorFailureCaches();
            ReleaseBackend();
            ReleasePreparedMaterial();
            ReleaseBackgroundVisual();
        }

        private void Update()
        {
            if (!Application.isPlaying)
                return;

            if (ActiveController != null && !EnsureAnimatorRuntime())
                return;
            if (animatorRuntime != null && !animatorRunning)
                return;
            if (asset == null || backend == null)
                return;
            if (IsDotLottieV2Runtime &&
                animatorRuntime.Status == LottieStateMachineStatus.Tweening)
            {
                Advance(Time.deltaTime);
                return;
            }
            if (!playing)
            {
                if (IsDotLottieV2Runtime)
                    RunDotLottiePipeline(stateMachineGeneration);
                else
                    EvaluateAnimatorTransition(NormalizedTime, 0f, pingPongForward, true);
                return;
            }

            float stateSpeed = IsDotLottieV2Runtime
                ? (float)animatorRuntime.EffectivePlaybackSpeed
                : animatorRuntime?.CurrentState?.Speed ?? 1f;
            float deltaSeconds = Time.deltaTime * speed * stateSpeed;
            if (deltaSeconds == 0f)
            {
                EvaluateAnimatorTransition(NormalizedTime, 0f, pingPongForward, true);
                return;
            }

            var native = backend as ThorVGBackend;
            native?.BeginDeferredEvaluation();
            try
            {
                Advance(deltaSeconds);
            }
            finally
            {
                native?.EndDeferredEvaluation();
            }
        }

        private void LateUpdate()
        {
            if (backend is ThorVGBackend native)
                native.CompletePendingEvaluation();

            if (!billboard)
                return;

            Camera mainCamera = Camera.main;
            if (mainCamera == null)
                return;
            var cameraTransform = mainCamera.transform;
            transform.rotation = Quaternion.LookRotation(cameraTransform.forward, cameraTransform.up);
        }

        private void OnValidate()
        {
            CacheComponents();
            if (!Application.isPlaying && embeddedControllerSourceAsset != null &&
                embeddedControllerSourceAsset != asset)
            {
                selectedEmbeddedController = null;
                embeddedControllerSourceAsset = null;
                embeddedStateMachineId = string.Empty;
            }
            RestoreEmbeddedStateMachineSelection();
            ApplyRendererSettings();
            if (!Application.isPlaying)
            {
                if (isActiveAndEnabled)
                    Prepare();
                return;
            }

            if (ActiveController == null)
            {
                bool hadAnimatorState = animatorRuntime != null || rejectedController != null ||
                                        failedEntryController != null || pendingAnimatorEntry;
                if (hadAnimatorState)
                {
                    animatorRuntime = null;
                    animatorRunning = false;
                    ClearPendingAnimatorEntry();
                    ClearAnimatorFailureCaches();
                    playbackRevision++;
                }
                if (isActiveAndEnabled && (hadAnimatorState || preparedAsset != asset))
                    Prepare();
                return;
            }

            if (!isActiveAndEnabled)
                return;

            if (animatorRuntime == null || animatorRuntime.Controller != ActiveController ||
                animatorRuntime.ControllerRevision != ActiveController.Revision)
            {
                InitializeAnimator(animatorRuntime != null ? animatorRunning : playOnEnable);
            }
        }

        public void Play()
        {
            if (ActiveController != null)
            {
                animatorRunning = true;
                if (!EnsureAnimatorRuntime() || !isActiveAndEnabled)
                {
                    playbackRevision++;
                    return;
                }
                if (IsDotLottieV2Runtime)
                {
                    stateMachineGeneration++;
                    if (animatorRuntime.Status == LottieStateMachineStatus.Stopped)
                    {
                        StartDotLottieStateMachine(true);
                        return;
                    }
                    if (animatorRuntime.Status == LottieStateMachineStatus.Tweening)
                    {
                        animatorRuntime.TweenResumePlaying = true;
                        playbackRevision++;
                        return;
                    }
                }
            }
            if (asset == null || !asset.IsValid)
                return;
            if (segmentEnd <= segmentStart)
            {
                segmentStart = 0f;
                segmentEnd = asset.DurationSeconds;
            }
            playing = true;
            if (ActiveController != null)
                animatorRunning = true;
            playbackRevision++;
        }

        public void Pause()
        {
            playing = false;
            if (ActiveController != null)
            {
                if (IsDotLottieV2Runtime)
                {
                    stateMachineGeneration++;
                    if (animatorRuntime.Status == LottieStateMachineStatus.Tweening)
                        animatorRuntime.TweenResumePlaying = false;
                }
                else
                {
                    animatorRunning = false;
                }
            }
            playbackRevision++;
        }

        public void Stop()
        {
            if (IsDotLottieV2Runtime)
            {
                stateMachineGeneration++;
                StopDotLottieStateMachine(true);
                return;
            }
            playing = false;
            if (ActiveController != null)
                animatorRunning = false;
            pingPongForward = true;
            playbackRevision++;
            SeekSeconds(segmentStart);
        }

        public void SeekSeconds(float seconds)
        {
            if (asset == null || float.IsNaN(seconds) || float.IsInfinity(seconds))
                return;
            timeSeconds = Mathf.Clamp(seconds, 0f, asset.DurationSeconds);
            if (ActiveController != null && pendingAnimatorEntry && asset.DurationSeconds > 0f)
                pendingAnimatorNormalizedTime = timeSeconds / asset.DurationSeconds;
            playbackRevision++;
            backend?.Evaluate(timeSeconds);
        }

        public void SeekFrame(float frame)
        {
            if (asset == null || asset.FrameRate <= 0f ||
                float.IsNaN(frame) || float.IsInfinity(frame))
                return;
            SeekSeconds((frame - asset.InFrame) / asset.FrameRate);
        }

        public void SeekNormalized(float normalized)
        {
            if (asset == null || float.IsNaN(normalized) || float.IsInfinity(normalized))
                return;
            SeekSeconds(Mathf.Clamp01(normalized) * asset.DurationSeconds);
        }

        public void PlaySegment(float startSeconds, float endSeconds)
        {
            if (asset == null ||
                float.IsNaN(startSeconds) || float.IsInfinity(startSeconds) ||
                float.IsNaN(endSeconds) || float.IsInfinity(endSeconds))
                return;
            segmentStart = Mathf.Clamp(startSeconds, 0f, asset.DurationSeconds);
            segmentEnd = Mathf.Clamp(endSeconds, segmentStart, asset.DurationSeconds);
            pingPongForward = true;
            SeekSeconds(segmentStart);
            if (segmentEnd <= segmentStart)
            {
                playing = false;
                return;
            }
            Play();
        }

        public bool PlayMarker(string markerName)
        {
            if (asset == null || string.IsNullOrEmpty(markerName))
                return false;

            var markers = asset.Markers;
            for (var i = 0; i < markers.Length; i++)
            {
                if (!string.Equals(markers[i].Name, markerName, StringComparison.Ordinal))
                    continue;
                PlaySegment(markers[i].TimeSeconds, markers[i].TimeSeconds + markers[i].DurationSeconds);
                return true;
            }
            return false;
        }

        /// <summary>Uses the same stable name hash for controller states and parameters.</summary>
        public static int StringToHash(string value)
        {
            return LottieAnimatorController.StringToHash(value);
        }

        public bool HasState(string stateName)
        {
            return ActiveController != null && ActiveController.HasState(stateName);
        }

        public bool HasState(int stateNameHash)
        {
            return ActiveController != null && ActiveController.HasState(stateNameHash);
        }

        public bool IsInState(string stateName)
        {
            return animatorRuntime?.CurrentState != null &&
                   string.Equals(
                       animatorRuntime.CurrentState.Name,
                       stateName,
                       StringComparison.Ordinal);
        }

        public bool IsInState(int stateNameHash)
        {
            return animatorRuntime?.CurrentState != null &&
                   StringToHash(animatorRuntime.CurrentState.Name) == stateNameHash;
        }

        public bool Play(string stateName, float normalizedTime = float.NegativeInfinity)
        {
            bool useStateStart = float.IsNegativeInfinity(normalizedTime);
            if (!EnsureAnimatorRuntime() || string.IsNullOrEmpty(stateName) ||
                float.IsNaN(normalizedTime) ||
                float.IsInfinity(normalizedTime) && !useStateStart)
            {
                return false;
            }
            LottieAnimatorState state = ActiveController.FindStateByName(stateName);
            return state != null && TryEnterAnimatorState(
                state,
                useStateStart ? StateEntryNormalizedTime(state) : normalizedTime,
                true);
        }

        public bool Play(int stateNameHash, float normalizedTime = float.NegativeInfinity)
        {
            bool useStateStart = float.IsNegativeInfinity(normalizedTime);
            if (!EnsureAnimatorRuntime() || float.IsNaN(normalizedTime) ||
                float.IsInfinity(normalizedTime) && !useStateStart)
            {
                return false;
            }
            LottieAnimatorState state = ActiveController.FindStateByHash(stateNameHash);
            return state != null && TryEnterAnimatorState(
                state,
                useStateStart ? StateEntryNormalizedTime(state) : normalizedTime,
                true);
        }

        public bool SetFloat(string parameterName, float value)
        {
            return EnsureAnimatorRuntime() && animatorRuntime.SetFloat(parameterName, value);
        }

        public bool SetFloat(int parameterNameHash, float value)
        {
            return EnsureAnimatorRuntime() && animatorRuntime.SetFloat(parameterNameHash, value);
        }

        public bool TryGetFloat(string parameterName, out float value)
        {
            if (EnsureAnimatorRuntime())
                return animatorRuntime.TryGetFloat(parameterName, out value);
            value = 0f;
            return false;
        }

        public bool TryGetFloat(int parameterNameHash, out float value)
        {
            if (EnsureAnimatorRuntime())
                return animatorRuntime.TryGetFloat(parameterNameHash, out value);
            value = 0f;
            return false;
        }

        public bool SetInteger(string parameterName, int value)
        {
            return EnsureAnimatorRuntime() && animatorRuntime.SetInteger(parameterName, value);
        }

        public bool SetInteger(int parameterNameHash, int value)
        {
            return EnsureAnimatorRuntime() && animatorRuntime.SetInteger(parameterNameHash, value);
        }

        public bool TryGetInteger(string parameterName, out int value)
        {
            if (EnsureAnimatorRuntime())
                return animatorRuntime.TryGetInteger(parameterName, out value);
            value = 0;
            return false;
        }

        public bool TryGetInteger(int parameterNameHash, out int value)
        {
            if (EnsureAnimatorRuntime())
                return animatorRuntime.TryGetInteger(parameterNameHash, out value);
            value = 0;
            return false;
        }

        public bool SetBool(string parameterName, bool value)
        {
            return EnsureAnimatorRuntime() && animatorRuntime.SetBool(parameterName, value);
        }

        public bool SetBool(int parameterNameHash, bool value)
        {
            return EnsureAnimatorRuntime() && animatorRuntime.SetBool(parameterNameHash, value);
        }

        public bool TryGetBool(string parameterName, out bool value)
        {
            if (EnsureAnimatorRuntime())
                return animatorRuntime.TryGetBool(parameterName, out value);
            value = false;
            return false;
        }

        public bool TryGetBool(int parameterNameHash, out bool value)
        {
            if (EnsureAnimatorRuntime())
                return animatorRuntime.TryGetBool(parameterNameHash, out value);
            value = false;
            return false;
        }

        public bool SetTrigger(string parameterName)
        {
            return EnsureAnimatorRuntime() && animatorRuntime.SetTrigger(parameterName);
        }

        public bool SetTrigger(int parameterNameHash)
        {
            return EnsureAnimatorRuntime() && animatorRuntime.SetTrigger(parameterNameHash);
        }

        public bool ResetTrigger(string parameterName)
        {
            return EnsureAnimatorRuntime() && animatorRuntime.ResetTrigger(parameterName);
        }

        public bool ResetTrigger(int parameterNameHash)
        {
            return EnsureAnimatorRuntime() && animatorRuntime.ResetTrigger(parameterNameHash);
        }

        /// <summary>
        /// Applies a compatible dotLottie theme immediately. Returns false without changing output
        /// when the assigned animation does not declare the requested case-sensitive theme id.
        /// </summary>
        public bool SetTheme(string themeId)
        {
            if (asset == null || !asset.IsValid || string.IsNullOrEmpty(themeId) ||
                !asset.HasTheme(themeId))
            {
                return false;
            }
            if (string.Equals(activeThemeId, themeId, StringComparison.Ordinal))
                return true;

            activeThemeId = themeId;
            ReprepareVariantPreservingPlayback();
            return true;
        }

        /// <summary>Restores the animation's unthemed slot values.</summary>
        public void ClearTheme()
        {
            if (string.IsNullOrEmpty(activeThemeId))
                return;
            activeThemeId = string.Empty;
            ReprepareVariantPreservingPlayback();
        }

        public bool TrySetBinding(string bindingId, float value)
        {
            return TrySetNumericBinding(bindingId, LottieBindingValueKind.Number, new Vector4(value, 0f, 0f, 0f));
        }

        public bool TrySetBinding(string bindingId, Vector2 value)
        {
            return TrySetNumericBinding(bindingId, LottieBindingValueKind.Vector2, new Vector4(value.x, value.y, 0f, 0f));
        }

        public bool TrySetBinding(string bindingId, Vector3 value)
        {
            return TrySetNumericBinding(bindingId, LottieBindingValueKind.Vector3, new Vector4(value.x, value.y, value.z, 0f));
        }

        public bool TrySetBinding(string bindingId, Vector4 value)
        {
            return TrySetNumericBinding(bindingId, LottieBindingValueKind.Vector4, value);
        }

        public bool TrySetBinding(string bindingId, Color value)
        {
            return TrySetNumericBinding(
                bindingId,
                LottieBindingValueKind.Vector4,
                new Vector4(value.r, value.g, value.b, value.a));
        }

        public bool TrySetBinding(string bindingId, bool value)
        {
            int index = FindBinding(bindingId, LottieBindingValueKind.Boolean);
            if (index < 0)
                return false;
            bool previousValue = bindingBooleanValues[index];
            byte previousAssigned = assignedBindings[index];
            bindingBooleanValues[index] = value;
            assignedBindings[index] = 1;
            if (ApplyBindingState())
                return true;

            bindingBooleanValues[index] = previousValue;
            assignedBindings[index] = previousAssigned;
            ApplyBindingState();
            return false;
        }

        public bool TrySetText(string bindingId, string value)
        {
            int index = FindBinding(bindingId, LottieBindingValueKind.Text);
            if (index < 0 || value == null ||
                !LottieUnicode.TryValidate(value, out _) ||
                !HasDynamicTextLayer(asset.GetTextPlan(activeThemeId), bindingId))
            {
                return false;
            }
            string previousValue = bindingTextValues[index];
            byte previousAssigned = assignedBindings[index];
            bindingTextValues[index] = value;
            assignedBindings[index] = 1;
            playbackRevision++;
            if (TryReloadRuntimeText(out string failure, out bool attemptedReprepare))
                return true;

            bindingTextValues[index] = previousValue;
            assignedBindings[index] = previousAssigned;
            RestoreRuntimeTextAfterFailedReload(attemptedReprepare);
            Debug.LogWarning($"Lottie text update failed: {failure}", this);
            return false;
        }

        public bool ResetBinding(string bindingId)
        {
            int index = FindBinding(bindingId, null);
            if (index < 0)
                return false;
            if (asset.Bindings[index].ValueKind == LottieBindingValueKind.Text)
            {
                if (assignedBindings[index] == 0)
                    return true;
                byte previousAssigned = assignedBindings[index];
                assignedBindings[index] = 0;
                playbackRevision++;
                if (TryReloadRuntimeText(out string failure, out bool attemptedReprepare))
                    return true;
                assignedBindings[index] = previousAssigned;
                RestoreRuntimeTextAfterFailedReload(attemptedReprepare);
                Debug.LogWarning($"Lottie text reset failed: {failure}", this);
                return false;
            }
            byte previousNonTextAssigned = assignedBindings[index];
            assignedBindings[index] = 0;
            if (ApplyBindingState())
                return true;

            assignedBindings[index] = previousNonTextAssigned;
            ApplyBindingState();
            return false;
        }

        public void ResetBindings()
        {
            if (assignedBindings.Length == 0)
                return;
            byte[] previous = (byte[])assignedBindings.Clone();
            bool rebuildText = HasAssignedRuntimeText();
            Array.Clear(assignedBindings, 0, assignedBindings.Length);
            if (!rebuildText || backend is not ThorVGBackend)
            {
                if (ApplyBindingState())
                    return;
                Array.Copy(previous, assignedBindings, assignedBindings.Length);
                ApplyBindingState();
                return;
            }
            playbackRevision++;
            if (TryReloadRuntimeText(out string failure, out bool attemptedReprepare))
                return;
            Array.Copy(previous, assignedBindings, assignedBindings.Length);
            RestoreRuntimeTextAfterFailedReload(attemptedReprepare);
            Debug.LogWarning($"Lottie text reset failed: {failure}", this);
        }

        /// <summary>Advances playback without reading Unity time; useful for deterministic callers and tests.</summary>
        public void Advance(float deltaSeconds)
        {
            if (advanceInProgress || float.IsNaN(deltaSeconds) || float.IsInfinity(deltaSeconds))
                return;
            if (ActiveController != null && !EnsureAnimatorRuntime())
                return;
            if (IsDotLottieV2Runtime)
            {
                AdvanceDotLottie(deltaSeconds);
                return;
            }
            if (asset == null || backend == null)
                return;
            if (deltaSeconds == 0f)
            {
                EvaluateAnimatorTransition(
                    NormalizedTime,
                    0f,
                    pingPongForward,
                    animatorRuntime != null ? animatorRunning : playing);
                return;
            }

            advanceInProgress = true;
            try
            {
                var start = segmentStart;
                var end = segmentEnd;
                if (end <= start)
                    return;

                var previous = Mathf.Clamp(timeSeconds, start, end);
                float previousNormalizedTime = asset.DurationSeconds > 0f
                    ? Mathf.Clamp01(previous / asset.DurationSeconds)
                    : 0f;
                var initialPingPongForward = pingPongForward;
                bool shouldContinuePlaying = animatorRuntime != null
                    ? animatorRunning
                    : playing;
                float next;
                switch (loopMode)
                {
                    case LottieLoopMode.Once:
                        next = Mathf.Clamp(previous + deltaSeconds, start, end);
                        if (deltaSeconds > 0f
                                ? previous + deltaSeconds >= end
                                : previous + deltaSeconds <= start)
                        {
                            playing = false;
                        }
                        break;
                    case LottieLoopMode.Loop:
                        next = Repeat(previous, deltaSeconds, start, end);
                        break;
                    case LottieLoopMode.PingPong:
                        next = Reflect(previous, deltaSeconds, start, end);
                        break;
                    default:
                        return;
                }

                timeSeconds = Mathf.Clamp(next, start, end);
                backend.Evaluate(timeSeconds);
                playbackRevision++;
                var expectedRevision = playbackRevision;
                bool playbackUnchanged;

                switch (loopMode)
                {
                    case LottieLoopMode.Once:
                        playbackUnchanged = RaiseMarkers(
                            previous,
                            next,
                            deltaSeconds > 0f,
                            expectedRevision);
                        break;
                    case LottieLoopMode.Loop:
                        playbackUnchanged = RaiseLoopMarkers(
                            previous,
                            deltaSeconds,
                            start,
                            end,
                            expectedRevision);
                        break;
                    case LottieLoopMode.PingPong:
                        playbackUnchanged = RaisePingPongMarkers(
                            previous,
                            deltaSeconds,
                            start,
                            end,
                            initialPingPongForward,
                            expectedRevision);
                        break;
                    default:
                        playbackUnchanged = false;
                        break;
                }

                bool transitioned = playbackUnchanged && playbackRevision == expectedRevision &&
                    EvaluateAnimatorTransition(
                        previousNormalizedTime,
                        deltaSeconds,
                        initialPingPongForward,
                        shouldContinuePlaying);
                if (!transitioned && animatorRuntime != null)
                {
                    animatorForward = loopMode == LottieLoopMode.PingPong
                        ? deltaSeconds > 0f ? pingPongForward : !pingPongForward
                        : deltaSeconds > 0f;
                }
            }
            finally
            {
                advanceInProgress = false;
            }
        }

        private void AdvanceDotLottie(float deltaSeconds)
        {
            if (!IsDotLottieV2Runtime || advanceInProgress)
                return;
            advanceInProgress = true;
            try
            {
                if (animatorRuntime.Status == LottieStateMachineStatus.Tweening)
                {
                    AdvanceDotLottieTween(deltaSeconds);
                    return;
                }
                if (animatorRuntime.Status == LottieStateMachineStatus.Stopped ||
                    asset == null || backend == null)
                {
                    return;
                }
                if (deltaSeconds == 0f || !playing)
                {
                    RunDotLottiePipeline(stateMachineGeneration);
                    return;
                }

                LottieAnimatorState state = animatorRuntime.CurrentState;
                if (state == null || state.Kind != LottieAnimatorStateKind.Playback ||
                    segmentEnd <= segmentStart)
                {
                    return;
                }

                float remaining = Mathf.Abs(deltaSeconds);
                bool callerForward = deltaSeconds > 0f;
                bool forward = callerForward
                    ? animatorRuntime.PlaybackForward
                    : !animatorRuntime.PlaybackForward;
                LottieAnimatorPlaybackMode mode = state.HasPlaybackMode
                    ? state.PlaybackMode
                    : LottieAnimatorPlaybackMode.Forward;
                bool bounce = mode == LottieAnimatorPlaybackMode.Bounce ||
                              mode == LottieAnimatorPlaybackMode.ReverseBounce;
                bool initialForward = DotLottieInitialDirection(state);
                var traversals = 0;

                while (remaining > 0f)
                {
                    if (traversals++ >= MaxMarkerTraversalsPerAdvance)
                    {
                        ReportStateMachineError(
                            $"State machine '{ActiveStateMachineId}' exceeded " +
                            $"{MaxMarkerTraversalsPerAdvance} playback boundaries in one Advance call.");
                        break;
                    }

                    float previous = timeSeconds;
                    float boundary = forward ? segmentEnd : segmentStart;
                    float distance = Mathf.Abs(boundary - previous);
                    if (remaining < distance)
                    {
                        timeSeconds = previous + (forward ? remaining : -remaining);
                        backend.Evaluate(timeSeconds);
                        playbackRevision++;
                        ulong expectedRevision = playbackRevision;
                        RaiseMarkers(previous, timeSeconds, forward, expectedRevision);
                        remaining = 0f;
                        break;
                    }

                    timeSeconds = boundary;
                    backend.Evaluate(timeSeconds);
                    playbackRevision++;
                    ulong markerRevision = playbackRevision;
                    if (!RaiseMarkers(previous, boundary, forward, markerRevision))
                        break;
                    remaining = Mathf.Max(0f, remaining - distance);

                    bool cycleComplete;
                    if (bounce)
                    {
                        forward = !forward;
                        cycleComplete = forward == initialForward;
                    }
                    else
                    {
                        cycleComplete = true;
                    }

                    if (!cycleComplete)
                        continue;

                    LottieAnimatorState completionState = animatorRuntime.CurrentState;
                    bool loop = completionState.HasLoop && completionState.Loop;
                    if (loop)
                    {
                        animatorRuntime.IncrementCompletedLoops();
                        if (!ExecuteDotLottieInteractions(
                                LottieAnimatorInteractionType.OnLoopComplete,
                                null,
                                completionState.Name,
                                stateMachineGeneration))
                        {
                            break;
                        }
                        if (animatorRuntime.CurrentState != completionState ||
                            animatorRuntime.Status == LottieStateMachineStatus.Tweening)
                        {
                            break;
                        }
                    }

                    bool finiteComplete = loop && completionState.HasLoopCount &&
                                          animatorRuntime.CompletedLoops >=
                                          completionState.LoopCount;
                    if (!loop || finiteComplete)
                    {
                        playing = false;
                        if (!ExecuteDotLottieInteractions(
                                LottieAnimatorInteractionType.OnComplete,
                                null,
                                completionState.Name,
                                stateMachineGeneration))
                        {
                            break;
                        }
                        remaining = 0f;
                        break;
                    }

                    if (!bounce)
                    {
                        timeSeconds = forward ? segmentStart : segmentEnd;
                        backend.Evaluate(timeSeconds);
                        playbackRevision++;
                        if (!RaiseMarkersAt(timeSeconds, playbackRevision))
                            break;
                    }
                }

                animatorRuntime.PlaybackForward = callerForward ? forward : !forward;
                if (animatorRuntime.CurrentState == state &&
                    animatorRuntime.Status == LottieStateMachineStatus.Running)
                {
                    RunDotLottiePipeline(stateMachineGeneration);
                }
            }
            finally
            {
                advanceInProgress = false;
            }
        }

        private void AdvanceDotLottieTween(float deltaSeconds)
        {
            if (asset == null || backend == null ||
                !animatorRuntime.AdvanceTween(
                    Mathf.Max(0f, deltaSeconds),
                    out float tweenTime,
                    out bool completed))
            {
                return;
            }
            timeSeconds = Mathf.Clamp(tweenTime, 0f, asset.DurationSeconds);
            backend.Evaluate(timeSeconds);
            playbackRevision++;
            if (!completed)
                return;

            float targetTime = animatorRuntime.TweenToSeconds;
            LottieAnimatorState target = animatorRuntime.CompleteTween();
            if (target == null || !TryGetDotLottieSegment(
                    target,
                    asset,
                    out segmentStart,
                    out segmentEnd,
                    out _))
            {
                ReportStateMachineError(
                    $"State machine '{ActiveStateMachineId}' could not complete its tween target.");
                StopDotLottieStateMachine(true);
                return;
            }

            pingPongForward = animatorRuntime.PlaybackForward;
            animatorForward = animatorRuntime.PlaybackForward;
            playing = animatorRuntime.TweenResumePlaying &&
                      target.HasAutoplay && target.Autoplay;
            animatorRunning = true;
            hasStateBackgroundColor = target.HasBackgroundColor;
            stateBackgroundColor = target.BackgroundColor;
            UpdateBackgroundVisual();
            ulong generation = stateMachineGeneration;
            if (!NotifyStateEnter(target, generation))
                return;
            if (!ExecuteDotLottieActions(target.EntryActions, generation, out _))
                return;

            // dotlottie-rs enters the target first and then synchronizes the exact tween frame.
            timeSeconds = Mathf.Clamp(targetTime, segmentStart, segmentEnd);
            backend?.Evaluate(timeSeconds);
            playbackRevision++;
            ApplyDotLottieFinal(target, generation);
            if (generation == stateMachineGeneration &&
                animatorRuntime.Status != LottieStateMachineStatus.Tweening)
            {
                RunDotLottiePipeline(generation);
            }
        }

        private void SetPlaybackAsset(LottieAsset value, bool forcePrepare = false)
        {
            if (asset == value && !forcePrepare)
                return;
            asset = value;
            playbackRevision++;
            if (isActiveAndEnabled)
                Prepare();
        }

        private void ClearPendingAnimatorEntry()
        {
            pendingAnimatorEntry = false;
            pendingAnimatorNormalizedTime = 0f;
        }

        private bool IsRejectedControllerDeferred()
        {
            return rejectedController == ActiveController &&
                   rejectedControllerRevision == ActiveController.Revision &&
                   Time.frameCount < rejectedControllerRetryFrame;
        }

        private void ClearRejectedController()
        {
            rejectedController = null;
            rejectedControllerRevision = 0;
            rejectedControllerRetryFrame = 0;
        }

        private bool IsAnimatorEntryFailureMatch(LottieAnimatorState state)
        {
            return state != null && failedEntryController == ActiveController &&
                   failedEntryControllerRevision == ActiveController.Revision &&
                   string.Equals(failedEntryStateId, state.Id, StringComparison.Ordinal) &&
                   failedEntryMotion == state.Motion &&
                   failedEntryBackendPreference == backendPreference &&
                   failedEntryMaterialOverride == materialOverride &&
                   failedEntryLightingMode == lightingMode;
        }

        private bool IsAnimatorEntryFailureDeferred(LottieAnimatorState state)
        {
            return IsAnimatorEntryFailureMatch(state) && Time.frameCount < failedEntryRetryFrame;
        }

        private bool RememberAnimatorEntryFailure(LottieAnimatorState state)
        {
            bool shouldReport = !IsAnimatorEntryFailureMatch(state);
            failedEntryController = ActiveController;
            failedEntryControllerRevision = ActiveController != null
                ? ActiveController.Revision
                : 0;
            failedEntryStateId = state?.Id ?? string.Empty;
            failedEntryMotion = state?.Motion;
            failedEntryBackendPreference = backendPreference;
            failedEntryMaterialOverride = materialOverride;
            failedEntryLightingMode = lightingMode;
            failedEntryRetryFrame = Time.frameCount + RejectedControllerRetryFrames;
            return shouldReport;
        }

        private void ClearAnimatorEntryFailure()
        {
            failedEntryController = null;
            failedEntryControllerRevision = 0;
            failedEntryStateId = string.Empty;
            failedEntryMotion = null;
            failedEntryBackendPreference = default;
            failedEntryMaterialOverride = null;
            failedEntryLightingMode = default;
            failedEntryRetryFrame = 0;
        }

        private void ClearAnimatorFailureCaches()
        {
            ClearRejectedController();
            ClearAnimatorEntryFailure();
        }

        private bool EnsureAnimatorRuntime()
        {
            LottieAnimatorController runtimeController = ActiveController;
            if (runtimeController == null)
                return false;
            if (IsRejectedControllerDeferred())
                return false;
            if (animatorRuntime != null && animatorRuntime.Controller == runtimeController &&
                animatorRuntime.ControllerRevision == runtimeController.Revision &&
                (!isActiveAndEnabled || backend != null))
            {
                return true;
            }

            bool hasRetainedIntent = animatorRunning || animatorRuntime != null ||
                                     rejectedController == runtimeController ||
                                     failedEntryController == runtimeController;
            bool shouldPlay = hasRetainedIntent
                ? animatorRunning
                : Application.isPlaying && playOnEnable;
            return InitializeAnimator(shouldPlay);
        }

        private bool InitializeAnimator(bool shouldPlay)
        {
            LottieAnimatorController runtimeController = ActiveController;
            if (runtimeController == null)
            {
                animatorRuntime = null;
                return false;
            }
            if (IsRejectedControllerDeferred())
                return false;
            if (animatorRuntime != null &&
                (animatorRuntime.Controller != runtimeController ||
                 animatorRuntime.ControllerRevision != runtimeController.Revision))
            {
                stateMachineGeneration++;
                ResetPointerRouting();
            }
            bool validController = runtimeController.TryValidate(out string failure);
            if (validController && !runtimeController.IsRunnable)
            {
                validController = false;
                failure = runtimeController.ExecutionDiagnostic;
            }
            if (!validController)
            {
                bool shouldReport = rejectedController != runtimeController ||
                                    rejectedControllerRevision != runtimeController.Revision;
                rejectedController = runtimeController;
                rejectedControllerRevision = runtimeController.Revision;
                rejectedControllerRetryFrame =
                    Time.frameCount + RejectedControllerRetryFrames;
                animatorRuntime = null;
                animatorRunning = shouldPlay;
                playing = false;
                playbackRevision++;
                if (shouldReport)
                {
                    lastStateMachineError =
                        $"Lottie Animator Controller '{runtimeController.name}' could not start: {failure}";
                    Debug.LogError(lastStateMachineError, this);
                }
                return false;
            }

            LottieAnimatorRuntime previousRuntime = animatorRuntime;
            bool canReuseRuntime = previousRuntime != null &&
                                   previousRuntime.Controller == runtimeController &&
                                   previousRuntime.ControllerRevision == runtimeController.Revision;
            LottieAnimatorState entryState = canReuseRuntime
                ? previousRuntime.CurrentState
                : runtimeController.DefaultState;
            bool usePendingEntry = canReuseRuntime && pendingAnimatorEntry;
            float entryNormalizedTime = usePendingEntry
                ? pendingAnimatorNormalizedTime
                : StateEntryNormalizedTime(entryState);
            ClearRejectedController();
            if (isActiveAndEnabled && IsAnimatorEntryFailureDeferred(entryState))
            {
                animatorRunning = shouldPlay;
                if (backend == null)
                    playing = false;
                return false;
            }

            var candidate = canReuseRuntime
                ? previousRuntime
                : new LottieAnimatorRuntime(runtimeController);
            animatorRuntime = candidate;
            if (candidate.IsDotLottieV2)
            {
                if (!isActiveAndEnabled)
                {
                    animatorRunning = shouldPlay;
                    playing = false;
                    return true;
                }
                if (!shouldPlay)
                {
                    animatorRunning = false;
                    playing = false;
                    return true;
                }
                return StartDotLottieStateMachine(true);
            }
            if (!isActiveAndEnabled)
            {
                animatorRunning = shouldPlay;
                playing = false;
                return true;
            }
            if (!TryEnterAnimatorState(
                    entryState,
                    entryNormalizedTime,
                    shouldPlay,
                    null,
                    !usePendingEntry))
            {
                animatorRuntime = canReuseRuntime ? previousRuntime : null;
                animatorRunning = shouldPlay;
                if (animatorRuntime == null || backend == null)
                    playing = false;
                return false;
            }

            return true;
        }

        private bool EvaluateAnimatorTransition(
            float previousNormalizedTime,
            float deltaSeconds,
            bool initialPingPongForward,
            bool shouldPlay)
        {
            if (animatorRuntime == null || animatorRuntime.CurrentState == null)
                return false;
            if (!animatorRuntime.TrySelectTransition(
                    previousNormalizedTime,
                    NormalizedTime,
                    deltaSeconds,
                    asset != null ? asset.DurationSeconds : 0f,
                    loopMode,
                    initialPingPongForward,
                    animatorForward,
                    out LottieAnimatorState destination,
                    out LottieAnimatorTransition transition))
            {
                return false;
            }
            return TryEnterAnimatorState(
                destination,
                StateEntryNormalizedTime(destination),
                shouldPlay,
                transition);
        }

        private float StateEntryNormalizedTime(LottieAnimatorState state)
        {
            return state != null && speed * state.Speed < 0f ? 1f : 0f;
        }

        private bool TryEnterAnimatorState(
            LottieAnimatorState state,
            float normalizedTime,
            bool shouldPlay,
            LottieAnimatorTransition transition = null,
            bool notifyStateChanged = true)
        {
            LottieAsset stateMotion = state?.Motion;
            if (state != null && animatorRuntime != null && animatorRuntime.IsDotLottieV2 &&
                state.Kind == LottieAnimatorStateKind.Playback &&
                string.IsNullOrEmpty(state.AnimationId))
            {
                stateMotion = asset;
            }
            if (animatorRuntime == null || state == null || stateMotion == null ||
                !stateMotion.IsValid || float.IsNaN(normalizedTime) ||
                float.IsInfinity(normalizedTime))
            {
                return false;
            }
            if (IsAnimatorEntryFailureDeferred(state))
                return false;

            if (!isActiveAndEnabled)
            {
                loopMode = state.LoopMode;
                SetPlaybackAsset(stateMotion);
                segmentStart = 0f;
                segmentEnd = stateMotion.DurationSeconds;
                pingPongForward = true;
                pendingAnimatorEntry = true;
                pendingAnimatorNormalizedTime = Mathf.Clamp01(normalizedTime);
                timeSeconds = pendingAnimatorNormalizedTime * stateMotion.DurationSeconds;
                playing = false;
                animatorRunning = shouldPlay;
                animatorForward = speed * state.Speed >= 0f;
                animatorRuntime.SetCurrentState(state);
                animatorRuntime.CommitTransition(transition);
                if (IsAnimatorEntryFailureMatch(state))
                    ClearAnimatorEntryFailure();
                playbackRevision++;
                if (notifyStateChanged)
                    StateChanged?.Invoke(state);
                return true;
            }

            LottieAnimatorState previousState = animatorRuntime.CurrentState;
            LottieAsset previousAsset = asset;
            LottieAsset previousPreparedAsset = preparedAsset;
            string previousActiveThemeId = activeThemeId;
            LottieAsset previousBindingAsset = bindingAsset;
            Vector4[] previousBindingNumericValues = bindingNumericValues;
            bool[] previousBindingBooleanValues = bindingBooleanValues;
            string[] previousBindingTextValues = bindingTextValues;
            byte[] previousAssignedBindings = assignedBindings;
            LottieLoopMode previousLoopMode = loopMode;
            float previousTime = timeSeconds;
            float previousSegmentStart = segmentStart;
            float previousSegmentEnd = segmentEnd;
            bool previousPlaying = playing;
            bool previousAnimatorRunning = animatorRunning;
            bool previousAnimatorForward = animatorForward;
            bool previousPingPongForward = pingPongForward;
            bool previousWarnedAboutFallback = warnedAboutFallback;
            bool previousWarnedAboutMarkerReplayLimit = warnedAboutMarkerReplayLimit;
            bool previousWarnedAboutManagedBindings = warnedAboutManagedBindings;
            Material previousWarnedMaterialOverride = warnedMaterialOverride;
            bool previousBackendReady = backend != null;

            loopMode = state.LoopMode;
            Exception preparationException = null;
            try
            {
                SetPlaybackAsset(stateMotion, true);
                if (backend != null)
                    SeekNormalized(Mathf.Clamp01(normalizedTime));
            }
            catch (Exception exception)
            {
                preparationException = exception;
            }
            if (backend == null || preparationException != null)
            {
                bool shouldReport = RememberAnimatorEntryFailure(state);
                Exception rollbackException = null;
                bool rollbackSucceeded = !previousBackendReady;
                try
                {
                    asset = previousAsset;
                    preparedAsset = previousPreparedAsset;
                    activeThemeId = previousActiveThemeId;
                    bindingAsset = previousBindingAsset;
                    bindingNumericValues = previousBindingNumericValues;
                    bindingBooleanValues = previousBindingBooleanValues;
                    bindingTextValues = previousBindingTextValues;
                    assignedBindings = previousAssignedBindings;
                    loopMode = previousLoopMode;
                    warnedAboutFallback = previousWarnedAboutFallback;
                    warnedAboutMarkerReplayLimit = previousWarnedAboutMarkerReplayLimit;
                    warnedAboutManagedBindings = previousWarnedAboutManagedBindings;
                    warnedMaterialOverride = previousWarnedMaterialOverride;

                    if (previousBackendReady)
                    {
                        Prepare();
                        rollbackSucceeded = backend != null;
                    }
                    else
                    {
                        ReleaseBackend();
                        ReleasePreparedMaterial();
                    }

                    segmentStart = previousSegmentStart;
                    segmentEnd = previousSegmentEnd;
                    timeSeconds = previousTime;
                    pingPongForward = previousPingPongForward;
                    if (rollbackSucceeded && backend != null)
                        backend.Evaluate(timeSeconds);
                }
                catch (Exception exception)
                {
                    rollbackException = exception;
                    rollbackSucceeded = false;
                    try
                    {
                        ReleaseBackend();
                    }
                    catch
                    {
                        backend = null;
                    }
                    try
                    {
                        ReleasePreparedMaterial();
                    }
                    catch
                    {
                        preparedMaterial = null;
                        ownsPreparedMaterial = false;
                    }
                }

                playing = rollbackSucceeded && backend != null && previousPlaying;
                animatorRunning = rollbackSucceeded && previousAnimatorRunning;
                animatorForward = previousAnimatorForward;
                animatorRuntime.SetCurrentState(previousState);
                playbackRevision++;

                if (shouldReport)
                {
                    string preparationFailure = preparationException != null
                        ? preparationException.Message
                        : "no rendering backend accepted the motion";
                    string recovery = rollbackSucceeded
                        ? "The previous state remains active."
                        : "The previous state could not be restored, so playback stopped.";
                    string rollbackFailure = rollbackException != null
                        ? $" Rollback failed: {rollbackException.Message}"
                        : string.Empty;
                    lastStateMachineError =
                        $"Lottie state '{state.Name}' could not enter motion " +
                        $"'{stateMotion.name}': {preparationFailure}. {recovery}{rollbackFailure}";
                    Debug.LogError(lastStateMachineError, this);
                }
                return false;
            }

            animatorRuntime.SetCurrentState(state);
            animatorForward = speed * state.Speed >= 0f;
            if (animatorRuntime.IsDotLottieV2)
                playing = shouldPlay;
            else if (shouldPlay)
                Play();
            else
                Pause();

            animatorRuntime.CommitTransition(transition);
            if (IsAnimatorEntryFailureMatch(state))
                ClearAnimatorEntryFailure();
            ClearPendingAnimatorEntry();
            playbackRevision++;
            if (notifyStateChanged)
                StateChanged?.Invoke(state);
            return true;
        }

        private bool SetSelectedEmbeddedController(
            LottieAsset source,
            LottieAnimatorController selected)
        {
            if (source == null || selected == null)
                return false;
            if (selectedEmbeddedController == selected && embeddedControllerSourceAsset == source)
                return true;

            bool becomesActive = controller == null;
            bool shouldPlay = animatorRuntime != null ? animatorRunning : playing;
            selectedEmbeddedController = selected;
            embeddedControllerSourceAsset = source;
            embeddedStateMachineId = selected.MachineId ?? string.Empty;
            stateMachineGeneration++;
            ResetPointerRouting();
            ResetStateBackground();
            if (!becomesActive)
                return true;

            animatorRuntime = null;
            animatorRunning = false;
            ClearPendingAnimatorEntry();
            ClearAnimatorFailureCaches();
            SetPlaybackAsset(source, true);
            if (Application.isPlaying && isActiveAndEnabled)
                return InitializeAnimator(shouldPlay || playOnEnable);
            return true;
        }

        private void RestoreEmbeddedStateMachineSelection()
        {
            if (controller != null || string.IsNullOrEmpty(embeddedStateMachineId))
                return;
            LottieAsset source = embeddedControllerSourceAsset != null
                ? embeddedControllerSourceAsset
                : asset;
            if (source == null)
                return;
            if (selectedEmbeddedController != null &&
                embeddedControllerSourceAsset == source &&
                string.Equals(
                    selectedEmbeddedController.MachineId,
                    embeddedStateMachineId,
                    StringComparison.Ordinal))
            {
                return;
            }
            ReadOnlySpan<LottieAnimatorController> embedded = source.EmbeddedControllers;
            for (var index = 0; index < embedded.Length; index++)
            {
                LottieAnimatorController candidate = embedded[index];
                if (candidate == null || !string.Equals(
                        candidate.MachineId,
                        embeddedStateMachineId,
                        StringComparison.Ordinal))
                {
                    continue;
                }
                selectedEmbeddedController = candidate;
                embeddedControllerSourceAsset = source;
                return;
            }
            selectedEmbeddedController = null;
            embeddedControllerSourceAsset = null;
            embeddedStateMachineId = string.Empty;
        }

        private bool StartDotLottieStateMachine(bool notifyStart)
        {
            if (!IsDotLottieV2Runtime || !isActiveAndEnabled)
                return false;

            animatorRuntime.ResetForStart();
            animatorRunning = true;
            LottieAnimatorState initial = animatorRuntime.CurrentState;
            if (initial == null || !PrepareDotLottiePlaybackState(initial, out _))
            {
                animatorRuntime.SetStopped();
                animatorRunning = false;
                playing = false;
                return false;
            }
            hasStateBackgroundColor = initial.HasBackgroundColor;
            stateBackgroundColor = initial.BackgroundColor;
            UpdateBackgroundVisual();

            ulong generation = stateMachineGeneration;
            if (!NotifyTransition(string.Empty, initial.Name, false, generation))
                return true;
            if (!NotifyStateExit(string.Empty, generation))
                return true;
            if (!NotifyStateEnter(initial, generation))
                return true;

            if (!ExecuteDotLottieActions(initial.EntryActions, generation, out _))
                return true;
            ApplyDotLottieFinal(initial, generation);

            if (notifyStart)
            {
                ulong revision = playbackRevision;
                StateMachineStarted?.Invoke();
                if (!HasStateMachineAuthority(generation, revision))
                    return true;
            }

            // The pinned runtime announces Start after initial entry and then begins routing.
            // An initial final state's stop is therefore superseded by the Start operation.
            animatorRuntime.SetRunning();
            animatorRunning = true;
            return RunDotLottiePipeline(generation);
        }

        private void StopDotLottieStateMachine(bool notifyStop)
        {
            if (!IsDotLottieV2Runtime)
                return;
            bool wasStopped = animatorRuntime.Status == LottieStateMachineStatus.Stopped;
            animatorRuntime.SetStopped();
            animatorRunning = false;
            playing = false;
            ResetPointerRouting();
            ResetStateBackground();
            LottieAnimatorState state = animatorRuntime.CurrentState;
            if (state != null && state.Kind == LottieAnimatorStateKind.Playback && asset != null)
            {
                TryGetDotLottieSegment(
                    state,
                    asset,
                    out segmentStart,
                    out segmentEnd,
                    out float entryTime);
                timeSeconds = entryTime;
                backend?.Evaluate(timeSeconds);
            }
            playbackRevision++;
            if (notifyStop && !wasStopped)
                StateMachineStopped?.Invoke();
        }

        private bool RunDotLottiePipeline(
            ulong generation,
            bool trustedUserInteraction = false)
        {
            if (!IsDotLottieV2Runtime ||
                animatorRuntime.Status == LottieStateMachineStatus.Tweening)
            {
                return false;
            }
            if (!stateMachinePipelineInProgress &&
                animatorRuntime.Status == LottieStateMachineStatus.Stopped)
            {
                return false;
            }
            if (stateMachinePipelineInProgress)
            {
                stateMachinePipelineRequested = true;
                stateMachinePipelineRequestedTrustedUserInteraction = trustedUserInteraction;
                return true;
            }

            stateMachinePipelineInProgress = true;
            bool succeeded = true;
            try
            {
                for (var transitionCount = 0;
                     transitionCount < LottieAnimatorRuntime.MaximumPipelineTransitions;
                     transitionCount++)
                {
                    if (generation != stateMachineGeneration || !IsDotLottieV2Runtime)
                        return false;
                    if (!animatorRuntime.TrySelectDotLottieTransition(
                            out LottieAnimatorState destination,
                            out LottieAnimatorTransition transition,
                            out bool fromGlobal))
                    {
                        animatorRuntime.ConsumePendingEvent();
                        return true;
                    }

                    if (fromGlobal && animatorRuntime.CurrentState == destination)
                    {
                        animatorRuntime.ConsumePendingEvent();
                        return true;
                    }
                    if (!TryEnterDotLottieState(
                            destination,
                            transition,
                            fromGlobal,
                            true,
                            trustedUserInteraction))
                    {
                        succeeded = false;
                        return false;
                    }
                    if (animatorRuntime.Status == LottieStateMachineStatus.Tweening)
                        return true;
                }

                StopDotLottieStateMachine(true);
                ReportStateMachineError(
                    $"State machine '{ActiveStateMachineId}' exceeded " +
                    $"{LottieAnimatorRuntime.MaximumPipelineTransitions} transitions in one pipeline.");
                succeeded = false;
                return false;
            }
            finally
            {
                stateMachinePipelineInProgress = false;
                if (stateMachinePipelineRequested)
                {
                    bool pendingTrustedUserInteraction =
                        stateMachinePipelineRequestedTrustedUserInteraction;
                    stateMachinePipelineRequested = false;
                    stateMachinePipelineRequestedTrustedUserInteraction = false;
                    if (IsDotLottieV2Runtime &&
                        animatorRuntime.Status != LottieStateMachineStatus.Tweening)
                    {
                        RunDotLottiePipeline(
                            stateMachineGeneration,
                            pendingTrustedUserInteraction);
                    }
                }
                _ = succeeded;
            }
        }

        private bool TryEnterDotLottieState(
            LottieAnimatorState destination,
            LottieAnimatorTransition transition,
            bool fromGlobal,
            bool pipelineTransition,
            bool trustedUserInteraction = false)
        {
            if (!IsDotLottieV2Runtime || destination == null ||
                animatorRuntime.Status == LottieStateMachineStatus.Tweening)
            {
                return false;
            }

            LottieAnimatorState source = animatorRuntime.CurrentState;
            bool tweened = CanTweenDotLottieTransition(destination, transition, out float tweenTarget);
            if (!tweened && !PrepareDotLottiePlaybackState(destination, out _))
            {
                ReportStateMachineError(
                    $"State machine '{ActiveStateMachineId}' could not prepare destination " +
                    $"state '{destination.Name}'. The previous state and pending Event were retained.");
                return false;
            }

            // The selected Event is part of the now-successful pipeline transaction. Consume it
            // before actions so a Fire action can install a new pending Event for the next
            // cascade. A manual state override is not an Event pipeline run.
            if (pipelineTransition)
                animatorRuntime.ConsumePendingEvent();
            ulong generation = stateMachineGeneration;
            if (!NotifyTransition(
                    source?.Name ?? string.Empty,
                    destination.Name,
                    tweened,
                    generation))
            {
                return true;
            }
            if (!fromGlobal && source != null &&
                !ExecuteDotLottieActions(
                    source.ExitActions,
                    generation,
                    out _,
                    trustedUserInteraction))
            {
                return true;
            }
            if (!NotifyStateExit(source?.Name ?? string.Empty, generation))
                return true;

            if (tweened)
            {
                bool began = animatorRuntime.BeginTween(
                    destination,
                    transition,
                    timeSeconds,
                    tweenTarget,
                    playing);
                if (began)
                {
                    animatorRunning = true;
                    playbackRevision++;
                    return true;
                }
                // Reference behavior falls through to immediate when tween creation is rejected.
                if (!PrepareDotLottiePlaybackState(destination, out _))
                    return false;
            }

            animatorRuntime.SetCurrentState(destination);
            animatorRuntime.ResetPlaybackForState(destination);
            hasStateBackgroundColor = destination.HasBackgroundColor;
            stateBackgroundColor = destination.BackgroundColor;
            UpdateBackgroundVisual();
            if (!NotifyStateEnter(destination, generation))
                return true;
            if (!ExecuteDotLottieActions(
                    destination.EntryActions,
                    generation,
                    out _,
                    trustedUserInteraction))
                return true;
            ApplyDotLottieFinal(destination, generation);
            if (!pipelineTransition && animatorRuntime.Status == LottieStateMachineStatus.Running)
                animatorRunning = true;
            return true;
        }

        private bool PrepareDotLottiePlaybackState(
            LottieAnimatorState state,
            out float entryTime)
        {
            entryTime = timeSeconds;
            if (state == null)
                return false;
            if (state.Kind == LottieAnimatorStateKind.Global)
                return true;

            LottieAsset motion = ResolveDotLottieMotion(state);
            if (motion == null || !motion.IsValid ||
                !TryGetDotLottieSegment(
                    state,
                    motion,
                    out float targetStart,
                    out float targetEnd,
                    out entryTime))
            {
                return false;
            }

            LottieAnimatorState previousState = animatorRuntime.CurrentState;
            float normalized = motion.DurationSeconds > 0f
                ? entryTime / motion.DurationSeconds
                : 0f;
            bool autoplay = state.HasAutoplay && state.Autoplay &&
                            animatorRuntime.Status != LottieStateMachineStatus.Stopped;
            if (!TryEnterAnimatorState(state, normalized, autoplay, null, false))
                return false;
            animatorRuntime.SetCurrentState(previousState);

            segmentStart = targetStart;
            segmentEnd = targetEnd;
            timeSeconds = entryTime;
            bool initialForward = DotLottieInitialDirection(state);
            pingPongForward = initialForward;
            animatorForward = initialForward;
            playing = autoplay;
            backend?.Evaluate(timeSeconds);
            playbackRevision++;
            return true;
        }

        private LottieAsset ResolveDotLottieMotion(LottieAnimatorState state)
        {
            if (state == null || state.Kind != LottieAnimatorStateKind.Playback)
                return null;
            return string.IsNullOrEmpty(state.AnimationId) ? asset : state.Motion;
        }

        private static bool DotLottieInitialDirection(LottieAnimatorState state)
        {
            LottieAnimatorPlaybackMode mode = state.HasPlaybackMode
                ? state.PlaybackMode
                : LottieAnimatorPlaybackMode.Forward;
            return mode == LottieAnimatorPlaybackMode.Forward ||
                   mode == LottieAnimatorPlaybackMode.Bounce;
        }

        private bool TryGetDotLottieSegment(
            LottieAnimatorState state,
            LottieAsset motion,
            out float start,
            out float end,
            out float entryTime)
        {
            start = 0f;
            end = motion != null ? motion.DurationSeconds : 0f;
            if (motion == null || end <= 0f)
            {
                entryTime = 0f;
                return false;
            }
            if (state.HasSegment)
            {
                ReadOnlySpan<LottieMarker> markers = motion.Markers;
                for (var index = 0; index < markers.Length; index++)
                {
                    if (!string.Equals(markers[index].Name, state.Segment, StringComparison.Ordinal))
                        continue;
                    start = Mathf.Clamp(markers[index].TimeSeconds, 0f, motion.DurationSeconds);
                    end = Mathf.Clamp(
                        markers[index].TimeSeconds + markers[index].DurationSeconds,
                        start,
                        motion.DurationSeconds);
                    if (end <= start)
                    {
                        start = 0f;
                        end = motion.DurationSeconds;
                    }
                    break;
                }
            }
            entryTime = DotLottieInitialDirection(state) ? start : end;
            return end > start;
        }

        private bool CanTweenDotLottieTransition(
            LottieAnimatorState destination,
            LottieAnimatorTransition transition,
            out float targetTime)
        {
            targetTime = timeSeconds;
            if (transition == null ||
                transition.Kind != LottieAnimatorTransitionKind.Tweened ||
                destination.Kind != LottieAnimatorStateKind.Playback ||
                transition.Duration <= 0d)
            {
                return false;
            }
            LottieAsset targetMotion = ResolveDotLottieMotion(destination);
            if (targetMotion != asset || targetMotion == null || backend == null ||
                !TryGetDotLottieSegment(
                    destination,
                    targetMotion,
                    out _,
                    out _,
                    out targetTime))
            {
                return false;
            }
            ReadOnlySpan<double> easing = transition.Easing;
            return easing.Length == 4 && easing[0] >= 0d && easing[0] <= 1d &&
                   easing[2] >= 0d && easing[2] <= 1d;
        }

        private bool ExecuteDotLottieActions(
            ReadOnlySpan<LottieAnimatorAction> actions,
            ulong generation,
            out bool mutatedInput,
            bool trustedUserInteraction = false)
        {
            mutatedInput = false;
            for (var index = 0; index < actions.Length; index++)
            {
                LottieAnimatorAction action = actions[index];
                if (action == null)
                    continue;
                if (animatorRuntime.TryApplyInputAction(
                        action,
                        out LottieStateMachineInputChange change,
                        out string firedEvent,
                        out bool actionMutatedInput))
                {
                    mutatedInput |= actionMutatedInput;
                    ulong revision = playbackRevision;
                    if (change.Changed && !NotifyInputChange(change, generation, revision))
                        return false;
                    if (!string.IsNullOrEmpty(firedEvent))
                    {
                        revision = playbackRevision;
                        StateMachineEventFired?.Invoke(firedEvent);
                        if (!HasStateMachineAuthority(generation, revision))
                            return false;
                    }
                    continue;
                }

                switch (action.Type)
                {
                    case LottieAnimatorActionType.SetTheme:
                        if (!animatorRuntime.TryResolveString(action.Value, out string themeId) ||
                            !SetTheme(themeId))
                        {
                            ReportStateMachineError(
                                $"State machine '{ActiveStateMachineId}' could not apply theme '{themeId}'.");
                        }
                        break;
                    case LottieAnimatorActionType.SetFrame:
                        if (animatorRuntime.TryResolveNumeric(action.Value, out double frame) &&
                            frame >= float.MinValue && frame <= float.MaxValue)
                        {
                            SeekFrame((float)frame);
                        }
                        else
                        {
                            ReportStateMachineError(
                                $"State machine '{ActiveStateMachineId}' has an invalid SetFrame operand.");
                        }
                        break;
                    case LottieAnimatorActionType.SetProgress:
                        if (animatorRuntime.TryResolveNumeric(action.Value, out double progress) &&
                            progress >= float.MinValue && progress <= float.MaxValue)
                        {
                            SeekNormalized(Mathf.Clamp((float)progress, 0f, 100f) / 100f);
                        }
                        else
                        {
                            ReportStateMachineError(
                                $"State machine '{ActiveStateMachineId}' has an invalid SetProgress operand.");
                        }
                        break;
                    case LottieAnimatorActionType.FireCustomEvent:
                        if (animatorRuntime.TryResolveString(action.Value, out string customEvent))
                        {
                            ulong revision = playbackRevision;
                            StateMachineCustomEvent?.Invoke(customEvent);
                            if (!HasStateMachineAuthority(generation, revision))
                                return false;
                        }
                        break;
                    case LottieAnimatorActionType.OpenUrl:
                        if (!animatorRuntime.TryResolveString(action.Url, out string url))
                        {
                            ReportStateMachineError(
                                $"State machine '{ActiveStateMachineId}' could not resolve an OpenUrl operand.");
                            break;
                        }
                        LottieOpenUrlPolicy policy = openUrlPolicy ??
                                                     (openUrlPolicy = new LottieOpenUrlPolicy());
                        bool allowed = policy.TryAuthorize(
                            url,
                            trustedUserInteraction,
                            out string normalizedUrl,
                            out string policyFailure);
                        var request = new LottieOpenUrlRequest(
                            allowed ? normalizedUrl : url,
                            action.Target,
                            CurrentStateName,
                            allowed,
                            trustedUserInteraction,
                            allowed
                                ? "The host owns URL opening and target interpretation."
                                : policyFailure);
                        ulong requestRevision = playbackRevision;
                        if (allowed)
                            OpenUrlRequested?.Invoke(request);
                        else
                            OpenUrlBlocked?.Invoke(request);
                        if (!HasStateMachineAuthority(generation, requestRevision))
                            return false;
                        if (!allowed)
                        {
                            ReportStateMachineError(
                                $"State machine '{ActiveStateMachineId}' blocked OpenUrl '{url}': " +
                                policyFailure);
                        }
                        break;
                    default:
                        ReportStateMachineError(
                            $"State machine '{ActiveStateMachineId}' could not execute action {action.Type}.");
                        break;
                }
                if (generation != stateMachineGeneration || !IsDotLottieV2Runtime)
                    return false;
            }
            return true;
        }

        private bool ExecuteDotLottieInteractions(
            LottieAnimatorInteractionType type,
            string exactLayerName,
            string completionStateName,
            ulong generation,
            bool trustedUserInteraction = false,
            bool includeGlobal = true,
            bool includeLayer = true)
        {
            if (!IsDotLottieV2Runtime)
                return false;
            ReadOnlySpan<LottieAnimatorInteraction> interactions =
                animatorRuntime.Controller.Interactions;
            for (var index = 0; index < interactions.Length; index++)
            {
                LottieAnimatorInteraction interaction = interactions[index];
                if (interaction == null || interaction.Type != type)
                    continue;
                if (type == LottieAnimatorInteractionType.OnComplete ||
                    type == LottieAnimatorInteractionType.OnLoopComplete)
                {
                    if (!string.Equals(
                            interaction.StateName,
                            completionStateName,
                            StringComparison.Ordinal))
                    {
                        continue;
                    }
                }
                else if (interaction.HasLayerName)
                {
                    if (!includeLayer || !string.Equals(
                            interaction.LayerName,
                            exactLayerName,
                            StringComparison.Ordinal))
                    {
                        continue;
                    }
                }
                else if (!includeGlobal)
                    continue;

                if (!ExecuteDotLottieInteractionActions(
                        interaction,
                        generation,
                        trustedUserInteraction))
                    return false;
            }
            return true;
        }

        private bool ExecuteDotLottieInteractionActions(
            LottieAnimatorInteraction interaction,
            ulong generation,
            bool trustedUserInteraction)
        {
            ReadOnlySpan<LottieAnimatorAction> actions = interaction.Actions;
            for (var actionIndex = 0; actionIndex < actions.Length; actionIndex++)
            {
                if (!ExecuteDotLottieActions(
                        actions.Slice(actionIndex, 1),
                        generation,
                        out bool mutated,
                        trustedUserInteraction))
                    return false;
                if (!HasInteractionActionAuthority(generation))
                    return false;
                if (mutated)
                {
                    // The reference runtime preselects every matching action, then attempts all
                    // of them in source order even if an earlier pipeline reaches a final state.
                    RunDotLottiePipeline(generation, trustedUserInteraction);
                    if (!HasInteractionActionAuthority(generation))
                        return false;
                }
            }
            return HasInteractionActionAuthority(generation);
        }

        private bool PostStateMachinePointerInternal(
            int pointerId,
            LottiePointerPhase phase,
            Vector2 compositionPoint,
            bool isOverRenderer,
            bool trustedSource)
        {
            stateMachineGeneration++;
            if (!EnsureAnimatorRuntime() || !IsDotLottieV2Runtime ||
                animatorRuntime.Status == LottieStateMachineStatus.Stopped ||
                !IsFinite(compositionPoint) || phase < LottiePointerPhase.Move ||
                phase > LottiePointerPhase.Cancel)
            {
                return false;
            }

            ulong generation = stateMachineGeneration;
            ulong routingRevision = pointerRoutingRevision;
            int pointerIndex = GetOrCreatePointerRoutingState(pointerId);
            PointerRoutingState state = pointerRoutingStates[pointerIndex];
            bool wasOverRenderer = state.IsOverRenderer;
            bool wasCaptured = state.IsCaptured;
            bool routeHit = isOverRenderer && phase != LottiePointerPhase.Cancel;

            state.CompositionPoint = compositionPoint;
            if (!SnapshotPointerLayerHits(
                    ref state,
                    routeHit,
                    compositionPoint))
            {
                return false;
            }
            pointerRoutingStates[pointerIndex] = state;

            switch (phase)
            {
                case LottiePointerPhase.Move:
                    if (routeHit || wasCaptured)
                    {
                        if (!ExecutePointerInteractionsAtPoint(
                                LottieAnimatorInteractionType.PointerMove,
                                state.CurrentLayerHits,
                                generation,
                                false))
                        {
                            return false;
                        }
                    }
                    if (!HasPointerRoutingStateAuthority(
                            generation,
                            routingRevision,
                            pointerIndex,
                            pointerId))
                    {
                        return false;
                    }
                    state = pointerRoutingStates[pointerIndex];
                    if (!ReconcilePointerBoundaries(
                            pointerIndex,
                            pointerId,
                            wasOverRenderer,
                            routeHit,
                            ref state,
                            generation,
                            routingRevision))
                    {
                        return false;
                    }
                    if (!routeHit && !wasCaptured)
                    {
                        state = pointerRoutingStates[pointerIndex];
                        state.IsTracked = false;
                        pointerRoutingStates[pointerIndex] = state;
                    }
                    return true;

                case LottiePointerPhase.Down:
                    if (routeHit)
                    {
                        state = pointerRoutingStates[pointerIndex];
                        state.IsCaptured = true;
                        state.PressedOverRenderer = true;
                        state.PressedTrustedUserInteraction = trustedSource;
                        UpdateExplicitPointerLayer(
                            LottieAnimatorInteractionType.PointerDown,
                            state.CurrentLayerHits,
                            ref state);
                        pointerRoutingStates[pointerIndex] = state;
                        if (!ExecutePointerInteractionsAtPoint(
                                LottieAnimatorInteractionType.PointerDown,
                                state.CurrentLayerHits,
                                generation,
                                trustedSource))
                        {
                            return false;
                        }
                        if (!HasPointerRoutingStateAuthority(
                                generation,
                                routingRevision,
                                pointerIndex,
                                pointerId))
                        {
                            return false;
                        }
                        state = pointerRoutingStates[pointerIndex];
                        if (!SnapshotPointerLayerHits(
                                ref state,
                                true,
                                compositionPoint))
                        {
                            return false;
                        }
                        pointerRoutingStates[pointerIndex] = state;
                    }
                    state = pointerRoutingStates[pointerIndex];
                    if (!ReconcilePointerBoundaries(
                            pointerIndex,
                            pointerId,
                            wasOverRenderer,
                            routeHit,
                            ref state,
                            generation,
                            routingRevision))
                    {
                        return false;
                    }
                    if (!routeHit && !wasCaptured)
                    {
                        state = pointerRoutingStates[pointerIndex];
                        state.IsTracked = false;
                        pointerRoutingStates[pointerIndex] = state;
                    }
                    return true;

                case LottiePointerPhase.Up:
                    state = pointerRoutingStates[pointerIndex];
                    bool clickedRenderer = wasCaptured && state.PressedOverRenderer && routeHit;
                    bool trustedClick =
                        clickedRenderer && state.PressedTrustedUserInteraction && trustedSource;
                    state.IsCaptured = false;
                    state.PressedOverRenderer = false;
                    state.PressedTrustedUserInteraction = false;
                    UpdateExplicitPointerLayer(
                        LottieAnimatorInteractionType.PointerUp,
                        state.CurrentLayerHits,
                        ref state);
                    pointerRoutingStates[pointerIndex] = state;
                    if ((routeHit || wasCaptured) &&
                        !ExecutePointerInteractionsAtPoint(
                            LottieAnimatorInteractionType.PointerUp,
                            state.CurrentLayerHits,
                            generation,
                            false))
                    {
                        return false;
                    }
                    if (!HasPointerRoutingStateAuthority(
                            generation,
                            routingRevision,
                            pointerIndex,
                            pointerId))
                    {
                        return false;
                    }
                    state = pointerRoutingStates[pointerIndex];
                    if (!SnapshotPointerLayerHits(
                            ref state,
                            routeHit,
                            compositionPoint))
                    {
                        return false;
                    }
                    pointerRoutingStates[pointerIndex] = state;
                    if (!ReconcilePointerBoundaries(
                            pointerIndex,
                            pointerId,
                            wasOverRenderer,
                            routeHit,
                            ref state,
                            generation,
                            routingRevision))
                    {
                        return false;
                    }
                    if (!routeHit)
                    {
                        state = pointerRoutingStates[pointerIndex];
                        state.IsTracked = false;
                        pointerRoutingStates[pointerIndex] = state;
                    }
                    if (!clickedRenderer)
                        return true;
                    state = pointerRoutingStates[pointerIndex];
                    if (!SnapshotPointerLayerHits(
                            ref state,
                            true,
                            compositionPoint))
                    {
                        return false;
                    }
                    UpdateExplicitPointerLayer(
                        LottieAnimatorInteractionType.Click,
                        state.CurrentLayerHits,
                        ref state);
                    pointerRoutingStates[pointerIndex] = state;
                    bool clickSucceeded = ExecutePointerClickInteractions(
                        state.CurrentLayerHits,
                        generation,
                        trustedClick);
                    return clickSucceeded && HasPointerRoutingStateAuthority(
                        generation,
                        routingRevision,
                        pointerIndex,
                        pointerId);

                case LottiePointerPhase.Cancel:
                    state = pointerRoutingStates[pointerIndex];
                    state.IsCaptured = false;
                    state.PressedOverRenderer = false;
                    state.PressedTrustedUserInteraction = false;
                    pointerRoutingStates[pointerIndex] = state;
                    if (!ReconcilePointerBoundaries(
                            pointerIndex,
                            pointerId,
                            wasOverRenderer,
                            false,
                            ref state,
                            generation,
                            routingRevision))
                    {
                        return false;
                    }
                    state = pointerRoutingStates[pointerIndex];
                    state.IsTracked = false;
                    pointerRoutingStates[pointerIndex] = state;
                    return true;

                default:
                    return false;
            }
        }

        private bool ReconcilePointerBoundaries(
            int pointerIndex,
            int pointerId,
            bool wasOverRenderer,
            bool isOverRenderer,
            ref PointerRoutingState state,
            ulong generation,
            ulong routingRevision)
        {
            if (!ExecuteReferenceLayerBoundaryScan(
                    pointerIndex,
                    pointerId,
                    ref state,
                    generation,
                    routingRevision))
            {
                return false;
            }
            if (!HasPointerRoutingStateAuthority(
                    generation,
                    routingRevision,
                    pointerIndex,
                    pointerId))
            {
                return false;
            }
            if (wasOverRenderer && !isOverRenderer &&
                !CommitPointerRendererHover(
                    pointerIndex,
                    pointerId,
                    false,
                    ref state,
                    generation,
                    routingRevision))
            {
                return false;
            }
            if (wasOverRenderer && !isOverRenderer &&
                !ExecuteDotLottieInteractions(
                    LottieAnimatorInteractionType.PointerExit,
                    string.Empty,
                    null,
                    generation,
                    false,
                    true,
                    false))
            {
                return false;
            }
            if (!HasPointerRoutingStateAuthority(
                    generation,
                    routingRevision,
                    pointerIndex,
                    pointerId))
            {
                return false;
            }
            if (!wasOverRenderer && isOverRenderer &&
                !CommitPointerRendererHover(
                    pointerIndex,
                    pointerId,
                    true,
                    ref state,
                    generation,
                    routingRevision))
            {
                return false;
            }
            if (!wasOverRenderer && isOverRenderer &&
                !ExecuteDotLottieInteractions(
                    LottieAnimatorInteractionType.PointerEnter,
                    string.Empty,
                    null,
                    generation,
                    false,
                    true,
                    false))
            {
                return false;
            }
            return HasPointerRoutingStateAuthority(
                generation,
                routingRevision,
                pointerIndex,
                pointerId);
        }

        private bool CommitPointerRendererHover(
            int pointerIndex,
            int pointerId,
            bool isOverRenderer,
            ref PointerRoutingState state,
            ulong generation,
            ulong routingRevision)
        {
            if (!HasPointerRoutingStateAuthority(
                    generation,
                    routingRevision,
                    pointerIndex,
                    pointerId))
            {
                return false;
            }
            state = pointerRoutingStates[pointerIndex];
            state.IsOverRenderer = isOverRenderer;
            pointerRoutingStates[pointerIndex] = state;
            return true;
        }

        private void UpdateExplicitPointerLayer(
            LottieAnimatorInteractionType type,
            ulong[] layerHits,
            ref PointerRoutingState state)
        {
            ReadOnlySpan<LottieAnimatorInteraction> interactions =
                animatorRuntime.Controller.Interactions;
            for (var index = 0; index < interactions.Length; index++)
            {
                LottieAnimatorInteraction interaction = interactions[index];
                if (interaction != null && interaction.Type == type &&
                    interaction.HasLayerName && IsLayerHit(layerHits, index))
                {
                    state.HoveredLayerName = interaction.LayerName;
                }
            }
        }

        private bool ExecutePointerInteractionsAtPoint(
            LottieAnimatorInteractionType type,
            ulong[] layerHits,
            ulong generation,
            bool trustedUserInteraction)
        {
            ReadOnlySpan<LottieAnimatorInteraction> interactions =
                animatorRuntime.Controller.Interactions;
            for (var index = 0; index < interactions.Length; index++)
            {
                LottieAnimatorInteraction interaction = interactions[index];
                if (interaction == null || interaction.Type != type)
                    continue;
                if (interaction.HasLayerName && !IsLayerHit(layerHits, index))
                    continue;
                if (!ExecuteDotLottieInteractionActions(
                        interaction,
                        generation,
                        trustedUserInteraction) ||
                    !HasInteractionActionAuthority(generation))
                {
                    return false;
                }
            }
            return HasInteractionActionAuthority(generation);
        }

        private bool ExecutePointerClickInteractions(
            ulong[] clickedLayerHits,
            ulong generation,
            bool trustedUserInteraction)
        {
            ReadOnlySpan<LottieAnimatorInteraction> interactions =
                animatorRuntime.Controller.Interactions;
            for (var index = 0; index < interactions.Length; index++)
            {
                LottieAnimatorInteraction interaction = interactions[index];
                if (interaction == null ||
                    interaction.Type != LottieAnimatorInteractionType.Click)
                {
                    continue;
                }
                if (interaction.HasLayerName && !IsLayerHit(clickedLayerHits, index))
                    continue;
                if (!ExecuteDotLottieInteractionActions(
                        interaction,
                        generation,
                        trustedUserInteraction) ||
                    !HasInteractionActionAuthority(generation))
                {
                    return false;
                }
            }
            return HasInteractionActionAuthority(generation);
        }

        private bool ExecuteReferenceLayerBoundaryScan(
            int pointerIndex,
            int pointerId,
            ref PointerRoutingState state,
            ulong generation,
            ulong routingRevision)
        {
            ReadOnlySpan<LottieAnimatorInteraction> interactions =
                animatorRuntime.Controller.Interactions;
            string oldLayer = state.HoveredLayerName ?? string.Empty;
            string enteredLayer = oldLayer;
            bool hit = false;
            int sequenceCount = 0;
            for (var index = 0; index < interactions.Length; index++)
            {
                LottieAnimatorInteraction interaction = interactions[index];
                if (interaction == null || !interaction.HasLayerName ||
                    (interaction.Type != LottieAnimatorInteractionType.PointerEnter &&
                     interaction.Type != LottieAnimatorInteractionType.PointerExit) ||
                    !IsLayerHit(state.CurrentLayerHits, index))
                {
                    continue;
                }

                hit = true;
                if (string.Equals(enteredLayer, interaction.LayerName, StringComparison.Ordinal))
                    break;
                enteredLayer = interaction.LayerName;
                state.BoundaryLayerSequence[sequenceCount++] = index;
            }

            if (!hit && oldLayer.Length > 0)
                enteredLayer = string.Empty;
            state.HoveredLayerName = enteredLayer;
            pointerRoutingStates[pointerIndex] = state;

            if (!hit && oldLayer.Length > 0)
            {
                for (var index = 0; index < interactions.Length; index++)
                {
                    LottieAnimatorInteraction interaction = interactions[index];
                    if (interaction == null ||
                        interaction.Type != LottieAnimatorInteractionType.PointerExit ||
                        !interaction.HasLayerName || !string.Equals(
                            interaction.LayerName,
                            oldLayer,
                            StringComparison.Ordinal))
                    {
                        continue;
                    }
                    if (!ExecuteDotLottieInteractionActions(interaction, generation, false))
                        return false;
                }
            }
            else
            {
                for (var sequenceIndex = 0;
                     sequenceIndex < sequenceCount;
                     sequenceIndex++)
                {
                    string layerName =
                        interactions[state.BoundaryLayerSequence[sequenceIndex]].LayerName;
                    for (var index = 0; index < interactions.Length; index++)
                    {
                        LottieAnimatorInteraction interaction = interactions[index];
                        if (interaction == null ||
                            interaction.Type != LottieAnimatorInteractionType.PointerEnter ||
                            !interaction.HasLayerName || !string.Equals(
                                interaction.LayerName,
                                layerName,
                                StringComparison.Ordinal))
                        {
                            continue;
                        }
                        if (!ExecuteDotLottieInteractionActions(interaction, generation, false))
                            return false;
                    }
                }
            }

            return HasPointerRoutingStateAuthority(
                generation,
                routingRevision,
                pointerIndex,
                pointerId);
        }

        private bool HasInteractionActionAuthority(ulong generation)
        {
            return generation == stateMachineGeneration && IsDotLottieV2Runtime;
        }

        private bool HasPointerRoutingStateAuthority(
            ulong generation,
            ulong routingRevision,
            int pointerIndex,
            int pointerId)
        {
            return HasInteractionActionAuthority(generation) &&
                   routingRevision == pointerRoutingRevision &&
                   pointerIndex >= 0 && pointerIndex < pointerRoutingStates.Length &&
                   pointerRoutingStates[pointerIndex].IsTracked &&
                   pointerRoutingStates[pointerIndex].PointerId == pointerId;
        }

        private bool SnapshotPointerLayerHits(
            ref PointerRoutingState state,
            bool isOverRenderer,
            Vector2 compositionPoint)
        {
            ReadOnlySpan<LottieAnimatorInteraction> interactions =
                animatorRuntime.Controller.Interactions;
            EnsurePointerLayerHitCapacity(ref state, interactions.Length);
            ClearLayerHits(state.CurrentLayerHits);
            if (!isOverRenderer)
                return true;
            for (var index = 0; index < interactions.Length; index++)
            {
                LottieAnimatorInteraction interaction = interactions[index];
                if (interaction == null || !interaction.HasLayerName)
                    continue;
                if (!TryHitTestPointerLayer(
                        interaction.LayerName,
                        compositionPoint,
                        out bool hit))
                {
                    return false;
                }
                if (hit)
                    SetLayerHit(state.CurrentLayerHits, index);
            }
            return true;
        }

        private static void EnsurePointerLayerHitCapacity(
            ref PointerRoutingState state,
            int interactionCount)
        {
            int wordCount = (interactionCount + 63) >> 6;
            if (wordCount == 0)
            {
                state.CurrentLayerHits ??= Array.Empty<ulong>();
            }
            else if (state.CurrentLayerHits == null ||
                state.CurrentLayerHits.Length < wordCount)
            {
                state.CurrentLayerHits = new ulong[wordCount];
            }
            if (state.BoundaryLayerSequence == null ||
                state.BoundaryLayerSequence.Length < interactionCount)
            {
                state.BoundaryLayerSequence = interactionCount == 0
                    ? Array.Empty<int>()
                    : new int[interactionCount];
            }
        }

        private static bool IsLayerHit(ulong[] hits, int interactionIndex)
        {
            int wordIndex = interactionIndex >> 6;
            return hits != null && wordIndex < hits.Length &&
                   (hits[wordIndex] & (1UL << (interactionIndex & 63))) != 0;
        }

        private static void SetLayerHit(ulong[] hits, int interactionIndex)
        {
            hits[interactionIndex >> 6] |= 1UL << (interactionIndex & 63);
        }

        private static void ClearLayerHits(ulong[] hits)
        {
            if (hits != null && hits.Length > 0)
                Array.Clear(hits, 0, hits.Length);
        }

        private bool TryHitTestPointerLayer(
            string exactLayerName,
            Vector2 compositionPoint,
            out bool hit)
        {
            if (TryHitTestLayer(
                    exactLayerName,
                    compositionPoint,
                    out hit,
                    out string hitFailure))
            {
                return true;
            }
            ReportStateMachineError(
                $"State machine '{ActiveStateMachineId}' cannot route exact layer " +
                $"'{exactLayerName}' on {ActiveRenderPath}: {hitFailure}");
            return false;
        }

        private int GetOrCreatePointerRoutingState(int pointerId)
        {
            for (var index = 0; index < pointerRoutingStates.Length; index++)
            {
                if (pointerRoutingStates[index].IsTracked &&
                    pointerRoutingStates[index].PointerId == pointerId)
                {
                    return index;
                }
            }
            for (var index = 0; index < pointerRoutingStates.Length; index++)
            {
                if (pointerRoutingStates[index].IsTracked)
                    continue;
                PointerRoutingState reused = pointerRoutingStates[index];
                reused.PointerId = pointerId;
                reused.IsTracked = true;
                reused.IsOverRenderer = false;
                reused.IsCaptured = false;
                reused.PressedOverRenderer = false;
                reused.PressedTrustedUserInteraction = false;
                reused.CompositionPoint = default;
                reused.HoveredLayerName = string.Empty;
                ClearLayerHits(reused.CurrentLayerHits);
                pointerRoutingStates[index] = reused;
                return index;
            }
            int newIndex = pointerRoutingStates.Length;
            Array.Resize(ref pointerRoutingStates, Math.Max(4, newIndex * 2));
            pointerRoutingStates[newIndex] = new PointerRoutingState
            {
                PointerId = pointerId,
                IsTracked = true
            };
            return newIndex;
        }

        private bool TryHitTestLayer(
            string exactLayerName,
            Vector2 compositionPoint,
            out bool hit,
            out string failure)
        {
            if (backend is ManagedMeshBackend managed)
                return managed.TryHitTestLayer(exactLayerName, compositionPoint, out hit, out failure);
            if (backend is ThorVGBackend native)
                return native.TryHitTestLayer(exactLayerName, compositionPoint, out hit, out failure);
            hit = false;
            failure = "the active renderer has no exact-layer hit-test backend";
            return false;
        }

        private bool ValidateLayerHitTestCapability(out string failure)
        {
            failure = string.Empty;
            LottieAnimatorController runtimeController = ActiveController;
            if (runtimeController == null ||
                runtimeController.SemanticMode != LottieAnimatorSemanticMode.DotLottieV2)
            {
                return true;
            }
            ReadOnlySpan<LottieAnimatorInteraction> interactions =
                runtimeController.Interactions;
            for (var index = 0; index < interactions.Length; index++)
            {
                LottieAnimatorInteraction interaction = interactions[index];
                if (interaction == null || !interaction.HasLayerName ||
                    string.IsNullOrEmpty(interaction.LayerName))
                {
                    continue;
                }
                bool alreadyChecked = false;
                for (var earlier = 0; earlier < index; earlier++)
                {
                    LottieAnimatorInteraction candidate = interactions[earlier];
                    if (candidate != null && candidate.HasLayerName &&
                        string.Equals(
                            candidate.LayerName,
                            interaction.LayerName,
                            StringComparison.Ordinal))
                    {
                        alreadyChecked = true;
                        break;
                    }
                }
                if (alreadyChecked)
                    continue;
                if (TryHitTestLayer(
                        interaction.LayerName,
                        Vector2.zero,
                        out _,
                        out string hitFailure))
                {
                    continue;
                }
                failure =
                    $"State machine '{runtimeController.MachineId}' is not runnable on " +
                    $"{ActiveRenderPath}: exact layer '{interaction.LayerName}' cannot be " +
                    $"queried ({hitFailure}).";
                return false;
            }
            return true;
        }

        private void ResetPointerRouting()
        {
            pointerRoutingRevision++;
            pointerRoutingStates = Array.Empty<PointerRoutingState>();
        }

        private bool NotifyInputChange(
            in LottieStateMachineInputChange change,
            ulong generation,
            ulong revision)
        {
            if (change.Changed)
                StateMachineInputChanged?.Invoke(change);
            return HasStateMachineAuthority(generation, revision);
        }

        private bool NotifyTransition(
            string previous,
            string next,
            bool tweened,
            ulong generation)
        {
            ulong revision = playbackRevision;
            StateMachineTransitioned?.Invoke(
                new LottieStateMachineTransitionEvent(previous, next, tweened));
            return HasStateMachineAuthority(generation, revision);
        }

        private bool NotifyStateExit(string stateName, ulong generation)
        {
            ulong revision = playbackRevision;
            StateMachineStateExited?.Invoke(stateName);
            return HasStateMachineAuthority(generation, revision);
        }

        private bool NotifyStateEnter(LottieAnimatorState state, ulong generation)
        {
            ulong revision = playbackRevision;
            StateMachineStateEntered?.Invoke(state?.Name ?? string.Empty);
            if (!HasStateMachineAuthority(generation, revision))
                return false;
            StateChanged?.Invoke(state);
            return HasStateMachineAuthority(generation, revision);
        }

        private bool HasStateMachineAuthority(ulong generation, ulong revision)
        {
            return generation == stateMachineGeneration && revision == playbackRevision &&
                   IsDotLottieV2Runtime && animatorRuntime.Controller == ActiveController;
        }

        private void ApplyDotLottieFinal(LottieAnimatorState state, ulong generation)
        {
            if (state == null || !state.HasFinal || !state.Final ||
                generation != stateMachineGeneration)
            {
                return;
            }
            StopDotLottieStateMachine(true);
        }

        private void ReportStateMachineError(string message)
        {
            lastStateMachineError = message ?? string.Empty;
            StateMachineError?.Invoke(message);
            Debug.LogError(message, this);
        }

        private void Prepare()
        {
            playbackRevision++;
            playing = false;
            if (preparedAsset != asset)
            {
                preparedAsset = asset;
                activeThemeId = asset != null ? asset.InitialThemeId : string.Empty;
                warnedAboutFallback = false;
                warnedAboutMarkerReplayLimit = false;
            }
            EnsureBindingState();
            ReleaseBackend();
            ReleasePreparedMaterial();
            CacheComponents();
            ApplyRendererSettings();
            SetBackgroundVisualEnabled(false);
            timeSeconds = 0f;
            segmentStart = 0f;
            segmentEnd = asset != null ? asset.DurationSeconds : 0f;
            pingPongForward = true;

            if (asset == null || !asset.IsValid)
                return;

            if (!EnsureMaterial())
                return;
            bool tryNative = backendPreference != LottieBackendPreference.Managed &&
                             (backendPreference == LottieBackendPreference.Native ||
                              asset.PreferredRenderPath == RenderPath.Native);
            if (tryNative)
            {
                var native = new ThorVGBackend();
                var nativeFailure = string.Empty;
                try
                {
                    if (native.Supports(asset, RenderPath.Native) &&
                        native.TryPrepare(this, asset, out nativeFailure))
                    {
                        backend = native;
                        if (!ValidateLayerHitTestCapability(out string layerFailure))
                        {
                            ReportStateMachineError(layerFailure);
                            ReleaseBackend();
                            return;
                        }
                        UpdateBackgroundVisual();
                        return;
                    }
                }
                catch
                {
                    native.Dispose();
                    throw;
                }

                native.Dispose();
                if (string.IsNullOrEmpty(nativeFailure))
                    nativeFailure = "no ThorVG binary is available for this platform";
                WarnAboutFallback(nativeFailure);
            }

            var managed = new ManagedMeshBackend();
            if (!managed.Supports(asset, RenderPath.Mesh))
            {
                managed.Dispose();
                Debug.LogError(
                    $"Lottie asset '{asset.name}' could not start its preferred backend and has no mesh-able baked frames.",
                    this);
                return;
            }

            try
            {
                backend = managed;
                backend.Prepare(this, asset);
                ApplyBindingState();
                if (!ValidateLayerHitTestCapability(out string layerFailure))
                {
                    ReportStateMachineError(layerFailure);
                    ReleaseBackend();
                    return;
                }
                UpdateBackgroundVisual();
            }
            catch
            {
                backend = null;
                managed.Dispose();
                throw;
            }
        }

        private bool TrySetNumericBinding(
            string bindingId,
            LottieBindingValueKind kind,
            Vector4 value)
        {
            if (!IsFinite(value))
                return false;
            int index = FindBinding(bindingId, kind);
            if (index < 0)
                return false;
            Vector4 previousValue = bindingNumericValues[index];
            byte previousAssigned = assignedBindings[index];
            bindingNumericValues[index] = value;
            assignedBindings[index] = 1;
            if (ApplyBindingState())
                return true;

            bindingNumericValues[index] = previousValue;
            assignedBindings[index] = previousAssigned;
            ApplyBindingState();
            return false;
        }

        private int FindBinding(string bindingId, LottieBindingValueKind? requiredKind)
        {
            if (asset == null || string.IsNullOrEmpty(bindingId))
                return -1;
            EnsureBindingState();
            ReadOnlySpan<LottieBinding> available = asset.Bindings;
            for (var index = 0; index < available.Length; index++)
            {
                if (!string.Equals(available[index].Id, bindingId, StringComparison.Ordinal))
                    continue;
                return !requiredKind.HasValue || available[index].ValueKind == requiredKind.Value
                    ? index
                    : -1;
            }
            return -1;
        }

        private void EnsureBindingState()
        {
            if (bindingAsset == asset)
                return;
            bindingAsset = asset;
            warnedAboutManagedBindings = false;
            int count = asset != null ? asset.Bindings.Length : 0;
            bindingNumericValues = count > 0 ? new Vector4[count] : Array.Empty<Vector4>();
            bindingBooleanValues = count > 0 ? new bool[count] : Array.Empty<bool>();
            bindingTextValues = count > 0 ? new string[count] : Array.Empty<string>();
            assignedBindings = count > 0 ? new byte[count] : Array.Empty<byte>();
            if (asset == null)
                return;
            ReadOnlySpan<LottieBinding> available = asset.Bindings;
            for (var index = 0; index < available.Length; index++)
            {
                bindingNumericValues[index] = available[index].NumericFallback;
                bindingBooleanValues[index] = available[index].BooleanFallback;
                bindingTextValues[index] = available[index].TextFallback;
            }
        }

        private bool ApplyBindingState()
        {
            playbackRevision++;
            if (!isActiveAndEnabled || backend == null)
                return true;
            if (backend is ThorVGBackend native)
            {
                if (!native.TryApplyBindings(this, out string failure))
                {
                    Debug.LogWarning($"Lottie binding update failed: {failure}", this);
                    return false;
                }
                native.Evaluate(timeSeconds);
                return true;
            }

            if (backend is ManagedMeshBackend managed)
            {
                managed.ClearPropertyOverrides();
                var applied = true;
                ReadOnlySpan<LottieBinding> available = asset.Bindings;
                for (var index = 0; index < assignedBindings.Length; index++)
                {
                    if (assignedBindings[index] == 0)
                        continue;
                    LottieBinding binding = available[index];
                    if (binding.ValueKind is LottieBindingValueKind.Text or
                        LottieBindingValueKind.Json or LottieBindingValueKind.Boolean ||
                        !managed.TrySetPropertyOverride(
                            LottieAsset.ComputePropertyId(binding.PropertyPath.AsSpan()),
                            binding.ValueKind,
                            bindingNumericValues[index],
                            true))
                    {
                        applied = false;
                    }
                }
                managed.Evaluate(timeSeconds);
                if (applied)
                    return true;
            }

            if (!warnedAboutManagedBindings)
            {
                warnedAboutManagedBindings = true;
                Debug.LogWarning(
                    $"Lottie asset '{asset.name}' has a binding outside its encoded managed static or " +
                    "topology-stable morph channels. Select the native backend for arbitrary property or text " +
                    "bindings; unencoded managed channels remain at their deterministic fallback.",
                    this);
            }
            return false;
        }

        internal string[] BuildRuntimeTextOverrides(LottieTextPlan plan)
        {
            EnsureBindingState();
            ReadOnlySpan<LottieTextLayerPlan> layers = plan != null
                ? plan.Layers
                : ReadOnlySpan<LottieTextLayerPlan>.Empty;
            var result = new string[layers.Length];
            if (asset == null || layers.Length == 0)
                return result;

            ReadOnlySpan<LottieBinding> available = asset.Bindings;
            for (var layerIndex = 0; layerIndex < layers.Length; layerIndex++)
            {
                LottieTextLayerPlan layer = layers[layerIndex];
                if (layer == null || !layer.RequiresRuntimeGeneration)
                    continue;
                for (var bindingIndex = 0; bindingIndex < available.Length; bindingIndex++)
                {
                    if (available[bindingIndex].ValueKind != LottieBindingValueKind.Text ||
                        assignedBindings[bindingIndex] == 0 ||
                        !string.Equals(
                            available[bindingIndex].Id,
                            layer.DynamicTextKey,
                            StringComparison.Ordinal))
                    {
                        continue;
                    }
                    result[layerIndex] = bindingTextValues[bindingIndex];
                    break;
                }
            }
            return result;
        }

        private bool TryReloadRuntimeText(
            out string failure,
            out bool attemptedReprepare)
        {
            attemptedReprepare = false;
            failure = string.Empty;
            if (!isActiveAndEnabled || backend == null)
                return true;
            if (backend is not ThorVGBackend native)
            {
                failure = "dynamic text requires the Native backend on an active renderer";
                return false;
            }
            if (!native.TryValidateRuntimeTextState(this, out failure))
                return false;

            attemptedReprepare = true;
            if (ReprepareVariantPreservingPlayback() && backend is ThorVGBackend)
                return true;
            failure = "ThorVG could not reload the shaped local-glyph animation";
            return false;
        }

        private void RestoreRuntimeTextAfterFailedReload(bool attemptedReprepare)
        {
            playbackRevision++;
            if (attemptedReprepare && isActiveAndEnabled)
                ReprepareVariantPreservingPlayback();
        }

        private bool HasAssignedRuntimeText()
        {
            if (asset == null)
                return false;
            ReadOnlySpan<LottieBinding> available = asset.Bindings;
            for (var index = 0; index < assignedBindings.Length; index++)
            {
                if (assignedBindings[index] != 0 &&
                    available[index].ValueKind == LottieBindingValueKind.Text)
                {
                    return true;
                }
            }
            return false;
        }

        private static bool HasDynamicTextLayer(LottieTextPlan plan, string bindingId)
        {
            if (plan == null)
                return false;
            ReadOnlySpan<LottieTextLayerPlan> layers = plan.Layers;
            for (var index = 0; index < layers.Length; index++)
            {
                LottieTextLayerPlan layer = layers[index];
                if (layer != null && layer.SupportsDynamicText &&
                    string.Equals(layer.DynamicTextKey, bindingId, StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return false;
        }

        internal string BuildNativeBindingSlotJson()
        {
            if (asset == null || assignedBindings.Length == 0)
                return string.Empty;
            StringBuilder json = null;
            ReadOnlySpan<LottieBinding> available = asset.Bindings;
            for (var index = 0; index < assignedBindings.Length; index++)
            {
                if (assignedBindings[index] == 0)
                    continue;
                LottieBinding binding = available[index];
                if (binding.ValueKind is LottieBindingValueKind.Json or LottieBindingValueKind.Text)
                    continue;
                json ??= new StringBuilder(128).Append('{');
                if (json.Length > 1)
                    json.Append(',');
                AppendJsonString(json, binding.SlotId);
                json.Append(":{\"p\":{\"a\":0,\"k\":");
                AppendBindingValue(json, index, binding.ValueKind);
                json.Append("}}");
            }
            if (json == null)
                return string.Empty;
            return json.Append('}').ToString();
        }

        private void AppendBindingValue(
            StringBuilder json,
            int index,
            LottieBindingValueKind kind)
        {
            if (kind == LottieBindingValueKind.Boolean)
            {
                json.Append(bindingBooleanValues[index] ? '1' : '0');
                return;
            }
            Vector4 value = bindingNumericValues[index];
            if (kind == LottieBindingValueKind.Number)
            {
                AppendFinite(json, value.x);
                return;
            }
            int count = kind switch
            {
                LottieBindingValueKind.Vector2 => 2,
                LottieBindingValueKind.Vector3 => 3,
                _ => 4
            };
            json.Append('[');
            for (var component = 0; component < count; component++)
            {
                if (component > 0)
                    json.Append(',');
                AppendFinite(json, value[component]);
            }
            json.Append(']');
        }

        private static void AppendFinite(StringBuilder json, float value)
        {
            json.Append(value.ToString("R", CultureInfo.InvariantCulture));
        }

        private static void AppendJsonString(StringBuilder json, string value)
        {
            json.Append('"');
            for (var index = 0; index < value.Length; index++)
            {
                char character = value[index];
                switch (character)
                {
                    case '"': json.Append("\\\""); break;
                    case '\\': json.Append("\\\\"); break;
                    case '\b': json.Append("\\b"); break;
                    case '\f': json.Append("\\f"); break;
                    case '\n': json.Append("\\n"); break;
                    case '\r': json.Append("\\r"); break;
                    case '\t': json.Append("\\t"); break;
                    default:
                        if (character < ' ')
                            json.Append("\\u").Append(((int)character).ToString("x4"));
                        else
                            json.Append(character);
                        break;
                }
            }
            json.Append('"');
        }

        private static bool IsFinite(Vector4 value)
        {
            return !float.IsNaN(value.x) && !float.IsInfinity(value.x) &&
                   !float.IsNaN(value.y) && !float.IsInfinity(value.y) &&
                   !float.IsNaN(value.z) && !float.IsInfinity(value.z) &&
                   !float.IsNaN(value.w) && !float.IsInfinity(value.w);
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

        private bool ReprepareVariantPreservingPlayback()
        {
            playbackRevision++;
            if (!isActiveAndEnabled)
                return true;

            float retainedTime = timeSeconds;
            float retainedSegmentStart = segmentStart;
            float retainedSegmentEnd = segmentEnd;
            bool retainedPlaying = playing;
            bool retainedPingPongForward = pingPongForward;
            Prepare();
            segmentStart = retainedSegmentStart;
            segmentEnd = retainedSegmentEnd;
            timeSeconds = asset != null
                ? Mathf.Clamp(retainedTime, 0f, asset.DurationSeconds)
                : 0f;
            pingPongForward = retainedPingPongForward;
            playing = retainedPlaying && backend != null;
            backend?.Evaluate(timeSeconds);
            playbackRevision++;
            return backend != null;
        }

        private void WarnAboutFallback(string reason)
        {
            if (warnedAboutFallback)
                return;
            warnedAboutFallback = true;
            string requirement = asset.NativeFeatures != LottieFeature.None
                ? asset.NativeFeatures.ToString()
                : asset.Bindings.Length > 0
                    ? "runtime binding slot application"
                    : "its imported native route";
            Debug.LogWarning(
                $"Lottie asset '{asset.name}' requires the native path for {requirement}, but {reason}. " +
                "Rendering the baked mesh-able subset; parity features are skipped.",
                this);
        }

        private float Repeat(float previous, float deltaSeconds, float start, float end)
        {
            var length = (double)end - start;
            var repeated = ((double)previous - start + deltaSeconds) % length;
            if (repeated < 0d)
                repeated += length;
            return start + (float)repeated;
        }

        private float Reflect(float previous, float deltaSeconds, float start, float end)
        {
            var length = (double)end - start;
            var period = length * 2d;
            var offset = (double)previous - start;
            var phase = pingPongForward ? offset : period - offset;
            phase = (phase + deltaSeconds) % period;
            if (phase < 0d)
                phase += period;

            if (phase < length)
            {
                pingPongForward = true;
                return start + (float)phase;
            }

            pingPongForward = false;
            return end - (float)(phase - length);
        }

        private bool RaiseLoopMarkers(
            float previous,
            float deltaSeconds,
            float start,
            float end,
            ulong expectedRevision)
        {
            if (!HasMarkersInRange(start, end))
                return true;

            var forward = deltaSeconds > 0f;
            var remaining = Math.Abs((double)deltaSeconds);
            var current = (double)previous;
            var traversals = 0;
            while (remaining > 0d)
            {
                if (traversals >= MaxMarkerTraversalsPerAdvance)
                {
                    WarnAboutMarkerReplayLimit();
                    return true;
                }
                traversals++;

                var boundary = forward ? end : start;
                var distance = Math.Abs(boundary - current);
                var arrivesWithoutWrapping = forward ? remaining < distance : remaining <= distance;
                if (arrivesWithoutWrapping)
                {
                    var next = current + (forward ? remaining : -remaining);
                    return RaiseMarkers(
                        (float)current,
                        (float)next,
                        forward,
                        expectedRevision);
                }

                if (!RaiseMarkers((float)current, boundary, forward, expectedRevision))
                    return false;
                remaining -= distance;
                current = forward ? start : end;
                if (!RaiseMarkersAt((float)current, expectedRevision))
                    return false;
            }

            return true;
        }

        private bool RaisePingPongMarkers(
            float previous,
            float deltaSeconds,
            float start,
            float end,
            bool initialForward,
            ulong expectedRevision)
        {
            if (!HasMarkersInRange(start, end))
                return true;

            var forward = deltaSeconds > 0f ? initialForward : !initialForward;
            var remaining = Math.Abs((double)deltaSeconds);
            var current = (double)previous;
            var traversals = 0;
            while (remaining > 0d)
            {
                if (traversals >= MaxMarkerTraversalsPerAdvance)
                {
                    WarnAboutMarkerReplayLimit();
                    return true;
                }
                traversals++;

                var boundary = forward ? end : start;
                var distance = Math.Abs(boundary - current);
                if (remaining < distance)
                {
                    var next = current + (forward ? remaining : -remaining);
                    return RaiseMarkers(
                        (float)current,
                        (float)next,
                        forward,
                        expectedRevision);
                }

                if (!RaiseMarkers((float)current, boundary, forward, expectedRevision))
                    return false;
                remaining -= distance;
                current = boundary;
                forward = !forward;
            }

            return true;
        }

        private void WarnAboutMarkerReplayLimit()
        {
            if (warnedAboutMarkerReplayLimit)
                return;

            warnedAboutMarkerReplayLimit = true;
            Debug.LogWarning(
                $"Marker events for Lottie asset '{asset.name}' exceeded {MaxMarkerTraversalsPerAdvance} " +
                "timeline traversals in one Advance call. Remaining marker callbacks were skipped; " +
                "playback time was still advanced.",
                this);
        }

        private bool HasMarkersInRange(float start, float end)
        {
            if (MarkerReached == null || asset == null)
                return false;

            var markers = asset.Markers;
            for (var i = 0; i < markers.Length; i++)
            {
                if (markers[i].TimeSeconds >= start && markers[i].TimeSeconds <= end)
                    return true;
            }
            return false;
        }

        private bool RaiseMarkers(
            float previous,
            float next,
            bool forward,
            ulong expectedRevision)
        {
            var callback = MarkerReached;
            if (callback == null || asset == null)
                return true;

            var markers = asset.Markers;
            if (forward)
            {
                for (var i = 0; i < markers.Length; i++)
                {
                    var markerTime = markers[i].TimeSeconds;
                    if (markerTime > previous && markerTime <= next)
                    {
                        callback(markers[i]);
                        if (playbackRevision != expectedRevision)
                            return false;
                    }
                }
                return true;
            }

            for (var index = markers.Length - 1; index >= 0;)
            {
                var markerTime = markers[index].TimeSeconds;
                var firstAtTime = index;
                while (firstAtTime > 0 && markers[firstAtTime - 1].TimeSeconds == markerTime)
                    firstAtTime--;
                if (markerTime < previous && markerTime >= next)
                {
                    for (var stableIndex = firstAtTime; stableIndex <= index; stableIndex++)
                    {
                        callback(markers[stableIndex]);
                        if (playbackRevision != expectedRevision)
                            return false;
                    }
                }
                index = firstAtTime - 1;
            }

            return true;
        }

        private bool RaiseMarkersAt(float time, ulong expectedRevision)
        {
            var callback = MarkerReached;
            if (callback == null || asset == null)
                return true;

            var markers = asset.Markers;
            for (var i = 0; i < markers.Length; i++)
            {
                if (markers[i].TimeSeconds == time)
                {
                    callback(markers[i]);
                    if (playbackRevision != expectedRevision)
                        return false;
                }
            }

            return true;
        }

        private void CacheComponents()
        {
            if (meshFilter == null)
                meshFilter = GetComponent<MeshFilter>();
            if (meshRenderer == null)
                meshRenderer = GetComponent<MeshRenderer>();
        }

        private void ResetStateBackground()
        {
            hasStateBackgroundColor = false;
            stateBackgroundColor = 0u;
            UpdateBackgroundVisual();
        }

        private static Color DecodeRgba(uint rgba)
        {
            return new Color32(
                (byte)(rgba >> 24),
                (byte)(rgba >> 16),
                (byte)(rgba >> 8),
                (byte)rgba);
        }

        private void UpdateBackgroundVisual()
        {
            Color32 color = EffectiveBackgroundColor;
            if (asset == null || !asset.IsValid || color.a == 0)
            {
                SetBackgroundVisualEnabled(false);
                return;
            }
            if (!EnsureBackgroundVisual())
                return;

            if (backgroundAssetWidth != asset.Width || backgroundAssetHeight != asset.Height)
            {
                float halfWidth = asset.Width / 200f;
                float halfHeight = asset.Height / 200f;
                backgroundVertices[0] = new Vector3(-halfWidth, -halfHeight);
                backgroundVertices[1] = new Vector3(halfWidth, -halfHeight);
                backgroundVertices[2] = new Vector3(halfWidth, halfHeight);
                backgroundVertices[3] = new Vector3(-halfWidth, halfHeight);
                backgroundMesh.Clear();
                backgroundMesh.vertices = backgroundVertices;
                backgroundMesh.uv = BackgroundUvs;
                backgroundMesh.triangles = BackgroundTriangles;
                backgroundMesh.RecalculateBounds();
                backgroundAssetWidth = asset.Width;
                backgroundAssetHeight = asset.Height;
                hasAppliedBackgroundColor = false;
            }
            if (!hasAppliedBackgroundColor ||
                appliedBackgroundColor.r != color.r ||
                appliedBackgroundColor.g != color.g ||
                appliedBackgroundColor.b != color.b ||
                appliedBackgroundColor.a != color.a)
            {
                for (var index = 0; index < backgroundVertexColors.Length; index++)
                    backgroundVertexColors[index] = color;
                backgroundMesh.colors32 = backgroundVertexColors;
                appliedBackgroundColor = color;
                hasAppliedBackgroundColor = true;
            }
            ApplyRendererSettings();
            SetBackgroundVisualEnabled(true);
        }

        private bool EnsureBackgroundVisual()
        {
            if (backgroundObject != null && backgroundMesh != null && backgroundRenderer != null)
                return true;

            ReleaseBackgroundVisual();
            Material backgroundMaterial = Resources.Load<Material>(DefaultUnlitMaterialResourcePath);
            if (backgroundMaterial == null)
            {
                Debug.LogError(
                    $"The package background material resource '{DefaultUnlitMaterialResourcePath}' is missing.",
                    this);
                return false;
            }

            backgroundObject = new GameObject("Lottie Background")
            {
                hideFlags = HideFlags.HideAndDontSave
            };
            Transform backgroundTransform = backgroundObject.transform;
            backgroundTransform.SetParent(transform, false);
            backgroundTransform.localPosition = new Vector3(0f, 0f, 0.001f);
            var filter = backgroundObject.AddComponent<MeshFilter>();
            backgroundRenderer = backgroundObject.AddComponent<MeshRenderer>();
            backgroundRenderer.sharedMaterial = backgroundMaterial;
            backgroundRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            backgroundRenderer.receiveShadows = false;
            backgroundRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            backgroundRenderer.reflectionProbeUsage =
                UnityEngine.Rendering.ReflectionProbeUsage.Off;

            backgroundMesh = new Mesh
            {
                name = "Lottie Background Quad",
                hideFlags = HideFlags.HideAndDontSave
            };
            filter.sharedMesh = backgroundMesh;
            backgroundProperties = new MaterialPropertyBlock();
            backgroundProperties.SetFloat(OpacityPropertyId, 1f);
            backgroundProperties.SetFloat(UseTexturePropertyId, 0f);
            backgroundProperties.SetFloat(LitPropertyId, 0f);
            backgroundProperties.SetFloat(FrameSelectionPropertyId, 0f);
            backgroundRenderer.SetPropertyBlock(backgroundProperties);
            backgroundAssetWidth = -1;
            backgroundAssetHeight = -1;
            hasAppliedBackgroundColor = false;
            return true;
        }

        private void SetBackgroundVisualEnabled(bool enabled)
        {
            if (backgroundRenderer != null)
                backgroundRenderer.enabled = enabled;
        }

        private void ReleaseBackgroundVisual()
        {
            if (backgroundRenderer != null)
                backgroundRenderer.enabled = false;
            if (backgroundObject != null)
                backgroundObject.SetActive(false);
            if (backgroundMesh != null)
            {
                if (Application.isPlaying)
                    Destroy(backgroundMesh);
                else
                    DestroyImmediate(backgroundMesh);
            }
            if (backgroundObject != null)
            {
                if (Application.isPlaying)
                    Destroy(backgroundObject);
                else
                    DestroyImmediate(backgroundObject);
            }
            backgroundObject = null;
            backgroundMesh = null;
            backgroundRenderer = null;
            backgroundProperties = null;
            backgroundAssetWidth = -1;
            backgroundAssetHeight = -1;
            hasAppliedBackgroundColor = false;
        }

        private void ApplyRendererSettings()
        {
            if (meshRenderer == null)
                return;
            meshRenderer.sortingLayerName = sortingLayerName;
            meshRenderer.sortingOrder = sortingOrder;
            if (backgroundRenderer != null)
            {
                backgroundRenderer.sortingLayerName = sortingLayerName;
                backgroundRenderer.sortingOrder = sortingOrder == int.MinValue
                    ? int.MinValue
                    : sortingOrder - 1;
            }
        }

        private bool EnsureMaterial()
        {
            if (meshRenderer == null)
                return false;

            Material source = materialOverride;
            if (source != null && !IsCompatibleMaterial(source, out string overrideFailure))
            {
                if (warnedMaterialOverride != source)
                {
                    warnedMaterialOverride = source;
                    Debug.LogWarning(
                        $"Lottie material override '{source.name}' is incompatible: {overrideFailure}. " +
                        "Using the package material so frame selection, gradients, native textures, " +
                        "premultiplied alpha, and lighting remain correct.",
                        this);
                }
                source = null;
            }

            if (source == null)
            {
                string resourcePath = lightingMode == LottieLightingMode.Lit
                    ? DefaultLitMaterialResourcePath
                    : DefaultUnlitMaterialResourcePath;
                source = Resources.Load<Material>(resourcePath);
                if (source == null)
                {
                    Debug.LogError(
                        $"The package material resource '{resourcePath}' is missing.",
                        this);
                    return false;
                }
                if (!IsCompatibleMaterial(source, out string packageFailure))
                {
                    Debug.LogError(
                        $"The package material resource '{resourcePath}' is incompatible: {packageFailure}.",
                        this);
                    return false;
                }

                preparedMaterial = source;
                ownsPreparedMaterial = false;
            }
            else
            {
                preparedMaterial = new Material(source)
                {
                    name = $"{source.name} ({lightingMode} Lottie Runtime)",
                    hideFlags = HideFlags.DontSave,
                    enableInstancing = true
                };
                ownsPreparedMaterial = true;
                preparedMaterial.SetFloat(
                    LitPropertyId,
                    lightingMode == LottieLightingMode.Lit ? 1f : 0f);
                if (lightingMode == LottieLightingMode.Lit)
                    preparedMaterial.EnableKeyword(LitShaderKeyword);
                else
                    preparedMaterial.DisableKeyword(LitShaderKeyword);
            }

            meshRenderer.sharedMaterial = preparedMaterial;
            return true;
        }

        internal static bool IsCompatibleMaterial(Material candidate, out string failure)
        {
            if (candidate == null)
            {
                failure = "the material is missing";
                return false;
            }
            if (candidate.shader == null ||
                !string.Equals(candidate.shader.name, CompatibleShaderName, StringComparison.Ordinal))
            {
                failure = $"its shader must be '{CompatibleShaderName}'";
                return false;
            }
            if (!candidate.HasProperty(OpacityPropertyId) ||
                !candidate.HasProperty(MainTexturePropertyId) ||
                !candidate.HasProperty(UseTexturePropertyId) ||
                !candidate.HasProperty(LitPropertyId) ||
                !candidate.HasProperty(GradientAtlasPropertyId) ||
                !candidate.HasProperty(FramePropertyId) ||
                !candidate.HasProperty(FrameSelectionPropertyId))
            {
                failure = "it does not expose the complete BabyCheese Lottie material property contract";
                return false;
            }

            failure = string.Empty;
            return true;
        }

        private void ReleaseBackend()
        {
            backend?.Dispose();
            backend = null;
        }

        internal void ReleaseResourcesForAssemblyReload()
        {
            playbackRevision++;
            ReleaseBackend();
            ReleasePreparedMaterial();
            ReleaseBackgroundVisual();
        }

        private void ReleasePreparedMaterial()
        {
            if (preparedMaterial == null)
                return;
            if (meshRenderer != null && meshRenderer.sharedMaterial == preparedMaterial)
                meshRenderer.sharedMaterial = null;
            if (ownsPreparedMaterial)
            {
                if (Application.isPlaying)
                    Destroy(preparedMaterial);
                else
                    DestroyImmediate(preparedMaterial);
            }
            preparedMaterial = null;
            ownsPreparedMaterial = false;
        }
    }
}
