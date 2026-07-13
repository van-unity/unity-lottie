using System;
using UnityEngine;

namespace BabyCheese.Lottie
{
    public enum RenderPath
    {
        Mesh = 0,
        Native = 1
    }

    [Flags]
    public enum LottieFeature
    {
        None = 0,
        Masks = 1 << 0,
        TrackMattes = 1 << 1,
        MergePaths = 1 << 2,
        BlendModes = 1 << 3,
        Effects = 1 << 4,
        Text = 1 << 5,
        Images = 1 << 6,
        Expressions = 1 << 7,
        Gradients = 1 << 8,
        TrimPaths = 1 << 9,
        Repeaters = 1 << 10,
        DashedStrokes = 1 << 11,
        UnsupportedLineJoins = 1 << 12,
        Precompositions = 1 << 13,
        SolidLayers = 1 << 14,
        TimeRemapping = 1 << 15,
        ThreeDimensionalLayers = 1 << 16,
        ComplexShapeGroups = 1 << 17,
        UnsupportedLayerTypes = 1 << 18,
        UnknownLayerTypes = 1 << 19,
        UnsupportedShapeTypes = 1 << 20,
        UnknownShapeTypes = 1 << 21,
        AutoOrient = 1 << 22,
        MotionBlur = 1 << 23,
        LayerStyles = 1 << 24,
        EvenOddFills = 1 << 25,
        PolystarRoundness = 1 << 26,
        AnimatedMiterLimits = 1 << 27,
        UnsafePaintOrder = 1 << 28,
        TopologyChangingPaths = 1 << 29,
        MalformedShapePayloads = 1 << 30,
        InvalidStrokeStyles = int.MinValue
    }

    [Serializable]
    public struct LottieMarker
    {
        [SerializeField] private string name;
        [SerializeField] private float timeSeconds;
        [SerializeField] private float durationSeconds;

        public readonly string Name => name;
        public readonly float TimeSeconds => timeSeconds;
        public readonly float DurationSeconds => durationSeconds;

        internal LottieMarker(string name, float timeSeconds, float durationSeconds)
        {
            this.name = name;
            this.timeSeconds = timeSeconds;
            this.durationSeconds = durationSeconds;
        }
    }

    /// <summary>Immutable import result consumed by every renderer instance.</summary>
    public sealed class LottieAsset : ScriptableObject
    {
        [SerializeField] private bool isValid;
        [SerializeField] private string animationId;
        [SerializeField] private string animationName;
        [SerializeField] private string sourceVersion;
        [SerializeField] private int width;
        [SerializeField] private int height;
        [SerializeField] private float frameRate;
        [SerializeField] private float inFrame;
        [SerializeField] private float outFrame;
        [SerializeField] private RenderPath renderPath;
        [SerializeField] private LottieFeature nativeFeatures;
        [SerializeField, TextArea(2, 10)] private string featureReport;
        [SerializeField, TextArea(2, 10)] private string importDiagnostic;
        [SerializeField] private byte[] bakedIr = Array.Empty<byte>();
        [SerializeField] private int bakedFrameCount;
        [SerializeField] private int maximumBakedVertexCount;
        [SerializeField] private int maximumBakedIndexCount;
        [SerializeField] private byte[] sourceJsonUtf8 = Array.Empty<byte>();
        [SerializeField] private LottieMarker[] markers = Array.Empty<LottieMarker>();
        [SerializeField] private LottieLayerRouteInfo[] layerRoutes =
            Array.Empty<LottieLayerRouteInfo>();

        [NonSerialized] private LottieGeometryArena geometryArena;
        [NonSerialized] private int geometryArenaLeaseCount;

        public bool IsValid => isValid;
        public string AnimationId => animationId;
        public string AnimationName => animationName;
        public string SourceVersion => sourceVersion;
        public int Width => width;
        public int Height => height;
        public float FrameRate => frameRate;
        public float InFrame => inFrame;
        public float OutFrame => outFrame;
        public float DurationSeconds => frameRate > 0f ? (outFrame - inFrame) / frameRate : 0f;
        public RenderPath PreferredRenderPath => renderPath;
        public LottieFeature NativeFeatures => nativeFeatures;
        public string FeatureReport => featureReport;
        public string ImportDiagnostic => importDiagnostic;
        public int BakedFrameCount => bakedFrameCount;
        public ReadOnlySpan<byte> SourceJsonUtf8 => sourceJsonUtf8;
        public ReadOnlySpan<LottieMarker> Markers => markers;
        public ReadOnlySpan<LottieLayerRouteInfo> LayerRoutes => layerRoutes;

        internal ReadOnlySpan<byte> BakedIr => bakedIr;
        internal int MaximumBakedVertexCount => maximumBakedVertexCount;
        internal int MaximumBakedIndexCount => maximumBakedIndexCount;

        internal LottieGeometryArena AcquireGeometryArena()
        {
            if (!isValid || bakedIr == null || bakedIr.Length == 0)
                throw new InvalidOperationException("The Lottie asset has no valid baked IR. Reimport the source asset.");

            if (geometryArena == null || !geometryArena.IsCreated)
                geometryArena = new LottieGeometryArena(bakedIr);

            geometryArenaLeaseCount++;
            return geometryArena;
        }

