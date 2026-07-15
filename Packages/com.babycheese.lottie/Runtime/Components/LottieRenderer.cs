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

        public event Action<LottieMarker> MarkerReached;
        public event Action<LottieAnimatorState> StateChanged;

        public LottieAsset Asset
        {
            get => asset;
            set
            {
                if (asset == value && controller == null)
                    return;
                bool leavingControllerMode = controller != null;
                controller = null;
                animatorRuntime = null;
                animatorRunning = false;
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
                bool shouldPlay = animatorRuntime != null ? animatorRunning : playing;
                controller = value;
                animatorRuntime = null;
                animatorRunning = false;
                ClearPendingAnimatorEntry();
                ClearAnimatorFailureCaches();
                playbackRevision++;
                if (!isActiveAndEnabled)
                    return;
                if (Application.isPlaying && controller != null)
                    InitializeAnimator(shouldPlay);
                else
                    Prepare();
            }
        }

        public LottieAnimatorState CurrentState => animatorRuntime?.CurrentState;
        public string CurrentStateName => animatorRuntime?.CurrentState?.Name ?? string.Empty;
        public string CurrentStateId => animatorRuntime?.CurrentState?.Id ?? string.Empty;
        public ReadOnlySpan<LottieAnimatorParameter> AnimatorParameters =>
            controller != null
                ? controller.Parameters
                : ReadOnlySpan<LottieAnimatorParameter>.Empty;

        public bool IsPlaying => playing;
        public bool IsStateMachineRunning =>
            Application.isPlaying && isActiveAndEnabled && animatorRuntime != null && animatorRunning;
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
                if (controller != null)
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

        private void Awake()
        {
            CacheComponents();
        }

        private void OnEnable()
        {
            CacheComponents();
            ApplyRendererSettings();
            if (Application.isPlaying && controller != null)
            {
                bool shouldPlay = animatorRuntime != null &&
                                  animatorRuntime.Controller == controller &&
                                  animatorRuntime.ControllerRevision == controller.Revision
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
        }

        private void OnDisable()
        {
            playbackRevision++;
            playing = false;
            animatorRunning = false;
            animatorRuntime = null;
            ClearPendingAnimatorEntry();
            ClearAnimatorFailureCaches();
            ReleaseBackend();
            ReleasePreparedMaterial();
        }

        private void OnDestroy()
        {
            playbackRevision++;
            animatorRunning = false;
            animatorRuntime = null;
            ClearPendingAnimatorEntry();
            ClearAnimatorFailureCaches();
            ReleaseBackend();
            ReleasePreparedMaterial();
        }

        private void Update()
        {
            if (!Application.isPlaying)
                return;

            if (controller != null && !EnsureAnimatorRuntime())
                return;
            if (animatorRuntime != null && !animatorRunning)
                return;
            if (asset == null || backend == null)
                return;
            if (!playing)
            {
                EvaluateAnimatorTransition(NormalizedTime, 0f, pingPongForward, true);
                return;
            }

            float stateSpeed = animatorRuntime?.CurrentState?.Speed ?? 1f;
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
            ApplyRendererSettings();
            if (!Application.isPlaying)
            {
                if (isActiveAndEnabled)
                    Prepare();
                return;
            }

            if (controller == null)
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

            if (animatorRuntime == null || animatorRuntime.Controller != controller ||
                animatorRuntime.ControllerRevision != controller.Revision)
            {
                InitializeAnimator(animatorRuntime != null ? animatorRunning : playOnEnable);
            }
        }

        public void Play()
        {
            if (controller != null)
            {
                animatorRunning = true;
                if (!EnsureAnimatorRuntime() || !isActiveAndEnabled)
                {
                    playbackRevision++;
                    return;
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
            if (controller != null)
                animatorRunning = true;
            playbackRevision++;
        }

        public void Pause()
        {
            playing = false;
            if (controller != null)
                animatorRunning = false;
            playbackRevision++;
        }

        public void Stop()
        {
            playing = false;
            if (controller != null)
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
            if (controller != null && pendingAnimatorEntry && asset.DurationSeconds > 0f)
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
            return controller != null && controller.HasState(stateName);
        }

        public bool HasState(int stateNameHash)
        {
            return controller != null && controller.HasState(stateNameHash);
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
            LottieAnimatorState state = controller.FindStateByName(stateName);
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
            LottieAnimatorState state = controller.FindStateByHash(stateNameHash);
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
            if (controller != null && !EnsureAnimatorRuntime())
                return;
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
            return rejectedController == controller &&
                   rejectedControllerRevision == controller.Revision &&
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
            return state != null && failedEntryController == controller &&
                   failedEntryControllerRevision == controller.Revision &&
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
            failedEntryController = controller;
            failedEntryControllerRevision = controller != null ? controller.Revision : 0;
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
            if (controller == null)
                return false;
            if (IsRejectedControllerDeferred())
                return false;
            if (animatorRuntime != null && animatorRuntime.Controller == controller &&
                animatorRuntime.ControllerRevision == controller.Revision &&
                (!isActiveAndEnabled || backend != null))
            {
                return true;
            }

            bool hasRetainedIntent = animatorRunning || animatorRuntime != null ||
                                     rejectedController == controller ||
                                     failedEntryController == controller;
            bool shouldPlay = hasRetainedIntent
                ? animatorRunning
                : Application.isPlaying && playOnEnable;
            return InitializeAnimator(shouldPlay);
        }

        private bool InitializeAnimator(bool shouldPlay)
        {
            if (controller == null)
            {
                animatorRuntime = null;
                return false;
            }
            if (IsRejectedControllerDeferred())
                return false;
            bool validController = controller.TryValidate(out string failure);
            if (validController && !controller.IsRunnable)
            {
                validController = false;
                failure = controller.ExecutionDiagnostic;
            }
            if (!validController)
            {
                bool shouldReport = rejectedController != controller ||
                                    rejectedControllerRevision != controller.Revision;
                rejectedController = controller;
                rejectedControllerRevision = controller.Revision;
                rejectedControllerRetryFrame =
                    Time.frameCount + RejectedControllerRetryFrames;
                animatorRuntime = null;
                animatorRunning = shouldPlay;
                playing = false;
                playbackRevision++;
                if (shouldReport)
                {
                    Debug.LogError(
                        $"Lottie Animator Controller '{controller.name}' could not start: {failure}",
                        this);
                }
                return false;
            }

            LottieAnimatorRuntime previousRuntime = animatorRuntime;
            bool canReuseRuntime = previousRuntime != null &&
                                   previousRuntime.Controller == controller &&
                                   previousRuntime.ControllerRevision == controller.Revision;
            LottieAnimatorState entryState = canReuseRuntime
                ? previousRuntime.CurrentState
                : controller.DefaultState;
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
                : new LottieAnimatorRuntime(controller);
            animatorRuntime = candidate;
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
            if (animatorRuntime == null || state == null || state.Motion == null ||
                !state.Motion.IsValid || float.IsNaN(normalizedTime) ||
                float.IsInfinity(normalizedTime))
            {
                return false;
            }
            if (IsAnimatorEntryFailureDeferred(state))
                return false;

            if (!isActiveAndEnabled)
            {
                loopMode = state.LoopMode;
                SetPlaybackAsset(state.Motion);
                segmentStart = 0f;
                segmentEnd = state.Motion.DurationSeconds;
                pingPongForward = true;
                pendingAnimatorEntry = true;
                pendingAnimatorNormalizedTime = Mathf.Clamp01(normalizedTime);
                timeSeconds = pendingAnimatorNormalizedTime * state.Motion.DurationSeconds;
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
                SetPlaybackAsset(state.Motion, true);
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
                    Debug.LogError(
                        $"Lottie state '{state.Name}' could not enter motion " +
                        $"'{state.Motion.name}': {preparationFailure}. {recovery}{rollbackFailure}",
                        this);
                }
                return false;
            }

            animatorRuntime.SetCurrentState(state);
            animatorForward = speed * state.Speed >= 0f;
            if (shouldPlay)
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

        private void ApplyRendererSettings()
        {
            if (meshRenderer == null)
                return;
            meshRenderer.sortingLayerName = sortingLayerName;
            meshRenderer.sortingOrder = sortingOrder;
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
