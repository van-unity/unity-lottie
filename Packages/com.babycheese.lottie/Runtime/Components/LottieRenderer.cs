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

    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class LottieRenderer : MonoBehaviour
    {
        private const string DefaultMaterialResourcePath = "BabyCheese/LottieDefault";

        [SerializeField] private LottieAsset asset;
        [SerializeField] private bool playOnEnable = true;
        [SerializeField] private LottieLoopMode loopMode = LottieLoopMode.Loop;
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
        private LottieAsset preparedAsset;

        public event Action<LottieMarker> MarkerReached;

        public LottieAsset Asset
        {
            get => asset;
            set
            {
                if (asset == value)
                    return;
                asset = value;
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
        public LottieLoopMode LoopMode { get => loopMode; set => loopMode = value; }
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
            ReleaseBackend();
            ReleaseOwnedMaterial();
        }

        private void OnDestroy()
        {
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
        }

        public void Pause()
        {
            playing = false;
        }

        public void Stop()
        {
            playing = false;
            pingPongForward = true;
            SeekSeconds(segmentStart);
        }

        public void SeekSeconds(float seconds)
        {
            if (asset == null)
                return;
            timeSeconds = Mathf.Clamp(seconds, 0f, asset.DurationSeconds);
            backend?.Evaluate(timeSeconds);
        }

        public void SeekFrame(float frame)
        {
            if (asset == null || asset.FrameRate <= 0f)
                return;
            SeekSeconds((frame - asset.InFrame) / asset.FrameRate);
        }

        public void SeekNormalized(float normalized)
        {
            if (asset == null)
                return;
            SeekSeconds(Mathf.Clamp01(normalized) * asset.DurationSeconds);
        }

        public void PlaySegment(float startSeconds, float endSeconds)
        {
            if (asset == null)
                return;
            segmentStart = Mathf.Clamp(startSeconds, 0f, asset.DurationSeconds);
            segmentEnd = Mathf.Clamp(endSeconds, segmentStart, asset.DurationSeconds);
            pingPongForward = true;
            SeekSeconds(segmentStart);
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
            if (asset == null || backend == null || deltaSeconds == 0f)
                return;

            var start = segmentStart;
            var end = segmentEnd > start ? segmentEnd : asset.DurationSeconds;
            var previous = timeSeconds;
            var delta = pingPongForward ? deltaSeconds : -deltaSeconds;
            var next = previous + delta;
            var wrapped = false;

            if (pingPongForward && next >= end)
            {
                switch (loopMode)
                {
                    case LottieLoopMode.Once:
                        next = end;
                        playing = false;
                        break;
                    case LottieLoopMode.Loop:
                        next = start + Mathf.Repeat(next - start, end - start);
                        wrapped = true;
                        break;
                    case LottieLoopMode.PingPong:
                        next = end - Mathf.Repeat(next - end, end - start);
                        pingPongForward = false;
                        break;
                }
            }
            else if (!pingPongForward && next <= start)
            {
                if (loopMode == LottieLoopMode.PingPong)
                {
                    next = start + Mathf.Repeat(start - next, end - start);
                    pingPongForward = true;
                }
                else
                {
                    next = start;
                }
            }

            RaiseMarkers(previous, next, wrapped, start, end);
            timeSeconds = Mathf.Clamp(next, start, end);
            backend.Evaluate(timeSeconds);
        }

        private void Prepare()
        {
            if (preparedAsset != asset)
            {
                preparedAsset = asset;
                warnedAboutFallback = false;
                warnedAboutNativeLimitations = false;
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
            if (asset.PreferredRenderPath == RenderPath.Native)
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

        private void RaiseMarkers(float previous, float next, bool wrapped, float start, float end)
        {
            var callback = MarkerReached;
            if (callback == null || asset == null)
                return;

            var markers = asset.Markers;
            for (var i = 0; i < markers.Length; i++)
            {
                var markerTime = markers[i].TimeSeconds;
                var crossed = wrapped
                    ? markerTime > previous && markerTime <= end || markerTime >= start && markerTime <= next
                    : pingPongForward
                        ? markerTime > previous && markerTime <= next
                        : markerTime < previous && markerTime >= next;
                if (crossed)
                    callback(markers[i]);
            }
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
