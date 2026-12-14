using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BabyCheese.Lottie.Editor
{
    internal enum LottieJsonLayerKind
    {
        Unknown = -1,
        Precomposition = 0,
        Solid = 1,
        Image = 2,
        Null = 3,
        Shape = 4,
        Text = 5
    }

    internal enum LottieJsonShapeKind
    {
        Unknown,
        Group,
        Rectangle,
        Ellipse,
        Polystar,
        Path,
        Fill,
        Stroke,
        GradientFill,
        GradientStroke,
        Transform,
        TrimPath,
        MergePath,
        Repeater
    }

    internal enum LottieJsonPropertyKind
    {
        Scalar,
        Vector,
        Shape,
        Keyframed,
        SeparatedDimensions,
        Expression
    }

    internal sealed class LottieJsonComposition
    {
        [JsonProperty("v", Required = Required.Always)]
        internal string Version { get; private set; }

        [JsonProperty("nm")]
        internal string Name { get; private set; }

        [JsonProperty("fr", Required = Required.Always)]
        internal double FrameRate { get; private set; }

        [JsonProperty("ip", Required = Required.Always)]
        internal double InFrame { get; private set; }

        [JsonProperty("op", Required = Required.Always)]
        internal double OutFrame { get; private set; }

        [JsonProperty("w", Required = Required.Always)]
        internal int Width { get; private set; }

        [JsonProperty("h", Required = Required.Always)]
        internal int Height { get; private set; }

        [JsonProperty("layers", Required = Required.Always)]
        internal LottieJsonLayer[] Layers { get; private set; }

        [JsonProperty("assets")]
        internal LottieJsonAsset[] Assets { get; private set; }

        [JsonProperty("markers")]
        internal LottieJsonMarker[] Markers { get; private set; }

        private LottieJsonComposition()
        {
            Version = string.Empty;
            Name = string.Empty;
            Layers = Array.Empty<LottieJsonLayer>();
            Assets = Array.Empty<LottieJsonAsset>();
            Markers = Array.Empty<LottieJsonMarker>();
        }

        internal static LottieJsonComposition Parse(JObject root)
        {
            if (root == null)
                throw new ArgumentNullException(nameof(root));

            var serializer = new JsonSerializer
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Double,
                MissingMemberHandling = MissingMemberHandling.Ignore
            };
            serializer.Converters.Add(new LottieJsonLayerConverter());
            serializer.Converters.Add(new LottieJsonShapeConverter());
            serializer.Converters.Add(new LottieJsonPropertyConverter());

            LottieJsonComposition composition;
            using (JsonReader reader = root.CreateReader())
                composition = serializer.Deserialize<LottieJsonComposition>(reader);
            if (composition == null)
                throw new FormatException("Lottie composition JSON did not produce an object model.");

            composition.Layers ??= Array.Empty<LottieJsonLayer>();
            composition.Assets ??= Array.Empty<LottieJsonAsset>();
            composition.Markers ??= Array.Empty<LottieJsonMarker>();
            composition.Name ??= string.Empty;
            for (var assetIndex = 0; assetIndex < composition.Assets.Length; assetIndex++)
                composition.Assets[assetIndex]?.Normalize();
            composition.Validate();
            return composition;
        }

        private void Validate()
        {
            if (string.IsNullOrWhiteSpace(Version))
                throw new FormatException("Lottie composition field 'v' must be a non-empty string.");
            if (!IsFinite(FrameRate) || FrameRate <= 0d)
                throw new FormatException("Lottie composition field 'fr' must be finite and greater than zero.");
            if (!IsFinite(InFrame) || !IsFinite(OutFrame) || OutFrame <= InFrame)
            {
                throw new FormatException(
                    "Lottie composition fields 'ip' and 'op' must be finite and describe a positive frame range.");
            }
            if (Width <= 0 || Height <= 0)
                throw new FormatException("Lottie composition fields 'w' and 'h' must be positive integers.");
            if (FrameRate > float.MaxValue ||
                Math.Abs(InFrame) > float.MaxValue ||
                Math.Abs(OutFrame) > float.MaxValue)
            {
                throw new FormatException("Lottie timing metadata exceeds the supported 32-bit runtime range.");
            }
            for (var markerIndex = 0; markerIndex < Markers.Length; markerIndex++)
            {
                LottieJsonMarker marker = Markers[markerIndex];
                if (marker == null)
                    throw new FormatException($"Lottie marker at index {markerIndex} must be an object.");
                if (marker.TimeFrame.HasValue && !IsFinite(marker.TimeFrame.Value) ||
                    marker.DurationFrames.HasValue &&
                    (!IsFinite(marker.DurationFrames.Value) || marker.DurationFrames.Value < 0d))
                {
                    throw new FormatException($"Lottie marker at index {markerIndex} has invalid timing metadata.");
                }
            }
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }

    internal sealed class LottieJsonAsset
    {
        [JsonProperty("id")]
        internal string Id { get; private set; }

        [JsonProperty("w")]
        internal int Width { get; private set; }

        [JsonProperty("h")]
        internal int Height { get; private set; }

        [JsonProperty("u")]
        internal string ImageFolder { get; private set; }

        [JsonProperty("p")]
        internal string ImagePath { get; private set; }

        [JsonProperty("layers")]
        internal LottieJsonLayer[] Layers { get; private set; }

        private LottieJsonAsset()
        {
            Id = string.Empty;
            ImageFolder = string.Empty;
            ImagePath = string.Empty;
            Layers = Array.Empty<LottieJsonLayer>();
        }

        internal void Normalize()
        {
            Id ??= string.Empty;
            ImageFolder ??= string.Empty;
            ImagePath ??= string.Empty;
            Layers ??= Array.Empty<LottieJsonLayer>();
        }
    }

    internal sealed class LottieJsonMarker
    {
        [JsonProperty("cm")]
        internal string Name { get; private set; }

        [JsonProperty("tm")]
        internal double? TimeFrame { get; private set; }

        [JsonProperty("dr")]
        internal double? DurationFrames { get; private set; }

        private LottieJsonMarker() { }
    }

    [JsonConverter(typeof(LottieJsonLayerConverter))]
    internal sealed class LottieJsonLayer
    {
        internal int TypeCode { get; }
        internal LottieJsonLayerKind Kind { get; }
        internal int Index { get; }
        internal string Name { get; }
        internal string ReferenceId { get; }
        internal int? ParentIndex { get; }
        internal double InFrame { get; }
        internal double OutFrame { get; }
        internal double StartFrame { get; }
        internal double Stretch { get; }
        internal int BlendMode { get; }
        internal int MatteType { get; }
        internal int MatteSource { get; }
        internal LottieJsonTransform Transform { get; }
        internal LottieJsonShape[] Shapes { get; }
        internal LottieJsonMask[] Masks { get; }
        internal LottieJsonProperty TextDocument { get; }
        internal JObject Raw { get; }

        internal LottieJsonLayer(
            JObject raw,
            int typeCode,
            LottieJsonTransform transform,
            LottieJsonShape[] shapes,
            LottieJsonMask[] masks,
            LottieJsonProperty textDocument)
        {
            Raw = raw;
            TypeCode = typeCode;
            Kind = LottieJsonLayerConverter.MapKind(typeCode);
            Index = LottieJsonRead.OptionalExactInt(raw, "ind", 0);
            Name = raw.Value<string>("nm") ?? string.Empty;
            ReferenceId = raw.Value<string>("refId") ?? string.Empty;
            ParentIndex = LottieJsonRead.OptionalNullableExactInt(raw, "parent");
            InFrame = LottieJsonRead.OptionalFiniteNumber(raw, "ip", 0d);
            OutFrame = LottieJsonRead.OptionalFiniteNumber(raw, "op", 0d);
            StartFrame = LottieJsonRead.OptionalFiniteNumber(raw, "st", 0d);
            Stretch = LottieJsonRead.OptionalFiniteNumber(raw, "sr", 1d);
            BlendMode = LottieJsonRead.OptionalExactInt(raw, "bm", 0);
            MatteType = LottieJsonRead.OptionalExactInt(raw, "tt", 0);
            MatteSource = LottieJsonRead.OptionalExactInt(raw, "td", 0);
            Transform = transform;
            Shapes = shapes ?? Array.Empty<LottieJsonShape>();
            Masks = masks ?? Array.Empty<LottieJsonMask>();
            TextDocument = textDocument;
        }
    }

    internal sealed class LottieJsonTransform
    {
        internal IReadOnlyDictionary<string, LottieJsonProperty> Properties { get; }
        internal JObject Raw { get; }

        internal LottieJsonTransform(
            JObject raw,
            IReadOnlyDictionary<string, LottieJsonProperty> properties)
        {
            Raw = raw;
            Properties = properties;
        }
    }

    internal sealed class LottieJsonMask
    {
        internal string Name { get; }
        internal string Mode { get; }
        internal bool Inverted { get; }
        internal LottieJsonProperty Path { get; }
        internal LottieJsonProperty Opacity { get; }
        internal LottieJsonProperty Expansion { get; }
        internal JObject Raw { get; }

        internal LottieJsonMask(
            JObject raw,
            LottieJsonProperty path,
            LottieJsonProperty opacity,
            LottieJsonProperty expansion)
        {
            Raw = raw;
            Name = raw.Value<string>("nm") ?? string.Empty;
            Mode = raw.Value<string>("mode") ?? string.Empty;
            Inverted = raw.Value<bool?>("inv") ?? false;
            Path = path;
            Opacity = opacity;
            Expansion = expansion;
        }
    }

    [JsonConverter(typeof(LottieJsonShapeConverter))]
    internal sealed class LottieJsonShape
    {
        internal string TypeCode { get; }
        internal LottieJsonShapeKind Kind { get; }
        internal string Name { get; }
        internal bool Hidden { get; }
        internal LottieJsonShape[] Children { get; }
        internal IReadOnlyDictionary<string, LottieJsonProperty> Properties { get; }
        internal JObject Raw { get; }

        internal LottieJsonShape(
            JObject raw,
            string typeCode,
            LottieJsonShape[] children,
            IReadOnlyDictionary<string, LottieJsonProperty> properties)
        {
            Raw = raw;
            TypeCode = typeCode;
            Kind = LottieJsonShapeConverter.MapKind(typeCode);
            Name = raw.Value<string>("nm") ?? string.Empty;
            Hidden = raw.Value<bool?>("hd") ?? false;
            Children = children ?? Array.Empty<LottieJsonShape>();
            Properties = properties;
        }
    }

    [JsonConverter(typeof(LottieJsonPropertyConverter))]
    internal sealed class LottieJsonProperty
    {
        internal LottieJsonPropertyKind Kind { get; }
        internal bool IsAnimated { get; }
        internal JToken Raw { get; }

        internal LottieJsonProperty(
            LottieJsonPropertyKind kind,
            bool isAnimated,
            JToken raw)
        {
            Kind = kind;
            IsAnimated = isAnimated;
            Raw = raw;
        }
    }

    internal sealed class LottieJsonLayerConverter : JsonConverter
    {
        public override bool CanWrite => true;

        public override bool CanConvert(Type objectType)
        {
            return objectType == typeof(LottieJsonLayer);
        }

        public override object ReadJson(
            JsonReader reader,
            Type objectType,
            object existingValue,
            JsonSerializer serializer)
        {
            if (JToken.Load(reader) is not JObject raw)
                throw new FormatException($"Lottie layer at '{reader.Path}' must be an object.");
            int typeCode = LottieJsonRead.RequiredExactInt(raw, "ty", "layer");
            LottieJsonTransform transform = ReadTransform(raw["ks"], serializer);
            LottieJsonShape[] shapes = ReadShapes(raw["shapes"], serializer, "shapes");
            LottieJsonMask[] masks = ReadMasks(raw["masksProperties"], serializer);
            LottieJsonProperty textDocument = ReadTextDocument(raw, serializer);
            return new LottieJsonLayer(raw, typeCode, transform, shapes, masks, textDocument);
        }

        public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
        {
            ((LottieJsonLayer)value).Raw.WriteTo(writer);
        }

        internal static LottieJsonLayerKind MapKind(int typeCode)
        {
            return typeCode switch
            {
                0 => LottieJsonLayerKind.Precomposition,
                1 => LottieJsonLayerKind.Solid,
                2 => LottieJsonLayerKind.Image,
                3 => LottieJsonLayerKind.Null,
                4 => LottieJsonLayerKind.Shape,
                5 => LottieJsonLayerKind.Text,
                _ => LottieJsonLayerKind.Unknown
            };
        }

        private static LottieJsonTransform ReadTransform(JToken token, JsonSerializer serializer)
        {
            if (token == null || token.Type == JTokenType.Null)
                return null;
            if (token is not JObject raw)
                throw new FormatException($"Layer transform at '{token.Path}' must be an object.");
            return new LottieJsonTransform(raw, ReadProperties(raw, serializer));
        }

        private static LottieJsonMask[] ReadMasks(JToken token, JsonSerializer serializer)
        {
            if (token == null || token.Type == JTokenType.Null)
                return Array.Empty<LottieJsonMask>();
            if (token is not JArray masks)
                throw new FormatException($"Layer masks at '{token.Path}' must be an array.");
            var result = new LottieJsonMask[masks.Count];
            for (var index = 0; index < masks.Count; index++)
            {
                if (masks[index] is not JObject raw)
                    throw new FormatException($"Mask at '{masks[index].Path}' must be an object.");
                result[index] = new LottieJsonMask(
                    raw,
                    ReadProperty(raw["pt"], serializer),
                    ReadProperty(raw["o"], serializer),
                    ReadProperty(raw["x"], serializer));
            }
            return result;
        }

        private static LottieJsonProperty ReadTextDocument(
            JObject layer,
            JsonSerializer serializer)
        {
            JToken token = layer["t"]?["d"];
            return token is JObject document ? ReadProperty(document, serializer) : null;
        }

        internal static Dictionary<string, LottieJsonProperty> ReadProperties(
            JObject owner,
            JsonSerializer serializer)
        {
            var result = new Dictionary<string, LottieJsonProperty>(StringComparer.Ordinal);
            foreach (JProperty field in owner.Properties())
            {
                if (!LottieJsonRead.IsPropertyField(field.Name, field.Value))
                    continue;
                result.Add(field.Name, ReadProperty(field.Value, serializer));
            }
            return result;
        }

        internal static T[] ReadArray<T>(
            JToken token,
            JsonSerializer serializer,
            string fieldName)
            where T : class
        {
            if (token == null || token.Type == JTokenType.Null)
                return Array.Empty<T>();
            if (token is not JArray array)
                throw new FormatException($"Lottie field '{fieldName}' at '{token.Path}' must be an array.");
            var result = new T[array.Count];
            for (var index = 0; index < array.Count; index++)
            {
                using JsonReader itemReader = array[index].CreateReader();
                result[index] = serializer.Deserialize<T>(itemReader);
                if (result[index] == null)
                    throw new FormatException($"Lottie field '{fieldName}[{index}]' did not deserialize.");
            }
            return result;
        }

        internal static LottieJsonShape[] ReadShapes(
            JToken token,
            JsonSerializer serializer,
            string fieldName)
        {
            if (token == null || token.Type == JTokenType.Null)
                return Array.Empty<LottieJsonShape>();
            if (token is not JArray array)
            {
                throw new FormatException(
                    $"Lottie field '{fieldName}' at '{token.Path}' must be an array.");
            }

            var result = new List<LottieJsonShape>(array.Count);
            for (var index = 0; index < array.Count; index++)
            {
                if (array[index] is not JObject shape ||
                    shape["ty"]?.Type != JTokenType.String ||
                    string.IsNullOrWhiteSpace(shape.Value<string>("ty")))
                {
                    // The legacy capability and mesh passes own precise skip diagnostics for
                    // malformed shape entries. Keep the typed metadata parse usable so those
                    // established diagnostics are not replaced by a generic invalid import.
                    continue;
                }

                using JsonReader itemReader = shape.CreateReader();
                LottieJsonShape parsed = serializer.Deserialize<LottieJsonShape>(itemReader);
                if (parsed == null)
                {
                    throw new FormatException(
                        $"Lottie field '{fieldName}[{index}]' did not deserialize.");
                }
                result.Add(parsed);
            }
            return result.ToArray();
        }

        internal static LottieJsonProperty ReadProperty(
            JToken token,
            JsonSerializer serializer)
        {
            if (token == null || token.Type == JTokenType.Null)
                return null;
            using JsonReader propertyReader = token.CreateReader();
            return serializer.Deserialize<LottieJsonProperty>(propertyReader);
        }
    }

    internal sealed class LottieJsonShapeConverter : JsonConverter
    {
        public override bool CanWrite => true;

        public override bool CanConvert(Type objectType)
        {
            return objectType == typeof(LottieJsonShape);
        }

        public override object ReadJson(
            JsonReader reader,
            Type objectType,
            object existingValue,
            JsonSerializer serializer)
        {
            if (JToken.Load(reader) is not JObject raw)
                throw new FormatException($"Lottie shape at '{reader.Path}' must be an object.");
            JToken typeToken = raw["ty"];
            if (typeToken?.Type != JTokenType.String || string.IsNullOrWhiteSpace(typeToken.Value<string>()))
                throw new FormatException($"Lottie shape at '{raw.Path}' requires a non-empty string 'ty'.");
            string typeCode = typeToken.Value<string>();
            LottieJsonShape[] children = LottieJsonLayerConverter.ReadShapes(
                raw["it"],
                serializer,
                "it");
            return new LottieJsonShape(
                raw,
                typeCode,
                children,
                LottieJsonLayerConverter.ReadProperties(raw, serializer));
        }

        public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
        {
            ((LottieJsonShape)value).Raw.WriteTo(writer);
        }

        internal static LottieJsonShapeKind MapKind(string typeCode)
        {
            return typeCode switch
            {
                "gr" => LottieJsonShapeKind.Group,
                "rc" => LottieJsonShapeKind.Rectangle,
                "el" => LottieJsonShapeKind.Ellipse,
                "sr" => LottieJsonShapeKind.Polystar,
                "sh" => LottieJsonShapeKind.Path,
                "fl" => LottieJsonShapeKind.Fill,
                "st" => LottieJsonShapeKind.Stroke,
                "gf" => LottieJsonShapeKind.GradientFill,
                "gs" => LottieJsonShapeKind.GradientStroke,
                "tr" => LottieJsonShapeKind.Transform,
                "tm" => LottieJsonShapeKind.TrimPath,
                "mm" => LottieJsonShapeKind.MergePath,
                "rp" => LottieJsonShapeKind.Repeater,
                _ => LottieJsonShapeKind.Unknown
            };
        }
    }

    internal sealed class LottieJsonPropertyConverter : JsonConverter
    {
        public override bool CanWrite => true;

        public override bool CanConvert(Type objectType)
        {
            return objectType == typeof(LottieJsonProperty);
        }

        public override object ReadJson(
            JsonReader reader,
            Type objectType,
            object existingValue,
            JsonSerializer serializer)
        {
            JToken raw = JToken.Load(reader);
            return Classify(raw);
        }

        public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
        {
            ((LottieJsonProperty)value).Raw.WriteTo(writer);
        }

        private static LottieJsonProperty Classify(JToken raw)
        {
            if (raw is JObject wrapper)
            {
                if (IsSeparatedDimensions(wrapper))
                {
                    return new LottieJsonProperty(
                        LottieJsonPropertyKind.SeparatedDimensions,
                        true,
                        raw);
                }

                bool hasExpression = wrapper["x"]?.Type == JTokenType.String;
                JToken value = wrapper["k"];
                if (value == null || value.Type is JTokenType.Null or JTokenType.Undefined)
                {
                    if (hasExpression)
                        return new LottieJsonProperty(LottieJsonPropertyKind.Expression, true, raw);
                    if (LooksLikeShape(wrapper))
                        return new LottieJsonProperty(LottieJsonPropertyKind.Shape, false, raw);
                    throw new FormatException($"Lottie property at '{raw.Path}' has no 'k' value.");
                }

                bool animated = ReadAnimatedFlag(wrapper) || LooksKeyframed(value);
                if (animated)
                    return new LottieJsonProperty(LottieJsonPropertyKind.Keyframed, true, raw);
                if (value is JObject nested && LooksLikePropertyWrapper(nested))
                {
                    LottieJsonProperty nestedProperty = Classify(nested);
                    return new LottieJsonProperty(
                        nestedProperty.Kind,
                        nestedProperty.IsAnimated,
                        raw);
                }
                return new LottieJsonProperty(ClassifyStatic(value), false, raw);
            }

            return new LottieJsonProperty(ClassifyStatic(raw), false, raw);
        }

        private static LottieJsonPropertyKind ClassifyStatic(JToken value)
        {
            return value.Type switch
            {
                JTokenType.Integer or JTokenType.Float or JTokenType.Boolean =>
                    LottieJsonPropertyKind.Scalar,
                JTokenType.Array => LottieJsonPropertyKind.Vector,
                JTokenType.Object when LooksLikeShape((JObject)value) => LottieJsonPropertyKind.Shape,
                _ => throw new FormatException(
                    $"Lottie property at '{value.Path}' has unsupported token type {value.Type}.")
            };
        }

        private static bool ReadAnimatedFlag(JObject wrapper)
        {
            JToken token = wrapper["a"];
            if (token == null || token.Type == JTokenType.Null)
                return false;
            if (token.Type == JTokenType.Boolean)
                return token.Value<bool>();
            if (token.Type is JTokenType.Integer or JTokenType.Float)
                return Math.Abs(token.Value<double>()) > double.Epsilon;
            throw new FormatException($"Lottie property animation flag at '{token.Path}' must be numeric or boolean.");
        }

        private static bool IsSeparatedDimensions(JObject wrapper)
        {
            JToken separated = wrapper["s"];
            bool enabled = separated?.Type == JTokenType.Boolean
                ? separated.Value<bool>()
                : separated?.Type is JTokenType.Integer or JTokenType.Float &&
                  Math.Abs(separated.Value<double>()) > double.Epsilon;
            return enabled && (wrapper["x"] != null || wrapper["y"] != null || wrapper["z"] != null);
        }

        private static bool LooksKeyframed(JToken value)
        {
            return value is JArray array &&
                   array.Count > 0 &&
                   array[0] is JObject first &&
                   first["t"]?.Type is JTokenType.Integer or JTokenType.Float;
        }

        private static bool LooksLikePropertyWrapper(JObject value)
        {
            return value["k"] != null || value["x"] != null || value["a"] != null;
        }

        private static bool LooksLikeShape(JObject value)
        {
            return value["v"] is JArray && value["i"] is JArray && value["o"] is JArray;
        }
    }

    internal static class LottieJsonRead
    {
        private static readonly HashSet<string> KnownPropertyFields = new HashSet<string>(
            new[]
            {
                "a", "c", "e", "g", "h", "ir", "is", "k", "ml", "o", "or", "os",
                "ks", "p", "pt", "r", "rz", "rx", "ry", "s", "sa", "sk", "sw", "sy", "tm",
                "w", "x", "y", "z"
            },
            StringComparer.Ordinal);

        internal static int RequiredExactInt(JObject owner, string fieldName, string context)
        {
            JToken token = owner[fieldName];
            if (!TryReadExactInt(token, out int value))
            {
                throw new FormatException(
                    $"Lottie {context} at '{owner.Path}' requires an integral '{fieldName}' discriminator.");
            }
            return value;
        }

        internal static int OptionalExactInt(
            JObject owner,
            string fieldName,
            int fallback)
        {
            JToken token = owner[fieldName];
            if (token == null || token.Type == JTokenType.Null)
                return fallback;
            if (!TryReadExactInt(token, out int value))
                throw new FormatException($"Lottie field '{token.Path}' must be an exact integer.");
            return value;
        }

        internal static int? OptionalNullableExactInt(JObject owner, string fieldName)
        {
            JToken token = owner[fieldName];
            if (token == null || token.Type == JTokenType.Null)
                return null;
            if (!TryReadExactInt(token, out int value))
                throw new FormatException($"Lottie field '{token.Path}' must be an exact integer.");
            return value;
        }

        internal static double OptionalFiniteNumber(
            JObject owner,
            string fieldName,
            double fallback)
        {
            JToken token = owner[fieldName];
            if (token == null || token.Type == JTokenType.Null)
                return fallback;
            if (token.Type is not (JTokenType.Integer or JTokenType.Float))
                throw new FormatException($"Lottie field '{token.Path}' must be numeric.");
            double value = token.Value<double>();
            if (double.IsNaN(value) || double.IsInfinity(value))
                throw new FormatException($"Lottie field '{token.Path}' must be finite.");
            return value;
        }

        internal static bool IsPropertyField(string name, JToken value)
        {
            if (!KnownPropertyFields.Contains(name))
                return false;
            if (value == null || value.Type is JTokenType.Null or JTokenType.Undefined)
                return false;
            if (value is JObject wrapper)
            {
                return wrapper["k"] != null ||
                       wrapper["x"] != null ||
                       wrapper["a"] != null ||
                       wrapper["s"] != null ||
                       wrapper["v"] != null;
            }
            return value.Type is JTokenType.Integer or JTokenType.Float or
                JTokenType.Boolean or JTokenType.Array;
        }

        private static bool TryReadExactInt(JToken token, out int value)
        {
            value = 0;
            if (token == null || token.Type is not (JTokenType.Integer or JTokenType.Float))
                return false;
            double number = token.Value<double>();
            if (double.IsNaN(number) || double.IsInfinity(number) ||
                number < int.MinValue || number > int.MaxValue || number != Math.Truncate(number))
            {
                return false;
            }
            value = (int)number;
            return true;
        }
    }
}
