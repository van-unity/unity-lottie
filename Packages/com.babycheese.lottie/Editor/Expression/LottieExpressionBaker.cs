using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using Acornima;
using Acornima.Ast;
using Jint;
using Jint.Native;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

[assembly: InternalsVisibleTo("BabyCheese.Lottie.Tests.EditMode.Expressions")]
[assembly: InternalsVisibleTo("BabyCheese.Lottie.Editor")]

namespace BabyCheese.Lottie.Editor
{
    internal readonly struct LottieExpressionCompositionMetadata
    {
        internal string AnimationId { get; }
        internal double FrameRate { get; }
        internal double InFrame { get; }
        internal double OutFrame { get; }

        internal LottieExpressionCompositionMetadata(
            string animationId,
            double frameRate,
            double inFrame,
            double outFrame)
        {
            AnimationId = animationId;
            FrameRate = frameRate;
            InFrame = inFrame;
            OutFrame = outFrame;
        }
    }

    internal enum LottieExpressionValueKind
    {
        Null,
        Number,
        Vector2,
        Vector3,
        Vector4,
        Boolean,
        Text,
        Json
    }

    internal readonly struct LottieExpressionValue
    {
        private readonly double[] components;

        internal LottieExpressionValueKind Kind { get; }
        internal double Number => components != null && components.Length > 0 ? components[0] : 0d;
        internal ReadOnlySpan<double> Components => components ?? Array.Empty<double>();
        internal bool Boolean { get; }
        internal string Text { get; }
        internal string Json { get; }

        private LottieExpressionValue(
            LottieExpressionValueKind kind,
            double[] components,
            bool boolean,
            string text,
            string json)
        {
            Kind = kind;
            this.components = components;
            Boolean = boolean;
            Text = text ?? string.Empty;
            Json = json ?? string.Empty;
        }

        internal static LottieExpressionValue FromToken(JToken token)
        {
            if (token == null || token.Type is JTokenType.Null or JTokenType.Undefined)
            {
                return new LottieExpressionValue(
                    LottieExpressionValueKind.Null,
                    Array.Empty<double>(),
                    false,
                    string.Empty,
                    "null");
            }

            if (token.Type is JTokenType.Integer or JTokenType.Float)
            {
                return new LottieExpressionValue(
                    LottieExpressionValueKind.Number,
                    new[] { token.Value<double>() },
                    false,
                    string.Empty,
                    string.Empty);
            }

            if (token.Type == JTokenType.Boolean)
            {
                return new LottieExpressionValue(
                    LottieExpressionValueKind.Boolean,
                    Array.Empty<double>(),
                    token.Value<bool>(),
                    string.Empty,
                    string.Empty);
            }

            if (token.Type == JTokenType.String)
            {
                return new LottieExpressionValue(
                    LottieExpressionValueKind.Text,
                    Array.Empty<double>(),
                    false,
                    token.Value<string>(),
                    string.Empty);
            }

            if (TryReadNumericArray(token, out var values))
            {
                var kind = values.Length switch
                {
                    1 => LottieExpressionValueKind.Number,
                    2 => LottieExpressionValueKind.Vector2,
                    3 => LottieExpressionValueKind.Vector3,
                    4 => LottieExpressionValueKind.Vector4,
                    _ => LottieExpressionValueKind.Json
                };
                if (kind != LottieExpressionValueKind.Json)
                {
                    return new LottieExpressionValue(
                        kind,
                        values,
                        false,
                        string.Empty,
                        string.Empty);
                }
            }

            return new LottieExpressionValue(
                LottieExpressionValueKind.Json,
                Array.Empty<double>(),
                false,
                string.Empty,
                token.ToString(Formatting.None));
        }

        private static bool TryReadNumericArray(JToken token, out double[] values)
        {
            values = null;
            if (token is not JArray array)
                return false;
            if (array.Count == 1 && array[0] is JArray nested)
                array = nested;
            if (array.Count < 1 || array.Count > 4)
                return false;

            values = new double[array.Count];
            for (var i = 0; i < array.Count; i++)
            {
                if (array[i].Type is not JTokenType.Integer and not JTokenType.Float)
                {
                    values = null;
                    return false;
                }
                values[i] = array[i].Value<double>();
            }
            return true;
        }
    }

    internal enum LottieExpressionDiagnosticCode
    {
        Baked,
        RuntimeReference,
        UnsupportedReference,
        UnsupportedSyntax,
        InvalidLink,
        DependencyBinding,
        DependencyCycle,
        EvaluationFailure,
        OutputTypeMismatch,
        MissingFallback,
        SampleBudgetExhausted
    }

    internal readonly struct LottieExpressionBinding
    {
        internal string Id { get; }
        internal string PropertyPath { get; }
        internal int ExpressionIndex { get; }
        internal string Expression { get; }
        internal LottieExpressionValue Fallback { get; }
        internal LottieExpressionDiagnosticCode Reason { get; }

        internal LottieExpressionBinding(
            string id,
            string propertyPath,
            int expressionIndex,
            string expression,
            in LottieExpressionValue fallback,
            LottieExpressionDiagnosticCode reason)
        {
            Id = id;
            PropertyPath = propertyPath;
            ExpressionIndex = expressionIndex;
            Expression = expression;
            Fallback = fallback;
            Reason = reason;
        }
    }

    internal readonly struct LottieExpressionDiagnostic
    {
        internal LottieExpressionDiagnosticCode Code { get; }
        internal string PropertyPath { get; }
        internal int ExpressionIndex { get; }
        internal double? SourceFrame { get; }
        internal string Message { get; }

        internal LottieExpressionDiagnostic(
            LottieExpressionDiagnosticCode code,
            string propertyPath,
            int expressionIndex,
            double? sourceFrame,
            string message)
        {
            Code = code;
            PropertyPath = propertyPath;
            ExpressionIndex = expressionIndex;
            SourceFrame = sourceFrame;
            Message = message;
        }
    }

    internal readonly struct LottieExpressionBakeResult
    {
        private readonly LottieExpressionBinding[] bindings;
        private readonly LottieExpressionDiagnostic[] diagnostics;

        internal JObject Composition { get; }
        internal int BakedCount { get; }
        internal int BindingCount => bindings?.Length ?? 0;
        internal ReadOnlySpan<LottieExpressionBinding> Bindings =>
            bindings ?? Array.Empty<LottieExpressionBinding>();
        internal ReadOnlySpan<LottieExpressionDiagnostic> Diagnostics =>
            diagnostics ?? Array.Empty<LottieExpressionDiagnostic>();

        internal LottieExpressionBakeResult(
            JObject composition,
            int bakedCount,
            LottieExpressionBinding[] bindings,
            LottieExpressionDiagnostic[] diagnostics)
        {
            Composition = composition;
            BakedCount = bakedCount;
            this.bindings = bindings ?? Array.Empty<LottieExpressionBinding>();
            this.diagnostics = diagnostics ?? Array.Empty<LottieExpressionDiagnostic>();
        }
    }

    /// <summary>
    /// Evaluates a deliberately bounded, deterministic expression subset in the Editor.
    /// The returned composition is an owned clone and never contains expression source.
    /// </summary>
    internal sealed class LottieExpressionBaker
    {
        private const int MaximumFrameCount = 100000;
        private const int MaximumExpressionCount = 256;
        private const int MaximumExpressionCharacters = 64 * 1024;
        private const int MaximumTotalExpressionCharacters = 1024 * 1024;
        private const int MaximumExpressionNodes = 4096;
        private const int MaximumTotalExpressionNodes = 65536;
        // Typical authored expressions span a few hundred frames. 4096 samples leaves
        // substantial room while avoiding an import that spends tens of thousands of VM runs.
        private const int MaximumTotalSamples = 4096;
        private const int MaximumDependencyDepth = 64;
        private const int MaximumStatements = 10000;
        private const uint MaximumArraySize = 1024;
        private const long MaximumEvaluationMemory = 16L * 1024L * 1024L;
        private const int CanonicalDecimalPlaces = 7;

