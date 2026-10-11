using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Newtonsoft.Json.Linq;

namespace BabyCheese.Lottie.Editor
{
    internal static class LottiePropertyIrWriter
    {
        private const int MaximumTimeDelta = ushort.MaxValue;
        private const int MaximumValueDelta = short.MaxValue;
        private const int TimeQuantizationDivisor = MaximumTimeDelta - 2;
        private const int ValueQuantizationDivisor = MaximumValueDelta - 2;

        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        internal static byte[] Write(JObject root)
        {
            if (root == null)
                throw new ArgumentNullException(nameof(root));

            List<CompositionPlan> compositions = DiscoverCompositions(root);
            LottieCapabilityResult capability = LottieCapabilityAnalysis.Analyze(root);
            ReadOnlySpan<LottieLayerRoute> routes = capability.LayerRoutes;
            var layers = new List<LayerPlan>();
            var properties = new List<PropertyPlan>();
            var keyframes = new List<EncodedKeyframe>();
            var propertyIds = new Dictionary<ulong, string>();
            var routeIndex = 0;

            for (var compositionIndex = 0;
                 compositionIndex < compositions.Count;
                 compositionIndex++)
            {
                CompositionPlan composition = compositions[compositionIndex];
                composition.FirstLayer = layers.Count;
                for (var sourceLayerIndex = 0;
                     sourceLayerIndex < composition.Layers.Count;
                     sourceLayerIndex++)
                {
                    LayerPlan layer = composition.Layers[sourceLayerIndex];
                    if ((uint)routeIndex >= (uint)routes.Length ||
                        routes[routeIndex].CompositionSlot != compositionIndex ||
                        routes[routeIndex].SourceArraySlot != sourceLayerIndex)
                    {
                        throw new InvalidOperationException(
                            "Lottie capability routes do not match the discovered composition tree.");
                    }
                    layer.RenderPath = routes[routeIndex++].RenderPath;
                    if (layer.RenderPath == RenderPath.Native)
                        composition.RenderPath = RenderPath.Native;
                    layer.CompositionIndex = compositionIndex;
                    layer.FirstProperty = properties.Count;
                    layer.Properties.Sort(PropertyPlanUtf8Comparer.Instance);
                    for (var propertyInLayer = 0;
                         propertyInLayer < layer.Properties.Count;
                         propertyInLayer++)
                    {
                        PropertyPlan property = layer.Properties[propertyInLayer];
                        property.LayerIndex = layers.Count;
                        if (property.IsStatic)
                        {
                            property.FirstKeyframe = -1;
                        }
                        else
                        {
                            property.FirstKeyframe = keyframes.Count;
                            keyframes.AddRange(property.Keyframes);
                        }

                        if (propertyIds.TryGetValue(property.PropertyId, out string collision) &&
                            !string.Equals(collision, property.JsonPointer, StringComparison.Ordinal))
                        {
                            throw new FormatException(
                                $"Lottie property paths '{collision}' and '{property.JsonPointer}' " +
                                "have the same stable property id.");
                        }
                        propertyIds[property.PropertyId] = property.JsonPointer;
                        properties.Add(property);
                    }
                    layers.Add(layer);
                }
            }
            if (routeIndex != routes.Length)
            {
                throw new InvalidOperationException(
                    "Lottie capability routes do not cover the discovered composition tree.");
            }
            ResolveLayerLinks(compositions);

            var strings = new StringTable();
            for (var compositionIndex = 0;
                 compositionIndex < compositions.Count;
                 compositionIndex++)
            {
                CompositionPlan composition = compositions[compositionIndex];
                composition.JsonPointerString = strings.Add(composition.JsonPointer);
                composition.IdString = strings.Add(composition.Id);
            }
            for (var layerIndex = 0; layerIndex < layers.Count; layerIndex++)
            {
                LayerPlan layer = layers[layerIndex];
                layer.JsonPointerString = strings.Add(layer.JsonPointer);
                layer.NameString = strings.Add(layer.Name);
                layer.ReferencedAssetIdString = strings.Add(layer.ReferencedAssetId);
            }
            for (var propertyIndex = 0; propertyIndex < properties.Count; propertyIndex++)
            {
                PropertyPlan property = properties[propertyIndex];
                property.JsonPointerString = strings.Add(property.JsonPointer);
            }

            long compositionTableOffset = LottiePropertyIr.HeaderSize;
            long layerTableOffset = compositionTableOffset +
                                    (long)compositions.Count * LottiePropertyIr.CompositionRecordStride;
            long propertyTableOffset = layerTableOffset +
                                       (long)layers.Count * LottiePropertyIr.LayerRecordStride;
            long timeDeltaDataOffset = propertyTableOffset +
                                       (long)properties.Count * LottiePropertyIr.PropertyRecordStride;
            long keyframeFlagsDataOffset = timeDeltaDataOffset +
                                           (long)keyframes.Count * LottiePropertyIr.TimeDeltaStride;
            long valueDeltaDataOffset = Align(
                keyframeFlagsDataOffset +
                (long)keyframes.Count * LottiePropertyIr.KeyframeFlagsStride,
                2);
            long outHandleXDataOffset = Align(
                valueDeltaDataOffset +
                (long)keyframes.Count * LottiePropertyIr.ValueDeltaStride,
                16);
            long outHandleYDataOffset = outHandleXDataOffset +
                                        (long)keyframes.Count * LottiePropertyIr.HandleStride;
            long inHandleXDataOffset = outHandleYDataOffset +
                                       (long)keyframes.Count * LottiePropertyIr.HandleStride;
            long inHandleYDataOffset = inHandleXDataOffset +
                                       (long)keyframes.Count * LottiePropertyIr.HandleStride;
            long spatialOutDataOffset = inHandleYDataOffset +
                                        (long)keyframes.Count * LottiePropertyIr.HandleStride;
            long spatialInDataOffset = spatialOutDataOffset +
                                       (long)keyframes.Count * LottiePropertyIr.SpatialTangentStride;
            long stringDataOffset = spatialInDataOffset +
                                    (long)keyframes.Count * LottiePropertyIr.SpatialTangentStride;
            long totalLength = stringDataOffset + strings.ByteCount;
            if (totalLength > int.MaxValue)
                throw new FormatException("Lottie property IR exceeds Unity's byte-array size limit.");

            var bytes = new byte[(int)totalLength];
            WriteHeader(
                bytes,
                compositions.Count,
                layers.Count,
                properties.Count,
                keyframes.Count,
                strings.ByteCount,
                (int)compositionTableOffset,
                (int)layerTableOffset,
                (int)propertyTableOffset,
                (int)timeDeltaDataOffset,
                (int)keyframeFlagsDataOffset,
                (int)valueDeltaDataOffset,
                (int)outHandleXDataOffset,
                (int)outHandleYDataOffset,
                (int)inHandleXDataOffset,
                (int)inHandleYDataOffset,
                (int)spatialOutDataOffset,
                (int)spatialInDataOffset,
                (int)stringDataOffset,
                (int)totalLength);

            for (var compositionIndex = 0;
                 compositionIndex < compositions.Count;
                 compositionIndex++)
            {
                CompositionPlan composition = compositions[compositionIndex];
                int offset = (int)compositionTableOffset +
                             compositionIndex * LottiePropertyIr.CompositionRecordStride;
                WriteInt32(bytes, offset, composition.SourceAssetIndex);
                WriteInt32(bytes, offset + 4, composition.FirstLayer);
                WriteInt32(bytes, offset + 8, composition.Layers.Count);
                WriteStringReference(
                    bytes,
                    offset + 12,
                    (int)stringDataOffset,
                    composition.JsonPointerString);
                WriteStringReference(
                    bytes,
                    offset + 20,
                    (int)stringDataOffset,
                    composition.IdString);
                WriteInt32(bytes, offset + 28, (int)composition.RenderPath);
            }

            for (var layerIndex = 0; layerIndex < layers.Count; layerIndex++)
            {
                LayerPlan layer = layers[layerIndex];
                int offset = (int)layerTableOffset +
                             layerIndex * LottiePropertyIr.LayerRecordStride;
                WriteInt32(bytes, offset, layer.CompositionIndex);
                WriteInt32(bytes, offset + 4, layer.SourceArrayIndex);
                WriteInt32(bytes, offset + 8, layer.LayerId);
                WriteInt32(bytes, offset + 12, layer.ParentLayerId);
                WriteInt32(bytes, offset + 16, layer.LayerType);
                WriteInt32(bytes, offset + 20, layer.FirstProperty);
                WriteInt32(bytes, offset + 24, layer.Properties.Count);
                WriteStringReference(
                    bytes,
                    offset + 28,
                    (int)stringDataOffset,
                    layer.JsonPointerString);
                WriteStringReference(
                    bytes,
                    offset + 36,
                    (int)stringDataOffset,
                    layer.NameString);
                WriteSingle(bytes, offset + 48, layer.InFrame);
                WriteSingle(bytes, offset + 52, layer.OutFrame);
                WriteSingle(bytes, offset + 56, layer.StartFrame);
                WriteSingle(bytes, offset + 60, layer.Stretch);
                WriteInt32(bytes, offset + 64, layer.BlendMode);
                WriteInt32(bytes, offset + 68, layer.TrackMatteType);
                WriteInt32(bytes, offset + 72, layer.TrackMatteProviderType);
                WriteInt32(bytes, offset + 76, layer.ParentLayerIndex);
                WriteInt32(bytes, offset + 80, layer.MatteProviderLayerIndex);
                WriteInt32(bytes, offset + 84, layer.MatteConsumerLayerIndex);
                WriteInt32(bytes, offset + 88, layer.ReferencedCompositionIndex);
                WriteInt32(bytes, offset + 92, (int)layer.RenderPath);
                WriteStringReference(
                    bytes,
                    offset + 96,
                    (int)stringDataOffset,
                    layer.ReferencedAssetIdString);
            }

            for (var propertyIndex = 0; propertyIndex < properties.Count; propertyIndex++)
            {
                PropertyPlan property = properties[propertyIndex];
                int offset = (int)propertyTableOffset +
                             propertyIndex * LottiePropertyIr.PropertyRecordStride;
                WriteUInt64(bytes, offset, property.PropertyId);
                WriteStringReference(
                    bytes,
                    offset + 8,
                    (int)stringDataOffset,
                    property.JsonPointerString);
                WriteInt32(bytes, offset + 16, property.LayerIndex);
                WriteInt32(bytes, offset + 20, property.FirstKeyframe);
                WriteInt32(bytes, offset + 24, property.Keyframes.Count);
                bytes[offset + 28] = (byte)property.Kind;
                bytes[offset + 29] = (byte)property.ValueType;
                WriteUInt16(bytes, offset + 30, (ushort)property.Flags);
                WriteSingle(bytes, offset + 32, property.TimeOrigin);
                WriteSingle(bytes, offset + 36, property.TimeQuantum);
                WriteValue(bytes, offset + 40, property.ValueOrigin);
                WriteValue(bytes, offset + 56, property.ValueQuantum);
            }

            for (var keyframeIndex = 0; keyframeIndex < keyframes.Count; keyframeIndex++)
            {
                EncodedKeyframe keyframe = keyframes[keyframeIndex];
                WriteUInt16(
                    bytes,
                    (int)timeDeltaDataOffset +
                    keyframeIndex * LottiePropertyIr.TimeDeltaStride,
                    keyframe.TimeDelta);
                bytes[(int)keyframeFlagsDataOffset +
                      keyframeIndex * LottiePropertyIr.KeyframeFlagsStride] =
                    (byte)keyframe.Flags;
                int valueOffset = (int)valueDeltaDataOffset +
                                  keyframeIndex * LottiePropertyIr.ValueDeltaStride;
                WriteInt16(bytes, valueOffset, keyframe.ValueDeltaX);
                WriteInt16(bytes, valueOffset + 2, keyframe.ValueDeltaY);
                WriteInt16(bytes, valueOffset + 4, keyframe.ValueDeltaZ);
                WriteInt16(bytes, valueOffset + 6, keyframe.ValueDeltaW);
                WriteValue(
                    bytes,
                    (int)outHandleXDataOffset +
                    keyframeIndex * LottiePropertyIr.HandleStride,
                    keyframe.OutHandleX);
                WriteValue(
                    bytes,
                    (int)outHandleYDataOffset +
                    keyframeIndex * LottiePropertyIr.HandleStride,
                    keyframe.OutHandleY);
                WriteValue(
                    bytes,
                    (int)inHandleXDataOffset +
                    keyframeIndex * LottiePropertyIr.HandleStride,
                    keyframe.InHandleX);
                WriteValue(
                    bytes,
                    (int)inHandleYDataOffset +
                    keyframeIndex * LottiePropertyIr.HandleStride,
                    keyframe.InHandleY);
                int spatialOutOffset = (int)spatialOutDataOffset +
                                       keyframeIndex * LottiePropertyIr.SpatialTangentStride;
                int spatialInOffset = (int)spatialInDataOffset +
                                      keyframeIndex * LottiePropertyIr.SpatialTangentStride;
                WriteValue(bytes, spatialOutOffset, keyframe.SpatialOut);
                WriteValue(bytes, spatialInOffset, keyframe.SpatialIn);
            }

            strings.CopyTo(bytes, (int)stringDataOffset);
            if (!LottiePropertyIr.TryReadHeader(bytes, out _, out string error))
                throw new InvalidOperationException($"Lottie property IR self-validation failed: {error}");
            return bytes;
        }

