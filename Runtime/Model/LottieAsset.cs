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
        IntegerFrameBakedAnimation = 1 << 29,
        TopologyChangingPaths = IntegerFrameBakedAnimation,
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

    /// <summary>A dotLottie theme baked into the same zero-parse runtime formats as its animation.</summary>
    [Serializable]
    public sealed class LottieTheme
    {
        [SerializeField] private string id;
        [SerializeField] private byte[] bakedIr = Array.Empty<byte>();
        [SerializeField] private byte[] sourceJsonUtf8 = Array.Empty<byte>();
        [SerializeField] private byte[] propertyIr = Array.Empty<byte>();
        [SerializeField] private LottieTextPlan textPlan = LottieTextPlan.Empty();

        public string Id => id;
        public LottieTextPlan TextPlan => textPlan;

        internal ReadOnlySpan<byte> BakedIr => bakedIr;
        internal ReadOnlySpan<byte> SourceJsonUtf8 => sourceJsonUtf8;
        internal byte[] BakedIrBytes => bakedIr;
        internal ReadOnlySpan<byte> PropertyIr => propertyIr;
        internal byte[] PropertyIrBytes => propertyIr;

        internal LottieTheme(string importedId, byte[] importedBakedIr, byte[] importedSourceJson)
            : this(
                importedId,
                importedBakedIr,
                importedSourceJson,
                Array.Empty<byte>())
        {
        }

        internal LottieTheme(
            string importedId,
            byte[] importedBakedIr,
            byte[] importedSourceJson,
            byte[] importedPropertyIr)
            : this(
                importedId,
                importedBakedIr,
                importedSourceJson,
                importedPropertyIr,
                LottieTextPlan.Empty())
        {
        }

        internal LottieTheme(
            string importedId,
            byte[] importedBakedIr,
            byte[] importedSourceJson,
            byte[] importedPropertyIr,
            LottieTextPlan importedTextPlan)
        {
            id = importedId ?? string.Empty;
            bakedIr = importedBakedIr ?? Array.Empty<byte>();
            sourceJsonUtf8 = importedSourceJson ?? Array.Empty<byte>();
            propertyIr = importedPropertyIr ?? Array.Empty<byte>();
            textPlan = importedTextPlan;
        }
    }

    /// <summary>Immutable import result consumed by every renderer instance.</summary>
    public sealed class LottieAsset : ScriptableObject
    {
        internal const float MinimumNativeRenderScale = 0.01f;
        internal const float MaximumNativeRenderScale = 1f;

        [SerializeField] private bool isValid;
        [SerializeField] private string animationId;
        [SerializeField] private string animationName;
        [SerializeField] private string sourceVersion;
        [SerializeField] private int width;
        [SerializeField] private int height;
        [SerializeField] private float nativeRenderScale = 1f;
        [SerializeField] private float frameRate;
        [SerializeField] private float inFrame;
        [SerializeField] private float outFrame;
        [SerializeField] private RenderPath renderPath;
        [SerializeField] private LottieFeature nativeFeatures;
        [SerializeField, TextArea(2, 10)] private string featureReport;
        [SerializeField, TextArea(2, 10)] private string importDiagnostic;
        [SerializeField] private byte[] bakedIr = Array.Empty<byte>();
        [SerializeField] private byte[] propertyIr = Array.Empty<byte>();
        [SerializeField] private int propertyCount;
        [SerializeField] private int bakedFrameCount;
        [SerializeField] private int maximumBakedVertexCount;
        [SerializeField] private int maximumBakedIndexCount;
        [SerializeField] private byte[] sourceJsonUtf8 = Array.Empty<byte>();
        [SerializeField] private LottieMarker[] markers = Array.Empty<LottieMarker>();
        [SerializeField] private LottieLayerRouteInfo[] layerRoutes =
            Array.Empty<LottieLayerRouteInfo>();
        [SerializeField] private string initialThemeId;
        [SerializeField] private LottieTheme[] themes = Array.Empty<LottieTheme>();
        [SerializeField] private LottieBinding[] bindings = Array.Empty<LottieBinding>();
        [SerializeField] private LottieTextPlan textPlan = LottieTextPlan.Empty();
        [SerializeField] private LottieOptimizationReport optimizationReport =
            LottieOptimizationReport.Original();
        [SerializeField] private LottieAnimatorController[] embeddedControllers =
            Array.Empty<LottieAnimatorController>();
        [SerializeField] private LottieAnimatorController initialEmbeddedController;

        [NonSerialized] private LottieGeometryArena geometryArena;
        [NonSerialized] private int geometryArenaLeaseCount;
        [NonSerialized] private LottieGeometryArena[] themeGeometryArenas;
        [NonSerialized] private int[] themeGeometryArenaLeaseCounts;

        public bool IsValid => isValid;
        public string AnimationId => animationId;
        public string AnimationName => animationName;
        public string SourceVersion => sourceVersion;
        public int Width => width;
        public int Height => height;
        public float NativeRenderScale => nativeRenderScale;
        public Vector2Int RequestedNativeTextureSize => new Vector2Int(
            CalculateRequestedNativeTextureDimension(width, nativeRenderScale),
            CalculateRequestedNativeTextureDimension(height, nativeRenderScale));
        public float FrameRate => frameRate;
        public float InFrame => inFrame;
        public float OutFrame => outFrame;
        public float DurationSeconds => frameRate > 0f ? (outFrame - inFrame) / frameRate : 0f;
        public RenderPath PreferredRenderPath => renderPath;
        public LottieFeature NativeFeatures => nativeFeatures;
        public string FeatureReport => featureReport;
        public string ImportDiagnostic => importDiagnostic;
        public int PropertyCount => propertyCount;
        public int BakedFrameCount => bakedFrameCount;
        public ReadOnlySpan<byte> SourceJsonUtf8 => sourceJsonUtf8;
        public ReadOnlySpan<LottieMarker> Markers => markers;
        public ReadOnlySpan<LottieLayerRouteInfo> LayerRoutes => layerRoutes;
        public string InitialThemeId => initialThemeId;
        public ReadOnlySpan<LottieTheme> Themes => themes;
        public ReadOnlySpan<LottieBinding> Bindings => bindings;
        public LottieTextPlan TextPlan => textPlan;
        public LottieOptimizationReport Optimization =>
            optimizationReport ?? LottieOptimizationReport.Original();
        public ReadOnlySpan<LottieAnimatorController> EmbeddedControllers =>
            embeddedControllers ?? Array.Empty<LottieAnimatorController>();
        public LottieAnimatorController InitialEmbeddedController => initialEmbeddedController;

        internal ReadOnlySpan<byte> BakedIr => bakedIr;
        internal ReadOnlySpan<byte> PropertyIr => propertyIr;
        internal int MaximumBakedVertexCount => maximumBakedVertexCount;
        internal int MaximumBakedIndexCount => maximumBakedIndexCount;

        /// <summary>Returns the stable id used to query a canonical imported property path.</summary>
        public static ulong ComputePropertyId(ReadOnlySpan<char> canonicalPath)
        {
            return LottiePropertyIr.ComputePropertyId(canonicalPath);
        }

        internal LottieGeometryArena AcquireGeometryArena()
        {
            return AcquireGeometryArena(string.Empty);
        }

        internal LottieGeometryArena AcquireGeometryArena(string themeId)
        {
            if (!isValid || bakedIr == null || bakedIr.Length == 0)
                throw new InvalidOperationException("The Lottie asset has no valid baked IR. Reimport the source asset.");

            int themeIndex = FindThemeIndex(themeId);
            if (!string.IsNullOrEmpty(themeId) && themeIndex < 0)
                throw new ArgumentException($"The Lottie asset has no compatible theme '{themeId}'.", nameof(themeId));

            if (themeIndex >= 0)
            {
                EnsureThemeArenaStorage();
                if (themeGeometryArenas[themeIndex] == null || !themeGeometryArenas[themeIndex].IsCreated)
                {
                    themeGeometryArenas[themeIndex] = new LottieGeometryArena(
                        themes[themeIndex].BakedIrBytes,
                        themes[themeIndex].PropertyIrBytes);
                }
                themeGeometryArenaLeaseCounts[themeIndex]++;
                return themeGeometryArenas[themeIndex];
            }

            if (geometryArena == null || !geometryArena.IsCreated)
                geometryArena = new LottieGeometryArena(bakedIr, propertyIr);

            geometryArenaLeaseCount++;
            return geometryArena;
        }

        internal void ReleaseGeometryArena(LottieGeometryArena lease)
        {
            // A reimport disposes every arena and resets the counts; leases taken before it are stale.
            if (lease == null || !lease.IsCreated)
                return;
            if (themeGeometryArenas != null)
            {
                for (var index = 0; index < themeGeometryArenas.Length; index++)
                {
                    if (!ReferenceEquals(themeGeometryArenas[index], lease))
                        continue;
                    if (themeGeometryArenaLeaseCounts[index] <= 0)
                        throw new InvalidOperationException("A Lottie theme geometry arena lease count is corrupt.");
                    themeGeometryArenaLeaseCounts[index]--;
                    if (themeGeometryArenaLeaseCounts[index] == 0)
                    {
                        themeGeometryArenas[index].Dispose();
                        themeGeometryArenas[index] = null;
                    }
                    return;
                }
            }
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
                Array.Empty<LottieLayerRouteInfo>(),
                string.Empty,
                Array.Empty<LottieTheme>());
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
                importedLayerRoutes,
                string.Empty,
                Array.Empty<LottieTheme>());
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
            LottieLayerRouteInfo[] importedLayerRoutes,
            string importedInitialThemeId,
            LottieTheme[] importedThemes)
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
                importedLayerRoutes,
                importedInitialThemeId,
                importedThemes,
                Array.Empty<LottieBinding>());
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
            LottieLayerRouteInfo[] importedLayerRoutes,
            string importedInitialThemeId,
            LottieTheme[] importedThemes,
            LottieBinding[] importedBindings)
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
                importedLayerRoutes,
                importedInitialThemeId,
                importedThemes,
                importedBindings,
                Array.Empty<byte>());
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
            LottieLayerRouteInfo[] importedLayerRoutes,
            string importedInitialThemeId,
            LottieTheme[] importedThemes,
            LottieBinding[] importedBindings,
            byte[] importedPropertyIr)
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
                importedLayerRoutes,
                importedInitialThemeId,
                importedThemes,
                importedBindings,
                importedPropertyIr,
                LottieTextPlan.Empty());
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
            LottieLayerRouteInfo[] importedLayerRoutes,
            string importedInitialThemeId,
            LottieTheme[] importedThemes,
            LottieBinding[] importedBindings,
            byte[] importedPropertyIr,
            LottieTextPlan importedTextPlan,
            float importedNativeRenderScale = 1f,
            LottieOptimizationReport importedOptimizationReport = null)
        {
            DisposeGeometryArena();
            animationId = importedAnimationId ?? string.Empty;
            animationName = importedName ?? importedAnimationId ?? name;
            sourceVersion = importedVersion ?? string.Empty;
            width = importedWidth;
            height = importedHeight;
            nativeRenderScale = importedNativeRenderScale;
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
            propertyIr = importedPropertyIr ?? Array.Empty<byte>();
            var propertyHeader = default(LottiePropertyIrHeader);
            bool validPropertyIr = propertyIr.Length == 0 || LottiePropertyIr.TryReadHeader(
                propertyIr,
                out propertyHeader,
                out _);
            propertyCount = validPropertyIr && propertyIr.Length > 0
                ? propertyHeader.PropertyCount
                : 0;
            sourceJsonUtf8 = importedJson ?? Array.Empty<byte>();
            markers = importedMarkers ?? Array.Empty<LottieMarker>();
            SortMarkersByTime(markers);
            layerRoutes = importedLayerRoutes ?? Array.Empty<LottieLayerRouteInfo>();
            initialThemeId = importedInitialThemeId ?? string.Empty;
            themes = importedThemes ?? Array.Empty<LottieTheme>();
            bindings = importedBindings ?? Array.Empty<LottieBinding>();
            textPlan = importedTextPlan;
            optimizationReport = importedOptimizationReport ??
                LottieOptimizationReport.Original();
            bool declaresText =
                (nativeFeatures & LottieFeature.Text) != LottieFeature.None;
            bool validTextDeclaration = textPlan != null &&
                (textPlan.NativePreparationUnavailable
                    ? declaresText
                    : textPlan.HasText == declaresText);
            bool validTextPlan = ValidateTextPlan(textPlan) &&
                                 ValidateTextTemplate(textPlan, sourceJsonUtf8) &&
                                 validTextDeclaration;
            bool validThemes = ValidateThemes(
                themes,
                initialThemeId,
                propertyIr,
                textPlan);
            bool validBindings = ValidateBindings(bindings);
            isValid = width > 0 && height > 0 && frameRate > 0f && outFrame > inFrame &&
                      IsNativeRenderScaleValid(nativeRenderScale) &&
                      sourceJsonUtf8.Length > 0 && validBakedIr && validPropertyIr &&
                      validThemes && validBindings && validTextPlan;
        }

        internal static bool IsNativeRenderScaleValid(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value) &&
                   value >= MinimumNativeRenderScale && value <= MaximumNativeRenderScale;
        }

        internal void SetEmbeddedControllers(
            LottieAnimatorController[] controllers,
            LottieAnimatorController initialController)
        {
            embeddedControllers = controllers ?? Array.Empty<LottieAnimatorController>();
            initialEmbeddedController = initialController;
        }

        private static int CalculateRequestedNativeTextureDimension(
            int logicalDimension,
            float scale)
        {
            if (logicalDimension <= 0 || !IsNativeRenderScaleValid(scale))
                return 1;
            decimal scaledDimension = decimal.Floor(logicalDimension * (decimal)scale);
            if (scaledDimension < 1m)
                return 1;
            return scaledDimension >= int.MaxValue ? int.MaxValue : (int)scaledDimension;
        }

        public bool HasTheme(string themeId)
        {
            return FindThemeIndex(themeId) >= 0;
        }

        internal ReadOnlySpan<byte> GetSourceJsonUtf8(string themeId)
        {
            int index = FindThemeIndex(themeId);
            if (!string.IsNullOrEmpty(themeId) && index < 0)
                throw new ArgumentException($"The Lottie asset has no compatible theme '{themeId}'.", nameof(themeId));
            return index >= 0 ? themes[index].SourceJsonUtf8 : sourceJsonUtf8;
        }

        internal LottieTextPlan GetTextPlan(string themeId)
        {
            int index = FindThemeIndex(themeId);
            if (!string.IsNullOrEmpty(themeId) && index < 0)
                throw new ArgumentException($"The Lottie asset has no compatible theme '{themeId}'.", nameof(themeId));
            return index >= 0 ? themes[index].TextPlan : textPlan;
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
            if (themeGeometryArenas != null)
            {
                for (var index = 0; index < themeGeometryArenas.Length; index++)
                    themeGeometryArenas[index]?.Dispose();
            }
            themeGeometryArenas = null;
            themeGeometryArenaLeaseCounts = null;
        }

        private void EnsureThemeArenaStorage()
        {
            if (themeGeometryArenas != null && themeGeometryArenas.Length == themes.Length)
                return;
            themeGeometryArenas = new LottieGeometryArena[themes.Length];
            themeGeometryArenaLeaseCounts = new int[themes.Length];
        }

        private int FindThemeIndex(string themeId)
        {
            if (string.IsNullOrEmpty(themeId) || themes == null)
                return -1;
            for (var index = 0; index < themes.Length; index++)
            {
                if (themes[index] != null &&
                    string.Equals(themes[index].Id, themeId, StringComparison.Ordinal))
                {
                    return index;
                }
            }
            return -1;
        }

        private static bool ValidateThemes(
            LottieTheme[] importedThemes,
            string importedInitialThemeId,
            ReadOnlySpan<byte> baselinePropertyIr,
            LottieTextPlan baselineTextPlan)
        {
            for (var index = 0; index < importedThemes.Length; index++)
            {
                LottieTheme theme = importedThemes[index];
                if (theme == null || string.IsNullOrEmpty(theme.Id) ||
                    theme.SourceJsonUtf8.Length == 0 ||
                    !LottieBakedIr.TryReadHeader(theme.BakedIr, out _, out _) ||
                    !ValidateTextPlan(theme.TextPlan) ||
                    !ValidateTextTemplate(theme.TextPlan, theme.SourceJsonUtf8) ||
                    !AreTextPlanSchemasCompatible(baselineTextPlan, theme.TextPlan))
                {
                    return false;
                }
                if (baselinePropertyIr.Length == 0)
                {
                    if (theme.PropertyIr.Length != 0)
                        return false;
                }
                else if (theme.PropertyIr.Length == 0 ||
                         !LottiePropertyIr.ArePropertySchemasCompatible(
                             baselinePropertyIr,
                             theme.PropertyIr,
                             out _))
                {
                    return false;
                }
                for (var earlier = 0; earlier < index; earlier++)
                {
                    if (string.Equals(importedThemes[earlier].Id, theme.Id, StringComparison.Ordinal))
                        return false;
                }
            }
            if (string.IsNullOrEmpty(importedInitialThemeId))
                return true;
            for (var index = 0; index < importedThemes.Length; index++)
            {
                if (string.Equals(importedThemes[index].Id, importedInitialThemeId, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        private static bool ValidateTextPlan(LottieTextPlan plan)
        {
            if (plan == null)
                return false;
            if (plan.NativePreparationUnavailable)
            {
                return !plan.IsComplete && !plan.HasText &&
                       plan.Fonts.Length == 0 && plan.Diagnostics.Length != 0 &&
                       !plan.HasRuntimeTemplate;
            }
            if (!plan.IsComplete)
                return false;

            ReadOnlySpan<LottieTextFontPlan> importedFonts = plan.Fonts;
            var fontIds = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            for (var index = 0; index < importedFonts.Length; index++)
            {
                LottieTextFontPlan font = importedFonts[index];
                if (font == null || string.IsNullOrEmpty(font.Id) || font.Bytes.Length == 0 ||
                    font.FaceIndex < 0 || !fontIds.Add(font.Id))
                    return false;
            }

            ReadOnlySpan<LottieTextLayerPlan> importedLayers = plan.Layers;
            if (importedLayers.Length == 0)
                return importedFonts.Length == 0 && !plan.HasRuntimeTemplate;
            var needsRuntimeTemplate = false;
            var runtimeMarkers = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            var syntheticFontIds = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            if (plan.HasRuntimeTemplate &&
                (!runtimeMarkers.Add(plan.RuntimeFontMarker) ||
                 !runtimeMarkers.Add(plan.RuntimeGlyphMarker)))
            {
                return false;
            }
            for (var index = 0; index < importedLayers.Length; index++)
            {
                LottieTextLayerPlan layer = importedLayers[index];
                if (layer == null || layer.Documents.Length == 0 ||
                    layer.SupportsDynamicText &&
                    (string.IsNullOrEmpty(layer.DynamicTextKey) || !layer.RequiresRuntimeGeneration))
                    return false;
                if (layer.RequiresRuntimeGeneration)
                {
                    needsRuntimeTemplate = true;
                    if (string.IsNullOrEmpty(layer.SyntheticFontId) ||
                        !syntheticFontIds.Add(layer.SyntheticFontId))
                        return false;
                    ReadOnlySpan<LottieTextDocumentKeyframe> documents = layer.Documents;
                    for (var documentIndex = 0; documentIndex < documents.Length; documentIndex++)
                    {
                        if (string.IsNullOrEmpty(documents[documentIndex].ResolvedFontId) ||
                            !fontIds.Contains(documents[documentIndex].ResolvedFontId) ||
                            string.IsNullOrEmpty(documents[documentIndex].RuntimeTextMarker) ||
                            !runtimeMarkers.Add(documents[documentIndex].RuntimeTextMarker))
                        {
                            return false;
                        }
                    }
                }
                for (var earlier = 0; earlier < index; earlier++)
                {
                    LottieTextLayerPlan previous = importedLayers[earlier];
                    if (previous.CompositionSlot == layer.CompositionSlot &&
                        previous.SourceArraySlot == layer.SourceArraySlot)
                    {
                        return false;
                    }
                }
            }
            return plan.HasRuntimeTemplate == needsRuntimeTemplate;
        }

        private static bool ValidateTextTemplate(
            LottieTextPlan plan,
            ReadOnlySpan<byte> sourceJson)
        {
            if (plan == null || !plan.HasRuntimeTemplate)
                return true;
            if (CountQuotedAscii(sourceJson, plan.RuntimeFontMarker) != 1 ||
                CountQuotedAscii(sourceJson, plan.RuntimeGlyphMarker) != 1)
            {
                return false;
            }
            ReadOnlySpan<LottieTextLayerPlan> layers = plan.Layers;
            for (var layerIndex = 0; layerIndex < layers.Length; layerIndex++)
            {
                LottieTextLayerPlan layer = layers[layerIndex];
                if (layer == null || !layer.RequiresRuntimeGeneration)
                    continue;
                ReadOnlySpan<LottieTextDocumentKeyframe> documents = layer.Documents;
                for (var documentIndex = 0; documentIndex < documents.Length; documentIndex++)
                {
                    if (CountQuotedAscii(
                            sourceJson,
                            documents[documentIndex].RuntimeTextMarker) != 1)
                    {
                        return false;
                    }
                }
            }
            return true;
        }

        private static int CountQuotedAscii(ReadOnlySpan<byte> source, string value)
        {
            if (string.IsNullOrEmpty(value))
                return 0;
            int width = checked(value.Length + 2);
            if (source.Length < width)
                return 0;
            var count = 0;
            for (var offset = 0; offset <= source.Length - width; offset++)
            {
                if (source[offset] != (byte)'"' || source[offset + width - 1] != (byte)'"')
                    continue;
                var matches = true;
                for (var index = 0; index < value.Length; index++)
                {
                    char character = value[index];
                    if (character > 0x7f || source[offset + index + 1] != (byte)character)
                    {
                        matches = false;
                        break;
                    }
                }
                if (matches)
                    count++;
            }
            return count;
        }

        private static bool AreTextPlanSchemasCompatible(
            LottieTextPlan baseline,
            LottieTextPlan candidate)
        {
            if (baseline == null || candidate == null)
                return false;
            if (baseline.NativePreparationUnavailable !=
                candidate.NativePreparationUnavailable)
            {
                return false;
            }
            ReadOnlySpan<LottieTextLayerPlan> baselineLayers = baseline.Layers;
            ReadOnlySpan<LottieTextLayerPlan> candidateLayers = candidate.Layers;
            if (baselineLayers.Length != candidateLayers.Length)
                return false;
            for (var index = 0; index < baselineLayers.Length; index++)
            {
                if (baselineLayers[index].CompositionSlot != candidateLayers[index].CompositionSlot ||
                    baselineLayers[index].SourceArraySlot != candidateLayers[index].SourceArraySlot ||
                    baselineLayers[index].LayerIndex != candidateLayers[index].LayerIndex ||
                    baselineLayers[index].SupportsDynamicText != candidateLayers[index].SupportsDynamicText ||
                    baselineLayers[index].RequiresRuntimeGeneration !=
                    candidateLayers[index].RequiresRuntimeGeneration ||
                    !string.Equals(
                        baselineLayers[index].DynamicTextKey,
                        candidateLayers[index].DynamicTextKey,
                        StringComparison.Ordinal) ||
                    baselineLayers[index].Documents.Length != candidateLayers[index].Documents.Length)
                {
                    return false;
                }
            }
            return true;
        }

        private static bool ValidateBindings(LottieBinding[] importedBindings)
        {
            for (var index = 0; index < importedBindings.Length; index++)
            {
                LottieBinding binding = importedBindings[index];
                if (binding == null || string.IsNullOrEmpty(binding.Id) ||
                    string.IsNullOrEmpty(binding.PropertyPath) || string.IsNullOrEmpty(binding.SlotId))
                {
                    return false;
                }
                for (var earlier = 0; earlier < index; earlier++)
                {
                    if (string.Equals(importedBindings[earlier].Id, binding.Id, StringComparison.Ordinal))
                        return false;
                }
            }
            return true;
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
