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
        MissingFallback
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
        private const int MaximumStatements = 10000;
        private const uint MaximumArraySize = 1024;
        private const long MaximumEvaluationMemory = 16L * 1024L * 1024L;
        private const int CanonicalDecimalPlaces = 7;

        // This checkpoint intentionally exposes a custom deterministic import form,
        // wiggle(seed[, amplitude]). It is a coherent seeded approximation, not a claim
        // of numeric parity with After Effects' wiggle(freq, amp, ...) implementation.
        private const string EvaluationPrelude = @"
'use strict';
var value = JSON.parse(__valueJson);
var __links = JSON.parse(__linksJson);
var __loopInValue = JSON.parse(__loopInJson);
var __loopOutValue = JSON.parse(__loopOutJson);
function link(key) {
    var id = typeof key === 'number'
        ? 'i:' + String(Math.trunc(key))
        : 'p:' + String(key);
    if (!Object.prototype.hasOwnProperty.call(__links, id))
        throw new Error('Expression link was not resolved by the baker.');
    return __links[id];
}
function loopIn(mode) { return __loopInValue; }
function loopOut(mode) { return __loopOutValue; }
function __mix32(value) {
    value = Math.imul(value ^ (value >>> 16), 0x45d9f3b);
    value = Math.imul(value ^ (value >>> 16), 0x45d9f3b);
    return (value ^ (value >>> 16)) >>> 0;
}
function __latticeNoise(seed, channel, lattice) {
    var mixed = (__noiseBase ^ (seed | 0) ^ Math.imul(channel + 1, 0x9e3779b1) ^
        Math.imul(lattice | 0, 0x85ebca6b)) | 0;
    return __mix32(mixed) / 2147483647.5 - 1.0;
}
function __smoothNoise(seed, channel) {
    var position = frame / 6.0;
    var left = Math.floor(position);
    var amount = position - left;
    amount = amount * amount * (3.0 - 2.0 * amount);
    var a = __latticeNoise(seed, channel, left);
    var b = __latticeNoise(seed, channel, left + 1);
    return a + (b - a) * amount;
}
function wiggle(seed, amplitude) {
    if (typeof seed !== 'number' || !Number.isFinite(seed))
        throw new TypeError('wiggle seed must be a finite number.');
    if (amplitude === undefined)
        amplitude = 1.0;
    if (typeof amplitude !== 'number' || !Number.isFinite(amplitude))
        throw new TypeError('wiggle amplitude must be a finite number.');
    if (typeof value === 'number')
        return value + __smoothNoise(seed, 0) * amplitude;
    if (Array.isArray(value)) {
        var result = new Array(value.length);
        for (var i = 0; i < value.length; i++) {
            if (typeof value[i] !== 'number')
                throw new TypeError('wiggle only supports numeric values.');
            result[i] = value[i] + __smoothNoise(seed, i) * amplitude;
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
            "time", "frame", "value", "Math", "wiggle", "loopIn", "loopOut", "link",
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
            "Date", "performance", "Intl", "Temporal", "random", "seedRandom", "eval",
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
        private readonly List<ExpressionRecord> expressions = new List<ExpressionRecord>();
        private readonly Dictionary<string, PropertyNode> propertiesByPath =
            new Dictionary<string, PropertyNode>(StringComparer.Ordinal);
        private readonly Dictionary<int, List<PropertyNode>> propertiesByIndex =
            new Dictionary<int, List<PropertyNode>>();
        private readonly Dictionary<string, ExpressionRecord> expressionsByPath =
            new Dictionary<string, ExpressionRecord>(StringComparer.Ordinal);

        private LottieExpressionBaker(
            JObject composition,
            in LottieExpressionCompositionMetadata metadata,
            int frameCount)
        {
            this.composition = composition;
            this.metadata = metadata;
            this.frameCount = frameCount;
        }

        internal static LottieExpressionBakeResult Bake(
            JObject source,
            in LottieExpressionCompositionMetadata metadata)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));
            ValidateMetadata(metadata, out var frameCount);

            var ownedComposition = (JObject)source.DeepClone();
            var baker = new LottieExpressionBaker(ownedComposition, metadata, frameCount);
            return baker.BakeExpressions();
        }

        private LottieExpressionBakeResult BakeExpressions()
        {
            Discover(composition, "$");
            for (var i = 0; i < expressions.Count; i++)
                Analyze(expressions[i]);
            for (var i = 0; i < expressions.Count; i++)
                Evaluate(expressions[i]);

            var bindings = new List<LottieExpressionBinding>();
            var diagnostics = new List<LottieExpressionDiagnostic>();
            var bakedCount = 0;

            for (var i = 0; i < expressions.Count; i++)
            {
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

            return new LottieExpressionBakeResult(
                composition,
                bakedCount,
                bindings.ToArray(),
                diagnostics.ToArray());
        }

        private void Discover(JToken token, string path)
        {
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
            foreach (var node in script.DescendantNodesAndSelf())
            {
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

            try
            {
                record.PreparedExpression = Engine.PrepareScript(
                    record.Expression,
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
                    if (call.Arguments.Count is < 1 or > 2)
                    {
                        Bind(
                            record,
                            LottieExpressionDiagnosticCode.UnsupportedReference,
                            "Import-time wiggle uses the explicit deterministic form wiggle(seed[, amplitude]).",
                            null);
                    }
                    return;
                case "loopIn":
                case "loopOut":
                    if (call.Arguments.Count > 1 ||
                        call.Arguments.Count == 1 && !IsCycleLiteral(call.Arguments[0]))
                    {
                        Bind(
                            record,
                            LottieExpressionDiagnosticCode.UnsupportedReference,
                            $"{callee.Name} supports only cycle mode at this checkpoint.",
                            null);
                    }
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

        private void Evaluate(ExpressionRecord record)
        {
            if (record.State is ExpressionState.Baked or ExpressionState.Bound)
                return;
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
                Evaluate(dependency);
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

            var samples = new JToken[frameCount];
            for (var sampleIndex = 0; sampleIndex < frameCount; sampleIndex++)
            {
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
                    links[link.MapKey] = linkedValue;
                }

                var sampledLoopIn = TrySampleLoop(
                    record.Property,
                    sourceFrame,
                    true,
                    out var loopIn,
                    out var loopInError);
                var sampledLoopOut = TrySampleLoop(
                    record.Property,
                    sourceFrame,
                    false,
                    out var loopOut,
                    out var loopOutError);
                if (!sampledLoopIn || !sampledLoopOut)
                {
                    Bind(
                        record,
                        LottieExpressionDiagnosticCode.EvaluationFailure,
                        loopInError ?? loopOutError,
                        sourceFrame);
                    return;
                }

                JsValue evaluated;
                try
                {
                    using var engine = CreateEngine();
                    engine.SetValue("time", sourceFrame / metadata.FrameRate);
                    engine.SetValue("frame", sourceFrame);
                    engine.SetValue("__noiseBase", unchecked((int)StableHash(metadata.AnimationId + ":" + record.Path)));
                    engine.SetValue("__valueJson", sourceValue.ToString(Formatting.None));
                    engine.SetValue("__linksJson", links.ToString(Formatting.None));
                    engine.SetValue("__loopInJson", loopIn.ToString(Formatting.None));
                    engine.SetValue("__loopOutJson", loopOut.ToString(Formatting.None));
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
                catch (JintException exception)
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
                options.TimeoutInterval(TimeSpan.FromMilliseconds(100));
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
                if (value.ToObject() is not object[] objects || objects.Length < 1 || objects.Length > 4)
                {
                    error = "Expression output must be a scalar or a 2-4 component numeric vector.";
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
                error = "Expression output must be a scalar or a 2-4 component numeric vector.";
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
            out JToken value,
            out string error)
        {
            var mappedFrame = frame;
            if (property?["k"] is JArray keyframes &&
                keyframes.Count > 1 &&
                keyframes[0] is JObject first &&
                keyframes[keyframes.Count - 1] is JObject last &&
                TryReadFiniteNumber(first["t"], out var firstTime) &&
                TryReadFiniteNumber(last["t"], out var lastTime) &&
                lastTime > firstTime)
            {
                if (loopIn && frame < firstTime || !loopIn && frame > lastTime)
                    mappedFrame = firstTime + PositiveModulo(frame - firstTime, lastTime - firstTime);
            }
            return TrySampleProperty(property, mappedFrame, out value, out error);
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

        private static bool IsCycleLiteral(Expression expression)
        {
            return expression is StringLiteral literal &&
                string.Equals(literal.Value as string, "cycle", StringComparison.Ordinal);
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
            internal List<LinkReference> Links { get; } = new List<LinkReference>();
            internal ExpressionState State { get; set; }
            internal JToken Fallback { get; set; }
            internal JToken[] Samples { get; set; }
            internal LottieExpressionDiagnosticCode FailureCode { get; set; }
            internal string FailureMessage { get; set; }
            internal double? FailureFrame { get; set; }
            internal Prepared<Script> PreparedExpression { get; set; }

            internal ExpressionRecord(PropertyNode propertyNode, string expression)
            {
                PropertyNode = propertyNode;
                Expression = expression;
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
