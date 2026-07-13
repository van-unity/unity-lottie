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
        Expressions = 1 << 7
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
        [SerializeField] private Mesh[] bakedFrames = Array.Empty<Mesh>();
        [SerializeField] private byte[] sourceJsonUtf8 = Array.Empty<byte>();
        [SerializeField] private LottieMarker[] markers = Array.Empty<LottieMarker>();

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
        public int BakedFrameCount => bakedFrames?.Length ?? 0;
        public ReadOnlySpan<byte> SourceJsonUtf8 => sourceJsonUtf8;
        public ReadOnlySpan<LottieMarker> Markers => markers;

        internal Mesh GetBakedFrame(int index)
        {
            if (bakedFrames == null || bakedFrames.Length == 0)
                return null;

            index %= bakedFrames.Length;
            if (index < 0)
                index += bakedFrames.Length;
            return bakedFrames[index];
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
            Mesh[] importedFrames,
            byte[] importedJson,
            LottieMarker[] importedMarkers)
        {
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
            bakedFrames = importedFrames ?? Array.Empty<Mesh>();
            sourceJsonUtf8 = importedJson ?? Array.Empty<byte>();
            markers = importedMarkers ?? Array.Empty<LottieMarker>();
            isValid = width > 0 && height > 0 && frameRate > 0f && outFrame > inFrame && sourceJsonUtf8.Length > 0;
        }
    }
}
