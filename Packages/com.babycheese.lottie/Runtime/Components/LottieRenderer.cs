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

    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class LottieRenderer : MonoBehaviour
    {
        private const string DefaultMaterialResourcePath = "BabyCheese/LottieDefault";
        private const int MaxMarkerTraversalsPerAdvance = 1024;

        [SerializeField] private LottieAsset asset;
        [SerializeField] private bool playOnEnable = true;
        [SerializeField] private LottieLoopMode loopMode = LottieLoopMode.Loop;
        [SerializeField] private LottieBackendPreference backendPreference;
        [SerializeField] private float speed = 1f;
        [SerializeField] private bool billboard;
        [SerializeField] private Material materialOverride;
        [SerializeField] private string sortingLayerName = "Default";
        [SerializeField] private int sortingOrder;

        private MeshFilter meshFilter;
        private MeshRenderer meshRenderer;
        private ILottieRenderBackend backend;
        private Material defaultMaterial;
        private float timeSeconds;
        private float segmentStart;
        private float segmentEnd;
        private bool playing;
        private bool pingPongForward = true;
        private bool warnedAboutFallback;
        private bool warnedAboutNativeLimitations;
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

        public event Action<LottieMarker> MarkerReached;

        public LottieAsset Asset
        {
            get => asset;
            set
            {
                if (asset == value)
                    return;
                asset = value;
                playbackRevision++;
                if (isActiveAndEnabled)
                    Prepare();
            }
        }

        public bool IsPlaying => playing;
        public float TimeSeconds => timeSeconds;
        public float NormalizedTime => asset != null && asset.DurationSeconds > 0f
            ? Mathf.Clamp01(timeSeconds / asset.DurationSeconds)
            : 0f;
        public float Speed { get => speed; set => speed = value; }
        public LottieLoopMode LoopMode
        {
            get => loopMode;
            set
            {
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
                playbackRevision++;
                if (isActiveAndEnabled)
                    Prepare();
            }
        }
        public string ActiveThemeId => activeThemeId;
        public ReadOnlySpan<LottieTheme> AvailableThemes =>
            asset != null ? asset.Themes : ReadOnlySpan<LottieTheme>.Empty;
        public ReadOnlySpan<LottieBinding> AvailableBindings =>
            asset != null ? asset.Bindings : ReadOnlySpan<LottieBinding>.Empty;
        public bool Billboard { get => billboard; set => billboard = value; }
        public RenderPath ActiveRenderPath => backend is ThorVGBackend ? RenderPath.Native : RenderPath.Mesh;
        public Texture OutputTexture => (backend as ThorVGBackend)?.OutputTexture;
        public int VertexCount => meshFilter != null && meshFilter.sharedMesh != null
            ? meshFilter.sharedMesh.vertexCount
            : 0;

        /// <summary>
        /// Reads the currently evaluated value for a stable property id on the managed backend.
        /// Supported static-geometry transform, opacity, and solid-color channels also drive
        /// the managed render directly; morphing channels retain baked-frame rendering.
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
            Prepare();
            if (Application.isPlaying && playOnEnable)
                Play();
        }

        private void OnDisable()
        {
            playbackRevision++;
            playing = false;
            ReleaseBackend();
            ReleaseDefaultMaterial();
        }

        private void OnDestroy()
        {
            playbackRevision++;
            ReleaseBackend();
            ReleaseDefaultMaterial();
        }

        private void Update()
        {
            if (!Application.isPlaying || !playing || asset == null || backend == null)
                return;

            Advance(Time.deltaTime * speed);
        }

        private void LateUpdate()
        {
            if (!billboard || Camera.main == null)
                return;

            var cameraTransform = Camera.main.transform;
            transform.rotation = Quaternion.LookRotation(cameraTransform.forward, cameraTransform.up);
        }

        private void OnValidate()
        {
            CacheComponents();
            ApplyRendererSettings();
            if (!Application.isPlaying && isActiveAndEnabled)
                Prepare();
        }

        public void Play()
        {
            if (asset == null || !asset.IsValid)
                return;
            if (segmentEnd <= segmentStart)
            {
                segmentStart = 0f;
                segmentEnd = asset.DurationSeconds;
            }
            playing = true;
            playbackRevision++;
        }

        public void Pause()
        {
            playing = false;
            playbackRevision++;
        }

        public void Stop()
        {
            playing = false;
            pingPongForward = true;
            playbackRevision++;
            SeekSeconds(segmentStart);
        }

        public void SeekSeconds(float seconds)
        {
            if (asset == null || float.IsNaN(seconds) || float.IsInfinity(seconds))
                return;
            timeSeconds = Mathf.Clamp(seconds, 0f, asset.DurationSeconds);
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
            bindingBooleanValues[index] = value;
            assignedBindings[index] = 1;
            return ApplyBindingState();
        }

        public bool TrySetText(string bindingId, string value)
        {
            int index = FindBinding(bindingId, LottieBindingValueKind.Text);
            if (index < 0 || value == null)
                return false;
            bindingTextValues[index] = value;
            assignedBindings[index] = 1;
            return ApplyBindingState();
        }

        public bool ResetBinding(string bindingId)
        {
            int index = FindBinding(bindingId, null);
            if (index < 0)
                return false;
            assignedBindings[index] = 0;
            return ApplyBindingState();
        }

        public void ResetBindings()
        {
            if (assignedBindings.Length == 0)
                return;
            Array.Clear(assignedBindings, 0, assignedBindings.Length);
            ApplyBindingState();
        }

        /// <summary>Advances playback without reading Unity time; useful for deterministic callers and tests.</summary>
        public void Advance(float deltaSeconds)
        {
            if (advanceInProgress || asset == null || backend == null || deltaSeconds == 0f ||
                float.IsNaN(deltaSeconds) || float.IsInfinity(deltaSeconds))
                return;

            advanceInProgress = true;
            try
            {
                var start = segmentStart;
                var end = segmentEnd;
                if (end <= start)
                    return;

                var previous = Mathf.Clamp(timeSeconds, start, end);
                var initialPingPongForward = pingPongForward;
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

                switch (loopMode)
                {
                    case LottieLoopMode.Once:
                        RaiseMarkers(previous, next, deltaSeconds > 0f, expectedRevision);
                        break;
                    case LottieLoopMode.Loop:
                        RaiseLoopMarkers(previous, deltaSeconds, start, end, expectedRevision);
                        break;
                    case LottieLoopMode.PingPong:
                        RaisePingPongMarkers(
                            previous,
                            deltaSeconds,
                            start,
                            end,
                            initialPingPongForward,
                            expectedRevision);
                        break;
                }
            }
            finally
            {
                advanceInProgress = false;
            }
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
                warnedAboutNativeLimitations = false;
                warnedAboutMarkerReplayLimit = false;
            }
            EnsureBindingState();
            ReleaseBackend();
            CacheComponents();
            ApplyRendererSettings();
            timeSeconds = 0f;
            segmentStart = 0f;
            segmentEnd = asset != null ? asset.DurationSeconds : 0f;
            pingPongForward = true;

            if (asset == null || !asset.IsValid)
                return;

            EnsureMaterial();
            bool tryNative = backendPreference != LottieBackendPreference.Managed &&
                             (backendPreference == LottieBackendPreference.Native ||
                              asset.PreferredRenderPath == RenderPath.Native);
            if (tryNative)
            {
                var native = new ThorVGBackend();
                var nativeFailure = string.Empty;
                if (native.Supports(asset, RenderPath.Native) && native.TryPrepare(this, asset, out nativeFailure))
                {
                    backend = native;
                    WarnAboutNativeLimitations();
                    return;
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

            backend = managed;
            backend.Prepare(this, asset);
            ApplyBindingState();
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
            bindingNumericValues[index] = value;
            assignedBindings[index] = 1;
            return ApplyBindingState();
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
                    $"Lottie asset '{asset.name}' has a binding that cannot drive its managed static-geometry " +
                    "transform, opacity, or single-solid-color channels. Select the native backend for arbitrary " +
                    "property or text bindings; unsupported managed channels remain at their deterministic fallback.",
                    this);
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
                if (binding.ValueKind == LottieBindingValueKind.Json)
                    continue;
                json ??= new StringBuilder(128).Append('{');
                if (json.Length > 1)
                    json.Append(',');
                AppendJsonString(json, binding.SlotId);
                if (binding.ValueKind == LottieBindingValueKind.Text)
                {
                    json.Append(":{\"p\":{\"k\":[{\"s\":{\"t\":");
                    AppendJsonString(json, bindingTextValues[index]);
                    json.Append("},\"t\":0}]}}");
                }
                else
                {
                    json.Append(":{\"p\":{\"a\":0,\"k\":");
                    AppendBindingValue(json, index, binding.ValueKind);
                    json.Append("}}");
                }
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

        private void ReprepareVariantPreservingPlayback()
        {
            playbackRevision++;
            if (!isActiveAndEnabled)
                return;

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

        private void WarnAboutNativeLimitations()
        {
            if (warnedAboutNativeLimitations)
                return;

            const LottieFeature incompleteFeatures =
                LottieFeature.MergePaths |
                LottieFeature.Text |
                LottieFeature.Images |
                LottieFeature.Expressions;
            var detected = asset.NativeFeatures & incompleteFeatures;
            if (detected == LottieFeature.None)
                return;

            warnedAboutNativeLimitations = true;
            Debug.LogWarning(
                $"Lottie asset '{asset.name}' is using ThorVG, but this package does not yet guarantee parity for {detected}. " +
                "ThorVG 1.0.7 skips merge paths and runtime expressions, while external fonts/images require resolved resources. " +
                "The importer report identifies the affected content.",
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

        private void EnsureMaterial()
        {
            if (meshRenderer == null)
                return;
            if (materialOverride != null)
            {
                ReleaseDefaultMaterial();
                meshRenderer.sharedMaterial = materialOverride;
                return;
            }
            if (defaultMaterial != null)
                return;

            var template = Resources.Load<Material>(DefaultMaterialResourcePath);
            if (template == null)
            {
                Debug.LogError(
                    $"The package material resource '{DefaultMaterialResourcePath}' is missing.",
                    this);
                return;
            }
            defaultMaterial = template;
            meshRenderer.sharedMaterial = defaultMaterial;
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
            ReleaseDefaultMaterial();
        }

        private void ReleaseDefaultMaterial()
        {
            if (defaultMaterial == null)
                return;
            if (meshRenderer != null && meshRenderer.sharedMaterial == defaultMaterial)
                meshRenderer.sharedMaterial = null;
            defaultMaterial = null;
        }
    }
}