        private const string EvaluationPrelude = @"
'use strict';
var value = JSON.parse(__valueJson);
var __links = JSON.parse(__linksJson);
var __loopValues = JSON.parse(__loopValuesJson);
var __wiggleSeedOffset = 0;
function link(key) {
    var id = typeof key === 'number'
        ? 'i:' + String(Math.trunc(key))
        : 'p:' + String(key);
    if (!Object.prototype.hasOwnProperty.call(__links, id))
        throw new Error('Expression link was not resolved by the baker.');
    return __links[id];
}
function __loopValue(direction, mode, keyframes) {
    mode = mode === undefined ? 'cycle' : String(mode).toLowerCase();
    keyframes = keyframes === undefined ? 0 : Math.trunc(keyframes);
    var key = direction + '|' + mode + '|' + String(keyframes);
    if (!Object.prototype.hasOwnProperty.call(__loopValues, key))
        throw new Error('Loop arguments were not resolved by the baker.');
    return __loopValues[key];
}
function loopIn(mode, keyframes) { return __loopValue('in', mode, keyframes); }
function loopOut(mode, keyframes) { return __loopValue('out', mode, keyframes); }
function seedRandom(offset, timeless) {
    if (typeof offset !== 'number' || !Number.isFinite(offset))
        throw new TypeError('seedRandom offset must be a finite number.');
    if (timeless !== undefined && typeof timeless !== 'boolean')
        throw new TypeError('seedRandom timeless must be a boolean.');
    __wiggleSeedOffset = offset;
}
function __mix32(value) {
    value = Math.imul(value ^ (value >>> 16), 0x45d9f3b);
    value = Math.imul(value ^ (value >>> 16), 0x45d9f3b);
    return (value ^ (value >>> 16)) >>> 0;
}
function __latticeNoise(channel, octave, lattice) {
    var seed = Math.floor(__wiggleSeedOffset * 65536.0);
    var mixed = (__noiseBase ^ Math.imul(seed | 0, 0x27d4eb2d) ^
        Math.imul(channel + 1, 0x9e3779b1) ^ Math.imul(octave + 1, 0x165667b1) ^
        Math.imul(lattice | 0, 0x85ebca6b)) | 0;
    return __mix32(mixed) / 2147483647.5 - 1.0;
}
function __smoothNoise(channel, octave, position) {
    var left = Math.floor(position);
    var amount = position - left;
    amount = amount * amount * amount * (amount * (amount * 6.0 - 15.0) + 10.0);
    var a = __latticeNoise(channel, octave, left);
    var b = __latticeNoise(channel, octave, left + 1);
    return a + (b - a) * amount;
}
function __wiggleAmount(channel, frequency, amplitude, octaves, amplitudeMultiplier, sampleTime) {
    var amount = 0.0;
    for (var octave = 0; octave < octaves; octave++) {
        amount += __smoothNoise(channel, octave, sampleTime * frequency) * amplitude;
        frequency *= 2.0;
        amplitude *= amplitudeMultiplier;
    }
    return amount;
}
function wiggle(frequency, amplitude, octaves, amplitudeMultiplier, sampleTime) {
    if (typeof frequency !== 'number' || !Number.isFinite(frequency) || frequency < 0.0)
        throw new TypeError('wiggle frequency must be a finite non-negative number.');
    if (typeof amplitude !== 'number' || !Number.isFinite(amplitude))
        throw new TypeError('wiggle amplitude must be a finite number.');
    if (octaves === undefined)
        octaves = 1;
    if (typeof octaves !== 'number' || !Number.isFinite(octaves) ||
        Math.trunc(octaves) !== octaves || octaves < 1 || octaves > 8)
        throw new TypeError('wiggle octaves must be an integer from 1 through 8.');
    if (amplitudeMultiplier === undefined)
        amplitudeMultiplier = 0.5;
    if (typeof amplitudeMultiplier !== 'number' || !Number.isFinite(amplitudeMultiplier))
        throw new TypeError('wiggle amplitude multiplier must be a finite number.');
    if (sampleTime === undefined)
        sampleTime = time;
    if (typeof sampleTime !== 'number' || !Number.isFinite(sampleTime))
        throw new TypeError('wiggle sample time must be a finite number.');
    if (typeof value === 'number')
        return value + __wiggleAmount(0, frequency, amplitude, octaves, amplitudeMultiplier, sampleTime);
    if (Array.isArray(value)) {
        var result = new Array(value.length);
        for (var i = 0; i < value.length; i++) {
            if (typeof value[i] !== 'number')
                throw new TypeError('wiggle only supports numeric values.');
            result[i] = value[i] + __wiggleAmount(
                i, frequency, amplitude, octaves, amplitudeMultiplier, sampleTime);
        }
        return result;
    }
    throw new TypeError('wiggle only supports scalar and vector properties.');
}
";

        private static readonly Prepared<Script> PreparedEvaluationPrelude =
            Engine.PrepareScript(EvaluationPrelude, "<lottie-expression-baker>", true);

        private static readonly HashSet<string> AllowedGlobals = new HashSet<string>(StringComparer.Ordinal)
        {
            "time", "frame", "value", "Math", "wiggle", "seedRandom", "loopIn", "loopOut", "link",
            "undefined"
        };

        private static readonly HashSet<string> RuntimeGlobals = new HashSet<string>(StringComparer.Ordinal)
        {
            "thisComp", "thisLayer", "thisProperty", "effect", "content", "transform",
            "sourceText", "marker", "footage", "comp", "layer", "parent", "index",
            "name", "text", "data", "posterizeTime"
        };

        private static readonly HashSet<string> UnsupportedGlobals = new HashSet<string>(StringComparer.Ordinal)
        {
            "Date", "performance", "Intl", "Temporal", "random", "eval",
            "Function", "Promise", "fetch", "XMLHttpRequest", "WebAssembly", "Atomics",
            "SharedArrayBuffer", "require", "console"
        };

        private static readonly HashSet<string> AllowedMathMembers = new HashSet<string>(StringComparer.Ordinal)
        {
            "E", "LN10", "LN2", "LOG10E", "LOG2E", "PI", "SQRT1_2", "SQRT2",
            "abs", "acos", "acosh", "asin", "asinh", "atan", "atan2", "atanh",
            "cbrt", "ceil", "clz32", "cos", "cosh", "exp", "expm1", "floor",
            "fround", "hypot", "imul", "log", "log10", "log1p", "log2", "max",
            "min", "pow", "round", "sign", "sin", "sinh", "sqrt", "tan", "tanh",
            "trunc"
        };

        private readonly JObject composition;
        private readonly LottieExpressionCompositionMetadata metadata;
        private readonly int frameCount;
        private readonly Func<float, string, bool> cancellation;
        private readonly List<ExpressionRecord> expressions = new List<ExpressionRecord>();
        private readonly Dictionary<string, PropertyNode> propertiesByPath =
            new Dictionary<string, PropertyNode>(StringComparer.Ordinal);
        private readonly Dictionary<int, List<PropertyNode>> propertiesByIndex =
            new Dictionary<int, List<PropertyNode>>();
        private readonly Dictionary<string, ExpressionRecord> expressionsByPath =
            new Dictionary<string, ExpressionRecord>(StringComparer.Ordinal);
        private int discoveredTokenCount;
        private int currentEvaluationIndex;
        private int totalExpressionCharacters;
        private int totalExpressionNodes;
        private int remainingBakeSamples = MaximumTotalSamples;
        private int remainingImporterSamples;

        private LottieExpressionBaker(
            JObject composition,
            in LottieExpressionCompositionMetadata metadata,
            int frameCount,
            Func<float, string, bool> cancellation)
        {
            this.composition = composition;
            this.metadata = metadata;
            this.frameCount = frameCount;
            this.cancellation = cancellation;
        }

        internal static LottieExpressionBakeResult Bake(
            JObject source,
            in LottieExpressionCompositionMetadata metadata,
            Func<float, string, bool> cancellation = null)
        {
            var remainingSampleWork = MaximumTotalSamples;
            return Bake(source, metadata, ref remainingSampleWork, cancellation);
        }

