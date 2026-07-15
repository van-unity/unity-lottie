using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace BabyCheese.Lottie.Editor
{
    [Serializable]
    internal struct LottieOptimizationSettings
    {
        [SerializeField] private LottieOptimizationMode mode;
        [SerializeField] private float pathSimplificationTolerance;
        [SerializeField] private float keyframeReductionTolerance;
        [SerializeField] private int numericPrecision;
        [SerializeField] private bool roundNumbers;
        [SerializeField] private bool recompressImages;
        [SerializeField] private LottieVerificationMode verificationMode;
        [SerializeField] private float nativeRenderScale;

        internal LottieOptimizationMode Mode => mode;
        internal float PathSimplificationTolerance => pathSimplificationTolerance;
        internal float KeyframeReductionTolerance => keyframeReductionTolerance;
        internal int NumericPrecision => numericPrecision;
        internal bool RoundNumbers => roundNumbers;
        internal bool RecompressImages => recompressImages;
        internal LottieVerificationMode VerificationMode => verificationMode;
        internal float NativeRenderScale => nativeRenderScale;

        internal static LottieOptimizationSettings Default => new LottieOptimizationSettings(
            LottieOptimizationMode.Off,
            0.25f,
            0.01f,
            3,
            false,
            false,
            LottieVerificationMode.Quick);

        internal LottieOptimizationSettings(
            LottieOptimizationMode mode,
            float pathSimplificationTolerance,
            float keyframeReductionTolerance,
            int numericPrecision,
            bool roundNumbers,
            bool recompressImages,
            LottieVerificationMode verificationMode,
            float nativeRenderScale = 1f)
        {
            this.mode = mode;
            this.pathSimplificationTolerance = pathSimplificationTolerance;
            this.keyframeReductionTolerance = keyframeReductionTolerance;
            this.numericPrecision = numericPrecision;
            this.roundNumbers = roundNumbers;
            this.recompressImages = recompressImages;
            this.verificationMode = verificationMode;
            this.nativeRenderScale = nativeRenderScale;
        }
    }

    internal readonly struct LottieOptimizationResult
    {
        internal byte[] JsonUtf8 { get; }
        internal LottieOptimizationReport Report { get; }
        internal bool Changed { get; }

        internal LottieOptimizationResult(
            byte[] jsonUtf8,
            LottieOptimizationReport report,
            bool changed)
        {
            JsonUtf8 = jsonUtf8 ?? Array.Empty<byte>();
            Report = report ?? throw new ArgumentNullException(nameof(report));
            Changed = changed;
        }
    }

    /// <summary>Owns deterministic, fail-closed transformations of one Lottie JSON composition.</summary>
    internal static class LottieOptimizer
    {
        internal const string OptimizerVersion = "1.0.0";

        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
        private static readonly HashSet<string> KnownRootMembers = new HashSet<string>(StringComparer.Ordinal)
        {
            "v", "fr", "ip", "op", "w", "h", "nm", "ddd", "assets", "layers",
            "fonts", "chars", "markers", "tgs", "slots", "mb", "xt", "mn"
        };
        private static readonly HashSet<string> PropertyMembers = new HashSet<string>(StringComparer.Ordinal)
        {
            "a", "k", "ix", "l"
        };
        private static readonly HashSet<string> KeyframeMembers = new HashSet<string>(StringComparer.Ordinal)
        {
            "t", "s", "e", "i", "o", "h", "ti", "to"
        };
        private static readonly HashSet<string> PathMembers = new HashSet<string>(StringComparer.Ordinal)
        {
            "i", "o", "v", "c"
        };
        private static readonly HashSet<string> KnownShapeTypes = new HashSet<string>(StringComparer.Ordinal)
        {
            "gr", "rc", "el", "sr", "sh", "fl", "st", "gf", "gs", "tr", "tm", "mm", "rp"
        };
        private static readonly HashSet<string> KnownLayerMembers = new HashSet<string>(StringComparer.Ordinal)
        {
            "ddd", "ind", "ty", "nm", "parent", "sr", "ks", "ao", "ip", "op",
            "st", "bm", "tt", "td", "tp", "refId", "sw", "sh", "sc", "hasMask",
            "masksProperties", "shapes", "ef", "t", "tm", "cl", "hd", "ln", "ct",
            "mb", "xt", "mn", "w", "h", "solidColor"
        };
        private static readonly HashSet<string> KnownShapeMembers = new HashSet<string>(StringComparer.Ordinal)
        {
            "ty", "nm", "mn", "hd", "bm", "ix", "cix", "np", "it", "ind", "ks",
            "d", "p", "s", "r", "sa", "sk", "a", "o", "c", "w", "lc", "lj",
            "ml", "ml2", "g", "e", "h", "t", "m", "pt", "or", "os", "ir", "is",
            "sy", "mm", "rp", "tr", "so", "eo", "of"
        };
        private static readonly HashSet<string> KnownTransformMembers = new HashSet<string>(StringComparer.Ordinal)
        {
            "a", "p", "s", "r", "rx", "ry", "rz", "o", "sk", "sa", "or",
            "px", "py", "pz", "so", "eo"
        };
        private static readonly HashSet<string> KnownAssetMembers = new HashSet<string>(StringComparer.Ordinal)
        {
            "id", "w", "h", "u", "p", "e", "layers", "fr", "nm"
        };
        private static readonly HashSet<string> KnownMarkerMembers = new HashSet<string>(StringComparer.Ordinal)
        {
            "cm", "tm", "dr"
        };
        private static readonly HashSet<string> KnownMaskMembers = new HashSet<string>(StringComparer.Ordinal)
        {
            "inv", "mode", "pt", "o", "x", "nm"
        };
        private static readonly HashSet<string> KnownEffectMembers = new HashSet<string>(StringComparer.Ordinal)
        {
            "ty", "nm", "mn", "ix", "en", "ef", "v", "np"
        };
        private static readonly HashSet<string> KnownEasingMembers = new HashSet<string>(StringComparer.Ordinal)
        {
            "x", "y"
        };
        private static readonly HashSet<string> KnownGradientMembers = new HashSet<string>(StringComparer.Ordinal)
        {
            "p", "k"
        };
        private static readonly HashSet<string> KnownFontsContainerMembers =
            new HashSet<string>(StringComparer.Ordinal) { "list" };
        private static readonly HashSet<string> RoundedPropertyNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "a", "p", "s", "r", "rx", "ry", "rz", "o", "sk", "sa", "or",
            "px", "py", "pz", "ks", "pt", "sw", "sc", "fc", "w", "c", "e",
            "sy", "os", "ir", "is", "ml"
        };

        internal static LottieOptimizationResult Analyze(
            byte[] jsonUtf8,
            in LottieOptimizationSettings settings,
            bool hasThemes,
            Func<float, string, bool> cancellation = null)
        {
            return Execute(jsonUtf8, settings, hasThemes, true, cancellation);
        }

        internal static LottieOptimizationResult Optimize(
            byte[] jsonUtf8,
            in LottieOptimizationSettings settings,
            bool hasThemes,
            Func<float, string, bool> cancellation = null)
        {
            return Execute(jsonUtf8, settings, hasThemes, false, cancellation);
        }

        internal static string ComputeSha256(byte[] bytes)
        {
            if (bytes == null)
                throw new ArgumentNullException(nameof(bytes));
            using SHA256 sha256 = SHA256.Create();
            byte[] digest = sha256.ComputeHash(bytes);
            var text = new StringBuilder(digest.Length * 2);
            for (var index = 0; index < digest.Length; index++)
                text.Append(digest[index].ToString("x2", CultureInfo.InvariantCulture));
            return text.ToString();
        }

        internal static string ComputeSettingsHash(in LottieOptimizationSettings settings)
        {
            ValidateSettings(settings);
            string serialized =
                "optimizer=" + OptimizerVersion + "\n" +
                "mode=" + ((int)settings.Mode).ToString(CultureInfo.InvariantCulture) + "\n" +
                "pathTolerance=" + FormatFloat(settings.PathSimplificationTolerance) + "\n" +
                "keyframeTolerance=" + FormatFloat(settings.KeyframeReductionTolerance) + "\n" +
                "numericPrecision=" + settings.NumericPrecision.ToString(CultureInfo.InvariantCulture) + "\n" +
                "roundNumbers=" + (settings.RoundNumbers ? "1" : "0") + "\n" +
                "recompressImages=" + (settings.RecompressImages ? "1" : "0") + "\n" +
                "verificationMode=" + ((int)settings.VerificationMode).ToString(CultureInfo.InvariantCulture) + "\n" +
                "nativeRenderScale=" + FormatFloat(settings.NativeRenderScale);
            return ComputeSha256(StrictUtf8.GetBytes(serialized));
        }

        internal static byte[] SerializeDeterministic(JToken token)
        {
            return SerializeDeterministic(
                token,
                null,
                0f,
                "Serializing deterministic JSON");
        }

        private static byte[] SerializeDeterministic(
            JToken token,
            Func<float, string, bool> cancellation,
            float progress,
            string stage)
        {
            if (token == null)
                throw new ArgumentNullException(nameof(token));
            ThrowIfCancelled(cancellation, progress, stage);
            ValidateJsonValues(token, cancellation, progress, stage);

            var text = new StringBuilder();
            using (var stringWriter = new StringWriter(text, CultureInfo.InvariantCulture))
            using (var writer = new JsonTextWriter(stringWriter)
            {
                CloseOutput = false,
                Culture = CultureInfo.InvariantCulture,
                DateFormatHandling = DateFormatHandling.IsoDateFormat,
                FloatFormatHandling = FloatFormatHandling.String,
                Formatting = Formatting.None,
                StringEscapeHandling = StringEscapeHandling.Default
            })
            {
                token.WriteTo(writer);
                writer.Flush();
            }
            ThrowIfCancelled(cancellation, progress, stage);
            return StrictUtf8.GetBytes(text.ToString());
        }

        private static LottieOptimizationResult Execute(
            byte[] jsonUtf8,
            in LottieOptimizationSettings settings,
            bool hasThemes,
            bool analysisOnly,
            Func<float, string, bool> cancellation)
        {
            if (jsonUtf8 == null || jsonUtf8.Length == 0)
                throw new FormatException("Lottie optimization input is empty.");
            ValidateSettings(settings);

            ThrowIfCancelled(cancellation, 0f, "Parsing source JSON");
            JObject original = ParseRoot(
                jsonUtf8,
                cancellation,
                0.04f,
                "Validating source JSON");
            ThrowIfCancelled(cancellation, 0.12f, "Measuring source structure");
            LottieOptimizationMetrics beforeMetrics = Measure(
                original,
                cancellation,
                0.12f,
                "Measuring source structure");
            ThrowIfCancelled(cancellation, 0.18f, "Hashing source and settings");
            string sourceHash = ComputeSha256(jsonUtf8);
            string settingsHash = ComputeSettingsHash(settings);

            if (settings.Mode == LottieOptimizationMode.Off)
            {
                LottieOptimizationReport originalReport = LottieOptimizationReport.Original(
                    sourceHash,
                    settingsHash,
                    OptimizerVersion,
                    settings.VerificationMode,
                    beforeMetrics,
                    jsonUtf8.Length);
                if (analysisOnly)
                {
                    var statistics = default(LottieVisualVerificationStatistics);
                    originalReport = new LottieOptimizationReport(
                        sourceHash,
                        settingsHash,
                        OptimizerVersion,
                        settings.Mode,
                        LottieOptimizationStatus.AnalysisAvailable,
                        settings.VerificationMode,
                        LottieVerificationStrength.None,
                        false,
                        beforeMetrics,
                        beforeMetrics,
                        jsonUtf8.Length,
                        jsonUtf8.Length,
                        Array.Empty<string>(),
                        new[] { "Optimization mode is Off; analysis did not create a candidate." },
                        Array.Empty<string>(),
                        statistics);
                }
                ThrowIfCancelled(cancellation, 1f, "Optimization complete");
                return new LottieOptimizationResult(Copy(jsonUtf8), originalReport, false);
            }

            ThrowIfCancelled(cancellation, 0.22f, "Inspecting optimization restrictions");
            var run = new OptimizationRun(settings, hasThemes, original, cancellation);
            ThrowIfCancelled(cancellation, 0.28f, "Cloning optimization candidate");
            JObject candidate = (JObject)original.DeepClone();
            ThrowIfCancelled(cancellation, 0.32f, "Compacting source JSON");
            byte[] compactOriginal = SerializeDeterministic(
                original,
                cancellation,
                0.32f,
                "Compacting source JSON");
            run.ApplySafe(candidate, cancellation);
            if (settings.Mode == LottieOptimizationMode.Performance)
                run.ApplyPerformance(candidate, cancellation);
            ThrowIfCancelled(cancellation, 0.72f, "Validating preserved composition fields");
            EnsurePreservedCompositionFields(original, candidate);

            ThrowIfCancelled(cancellation, 0.76f, "Serializing optimized candidate");
            byte[] optimized = SerializeDeterministic(
                candidate,
                cancellation,
                0.76f,
                "Serializing optimized candidate");
            ThrowIfCancelled(cancellation, 0.84f, "Reparsing optimized candidate");
            JObject reparsed = ParseRoot(
                optimized,
                cancellation,
                0.84f,
                "Reparsing optimized candidate");
            ThrowIfCancelled(cancellation, 0.9f, "Checking deterministic serialization");
            byte[] repeat = SerializeDeterministic(
                reparsed,
                cancellation,
                0.9f,
                "Checking deterministic serialization");
            if (!BytesEqual(optimized, repeat))
                throw new InvalidOperationException("Deterministic Lottie serialization was not stable.");

            if (!BytesEqual(jsonUtf8, compactOriginal))
                run.Applied.Insert(0, "Deterministic JSON compaction");
            ThrowIfCancelled(cancellation, 0.94f, "Measuring optimized structure");
            LottieOptimizationMetrics afterMetrics = Measure(
                reparsed,
                cancellation,
                0.94f,
                "Measuring optimized structure");
            run.Finish(beforeMetrics, afterMetrics);

            ThrowIfCancelled(cancellation, 0.98f, "Building optimization report");
            bool changed = !BytesEqual(jsonUtf8, optimized);
            LottieOptimizationStatus status = analysisOnly
                ? LottieOptimizationStatus.AnalysisAvailable
                : LottieOptimizationStatus.Optimized;
            LottieVerificationStrength strength = !analysisOnly && !run.HasLossyChanges
                ? LottieVerificationStrength.SemanticOnly
                : LottieVerificationStrength.None;
            bool verificationPassed = !analysisOnly && !run.HasLossyChanges;
            var visualStatistics = default(LottieVisualVerificationStatistics);
            var report = new LottieOptimizationReport(
                sourceHash,
                settingsHash,
                OptimizerVersion,
                settings.Mode,
                status,
                settings.VerificationMode,
                strength,
                verificationPassed,
                beforeMetrics,
                afterMetrics,
                jsonUtf8.Length,
                optimized.Length,
                run.Applied.ToArray(),
                run.SkippedToArray(),
                run.WarningsToArray(),
                visualStatistics);

            ThrowIfCancelled(cancellation, 1f, "Optimization complete");
            return new LottieOptimizationResult(
                analysisOnly ? Copy(jsonUtf8) : optimized,
                report,
                !analysisOnly && changed);
        }

        private static JObject ParseRoot(
            byte[] jsonUtf8,
            Func<float, string, bool> cancellation = null,
            float progress = 0f,
            string stage = "Parsing source JSON")
        {
            ThrowIfCancelled(cancellation, progress, stage);
            string json;
            try
            {
                json = StrictUtf8.GetString(jsonUtf8);
            }
            catch (DecoderFallbackException exception)
            {
                throw new FormatException("Lottie optimization input is not valid UTF-8.", exception);
            }

            try
            {
                using var input = new CancellationAwareJsonTextReader(
                    new StringReader(json),
                    cancellation,
                    progress,
                    stage);
                using var reader = new JsonTextReader(input)
                {
                    CloseInput = false,
                    Culture = CultureInfo.InvariantCulture,
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Double,
                    MaxDepth = 256,
                    SupportMultipleContent = false
                };
                JToken token = JToken.Load(reader, new JsonLoadSettings
                {
                    CommentHandling = CommentHandling.Load,
                    DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error,
                    LineInfoHandling = LineInfoHandling.Load
                });
                if (token is not JObject root)
                    throw new FormatException("Lottie optimization input root must be a JSON object.");
                ValidateJsonValues(root, cancellation, progress, stage);
                ThrowIfCancelled(cancellation, progress, stage);
                return root;
            }
            catch (JsonException exception)
            {
                throw new FormatException(
                    "Lottie optimization input is malformed JSON: " + exception.Message,
                    exception);
            }
        }

        private static void ValidateJsonValues(
            JToken token,
            Func<float, string, bool> cancellation = null,
            float progress = 0f,
            string stage = "Validating JSON values")
        {
            var pending = new Stack<JToken>();
            var workItems = 0;
            pending.Push(token);
            while (pending.Count > 0)
            {
                JToken current = pending.Pop();
                ProbeCancellation(cancellation, progress, stage, ref workItems);
                if (current.Type == JTokenType.Comment ||
                    current.Type == JTokenType.Constructor ||
                    current.Type == JTokenType.Date ||
                    current.Type == JTokenType.Raw ||
                    current.Type == JTokenType.Undefined)
                {
                    throw new FormatException(
                        $"Lottie optimization input contains non-JSON token type '{current.Type}'.");
                }
                if (current is JValue value && IsNumeric(value.Type))
                {
                    double number = Convert.ToDouble(value.Value, CultureInfo.InvariantCulture);
                    if (double.IsNaN(number) || double.IsInfinity(number))
                        throw new FormatException("Lottie optimization input contains a non-finite number.");
                }
                if (current is JContainer container)
                {
                    foreach (JToken child in container.Children())
                        pending.Push(child);
                }
            }
        }

        private static void ValidateSettings(in LottieOptimizationSettings settings)
        {
            if (!Enum.IsDefined(typeof(LottieOptimizationMode), settings.Mode))
                throw new ArgumentOutOfRangeException(nameof(settings), "Optimization mode is invalid.");
            if (!Enum.IsDefined(typeof(LottieVerificationMode), settings.VerificationMode))
                throw new ArgumentOutOfRangeException(nameof(settings), "Verification mode is invalid.");
            if (!IsFinite(settings.PathSimplificationTolerance) ||
                settings.PathSimplificationTolerance < 0f)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(settings),
                    "Path simplification tolerance must be finite and non-negative.");
            }
            if (!IsFinite(settings.KeyframeReductionTolerance) ||
                settings.KeyframeReductionTolerance < 0f)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(settings),
                    "Keyframe reduction tolerance must be finite and non-negative.");
            }
            if (settings.NumericPrecision < 0 || settings.NumericPrecision > 9)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(settings),
                    "Numeric precision must be between zero and nine decimal places.");
            }
            if (!LottieAsset.IsNativeRenderScaleValid(settings.NativeRenderScale))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(settings),
                    "Native Render Scale must be finite and inside the supported range.");
            }
        }

        private static LottieOptimizationMetrics Measure(
            JObject root,
            Func<float, string, bool> cancellation,
            float progress,
            string stage)
        {
            var metrics = new MetricAccumulator { Animations = 1 };
            var workItems = 0;
            MeasureToken(
                root,
                ref metrics,
                cancellation,
                progress,
                stage,
                ref workItems);
            ThrowIfCancelled(cancellation, progress, stage);
            return new LottieOptimizationMetrics(
                metrics.Animations,
                metrics.Layers,
                metrics.Assets,
                metrics.Keyframes,
                metrics.PathVertices,
                metrics.PathSegments,
                metrics.Images,
                metrics.MasksAndMattes,
                metrics.Effects,
                metrics.Precompositions);
        }

        private static void MeasureToken(
            JToken token,
            ref MetricAccumulator metrics,
            Func<float, string, bool> cancellation,
            float progress,
            string stage,
            ref int workItems)
        {
            ProbeCancellation(cancellation, progress, stage, ref workItems);
            if (token is JObject item)
            {
                if (item["layers"] is JArray layers)
                    metrics.Layers = checked(metrics.Layers + layers.Count);
                if (item["assets"] is JArray assets)
                {
                    metrics.Assets = checked(metrics.Assets + assets.Count);
                    foreach (JToken assetToken in assets)
                    {
                        if (assetToken is not JObject asset)
                            continue;
                        if (asset["layers"] is JArray)
                            metrics.Precompositions = checked(metrics.Precompositions + 1);
                        else if (asset["p"]?.Type == JTokenType.String)
                            metrics.Images = checked(metrics.Images + 1);
                    }
                }
                if (item["masksProperties"] is JArray masks)
                    metrics.MasksAndMattes = checked(metrics.MasksAndMattes + masks.Count);
                if (LooksLikeLayer(item) &&
                    (ReadPositiveInteger(item["tt"]) || ReadPositiveInteger(item["td"])))
                {
                    metrics.MasksAndMattes = checked(metrics.MasksAndMattes + 1);
                }
                if (item["ef"] is JArray effects)
                    metrics.Effects = checked(metrics.Effects + effects.Count);
                if (IsPropertyWrapper(item) &&
                    ReadAnimationFlag(item["a"]) == 1 &&
                    item["k"] is JArray keyframes)
                {
                    foreach (JToken keyframe in keyframes)
                    {
                        if (keyframe is JObject frame && frame["t"] != null)
                            metrics.Keyframes = checked(metrics.Keyframes + 1);
                    }
                }
                if (TryReadPath(item, out PathSnapshot path))
                {
                    metrics.PathVertices = checked(metrics.PathVertices + path.Vertices.Length);
                    int segments = path.Closed
                        ? path.Vertices.Length
                        : Math.Max(0, path.Vertices.Length - 1);
                    metrics.PathSegments = checked(metrics.PathSegments + segments);
                }
            }

            if (token is JContainer container)
            {
                foreach (JToken child in container.Children())
                {
                    MeasureToken(
                        child,
                        ref metrics,
                        cancellation,
                        progress,
                        stage,
                        ref workItems);
                }
            }
        }

        private static void EnsurePreservedCompositionFields(JObject original, JObject candidate)
        {
            string[] fields = { "v", "fr", "ip", "op", "w", "h", "nm", "markers" };
            for (var index = 0; index < fields.Length; index++)
            {
                string field = fields[index];
                bool removedEmptyMarkerArray = field == "markers" &&
                                               original[field] is JArray markers &&
                                               markers.Count == 0 &&
                                               candidate[field] == null;
                if (!removedEmptyMarkerArray &&
                    !JToken.DeepEquals(original[field], candidate[field]))
                {
                    throw new InvalidOperationException(
                        $"Lottie optimization unexpectedly changed preserved composition field '{field}'.");
                }
            }
        }

        private static string FormatFloat(float value)
        {
            if (value == 0f)
                return "0";
            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        private static byte[] Copy(byte[] bytes)
        {
            var copy = new byte[bytes.Length];
            Buffer.BlockCopy(bytes, 0, copy, 0, bytes.Length);
            return copy;
        }

        private static bool BytesEqual(byte[] left, byte[] right)
        {
            if (ReferenceEquals(left, right))
                return true;
            if (left == null || right == null || left.Length != right.Length)
                return false;
            for (var index = 0; index < left.Length; index++)
            {
                if (left[index] != right[index])
                    return false;
            }
            return true;
        }

        private static bool IsNumeric(JTokenType type)
        {
            return type == JTokenType.Integer || type == JTokenType.Float;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static void ProbeCancellation(
            Func<float, string, bool> cancellation,
            float progress,
            string stage,
            ref int workItems)
        {
            if (cancellation == null)
                return;
            unchecked
            {
                workItems++;
            }
            if ((workItems & 63) == 0)
                ThrowIfCancelled(cancellation, progress, stage);
        }

        private static void ThrowIfCancelled(
            Func<float, string, bool> cancellation,
            float progress,
            string stage)
        {
            if (cancellation != null && cancellation(Mathf.Clamp01(progress), stage))
                throw new OperationCanceledException("Lottie optimization was cancelled.");
        }

        private sealed class CancellationAwareJsonTextReader : TextReader
        {
            private const int ProbeInterval = 4096;

            private readonly TextReader source;
            private readonly Func<float, string, bool> cancellation;
            private readonly float progress;
            private readonly string stage;
            private int charactersSinceProbe;

            internal CancellationAwareJsonTextReader(
                TextReader source,
                Func<float, string, bool> cancellation,
                float progress,
                string stage)
            {
                this.source = source;
                this.cancellation = cancellation;
                this.progress = progress;
                this.stage = stage;
            }

            public override int Peek()
            {
                return source.Peek();
            }

            public override int Read()
            {
                int value = source.Read();
                if (value >= 0)
                    RecordRead(1);
                return value;
            }

            public override int Read(char[] buffer, int index, int count)
            {
                int untilProbe = ProbeInterval - charactersSinceProbe;
                int read = source.Read(buffer, index, Math.Min(count, untilProbe));
                if (read > 0)
                    RecordRead(read);
                return read;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                    source.Dispose();
                base.Dispose(disposing);
            }

            private void RecordRead(int count)
            {
                charactersSinceProbe += count;
                if (charactersSinceProbe < ProbeInterval)
                    return;
                charactersSinceProbe = 0;
                ThrowIfCancelled(cancellation, progress, stage);
            }
        }

        private struct MetricAccumulator
        {
            internal int Animations;
            internal int Layers;
            internal int Assets;
            internal int Keyframes;
            internal int PathVertices;
            internal int PathSegments;
            internal int Images;
            internal int MasksAndMattes;
            internal int Effects;
            internal int Precompositions;
        }

        private sealed class OptimizationRun
        {
            private readonly LottieOptimizationSettings settings;
            private readonly bool semanticTransformsRestricted;
            private readonly string restrictionSummary;
            private readonly SortedSet<string> skipped = new SortedSet<string>(StringComparer.Ordinal);
            private readonly SortedSet<string> warnings = new SortedSet<string>(StringComparer.Ordinal);
            private int removedDefaults;
            private int collapsedProperties;
            private int collapsedKeyframes;
            private int simplifiedPaths;
            private int removedPathVertices;
            private int reducedKeyframes;
            private int roundedNumbers;
            private bool encounteredMalformedPath;
            private bool encounteredUnknownProperty;
            private bool sawPath;
            private bool sawNumericKeyframes;

            internal List<string> Applied { get; } = new List<string>();
            internal bool HasLossyChanges =>
                simplifiedPaths > 0 || reducedKeyframes > 0 || roundedNumbers > 0;

            internal OptimizationRun(
                in LottieOptimizationSettings settings,
                bool hasThemes,
                JObject root,
                Func<float, string, bool> cancellation)
            {
                this.settings = settings;
                var restrictions = new List<string>();
                if (hasThemes)
                    restrictions.Add("themes");
                if (root.Property("slots") != null)
                    restrictions.Add("slots");
                if (ContainsExpression(root, cancellation))
                    restrictions.Add("expressions");
                if (ContainsTextData(root, cancellation))
                    restrictions.Add("text");
                if (ContainsMemberNamed(root, "sid", cancellation))
                    restrictions.Add("slot references");
                if (ContainsUnknownLayerOrShapeType(root, cancellation))
                    restrictions.Add("unknown layer or shape types");
                string unknownNestedMember = FindUnknownNestedMember(root, cancellation);
                if (!string.IsNullOrEmpty(unknownNestedMember))
                    restrictions.Add("unknown nested member '" + unknownNestedMember + "'");
                if (ContainsVendorNamedMember(root, cancellation))
                    restrictions.Add("vendor-prefixed members");
                if (root.Property("meta") != null)
                    restrictions.Add("unrecognized metadata");

                var rootMemberWorkItems = 0;
                foreach (JProperty property in root.Properties())
                {
                    ProbeCancellation(
                        cancellation,
                        0.22f,
                        "Inspecting optimization restrictions",
                        ref rootMemberWorkItems);
                    if (!KnownRootMembers.Contains(property.Name) && property.Name != "meta")
                        restrictions.Add("unknown root member '" + property.Name + "'");
                }

                semanticTransformsRestricted = restrictions.Count > 0;
                restrictionSummary = restrictions.Count == 0
                    ? string.Empty
                    : string.Join(", ", restrictions);
                if (semanticTransformsRestricted)
                {
                    warnings.Add(
                        "Semantic and lossy optimization passes were restricted because the source " +
                        "contains " + restrictionSummary + ". Unknown or externally referenced data " +
                        "was preserved fail-closed.");
                }
            }

            internal void ApplySafe(
                JObject root,
                Func<float, string, bool> cancellation)
            {
                const float progress = 0.42f;
                const string stage = "Applying safe optimizations";
                ThrowIfCancelled(cancellation, progress, stage);
                if (semanticTransformsRestricted)
                {
                    skipped.Add(
                        "Safe semantic transforms, including default removal and exact " +
                        "constant-property collapse, were skipped because the source contains " +
                        restrictionSummary + ".");
                    return;
                }

                removedDefaults = RemoveProvenRootDefaults(root);
                WalkObjects(root, item =>
                {
                    if (TryCollapseConstantProperty(
                            item,
                            out int removed,
                            out bool unknown,
                            cancellation,
                            progress,
                            stage))
                    {
                        collapsedProperties++;
                        collapsedKeyframes = checked(collapsedKeyframes + removed);
                    }
                    encounteredUnknownProperty |= unknown;
                }, cancellation, progress, stage);
                if (encounteredUnknownProperty)
                {
                    skipped.Add(
                        "Some constant-property candidates were preserved because they contain " +
                        "unrecognized members.");
                    warnings.Add(
                        "At least one constant property was preserved fail-closed because its " +
                        "wrapper or containing Lottie object has unrecognized members.");
                }
            }

            internal void ApplyPerformance(
                JObject root,
                Func<float, string, bool> cancellation)
            {
                const float progress = 0.58f;
                const string stage = "Applying performance optimizations";
                ThrowIfCancelled(cancellation, progress, stage);
                if (semanticTransformsRestricted)
                {
                    skipped.Add(
                        "Performance transforms were skipped because the source contains " +
                        restrictionSummary + ".");
                    return;
                }

                WalkObjects(root, item =>
                {
                    PathCollectionStatus pathStatus = TryCollectPathSnapshots(
                        item,
                        out List<PathSnapshot> paths,
                        cancellation,
                        progress,
                        stage);
                    if (pathStatus != PathCollectionStatus.NotAPath)
                        sawPath = true;
                    if (pathStatus == PathCollectionStatus.Malformed)
                    {
                        encounteredMalformedPath = true;
                    }
                    else if (pathStatus == PathCollectionStatus.Valid &&
                             TrySimplifyPaths(
                                 paths,
                                 settings.PathSimplificationTolerance,
                                 out int removed,
                                 cancellation,
                                 progress,
                                 stage))
                    {
                        simplifiedPaths++;
                        removedPathVertices = checked(removedPathVertices + removed);
                    }

                    if (LooksLikeNumericKeyframes(
                            item,
                            cancellation,
                            progress,
                            stage))
                        sawNumericKeyframes = true;
                    if (TryReduceNumericKeyframes(
                            item,
                            settings.KeyframeReductionTolerance,
                            out int keyframesRemoved,
                            out bool unknown,
                            cancellation,
                            progress,
                            stage))
                    {
                        reducedKeyframes = checked(reducedKeyframes + keyframesRemoved);
                    }
                    encounteredUnknownProperty |= unknown;
                }, cancellation, progress, stage);

                if (settings.RoundNumbers)
                {
                    roundedNumbers = RoundKnownProperties(
                        root,
                        settings.NumericPrecision,
                        out bool roundingUnknown,
                        cancellation,
                        progress,
                        stage);
                    encounteredUnknownProperty |= roundingUnknown;
                }

                if (encounteredMalformedPath)
                {
                    skipped.Add(
                        "Path simplification skipped because path topology or members were not " +
                        "uniformly understood.");
                    warnings.Add(
                        "At least one path was preserved because its animated topology, tangents, " +
                        "or members could not be proven compatible across every snapshot.");
                }
                if (encounteredUnknownProperty)
                {
                    skipped.Add(
                        "Some performance candidates were preserved because they contain " +
                        "unrecognized property or keyframe members.");
                }
            }

            internal void Finish(
                in LottieOptimizationMetrics before,
                in LottieOptimizationMetrics after)
            {
                if (before.Animations != after.Animations ||
                    before.Layers != after.Layers ||
                    before.Assets != after.Assets ||
                    before.Images != after.Images ||
                    before.MasksAndMattes != after.MasksAndMattes ||
                    before.Effects != after.Effects ||
                    before.Precompositions != after.Precompositions ||
                    after.Keyframes > before.Keyframes ||
                    after.PathVertices > before.PathVertices ||
                    after.PathSegments > before.PathSegments)
                {
                    throw new InvalidOperationException(
                        "Lottie optimization changed structural metrics outside its allowed reductions.");
                }

                if (removedDefaults > 0)
                {
                    Applied.Add(
                        "Removed " + removedDefaults.ToString(CultureInfo.InvariantCulture) +
                        " proven specification-default or empty root members");
                }
                if (collapsedProperties > 0)
                {
                    Applied.Add(
                        "Collapsed " + collapsedProperties.ToString(CultureInfo.InvariantCulture) +
                        " exact constant properties (" +
                        collapsedKeyframes.ToString(CultureInfo.InvariantCulture) +
                        " serialized keyframes removed)");
                }
                else
                {
                    skipped.Add("No exact constant properties met the safe-collapse requirements.");
                }

                if (settings.Mode == LottieOptimizationMode.Performance)
                {
                    if (simplifiedPaths > 0)
                    {
                        Applied.Add(
                            "Simplified " + simplifiedPaths.ToString(CultureInfo.InvariantCulture) +
                            " cubic paths (" +
                            removedPathVertices.ToString(CultureInfo.InvariantCulture) +
                            " serialized vertices removed)");
                    }
                    else if (!semanticTransformsRestricted && !encounteredMalformedPath)
                    {
                        skipped.Add(sawPath
                            ? "No cubic path vertices were removable within the selected tolerance."
                            : "Path simplification found no eligible cubic paths.");
                    }

                    if (reducedKeyframes > 0)
                    {
                        Applied.Add(
                            "Reduced " + reducedKeyframes.ToString(CultureInfo.InvariantCulture) +
                            " temporal numeric keyframes");
                    }
                    else if (!semanticTransformsRestricted)
                    {
                        skipped.Add(sawNumericKeyframes
                            ? "No numeric keyframes were removable within the selected tolerance."
                            : "Temporal reduction found no eligible linear numeric keyframes.");
                    }

                    if (settings.RoundNumbers)
                    {
                        if (roundedNumbers > 0)
                        {
                            Applied.Add(
                                "Rounded " + roundedNumbers.ToString(CultureInfo.InvariantCulture) +
                                " known non-timing numeric values to " +
                                settings.NumericPrecision.ToString(CultureInfo.InvariantCulture) +
                                " decimal places");
                        }
                        else if (!semanticTransformsRestricted)
                        {
                            skipped.Add("Numeric rounding found no known non-timing values to change.");
                        }
                    }
                }

                if (settings.RecompressImages)
                {
                    skipped.Add(
                        "Image recompression is unsupported and was not performed; embedded image " +
                        "bytes were preserved exactly.");
                    warnings.Add(
                        "Image recompression was requested but is not implemented because this " +
                        "optimizer cannot yet prove resource and visual equivalence.");
                }
                else if (settings.Mode == LottieOptimizationMode.Performance && before.Images > 0)
                {
                    skipped.Add(
                        "Image recompression is unsupported; embedded image bytes were preserved exactly.");
                }

                if (Applied.Count == 0)
                    skipped.Add("The source was already compact and no eligible structural work was found.");
            }

            internal string[] SkippedToArray()
            {
                var values = new string[skipped.Count];
                skipped.CopyTo(values);
                return values;
            }

            internal string[] WarningsToArray()
            {
                var values = new string[warnings.Count];
                warnings.CopyTo(values);
                return values;
            }
        }

        private static int RemoveProvenRootDefaults(JObject root)
        {
            var removed = 0;
            removed += RemoveNumberWhenEqual(root, "ddd", 0d);
            removed += RemoveEmptyRootArray(root, "assets");
            removed += RemoveEmptyRootArray(root, "chars");
            removed += RemoveEmptyRootArray(root, "markers");
            removed += RemoveEmptyRootContainer(root, "slots");
            if (root["fonts"] is JObject fonts &&
                HasOnlyMembers(fonts, "list") &&
                fonts["list"] is JArray fontList &&
                fontList.Count == 0)
            {
                root.Property("fonts")?.Remove();
                removed++;
            }
            return removed;
        }

        private static void WalkObjects(
            JToken token,
            Action<JObject> visit,
            Func<float, string, bool> cancellation,
            float progress,
            string stage)
        {
            var workItems = 0;
            WalkObjects(
                token,
                visit,
                cancellation,
                progress,
                stage,
                ref workItems);
            ThrowIfCancelled(cancellation, progress, stage);
        }

        private static void WalkObjects(
            JToken token,
            Action<JObject> visit,
            Func<float, string, bool> cancellation,
            float progress,
            string stage,
            ref int workItems)
        {
            ProbeCancellation(cancellation, progress, stage, ref workItems);
            if (token is JObject item)
                visit(item);

            if (token is not JContainer container)
                return;
            var children = new List<JToken>();
            foreach (JToken child in container.Children())
            {
                children.Add(child);
                ProbeCancellation(cancellation, progress, stage, ref workItems);
            }
            for (var index = 0; index < children.Count; index++)
            {
                WalkObjects(
                    children[index],
                    visit,
                    cancellation,
                    progress,
                    stage,
                    ref workItems);
            }
        }

        private static bool TryCollapseConstantProperty(
            JObject property,
            out int removedKeyframes,
            out bool unknownMembers,
            Func<float, string, bool> cancellation,
            float progress,
            string stage)
        {
            removedKeyframes = 0;
            unknownMembers = false;
            if (!IsPropertyWrapper(property) || ReadAnimationFlag(property["a"]) != 1)
                return false;
            if (IsTimingProperty(property))
                return false;
            if (property["k"] is not JArray keyframes || keyframes.Count < 2)
                return false;
            if (!HasOnlyMembers(property, PropertyMembers) || !HasOnlyKnownAncestors(property))
            {
                unknownMembers = true;
                return false;
            }
            if (keyframes[0] is not JObject first || first["s"] == null)
                return false;

            JToken constantValue = first["s"];
            JToken firstIncomingEasing = first["i"];
            JToken firstOutgoingEasing = first["o"];
            JToken firstHold = first["h"];
            var workItems = 0;
            for (var index = 0; index < keyframes.Count; index++)
            {
                ProbeCancellation(cancellation, progress, stage, ref workItems);
                if (keyframes[index] is not JObject frame || !HasOnlyMembers(frame, KeyframeMembers))
                {
                    unknownMembers = true;
                    return false;
                }
                if (!TryReadFiniteNumber(frame["t"], out _))
                    return false;

                bool terminalWithoutValue = index == keyframes.Count - 1 &&
                                            frame["s"] == null && frame["e"] == null;
                if (terminalWithoutValue)
                    continue;
                if (frame["s"] == null || frame["e"] == null ||
                    !JToken.DeepEquals(frame["s"], constantValue) ||
                    !JToken.DeepEquals(frame["e"], constantValue))
                {
                    return false;
                }
                if (!SameOptionalToken(firstIncomingEasing, frame["i"]) ||
                    !SameOptionalToken(firstOutgoingEasing, frame["o"]) ||
                    !SameOptionalToken(firstHold, frame["h"]))
                {
                    return false;
                }
            }

            JToken staticValue = constantValue.DeepClone();
            if (staticValue is JArray pathArray &&
                pathArray.Count == 1 &&
                pathArray[0] is JObject pathObject &&
                LooksLikePath(pathObject))
            {
                staticValue = pathObject.DeepClone();
            }
            property["a"] = 0;
            property["k"] = staticValue;
            removedKeyframes = keyframes.Count;
            return true;
        }

        private static bool ContainsExpression(
            JToken root,
            Func<float, string, bool> cancellation)
        {
            var found = false;
            WalkObjects(root, item =>
            {
                if (!found && item["x"]?.Type == JTokenType.String)
                    found = true;
            }, cancellation, 0.22f, "Inspecting optimization restrictions");
            return found;
        }

        private static bool ContainsMemberNamed(
            JToken root,
            string name,
            Func<float, string, bool> cancellation)
        {
            var found = false;
            WalkObjects(
                root,
                item => found |= item.Property(name) != null,
                cancellation,
                0.22f,
                "Inspecting optimization restrictions");
            return found;
        }

        private static bool ContainsVendorNamedMember(
            JToken root,
            Func<float, string, bool> cancellation)
        {
            var found = false;
            WalkObjects(root, item =>
            {
                if (found)
                    return;
                var workItems = 0;
                foreach (JProperty property in item.Properties())
                {
                    ProbeCancellation(
                        cancellation,
                        0.22f,
                        "Inspecting optimization restrictions",
                        ref workItems);
                    if (property.Name.StartsWith("x-", StringComparison.OrdinalIgnoreCase) ||
                        property.Name.StartsWith("x_", StringComparison.OrdinalIgnoreCase) ||
                        property.Name.StartsWith("_", StringComparison.Ordinal))
                    {
                        found = true;
                        return;
                    }
                }
            }, cancellation, 0.22f, "Inspecting optimization restrictions");
            return found;
        }

        private static string FindUnknownNestedMember(
            JObject root,
            Func<float, string, bool> cancellation)
        {
            string unknownMember = null;
            WalkObjects(root, item =>
            {
                if (unknownMember != null || ReferenceEquals(item, root))
                    return;
                HashSet<string> knownMembers = SelectKnownMembers(item);
                var workItems = 0;
                foreach (JProperty property in item.Properties())
                {
                    ProbeCancellation(
                        cancellation,
                        0.22f,
                        "Inspecting optimization restrictions",
                        ref workItems);
                    if (knownMembers == null ||
                        !IsKnownMemberInContext(item, knownMembers, property.Name))
                    {
                        unknownMember = property.Name;
                        return;
                    }
                }
            }, cancellation, 0.22f, "Inspecting optimization restrictions");
            return unknownMember;
        }

        private static HashSet<string> SelectKnownMembers(JObject item)
        {
            string containerName = ParentContainerName(item);
            if (item["v"] is JArray && item["i"] is JArray &&
                item["o"] is JArray && item.Property("c") != null)
            {
                return PathMembers;
            }
            if ((containerName == "i" || containerName == "o") &&
                item.Property("x") != null && item.Property("y") != null)
            {
                return KnownEasingMembers;
            }
            if (item.Parent is JArray)
            {
                switch (containerName)
                {
                    case "layers":
                        return KnownLayerMembers;
                    case "shapes":
                    case "it":
                        return KnownShapeMembers;
                    case "assets":
                        return KnownAssetMembers;
                    case "markers":
                        return KnownMarkerMembers;
                    case "masksProperties":
                        return KnownMaskMembers;
                    case "ef":
                        return KnownEffectMembers;
                    case "k":
                        return KeyframeMembers;
                }
            }
            bool isLayerTransform = containerName == "ks" &&
                item.Parent is JProperty transformProperty &&
                transformProperty.Parent is JObject transformOwner &&
                LooksLikeLayer(transformOwner);
            if (isLayerTransform || containerName == "tr")
                return KnownTransformMembers;
            if (containerName == "g")
                return KnownGradientMembers;
            if (containerName == "fonts")
                return KnownFontsContainerMembers;
            if (item.Property("a") != null && item.Property("k") != null)
                return PropertyMembers;
            return null;
        }

        private static bool IsKnownMemberInContext(
            JObject item,
            HashSet<string> knownMembers,
            string memberName)
        {
            if (!knownMembers.Contains(memberName))
                return false;
            if (ReferenceEquals(knownMembers, KnownLayerMembers))
                return IsKnownLayerMember(item, memberName);
            if (ReferenceEquals(knownMembers, KnownShapeMembers))
                return IsKnownShapeMember(item, memberName);
            return true;
        }

        private static bool IsKnownLayerMember(JObject layer, string memberName)
        {
            if (memberName is "ddd" or "ind" or "ty" or "nm" or "parent" or
                "sr" or "ks" or "ao" or "ip" or "op" or "st" or "bm" or
                "tt" or "td" or "tp" or "hasMask" or "masksProperties" or
                "ef" or "cl" or "hd" or "ln" or "ct" or "mb" or "xt" or "mn")
            {
                return true;
            }
            if (layer["ty"]?.Type != JTokenType.Integer)
                return false;

            int layerType = layer.Value<int>("ty");
            return memberName switch
            {
                "refId" => layerType is 0 or 2,
                "w" or "h" or "tm" => layerType == 0,
                "sw" or "sh" or "sc" or "solidColor" => layerType == 1,
                "shapes" => layerType == 4,
                "t" => layerType == 5,
                _ => false
            };
        }

        private static bool IsKnownShapeMember(JObject shape, string memberName)
        {
            if (memberName is "ty" or "nm" or "mn" or "hd" or "bm" or "ix")
                return true;
            if (shape["ty"]?.Type != JTokenType.String)
                return false;

            return shape.Value<string>("ty") switch
            {
                "gr" => memberName is "cix" or "np" or "it",
                "rc" => memberName is "d" or "p" or "s" or "r",
                "el" => memberName is "d" or "p" or "s",
                "sr" => memberName is "d" or "sy" or "pt" or "p" or "r" or
                    "or" or "os" or "ir" or "is",
                "sh" => memberName is "ind" or "ks",
                "fl" => memberName is "c" or "o" or "r" or "fillEnabled",
                "st" => memberName is "c" or "o" or "w" or "lc" or "lj" or
                    "ml" or "ml2" or "d" or "fillEnabled",
                "gf" => memberName is "o" or "r" or "g" or "s" or "e" or
                    "t" or "h" or "a",
                "gs" => memberName is "o" or "w" or "lc" or "lj" or "ml" or
                    "ml2" or "g" or "s" or "e" or "t" or "h" or "a" or "d",
                "tr" => memberName is "a" or "p" or "s" or "r" or "o" or
                    "sk" or "sa" or "so" or "eo",
                "tm" => memberName is "s" or "e" or "o" or "m",
                "mm" => memberName == "mm",
                "rp" => memberName is "c" or "o" or "m" or "tr",
                _ => false
            };
        }

        private static string ParentContainerName(JObject item)
        {
            if (item.Parent is JProperty directProperty)
                return directProperty.Name;
            return item.Parent is JArray array && array.Parent is JProperty arrayProperty
                ? arrayProperty.Name
                : string.Empty;
        }

        private static bool ContainsUnknownLayerOrShapeType(
            JObject root,
            Func<float, string, bool> cancellation)
        {
            var unknown = false;
            WalkObjects(root, item =>
            {
                if (unknown)
                    return;
                if (item["layers"] is JArray layers)
                {
                    var workItems = 0;
                    foreach (JToken token in layers)
                    {
                        ProbeCancellation(
                            cancellation,
                            0.22f,
                            "Inspecting optimization restrictions",
                            ref workItems);
                        if (token is not JObject layer ||
                            layer["ty"]?.Type != JTokenType.Integer ||
                            layer["ty"].Value<long>() < 0L ||
                            layer["ty"].Value<long>() > 5L)
                        {
                            unknown = true;
                            return;
                        }
                    }
                }
                CheckShapeArray(
                    item["shapes"] as JArray,
                    ref unknown,
                    cancellation);
                CheckShapeArray(
                    item["it"] as JArray,
                    ref unknown,
                    cancellation);
            }, cancellation, 0.22f, "Inspecting optimization restrictions");
            return unknown;
        }

        private static bool ContainsTextData(
            JObject root,
            Func<float, string, bool> cancellation)
        {
            bool found = root["chars"] is JArray characters && characters.Count > 0 ||
                         root["fonts"] is JObject fonts &&
                         fonts["list"] is JArray fontList && fontList.Count > 0;
            WalkObjects(root, item =>
            {
                if (found || item["ty"]?.Type != JTokenType.Integer)
                    return;
                found = item.Value<int>("ty") == 5;
            }, cancellation, 0.22f, "Inspecting optimization restrictions");
            return found;
        }

        private static void CheckShapeArray(
            JArray shapes,
            ref bool unknown,
            Func<float, string, bool> cancellation)
        {
            if (shapes == null || unknown)
                return;
            var workItems = 0;
            foreach (JToken token in shapes)
            {
                ProbeCancellation(
                    cancellation,
                    0.22f,
                    "Inspecting optimization restrictions",
                    ref workItems);
                if (token is not JObject shape ||
                    shape["ty"]?.Type != JTokenType.String ||
                    !KnownShapeTypes.Contains(shape["ty"].Value<string>()))
                {
                    unknown = true;
                    return;
                }
            }
        }

        private static bool IsPropertyWrapper(JObject item)
        {
            return item != null && ReadAnimationFlag(item["a"]) >= 0 && item["k"] != null;
        }

        private static bool IsTimingProperty(JObject property)
        {
            return property.Parent is JProperty member &&
                   string.Equals(member.Name, "tm", StringComparison.Ordinal);
        }

        private static bool IsKnownNonTimingNumericProperty(JObject property)
        {
            return property.Parent is JProperty member &&
                   RoundedPropertyNames.Contains(member.Name) &&
                   !IsTimingProperty(property);
        }

        private static bool LooksLikeLayer(JObject item)
        {
            return item?["ty"]?.Type == JTokenType.Integer &&
                   (item["ind"] != null ||
                    item["ks"] is JObject ||
                    item["ip"] != null ||
                    item["op"] != null ||
                    item["refId"] != null);
        }

        private static bool LooksLikePath(JObject item)
        {
            return item?["v"] != null || item?["i"] != null || item?["o"] != null;
        }

        private static bool HasOnlyMembers(JObject item, HashSet<string> names)
        {
            foreach (JProperty property in item.Properties())
            {
                if (!names.Contains(property.Name))
                    return false;
            }
            return true;
        }

        private static bool HasOnlyMembers(JObject item, string name)
        {
            foreach (JProperty property in item.Properties())
            {
                if (!string.Equals(property.Name, name, StringComparison.Ordinal))
                    return false;
            }
            return true;
        }

        private static bool SameOptionalToken(JToken left, JToken right)
        {
            return left == null ? right == null : right != null && JToken.DeepEquals(left, right);
        }

        private static bool HasOnlyKnownAncestors(JObject item)
        {
            JToken current = item.Parent;
            while (current != null)
            {
                if (current is JObject ancestor)
                {
                    HashSet<string> knownMembers = ancestor.Parent == null
                        ? KnownRootMembers
                        : SelectKnownMembers(ancestor);
                    if (knownMembers == null)
                        return false;
                    foreach (JProperty property in ancestor.Properties())
                    {
                        if (!IsKnownMemberInContext(
                                ancestor,
                                knownMembers,
                                property.Name))
                        {
                            return false;
                        }
                    }
                }
                current = current.Parent;
            }
            return true;
        }

        private static int RemoveNumberWhenEqual(JObject item, string name, double expected)
        {
            JProperty property = item.Property(name);
            if (property == null ||
                !TryReadFiniteNumber(property.Value, out double value) ||
                value != expected)
            {
                return 0;
            }
            property.Remove();
            return 1;
        }

        private static int RemoveEmptyRootArray(JObject root, string name)
        {
            if (root[name] is not JArray array || array.Count != 0)
                return 0;
            root.Property(name)?.Remove();
            return 1;
        }

        private static int RemoveEmptyRootContainer(JObject root, string name)
        {
            JToken token = root[name];
            if (token is not JArray && token is not JObject || token.HasValues)
                return 0;
            root.Property(name)?.Remove();
            return 1;
        }

        private static int ReadAnimationFlag(JToken token)
        {
            if (token?.Type != JTokenType.Integer)
                return -1;
            long value = token.Value<long>();
            return value == 0L || value == 1L ? (int)value : -1;
        }

        private static bool ReadPositiveInteger(JToken token)
        {
            return token?.Type == JTokenType.Integer && token.Value<long>() > 0L;
        }

        private static bool TryReadFiniteNumber(JToken token, out double value)
        {
            value = 0d;
            if (token == null || !IsNumeric(token.Type))
                return false;
            value = token.Value<double>();
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static PathCollectionStatus TryCollectPathSnapshots(
            JObject property,
            out List<PathSnapshot> paths,
            Func<float, string, bool> cancellation,
            float progress,
            string stage)
        {
            paths = null;
            if (!IsPropertyWrapper(property))
                return PathCollectionStatus.NotAPath;

            int animated = ReadAnimationFlag(property["a"]);
            JToken value = property["k"];
            var workItems = 0;
            bool mightBePath = animated == 0
                ? CouldContainPath(value)
                : value is JArray frames && ContainsPathKeyframeValue(
                    frames,
                    cancellation,
                    progress,
                    stage,
                    ref workItems);
            if (!mightBePath)
                return PathCollectionStatus.NotAPath;
            if (!HasOnlyMembers(property, PropertyMembers) || !HasOnlyKnownAncestors(property))
                return PathCollectionStatus.Malformed;

            paths = new List<PathSnapshot>();
            if (animated == 0)
            {
                if (!TryExtractPath(
                        value,
                        out PathSnapshot path,
                        cancellation,
                        progress,
                        stage))
                    return PathCollectionStatus.Malformed;
                paths.Add(path);
                return PathCollectionStatus.Valid;
            }

            if (animated != 1 || value is not JArray keyframes || keyframes.Count == 0)
                return PathCollectionStatus.Malformed;
            for (var index = 0; index < keyframes.Count; index++)
            {
                ProbeCancellation(cancellation, progress, stage, ref workItems);
                if (keyframes[index] is not JObject frame ||
                    !HasOnlyMembers(frame, KeyframeMembers) ||
                    !TryReadFiniteNumber(frame["t"], out _))
                {
                    return PathCollectionStatus.Malformed;
                }

                bool terminal = index == keyframes.Count - 1;
                if (frame["s"] == null && frame["e"] == null && terminal)
                    continue;
                if (!TryExtractPath(
                        frame["s"],
                        out PathSnapshot start,
                        cancellation,
                        progress,
                        stage) ||
                    !TryExtractPath(
                        frame["e"],
                        out PathSnapshot end,
                        cancellation,
                        progress,
                        stage))
                {
                    return PathCollectionStatus.Malformed;
                }
                paths.Add(start);
                paths.Add(end);
            }

            if (paths.Count == 0)
                return PathCollectionStatus.Malformed;
            int vertexCount = paths[0].Vertices.Length;
            bool closed = paths[0].Closed;
            for (var index = 1; index < paths.Count; index++)
            {
                ProbeCancellation(cancellation, progress, stage, ref workItems);
                if (paths[index].Vertices.Length != vertexCount || paths[index].Closed != closed)
                    return PathCollectionStatus.Malformed;
            }
            return PathCollectionStatus.Valid;
        }

        private static bool TryReadPath(
            JObject item,
            out PathSnapshot path,
            Func<float, string, bool> cancellation = null,
            float progress = 0f,
            string stage = "Reading path geometry")
        {
            path = default;
            if (!LooksLikePath(item) ||
                item["v"] is not JArray vertices ||
                item["i"] is not JArray incoming ||
                item["o"] is not JArray outgoing ||
                item["c"]?.Type != JTokenType.Boolean ||
                vertices.Count != incoming.Count ||
                vertices.Count != outgoing.Count)
            {
                return false;
            }

            var workItems = 0;
            if (!TryReadPoints(
                    vertices,
                    out Point[] vertexPoints,
                    cancellation,
                    progress,
                    stage,
                    ref workItems) ||
                !TryReadPoints(
                    incoming,
                    out Point[] incomingPoints,
                    cancellation,
                    progress,
                    stage,
                    ref workItems) ||
                !TryReadPoints(
                    outgoing,
                    out Point[] outgoingPoints,
                    cancellation,
                    progress,
                    stage,
                    ref workItems))
            {
                return false;
            }
            path = new PathSnapshot(
                item,
                vertexPoints,
                incomingPoints,
                outgoingPoints,
                item["c"].Value<bool>());
            return true;
        }

        private static bool TryExtractPath(
            JToken token,
            out PathSnapshot path,
            Func<float, string, bool> cancellation,
            float progress,
            string stage)
        {
            path = default;
            if (token is JArray wrapper && wrapper.Count == 1)
                token = wrapper[0];
            return token is JObject item &&
                   HasOnlyMembers(item, PathMembers) &&
                   TryReadPath(item, out path, cancellation, progress, stage);
        }

        private static bool CouldContainPath(JToken token)
        {
            if (token is JObject item)
                return LooksLikePath(item);
            return token is JArray array &&
                   array.Count == 1 &&
                   array[0] is JObject child &&
                   LooksLikePath(child);
        }

        private static bool ContainsPathKeyframeValue(
            JArray frames,
            Func<float, string, bool> cancellation,
            float progress,
            string stage,
            ref int workItems)
        {
            foreach (JToken token in frames)
            {
                ProbeCancellation(cancellation, progress, stage, ref workItems);
                if (token is JObject frame &&
                    (CouldContainPath(frame["s"]) || CouldContainPath(frame["e"])))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool TryReadPoints(
            JArray array,
            out Point[] points,
            Func<float, string, bool> cancellation,
            float progress,
            string stage,
            ref int workItems)
        {
            points = new Point[array.Count];
            for (var index = 0; index < array.Count; index++)
            {
                ProbeCancellation(cancellation, progress, stage, ref workItems);
                if (array[index] is not JArray vector ||
                    vector.Count != 2 ||
                    !TryReadFiniteNumber(vector[0], out double x) ||
                    !TryReadFiniteNumber(vector[1], out double y))
                {
                    points = null;
                    return false;
                }
                points[index] = new Point(x, y);
            }
            return true;
        }

        private static bool TrySimplifyPaths(
            List<PathSnapshot> paths,
            float tolerance,
            out int removedSerializedVertices,
            Func<float, string, bool> cancellation,
            float progress,
            string stage)
        {
            removedSerializedVertices = 0;
            if (paths == null || paths.Count == 0)
                return false;
            int count = paths[0].Vertices.Length;
            int minimum = paths[0].Closed ? 3 : 2;
            if (count <= minimum)
                return false;

            var retained = new List<int>(count);
            var workItems = 0;
            for (var index = 0; index < count; index++)
            {
                retained.Add(index);
                ProbeCancellation(cancellation, progress, stage, ref workItems);
            }

            bool changed;
            do
            {
                changed = false;
                int firstCandidate = paths[0].Closed ? 0 : 1;
                int lastExclusive = paths[0].Closed ? retained.Count : retained.Count - 1;
                for (var position = firstCandidate;
                     position < lastExclusive && retained.Count > minimum;
                     position++)
                {
                    ProbeCancellation(cancellation, progress, stage, ref workItems);
                    int previousPosition = position == 0 ? retained.Count - 1 : position - 1;
                    int nextPosition = position == retained.Count - 1 ? 0 : position + 1;
                    int previous = retained[previousPosition];
                    int candidate = retained[position];
                    int next = retained[nextPosition];
                    bool removable = true;
                    for (var pathIndex = 0; pathIndex < paths.Count && removable; pathIndex++)
                    {
                        ProbeCancellation(cancellation, progress, stage, ref workItems);
                        PathSnapshot path = paths[pathIndex];
                        removable = IsSmoothVertex(path, previous, candidate, next) &&
                                    RemovalWithinTolerance(
                                        path,
                                        previous,
                                        next,
                                        tolerance,
                                        cancellation,
                                        progress,
                                        stage,
                                        ref workItems);
                    }
                    if (!removable)
                        continue;
                    retained.RemoveAt(position);
                    changed = true;
                    break;
                }
            }
            while (changed);

            if (retained.Count == count)
                return false;
            for (var pathIndex = 0; pathIndex < paths.Count; pathIndex++)
            {
                ProbeCancellation(cancellation, progress, stage, ref workItems);
                RetainPathIndices(
                    paths[pathIndex].Path,
                    retained,
                    cancellation,
                    progress,
                    stage,
                    ref workItems);
            }
            removedSerializedVertices = checked((count - retained.Count) * paths.Count);
            return true;
        }

        private static bool IsSmoothVertex(
            in PathSnapshot path,
            int previous,
            int candidate,
            int next)
        {
            Point incoming = path.Incoming[candidate];
            Point outgoing = path.Outgoing[candidate];
            double incomingLength = incoming.LengthSquared;
            double outgoingLength = outgoing.LengthSquared;
            const double epsilon = 1e-16;
            if (incomingLength <= epsilon && outgoingLength <= epsilon)
            {
                Point toPrevious = path.Vertices[previous] - path.Vertices[candidate];
                Point toNext = path.Vertices[next] - path.Vertices[candidate];
                return NormalizedDot(toPrevious, toNext) <= -0.985d;
            }
            if (incomingLength <= epsilon || outgoingLength <= epsilon)
                return false;
            return NormalizedDot(incoming, outgoing) <= -0.985d;
        }

        private static bool RemovalWithinTolerance(
            in PathSnapshot path,
            int previous,
            int next,
            double tolerance,
            Func<float, string, bool> cancellation,
            float progress,
            string stage,
            ref int workItems)
        {
            var original = new List<Point>();
            original.Add(path.Vertices[previous]);
            int segmentCount = 0;
            int start = previous;
            while (start != next)
            {
                ProbeCancellation(cancellation, progress, stage, ref workItems);
                int end = start + 1;
                if (end == path.Vertices.Length)
                    end = 0;
                if (!path.Closed && end <= start)
                    return false;
                AddCubicSamples(
                    path,
                    start,
                    end,
                    8,
                    original,
                    cancellation,
                    progress,
                    stage,
                    ref workItems);
                start = end;
                segmentCount++;
                if (segmentCount > path.Vertices.Length)
                    return false;
            }

            var proposed = new List<Point>();
            proposed.Add(path.Vertices[previous]);
            AddCubicSamples(
                path,
                previous,
                next,
                Math.Max(16, segmentCount * 8),
                proposed,
                cancellation,
                progress,
                stage,
                ref workItems);
            double limitSquared = tolerance * tolerance + 1e-18d;
            return MaximumPolylineDistanceSquared(
                       original,
                       proposed,
                       cancellation,
                       progress,
                       stage,
                       ref workItems) <= limitSquared &&
                   MaximumPolylineDistanceSquared(
                       proposed,
                       original,
                       cancellation,
                       progress,
                       stage,
                       ref workItems) <= limitSquared;
        }

        private static void AddCubicSamples(
            in PathSnapshot path,
            int start,
            int end,
            int sampleCount,
            List<Point> output,
            Func<float, string, bool> cancellation,
            float progress,
            string stage,
            ref int workItems)
        {
            Point p0 = path.Vertices[start];
            Point p1 = p0 + path.Outgoing[start];
            Point p3 = path.Vertices[end];
            Point p2 = p3 + path.Incoming[end];
            for (var sample = 1; sample <= sampleCount; sample++)
            {
                ProbeCancellation(cancellation, progress, stage, ref workItems);
                double t = sample / (double)sampleCount;
                double inverse = 1d - t;
                output.Add(
                    p0 * (inverse * inverse * inverse) +
                    p1 * (3d * inverse * inverse * t) +
                    p2 * (3d * inverse * t * t) +
                    p3 * (t * t * t));
            }
        }

        private static double MaximumPolylineDistanceSquared(
            List<Point> source,
            List<Point> target,
            Func<float, string, bool> cancellation,
            float progress,
            string stage,
            ref int workItems)
        {
            var maximum = 0d;
            for (var sourceIndex = 0; sourceIndex < source.Count; sourceIndex++)
            {
                ProbeCancellation(cancellation, progress, stage, ref workItems);
                var minimum = double.MaxValue;
                for (var targetIndex = 1; targetIndex < target.Count; targetIndex++)
                {
                    ProbeCancellation(cancellation, progress, stage, ref workItems);
                    double distance = DistanceToSegmentSquared(
                        source[sourceIndex],
                        target[targetIndex - 1],
                        target[targetIndex]);
                    if (distance < minimum)
                        minimum = distance;
                }
                if (minimum > maximum)
                    maximum = minimum;
            }
            return maximum;
        }

        private static double DistanceToSegmentSquared(Point point, Point start, Point end)
        {
            Point segment = end - start;
            double lengthSquared = segment.LengthSquared;
            if (lengthSquared <= 1e-24d)
                return (point - start).LengthSquared;
            double t = Point.Dot(point - start, segment) / lengthSquared;
            t = Math.Max(0d, Math.Min(1d, t));
            Point nearest = start + segment * t;
            return (point - nearest).LengthSquared;
        }

        private static double NormalizedDot(Point left, Point right)
        {
            double denominator = Math.Sqrt(left.LengthSquared * right.LengthSquared);
            return denominator <= 1e-24d ? 1d : Point.Dot(left, right) / denominator;
        }

        private static void RetainPathIndices(
            JObject path,
            List<int> retained,
            Func<float, string, bool> cancellation,
            float progress,
            string stage,
            ref int workItems)
        {
            string[] arrays = { "v", "i", "o" };
            for (var arrayIndex = 0; arrayIndex < arrays.Length; arrayIndex++)
            {
                var source = (JArray)path[arrays[arrayIndex]];
                var replacement = new JArray();
                for (var index = 0; index < retained.Count; index++)
                {
                    ProbeCancellation(cancellation, progress, stage, ref workItems);
                    replacement.Add(source[retained[index]].DeepClone());
                }
                path[arrays[arrayIndex]] = replacement;
            }
        }

        private static bool LooksLikeNumericKeyframes(
            JObject property,
            Func<float, string, bool> cancellation,
            float progress,
            string stage)
        {
            if (!IsPropertyWrapper(property) ||
                !IsKnownNonTimingNumericProperty(property) ||
                ReadAnimationFlag(property["a"]) != 1 ||
                property["k"] is not JArray keyframes)
            {
                return false;
            }
            var workItems = 0;
            foreach (JToken token in keyframes)
            {
                ProbeCancellation(cancellation, progress, stage, ref workItems);
                if (token is JObject frame &&
                    (TryReadNumericVector(
                         frame["s"],
                         out _,
                         cancellation,
                         progress,
                         stage,
                         ref workItems) ||
                     TryReadNumericVector(
                         frame["e"],
                         out _,
                         cancellation,
                         progress,
                         stage,
                         ref workItems)))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool TryReduceNumericKeyframes(
            JObject property,
            float tolerance,
            out int removed,
            out bool unknownMembers,
            Func<float, string, bool> cancellation,
            float progress,
            string stage)
        {
            removed = 0;
            unknownMembers = false;
            if (!IsPropertyWrapper(property) ||
                !IsKnownNonTimingNumericProperty(property) ||
                ReadAnimationFlag(property["a"]) != 1 ||
                property["k"] is not JArray keyframes ||
                keyframes.Count < 3)
            {
                return false;
            }
            if (!HasOnlyMembers(property, PropertyMembers) || !HasOnlyKnownAncestors(property))
            {
                unknownMembers = LooksLikeNumericKeyframes(
                    property,
                    cancellation,
                    progress,
                    stage);
                return false;
            }

            var points = new NumericKeyframePoint[keyframes.Count];
            var workItems = 0;
            double[] previousEnd = null;
            JToken previousEndToken = null;
            var dimensions = -1;
            var previousTime = double.NegativeInfinity;
            for (var index = 0; index < keyframes.Count; index++)
            {
                ProbeCancellation(cancellation, progress, stage, ref workItems);
                if (keyframes[index] is not JObject frame || !HasOnlyMembers(frame, KeyframeMembers))
                {
                    unknownMembers = LooksLikeNumericKeyframes(
                        property,
                        cancellation,
                        progress,
                        stage);
                    return false;
                }
                if (!TryReadFiniteNumber(frame["t"], out double time) || time <= previousTime)
                    return false;
                previousTime = time;
                if (frame["i"] != null || frame["o"] != null ||
                    frame["h"] != null &&
                    (!TryReadFiniteNumber(frame["h"], out double hold) || hold != 0d))
                {
                    return false;
                }

                bool terminal = index == keyframes.Count - 1;
                double[] start;
                JToken serializedStart;
                if (TryReadNumericVector(
                        frame["s"],
                        out start,
                        cancellation,
                        progress,
                        stage,
                        ref workItems))
                {
                    serializedStart = frame["s"];
                }
                else if (terminal && previousEnd != null && frame["s"] == null)
                {
                    start = previousEnd;
                    serializedStart = previousEndToken;
                }
                else
                {
                    return false;
                }

                if (dimensions < 0)
                    dimensions = start.Length;
                if (start.Length != dimensions ||
                    index > 0 && !VectorsEqual(previousEnd, start))
                {
                    return false;
                }
                points[index] = new NumericKeyframePoint(
                    time,
                    start,
                    serializedStart.DeepClone());

                if (!terminal)
                {
                    if (!TryReadNumericVector(
                            frame["e"],
                            out previousEnd,
                            cancellation,
                            progress,
                            stage,
                            ref workItems) ||
                        previousEnd.Length != dimensions)
                    {
                        return false;
                    }
                    previousEndToken = frame["e"];
                }
                else if (frame["e"] != null &&
                         (!TryReadNumericVector(
                              frame["e"],
                              out double[] terminalEnd,
                              cancellation,
                              progress,
                              stage,
                              ref workItems) ||
                          !VectorsEqual(start, terminalEnd)))
                {
                    return false;
                }
            }

            var keep = new bool[points.Length];
            keep[0] = true;
            keep[keep.Length - 1] = true;
            MarkTemporalPoints(
                points,
                0,
                points.Length - 1,
                tolerance,
                keep,
                cancellation,
                progress,
                stage,
                ref workItems);
            var retainedCount = 0;
            for (var index = 0; index < keep.Length; index++)
            {
                ProbeCancellation(cancellation, progress, stage, ref workItems);
                retainedCount += keep[index] ? 1 : 0;
            }
            if (retainedCount == keyframes.Count)
                return false;

            var retainedIndices = new List<int>(retainedCount);
            for (var index = 0; index < keep.Length; index++)
            {
                ProbeCancellation(cancellation, progress, stage, ref workItems);
                if (keep[index])
                    retainedIndices.Add(index);
            }
            var replacement = new JArray();
            for (var retainedIndex = 0; retainedIndex < retainedIndices.Count; retainedIndex++)
            {
                ProbeCancellation(cancellation, progress, stage, ref workItems);
                int sourceIndex = retainedIndices[retainedIndex];
                var frame = (JObject)keyframes[sourceIndex].DeepClone();
                if (retainedIndex < retainedIndices.Count - 1)
                {
                    int nextSourceIndex = retainedIndices[retainedIndex + 1];
                    frame["e"] = points[nextSourceIndex].SerializedValue.DeepClone();
                }
                replacement.Add(frame);
            }
            property["k"] = replacement;
            removed = keyframes.Count - retainedCount;
            return true;
        }

        private static void MarkTemporalPoints(
            NumericKeyframePoint[] points,
            int first,
            int last,
            double tolerance,
            bool[] keep,
            Func<float, string, bool> cancellation,
            float progress,
            string stage,
            ref int workItems)
        {
            if (last <= first + 1)
                return;
            double duration = points[last].Time - points[first].Time;
            var maximumError = -1d;
            var maximumIndex = -1;
            for (var index = first + 1; index < last; index++)
            {
                ProbeCancellation(cancellation, progress, stage, ref workItems);
                double ratio = duration <= 0d
                    ? 0d
                    : (points[index].Time - points[first].Time) / duration;
                double error = 0d;
                for (var component = 0; component < points[index].Values.Length; component++)
                {
                    ProbeCancellation(cancellation, progress, stage, ref workItems);
                    double reconstructed =
                        points[first].Values[component] +
                        (points[last].Values[component] - points[first].Values[component]) * ratio;
                    error = Math.Max(error, Math.Abs(points[index].Values[component] - reconstructed));
                }
                if (error > maximumError)
                {
                    maximumError = error;
                    maximumIndex = index;
                }
            }
            if (maximumError <= tolerance)
                return;
            keep[maximumIndex] = true;
            MarkTemporalPoints(
                points,
                first,
                maximumIndex,
                tolerance,
                keep,
                cancellation,
                progress,
                stage,
                ref workItems);
            MarkTemporalPoints(
                points,
                maximumIndex,
                last,
                tolerance,
                keep,
                cancellation,
                progress,
                stage,
                ref workItems);
        }

        private static bool TryReadNumericVector(
            JToken token,
            out double[] values,
            Func<float, string, bool> cancellation,
            float progress,
            string stage,
            ref int workItems)
        {
            values = null;
            if (TryReadFiniteNumber(token, out double scalar))
            {
                values = new[] { scalar };
                return true;
            }
            if (token is not JArray array || array.Count == 0)
                return false;
            values = new double[array.Count];
            for (var index = 0; index < array.Count; index++)
            {
                ProbeCancellation(cancellation, progress, stage, ref workItems);
                if (!TryReadFiniteNumber(array[index], out values[index]))
                {
                    values = null;
                    return false;
                }
            }
            return true;
        }

        private static bool VectorsEqual(double[] left, double[] right)
        {
            if (left == null || right == null || left.Length != right.Length)
                return false;
            for (var index = 0; index < left.Length; index++)
            {
                if (left[index] != right[index])
                    return false;
            }
            return true;
        }

        private static int RoundKnownProperties(
            JObject root,
            int precision,
            out bool unknownMembers,
            Func<float, string, bool> cancellation,
            float progress,
            string stage)
        {
            var changed = 0;
            var workItems = 0;
            unknownMembers = false;
            RoundKnownPropertiesRecursive(
                root,
                precision,
                ref changed,
                ref unknownMembers,
                cancellation,
                progress,
                stage,
                ref workItems);
            ThrowIfCancelled(cancellation, progress, stage);
            return changed;
        }

        private static void RoundKnownPropertiesRecursive(
            JToken token,
            int precision,
            ref int changed,
            ref bool unknownMembers,
            Func<float, string, bool> cancellation,
            float progress,
            string stage,
            ref int workItems)
        {
            ProbeCancellation(cancellation, progress, stage, ref workItems);
            if (token is JObject item)
            {
                var properties = new List<JProperty>();
                foreach (JProperty property in item.Properties())
                    properties.Add(property);
                for (var index = 0; index < properties.Count; index++)
                {
                    JProperty member = properties[index];
                    if (RoundedPropertyNames.Contains(member.Name) &&
                        member.Value is JObject property &&
                        IsPropertyWrapper(property) &&
                        HasOnlyMembers(property, PropertyMembers))
                    {
                        if (HasOnlyKnownAncestors(property))
                        {
                            changed = checked(changed + RoundPropertyValues(
                                property,
                                precision,
                                cancellation,
                                progress,
                                stage,
                                ref workItems));
                        }
                        else
                            unknownMembers = true;
                    }
                    RoundKnownPropertiesRecursive(
                        member.Value,
                        precision,
                        ref changed,
                        ref unknownMembers,
                        cancellation,
                        progress,
                        stage,
                        ref workItems);
                }
                return;
            }
            if (token is JArray array)
            {
                foreach (JToken child in array)
                    RoundKnownPropertiesRecursive(
                        child,
                        precision,
                        ref changed,
                        ref unknownMembers,
                        cancellation,
                        progress,
                        stage,
                        ref workItems);
            }
        }

        private static int RoundPropertyValues(
            JObject property,
            int precision,
            Func<float, string, bool> cancellation,
            float progress,
            string stage,
            ref int workItems)
        {
            var changed = 0;
            int animated = ReadAnimationFlag(property["a"]);
            if (animated == 0)
            {
                RoundNumericValues(
                    property["k"],
                    precision,
                    ref changed,
                    cancellation,
                    progress,
                    stage,
                    ref workItems);
            }
            else if (animated == 1 && property["k"] is JArray keyframes)
            {
                foreach (JToken token in keyframes)
                {
                    ProbeCancellation(cancellation, progress, stage, ref workItems);
                    if (token is not JObject frame || !HasOnlyMembers(frame, KeyframeMembers))
                        continue;
                    RoundNumericValues(
                        frame["s"],
                        precision,
                        ref changed,
                        cancellation,
                        progress,
                        stage,
                        ref workItems);
                    RoundNumericValues(
                        frame["e"],
                        precision,
                        ref changed,
                        cancellation,
                        progress,
                        stage,
                        ref workItems);
                }
            }
            return changed;
        }

        private static void RoundNumericValues(
            JToken token,
            int precision,
            ref int changed,
            Func<float, string, bool> cancellation,
            float progress,
            string stage,
            ref int workItems)
        {
            ProbeCancellation(cancellation, progress, stage, ref workItems);
            if (token == null)
                return;
            if (token is JValue value && value.Type == JTokenType.Float)
            {
                double source = Convert.ToDouble(value.Value, CultureInfo.InvariantCulture);
                double rounded = Math.Round(source, precision, MidpointRounding.AwayFromZero);
                if (BitConverter.DoubleToInt64Bits(source) != BitConverter.DoubleToInt64Bits(rounded))
                {
                    value.Value = rounded;
                    changed++;
                }
                return;
            }
            if (token is JArray array)
            {
                foreach (JToken child in array)
                {
                    RoundNumericValues(
                        child,
                        precision,
                        ref changed,
                        cancellation,
                        progress,
                        stage,
                        ref workItems);
                }
                return;
            }
            if (token is JObject item &&
                HasOnlyMembers(item, PathMembers) &&
                TryReadPath(item, out _))
            {
                RoundNumericValues(
                    item["v"],
                    precision,
                    ref changed,
                    cancellation,
                    progress,
                    stage,
                    ref workItems);
                RoundNumericValues(
                    item["i"],
                    precision,
                    ref changed,
                    cancellation,
                    progress,
                    stage,
                    ref workItems);
                RoundNumericValues(
                    item["o"],
                    precision,
                    ref changed,
                    cancellation,
                    progress,
                    stage,
                    ref workItems);
            }
        }

        private enum PathCollectionStatus
        {
            NotAPath,
            Valid,
            Malformed
        }

        private readonly struct PathSnapshot
        {
            internal JObject Path { get; }
            internal Point[] Vertices { get; }
            internal Point[] Incoming { get; }
            internal Point[] Outgoing { get; }
            internal bool Closed { get; }

            internal PathSnapshot(
                JObject path,
                Point[] vertices,
                Point[] incoming,
                Point[] outgoing,
                bool closed)
            {
                Path = path;
                Vertices = vertices;
                Incoming = incoming;
                Outgoing = outgoing;
                Closed = closed;
            }
        }

        private readonly struct Point
        {
            internal double X { get; }
            internal double Y { get; }
            internal double LengthSquared => X * X + Y * Y;

            internal Point(double x, double y)
            {
                X = x;
                Y = y;
            }

            internal static double Dot(Point left, Point right)
            {
                return left.X * right.X + left.Y * right.Y;
            }

            public static Point operator +(Point left, Point right)
            {
                return new Point(left.X + right.X, left.Y + right.Y);
            }

            public static Point operator -(Point left, Point right)
            {
                return new Point(left.X - right.X, left.Y - right.Y);
            }

            public static Point operator *(Point point, double scalar)
            {
                return new Point(point.X * scalar, point.Y * scalar);
            }
        }

        private readonly struct NumericKeyframePoint
        {
            internal double Time { get; }
            internal double[] Values { get; }
            internal JToken SerializedValue { get; }

            internal NumericKeyframePoint(double time, double[] values, JToken serializedValue)
            {
                Time = time;
                Values = values;
                SerializedValue = serializedValue;
            }
        }
    }
}
