using System;
using System.Collections.Generic;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BabyCheese.Lottie.Editor
{
    internal readonly struct LottieLayerRoute
    {
        internal int CompositionSlot { get; }
        internal int SourceArraySlot { get; }
        internal string LayerName { get; }
        internal int LayerIndex { get; }
        internal RenderPath RenderPath { get; }
        internal LottieFeature Features { get; }

        internal LottieLayerRoute(
            int compositionSlot,
            int sourceArraySlot,
            string layerName,
            int layerIndex,
            RenderPath renderPath,
            LottieFeature features)
        {
            CompositionSlot = compositionSlot;
            SourceArraySlot = sourceArraySlot;
            LayerName = layerName ?? string.Empty;
            LayerIndex = layerIndex;
            RenderPath = renderPath;
            Features = features;
        }
    }

    internal readonly struct LottieCapabilityResult
    {
        private readonly LottieLayerRoute[] layerRoutes;

        internal RenderPath RenderPath { get; }
        internal LottieFeature Features { get; }
        internal string Summary { get; }
        internal ReadOnlySpan<LottieLayerRoute> LayerRoutes =>
            layerRoutes ?? Array.Empty<LottieLayerRoute>();

        internal LottieCapabilityResult(
            RenderPath renderPath,
            LottieFeature features,
            string summary)
            : this(renderPath, features, summary, Array.Empty<LottieLayerRoute>())
        {
        }

        internal LottieCapabilityResult(
            RenderPath renderPath,
            LottieFeature features,
            string summary,
            LottieLayerRoute[] layerRoutes)
        {
            RenderPath = renderPath;
            Features = features;
            Summary = summary;
            this.layerRoutes = layerRoutes ?? Array.Empty<LottieLayerRoute>();
        }
    }

    internal static class LottieCapabilityAnalysis
    {
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
        private static readonly string[] ParentedTransformPropertyNames =
        {
            "a", "p", "s", "r", "rx", "ry", "rz", "sk", "sa", "or"
        };
        private const LottieFeature TransformRelevantFeatures =
            LottieFeature.Expressions |
            LottieFeature.ThreeDimensionalLayers |
            LottieFeature.AutoOrient |
            LottieFeature.UnsupportedLayerTypes |
            LottieFeature.UnknownLayerTypes;

        internal static LottieCapabilityResult AnalyzeJson(byte[] jsonUtf8)
        {
            if (jsonUtf8 == null || jsonUtf8.Length == 0)
                throw new FormatException("Lottie capability input is empty.");

            string json;
            try
            {
                json = StrictUtf8.GetString(jsonUtf8);
            }
            catch (DecoderFallbackException exception)
            {
                throw new FormatException("Lottie capability input is not valid UTF-8.", exception);
            }

            JToken root;
            try
            {
                root = JToken.Parse(json);
            }
            catch (JsonReaderException exception)
            {
                throw new FormatException(
                    $"Lottie capability input is malformed JSON: {exception.Message}", exception);
            }

            return Analyze(root);
        }

        internal static LottieCapabilityResult Analyze(JToken root)
        {
            if (root == null)
                throw new ArgumentNullException(nameof(root));

            LottieFeature features = LottieFeature.None;
            var pending = new Stack<JToken>();
            pending.Push(root);

            while (pending.Count > 0)
            {
                JToken token = pending.Pop();
                JObject item = token as JObject;
                if (item != null)
                {
                    if (IsHiddenNonMatte(item))
                    {
                        // A hidden layer may still parent visible layers, so retain only its
                        // transform subtree for expression analysis. Hidden shape content has
                        // no runtime effect and can be skipped entirely.
                        if ((item["ty"]?.Type == JTokenType.Integer || item["ind"] != null) &&
                            item["ks"] != null)
                            pending.Push(item["ks"]);
                        continue;
                    }

                    DetectCrossCuttingFeatures(item, ref features);
                    foreach (JProperty property in item.Properties())
                    {
                        if (property.Name == "layers" && property.Value is JArray layerArray)
                            DetectLayerFeatures(layerArray, ref features);
                        pending.Push(property.Value);
                    }
                    continue;
                }

                JArray array = token as JArray;
                if (array == null)
                    continue;
                foreach (JToken child in array)
                    pending.Push(child);
            }

            RenderPath renderPath = features == LottieFeature.None
                ? RenderPath.Mesh
                : RenderPath.Native;
            return new LottieCapabilityResult(
                renderPath,
                features,
                BuildSummary(features),
                AnalyzeLayerRoutes(root));
        }

        private static LottieLayerRoute[] AnalyzeLayerRoutes(JToken root)
        {
            if (root is not JObject rootObject)
                return Array.Empty<LottieLayerRoute>();

            var compositions = new List<CompositionRouteState>();
            var compositionsById = new Dictionary<string, CompositionRouteState>(StringComparer.Ordinal);
            compositions.Add(new CompositionRouteState(
                0,
                rootObject["layers"] as JArray));

            if (rootObject["assets"] is JArray assets)
            {
                foreach (JToken token in assets)
                {
                    if (token is not JObject asset || asset["layers"] is not JArray layers)
                        continue;

                    string id = asset["id"]?.Type == JTokenType.String
                        ? asset.Value<string>("id")
                        : string.Empty;
                    var composition = new CompositionRouteState(
                        compositions.Count,
                        layers);
                    compositions.Add(composition);
                    if (!string.IsNullOrEmpty(id) && !compositionsById.ContainsKey(id))
                        compositionsById.Add(id, composition);
                }
            }

            foreach (CompositionRouteState composition in compositions)
            {
                PropagateTrackMattePairs(composition);
                PropagateParentTransformFeatures(composition);
            }
            PropagateNestedCompositionFeatures(compositions, compositionsById);

            var routeCount = 0;
            foreach (CompositionRouteState composition in compositions)
                routeCount += composition.Layers.Length;

            var routes = new LottieLayerRoute[routeCount];
            var routeIndex = 0;
            foreach (CompositionRouteState composition in compositions)
            {
                for (var sourceArraySlot = 0;
                     sourceArraySlot < composition.Layers.Length;
                     sourceArraySlot++)
                {
                    LayerRouteState layer = composition.Layers[sourceArraySlot];
                    RenderPath renderPath = layer.Features == LottieFeature.None
                        ? RenderPath.Mesh
                        : RenderPath.Native;
                    routes[routeIndex++] = new LottieLayerRoute(
                        composition.Slot,
                        sourceArraySlot,
                        layer.Name,
                        layer.Index,
                        renderPath,
                        layer.Features);
                }
            }
            return routes;
        }

        private static void PropagateTrackMattePairs(CompositionRouteState composition)
        {
            for (var sourceArraySlot = 0;
                 sourceArraySlot < composition.Layers.Length;
                 sourceArraySlot++)
            {
                LayerRouteState layer = composition.Layers[sourceArraySlot];
                if (layer.Source is not JObject source)
                    continue;

                if (IsNonZero(source["tt"]))
                {
                    layer.Features |= LottieFeature.TrackMattes;
                    if (sourceArraySlot > 0)
                    {
                        composition.Layers[sourceArraySlot - 1].Features |=
                            LottieFeature.TrackMattes;
                    }
                }

                if (IsNonZero(source["td"]))
                {
                    layer.Features |= LottieFeature.TrackMattes;
                    if (sourceArraySlot + 1 < composition.Layers.Length)
                    {
                        composition.Layers[sourceArraySlot + 1].Features |=
                            LottieFeature.TrackMattes;
                    }
                }
            }
        }

        private static void PropagateParentTransformFeatures(CompositionRouteState composition)
        {
            var layersByIndex = new Dictionary<int, LayerRouteState>();
            foreach (LayerRouteState layer in composition.Layers)
            {
                if (layer.Index >= 0 && !layersByIndex.ContainsKey(layer.Index))
                    layersByIndex.Add(layer.Index, layer);
            }

            bool changed;
            do
            {
                changed = false;
                foreach (LayerRouteState layer in composition.Layers)
                {
                    if (layer.Source is not JObject source ||
                        source["parent"]?.Type != JTokenType.Integer ||
                        !layersByIndex.TryGetValue(
                            source.Value<int>("parent"),
                            out LayerRouteState parent))
                    {
                        continue;
                    }

                    LottieFeature inherited = parent.TransformFeatures & TransformRelevantFeatures;
                    LottieFeature transformFeatures = layer.TransformFeatures | inherited;
                    LottieFeature features = layer.Features | inherited;
                    if (transformFeatures == layer.TransformFeatures && features == layer.Features)
                        continue;
                    layer.TransformFeatures = transformFeatures;
                    layer.Features = features;
                    changed = true;
                }
            } while (changed);
        }

        private static void PropagateNestedCompositionFeatures(
            List<CompositionRouteState> compositions,
            Dictionary<string, CompositionRouteState> compositionsById)
        {
            bool changed;
            do
            {
                changed = false;
                foreach (CompositionRouteState composition in compositions)
                {
                    foreach (LayerRouteState layer in composition.Layers)
                    {
                        if (layer.Source is not JObject source ||
                            !IsInteger(source["ty"], 0) ||
                            source["refId"]?.Type != JTokenType.String ||
                            !compositionsById.TryGetValue(
                                source.Value<string>("refId"),
                                out CompositionRouteState referencedComposition))
                        {
                            continue;
                        }

                        LottieFeature referencedFeatures = GetCompositionFeatures(referencedComposition);
                        LottieFeature propagated = layer.Features | referencedFeatures;
                        if (propagated == layer.Features)
                            continue;
                        layer.Features = propagated;
                        changed = true;
                    }
                }
            } while (changed);
        }

        private static LottieFeature GetCompositionFeatures(CompositionRouteState composition)
        {
            LottieFeature features = LottieFeature.None;
            foreach (LayerRouteState layer in composition.Layers)
                features |= layer.Features;
            return features;
        }

        private static LottieFeature DetectLocalLayerFeatures(JToken token)
        {
            LottieFeature features = LottieFeature.None;
            DetectLayerFeatures(token, ref features);
            if (token is not JObject layer)
                return features;

            var pending = new Stack<JToken>();
            pending.Push(layer);
            while (pending.Count > 0)
            {
                JToken current = pending.Pop();
                if (current is JObject item)
                {
                    if (IsHiddenNonMatte(item))
                    {
                        if ((item["ty"]?.Type == JTokenType.Integer || item["ind"] != null) &&
                            item["ks"] != null)
                        {
                            pending.Push(item["ks"]);
                        }
                        continue;
                    }

                    DetectCrossCuttingFeatures(item, ref features);
                    foreach (JProperty property in item.Properties())
                    {
                        if (property.Name is "layers" or "assets")
                            continue;
                        pending.Push(property.Value);
                    }
                    continue;
                }

                if (current is not JArray array)
                    continue;
                foreach (JToken child in array)
                    pending.Push(child);
            }
            return features;
        }

        private static LottieFeature DetectLayerTransformFeatures(JToken token)
        {
            if (token is not JObject layer)
                return LottieFeature.UnknownLayerTypes;

            LottieFeature features;
            if (layer["ty"]?.Type != JTokenType.Integer)
            {
                features = LottieFeature.UnknownLayerTypes;
            }
            else
            {
                int layerType = layer.Value<int>("ty");
                features = layerType switch
                {
                    >= 0 and <= 5 => LottieFeature.None,
                    >= 6 and <= 15 => LottieFeature.UnsupportedLayerTypes,
                    _ => LottieFeature.UnknownLayerTypes
                };
            }
            if (IsNonZero(layer["ddd"]) || IsInteger(layer["ty"], 13))
                features |= LottieFeature.ThreeDimensionalLayers;
            if (IsNonZero(layer["ao"]))
                features |= LottieFeature.AutoOrient;

            if (layer["ks"] is not JObject transforms)
                return features;

            var pending = new Stack<JToken>();
            foreach (string propertyName in ParentedTransformPropertyNames)
            {
                if (transforms[propertyName] != null)
                    pending.Push(transforms[propertyName]);
            }
            while (pending.Count > 0)
            {
                JToken current = pending.Pop();
                if (current is JObject item)
                {
                    DetectCrossCuttingFeatures(item, ref features);
                    foreach (JProperty property in item.Properties())
                        pending.Push(property.Value);
                    continue;
                }

                if (current is not JArray array)
                    continue;
                foreach (JToken child in array)
                    pending.Push(child);
            }
            return features & TransformRelevantFeatures;
        }

        private sealed class CompositionRouteState
        {
            internal int Slot { get; }
            internal LayerRouteState[] Layers { get; }

            internal CompositionRouteState(int slot, JArray layers)
            {
                Slot = slot;
                if (layers == null || layers.Count == 0)
                {
                    Layers = Array.Empty<LayerRouteState>();
                    return;
                }

                Layers = new LayerRouteState[layers.Count];
                for (var sourceArraySlot = 0; sourceArraySlot < layers.Count; sourceArraySlot++)
                    Layers[sourceArraySlot] = new LayerRouteState(layers[sourceArraySlot]);
            }
        }

        private sealed class LayerRouteState
        {
            internal JToken Source { get; }
            internal string Name { get; }
            internal int Index { get; }
            internal LottieFeature Features { get; set; }
            internal LottieFeature TransformFeatures { get; set; }

            internal LayerRouteState(JToken source)
            {
                Source = source;
                if (source is not JObject layer)
                {
                    Name = string.Empty;
                    Index = -1;
                    Features = DetectLocalLayerFeatures(source);
                    TransformFeatures = DetectLayerTransformFeatures(source);
                    return;
                }

                Name = layer["nm"]?.Type == JTokenType.String
                    ? layer.Value<string>("nm")
                    : string.Empty;
                Index = layer["ind"]?.Type == JTokenType.Integer
                    ? layer.Value<int>("ind")
                    : -1;
                Features = DetectLocalLayerFeatures(layer);
                TransformFeatures = DetectLayerTransformFeatures(layer);
            }
        }

        private static void DetectCrossCuttingFeatures(JObject item, ref LottieFeature features)
        {
            if (HasContent(item["masksProperties"]))
                features |= LottieFeature.Masks;
            if (IsNonZero(item["tt"]) || IsNonZero(item["td"]))
                features |= LottieFeature.TrackMattes;
            if (IsNonZero(item["bm"]))
                features |= LottieFeature.BlendModes;
            if (HasContent(item["ef"]))
                features |= LottieFeature.Effects;

            JToken expression = item["x"];
            if (expression?.Type == JTokenType.String &&
                (HasValue(item["a"]) || HasValue(item["k"])) &&
                !string.IsNullOrWhiteSpace(expression.Value<string>()))
            {
                features |= LottieFeature.Expressions;
            }
        }

        private static void DetectLayerFeatures(JArray layers, ref LottieFeature features)
        {
            foreach (JToken token in layers)
                DetectLayerFeatures(token, ref features);
        }

        private static void DetectLayerFeatures(JToken token, ref LottieFeature features)
        {
            if (token is not JObject layer)
            {
                features |= LottieFeature.UnknownLayerTypes;
                return;
            }

            if (IsHiddenNonMatte(layer))
            {
                // Hidden layers can remain transform parents of visible content.
                if (layer["ty"]?.Type != JTokenType.Integer)
                    features |= LottieFeature.UnknownLayerTypes;
                if (IsNonZero(layer["ddd"]))
                    features |= LottieFeature.ThreeDimensionalLayers;
                if (IsNonZero(layer["ao"]))
                    features |= LottieFeature.AutoOrient;
                return;
            }

            int? layerType = null;
            JToken typeToken = layer["ty"];
            if (typeToken?.Type != JTokenType.Integer)
            {
                features |= LottieFeature.UnknownLayerTypes;
            }
            else
            {
                layerType = typeToken.Value<int>();
                switch (layerType.Value)
                {
                    case 0:
                        features |= LottieFeature.Precompositions;
                        break;
                    case 1:
                        features |= LottieFeature.SolidLayers;
                        break;
                    case 2:
                        features |= LottieFeature.Images;
                        break;
                    case 3: // Null layers are supported as transform parents.
                    case 4:
                        break;
                    case 5:
                        features |= LottieFeature.Text;
                        break;
                    case >= 6 and <= 15:
                        features |= LottieFeature.UnsupportedLayerTypes;
                        break;
                    default:
                        features |= LottieFeature.UnknownLayerTypes;
                        break;
                }

                if (layerType == 13)
                    features |= LottieFeature.ThreeDimensionalLayers;
            }

            if (HasValue(layer["tm"]))
                features |= LottieFeature.TimeRemapping;
            if (IsNonZero(layer["ddd"]))
                features |= LottieFeature.ThreeDimensionalLayers;
            if (IsNonZero(layer["ao"]))
                features |= LottieFeature.AutoOrient;
            if (IsNonZero(layer["mb"]))
                features |= LottieFeature.MotionBlur;
            if (HasContent(layer["sy"]))
                features |= LottieFeature.LayerStyles;

            if (layerType != 4)
                return;
            if (layer["shapes"] is JArray shapes)
                DetectShapeFeatures(shapes, false, ref features);
            else
                features |= LottieFeature.MalformedShapePayloads;
        }

        private static void DetectShapeFeatures(
            JArray items,
            bool hasInheritedPaint,
            ref LottieFeature features)
        {
            bool isComplex = HasComplexPaintScope(
                items,
                hasInheritedPaint,
                out bool hasUnsafePaintOrder,
                out bool hasLocalPaint);
            if (isComplex)
                features |= LottieFeature.ComplexShapeGroups;
            if (hasUnsafePaintOrder)
                features |= LottieFeature.UnsafePaintOrder;

            foreach (JToken token in items)
            {
                if (token is not JObject item)
                {
                    features |= LottieFeature.MalformedShapePayloads;
                    continue;
                }
                if (item.Value<bool?>("hd") == true)
                    continue;
                if (item["ty"]?.Type != JTokenType.String ||
                    string.IsNullOrWhiteSpace(item.Value<string>("ty")))
                {
                    features |= LottieFeature.MalformedShapePayloads;
                    continue;
                }

                switch (item.Value<string>("ty"))
                {
                    case "gr":
                        if (item["it"] is JArray groupItems)
                            DetectShapeFeatures(
                                groupItems,
                                hasInheritedPaint || hasLocalPaint,
                                ref features);
                        else
                            features |= LottieFeature.MalformedShapePayloads;
                        break;
                    case "sh":
                        if (HasTopologyChangingPath(item, out bool malformedPath))
                            features |= LottieFeature.TopologyChangingPaths;
                        if (malformedPath)
                            features |= LottieFeature.MalformedShapePayloads;
                        break;
                    case "el":
                    case "rc":
                    case "tr":
                        break;
                    case "sr":
                        bool pointsNeedPartialGeometry =
                            PolystarPointsNeedPartialGeometry(item["pt"], out bool malformedPoints);
                        if (PropertyMayBeNonZero(item["os"]) ||
                            PropertyMayBeNonZero(item["is"]) ||
                            pointsNeedPartialGeometry)
                        {
                            features |= LottieFeature.PolystarRoundness;
                        }
                        if (malformedPoints)
                            features |= LottieFeature.MalformedShapePayloads;
                        break;
                    case "fl":
                        if (IsInteger(item["r"], 2))
                            features |= LottieFeature.EvenOddFills;
                        break;
                    case "st":
                        if (HasContent(item["d"]))
                            features |= LottieFeature.DashedStrokes;
                        if (HasValue(item["ml2"]))
                            features |= LottieFeature.AnimatedMiterLimits;
                        if (IsInteger(item["lj"], 2) || IsInteger(item["lj"], 3))
                            features |= LottieFeature.UnsupportedLineJoins;
                        if (!IsOptionalStrokeEnumValid(item["lc"]) ||
                            !IsOptionalStrokeEnumValid(item["lj"]))
                        {
                            features |= LottieFeature.InvalidStrokeStyles;
                        }
                        break;
                    case "gf":
                    case "gs":
                        features |= LottieFeature.Gradients;
                        break;
                    case "tm":
                        features |= LottieFeature.TrimPaths;
                        break;
                    case "rp":
                        features |= LottieFeature.Repeaters;
                        break;
                    case "mm":
                        features |= LottieFeature.MergePaths;
                        break;
                    case "no":
                    case "op":
                    case "pb":
                    case "rd":
                    case "tw":
                    case "zz":
                        features |= LottieFeature.UnsupportedShapeTypes;
                        break;
                    default:
                        features |= LottieFeature.UnknownShapeTypes;
                        break;
                }
            }
        }

        private static bool HasComplexPaintScope(
            JArray items,
            bool hasInheritedPaint,
            out bool hasUnsafePaintOrder,
            out bool hasLocalPaint)
        {
            var fillCount = 0;
            var strokeCount = 0;
            var transformCount = 0;
            var drawableCount = 0;
            var firstFillIndex = -1;
            var firstStrokeIndex = -1;
            for (var itemIndex = 0; itemIndex < items.Count; itemIndex++)
            {
                JToken token = items[itemIndex];
                if (token is not JObject item || item.Value<bool?>("hd") == true)
                    continue;
                switch (item.Value<string>("ty"))
                {
                    case "fl":
                        if (firstFillIndex < 0)
                            firstFillIndex = itemIndex;
                        fillCount++;
                        break;
                    case "gf":
                        fillCount++;
                        break;
                    case "st":
                        if (firstStrokeIndex < 0)
                            firstStrokeIndex = itemIndex;
                        strokeCount++;
                        break;
                    case "gs":
                        strokeCount++;
                        break;
                    case "tr":
                        transformCount++;
                        break;
                    case "gr":
                    case "sh":
                    case "el":
                    case "rc":
                    case "sr":
                        drawableCount++;
                    break;
                }
            }

            hasLocalPaint = fillCount > 0 || strokeCount > 0;
            // Shape contents are front-to-back, while the managed baker emits a fill
            // before its stroke. A source fill that precedes a stroke therefore needs
            // the opposite overlap order from the baker.
            hasUnsafePaintOrder = firstFillIndex >= 0 &&
                                  firstStrokeIndex >= 0 &&
                                  firstFillIndex < firstStrokeIndex;
            var remainingDrawables = drawableCount;
            var sawDrawable = false;
            foreach (JToken token in items)
            {
                if (token is not JObject item || item.Value<bool?>("hd") == true)
                    continue;
                string type = item.Value<string>("ty");
                if (IsDrawableType(type))
                {
                    sawDrawable = true;
                    remainingDrawables--;
                }
                else if (IsPaintType(type) && !sawDrawable && remainingDrawables > 0)
                {
                    hasUnsafePaintOrder = true;
                }
            }

            return fillCount > 1 ||
                   strokeCount > 1 ||
                   transformCount > 1 ||
                   hasInheritedPaint && hasLocalPaint ||
                   drawableCount > 1 && (hasInheritedPaint || hasLocalPaint);
        }

        private static bool HasTopologyChangingPath(JObject shape, out bool malformed)
        {
            malformed = false;
            if (shape["ks"] is not JObject property)
            {
                malformed = true;
                return false;
            }

            JToken value = property["k"];
            var vertexCount = -1;
            var closed = false;
            var hasTopology = false;
            var changed = false;
            if (!IsNonZero(property["a"]))
            {
                if (!RecordPathTopology(
                        value,
                        ref vertexCount,
                        ref closed,
                        ref hasTopology,
                        ref changed))
                {
                    malformed = true;
                }
                return false;
            }

            if (value is not JArray keyframes || keyframes.Count == 0)
            {
                malformed = true;
                return false;
            }

            foreach (JToken token in keyframes)
            {
                if (token is not JObject keyframe)
                {
                    malformed = true;
                    continue;
                }

                if (keyframe["s"] != null &&
                    !RecordPathTopology(
                        keyframe["s"],
                        ref vertexCount,
                        ref closed,
                        ref hasTopology,
                        ref changed))
                {
                    malformed = true;
                }
                if (keyframe["e"] != null &&
                    !RecordPathTopology(
                        keyframe["e"],
                        ref vertexCount,
                        ref closed,
                        ref hasTopology,
                        ref changed))
                {
                    malformed = true;
                }
            }

            if (!hasTopology)
                malformed = true;
            return changed;
        }

        private static bool RecordPathTopology(
            JToken token,
            ref int vertexCount,
            ref bool closed,
            ref bool hasTopology,
            ref bool changed)
        {
            while (token is JArray wrapper && wrapper.Count > 0)
                token = wrapper[0];
            if (token is not JObject path ||
                path["v"] is not JArray vertices ||
                path["i"] is not JArray inTangents ||
                path["o"] is not JArray outTangents ||
                vertices.Count < 2 ||
                inTangents.Count != vertices.Count ||
                outTangents.Count != vertices.Count ||
                !ContainsFiniteVectors(vertices) ||
                !ContainsFiniteVectors(inTangents) ||
                !ContainsFiniteVectors(outTangents))
            {
                return false;
            }

            bool isClosed = path.Value<bool?>("c") == true;
            if (!hasTopology)
            {
                vertexCount = vertices.Count;
                closed = isClosed;
                hasTopology = true;
                return true;
            }

            if (vertexCount != vertices.Count || closed != isClosed)
                changed = true;
            return true;
        }

        private static bool ContainsFiniteVectors(JArray vectors)
        {
            foreach (JToken token in vectors)
            {
                if (token is not JArray vector || vector.Count < 2 ||
                    !IsFiniteNumber(vector[0]) || !IsFiniteNumber(vector[1]))
                {
                    return false;
                }
            }
            return true;
        }

        private static bool IsFiniteNumber(JToken token)
        {
            if (token?.Type == JTokenType.Integer)
                return true;
            if (token?.Type != JTokenType.Float)
                return false;
            double value = token.Value<double>();
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static bool PropertyMayBeNonZero(JToken property)
        {
            if (property is JObject objectProperty)
                return ValueMayBeNonZero(objectProperty["k"]);
            return ValueMayBeNonZero(property);
        }

        private static bool PolystarPointsNeedPartialGeometry(
            JToken property,
            out bool malformed)
        {
            malformed = false;
            if (property is not JObject objectProperty)
            {
                malformed = true;
                return false;
            }

            JToken animatedToken = objectProperty["a"];
            if (animatedToken != null &&
                (animatedToken.Type != JTokenType.Integer ||
                 animatedToken.Value<int>() is not 0 and not 1))
            {
                malformed = true;
                return false;
            }

            JToken value = objectProperty["k"];
            if (!IsInteger(animatedToken, 1))
                return PolystarPointCountNeedsPartialGeometry(value, ref malformed);

            if (value is not JArray keyframes || keyframes.Count == 0)
            {
                malformed = true;
                return false;
            }

            var needsPartialGeometry = false;
            for (var index = 0; index < keyframes.Count; index++)
            {
                if (keyframes[index] is not JObject keyframe)
                {
                    malformed = true;
                    continue;
                }

                needsPartialGeometry |=
                    PolystarPointCountNeedsPartialGeometry(keyframe["s"], ref malformed);
                if (keyframe["e"] != null)
                {
                    needsPartialGeometry |=
                        PolystarPointCountNeedsPartialGeometry(keyframe["e"], ref malformed);
                }

                // Linear or eased interpolation between integer point counts produces
                // fractional partial points, which the managed baker does not construct.
                if (index + 1 < keyframes.Count && !IsInteger(keyframe["h"], 1))
                    needsPartialGeometry = true;
            }

            return needsPartialGeometry;
        }

        private static bool PolystarPointCountNeedsPartialGeometry(
            JToken token,
            ref bool malformed)
        {
            if (token is JArray array)
            {
                if (array.Count == 0)
                {
                    malformed = true;
                    return false;
                }
                if (array[0] is JArray nested)
                {
                    if (nested.Count == 0)
                    {
                        malformed = true;
                        return false;
                    }
                    array = nested;
                }
                token = array[0];
            }
            if (!IsFiniteNumber(token))
            {
                malformed = true;
                return false;
            }

            double value = token.Value<double>();
            if (value < 2d)
            {
                malformed = true;
                return false;
            }
            return value != Math.Truncate(value);
        }

        private static bool ValueMayBeNonZero(JToken token)
        {
            if (token == null || token.Type is JTokenType.Null or JTokenType.Undefined)
                return false;
            if (token.Type is JTokenType.Integer or JTokenType.Float)
                return token.Value<double>() != 0d;
            if (token is JArray array)
            {
                foreach (JToken child in array)
                {
                    if (ValueMayBeNonZero(child))
                        return true;
                }
                return false;
            }
            if (token is JObject keyframe)
                return ValueMayBeNonZero(keyframe["s"]) || ValueMayBeNonZero(keyframe["e"]);
            return false;
        }

        private static bool IsOptionalStrokeEnumValid(JToken token)
        {
            if (!HasValue(token))
                return true;
            return token.Type == JTokenType.Integer && token.Value<int>() is >= 1 and <= 3;
        }

        private static bool IsInteger(JToken token, int expected)
        {
            return token?.Type == JTokenType.Integer && token.Value<int>() == expected;
        }

        private static bool IsDrawableType(string type)
        {
            return type is "gr" or "sh" or "el" or "rc" or "sr";
        }

        private static bool IsPaintType(string type)
        {
            return type is "fl" or "gf" or "st" or "gs";
        }

        private static bool HasValue(JToken token)
        {
            return token != null && token.Type is not JTokenType.Null and not JTokenType.Undefined;
        }

        private static bool HasContent(JToken token)
        {
            if (!HasValue(token))
                return false;
            JArray array = token as JArray;
            return array == null || array.Count > 0;
        }

        private static bool IsNonZero(JToken token)
        {
            if (token == null)
                return false;
            if (token.Type == JTokenType.Boolean)
                return token.Value<bool>();
            if (token.Type != JTokenType.Integer && token.Type != JTokenType.Float)
                return false;
            return token.Value<double>() != 0d;
        }

        private static bool IsHiddenNonMatte(JObject item)
        {
            return item.Value<bool?>("hd") == true &&
                   !IsNonZero(item["tt"]) &&
                   !IsNonZero(item["td"]);
        }

        private static string BuildSummary(LottieFeature features)
        {
            if (features == LottieFeature.None)
                return "Mesh: no parity-lane features detected.";

            var summary = new StringBuilder("Native: ");
            bool hasPrevious = false;
            AppendFeature(summary, features, LottieFeature.Masks, "masks", ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.TrackMattes, "track mattes", ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.MergePaths, "merge paths", ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.BlendModes, "blend modes", ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.Effects, "effects", ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.Text, "text", ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.Images, "images", ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.Expressions, "expressions", ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.Gradients, "gradients", ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.TrimPaths, "trim paths", ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.Repeaters, "repeaters", ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.DashedStrokes, "dashed strokes", ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.UnsupportedLineJoins, "round/bevel line joins", ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.Precompositions, "precompositions", ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.SolidLayers, "solid layers", ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.TimeRemapping, "time remapping", ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.ThreeDimensionalLayers, "3D layers", ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.ComplexShapeGroups, "complex shape groups", ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.UnsupportedLayerTypes, "unsupported layer types", ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.UnknownLayerTypes, "unknown layer types", ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.UnsupportedShapeTypes, "unsupported shape types", ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.UnknownShapeTypes, "unknown shape types", ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.AutoOrient, "auto-orient", ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.MotionBlur, "motion blur", ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.LayerStyles, "layer styles", ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.EvenOddFills, "even-odd fills", ref hasPrevious);
            AppendFeature(
                summary,
                features,
                LottieFeature.PolystarRoundness,
                "polystar roundness/fractional points",
                ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.AnimatedMiterLimits, "animated miter limits", ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.UnsafePaintOrder, "unsupported paint ordering", ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.TopologyChangingPaths, "topology-changing paths", ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.MalformedShapePayloads, "malformed shape payloads", ref hasPrevious);
            AppendFeature(summary, features, LottieFeature.InvalidStrokeStyles, "invalid stroke caps/joins", ref hasPrevious);
            summary.Append('.');
            return summary.ToString();
        }

        private static void AppendFeature(
            StringBuilder summary,
            LottieFeature detected,
            LottieFeature feature,
            string label,
            ref bool hasPrevious)
        {
            if ((detected & feature) == 0)
                return;
            if (hasPrevious)
                summary.Append(", ");
            summary.Append(label);
            hasPrevious = true;
        }
    }
}