        // Keeps EditMode tests on the editor-side JSON boundary without adding a Newtonsoft
        // reference to the package's existing test assembly definition.
        internal static byte[] WriteJson(string json)
        {
            if (json == null)
                throw new ArgumentNullException(nameof(json));
            JToken token = JToken.Parse(json);
            if (token is not JObject root)
                throw new FormatException("Lottie property IR input must be a JSON object.");
            return Write(root);
        }

        private static List<CompositionPlan> DiscoverCompositions(JObject root)
        {
            var compositions = new List<CompositionPlan>();
            const string rootPointer = "$";
            compositions.Add(DiscoverComposition(root, -1, rootPointer, string.Empty));

            if (root["assets"] is not JArray assets)
                return compositions;
            for (var assetIndex = 0; assetIndex < assets.Count; assetIndex++)
            {
                if (assets[assetIndex] is not JObject asset || asset["layers"] is not JArray)
                    continue;
                string pointer = AppendPointer(rootPointer, "assets");
                pointer = AppendPointer(pointer, assetIndex);
                string id = asset["id"]?.Type == JTokenType.String
                    ? asset["id"].Value<string>() ?? string.Empty
                    : string.Empty;
                compositions.Add(DiscoverComposition(asset, assetIndex, pointer, id));
            }
            return compositions;
        }

        private static CompositionPlan DiscoverComposition(
            JObject owner,
            int sourceAssetIndex,
            string pointer,
            string id)
        {
            JToken layersToken = owner["layers"];
            if (layersToken != null && layersToken.Type != JTokenType.Null &&
                layersToken is not JArray)
            {
                throw new FormatException(
                    $"Lottie property IR composition '{DisplayPointer(pointer)}' has a non-array layers field.");
            }

            var result = new CompositionPlan(sourceAssetIndex, pointer, id);
            if (layersToken is not JArray layers)
                return result;
            for (var sourceLayerIndex = 0; sourceLayerIndex < layers.Count; sourceLayerIndex++)
            {
                if (layers[sourceLayerIndex] is not JObject layer)
                {
                    throw new FormatException(
                        $"Lottie property IR layer '{DisplayPointer(AppendPointer(AppendPointer(pointer, "layers"), sourceLayerIndex))}' " +
                        "is not an object.");
                }
                result.Layers.Add(DiscoverLayer(layer, pointer, sourceLayerIndex));
            }
            return result;
        }