        internal static LottieExpressionBakeResult Bake(
            JObject source,
            in LottieExpressionCompositionMetadata metadata,
            ref int remainingSampleWork,
            Func<float, string, bool> cancellation = null)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));
            ValidateMetadata(metadata, out var frameCount);

            ThrowIfCancelled(cancellation, 0f, "Cloning expression source data");
            var ownedComposition = (JObject)source.DeepClone();
            ThrowIfCancelled(cancellation, 0.02f, "Scanning imported expression properties");
            var baker = new LottieExpressionBaker(
                ownedComposition,
                metadata,
                frameCount,
                cancellation);
            return baker.BakeExpressions(ref remainingSampleWork);
        }

        private LottieExpressionBakeResult BakeExpressions(ref int remainingSampleWork)
        {
            Discover(composition, "$");
            remainingImporterSamples = remainingSampleWork;
            ReportCancellation(0.1f, "Discovered imported expressions");
            for (var i = 0; i < expressions.Count; i++)
            {
                ReportCancellation(
                    Progress(0.1f, 0.3f, i, expressions.Count),
                    "Analyzing imported expressions");
                Analyze(expressions[i]);
            }
            for (var i = 0; i < expressions.Count; i++)
            {
                currentEvaluationIndex = i;
                ReportCancellation(
                    Progress(0.3f, 0.85f, i, expressions.Count),
                    "Sampling imported expressions");
                Evaluate(expressions[i], 0);
            }
            remainingSampleWork = remainingImporterSamples;

            var bindings = new List<LottieExpressionBinding>();
            var diagnostics = new List<LottieExpressionDiagnostic>();
            var bakedCount = 0;

            for (var i = 0; i < expressions.Count; i++)
            {
                ReportCancellation(
                    Progress(0.85f, 0.99f, i, expressions.Count),
                    "Encoding baked expressions and runtime bindings");
                var record = expressions[i];
                record.Property.Remove("x");
                if (record.State == ExpressionState.Baked)
                {
                    RewriteAsDenseKeyframes(record.Property, record.Samples);
                    bakedCount++;
                    diagnostics.Add(new LottieExpressionDiagnostic(
                        LottieExpressionDiagnosticCode.Baked,
                        record.Path,
                        record.ExpressionIndex,
                        null,
                        $"Baked {frameCount.ToString(CultureInfo.InvariantCulture)} source-frame samples."));
                    continue;
                }

                var fallback = LottieExpressionValue.FromToken(record.Fallback);
                bindings.Add(new LottieExpressionBinding(
                    metadata.AnimationId + ":" + record.Path,
                    record.Path,
                    record.ExpressionIndex,
                    record.Expression,
                    fallback,
                    record.FailureCode));
                diagnostics.Add(new LottieExpressionDiagnostic(
                    record.FailureCode,
                    record.Path,
                    record.ExpressionIndex,
                    record.FailureFrame,
                    record.FailureMessage));
            }

            ReportCancellation(1f, "Expression preparation complete");
            return new LottieExpressionBakeResult(
                composition,
                bakedCount,
                bindings.ToArray(),
                diagnostics.ToArray());
        }

        private void ReportCancellation(float progress, string stage)
        {
            ThrowIfCancelled(cancellation, progress, stage);
        }

        private static void ThrowIfCancelled(
            Func<float, string, bool> cancellation,
            float progress,
            string stage)
        {
            if (cancellation != null && cancellation(
                    Math.Max(0f, Math.Min(1f, progress)),
                    stage))
            {
                throw new OperationCanceledException("Lottie expression preparation was cancelled.");
            }
        }

        private static float Progress(
            float start,
            float end,
            float completed,
            int total)
        {
            if (total <= 0)
                return end;
            float ratio = Math.Max(0f, Math.Min(1f, completed / total));
            return start + (end - start) * ratio;
        }

        private void Discover(JToken token, string path)
        {
            discoveredTokenCount++;
            if ((discoveredTokenCount & 255) == 0)
            {
                ReportCancellation(
                    0.05f,
                    "Scanning imported expression properties");
            }
            if (token is JObject item)
            {
                PropertyNode propertyNode = null;
                if (item["k"] != null)
                {
                    propertyNode = new PropertyNode(
                        item,
                        path,
                        item["ix"]?.Type == JTokenType.Integer ? item.Value<int>("ix") : -1);
                    propertiesByPath.Add(path, propertyNode);
                    if (propertyNode.ExpressionIndex >= 0)
                    {
                        if (!propertiesByIndex.TryGetValue(propertyNode.ExpressionIndex, out var matches))
                        {
                            matches = new List<PropertyNode>();
                            propertiesByIndex.Add(propertyNode.ExpressionIndex, matches);
                        }
                        matches.Add(propertyNode);
                    }
                }

                if (item["x"]?.Type == JTokenType.String)
                {
                    var expression = item.Value<string>("x");
                    if (!string.IsNullOrWhiteSpace(expression))
                    {
                        if (expression.Length > MaximumExpressionCharacters)
                        {
                            throw new FormatException(
                                $"Expression at '{path}' exceeds the {MaximumExpressionCharacters} character limit.");
                        }
                        if (expressions.Count >= MaximumExpressionCount)
                        {
                            throw new FormatException(
                                $"Expression import exceeds the {MaximumExpressionCount} expression limit.");
                        }
                        if (totalExpressionCharacters >
                            MaximumTotalExpressionCharacters - expression.Length)
                        {
                            throw new FormatException(
                                $"Expression import exceeds the {MaximumTotalExpressionCharacters} aggregate character limit.");
                        }
                        totalExpressionCharacters += expression.Length;
                        propertyNode ??= new PropertyNode(
                            item,
                            path,
                            item["ix"]?.Type == JTokenType.Integer ? item.Value<int>("ix") : -1);
                        var record = new ExpressionRecord(propertyNode, expression);
                        expressions.Add(record);
                        expressionsByPath.Add(path, record);
                    }
                }

                foreach (var child in item.Properties())
                    Discover(child.Value, path + "/" + EscapePointerSegment(child.Name));
                return;
            }

            if (token is not JArray array)
                return;
            for (var i = 0; i < array.Count; i++)
                Discover(array[i], path + "/" + i.ToString(CultureInfo.InvariantCulture));
        }

        private void Analyze(ExpressionRecord record)
        {
            if (!TrySampleProperty(record.Property, metadata.InFrame, out var fallback, out var fallbackError))
            {
                record.Fallback = record.Property["k"]?.DeepClone();
                Bind(record, LottieExpressionDiagnosticCode.MissingFallback, fallbackError, null);
                return;
            }
            record.Fallback = fallback;

            Script script;
            try
            {
                script = new Parser().ParseScript(record.Expression, record.Path, true);
            }
            catch (ParseErrorException exception)
            {
                Bind(
                    record,
                    LottieExpressionDiagnosticCode.UnsupportedSyntax,
                    $"Expression syntax error at line {exception.LineNumber.ToString(CultureInfo.InvariantCulture)}, " +
                    $"column {exception.Column.ToString(CultureInfo.InvariantCulture)}: {exception.Description}",
                    null);
                return;
            }

            var declaredNames = new HashSet<string>(StringComparer.Ordinal);
            var expressionNodeCount = 0;
            foreach (var node in script.DescendantNodesAndSelf())
            {
                expressionNodeCount++;
                if (expressionNodeCount > MaximumExpressionNodes ||
                    totalExpressionNodes >= MaximumTotalExpressionNodes)
                {
                    throw new FormatException(
                        $"Expression at '{record.Path}' exceeds the {MaximumExpressionNodes} node or " +
                        $"{MaximumTotalExpressionNodes} aggregate node limit.");
                }
                totalExpressionNodes++;
                if (node is not VariableDeclarator declarator)
                    continue;
                if (declarator.Id is not Identifier identifier)
                {
                    Bind(
                        record,
                        LottieExpressionDiagnosticCode.UnsupportedSyntax,
                        "Destructuring declarations are outside the deterministic expression subset.",
                        null);
                    return;
                }
                if (AllowedGlobals.Contains(identifier.Name) || identifier.Name.StartsWith("__", StringComparison.Ordinal))
                {
                    Bind(
                        record,
                        LottieExpressionDiagnosticCode.UnsupportedSyntax,
                        $"Local declaration '{identifier.Name}' shadows a baker-owned value.",
                        null);
                    return;
                }
                declaredNames.Add(identifier.Name);
            }

            if (!TryRewriteAePropertyReferences(
                    record,
                    script,
                    declaredNames,
                    out string evaluationExpression))
            {
                return;
            }
            record.EvaluationExpression = evaluationExpression;
            if (!string.Equals(evaluationExpression, record.Expression, StringComparison.Ordinal))
            {
                try
                {
                    script = new Parser().ParseScript(evaluationExpression, record.Path, true);
                }
                catch (ParseErrorException exception)
                {
                    Bind(
                        record,
                        LottieExpressionDiagnosticCode.UnsupportedSyntax,
                        $"Resolved expression syntax error at line {exception.LineNumber.ToString(CultureInfo.InvariantCulture)}, " +
                        $"column {exception.Column.ToString(CultureInfo.InvariantCulture)}: {exception.Description}",
                        null);
                    return;
                }
            }

            ValidateNode(record, script, null, declaredNames);
            if (record.State == ExpressionState.Pending &&
                !TryReadNumericToken(fallback, out _, out _))
            {
                Bind(
                    record,
                    LottieExpressionDiagnosticCode.OutputTypeMismatch,
                    "The source fallback is not a scalar or a 2-4 component numeric vector.",
                    metadata.InFrame);
            }
            if (record.State != ExpressionState.Pending)
                return;

            for (var statementIndex = 0; statementIndex < script.Body.Count; statementIndex++)
            {
                Statement statement = script.Body[statementIndex];
                // Top-level lexical bindings persist on a reused engine and throw
                // "already declared" on the second sample, so these records sample
                // on a fresh engine per frame.
                if (statement is ClassDeclaration ||
                    (statement is VariableDeclaration lexical &&
                     lexical.Kind != VariableDeclarationKind.Var))
                {
                    record.RequiresIsolatedEngine = true;
                    break;
                }
            }

            try
            {
                record.PreparedExpression = Engine.PrepareScript(
                    record.EvaluationExpression,
                    record.Path,
                    true);
            }
            catch (JintException exception)
            {
                Bind(
                    record,
                    LottieExpressionDiagnosticCode.UnsupportedSyntax,
                    $"Expression preparation failed: {SingleLine(exception.Message)}",
                    null);
            }
        }

        private bool TryRewriteAePropertyReferences(
            ExpressionRecord record,
            Script script,
            HashSet<string> declaredNames,
            out string rewritten)
        {
            rewritten = record.Expression;
            var candidates = new List<(int Start, int End, string Path)>();
            foreach (Node node in script.DescendantNodesAndSelf())
            {
                if (node is not MemberExpression member)
                    continue;
                if (TryResolveAeLayerProperty(
                        record,
                        member,
                        declaredNames,
                        out PropertyNode target,
                        out bool recognized,
                        out string error))
                {
                    candidates.Add((member.Start, member.End, target.Path));
                    continue;
                }
                if (!recognized)
                    continue;

                Bind(
                    record,
                    LottieExpressionDiagnosticCode.InvalidLink,
                    error,
                    null);
                return false;
            }

            if (candidates.Count == 0)
                return true;

            candidates.Sort((left, right) =>
            {
                int start = left.Start.CompareTo(right.Start);
                return start != 0 ? start : right.End.CompareTo(left.End);
            });
            var selected = new List<(int Start, int End, string Path)>();
            for (var index = 0; index < candidates.Count; index++)
            {
                var candidate = candidates[index];
                var contained = false;
                for (var selectedIndex = 0; selectedIndex < selected.Count; selectedIndex++)
                {
                    var existing = selected[selectedIndex];
                    if (candidate.Start >= existing.Start && candidate.End <= existing.End)
                    {
                        contained = true;
                        break;
                    }
                }
                if (!contained)
                    selected.Add(candidate);
            }

            selected.Sort((left, right) => right.Start.CompareTo(left.Start));
            for (var index = 0; index < selected.Count; index++)
            {
                var replacement = selected[index];
                string link = "link(" + JsonConvert.ToString(replacement.Path) + ")";
                rewritten = rewritten.Remove(
                        replacement.Start,
                        replacement.End - replacement.Start)
                    .Insert(replacement.Start, link);
            }
            return true;
        }

        private bool TryResolveAeLayerProperty(
            ExpressionRecord record,
            MemberExpression member,
            HashSet<string> declaredNames,
            out PropertyNode target,
            out bool recognized,
            out string error)
        {
            target = null;
            recognized = false;
            error = string.Empty;
            if (member.Computed || member.Property is not Identifier propertyIdentifier)
                return false;

            MemberExpression propertyMember = member;
            string propertyName = propertyIdentifier.Name;
            if (propertyName == "value" && member.Object is MemberExpression valueMember &&
                !valueMember.Computed && valueMember.Property is Identifier valueProperty)
            {
                propertyMember = valueMember;
                propertyName = valueProperty.Name;
            }

            Expression layerExpression;
            if (propertyMember.Object is MemberExpression transformMember &&
                !transformMember.Computed &&
                transformMember.Property is Identifier { Name: "transform" })
            {
                layerExpression = transformMember.Object;
            }
            else if (propertyMember.Object is Identifier { Name: "transform" })
            {
                layerExpression = null;
            }
            else
            {
                return false;
            }

            if (IsShadowedLayerExpression(layerExpression, declaredNames))
                return false;

            if (!TryMapTransformProperty(propertyName, out string field, out bool separatedDimension))
                return false;
            recognized = true;

            if (!TryGetContainingLayer(
                    record.Path,
                    out string compositionPath,
                    out string currentLayerPath,
                    out JArray layers,
                    out JObject currentLayer))
            {
                error = $"Expression property '{record.Path}' is not contained in a Lottie layer.";
                return false;
            }
            if (!TryResolveLayerExpression(
                    layerExpression,
                    compositionPath,
                    currentLayerPath,
                    layers,
                    currentLayer,
                    out string layerPath,
                    out JObject layer,
                    out error))
            {
                return false;
            }

            if (layer["ks"] is not JObject transform)
            {
                error = $"Layer '{ReadLayerName(layer)}' has no transform object.";
                return false;
            }
            if (field == "r" && transform[field] == null && transform["rz"] != null)
                field = "rz";

            string propertyPath;
            JToken propertyToken;
            if (separatedDimension)
            {
                if (transform["p"] is not JObject position || position.Value<bool?>("s") != true)
                {
                    error = $"Layer '{ReadLayerName(layer)}' does not use separated position dimensions.";
                    return false;
                }
                propertyToken = position[field];
                propertyPath = layerPath + "/ks/p/" + field;
            }
            else
            {
                propertyToken = transform[field];
                propertyPath = layerPath + "/ks/" + field;
                if (field == "p" && propertyToken is JObject position && position.Value<bool?>("s") == true)
                {
                    error = $"Layer '{ReadLayerName(layer)}' uses separated position dimensions; " +
                        "reference xPosition, yPosition, or zPosition explicitly.";
                    return false;
                }
            }

            if (propertyToken is not JObject ||
                !propertiesByPath.TryGetValue(propertyPath, out target))
            {
                error = $"Layer '{ReadLayerName(layer)}' has no transform property '{propertyName}'.";
                return false;
            }
            return true;
        }

        private static bool IsShadowedLayerExpression(
            Expression layerExpression,
            HashSet<string> declaredNames)
        {
            if (layerExpression == null)
                return declaredNames.Contains("transform");
            if (layerExpression is Identifier identifier)
                return declaredNames.Contains(identifier.Name);
            return layerExpression is CallExpression call &&
                call.Callee is MemberExpression callee &&
                callee.Object is Identifier callTarget &&
                declaredNames.Contains(callTarget.Name);
        }

        private bool TryGetContainingLayer(
            string propertyPath,
            out string compositionPath,
            out string layerPath,
            out JArray layers,
            out JObject layer)
        {
            compositionPath = string.Empty;
            layerPath = string.Empty;
            layers = null;
            layer = null;
            int layersMarker = propertyPath.LastIndexOf("/layers/", StringComparison.Ordinal);
            if (layersMarker < 0)
                return false;
            int slotStart = layersMarker + "/layers/".Length;
            int slotEnd = propertyPath.IndexOf('/', slotStart);
            if (slotEnd < 0 ||
                !int.TryParse(
                    propertyPath.Substring(slotStart, slotEnd - slotStart),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out int slot))
            {
                return false;
            }

            compositionPath = propertyPath.Substring(0, layersMarker);
            layerPath = propertyPath.Substring(0, slotEnd);
            if (!TryResolvePointer(compositionPath, out JToken compositionToken) ||
                compositionToken is not JObject compositionObject ||
                compositionObject["layers"] is not JArray compositionLayers ||
                (uint)slot >= (uint)compositionLayers.Count ||
                compositionLayers[slot] is not JObject compositionLayer)
            {
                return false;
            }
            layers = compositionLayers;
            layer = compositionLayer;
            return true;
        }

        private bool TryResolveLayerExpression(
            Expression expression,
            string compositionPath,
            string currentLayerPath,
            JArray layers,
            JObject currentLayer,
            out string layerPath,
            out JObject layer,
            out string error)
        {
            layerPath = currentLayerPath;
            layer = currentLayer;
            error = string.Empty;
            if (expression == null || expression is Identifier { Name: "thisLayer" })
                return true;

            if (expression is Identifier { Name: "parent" })
            {
                int? parentIndex = currentLayer.Value<int?>("parent");
                if (!parentIndex.HasValue)
                {
                    error = $"Layer '{ReadLayerName(currentLayer)}' has no parent layer.";
                    return false;
                }
                for (var slot = 0; slot < layers.Count; slot++)
                {
                    if (layers[slot] is JObject candidate &&
                        candidate.Value<int?>("ind") == parentIndex.Value)
                    {
                        layer = candidate;
                        layerPath = compositionPath + "/layers/" +
                            slot.ToString(CultureInfo.InvariantCulture);
                        return true;
                    }
                }
                error = $"Parent layer index {parentIndex.Value.ToString(CultureInfo.InvariantCulture)} was not found.";
                return false;
            }

            if (expression is not CallExpression call || call.Arguments.Count != 1 ||
                call.Callee is not MemberExpression callee || callee.Computed ||
                callee.Object is not Identifier { Name: "thisComp" } ||
                callee.Property is not Identifier { Name: "layer" })
            {
                error = "Only thisLayer, parent, transform, and thisComp.layer(<literal>) " +
                    "transform references can be baked.";
                return false;
            }

            var selectedSlot = -1;
            if (call.Arguments[0] is StringLiteral stringLiteral &&
                stringLiteral.Value is string layerName)
            {
                for (var slot = 0; slot < layers.Count; slot++)
                {
                    if (layers[slot] is JObject candidate &&
                        string.Equals(candidate.Value<string>("nm"), layerName, StringComparison.Ordinal))
                    {
                        if (selectedSlot >= 0)
                        {
                            error = $"thisComp.layer({JsonConvert.ToString(layerName)}) is ambiguous.";
                            return false;
                        }
                        selectedSlot = slot;
                    }
                }
            }
            else if (call.Arguments[0] is NumericLiteral numericLiteral &&
                IsFinite(numericLiteral.Value) &&
                numericLiteral.Value == Math.Truncate(numericLiteral.Value) &&
                numericLiteral.Value >= 1d && numericLiteral.Value <= layers.Count)
            {
                selectedSlot = (int)numericLiteral.Value - 1;
            }
            else
            {
                error = "thisComp.layer requires a unique literal layer name or a one-based literal layer slot.";
                return false;
            }

            if (selectedSlot < 0 || layers[selectedSlot] is not JObject selectedLayer)
            {
                error = "The requested thisComp.layer target was not found.";
                return false;
            }
            layer = selectedLayer;
            layerPath = compositionPath + "/layers/" +
                selectedSlot.ToString(CultureInfo.InvariantCulture);
            return true;
        }

        private bool TryResolvePointer(string pointer, out JToken token)
        {
            token = composition;
            if (pointer == "$")
                return true;
            if (!pointer.StartsWith("$/", StringComparison.Ordinal))
                return false;

            string[] segments = pointer.Substring(2).Split('/');
            for (var index = 0; index < segments.Length; index++)
            {
                string segment = segments[index].Replace("~1", "/").Replace("~0", "~");
                if (token is JObject item)
                {
                    token = item[segment];
                }
                else if (token is JArray array &&
                    int.TryParse(
                        segment,
                        NumberStyles.None,
                        CultureInfo.InvariantCulture,
                        out int slot) &&
                    (uint)slot < (uint)array.Count)
                {
                    token = array[slot];
                }
                else
                {
                    token = null;
                }
                if (token == null)
                    return false;
            }
            return true;
        }

        private static bool TryMapTransformProperty(
            string propertyName,
            out string field,
            out bool separatedDimension)
        {
            separatedDimension = false;
            field = propertyName switch
            {
                "anchorPoint" => "a",
                "position" => "p",
                "scale" => "s",
                "rotation" => "r",
                "opacity" => "o",
                "skew" => "sk",
                "skewAxis" => "sa",
                "xRotation" => "rx",
                "yRotation" => "ry",
                "orientation" => "or",
                "xPosition" => "x",
                "yPosition" => "y",
                "zPosition" => "z",
                _ => string.Empty
            };
            separatedDimension = propertyName is "xPosition" or "yPosition" or "zPosition";
            return field.Length != 0;
        }

        private static string ReadLayerName(JObject layer)
        {
            string name = layer?.Value<string>("nm");
            return string.IsNullOrEmpty(name) ? "<unnamed>" : name;
        }

        private static void ValidateNode(
            ExpressionRecord record,
            Node node,
            Node parent,
            HashSet<string> declaredNames)
        {
            if (record.State == ExpressionState.Bound)
                return;

            if (!IsAllowedNode(node))
            {
                Bind(
                    record,
                    LottieExpressionDiagnosticCode.UnsupportedSyntax,
                    $"JavaScript construct '{node.TypeText}' is outside the deterministic expression subset.",
                    null);
                return;
            }

            if (node is Identifier identifier)
                ValidateIdentifier(record, identifier, parent, declaredNames);
            else if (node is MemberExpression member)
                ValidateMember(record, member);
            else if (node is CallExpression call)
                ValidateCall(record, call);

            if (record.State == ExpressionState.Bound)
                return;
            foreach (var child in node.ChildNodes)
                ValidateNode(record, child, node, declaredNames);
        }

        private static bool IsAllowedNode(Node node)
        {
            // One BigInt operation can run unbounded inside a single statement, where
            // Jint never checks its statement or time limits.
            if (node is BigIntLiteral or RegExpLiteral)
                return false;
            return node is Script or ExpressionStatement or EmptyStatement or
                VariableDeclaration or VariableDeclarator or Identifier or Literal or
                ArrayExpression or UnaryExpression or BinaryExpression or ConditionalExpression or
                ParenthesizedExpression or SequenceExpression or CallExpression or MemberExpression;
        }

        private static void ValidateIdentifier(
            ExpressionRecord record,
            Identifier identifier,
            Node parent,
            HashSet<string> declaredNames)
        {
            if (parent is VariableDeclarator declarator && ReferenceEquals(declarator.Id, identifier))
                return;
            if (parent is MemberExpression member &&
                !member.Computed &&
                ReferenceEquals(member.Property, identifier))
            {
                return;
            }
            if (declaredNames.Contains(identifier.Name) || AllowedGlobals.Contains(identifier.Name))
                return;

            if (UnsupportedGlobals.Contains(identifier.Name))
            {
                Bind(
                    record,
                    LottieExpressionDiagnosticCode.UnsupportedReference,
                    $"Reference '{identifier.Name}' is nondeterministic or unavailable during safe import baking.",
                    null);
                return;
            }

            Bind(
                record,
                LottieExpressionDiagnosticCode.RuntimeReference,
                RuntimeGlobals.Contains(identifier.Name)
                    ? $"Reference '{identifier.Name}' requires a runtime value and was emitted as a binding."
                    : $"Unknown reference '{identifier.Name}' cannot be proven import-time pure and was emitted as a binding.",
                null);
        }

        private static void ValidateMember(ExpressionRecord record, MemberExpression member)
        {
            if (member.Object is Identifier math && math.Name == "Math")
            {
                if (member.Computed || member.Property is not Identifier mathMember)
                {
                    Bind(
                        record,
                        LottieExpressionDiagnosticCode.UnsupportedReference,
                        "Computed Math member access is outside the deterministic expression subset.",
                        null);
                    return;
                }
                if (mathMember.Name == "random" || !AllowedMathMembers.Contains(mathMember.Name))
                {
                    Bind(
                        record,
                        LottieExpressionDiagnosticCode.UnsupportedReference,
                        $"Math.{mathMember.Name} is unavailable during deterministic import baking.",
                        null);
                }
                return;
            }

            if (!member.Computed &&
                member.Object is Identifier valueIdentifier &&
                valueIdentifier.Name == "value" &&
                member.Property is Identifier lengthIdentifier &&
                lengthIdentifier.Name == "length")
            {
                return;
            }

            if (member.Computed && IsSmallNonNegativeInteger(member.Property))
            {
                if (member.Object is Identifier indexedValue && indexedValue.Name == "value")
                    return;
                if (member.Object is CallExpression call &&
                    call.Callee is Identifier callee &&
                    callee.Name == "link")
                {
                    return;
                }
            }

            Bind(
                record,
                LottieExpressionDiagnosticCode.RuntimeReference,
                "Property/member traversal requires runtime observation and was emitted as a binding.",
                null);
        }

        private static void ValidateCall(ExpressionRecord record, CallExpression call)
        {
            if (call.Callee is MemberExpression member &&
                member.Object is Identifier math &&
                math.Name == "Math")
            {
                return;
            }
            if (call.Callee is not Identifier callee)
            {
                var runtimeMember = call.Callee is MemberExpression calledMember &&
                    calledMember.Object is Identifier calledObject &&
                    RuntimeGlobals.Contains(calledObject.Name);
                Bind(
                    record,
                    runtimeMember
                        ? LottieExpressionDiagnosticCode.RuntimeReference
                        : LottieExpressionDiagnosticCode.UnsupportedReference,
                    runtimeMember
                        ? "The called member requires runtime state and was emitted as a binding."
                        : "Dynamic function calls are outside the deterministic expression subset.",
                    null);
                return;
            }

            switch (callee.Name)
            {
                case "wiggle":
                    if (call.Arguments.Count is < 2 or > 5)
                    {
                        Bind(
                            record,
                            LottieExpressionDiagnosticCode.UnsupportedReference,
                            "wiggle requires wiggle(freq, amp[, octaves[, amp_mult[, time]]]).",
                            null);
                    }
                    else if (call.Arguments.Count == 5 &&
                        call.Arguments[4] is not Identifier { Name: "time" })
                    {
                        Bind(
                            record,
                            LottieExpressionDiagnosticCode.UnsupportedReference,
                            "Import baking supports wiggle's optional sample-time argument only when it is the current time; " +
                            "sampling the source property at another time requires a runtime binding.",
                            null);
                    }
                    return;
                case "seedRandom":
                    if (call.Arguments.Count is < 1 or > 2 ||
                        call.Arguments.Count == 2 && call.Arguments[1] is not BooleanLiteral)
                    {
                        Bind(
                            record,
                            LottieExpressionDiagnosticCode.UnsupportedReference,
                            "seedRandom requires a numeric offset and an optional literal boolean timeless argument.",
                            null);
                    }
                    return;
                case "loopIn":
                case "loopOut":
                    if (!TryReadLoopArguments(call, out var mode, out var keyframeCount, out var loopError))
                    {
                        Bind(
                            record,
                            LottieExpressionDiagnosticCode.UnsupportedReference,
                            $"{callee.Name} {loopError}",
                            null);
                        return;
                    }
                    record.LoopCalls.Add((callee.Name == "loopIn", mode, keyframeCount));
                    return;
                case "link":
                    LinkReference reference = null;
                    string error = null;
                    if (call.Arguments.Count != 1 ||
                        !TryCreateLinkReference(call.Arguments[0], out reference, out error))
                    {
                        Bind(
                            record,
                            LottieExpressionDiagnosticCode.InvalidLink,
                            error ?? "link requires one literal JSON-pointer string or integer ix.",
                            null);
                        return;
                    }
                    record.Links.Add(reference);
                    return;
                default:
                    var runtimeCall = RuntimeGlobals.Contains(callee.Name);
                    Bind(
                        record,
                        runtimeCall
                            ? LottieExpressionDiagnosticCode.RuntimeReference
                            : LottieExpressionDiagnosticCode.UnsupportedReference,
                        runtimeCall
                            ? $"Function '{callee.Name}' requires runtime state and was emitted as a binding."
                            : $"Function '{callee.Name}' is unavailable during deterministic import baking.",
                        null);
                    return;
            }
        }

        private void Evaluate(ExpressionRecord record, int dependencyDepth)
        {
            if (record.State is ExpressionState.Baked or ExpressionState.Bound)
                return;
            if (dependencyDepth >= MaximumDependencyDepth)
            {
                throw new FormatException(
                    $"Expression dependency chain exceeds the {MaximumDependencyDepth} property limit.");
            }
            if (record.State == ExpressionState.Visiting)
            {
                Bind(
                    record,
                    LottieExpressionDiagnosticCode.DependencyCycle,
                    "Expression property links contain a dependency cycle.",
                    null);
                return;
            }

            record.State = ExpressionState.Visiting;
            for (var i = 0; i < record.Links.Count; i++)
            {
                var link = record.Links[i];
                if (!TryResolveLink(link, out var target, out var error))
                {
                    Bind(record, LottieExpressionDiagnosticCode.InvalidLink, error, null);
                    return;
                }
                link.Target = target;

                if (!expressionsByPath.TryGetValue(target.Path, out var dependency))
                    continue;
                Evaluate(dependency, dependencyDepth + 1);
                if (dependency.State != ExpressionState.Baked)
                {
                    if (record.State != ExpressionState.Bound)
                    {
                        Bind(
                            record,
                            dependency.FailureCode == LottieExpressionDiagnosticCode.DependencyCycle
                                ? LottieExpressionDiagnosticCode.DependencyCycle
                                : LottieExpressionDiagnosticCode.DependencyBinding,
                            $"Linked property '{target.Path}' was emitted as a binding: {dependency.FailureMessage}",
                            dependency.FailureFrame);
                    }
                    return;
                }
            }

            if (record.State == ExpressionState.Bound)
                return;
            if (!TryReadNumericToken(record.Fallback, out var expectedValues, out _))
            {
                Bind(
                    record,
                    LottieExpressionDiagnosticCode.OutputTypeMismatch,
                    "The fallback does not define a supported numeric output shape.",
                    metadata.InFrame);
                return;
            }

            ReportCancellation(
                Progress(0.3f, 0.85f, currentEvaluationIndex, Math.Max(1, expressions.Count)),
                "Starting expression sampling");
            if (frameCount > remainingBakeSamples || frameCount > remainingImporterSamples)
            {
                Bind(
                    record,
                    LottieExpressionDiagnosticCode.SampleBudgetExhausted,
                    $"Sampling this expression requires {frameCount} frame samples, exceeding the " +
                    "remaining import sampling budget; the expression was emitted as a runtime binding.",
                    null);
                return;
            }
            remainingBakeSamples -= frameCount;
            remainingImporterSamples -= frameCount;
            var samples = new JToken[frameCount];
            using var sharedEngine = record.RequiresIsolatedEngine ? null : CreateEngine();
            for (var sampleIndex = 0; sampleIndex < frameCount; sampleIndex++)
            {
                if ((sampleIndex & 7) == 0 || sampleIndex == frameCount - 1)
                {
                    ReportCancellation(
                        Progress(
                            0.3f,
                            0.85f,
                            currentEvaluationIndex + sampleIndex / (float)frameCount,
                            Math.Max(1, expressions.Count)),
                        $"Sampling expression source frame {sampleIndex + 1} of {frameCount}");
                }
                var sourceFrame = metadata.InFrame + sampleIndex;
                if (!TrySampleProperty(record.Property, sourceFrame, out var sourceValue, out var sourceError))
                {
                    Bind(record, LottieExpressionDiagnosticCode.MissingFallback, sourceError, sourceFrame);
                    return;
                }
                if (!TryReadNumericToken(sourceValue, out var sourceValues, out _ ) ||
                    sourceValues.Length != expectedValues.Length)
                {
                    Bind(
                        record,
                        LottieExpressionDiagnosticCode.OutputTypeMismatch,
                        "The source property's numeric component count changes over the bake range.",
                        sourceFrame);
                    return;
                }

                var links = new JObject();
                for (var linkIndex = 0; linkIndex < record.Links.Count; linkIndex++)
                {
                    var link = record.Links[linkIndex];
                    JToken linkedValue;
                    if (expressionsByPath.TryGetValue(link.Target.Path, out var dependency))
                        linkedValue = dependency.Samples[sampleIndex].DeepClone();
                    else if (!TrySampleProperty(link.Target.Property, sourceFrame, out linkedValue, out var linkError))
                    {
                        Bind(
                            record,
                            LottieExpressionDiagnosticCode.DependencyBinding,
                            $"Linked property '{link.Target.Path}' could not be sampled: {linkError}",
                            sourceFrame);
                        return;
                    }
                    links[link.MapKey] = NormalizeLinkedValue(linkedValue);
                }

                var loopValues = new JObject();
                foreach (var loopCall in record.LoopCalls)
                {
                    if (!TrySampleLoop(
                        record.Property,
                        sourceFrame,
                        loopCall.LoopIn,
                        loopCall.Mode,
                        loopCall.KeyframeCount,
                        out var loopValue,
                        out var loopError))
                    {
                        Bind(
                            record,
                            LottieExpressionDiagnosticCode.EvaluationFailure,
                            loopError,
                            sourceFrame);
                        return;
                    }
                    loopValues[LoopMapKey(
                        loopCall.LoopIn,
                        loopCall.Mode,
                        loopCall.KeyframeCount)] = loopValue;
                }

                JsValue evaluated;
                try
                {
                    using var isolatedEngine = record.RequiresIsolatedEngine ? CreateEngine() : null;
                    Engine engine = isolatedEngine ?? sharedEngine;
                    engine.SetValue("time", sourceFrame / metadata.FrameRate);
                    engine.SetValue("frame", sourceFrame);
                    engine.SetValue("__noiseBase", unchecked((int)StableHash(metadata.AnimationId + ":" + record.Path)));
                    engine.SetValue("__valueJson", sourceValue.ToString(Formatting.None));
                    engine.SetValue("__linksJson", links.ToString(Formatting.None));
                    engine.SetValue("__loopValuesJson", loopValues.ToString(Formatting.None));
                    var preparedPrelude = PreparedEvaluationPrelude;
                    var preparedExpression = record.PreparedExpression;
                    engine.Execute(in preparedPrelude);
                    evaluated = engine.Evaluate(in preparedExpression);
                    if (!TryConvertOutput(evaluated, expectedValues.Length, out samples[sampleIndex], out var outputError))
                    {
                        Bind(
                            record,
                            LottieExpressionDiagnosticCode.OutputTypeMismatch,
                            outputError,
                            sourceFrame);
                        return;
                    }
                }
                // Jint reports its time limit with System.TimeoutException, not a JintException.
                catch (Exception exception) when (
                    exception is JintException || exception is TimeoutException)
                {
                    Bind(
                        record,
                        LottieExpressionDiagnosticCode.EvaluationFailure,
                        $"Expression evaluation failed: {SingleLine(exception.Message)}",
                        sourceFrame);
                    return;
                }
            }

            record.Samples = samples;
            record.State = ExpressionState.Baked;
        }

        private static JToken NormalizeLinkedValue(JToken value)
        {
            if (value is JArray array && array.Count == 1 &&
                array[0]?.Type is JTokenType.Integer or JTokenType.Float)
            {
                return array[0].DeepClone();
            }
            return value;
        }

        private static Engine CreateEngine()
        {
            return new Engine(options =>
            {
                options.Strict();
                options.Culture(CultureInfo.InvariantCulture);
                options.LocalTimeZone(TimeZoneInfo.Utc);
                options.DisableStringCompilation();
                options.MaxStatements(MaximumStatements);
                options.LimitRecursion(64);
                options.MaxArraySize(MaximumArraySize);
                options.LimitMemory(MaximumEvaluationMemory);
                // A backstop only: the statement, memory, recursion, and array limits bound the
                // work deterministically. A short wall-clock limit made a cold or busy editor
                // demote valid expressions, so the same asset imported differently between runs.
                options.TimeoutInterval(TimeSpan.FromSeconds(2));
                options.Interop.Enabled = false;
                options.Interop.AllowGetType = false;
                options.Interop.AllowSystemReflection = false;
                options.Interop.AllowWrite = false;
                options.AgentCanSuspend = false;
            });
        }

        private bool TryResolveLink(LinkReference reference, out PropertyNode target, out string error)
        {
            target = null;
            if (reference.IsPath)
            {
                if (!reference.Path.StartsWith("$/", StringComparison.Ordinal) && reference.Path != "$")
                {
                    error = $"Linked path '{reference.Path}' must be an absolute '$/' JSON pointer.";
                    return false;
                }
                if (!propertiesByPath.TryGetValue(reference.Path, out target))
                {
                    error = $"Linked property path '{reference.Path}' was not found.";
                    return false;
                }
                error = null;
                return true;
            }

            if (!propertiesByIndex.TryGetValue(reference.ExpressionIndex, out var matches))
            {
                error = $"Linked ix {reference.ExpressionIndex.ToString(CultureInfo.InvariantCulture)} was not found.";
                return false;
            }
            if (matches.Count != 1)
            {
                error = $"Linked ix {reference.ExpressionIndex.ToString(CultureInfo.InvariantCulture)} is ambiguous " +
                    $"across {matches.Count.ToString(CultureInfo.InvariantCulture)} properties; use an absolute path.";
                return false;
            }
            target = matches[0];
            error = null;
            return true;
        }

        private static bool TryConvertOutput(
            JsValue value,
            int expectedComponentCount,
            out JToken token,
            out string error)
        {
            token = null;
            error = null;
            double[] values;
            var outputWasScalar = value.IsNumber();
            if (outputWasScalar)
            {
                values = new[] { value.AsNumber() };
            }
            else if (value.IsArray())
            {
                object converted = value.ToObject();
                if (converted is not object[] objects || objects.Length < 1 || objects.Length > 4)
                {
                    error = $"Expression output array converted to " +
                        $"'{converted?.GetType().FullName ?? "null"}' instead of a 2-4 component numeric vector.";
                    return false;
                }
                values = new double[objects.Length];
                for (var i = 0; i < objects.Length; i++)
                {
                    if (!TryConvertNumber(objects[i], out values[i]))
                    {
                        error = $"Expression output component {i.ToString(CultureInfo.InvariantCulture)} is not numeric.";
                        return false;
                    }
                }
            }
            else
            {
                error = $"Expression output type '{value.Type}' must be a scalar or a 2-4 component numeric vector.";
                return false;
            }

            if (values.Length != expectedComponentCount || expectedComponentCount > 1 && outputWasScalar)
            {
                error = $"Expression output has {values.Length.ToString(CultureInfo.InvariantCulture)} component(s); " +
                    $"the source property has {expectedComponentCount.ToString(CultureInfo.InvariantCulture)}.";
                return false;
            }

            for (var i = 0; i < values.Length; i++)
            {
                if (!IsFinite(values[i]))
                {
                    error = $"Expression output component {i.ToString(CultureInfo.InvariantCulture)} is not finite.";
                    return false;
                }
                values[i] = Canonicalize(values[i]);
            }

            token = values.Length == 1 ? new JValue(values[0]) : NumericArray(values);
            return true;
        }

        private static bool TrySampleProperty(
            JObject property,
            double frame,
            out JToken value,
            out string error)
        {
            value = null;
            error = null;
            if (property == null || property["k"] == null)
            {
                error = "Expression property has no 'k' fallback value.";
                return false;
            }

            var payload = property["k"];
            if (payload is not JArray keyframes ||
                keyframes.Count == 0 ||
                keyframes[0] is not JObject first ||
                first["t"] == null)
            {
                value = payload.DeepClone();
                return true;
            }

            if (!TryReadFiniteNumber(first["t"], out var firstTime) || first["s"] == null)
            {
                error = "Animated expression fallback has a malformed first keyframe.";
                return false;
            }
            if (frame <= firstTime)
            {
                value = first["s"].DeepClone();
                return true;
            }

            for (var i = 0; i < keyframes.Count - 1; i++)
            {
                if (keyframes[i] is not JObject start || keyframes[i + 1] is not JObject next ||
                    !TryReadFiniteNumber(start["t"], out var startTime) ||
                    !TryReadFiniteNumber(next["t"], out var endTime) ||
                    start["s"] == null)
                {
                    error = $"Animated expression fallback has a malformed keyframe at slot {i.ToString(CultureInfo.InvariantCulture)}.";
                    return false;
                }
                if (frame >= endTime)
                    continue;
                if (start.Value<int?>("h") == 1 || endTime <= startTime)
                {
                    value = start["s"].DeepClone();
                    return true;
                }

                var endValue = next["s"] ?? start["e"];
                if (endValue == null ||
                    !TryInterpolate(start, start["s"], endValue, (frame - startTime) / (endTime - startTime), out value))
                {
                    error = $"Animated expression fallback at slot {i.ToString(CultureInfo.InvariantCulture)} is not a supported numeric stream.";
                    return false;
                }
                return true;
            }

            if (keyframes[keyframes.Count - 1] is not JObject last)
            {
                error = "Animated expression fallback has a malformed final keyframe.";
                return false;
            }
            JToken finalValue = last["s"];
            if (finalValue == null && keyframes.Count > 1 &&
                keyframes[keyframes.Count - 2] is JObject previous)
            {
                finalValue = previous["e"];
            }
            if (finalValue == null)
            {
                error = "Animated expression fallback has a malformed final keyframe.";
                return false;
            }
            value = finalValue.DeepClone();
            return true;
        }

        private static bool TrySampleLoop(
            JObject property,
            double frame,
            bool loopIn,
            string mode,
            int keyframeCount,
            out JToken value,
            out string error)
        {
            value = null;
            error = null;
            if (property?["k"] is not JArray keyframes ||
                keyframes.Count < 2 ||
                keyframes[0] is not JObject ||
                keyframes[keyframes.Count - 1] is not JObject)
            {
                return TrySampleProperty(property, frame, out value, out error);
            }

            var segmentCount = keyframes.Count - 1;
            var selectedSegmentCount = keyframeCount <= 0
                ? segmentCount
                : Math.Min(keyframeCount, segmentCount);
            var firstIndex = loopIn ? 0 : keyframes.Count - 1 - selectedSegmentCount;
            var lastIndex = loopIn ? selectedSegmentCount : keyframes.Count - 1;
            if (keyframes[firstIndex] is not JObject first ||
                keyframes[lastIndex] is not JObject last ||
                !TryReadFiniteNumber(first["t"], out var firstTime) ||
                !TryReadFiniteNumber(last["t"], out var lastTime))
            {
                error = "Loop range contains a malformed keyframe time.";
                return false;
            }

            if (loopIn ? frame >= firstTime : frame <= lastTime)
                return TrySampleProperty(property, frame, out value, out error);

            var duration = lastTime - firstTime;
            if (duration <= 0d)
                return TrySampleProperty(property, loopIn ? firstTime : lastTime, out value, out error);

            if (mode == "continue")
            {
                const double velocityStep = 0.001d;
                var endpointFrame = loopIn ? firstTime : lastTime;
                var adjacentFrame = endpointFrame + (loopIn ? velocityStep : -velocityStep);
                if (!TrySampleProperty(property, endpointFrame, out var endpoint, out error) ||
                    !TrySampleProperty(property, adjacentFrame, out var adjacent, out error))
                {
                    return false;
                }
                var scale = (loopIn ? firstTime - frame : frame - lastTime) / velocityStep;
                if (!TryAddScaledDifference(endpoint, endpoint, adjacent, scale, out value))
                {
                    error = "Loop continue mode requires a stable scalar or numeric vector at the boundary.";
                    return false;
                }
                return true;
            }

            double mappedFrame;
            double repeats;
            if (loopIn)
            {
                var distance = firstTime - frame;
                var remainder = PositiveModulo(distance, duration);
                var iterations = Math.Floor(distance / duration);
                mappedFrame = mode == "pingpong" && iterations % 2d == 0d
                    ? firstTime + remainder
                    : lastTime - remainder;
                repeats = iterations + 1d;
            }
            else
            {
                var distance = frame - firstTime;
                var remainder = PositiveModulo(distance, duration);
                var iterations = Math.Floor(distance / duration);
                mappedFrame = mode == "pingpong" && iterations % 2d != 0d
                    ? lastTime - remainder
                    : firstTime + remainder;
                repeats = iterations;
            }

            if (!TrySampleProperty(property, mappedFrame, out var sampled, out error))
                return false;
            if (mode != "offset")
            {
                value = sampled;
                return true;
            }
            if (!TrySampleProperty(property, firstTime, out var firstValue, out error) ||
                !TrySampleProperty(property, lastTime, out var lastValue, out error))
            {
                return false;
            }
            var positive = loopIn ? firstValue : lastValue;
            var negative = loopIn ? lastValue : firstValue;
            if (!TryAddScaledDifference(sampled, positive, negative, repeats, out value))
            {
                error = "Loop offset mode requires a stable scalar or numeric vector across its range.";
                return false;
            }
            return true;
        }

        private static bool TryAddScaledDifference(
            JToken basisToken,
            JToken positiveToken,
            JToken negativeToken,
            double scale,
            out JToken result)
        {
            result = null;
            if (!TryReadNumericToken(basisToken, out var basis, out var scalar) ||
                !TryReadNumericToken(positiveToken, out var positive, out _) ||
                !TryReadNumericToken(negativeToken, out var negative, out _) ||
                basis.Length != positive.Length || basis.Length != negative.Length)
            {
                return false;
            }

            var output = new double[basis.Length];
            for (var i = 0; i < output.Length; i++)
            {
                output[i] = basis[i] + (positive[i] - negative[i]) * scale;
                if (!IsFinite(output[i]))
                    return false;
                output[i] = Canonicalize(output[i]);
            }
            result = scalar ? new JValue(output[0]) : NumericArray(output);
            return true;
        }

        private static string LoopMapKey(bool loopIn, string mode, int keyframeCount)
        {
            return (loopIn ? "in|" : "out|") + mode + "|" +
                keyframeCount.ToString(CultureInfo.InvariantCulture);
        }

        private static bool TryInterpolate(
            JObject keyframe,
            JToken startToken,
            JToken endToken,
            double progress,
            out JToken result)
        {
            result = null;
            if (!TryReadNumericToken(startToken, out var start, out var scalar) ||
                !TryReadNumericToken(endToken, out var end, out _) ||
                start.Length != end.Length)
            {
                return false;
            }

            progress = Clamp01(progress);
            var output = new double[start.Length];
            double[] spatialOut = null;
            double[] spatialIn = null;
            var hasSpatial = TryReadNumericToken(keyframe["to"], out spatialOut, out _) &&
                TryReadNumericToken(keyframe["ti"], out spatialIn, out _) &&
                spatialOut.Length == start.Length && spatialIn.Length == start.Length;
            var spatialProgress = Ease(keyframe, progress, 0);
            for (var i = 0; i < output.Length; i++)
            {
                var eased = Ease(keyframe, progress, i);
                output[i] = hasSpatial
                    ? Cubic(
                        start[i],
                        start[i] + spatialOut[i],
                        end[i] + spatialIn[i],
                        end[i],
                        spatialProgress)
                    : start[i] + (end[i] - start[i]) * eased;
                output[i] = Canonicalize(output[i]);
            }
            result = scalar ? new JValue(output[0]) : NumericArray(output);
            return true;
        }

        private static double Ease(JObject keyframe, double progress, int component)
        {
            var outX = HandleComponent(keyframe["o"]?["x"], component, 0.3333333333333333d);
            var outY = HandleComponent(keyframe["o"]?["y"], component, 0d);
            var inX = HandleComponent(keyframe["i"]?["x"], component, 0.6666666666666666d);
            var inY = HandleComponent(keyframe["i"]?["y"], component, 1d);

            var parameter = progress;
            for (var iteration = 0; iteration < 8; iteration++)
            {
                var x = Cubic(0d, outX, inX, 1d, parameter) - progress;
                var derivative = CubicDerivative(0d, outX, inX, 1d, parameter);
                if (Math.Abs(derivative) < 1e-8d)
                    break;
                var next = parameter - x / derivative;
                if (next < 0d || next > 1d)
                    break;
                parameter = next;
            }

            var low = 0d;
            var high = 1d;
            for (var iteration = 0; iteration < 20; iteration++)
            {
                var x = Cubic(0d, outX, inX, 1d, parameter);
                if (Math.Abs(x - progress) <= 1e-9d)
                    break;
                if (x < progress)
                    low = parameter;
                else
                    high = parameter;
                parameter = (low + high) * 0.5d;
            }
            return Cubic(0d, outY, inY, 1d, parameter);
        }

        private static double HandleComponent(JToken token, int component, double fallback)
        {
            if (token is JArray array)
            {
                if (array.Count == 0)
                    return fallback;
                var slot = Math.Min(component, array.Count - 1);
                return TryReadFiniteNumber(array[slot], out var value) ? value : fallback;
            }
            return TryReadFiniteNumber(token, out var scalar) ? scalar : fallback;
        }

        private static bool TryReadNumericToken(JToken token, out double[] values, out bool scalar)
        {
            values = null;
            scalar = false;
            if (token?.Type is JTokenType.Integer or JTokenType.Float)
            {
                var value = token.Value<double>();
                if (!IsFinite(value))
                    return false;
                values = new[] { value };
                scalar = true;
                return true;
            }

            if (token is not JArray array)
                return false;
            if (array.Count == 1 && array[0] is JArray nested)
                array = nested;
            if (array.Count < 1 || array.Count > 4)
                return false;

            values = new double[array.Count];
            for (var i = 0; i < array.Count; i++)
            {
                if (!TryReadFiniteNumber(array[i], out values[i]))
                {
                    values = null;
                    return false;
                }
            }
            scalar = values.Length == 1;
            return true;
        }

        private static bool TryReadFiniteNumber(JToken token, out double value)
        {
            value = 0d;
            if (token?.Type is not JTokenType.Integer and not JTokenType.Float)
                return false;
            value = token.Value<double>();
            return IsFinite(value);
        }

        private static bool TryConvertNumber(object value, out double number)
        {
            number = 0d;
            if (value is not sbyte and not byte and not short and not ushort and not int and not uint and
                not long and not ulong and not float and not double and not decimal)
            {
                return false;
            }
            try
            {
                number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                return true;
            }
            catch (Exception exception) when (exception is FormatException or InvalidCastException or OverflowException)
            {
                return false;
            }
        }

        private static bool TryCreateLinkReference(
            Expression expression,
            out LinkReference reference,
            out string error)
        {
            reference = null;
            error = null;
            if (expression is StringLiteral stringLiteral && stringLiteral.Value is string path)
            {
                reference = LinkReference.ForPath(path);
                return true;
            }
            if (expression is NumericLiteral numericLiteral &&
                numericLiteral.Value is IConvertible convertible)
            {
                var value = convertible.ToDouble(CultureInfo.InvariantCulture);
                if (IsFinite(value) && value == Math.Truncate(value) && value >= 0d && value <= int.MaxValue)
                {
                    reference = LinkReference.ForIndex((int)value);
                    return true;
                }
            }
            error = "link requires one literal absolute JSON-pointer string or non-negative integer ix.";
            return false;
        }

        private static bool TryReadLoopArguments(
            CallExpression call,
            out string mode,
            out int keyframeCount,
            out string error)
        {
            mode = "cycle";
            keyframeCount = 0;
            error = null;
            if (call.Arguments.Count > 2)
            {
                error = "accepts at most a literal mode and a literal non-negative keyframe count.";
                return false;
            }
            if (call.Arguments.Count > 0)
            {
                if (call.Arguments[0] is not StringLiteral modeLiteral ||
                    modeLiteral.Value is not string modeValue)
                {
                    error = "mode must be a literal 'cycle', 'pingpong', 'offset', or 'continue'.";
                    return false;
                }
                mode = modeValue.ToLowerInvariant();
                if (mode is not "cycle" and not "pingpong" and not "offset" and not "continue")
                {
                    error = $"mode '{modeValue}' is unsupported; expected cycle, pingpong, offset, or continue.";
                    return false;
                }
            }
            if (mode == "continue" && call.Arguments.Count == 2)
            {
                error = "continue mode does not accept a keyframe-count argument.";
                return false;
            }
            if (call.Arguments.Count < 2)
                return true;
            if (call.Arguments[1] is not NumericLiteral countLiteral)
            {
                error = "keyframe count must be a literal non-negative integer.";
                return false;
            }
            var countValue = countLiteral.Value;
            if (!IsFinite(countValue) || countValue != Math.Truncate(countValue) ||
                countValue < 0d || countValue > int.MaxValue)
            {
                error = "keyframe count must be a literal non-negative integer.";
                return false;
            }
            keyframeCount = (int)countValue;
            return true;
        }

        private static bool IsSmallNonNegativeInteger(Expression expression)
        {
            if (expression is not NumericLiteral literal)
                return false;
            var value = literal.Value;
            return IsFinite(value) && value == Math.Truncate(value) && value is >= 0d and <= 3d;
        }

        private void RewriteAsDenseKeyframes(JObject property, JToken[] samples)
        {
            var keyframes = new JArray();
            for (var i = 0; i < samples.Length; i++)
            {
                var keyframe = new JObject
                {
                    ["t"] = Canonicalize(metadata.InFrame + i),
                    ["s"] = AsLottieKeyframeValue(samples[i])
                };
                if (i + 1 < samples.Length)
                {
                    keyframe["e"] = AsLottieKeyframeValue(samples[i + 1]);
                    keyframe["o"] = LinearHandle(0.3333333d);
                    keyframe["i"] = LinearHandle(0.6666667d);
                }
                else
                {
                    keyframe["h"] = 1;
                }
                keyframes.Add(keyframe);
            }
            property["a"] = 1;
            property["k"] = keyframes;
        }

        private static JArray AsLottieKeyframeValue(JToken value)
        {
            if (value is JArray array)
                return (JArray)array.DeepClone();
            return new JArray(value.DeepClone());
        }

        private static JObject LinearHandle(double coordinate)
        {
            return new JObject
            {
                ["x"] = new JArray(coordinate),
                ["y"] = new JArray(coordinate)
            };
        }

        private static JArray NumericArray(double[] values)
        {
            var array = new JArray();
            for (var i = 0; i < values.Length; i++)
                array.Add(values[i]);
            return array;
        }

        private static void ValidateMetadata(
            in LottieExpressionCompositionMetadata metadata,
            out int frameCount)
        {
            if (string.IsNullOrWhiteSpace(metadata.AnimationId))
                throw new ArgumentException("Expression bake metadata requires a stable animation id.", nameof(metadata));
            if (!IsFinite(metadata.FrameRate) || metadata.FrameRate <= 0d)
                throw new ArgumentOutOfRangeException(nameof(metadata), "Expression bake frame rate must be finite and positive.");
            if (!IsFinite(metadata.InFrame) || !IsFinite(metadata.OutFrame) || metadata.OutFrame <= metadata.InFrame)
                throw new ArgumentOutOfRangeException(nameof(metadata), "Expression bake frame range must be finite and non-empty.");

            var count = Math.Ceiling(metadata.OutFrame - metadata.InFrame);
            if (count > MaximumFrameCount)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(metadata),
                    $"Expression bake range exceeds {MaximumFrameCount.ToString(CultureInfo.InvariantCulture)} source frames.");
            }
            frameCount = (int)count;
        }

        private static void Bind(
            ExpressionRecord record,
            LottieExpressionDiagnosticCode code,
            string message,
            double? frame)
        {
            if (record.State == ExpressionState.Bound)
                return;
            record.State = ExpressionState.Bound;
            record.FailureCode = code;
            record.FailureMessage = string.IsNullOrWhiteSpace(message)
                ? "Expression could not be baked and was emitted as a binding."
                : message;
            record.FailureFrame = frame;
        }

        private static string EscapePointerSegment(string value)
        {
            return value.Replace("~", "~0").Replace("/", "~1");
        }

        private static string SingleLine(string value)
        {
            if (string.IsNullOrEmpty(value))
                return "unknown Jint error";
            return value.Replace('\r', ' ').Replace('\n', ' ');
        }

        private static uint StableHash(string value)
        {
            const uint offset = 2166136261u;
            const uint prime = 16777619u;
            var hash = offset;
            for (var i = 0; i < value.Length; i++)
            {
                var character = value[i];
                hash ^= character & 0xffu;
                hash *= prime;
                hash ^= (uint)character >> 8;
                hash *= prime;
            }
            return hash;
        }

        private static double Canonicalize(double value)
        {
            var rounded = Math.Round(value, CanonicalDecimalPlaces, MidpointRounding.ToEven);
            return rounded == 0d ? 0d : rounded;
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static double Clamp01(double value)
        {
            if (value <= 0d)
                return 0d;
            return value >= 1d ? 1d : value;
        }

        private static double PositiveModulo(double value, double modulus)
        {
            var remainder = value % modulus;
            return remainder < 0d ? remainder + modulus : remainder;
        }

        private static double Cubic(double p0, double p1, double p2, double p3, double amount)
        {
            var inverse = 1d - amount;
            return inverse * inverse * inverse * p0 +
                3d * inverse * inverse * amount * p1 +
                3d * inverse * amount * amount * p2 +
                amount * amount * amount * p3;
        }

        private static double CubicDerivative(double p0, double p1, double p2, double p3, double amount)
        {
            var inverse = 1d - amount;
            return 3d * inverse * inverse * (p1 - p0) +
                6d * inverse * amount * (p2 - p1) +
                3d * amount * amount * (p3 - p2);
        }

        private enum ExpressionState
        {
            Pending,
            Visiting,
            Baked,
            Bound
        }

        private sealed class PropertyNode
        {
            internal JObject Property { get; }
            internal string Path { get; }
            internal int ExpressionIndex { get; }

            internal PropertyNode(JObject property, string path, int expressionIndex)
            {
                Property = property;
                Path = path;
                ExpressionIndex = expressionIndex;
            }
        }

        private sealed class ExpressionRecord
        {
            internal JObject Property => PropertyNode.Property;
            internal string Path => PropertyNode.Path;
            internal int ExpressionIndex => PropertyNode.ExpressionIndex;
            internal PropertyNode PropertyNode { get; }
            internal string Expression { get; }
            internal string EvaluationExpression { get; set; }
            internal List<LinkReference> Links { get; } = new List<LinkReference>();
            internal HashSet<(bool LoopIn, string Mode, int KeyframeCount)> LoopCalls { get; } =
                new HashSet<(bool LoopIn, string Mode, int KeyframeCount)>();
            internal ExpressionState State { get; set; }
            internal JToken Fallback { get; set; }
            internal JToken[] Samples { get; set; }
            internal LottieExpressionDiagnosticCode FailureCode { get; set; }
            internal string FailureMessage { get; set; }
            internal double? FailureFrame { get; set; }
            internal Prepared<Script> PreparedExpression { get; set; }
            internal bool RequiresIsolatedEngine { get; set; }

            internal ExpressionRecord(PropertyNode propertyNode, string expression)
            {
                PropertyNode = propertyNode;
                Expression = expression;
                EvaluationExpression = expression;
                State = ExpressionState.Pending;
                FailureCode = LottieExpressionDiagnosticCode.EvaluationFailure;
                FailureMessage = string.Empty;
            }
        }

        private sealed class LinkReference
        {
            internal bool IsPath { get; }
            internal string Path { get; }
            internal int ExpressionIndex { get; }
            internal string MapKey => IsPath
                ? "p:" + Path
                : "i:" + ExpressionIndex.ToString(CultureInfo.InvariantCulture);
            internal PropertyNode Target { get; set; }

            private LinkReference(bool isPath, string path, int expressionIndex)
            {
                IsPath = isPath;
                Path = path;
                ExpressionIndex = expressionIndex;
            }

            internal static LinkReference ForPath(string path)
            {
                return new LinkReference(true, path, -1);
            }

            internal static LinkReference ForIndex(int expressionIndex)
            {
                return new LinkReference(false, string.Empty, expressionIndex);
            }
        }
    }
}
