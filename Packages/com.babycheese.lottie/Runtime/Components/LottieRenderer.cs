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
    public sealed class LottieRenderer : MonoBehaviour
    {
        private const string DefaultUnlitMaterialResourcePath = "BabyCheese/LottieDefault";
        private const string DefaultLitMaterialResourcePath = "BabyCheese/LottieLit";
        private const string CompatibleShaderName = "BabyCheese/Lottie/Unlit";
        private const string LitShaderKeyword = "_LOTTIE_LIT";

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

        [NonSerialized] private LottiePlaybackRuntime runtime;
        private MeshFilter meshFilter;
        private MeshRenderer meshRenderer;
        private Material preparedMaterial;
        private bool ownsPreparedMaterial;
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

        private LottiePlaybackRuntime Runtime =>
            runtime ??= new LottiePlaybackRuntime(this);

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
        public RenderPath ActiveRenderPath => Runtime.ActiveRenderPath;

        /// <summary>
        /// Returns the native output texture after completing work currently pending on this
        /// renderer. A previously cached texture is CPU-readable only after LateUpdate (or while
        /// playback is paused); normal GPU rendering remains synchronized by LateUpdate.
        /// </summary>
        public Texture OutputTexture => Runtime.OutputTexture;
        public int VertexCount => meshFilter != null && meshFilter.sharedMesh != null
            ? meshFilter.sharedMesh.vertexCount
            : 0;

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

        internal MeshFilter MeshFilter => meshFilter;
        internal MeshRenderer MeshRenderer => meshRenderer;
        internal LottieAnimatorController DebugController => Runtime.DebugController;
        internal LottieAnimatorTransition DebugActiveTransition =>
            Runtime.DebugActiveTransition;
        internal string DebugTweenTargetStateName => Runtime.DebugTweenTargetStateName;

        internal string[] BuildRuntimeTextOverrides(LottieTextPlan plan) =>
            Runtime.BuildRuntimeTextOverrides(plan);
        internal string BuildNativeBindingSlotJson() => Runtime.BuildNativeBindingSlotJson();

        private void Awake()
        {
            CacheComponents();
            Runtime.OnAwake();
        }

        private void OnEnable()
        {
            CacheComponents();
            Runtime.OnEnable();
        }

        private void OnDisable()
        {
            runtime?.OnDisable();
            ReleasePreparedMaterial();
            ReleaseBackgroundVisual();
        }

        private void OnDestroy()
        {
            runtime?.OnDestroy();
            ReleasePreparedMaterial();
            ReleaseBackgroundVisual();
        }

        private void Update()
        {
            runtime?.Update();
        }

        private void LateUpdate()
        {
            runtime?.LateUpdate();
            if (!billboard)
                return;

            Camera mainCamera = Camera.main;
            if (mainCamera == null)
                return;
            Transform cameraTransform = mainCamera.transform;
            transform.rotation = Quaternion.LookRotation(cameraTransform.forward, cameraTransform.up);
        }

        private void OnValidate()
        {
            CacheComponents();
            Runtime.OnValidate();
        }

        internal void CacheComponents()
        {
            if (meshFilter == null)
                meshFilter = GetComponent<MeshFilter>();
            if (meshRenderer == null)
                meshRenderer = GetComponent<MeshRenderer>();
        }

        internal void UpdateBackgroundVisual(LottieAsset playbackAsset, Color effectiveColor)
        {
            Color32 color = effectiveColor;
            if (playbackAsset == null || !playbackAsset.IsValid || color.a == 0)
            {
                SetBackgroundVisualEnabled(false);
                return;
            }
            if (!EnsureBackgroundVisual())
                return;

            if (backgroundAssetWidth != playbackAsset.Width ||
                backgroundAssetHeight != playbackAsset.Height)
            {
                float halfWidth = playbackAsset.Width / 200f;
                float halfHeight = playbackAsset.Height / 200f;
                backgroundVertices[0] = new Vector3(-halfWidth, -halfHeight);
                backgroundVertices[1] = new Vector3(halfWidth, -halfHeight);
                backgroundVertices[2] = new Vector3(halfWidth, halfHeight);
                backgroundVertices[3] = new Vector3(-halfWidth, halfHeight);
                backgroundMesh.Clear();
                backgroundMesh.vertices = backgroundVertices;
                backgroundMesh.uv = BackgroundUvs;
                backgroundMesh.triangles = BackgroundTriangles;
                backgroundMesh.RecalculateBounds();
                backgroundAssetWidth = playbackAsset.Width;
                backgroundAssetHeight = playbackAsset.Height;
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

        internal void SetBackgroundVisualEnabled(bool enabled)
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

        internal void ApplyRendererSettings()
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

        internal bool EnsureMaterial(
            Material requestedOverride,
            LottieLightingMode requestedLightingMode,
            ref Material warnedOverride)
        {
            if (meshRenderer == null)
                return false;

            Material source = requestedOverride;
            if (source != null && !IsCompatibleMaterial(source, out string overrideFailure))
            {
                if (warnedOverride != source)
                {
                    warnedOverride = source;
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
                string resourcePath = requestedLightingMode == LottieLightingMode.Lit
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
                    name = $"{source.name} ({requestedLightingMode} Lottie Runtime)",
                    hideFlags = HideFlags.DontSave,
                    enableInstancing = true
                };
                ownsPreparedMaterial = true;
                preparedMaterial.SetFloat(
                    LitPropertyId,
                    requestedLightingMode == LottieLightingMode.Lit ? 1f : 0f);
                if (requestedLightingMode == LottieLightingMode.Lit)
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

        internal void ReleaseResourcesForAssemblyReload()
        {
            runtime?.ReleaseResourcesForAssemblyReload();
            ReleasePreparedMaterial();
            ReleaseBackgroundVisual();
        }

        internal void ReleasePreparedMaterial()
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

        internal void ForgetPreparedMaterial()
        {
            preparedMaterial = null;
            ownsPreparedMaterial = false;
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