        private static LayerPlan DiscoverLayer(
            JObject source,
            string compositionPointer,
            int sourceArrayIndex)
        {
            string pointer = AppendPointer(
                AppendPointer(compositionPointer, "layers"),
                sourceArrayIndex);
            var layer = new LayerPlan(
                sourceArrayIndex,
                ReadOptionalInt(source, "ind"),
                ReadOptionalInt(source, "parent"),
                ReadOptionalInt(source, "ty"),
                pointer,
                source["nm"]?.Type == JTokenType.String
                    ? source["nm"].Value<string>() ?? string.Empty
                    : string.Empty,
                ReadOptionalLayerNumber(source, "ip", float.MinValue, pointer),
                ReadOptionalLayerNumber(source, "op", float.MaxValue, pointer),
                ReadOptionalLayerNumber(source, "st", 0f, pointer),
                ReadLayerStretch(source, pointer),
                ReadOptionalLayerInt(source, "bm", 0, pointer),
                ReadOptionalLayerInt(source, "tt", 0, pointer),
                ReadOptionalLayerInt(source, "td", 0, pointer),
                ReadOptionalLayerString(source, "refId", pointer));

            if (layer.OutFrame < layer.InFrame)
            {
                throw new FormatException(
                    $"Lottie layer '{DisplayPointer(pointer)}' has an out point before its in point.");
            }
            if (source["ks"] is JObject transform)
                DiscoverTransform(
                    transform,
                    AppendPointer(pointer, "ks"),
                    source.Value<int?>("ddd") == 1,
                    layer.Properties);
            else if (source["ks"] != null && source["ks"].Type != JTokenType.Null)
                throw new FormatException($"Lottie transform '{AppendPointer(pointer, "ks")}' is not an object.");

            if (source["shapes"] is JArray shapes)
                DiscoverShapeArray(shapes, AppendPointer(pointer, "shapes"), layer.Properties);
            else if (source["shapes"] != null && source["shapes"].Type != JTokenType.Null)
                throw new FormatException($"Lottie shapes '{AppendPointer(pointer, "shapes")}' is not an array.");

            if (source["masksProperties"] is JArray masks)
                DiscoverMasks(masks, AppendPointer(pointer, "masksProperties"), layer.Properties);
            else if (source["masksProperties"] != null &&
                     source["masksProperties"].Type != JTokenType.Null)
            {
                throw new FormatException(
                    $"Lottie masks '{AppendPointer(pointer, "masksProperties")}' is not an array.");
            }

            DiscoverRecognizedProperty(
                source,
                "tm",
                pointer,
                ExpectedValue.Scalar,
                LottiePropertyKind.Shape,
                false,
                0f,
                layer.Properties);
            return layer;
        }

        private static void ResolveLayerLinks(List<CompositionPlan> compositions)
        {
            var compositionsById = new Dictionary<string, int>(StringComparer.Ordinal);
            for (var compositionIndex = 1;
                 compositionIndex < compositions.Count;
                 compositionIndex++)
            {
                string id = compositions[compositionIndex].Id;
                if (!string.IsNullOrEmpty(id) && !compositionsById.ContainsKey(id))
                    compositionsById.Add(id, compositionIndex);
            }

            for (var compositionIndex = 0;
                 compositionIndex < compositions.Count;
                 compositionIndex++)
            {
                CompositionPlan composition = compositions[compositionIndex];
                var firstLayerById = new Dictionary<int, int>();
                for (var sourceLayerIndex = 0;
                     sourceLayerIndex < composition.Layers.Count;
                     sourceLayerIndex++)
                {
                    LayerPlan layer = composition.Layers[sourceLayerIndex];
                    int layerIndex = composition.FirstLayer + sourceLayerIndex;
                    if (layer.LayerId >= 0 && !firstLayerById.ContainsKey(layer.LayerId))
                        firstLayerById.Add(layer.LayerId, layerIndex);
                }

                for (var sourceLayerIndex = 0;
                     sourceLayerIndex < composition.Layers.Count;
                     sourceLayerIndex++)
                {
                    LayerPlan layer = composition.Layers[sourceLayerIndex];
                    int layerIndex = composition.FirstLayer + sourceLayerIndex;
                    if (layer.ParentLayerId >= 0 &&
                        firstLayerById.TryGetValue(layer.ParentLayerId, out int parentLayerIndex))
                    {
                        if (parentLayerIndex == layerIndex)
                        {
                            throw new FormatException(
                                $"Lottie layer '{DisplayPointer(layer.JsonPointer)}' cannot parent itself.");
                        }
                        layer.ParentLayerIndex = parentLayerIndex;
                    }

                    if (layer.LayerType == 0 &&
                        !string.IsNullOrEmpty(layer.ReferencedAssetId) &&
                        compositionsById.TryGetValue(
                            layer.ReferencedAssetId,
                            out int referencedCompositionIndex))
                    {
                        layer.ReferencedCompositionIndex = referencedCompositionIndex;
                    }

                    if (sourceLayerIndex > 0)
                    {
                        LayerPlan previousLayer = composition.Layers[sourceLayerIndex - 1];
                        if (layer.TrackMatteType != 0 || previousLayer.TrackMatteProviderType != 0)
                            layer.MatteProviderLayerIndex = layerIndex - 1;
                    }

                    if (sourceLayerIndex + 1 < composition.Layers.Count)
                    {
                        LayerPlan nextLayer = composition.Layers[sourceLayerIndex + 1];
                        if (layer.TrackMatteProviderType != 0 || nextLayer.TrackMatteType != 0)
                            layer.MatteConsumerLayerIndex = layerIndex + 1;
                    }
                }
            }
        }

        private static void DiscoverTransform(
            JObject transform,
            string pointer,
            bool threeDimensional,
            List<PropertyPlan> destination)
        {
            ExpectedValue vectorExpected = threeDimensional
                ? ExpectedValue.Float3
                : ExpectedValue.Float2;
            DiscoverRecognizedProperty(
                transform,
                "a",
                pointer,
                vectorExpected,
                LottiePropertyKind.Transform,
                true,
                0f,
                destination);

            if (transform["p"] is JObject position &&
                IsSeparatedPosition(position))
            {
                string positionPointer = AppendPointer(pointer, "p");
                DiscoverRecognizedProperty(
                    position,
                    "x",
                    positionPointer,
                    ExpectedValue.Scalar,
                    LottiePropertyKind.Transform,
                    false,
                    0f,
                    destination);
                DiscoverRecognizedProperty(
                    position,
                    "y",
                    positionPointer,
                    ExpectedValue.Scalar,
                    LottiePropertyKind.Transform,
                    false,
                    0f,
                    destination);
                DiscoverRecognizedProperty(
                    position,
                    "z",
                    positionPointer,
                    ExpectedValue.Scalar,
                    LottiePropertyKind.Transform,
                    false,
                    0f,
                    destination);
            }
            else
            {
                DiscoverRecognizedProperty(
                    transform,
                    "p",
                    pointer,
                    vectorExpected,
                    LottiePropertyKind.Transform,
                    true,
                    0f,
                    destination);
            }

            DiscoverRecognizedProperty(
                transform,
                "s",
                pointer,
                vectorExpected,
                LottiePropertyKind.Transform,
                false,
                100f,
                destination);
            string[] scalarFields = { "r", "rz", "sk", "sa" };
            for (var index = 0; index < scalarFields.Length; index++)
            {
                DiscoverRecognizedProperty(
                    transform,
                    scalarFields[index],
                    pointer,
                    ExpectedValue.Scalar,
                    LottiePropertyKind.Transform,
                    false,
                    0f,
                    destination);
            }
            DiscoverRecognizedProperty(
                transform,
                "o",
                pointer,
                ExpectedValue.Scalar,
                LottiePropertyKind.Opacity,
                false,
                0f,
                destination);
        }

        private static void DiscoverShapeArray(
            JArray shapes,
            string pointer,
            List<PropertyPlan> destination)
        {
            for (var index = 0; index < shapes.Count; index++)
            {
                if (shapes[index] is not JObject shape)
                    continue;
                DiscoverShapeObject(shape, AppendPointer(pointer, index), destination);
            }
        }

        private static void DiscoverShapeObject(
            JObject shape,
            string pointer,
            List<PropertyPlan> destination,
            bool repeaterTransform = false)
        {
            string shapeType = shape["ty"]?.Type == JTokenType.String
                ? shape["ty"].Value<string>()
                : string.Empty;
            if (string.Equals(shapeType, "tr", StringComparison.Ordinal))
            {
                DiscoverTransform(shape, pointer, false, destination);
                return;
            }
            if (string.Equals(shapeType, "sh", StringComparison.Ordinal))
                return;

            foreach (JProperty field in shape.Properties())
            {
                if (field.Name is "ty" or "nm" or "mn" or "ix" or "hd" or "np" or "cix" ||
                    string.Equals(field.Name, "g", StringComparison.Ordinal))
                {
                    continue;
                }

                string childPointer = AppendPointer(pointer, field.Name);
                if (field.Value is JObject childObject)
                {
                    if (LooksLikePropertyWrapper(childObject))
                    {
                        if (TryInferShapeProperty(
                                childObject,
                                childPointer,
                                field.Name,
                                shapeType,
                                repeaterTransform && field.Name == "a",
                                out PropertyPlan property))
                        {
                            AddUnique(destination, property);
                        }
                        continue;
                    }
                    DiscoverShapeObject(
                        childObject,
                        childPointer,
                        destination,
                        shapeType == "rp" && field.Name == "tr");
                }
                else if (field.Value is JArray children)
                {
                    DiscoverShapeChildren(children, childPointer, destination);
                }
            }
        }