        internal void ReleaseGeometryArena(LottieGeometryArena lease)
        {
            if (lease == null)
                return;
            if (geometryArena == null)
                return;
            if (!ReferenceEquals(geometryArena, lease))
                throw new InvalidOperationException("A Lottie geometry arena was released by the wrong asset.");
            if (geometryArenaLeaseCount <= 0)
                throw new InvalidOperationException("The Lottie geometry arena lease count is corrupt.");

            geometryArenaLeaseCount--;
            if (geometryArenaLeaseCount != 0)
                return;

            geometryArena.Dispose();
            geometryArena = null;
        }

        internal void SetImportedData(
            string importedAnimationId,
            string importedName,
            string importedVersion,
            int importedWidth,
            int importedHeight,
            float importedFrameRate,
            float importedInFrame,
            float importedOutFrame,
            RenderPath importedRenderPath,
            LottieFeature importedNativeFeatures,
            string importedFeatureReport,
            string importedDiagnostic,
            byte[] importedBakedIr,
            byte[] importedJson,
            LottieMarker[] importedMarkers)
        {
            SetImportedData(
                importedAnimationId,
                importedName,
                importedVersion,
                importedWidth,
                importedHeight,
                importedFrameRate,
                importedInFrame,
                importedOutFrame,
                importedRenderPath,
                importedNativeFeatures,
                importedFeatureReport,
                importedDiagnostic,
                importedBakedIr,
                importedJson,
                importedMarkers,
                Array.Empty<LottieLayerRouteInfo>());
        }

        internal void SetImportedData(
            string importedAnimationId,
            string importedName,
            string importedVersion,
            int importedWidth,
            int importedHeight,
            float importedFrameRate,
            float importedInFrame,
            float importedOutFrame,
            RenderPath importedRenderPath,
            LottieFeature importedNativeFeatures,
            string importedFeatureReport,
            string importedDiagnostic,
            byte[] importedBakedIr,
            byte[] importedJson,
            LottieMarker[] importedMarkers,
            LottieLayerRouteInfo[] importedLayerRoutes)
        {
            DisposeGeometryArena();
            animationId = importedAnimationId ?? string.Empty;
            animationName = importedName ?? importedAnimationId ?? name;
            sourceVersion = importedVersion ?? string.Empty;
            width = importedWidth;
            height = importedHeight;
            frameRate = importedFrameRate;
            inFrame = importedInFrame;
            outFrame = importedOutFrame;
            renderPath = importedRenderPath;
            nativeFeatures = importedNativeFeatures;
            featureReport = importedFeatureReport ?? string.Empty;
            importDiagnostic = importedDiagnostic ?? string.Empty;
            bakedIr = importedBakedIr ?? Array.Empty<byte>();
            var validBakedIr = LottieBakedIr.TryReadHeader(
                bakedIr,
                out var bakedHeader,
                out _);
            bakedFrameCount = validBakedIr ? bakedHeader.FrameCount : 0;
            maximumBakedVertexCount = validBakedIr ? bakedHeader.MaxVertexCount : 0;
            maximumBakedIndexCount = validBakedIr ? bakedHeader.MaxIndexCount : 0;
            sourceJsonUtf8 = importedJson ?? Array.Empty<byte>();
            markers = importedMarkers ?? Array.Empty<LottieMarker>();
            SortMarkersByTime(markers);
            layerRoutes = importedLayerRoutes ?? Array.Empty<LottieLayerRouteInfo>();
            isValid = width > 0 && height > 0 && frameRate > 0f && outFrame > inFrame &&
                      sourceJsonUtf8.Length > 0 && validBakedIr;
        }

        private void OnDisable()
        {
            DisposeGeometryArena();
        }

        private void DisposeGeometryArena()
        {
            geometryArena?.Dispose();
            geometryArena = null;
            geometryArenaLeaseCount = 0;
        }

        private static void SortMarkersByTime(LottieMarker[] importedMarkers)
        {
            // Stable insertion sort keeps equal-time markers in source order and runs once at import.
            for (var index = 1; index < importedMarkers.Length; index++)
            {
                LottieMarker marker = importedMarkers[index];
                var destination = index - 1;
                while (destination >= 0 && ComesAfter(importedMarkers[destination], marker))
                {
                    importedMarkers[destination + 1] = importedMarkers[destination];
                    destination--;
                }
                importedMarkers[destination + 1] = marker;
            }
        }

        private static bool ComesAfter(LottieMarker existing, LottieMarker incoming)
        {
            bool existingFinite = !float.IsNaN(existing.TimeSeconds) && !float.IsInfinity(existing.TimeSeconds);
            bool incomingFinite = !float.IsNaN(incoming.TimeSeconds) && !float.IsInfinity(incoming.TimeSeconds);
            if (existingFinite != incomingFinite)
                return !existingFinite;
            if (!existingFinite)
                return false;
            return existing.TimeSeconds > incoming.TimeSeconds;
        }
    }
}
