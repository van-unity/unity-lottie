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
        private Material ownedMaterial;
        private float timeSeconds;
        private float segmentStart;
        private float segmentEnd;
        private bool playing;
        private bool pingPongForward = true;
        private bool warnedAboutFallback;
        private bool warnedAboutNativeLimitations;
        private bool warnedAboutMarkerReplayLimit;
        private LottieAsset preparedAsset;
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
        public bool Billboard { get => billboard; set => billboard = value; }
        public RenderPath ActiveRenderPath => backend is ThorVGBackend ? RenderPath.Native : RenderPath.Mesh;
        public Texture OutputTexture => (backend as ThorVGBackend)?.OutputTexture;
        public int VertexCount => meshFilter != null && meshFilter.sharedMesh != null
            ? meshFilter.sharedMesh.vertexCount
            : 0;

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
            ReleaseOwnedMaterial();
        }

        private void OnDestroy()
        {
            playbackRevision++;
            ReleaseBackend();
            ReleaseOwnedMaterial();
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
                warnedAboutFallback = false;
                warnedAboutNativeLimitations = false;
                warnedAboutMarkerReplayLimit = false;
            }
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
        }

        private void WarnAboutFallback(string reason)
        {
            if (warnedAboutFallback)
                return;
            warnedAboutFallback = true;
            Debug.LogWarning(
                $"Lottie asset '{asset.name}' requires the native path for {asset.NativeFeatures}, but {reason}. " +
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
                ReleaseOwnedMaterial();
                meshRenderer.sharedMaterial = materialOverride;
                return;
            }
            if (ownedMaterial != null)
                return;

            var template = Resources.Load<Material>(DefaultMaterialResourcePath);
            if (template == null)
            {
                Debug.LogError(
                    $"The package material resource '{DefaultMaterialResourcePath}' is missing.",
                    this);
                return;
            }
            ownedMaterial = new Material(template) { name = "Lottie Runtime Material" };
            meshRenderer.sharedMaterial = ownedMaterial;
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
            ReleaseOwnedMaterial();
        }

        private void ReleaseOwnedMaterial()
        {
            if (ownedMaterial == null)
                return;
            if (meshRenderer != null && meshRenderer.sharedMaterial == ownedMaterial)
                meshRenderer.sharedMaterial = null;
            if (Application.isPlaying)
                Destroy(ownedMaterial);
            else
                DestroyImmediate(ownedMaterial);
            ownedMaterial = null;
        }
    }
}