        private static void DiscoverShapeChildren(
            JArray children,
            string pointer,
            List<PropertyPlan> destination)
        {
            for (var index = 0; index < children.Count; index++)
            {
                if (children[index] is not JObject child)
                    continue;
                string childPointer = AppendPointer(pointer, index);
                if (LooksLikePropertyWrapper(child))
                {
                    if (TryInferShapeProperty(
                            child,
                            childPointer,
                            string.Empty,
                            string.Empty,
                            false,
                            out PropertyPlan property))
                    {
                        AddUnique(destination, property);
                    }
                }
                else
                {
                    DiscoverShapeObject(child, childPointer, destination);
                }
            }
        }

        private static void DiscoverMasks(
            JArray masks,
            string pointer,
            List<PropertyPlan> destination)
        {
            for (var maskIndex = 0; maskIndex < masks.Count; maskIndex++)
            {
                if (masks[maskIndex] is not JObject mask)
                    continue;
                string maskPointer = AppendPointer(pointer, maskIndex);
                DiscoverRecognizedProperty(
                    mask,
                    "o",
                    maskPointer,
                    ExpectedValue.Scalar,
                    LottiePropertyKind.Opacity,
                    false,
                    0f,
                    destination);
                DiscoverRecognizedProperty(
                    mask,
                    "x",
                    maskPointer,
                    ExpectedValue.Scalar,
                    LottiePropertyKind.Shape,
                    false,
                    0f,
                    destination);
            }
        }

        private static bool TryInferShapeProperty(
            JObject wrapper,
            string pointer,
            string fieldName,
            string ownerType,
            bool spatialAnchor,
            out PropertyPlan property)
        {
            ExpectedValue expected;
            LottiePropertyKind kind;
            var spatial = false;
            var canonicalThird = string.Equals(fieldName, "s", StringComparison.Ordinal) ? 100f : 0f;
            if (fieldName is "c" or "fc" or "sc")
            {
                expected = ExpectedValue.Color;
                kind = LottiePropertyKind.Color;
            }
            else if (string.Equals(fieldName, "o", StringComparison.Ordinal) &&
                     !string.Equals(ownerType, "tm", StringComparison.Ordinal))
            {
                expected = ExpectedValue.Scalar;
                kind = LottiePropertyKind.Opacity;
            }
            else
            {
                expected = ExpectedValue.Infer;
                kind = LottiePropertyKind.Shape;
                bool gradientPosition =
                    (ownerType is "gf" or "gs") &&
                    (fieldName is "s" or "e");
                spatial = string.Equals(fieldName, "p", StringComparison.Ordinal) ||
                    spatialAnchor || gradientPosition;
            }

            property = CreateProperty(
                wrapper,
                pointer,
                expected,
                kind,
                spatial,
                canonicalThird);
            return property != null;
        }

        private static void DiscoverRecognizedProperty(
            JObject owner,
            string fieldName,
            string ownerPointer,
            ExpectedValue expected,
            LottiePropertyKind kind,
            bool spatial,
            float canonicalThird,
            List<PropertyPlan> destination)
        {
            JToken token = owner[fieldName];
            if (token == null || token.Type is JTokenType.Null or JTokenType.Undefined)
                return;
            string pointer = AppendPointer(ownerPointer, fieldName);
            if (token is not JObject wrapper || !LooksLikePropertyWrapper(wrapper))
            {
                throw new FormatException(
                    $"Lottie property '{pointer}' is not an animatable property object with a k field.");
            }
            PropertyPlan property = CreateProperty(
                wrapper,
                pointer,
                expected,
                kind,
                spatial,
                canonicalThird);
            if (property == null)
            {
                throw new FormatException(
                    $"Lottie property '{pointer}' is not a supported finite " +
                    $"{DescribeExpected(expected)} value.");
            }
            AddUnique(destination, property);
        }

        private static PropertyPlan CreateProperty(
            JObject wrapper,
            string pointer,
            ExpectedValue expected,
            LottiePropertyKind kind,
            bool spatialAllowed,
            float canonicalThird)
        {
            JToken valueToken = wrapper["k"];
            if (valueToken == null)
                return null;

            bool animated = IsAnimated(wrapper, pointer, valueToken);
            if (!animated)
            {
                if (!TryReadValue(
                        valueToken,
                        expected,
                        canonicalThird,
                        null,
                        out Value value))
                {
                    return null;
                }
                byte[] pathBytes = EncodePath(pointer);
                return new PropertyPlan(
                    pointer,
                    pathBytes,
                    kind,
                    value.ValueType,
                    LottiePropertyRecordFlags.Static,
                    0f,
                    0f,
                    value.Data,
                    default,
                    new List<EncodedKeyframe>());
            }

            if (valueToken is not JArray keyframeTokens || keyframeTokens.Count == 0)
            {
                throw new FormatException(
                    $"Animated Lottie property '{pointer}' does not contain a non-empty keyframe array.");
            }
            var sourceKeyframes = new List<SourceKeyframe>(keyframeTokens.Count);
            Value? previousEnd = null;
            LottiePropertyValueType? stableType = null;
            float previousTime = 0f;
            var usesSpatialTangents = false;
            for (var keyframeIndex = 0; keyframeIndex < keyframeTokens.Count; keyframeIndex++)
            {
                if (keyframeTokens[keyframeIndex] is not JObject keyframe)
                {
                    throw new FormatException(
                        $"Lottie property '{pointer}' keyframe {keyframeIndex} is not an object.");
                }
                float time = ReadRequiredFiniteNumber(keyframe["t"], pointer, keyframeIndex, "t");
                if (keyframeIndex > 0 && time <= previousTime)
                {
                    throw new FormatException(
                        $"Lottie property '{pointer}' keyframe times are not strictly increasing at " +
                        $"keyframe {keyframeIndex}.");
                }

                Value current;
                if (keyframe["s"] != null)
                {
                    if (!TryReadValue(
                            keyframe["s"],
                            expected,
                            canonicalThird,
                            stableType,
                            out current))
                    {
                        throw new FormatException(
                            $"Lottie property '{pointer}' keyframe {keyframeIndex} has an unsupported s value.");
                    }
                }
                else if (keyframeIndex == keyframeTokens.Count - 1 && previousEnd.HasValue)
                {
                    current = previousEnd.Value;
                }
                else
                {
                    throw new FormatException(
                        $"Lottie property '{pointer}' keyframe {keyframeIndex} has no start value.");
                }

                stableType ??= current.ValueType;
                previousEnd = null;
                if (keyframe["e"] != null)
                {
                    if (!TryReadValue(
                            keyframe["e"],
                            expected,
                            canonicalThird,
                            stableType,
                            out Value end))
                    {
                        throw new FormatException(
                            $"Lottie property '{pointer}' keyframe {keyframeIndex} has an unsupported e value.");
                    }
                    previousEnd = end;
                }

                int components = (int)stableType.Value;
                JObject outHandle = ReadHandleObject(keyframe["o"], "o", pointer, keyframeIndex);
                JObject inHandle = ReadHandleObject(keyframe["i"], "i", pointer, keyframeIndex);
                ValueData outX = ReadHandle(outHandle, "x", components, 1f / 3f, pointer, keyframeIndex);
                ValueData outY = ReadHandle(outHandle, "y", components, 1f / 3f, pointer, keyframeIndex);
                ValueData inX = ReadHandle(inHandle, "x", components, 2f / 3f, pointer, keyframeIndex);
                ValueData inY = ReadHandle(inHandle, "y", components, 2f / 3f, pointer, keyframeIndex);
                byte hold = ReadHold(keyframe["h"], pointer, keyframeIndex);
                ValueData spatialOut = default;
                ValueData spatialIn = default;
                bool hasSpatialOut = keyframe["to"] != null;
                bool hasSpatialIn = keyframe["ti"] != null;
                bool hasSpatial = hasSpatialOut || hasSpatialIn;
                if (hasSpatial && (!spatialAllowed ||
                    stableType is not (LottiePropertyValueType.Float2 or
                        LottiePropertyValueType.Float3)))
                {
                    throw new FormatException(
                        $"Lottie property '{pointer}' keyframe {keyframeIndex} has spatial tangents " +
                        "on a non-position vector property.");
                }
                if (keyframe["to"] != null &&
                    !TryReadSpatialTangent(keyframe["to"], stableType.Value, out spatialOut))
                {
                    throw new FormatException(
                        $"Lottie property '{pointer}' keyframe {keyframeIndex} has an invalid to tangent.");
                }
                if (keyframe["ti"] != null &&
                    !TryReadSpatialTangent(keyframe["ti"], stableType.Value, out spatialIn))
                {
                    throw new FormatException(
                        $"Lottie property '{pointer}' keyframe {keyframeIndex} has an invalid ti tangent.");
                }
                usesSpatialTangents |= hasSpatial;
                sourceKeyframes.Add(new SourceKeyframe(
                    time,
                    current.Data,
                    hold,
                    outX,
                    outY,
                    inX,
                    inY,
                    spatialOut,
                    spatialIn,
                    hasSpatialOut,
                    hasSpatialIn));
                previousTime = time;
            }

            EncodeKeyframes(
                pointer,
                stableType.Value,
                sourceKeyframes,
                out float timeOrigin,
                out float timeQuantum,
                out ValueData valueOrigin,
                out ValueData valueQuantum,
                out List<EncodedKeyframe> encoded);
            LottiePropertyRecordFlags flags = usesSpatialTangents
                ? LottiePropertyRecordFlags.SpatialTangents
                : LottiePropertyRecordFlags.None;
            return new PropertyPlan(
                pointer,
                EncodePath(pointer),
                kind,
                stableType.Value,
                flags,
                timeOrigin,
                timeQuantum,
                valueOrigin,
                valueQuantum,
                encoded);
        }

        private static void EncodeKeyframes(
            string pointer,
            LottiePropertyValueType valueType,
            List<SourceKeyframe> source,
            out float timeOrigin,
            out float timeQuantum,
            out ValueData valueOrigin,
            out ValueData valueQuantum,
            out List<EncodedKeyframe> encoded)
        {
            timeOrigin = source[0].Time;
            double maximumTimeDelta = 0d;
            for (var index = 1; index < source.Count; index++)
                maximumTimeDelta = Math.Max(maximumTimeDelta, source[index].Time - (double)source[index - 1].Time);
            timeQuantum = source.Count == 1
                ? 0f
                : CheckedPositiveFloat(
                    maximumTimeDelta / TimeQuantizationDivisor,
                    pointer,
                    "time quantum");

            valueOrigin = source[0].Value;
            int components = (int)valueType;
            var maximumValueDelta = new double[4];
            for (var index = 1; index < source.Count; index++)
            {
                for (var component = 0; component < components; component++)
                {
                    maximumValueDelta[component] = Math.Max(
                        maximumValueDelta[component],
                        Math.Abs(source[index].Value[component] -
                                 (double)source[index - 1].Value[component]));
                }
            }
            valueQuantum = default;
            for (var component = 0; component < components; component++)
            {
                if (maximumValueDelta[component] != 0d)
                {
                    valueQuantum[component] = CheckedPositiveFloat(
                        maximumValueDelta[component] / ValueQuantizationDivisor,
                        pointer,
                        $"value quantum lane {component}");
                }
            }

            encoded = new List<EncodedKeyframe>(source.Count);
            long previousTimeCode = 0;
            var previousValueCodes = new long[4];
            for (var index = 0; index < source.Count; index++)
            {
                ushort timeDelta = 0;
                var delta = new short[4];
                if (index > 0)
                {
                    long timeCode = QuantizeAbsolute(
                        (source[index].Time - (double)timeOrigin) / timeQuantum,
                        pointer,
                        $"time code {index}");
                    long quantizedTimeDelta = timeCode - previousTimeCode;
                    if (timeCode > uint.MaxValue ||
                        quantizedTimeDelta <= 0 || quantizedTimeDelta > MaximumTimeDelta)
                    {
                        throw new FormatException(
                            $"Lottie property '{pointer}' time code {index} exceeds its " +
                            "delta-quantized range.");
                    }
                    timeDelta = (ushort)quantizedTimeDelta;
                    previousTimeCode = timeCode;
                    for (var component = 0; component < components; component++)
                    {
                        if (valueQuantum[component] == 0f)
                            continue;
                        long valueCode = QuantizeAbsolute(
                            (source[index].Value[component] -
                             (double)valueOrigin[component]) /
                            valueQuantum[component],
                            pointer,
                            $"value code {index}, lane {component}");
                        long quantizedValueDelta = valueCode - previousValueCodes[component];
                        if (valueCode < int.MinValue || valueCode > int.MaxValue ||
                            quantizedValueDelta < -MaximumValueDelta ||
                            quantizedValueDelta > MaximumValueDelta)
                        {
                            throw new FormatException(
                                $"Lottie property '{pointer}' value code {index}, lane {component} " +
                                "exceeds its delta-quantized range.");
                        }
                        delta[component] = (short)quantizedValueDelta;
                        previousValueCodes[component] = valueCode;
                    }
                }
                SourceKeyframe keyframe = source[index];
                var keyframeFlags = LottiePropertyKeyframeFlags.None;
                if (keyframe.Hold != 0)
                    keyframeFlags |= LottiePropertyKeyframeFlags.Hold;
                if (keyframe.HasSpatialOut)
                    keyframeFlags |= LottiePropertyKeyframeFlags.SpatialOutPresent;
                if (keyframe.HasSpatialIn)
                    keyframeFlags |= LottiePropertyKeyframeFlags.SpatialInPresent;
                encoded.Add(new EncodedKeyframe(
                    timeDelta,
                    keyframeFlags,
                    delta[0],
                    delta[1],
                    delta[2],
                    delta[3],
                    keyframe.OutHandleX,
                    keyframe.OutHandleY,
                    keyframe.InHandleX,
                    keyframe.InHandleY,
                    keyframe.SpatialOut,
                    keyframe.SpatialIn));
            }
        }

        private static bool IsAnimated(JObject wrapper, string pointer, JToken valueToken)
        {
            var animated = false;
            if (wrapper["a"] != null)
            {
                if (!TryReadExactInt(wrapper["a"], out int animatedValue) ||
                    animatedValue is not (0 or 1))
                {
                    throw new FormatException($"Lottie property '{pointer}' has an invalid a flag.");
                }
                animated = animatedValue == 1;
            }
            if (valueToken is JArray values && values.Count > 0 && values[0] is JObject first &&
                (first["t"] != null || first["s"] != null || first["e"] != null))
            {
                animated = true;
            }
            return animated;
        }

        private static bool TryReadValue(
            JToken token,
            ExpectedValue expected,
            float canonicalThird,
            LottiePropertyValueType? stableType,
            out Value value)
        {
            value = default;
            if (!TryReadNumericLanes(token, out float[] lanes))
                return false;

            if (stableType.HasValue)
            {
                switch (stableType.Value)
                {
                    case LottiePropertyValueType.Scalar:
                        if (lanes.Length != 1)
                            return false;
                        value = new Value(stableType.Value, new ValueData(lanes[0], 0f, 0f, 0f));
                        return true;
                    case LottiePropertyValueType.Float2:
                        if (lanes.Length == 3 && lanes[2] == canonicalThird)
                            Array.Resize(ref lanes, 2);
                        if (lanes.Length != 2)
                            return false;
                        value = new Value(stableType.Value, new ValueData(lanes[0], lanes[1], 0f, 0f));
                        return true;
                    case LottiePropertyValueType.Float3:
                        if (lanes.Length == 2)
                        {
                            value = new Value(
                                stableType.Value,
                                new ValueData(lanes[0], lanes[1], canonicalThird, 0f));
                            return true;
                        }
                        if (lanes.Length != 3)
                            return false;
                        value = new Value(
                            stableType.Value,
                            new ValueData(lanes[0], lanes[1], lanes[2], 0f));
                        return true;
                    case LottiePropertyValueType.Float4:
                        if (expected == ExpectedValue.Color && lanes.Length == 3)
                        {
                            value = new Value(
                                stableType.Value,
                                new ValueData(lanes[0], lanes[1], lanes[2], 1f));
                            return true;
                        }
                        if (lanes.Length != 4)
                            return false;
                        value = new Value(
                            stableType.Value,
                            new ValueData(lanes[0], lanes[1], lanes[2], lanes[3]));
                        return true;
                    default:
                        return false;
                }
            }

            switch (expected)
            {
                case ExpectedValue.Scalar:
                    if (lanes.Length != 1)
                        return false;
                    value = new Value(
                        LottiePropertyValueType.Scalar,
                        new ValueData(lanes[0], 0f, 0f, 0f));
                    return true;
                case ExpectedValue.Float2:
                    if (lanes.Length == 3 && lanes[2] == canonicalThird)
                        Array.Resize(ref lanes, 2);
                    if (lanes.Length != 2)
                        return false;
                    value = new Value(
                        LottiePropertyValueType.Float2,
                        new ValueData(lanes[0], lanes[1], 0f, 0f));
                    return true;
                case ExpectedValue.Float3:
                    if (lanes.Length == 2)
                    {
                        value = new Value(
                            LottiePropertyValueType.Float3,
                            new ValueData(lanes[0], lanes[1], canonicalThird, 0f));
                        return true;
                    }
                    if (lanes.Length != 3)
                        return false;
                    value = new Value(
                        LottiePropertyValueType.Float3,
                        new ValueData(lanes[0], lanes[1], lanes[2], 0f));
                    return true;
                case ExpectedValue.Color:
                    if (lanes.Length == 3)
                    {
                        value = new Value(
                            LottiePropertyValueType.Float4,
                            new ValueData(lanes[0], lanes[1], lanes[2], 1f));
                        return true;
                    }
                    if (lanes.Length == 4)
                    {
                        value = new Value(
                            LottiePropertyValueType.Float4,
                            new ValueData(lanes[0], lanes[1], lanes[2], lanes[3]));
                        return true;
                    }
                    return false;
                case ExpectedValue.Infer:
                    if (lanes.Length == 1)
                    {
                        value = new Value(
                            LottiePropertyValueType.Scalar,
                            new ValueData(lanes[0], 0f, 0f, 0f));
                        return true;
                    }
                    if (lanes.Length == 2 || lanes.Length == 3 && lanes[2] == canonicalThird)
                    {
                        value = new Value(
                            LottiePropertyValueType.Float2,
                            new ValueData(lanes[0], lanes[1], 0f, 0f));
                        return true;
                    }
                    if (lanes.Length == 3)
                    {
                        value = new Value(
                            LottiePropertyValueType.Float3,
                            new ValueData(lanes[0], lanes[1], lanes[2], 0f));
                        return true;
                    }
                    if (lanes.Length == 4)
                    {
                        value = new Value(
                            LottiePropertyValueType.Float4,
                            new ValueData(lanes[0], lanes[1], lanes[2], lanes[3]));
                        return true;
                    }
                    return false;
                default:
                    return false;
            }
        }

        private static bool TryReadNumericLanes(JToken token, out float[] values)
        {
            if (TryReadFiniteNumber(token, out float scalar))
            {
                values = new[] { scalar };
                return true;
            }
            if (token is not JArray array || array.Count == 0 || array.Count > 4)
            {
                values = null;
                return false;
            }
            values = new float[array.Count];
            for (var index = 0; index < array.Count; index++)
            {
                if (!TryReadFiniteNumber(array[index], out values[index]))
                {
                    values = null;
                    return false;
                }
            }
            return true;
        }

        private static ValueData ReadHandle(
            JObject handle,
            string fieldName,
            int components,
            float fallback,
            string pointer,
            int keyframeIndex)
        {
            if (handle == null || handle[fieldName] == null)
                return new ValueData(fallback, fallback, fallback, fallback);
            if (!TryReadNumericLanes(handle[fieldName], out float[] lanes))
            {
                throw new FormatException(
                    $"Lottie property '{pointer}' keyframe {keyframeIndex} has an invalid " +
                    $"{fieldName} easing handle.");
            }
            var result = default(ValueData);
            for (var component = 0; component < 4; component++)
            {
                int sourceComponent = Math.Min(component, Math.Min(components, lanes.Length) - 1);
                result[component] = lanes[sourceComponent];
            }
            return result;
        }

        private static JObject ReadHandleObject(
            JToken token,
            string fieldName,
            string pointer,
            int keyframeIndex)
        {
            if (token == null || token.Type is JTokenType.Null or JTokenType.Undefined)
                return null;
            if (token is JObject handle)
                return handle;
            throw new FormatException(
                $"Lottie property '{pointer}' keyframe {keyframeIndex} has a non-object " +
                $"{fieldName} easing handle.");
        }

        private static byte ReadHold(JToken token, string pointer, int keyframeIndex)
        {
            if (token == null)
                return 0;
            if (!TryReadExactInt(token, out int value) || value is not (0 or 1))
            {
                throw new FormatException(
                    $"Lottie property '{pointer}' keyframe {keyframeIndex} has an invalid hold flag.");
            }
            return (byte)value;
        }

        private static bool TryReadSpatialTangent(
            JToken token,
            LottiePropertyValueType valueType,
            out ValueData value)
        {
            value = default;
            if (!TryReadNumericLanes(token, out float[] lanes))
                return false;
            if (valueType == LottiePropertyValueType.Float2)
            {
                if (lanes.Length == 3 && lanes[2] == 0f)
                    Array.Resize(ref lanes, 2);
                if (lanes.Length != 2)
                    return false;
                value = new ValueData(lanes[0], lanes[1], 0f, 0f);
                return true;
            }
            if (valueType == LottiePropertyValueType.Float3 && lanes.Length is 2 or 3)
            {
                value = new ValueData(
                    lanes[0],
                    lanes[1],
                    lanes.Length == 3 ? lanes[2] : 0f,
                    0f);
                return true;
            }
            return false;
        }

        private static float ReadRequiredFiniteNumber(
            JToken token,
            string pointer,
            int keyframeIndex,
            string fieldName)
        {
            if (!TryReadFiniteNumber(token, out float value))
            {
                throw new FormatException(
                    $"Lottie property '{pointer}' keyframe {keyframeIndex} has an invalid " +
                    $"{fieldName} value.");
            }
            return value;
        }

        private static bool TryReadFiniteNumber(JToken token, out float value)
        {
            value = 0f;
            if (token == null || token.Type is not (JTokenType.Integer or JTokenType.Float))
                return false;
            double source = token.Value<double>();
            if (double.IsNaN(source) || double.IsInfinity(source) ||
                source < -float.MaxValue || source > float.MaxValue)
            {
                return false;
            }
            value = (float)source;
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static bool TryReadExactInt(JToken token, out int value)
        {
            value = 0;
            if (token == null || token.Type is not (JTokenType.Integer or JTokenType.Float))
                return false;
            double source = token.Value<double>();
            if (double.IsNaN(source) || double.IsInfinity(source) ||
                source < int.MinValue || source > int.MaxValue || source != Math.Truncate(source))
            {
                return false;
            }
            value = (int)source;
            return true;
        }

        private static int ReadOptionalInt(JObject owner, string fieldName)
        {
            return TryReadExactInt(owner[fieldName], out int value) ? value : -1;
        }

        private static float ReadOptionalLayerNumber(
            JObject owner,
            string fieldName,
            float defaultValue,
            string pointer)
        {
            JToken token = owner[fieldName];
            if (token == null || token.Type == JTokenType.Null)
                return defaultValue;
            if (!TryReadFiniteNumber(token, out float value))
            {
                throw new FormatException(
                    $"Lottie layer '{DisplayPointer(pointer)}' has an invalid {fieldName} value.");
            }
            return value;
        }

        private static float ReadLayerStretch(JObject owner, string pointer)
        {
            float stretch = ReadOptionalLayerNumber(owner, "sr", 1f, pointer);
            if (stretch == 0f)
            {
                throw new FormatException(
                    $"Lottie layer '{DisplayPointer(pointer)}' has an invalid sr value.");
            }
            return stretch;
        }

        private static int ReadOptionalLayerInt(
            JObject owner,
            string fieldName,
            int defaultValue,
            string pointer)
        {
            JToken token = owner[fieldName];
            if (token == null || token.Type == JTokenType.Null)
                return defaultValue;
            if (!TryReadExactInt(token, out int value) || value < 0)
            {
                throw new FormatException(
                    $"Lottie layer '{DisplayPointer(pointer)}' has an invalid {fieldName} value.");
            }
            return value;
        }

        private static string ReadOptionalLayerString(
            JObject owner,
            string fieldName,
            string pointer)
        {
            JToken token = owner[fieldName];
            if (token == null || token.Type == JTokenType.Null)
                return string.Empty;
            if (token.Type != JTokenType.String)
            {
                throw new FormatException(
                    $"Lottie layer '{DisplayPointer(pointer)}' has a non-string {fieldName} value.");
            }
            return token.Value<string>() ?? string.Empty;
        }

        private static bool IsSeparatedPosition(JObject position)
        {
            JToken separated = position["s"];
            if (separated?.Type == JTokenType.Boolean)
                return separated.Value<bool>();
            return TryReadExactInt(separated, out int value) && value == 1;
        }

        private static bool LooksLikePropertyWrapper(JObject value)
        {
            return value["k"] != null;
        }

        private static void AddUnique(List<PropertyPlan> properties, PropertyPlan property)
        {
            for (var index = 0; index < properties.Count; index++)
            {
                if (string.Equals(
                        properties[index].JsonPointer,
                        property.JsonPointer,
                        StringComparison.Ordinal))
                {
                    return;
                }
            }
            properties.Add(property);
        }

        private static string AppendPointer(string parent, string segment)
        {
            return parent + "/" + EscapePointerSegment(segment);
        }

        private static string AppendPointer(string parent, int index)
        {
            return AppendPointer(parent, index.ToString(CultureInfo.InvariantCulture));
        }

        internal static string EscapePointerSegment(string segment)
        {
            if (segment == null)
                throw new ArgumentNullException(nameof(segment));
            return segment.Replace("~", "~0").Replace("/", "~1");
        }

        private static string DisplayPointer(string pointer)
        {
            return pointer;
        }

        private static byte[] EncodePath(string pointer)
        {
            try
            {
                return StrictUtf8.GetBytes(pointer);
            }
            catch (EncoderFallbackException exception)
            {
                throw new FormatException(
                    $"Lottie property path '{pointer}' is not valid Unicode.",
                    exception);
            }
        }

        private static string DescribeExpected(ExpectedValue expected)
        {
            return expected switch
            {
                ExpectedValue.Scalar => "scalar",
                ExpectedValue.Float2 => "float2",
                ExpectedValue.Float3 => "float3",
                ExpectedValue.Color => "float4 color",
                _ => "scalar, float2, float3, or float4"
            };
        }

        private static float CheckedPositiveFloat(double value, string pointer, string label)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) ||
                value <= 0d || value > float.MaxValue)
            {
                throw new FormatException(
                    $"Lottie property '{pointer}' has an invalid {label}.");
            }
            float converted = (float)value;
            if (converted <= 0f || float.IsInfinity(converted))
            {
                throw new FormatException(
                    $"Lottie property '{pointer}' has an unrepresentable {label}.");
            }
            return converted;
        }

        private static long QuantizeAbsolute(double value, string pointer, string label)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) ||
                value <= long.MinValue || value >= long.MaxValue)
            {
                throw new FormatException(
                    $"Lottie property '{pointer}' has an unrepresentable {label}.");
            }
            return checked((long)Math.Round(value, MidpointRounding.AwayFromZero));
        }

        private static long Align(long value, int alignment)
        {
            return (value + alignment - 1) / alignment * alignment;
        }

        private static void WriteHeader(
            byte[] bytes,
            int compositionCount,
            int layerCount,
            int propertyCount,
            int keyframeCount,
            int stringByteCount,
            int compositionTableOffset,
            int layerTableOffset,
            int propertyTableOffset,
            int timeDeltaDataOffset,
            int keyframeFlagsDataOffset,
            int valueDeltaDataOffset,
            int outHandleXDataOffset,
            int outHandleYDataOffset,
            int inHandleXDataOffset,
            int inHandleYDataOffset,
            int spatialOutDataOffset,
            int spatialInDataOffset,
            int stringDataOffset,
            int totalLength)
        {
            WriteUInt32(bytes, 0, LottiePropertyIr.Magic);
            WriteInt32(bytes, 4, LottiePropertyIr.CurrentVersion);
            WriteInt32(bytes, 8, LottiePropertyIr.HeaderSize);
            WriteInt32(bytes, 12, compositionCount);
            WriteInt32(bytes, 16, layerCount);
            WriteInt32(bytes, 20, propertyCount);
            WriteInt32(bytes, 24, keyframeCount);
            WriteInt32(bytes, 28, stringByteCount);
            WriteInt32(bytes, 32, compositionTableOffset);
            WriteInt32(bytes, 36, layerTableOffset);
            WriteInt32(bytes, 40, propertyTableOffset);
            WriteInt32(bytes, 44, timeDeltaDataOffset);
            WriteInt32(bytes, 48, keyframeFlagsDataOffset);
            WriteInt32(bytes, 52, valueDeltaDataOffset);
            WriteInt32(bytes, 56, outHandleXDataOffset);
            WriteInt32(bytes, 60, outHandleYDataOffset);
            WriteInt32(bytes, 64, inHandleXDataOffset);
            WriteInt32(bytes, 68, inHandleYDataOffset);
            WriteInt32(bytes, 72, spatialOutDataOffset);
            WriteInt32(bytes, 76, spatialInDataOffset);
            WriteInt32(bytes, 80, stringDataOffset);
            WriteInt32(bytes, 84, LottiePropertyIr.CompositionRecordStride);
            WriteInt32(bytes, 88, LottiePropertyIr.LayerRecordStride);
            WriteInt32(bytes, 92, LottiePropertyIr.PropertyRecordStride);
            WriteInt32(bytes, 96, LottiePropertyIr.TimeDeltaStride);
            WriteInt32(bytes, 100, LottiePropertyIr.KeyframeFlagsStride);
            WriteInt32(bytes, 104, LottiePropertyIr.ValueDeltaStride);
            WriteInt32(bytes, 108, LottiePropertyIr.HandleStride);
            WriteInt32(bytes, 112, LottiePropertyIr.SpatialTangentStride);
            WriteInt32(bytes, 116, totalLength);
        }

        private static void WriteStringReference(
            byte[] bytes,
            int offset,
            int stringDataOffset,
            StringReference reference)
        {
            WriteInt32(bytes, offset, stringDataOffset + reference.RelativeOffset);
            WriteInt32(bytes, offset + 4, reference.Length);
        }

        private static void WriteValue(byte[] bytes, int offset, ValueData value)
        {
            WriteSingle(bytes, offset, value.X);
            WriteSingle(bytes, offset + 4, value.Y);
            WriteSingle(bytes, offset + 8, value.Z);
            WriteSingle(bytes, offset + 12, value.W);
        }

        private static void WriteInt16(byte[] bytes, int offset, short value)
        {
            WriteUInt16(bytes, offset, unchecked((ushort)value));
        }

        private static void WriteUInt16(byte[] bytes, int offset, ushort value)
        {
            bytes[offset] = (byte)value;
            bytes[offset + 1] = (byte)(value >> 8);
        }

        private static void WriteInt32(byte[] bytes, int offset, int value)
        {
            WriteUInt32(bytes, offset, unchecked((uint)value));
        }

        private static void WriteUInt64(byte[] bytes, int offset, ulong value)
        {
            WriteUInt32(bytes, offset, (uint)value);
            WriteUInt32(bytes, offset + 4, (uint)(value >> 32));
        }

        private static void WriteSingle(byte[] bytes, int offset, float value)
        {
            WriteUInt32(bytes, offset, LottiePropertyIr.SingleToUInt32(value));
        }

        private static void WriteUInt32(byte[] bytes, int offset, uint value)
        {
            bytes[offset] = (byte)value;
            bytes[offset + 1] = (byte)(value >> 8);
            bytes[offset + 2] = (byte)(value >> 16);
            bytes[offset + 3] = (byte)(value >> 24);
        }

        private enum ExpectedValue
        {
            Scalar,
            Float2,
            Float3,
            Color,
            Infer
        }

        private sealed class CompositionPlan
        {
            internal readonly int SourceAssetIndex;
            internal readonly string JsonPointer;
            internal readonly string Id;
            internal readonly List<LayerPlan> Layers = new List<LayerPlan>();
            internal int FirstLayer;
            internal RenderPath RenderPath;
            internal StringReference JsonPointerString;
            internal StringReference IdString;

            internal CompositionPlan(int sourceAssetIndex, string jsonPointer, string id)
            {
                SourceAssetIndex = sourceAssetIndex;
                JsonPointer = jsonPointer;
                Id = id;
            }
        }

        private sealed class LayerPlan
        {
            internal readonly int SourceArrayIndex;
            internal readonly int LayerId;
            internal readonly int ParentLayerId;
            internal readonly int LayerType;
            internal readonly string JsonPointer;
            internal readonly string Name;
            internal readonly float InFrame;
            internal readonly float OutFrame;
            internal readonly float StartFrame;
            internal readonly float Stretch;
            internal readonly int BlendMode;
            internal readonly int TrackMatteType;
            internal readonly int TrackMatteProviderType;
            internal readonly string ReferencedAssetId;
            internal readonly List<PropertyPlan> Properties = new List<PropertyPlan>();
            internal int CompositionIndex;
            internal int FirstProperty;
            internal int ParentLayerIndex = -1;
            internal int MatteProviderLayerIndex = -1;
            internal int MatteConsumerLayerIndex = -1;
            internal int ReferencedCompositionIndex = -1;
            internal RenderPath RenderPath;
            internal StringReference JsonPointerString;
            internal StringReference NameString;
            internal StringReference ReferencedAssetIdString;

            internal LayerPlan(
                int sourceArrayIndex,
                int layerId,
                int parentLayerId,
                int layerType,
                string jsonPointer,
                string name,
                float inFrame,
                float outFrame,
                float startFrame,
                float stretch,
                int blendMode,
                int trackMatteType,
                int trackMatteProviderType,
                string referencedAssetId)
            {
                SourceArrayIndex = sourceArrayIndex;
                LayerId = layerId;
                ParentLayerId = parentLayerId;
                LayerType = layerType;
                JsonPointer = jsonPointer;
                Name = name;
                InFrame = inFrame;
                OutFrame = outFrame;
                StartFrame = startFrame;
                Stretch = stretch;
                BlendMode = blendMode;
                TrackMatteType = trackMatteType;
                TrackMatteProviderType = trackMatteProviderType;
                ReferencedAssetId = referencedAssetId;
            }
        }

        private sealed class PropertyPlan
        {
            internal readonly string JsonPointer;
            internal readonly byte[] JsonPointerUtf8;
            internal readonly ulong PropertyId;
            internal readonly LottiePropertyKind Kind;
            internal readonly LottiePropertyValueType ValueType;
            internal readonly LottiePropertyRecordFlags Flags;
            internal readonly float TimeOrigin;
            internal readonly float TimeQuantum;
            internal readonly ValueData ValueOrigin;
            internal readonly ValueData ValueQuantum;
            internal readonly List<EncodedKeyframe> Keyframes;
            internal int LayerIndex;
            internal int FirstKeyframe;
            internal StringReference JsonPointerString;

            internal bool IsStatic => (Flags & LottiePropertyRecordFlags.Static) != 0;

            internal PropertyPlan(
                string jsonPointer,
                byte[] jsonPointerUtf8,
                LottiePropertyKind kind,
                LottiePropertyValueType valueType,
                LottiePropertyRecordFlags flags,
                float timeOrigin,
                float timeQuantum,
                ValueData valueOrigin,
                ValueData valueQuantum,
                List<EncodedKeyframe> keyframes)
            {
                JsonPointer = jsonPointer;
                JsonPointerUtf8 = jsonPointerUtf8;
                PropertyId = LottiePropertyIr.ComputePropertyId(jsonPointerUtf8);
                Kind = kind;
                ValueType = valueType;
                Flags = flags;
                TimeOrigin = timeOrigin;
                TimeQuantum = timeQuantum;
                ValueOrigin = valueOrigin;
                ValueQuantum = valueQuantum;
                Keyframes = keyframes;
            }
        }

        private sealed class PropertyPlanUtf8Comparer : IComparer<PropertyPlan>
        {
            internal static readonly PropertyPlanUtf8Comparer Instance = new PropertyPlanUtf8Comparer();

            public int Compare(PropertyPlan left, PropertyPlan right)
            {
                if (ReferenceEquals(left, right))
                    return 0;
                if (left == null)
                    return -1;
                if (right == null)
                    return 1;
                int common = Math.Min(left.JsonPointerUtf8.Length, right.JsonPointerUtf8.Length);
                for (var index = 0; index < common; index++)
                {
                    int comparison = left.JsonPointerUtf8[index].CompareTo(right.JsonPointerUtf8[index]);
                    if (comparison != 0)
                        return comparison;
                }
                return left.JsonPointerUtf8.Length.CompareTo(right.JsonPointerUtf8.Length);
            }
        }

        private sealed class StringTable
        {
            private readonly Dictionary<string, StringReference> _references =
                new Dictionary<string, StringReference>(StringComparer.Ordinal);
            private readonly List<byte[]> _values = new List<byte[]>();

            internal int ByteCount { get; private set; }

            internal StringReference Add(string value)
            {
                value ??= string.Empty;
                if (_references.TryGetValue(value, out StringReference reference))
                    return reference;
                byte[] encoded;
                try
                {
                    encoded = StrictUtf8.GetBytes(value);
                }
                catch (EncoderFallbackException exception)
                {
                    throw new FormatException("Lottie property IR metadata is not valid Unicode.", exception);
                }
                reference = new StringReference(ByteCount, encoded.Length);
                _references.Add(value, reference);
                _values.Add(encoded);
                ByteCount = checked(ByteCount + encoded.Length);
                return reference;
            }

            internal void CopyTo(byte[] destination, int offset)
            {
                for (var index = 0; index < _values.Count; index++)
                {
                    byte[] value = _values[index];
                    Buffer.BlockCopy(value, 0, destination, offset, value.Length);
                    offset += value.Length;
                }
            }
        }

        private readonly struct StringReference
        {
            internal readonly int RelativeOffset;
            internal readonly int Length;

            internal StringReference(int relativeOffset, int length)
            {
                RelativeOffset = relativeOffset;
                Length = length;
            }
        }

        private readonly struct Value
        {
            internal readonly LottiePropertyValueType ValueType;
            internal readonly ValueData Data;

            internal Value(LottiePropertyValueType valueType, ValueData data)
            {
                ValueType = valueType;
                Data = data;
            }
        }

        private struct ValueData
        {
            internal float X;
            internal float Y;
            internal float Z;
            internal float W;

            internal float this[int index]
            {
                get
                {
                    return index switch
                    {
                        0 => X,
                        1 => Y,
                        2 => Z,
                        3 => W,
                        _ => throw new ArgumentOutOfRangeException(nameof(index))
                    };
                }
                set
                {
                    switch (index)
                    {
                        case 0:
                            X = value;
                            break;
                        case 1:
                            Y = value;
                            break;
                        case 2:
                            Z = value;
                            break;
                        case 3:
                            W = value;
                            break;
                        default:
                            throw new ArgumentOutOfRangeException(nameof(index));
                    }
                }
            }

            internal ValueData(float x, float y, float z, float w)
            {
                X = x;
                Y = y;
                Z = z;
                W = w;
            }
        }

        private readonly struct SourceKeyframe
        {
            internal readonly float Time;
            internal readonly ValueData Value;
            internal readonly byte Hold;
            internal readonly ValueData OutHandleX;
            internal readonly ValueData OutHandleY;
            internal readonly ValueData InHandleX;
            internal readonly ValueData InHandleY;
            internal readonly ValueData SpatialOut;
            internal readonly ValueData SpatialIn;
            internal readonly bool HasSpatialOut;
            internal readonly bool HasSpatialIn;

            internal SourceKeyframe(
                float time,
                ValueData value,
                byte hold,
                ValueData outHandleX,
                ValueData outHandleY,
                ValueData inHandleX,
                ValueData inHandleY,
                ValueData spatialOut,
                ValueData spatialIn,
                bool hasSpatialOut,
                bool hasSpatialIn)
            {
                Time = time;
                Value = value;
                Hold = hold;
                OutHandleX = outHandleX;
                OutHandleY = outHandleY;
                InHandleX = inHandleX;
                InHandleY = inHandleY;
                SpatialOut = spatialOut;
                SpatialIn = spatialIn;
                HasSpatialOut = hasSpatialOut;
                HasSpatialIn = hasSpatialIn;
            }
        }

        private readonly struct EncodedKeyframe
        {
            internal readonly ushort TimeDelta;
            internal readonly LottiePropertyKeyframeFlags Flags;
            internal readonly short ValueDeltaX;
            internal readonly short ValueDeltaY;
            internal readonly short ValueDeltaZ;
            internal readonly short ValueDeltaW;
            internal readonly ValueData OutHandleX;
            internal readonly ValueData OutHandleY;
            internal readonly ValueData InHandleX;
            internal readonly ValueData InHandleY;
            internal readonly ValueData SpatialOut;
            internal readonly ValueData SpatialIn;

            internal EncodedKeyframe(
                ushort timeDelta,
                LottiePropertyKeyframeFlags flags,
                short valueDeltaX,
                short valueDeltaY,
                short valueDeltaZ,
                short valueDeltaW,
                ValueData outHandleX,
                ValueData outHandleY,
                ValueData inHandleX,
                ValueData inHandleY,
                ValueData spatialOut,
                ValueData spatialIn)
            {
                TimeDelta = timeDelta;
                Flags = flags;
                ValueDeltaX = valueDeltaX;
                ValueDeltaY = valueDeltaY;
                ValueDeltaZ = valueDeltaZ;
                ValueDeltaW = valueDeltaW;
                OutHandleX = outHandleX;
                OutHandleY = outHandleY;
                InHandleX = inHandleX;
                InHandleY = inHandleY;
                SpatialOut = spatialOut;
                SpatialIn = spatialIn;
            }
        }
    }
}
