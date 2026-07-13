using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Unity.Mathematics;
using UnityEngine;

namespace BabyCheese.Lottie.Editor
{
    internal static class LottieMorphIrWriter
    {
        private const float PixelsPerUnit = 100f;
        private const float CurveTolerance = 0.45f;

        private static readonly float2 DefaultOutHandle = new float2(0.333333f, 0f);
        private static readonly float2 DefaultInHandle = new float2(0.666667f, 1f);

        internal static byte[] Write(
            JObject composition,
            IReadOnlyList<LottieBakedMeshFrame> frames,
            out string diagnostic)
        {
            if (composition == null)
                throw new ArgumentNullException(nameof(composition));
            if (frames == null)
                throw new ArgumentNullException(nameof(frames));

            if (!ContainsRuntimeGeometryAnimation(composition))
            {
                diagnostic = string.Empty;
                return Array.Empty<byte>();
            }
            if (!TryBuildPlan(composition, frames, out MorphPlan plan, out string reason))
            {
                diagnostic =
                    "Managed runtime tessellation retained deterministic baked-frame fallback: " +
                    reason;
                return Array.Empty<byte>();
            }

            byte[] bytes = WritePlan(plan);
            diagnostic =
                $"Managed runtime tessellation encoded one topology-stable path " +
                $"({plan.ControlPointCount} controls, {plan.Keyframes.Count} path keyframes).";
            return bytes;
        }

        private static bool TryBuildPlan(
            JObject composition,
            IReadOnlyList<LottieBakedMeshFrame> frames,
            out MorphPlan plan,
            out string reason)
        {
            plan = null;
            if (frames.Count == 0)
            {
                reason = "the baked fallback contains no frames.";
                return false;
            }
            int width = composition.Value<int?>("w") ?? 0;
            int height = composition.Value<int?>("h") ?? 0;
            if (width <= 0 || height <= 0 ||
                !TryFinite(composition["ip"], out float compositionInFrame) ||
                !TryFinite(composition["op"], out float compositionOutFrame) ||
                compositionOutFrame <= compositionInFrame)
            {
                reason = "the composition dimensions or frame range are missing or invalid.";
                return false;
            }
            if (composition["layers"] is not JArray layers || layers.Count != 1 ||
                layers[0] is not JObject layer || layer.Value<bool?>("hd") == true ||
                layer.Value<int?>("ty") != 4)
            {
                reason = "the bounded lane currently requires one visible root shape layer.";
                return false;
            }
            if (layer["parent"] != null || HasNonZero(layer["ddd"]) ||
                HasNonZero(layer["ao"]) || HasNonZero(layer["mb"]) ||
                HasNonZero(layer["bm"]) ||
                HasNonZero(layer["tt"]) || HasNonZero(layer["td"]) ||
                HasValue(layer["tm"]) ||
                layer["masksProperties"] is JArray { Count: > 0 } ||
                layer["ef"] is JArray { Count: > 0 } ||
                layer["sy"] is JArray { Count: > 0 })
            {
                reason =
                    "the shape layer crosses parenting, 3D, compositing, effect, or time-remap boundaries.";
                return false;
            }
            if (!HasStaticLayerTiming(
                    layer,
                    compositionInFrame,
                    compositionOutFrame))
            {
                reason = "the shape layer has non-default start or stretch timing.";
                return false;
            }
            if (!TryReadStaticTransform(layer["ks"], out Matrix4x4 layerMatrix))
            {
                reason = "the shape layer has an animated or malformed affine transform.";
                return false;
            }
            if (layer["shapes"] is not JArray shapes)
            {
                reason = "the shape layer has no shape item array.";
                return false;
            }

            JObject path = null;
            JObject fill = null;
            JObject stroke = null;
            JObject trim = null;
            var fillIndex = -1;
            var strokeIndex = -1;
            var trimIndex = -1;
            for (var itemIndex = 0; itemIndex < shapes.Count; itemIndex++)
            {
                if (shapes[itemIndex] is not JObject item || item.Value<bool?>("hd") == true)
                    continue;
                switch (item.Value<string>("ty"))
                {
                    case "sh":
                        if (path != null)
                        {
                            reason = "the shape layer contains more than one visible path.";
                            return false;
                        }
                        path = item;
                        break;
                    case "fl":
                    case "gf":
                        if (fill != null)
                        {
                            reason = "the shape layer contains more than one visible fill.";
                            return false;
                        }
                        fill = item;
                        fillIndex = itemIndex;
                        break;
                    case "st":
                    case "gs":
                        if (stroke != null)
                        {
                            reason = "the shape layer contains more than one visible stroke.";
                            return false;
                        }
                        stroke = item;
                        strokeIndex = itemIndex;
                        break;
                    case "tm":
                        if (trim != null)
                        {
                            reason = "the shape layer contains more than one visible trim modifier.";
                            return false;
                        }
                        trim = item;
                        trimIndex = itemIndex;
                        break;
                    default:
                        reason =
                            $"shape item '{item.Value<string>("ty") ?? "<missing>"}' is outside " +
                            "the bounded single-path lane.";
                        return false;
                }
            }
            if (path == null || fill == null && stroke == null)
            {
                reason = "the shape layer does not contain one renderable path and paint.";
                return false;
            }
            if (!TryReadPathKeyframes(
                    path["ks"] as JObject,
                    compositionInFrame,
                    out List<PathKeyframe> keyframes,
                    out int controlPointCount,
                    out bool closed,
                    out reason))
            {
                return false;
            }
            if (!closed && stroke == null)
            {
                reason = "an open path has no stroke and therefore no bounded renderable geometry.";
                return false;
            }

            var result = new MorphPlan
            {
                Flags = closed ? LottieMorphFlags.Closed : LottieMorphFlags.None,
                ControlPointCount = controlPointCount,
                Keyframes = keyframes,
                LayerOwner = 0,
                FillRule = 1,
                LineCap = 1,
                LineJoin = 1,
                FlattenTolerance = CurveTolerance,
                LayerOpacityPropertyId = OptionalPropertyId(
                    layer["ks"]?["o"],
                    "$/layers/0/ks/o")
            };
            if (keyframes.Count > 1)
                result.Flags |= LottieMorphFlags.PathAnimated;

            Matrix4x4 unity = Matrix4x4.identity;
            unity.m00 = 1f / PixelsPerUnit;
            unity.m03 = -width * 0.5f / PixelsPerUnit;
            unity.m11 = -1f / PixelsPerUnit;
            unity.m13 = height * 0.5f / PixelsPerUnit;
            Matrix4x4 combined = unity * layerMatrix;
            result.TransformRow0 = new float2(combined.m00, combined.m01);
            result.TransformTranslateX = combined.m03;
            result.TransformRow1 = new float2(combined.m10, combined.m11);
            result.TransformTranslateY = combined.m13;

            var gradientPaintCount = 0;
            bool layerGradientBaselineIsOpaque = StartsAtFullOpacity(
                (layer["ks"] as JObject)?["o"],
                compositionInFrame);
            if (fill != null)
            {
                string pointer = $"$/layers/0/shapes/{fillIndex}";
                if (HasNonZero(fill["bm"]))
                {
                    reason = "a non-normal or malformed fill blend mode is outside the bounded lane.";
                    return false;
                }
                result.Flags |= LottieMorphFlags.Fill;
                result.FillRule = ReadEnum(fill["r"], 1, 1, 2, out bool validFillRule);
                if (!validFillRule)
                {
                    reason = "the fill rule is invalid.";
                    return false;
                }
                result.FillOpacityPropertyId = OptionalPropertyId(fill["o"], pointer + "/o");
                if (fill.Value<string>("ty") == "gf")
                {
                    if (!layerGradientBaselineIsOpaque ||
                        !StartsAtFullOpacity(fill["o"], compositionInFrame))
                    {
                        reason =
                            "gradient runtime opacity requires layer and paint opacity to begin " +
                            "at 100% at composition in.";
                        return false;
                    }
                    if (!TryConfigureGradient(
                            fill,
                            pointer,
                            true,
                            frames[0],
                            result,
                            out reason))
                    {
                        return false;
                    }
                    gradientPaintCount++;
                }
                else if (!TryRequiredPropertyId(
                             fill["c"],
                             pointer + "/c",
                             out result.FillColorPropertyId))
                {
                    reason = "the solid fill color is missing or malformed.";
                    return false;
                }
            }

            if (stroke != null)
            {
                string pointer = $"$/layers/0/shapes/{strokeIndex}";
                if (HasNonZero(stroke["bm"]))
                {
                    reason = "a non-normal or malformed stroke blend mode is outside the bounded lane.";
                    return false;
                }
                result.Flags |= LottieMorphFlags.Stroke;
                result.LineCap = ReadEnum(stroke["lc"], 1, 1, 3, out bool validCap);
                result.LineJoin = ReadEnum(stroke["lj"], 1, 1, 3, out bool validJoin);
                if (!validCap || !validJoin)
                {
                    reason = "the stroke cap or join is invalid.";
                    return false;
                }
                if (!TryRequiredPropertyId(
                        stroke["w"],
                        pointer + "/w",
                        out result.StrokeWidthPropertyId))
                {
                    reason = "the stroke width is missing or malformed.";
                    return false;
                }
                result.StrokeOpacityPropertyId = OptionalPropertyId(stroke["o"], pointer + "/o");
                if (stroke["ml2"] != null)
                {
                    if (!TryRequiredPropertyId(
                            stroke["ml2"],
                            pointer + "/ml2",
                            out result.StrokeMiterLimitPropertyId))
                    {
                        reason = "the stroke miter-limit property is malformed.";
                        return false;
                    }
                }
                else if (stroke["ml"] != null &&
                         (!TryFinite(stroke["ml"], out float miter) ||
                          math.abs(miter - 4f) > 0.0001f))
                {
                    reason = "a non-default legacy miter limit cannot be represented by the bounded lane.";
                    return false;
                }

                if (stroke.Value<string>("ty") == "gs")
                {
                    if (!layerGradientBaselineIsOpaque ||
                        !StartsAtFullOpacity(stroke["o"], compositionInFrame))
                    {
                        reason =
                            "gradient runtime opacity requires layer and paint opacity to begin " +
                            "at 100% at composition in.";
                        return false;
                    }
                    if (!TryConfigureGradient(
                            stroke,
                            pointer,
                            false,
                            frames[0],
                            result,
                            out reason))
                    {
                        return false;
                    }
                    gradientPaintCount++;
                }
                else if (!TryRequiredPropertyId(
                             stroke["c"],
                             pointer + "/c",
                             out result.StrokeColorPropertyId))
                {
                    reason = "the solid stroke color is missing or malformed.";
                    return false;
                }
                if (!TryConfigureDashes(stroke, pointer, result, out reason))
                    return false;
                if (closed && result.DashPropertyIds.Count > 0)
                {
                    reason =
                        "closed-path dash seam joining is outside the bounded runtime lane.";
                    return false;
                }
            }
            if (gradientPaintCount > 1)
            {
                reason = "the bounded lane supports one fragment-gradient paint per path.";
                return false;
            }

            if (trim != null)
            {
                if (fill != null)
                {
                    reason =
                        "trimmed fill closure semantics are outside the bounded runtime lane.";
                    return false;
                }
                string pointer = $"$/layers/0/shapes/{trimIndex}";
                ReadEnum(trim["m"], 1, 1, 2, out bool validTrimMode);
                if (!validTrimMode)
                {
                    reason = "the trim-path multiple-shape mode is invalid.";
                    return false;
                }
                if (!TryRequiredPropertyId(
                        trim["s"],
                        pointer + "/s",
                        out result.TrimStartPropertyId) ||
                    !TryRequiredPropertyId(
                        trim["e"],
                        pointer + "/e",
                        out result.TrimEndPropertyId) ||
                    !TryRequiredPropertyId(
                        trim["o"],
                        pointer + "/o",
                        out result.TrimOffsetPropertyId))
                {
                    reason = "the trim modifier is missing start, end, or offset data.";
                    return false;
                }
                result.Flags |= LottieMorphFlags.Trim;
            }

            result.MaximumFlattenedPointCount = LottieMorphIr.MaximumFlattenedPoints;
            int strokeCapacity = result.HasStroke
                ? checked((result.MaximumFlattenedPointCount + 260) * 24 + 2560)
                : 0;
            result.MaximumVertexCount = math.min(
                LottieMorphIr.MaximumOutputVertices,
                math.max(3, result.MaximumFlattenedPointCount + strokeCapacity));
            result.MaximumIndexCount = math.min(
                LottieMorphIr.MaximumOutputIndices,
                checked(result.MaximumVertexCount * 3));

            plan = result;
            reason = string.Empty;
            return true;
        }

        private static bool TryConfigureGradient(
            JObject paint,
            string pointer,
            bool fill,
            in LottieBakedMeshFrame firstFrame,
            MorphPlan plan,
            out string reason)
        {
            if (paint["g"] is not JObject gradient ||
                gradient["k"] is not JObject stops || IsAnimated(stops) ||
                gradient.Value<int?>("p") is not int stopCount ||
                stopCount <= 0 || stopCount > LottieBakedIr.MaximumGradientStops)
            {
                reason = "gradient stops are animated, malformed, or exceed the bounded stop count.";
                return false;
            }
            if (!TryRequiredPropertyId(paint["s"], pointer + "/s", out ulong start) ||
                !TryRequiredPropertyId(paint["e"], pointer + "/e", out ulong end))
            {
                reason = "the gradient start or end point is missing or malformed.";
                return false;
            }
            int gradientType = ReadEnum(paint["t"], 1, 1, 2, out bool validType);
            if (!validType)
            {
                reason = "the gradient type is invalid.";
                return false;
            }
            if (!TryOptionalPropertyWrapper(paint, "h", out JObject highlightLength) ||
                !TryOptionalPropertyWrapper(paint, "a", out JObject highlightAngle))
            {
                reason = "radial highlight metadata is malformed.";
                return false;
            }
            if (IsAnimated(highlightLength) || IsAnimated(highlightAngle))
            {
                reason = "animated radial highlight metadata is outside the bounded lane.";
                return false;
            }
            float staticHighlightLength = ReadStaticScalar(
                highlightLength,
                0f,
                out bool validHighlightLength);
            float staticHighlightAngle = ReadStaticScalar(
                highlightAngle,
                0f,
                out bool validHighlightAngle);
            if (!validHighlightLength || !validHighlightAngle)
            {
                reason = "radial highlight metadata is malformed.";
                return false;
            }
            if (gradientType == 2 &&
                (IsAnimated(paint["s"] as JObject) || IsAnimated(paint["e"] as JObject)) &&
                (math.abs(staticHighlightLength) > 0.0001f ||
                 math.abs(staticHighlightAngle) > 0.0001f))
            {
                reason =
                    "animated radial endpoints with a nonzero static highlight require a " +
                    "frame-varying focal clamp outside the bounded lane.";
                return false;
            }

            int selector = FindGradientSelector(firstFrame);
            if (selector == 0 || (gradientType == 2) != (selector < 0))
            {
                reason = "the base baked frame did not produce the expected fragment-gradient selector.";
                return false;
            }
            if (fill)
            {
                plan.Flags |= LottieMorphFlags.FillGradient;
                if (gradientType == 2)
                    plan.Flags |= LottieMorphFlags.FillRadial;
                plan.FillGradientSelector = selector;
                plan.FillGradientStartPropertyId = start;
                plan.FillGradientEndPropertyId = end;
                plan.FillGradientHighlightLengthPropertyId =
                    OptionalPropertyId(paint["h"], pointer + "/h");
                plan.FillGradientHighlightAnglePropertyId =
                    OptionalPropertyId(paint["a"], pointer + "/a");
            }
            else
            {
                plan.Flags |= LottieMorphFlags.StrokeGradient;
                if (gradientType == 2)
                    plan.Flags |= LottieMorphFlags.StrokeRadial;
                plan.StrokeGradientSelector = selector;
                plan.StrokeGradientStartPropertyId = start;
                plan.StrokeGradientEndPropertyId = end;
                plan.StrokeGradientHighlightLengthPropertyId =
                    OptionalPropertyId(paint["h"], pointer + "/h");
                plan.StrokeGradientHighlightAnglePropertyId =
                    OptionalPropertyId(paint["a"], pointer + "/a");
            }
            reason = string.Empty;
            return true;
        }

        private static bool TryConfigureDashes(
            JObject stroke,
            string pointer,
            MorphPlan plan,
            out string reason)
        {
            if (stroke["d"] is not JArray dashItems || dashItems.Count == 0)
            {
                reason = string.Empty;
                return true;
            }

            for (var index = 0; index < dashItems.Count; index++)
            {
                if (dashItems[index] is not JObject item || item["v"] is not JObject)
                {
                    reason = "the stroke dash table contains a malformed entry.";
                    return false;
                }
                string name = item.Value<string>("n");
                string valuePointer = $"{pointer}/d/{index}/v";
                if (!TryRequiredPropertyId(item["v"], valuePointer, out ulong propertyId))
                {
                    reason = $"the stroke dash entry {index} has no property data.";
                    return false;
                }
                if (name == "o")
                {
                    if (plan.DashOffsetPropertyId != 0 || index != dashItems.Count - 1)
                    {
                        reason =
                            "the stroke dash table has a duplicate or non-final offset.";
                        return false;
                    }
                    plan.DashOffsetPropertyId = propertyId;
                }
                else if (name is "d" or "g")
                {
                    string expectedName = (plan.DashPropertyIds.Count & 1) == 0 ? "d" : "g";
                    if (name != expectedName)
                    {
                        reason =
                            $"stroke dash entry {index} is '{name}', but '{expectedName}' is required.";
                        return false;
                    }
                    if (plan.DashPropertyIds.Count >= LottieMorphIr.MaximumDashProperties)
                    {
                        reason = "the stroke dash table exceeds the bounded property count.";
                        return false;
                    }
                    plan.DashPropertyIds.Add(propertyId);
                }
                else
                {
                    reason = $"stroke dash entry {index} has unsupported name '{name}'.";
                    return false;
                }
            }
            if (plan.DashPropertyIds.Count == 0)
            {
                reason = "the stroke dash table contains no dash pattern.";
                return false;
            }
            plan.Flags |= LottieMorphFlags.Dashes;
            reason = string.Empty;
            return true;
        }

        private static bool TryReadPathKeyframes(
            JObject wrapper,
            float staticTime,
            out List<PathKeyframe> keyframes,
            out int controlPointCount,
            out bool closed,
            out string reason)
        {
            keyframes = new List<PathKeyframe>();
            controlPointCount = 0;
            closed = false;
            if (wrapper == null || wrapper["k"] == null)
            {
                reason = "the shape path property is missing.";
                return false;
            }

            if (!IsAnimated(wrapper))
            {
                if (!TryReadPath(UnwrapPath(wrapper["k"]), out PathData path, out reason))
                    return false;
                controlPointCount = path.Positions.Length;
                closed = path.Closed;
                keyframes.Add(new PathKeyframe(
                    staticTime,
                    false,
                    DefaultOutHandle,
                    DefaultInHandle,
                    path));
                return true;
            }
            if (wrapper["k"] is not JArray source || source.Count == 0 ||
                source.Count > LottieMorphIr.MaximumKeyframes)
            {
                reason = "the animated shape path has no keyframes or exceeds the bounded keyframe count.";
                return false;
            }

            float previousTime = float.NegativeInfinity;
            for (var index = 0; index < source.Count; index++)
            {
                if (source[index] is not JObject keyframe ||
                    !TryFinite(keyframe["t"], out float time) || time <= previousTime)
                {
                    reason = $"shape path keyframe {index} has an invalid or unordered time.";
                    return false;
                }
                JToken pathToken = keyframe["s"];
                if (pathToken == null && index > 0 && source[index - 1] is JObject previous)
                    pathToken = previous["e"];
                if (!TryReadPath(UnwrapPath(pathToken), out PathData path, out reason))
                {
                    reason = $"shape path keyframe {index}: {reason}";
                    return false;
                }
                if (index == 0)
                {
                    controlPointCount = path.Positions.Length;
                    closed = path.Closed;
                }
                else if (path.Positions.Length != controlPointCount || path.Closed != closed)
                {
                    reason = "the animated shape path changes control-point topology or closure.";
                    return false;
                }
                int holdValue = keyframe.Value<int?>("h") ?? 0;
                if (holdValue is not (0 or 1))
                {
                    reason = $"shape path keyframe {index} has an invalid hold flag.";
                    return false;
                }
                if (!TryReadHandle(
                        keyframe["o"] as JObject,
                        DefaultOutHandle,
                        out float2 outHandle) ||
                    !TryReadHandle(
                        keyframe["i"] as JObject,
                        DefaultInHandle,
                        out float2 inHandle))
                {
                    reason = $"shape path keyframe {index} has invalid easing handles.";
                    return false;
                }
                keyframes.Add(new PathKeyframe(
                    time,
                    holdValue == 1,
                    outHandle,
                    inHandle,
                    path));
                previousTime = time;
            }
            reason = string.Empty;
            return true;
        }

        private static bool TryReadPath(JObject value, out PathData path, out string reason)
        {
            path = default;
            if (value?["v"] is not JArray positions ||
                value["i"] is not JArray inTangents ||
                value["o"] is not JArray outTangents ||
                positions.Count != inTangents.Count || positions.Count != outTangents.Count ||
                positions.Count < 2 || positions.Count > LottieMorphIr.MaximumControlPoints)
            {
                reason = "the path arrays are missing, inconsistent, or outside the bounded control count.";
                return false;
            }
            var points = new float2[positions.Count];
            var incoming = new float2[positions.Count];
            var outgoing = new float2[positions.Count];
            for (var index = 0; index < positions.Count; index++)
            {
                if (!TryReadFloat2(positions[index], out points[index]) ||
                    !TryReadFloat2(inTangents[index], out incoming[index]) ||
                    !TryReadFloat2(outTangents[index], out outgoing[index]))
                {
                    reason = $"path control {index} contains non-finite 2D data.";
                    return false;
                }
            }
            path = new PathData(points, incoming, outgoing, value.Value<bool?>("c") == true);
            reason = string.Empty;
            return true;
        }

        private static byte[] WritePlan(MorphPlan plan)
        {
            int keyframeTableOffset = LottieMorphIr.HeaderSize;
            int pointDataOffset = checked(
                keyframeTableOffset + plan.Keyframes.Count * LottieMorphIr.KeyframeStride);
            int dashTableOffset = checked(
                pointDataOffset +
                plan.Keyframes.Count * plan.ControlPointCount * LottieMorphIr.ControlPointStride);
            int totalLength = checked(
                dashTableOffset + plan.DashPropertyIds.Count * LottieMorphIr.DashPropertyStride);
            var bytes = new byte[totalLength];

            WriteUInt32(bytes, 0, LottieMorphIr.Magic);
            WriteInt32(bytes, 4, LottieMorphIr.CurrentVersion);
            WriteInt32(bytes, 8, LottieMorphIr.HeaderSize);
            WriteInt32(bytes, 12, totalLength);
            WriteInt32(bytes, 16, (int)plan.Flags);
            WriteInt32(bytes, 20, plan.LayerOwner);
            WriteInt32(bytes, 24, plan.ControlPointCount);
            WriteInt32(bytes, 28, plan.Keyframes.Count);
            WriteInt32(bytes, 32, keyframeTableOffset);
            WriteInt32(bytes, 36, pointDataOffset);
            WriteInt32(bytes, 40, dashTableOffset);
            WriteInt32(bytes, 44, plan.DashPropertyIds.Count);
            WriteInt32(bytes, 48, plan.MaximumFlattenedPointCount);
            WriteInt32(bytes, 52, plan.MaximumVertexCount);
            WriteInt32(bytes, 56, plan.MaximumIndexCount);
            WriteInt32(bytes, 60, plan.FillGradientSelector);
            WriteInt32(bytes, 64, plan.StrokeGradientSelector);
            WriteInt32(bytes, 68, plan.FillRule);
            WriteInt32(bytes, 72, plan.LineCap);
            WriteInt32(bytes, 76, plan.LineJoin);
            WriteSingle(bytes, 80, plan.FlattenTolerance);
            WriteSingle(bytes, 84, plan.TransformRow0.x);
            WriteSingle(bytes, 88, plan.TransformRow0.y);
            WriteSingle(bytes, 92, plan.TransformTranslateX);
            WriteSingle(bytes, 96, plan.TransformRow1.x);
            WriteSingle(bytes, 100, plan.TransformRow1.y);
            WriteSingle(bytes, 104, plan.TransformTranslateY);

            ulong[] propertyIds =
            {
                plan.LayerOpacityPropertyId,
                plan.FillColorPropertyId,
                plan.FillOpacityPropertyId,
                plan.FillGradientStartPropertyId,
                plan.FillGradientEndPropertyId,
                plan.FillGradientHighlightLengthPropertyId,
                plan.FillGradientHighlightAnglePropertyId,
                plan.StrokeColorPropertyId,
                plan.StrokeOpacityPropertyId,
                plan.StrokeGradientStartPropertyId,
                plan.StrokeGradientEndPropertyId,
                plan.StrokeGradientHighlightLengthPropertyId,
                plan.StrokeGradientHighlightAnglePropertyId,
                plan.StrokeWidthPropertyId,
                plan.StrokeMiterLimitPropertyId,
                plan.TrimStartPropertyId,
                plan.TrimEndPropertyId,
                plan.TrimOffsetPropertyId,
                plan.DashOffsetPropertyId
            };
            for (var index = 0; index < propertyIds.Length; index++)
                WriteUInt64(bytes, 112 + index * sizeof(ulong), propertyIds[index]);

            for (var keyframeIndex = 0; keyframeIndex < plan.Keyframes.Count; keyframeIndex++)
            {
                PathKeyframe keyframe = plan.Keyframes[keyframeIndex];
                int offset = keyframeTableOffset + keyframeIndex * LottieMorphIr.KeyframeStride;
                WriteSingle(bytes, offset, keyframe.Time);
                WriteInt32(
                    bytes,
                    offset + 4,
                    keyframe.Hold ? (int)LottieMorphKeyframeFlags.Hold : 0);
                WriteSingle(bytes, offset + 8, keyframe.OutHandle.x);
                WriteSingle(bytes, offset + 12, keyframe.OutHandle.y);
                WriteSingle(bytes, offset + 16, keyframe.InHandle.x);
                WriteSingle(bytes, offset + 20, keyframe.InHandle.y);
                WriteInt32(
                    bytes,
                    offset + 24,
                    keyframeIndex * plan.ControlPointCount * LottieMorphIr.ControlPointStride);

                for (var pointIndex = 0; pointIndex < plan.ControlPointCount; pointIndex++)
                {
                    int pointOffset = pointDataOffset +
                                      (keyframeIndex * plan.ControlPointCount + pointIndex) *
                                      LottieMorphIr.ControlPointStride;
                    WriteFloat2(bytes, pointOffset, keyframe.Path.Positions[pointIndex]);
                    WriteFloat2(bytes, pointOffset + 8, keyframe.Path.InTangents[pointIndex]);
                    WriteFloat2(bytes, pointOffset + 16, keyframe.Path.OutTangents[pointIndex]);
                }
            }
            for (var index = 0; index < plan.DashPropertyIds.Count; index++)
            {
                WriteUInt64(
                    bytes,
                    dashTableOffset + index * LottieMorphIr.DashPropertyStride,
                    plan.DashPropertyIds[index]);
            }

            if (!LottieMorphIr.TryReadHeader(bytes, out _, out string error))
            {
                throw new InvalidOperationException(
                    $"Lottie morph IR self-validation failed: {error}");
            }
            return bytes;
        }

        private static bool ContainsRuntimeGeometryAnimation(JObject composition)
        {
            if (composition["layers"] is not JArray layers)
                return false;
            foreach (JToken layerToken in layers)
            {
                if (layerToken is not JObject layer || layer["shapes"] is not JArray shapes)
                    continue;
                if (ContainsShapeAnimation(shapes))
                    return true;
            }
            return false;
        }

        private static bool ContainsShapeAnimation(JArray shapes)
        {
            foreach (JToken shapeToken in shapes)
            {
                if (shapeToken is not JObject shape)
                    continue;
                string type = shape.Value<string>("ty");
                if (type == "sh" && IsAnimated(shape["ks"] as JObject) ||
                    type is "st" or "gs" &&
                        (IsAnimated(shape["w"] as JObject) ||
                         IsAnimated(shape["ml2"] as JObject) ||
                         HasAnimatedDash(shape["d"] as JArray)) ||
                    type == "tm" &&
                        (IsAnimated(shape["s"] as JObject) ||
                         IsAnimated(shape["e"] as JObject) ||
                         IsAnimated(shape["o"] as JObject)) ||
                    type == "gr" && shape["it"] is JArray children &&
                        ContainsShapeAnimation(children))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool HasAnimatedDash(JArray items)
        {
            if (items == null)
                return false;
            foreach (JToken token in items)
            {
                if (token is JObject item && IsAnimated(item["v"] as JObject))
                    return true;
            }
            return false;
        }

        private static bool TryReadStaticTransform(JToken token, out Matrix4x4 matrix)
        {
            matrix = Matrix4x4.identity;
            if (token == null)
                return true;
            if (token is not JObject transform ||
                !TryOptionalPropertyWrapper(transform, "a", out JObject anchorProperty) ||
                !TryOptionalPropertyWrapper(transform, "s", out JObject scaleProperty) ||
                !TryOptionalPropertyWrapper(transform, "r", out JObject rotationProperty) ||
                !TryOptionalPropertyWrapper(transform, "rz", out JObject zRotationProperty) ||
                !TryOptionalPropertyWrapper(transform, "sk", out JObject skewProperty) ||
                !TryOptionalPropertyWrapper(transform, "sa", out JObject skewAxisProperty) ||
                IsAnimated(anchorProperty) ||
                IsAnimated(scaleProperty) ||
                IsAnimated(rotationProperty) ||
                IsAnimated(zRotationProperty) ||
                IsAnimated(skewProperty) ||
                IsAnimated(skewAxisProperty))
            {
                return false;
            }

            float2 anchor = ReadStaticFloat2(
                anchorProperty,
                float2.zero,
                out bool valid);
            if (!valid)
                return false;
            float2 position;
            JToken positionToken = transform["p"];
            if (positionToken != null && positionToken is not JObject)
                return false;
            JObject positionProperty = positionToken as JObject;
            if (positionProperty != null && positionProperty["s"] != null &&
                positionProperty["s"].Type != JTokenType.Boolean)
            {
                return false;
            }
            if (positionProperty?.Value<bool?>("s") == true)
            {
                if (!TryOptionalPropertyWrapper(positionProperty, "x", out JObject xProperty) ||
                    !TryOptionalPropertyWrapper(positionProperty, "y", out JObject yProperty) ||
                    IsAnimated(xProperty) || IsAnimated(yProperty))
                {
                    return false;
                }
                float x = ReadStaticScalar(xProperty, 0f, out valid);
                if (!valid)
                    return false;
                float y = ReadStaticScalar(yProperty, 0f, out valid);
                if (!valid)
                    return false;
                position = new float2(x, y);
            }
            else
            {
                if ((positionProperty != null && positionProperty["k"] == null) ||
                    IsAnimated(positionProperty))
                {
                    return false;
                }
                position = ReadStaticFloat2(
                    positionProperty,
                    float2.zero,
                    out valid);
                if (!valid)
                    return false;
            }
            float2 scale = ReadStaticFloat2(
                scaleProperty,
                new float2(100f),
                out valid);
            if (!valid)
                return false;
            float rotation = ReadStaticScalar(
                rotationProperty ?? zRotationProperty,
                0f,
                out valid);
            if (!valid)
                return false;
            float skew = ReadStaticScalar(skewProperty, 0f, out valid);
            if (!valid)
                return false;
            float skewAxis = ReadStaticScalar(skewAxisProperty, 0f, out valid);
            if (!valid)
                return false;

            matrix = Matrix4x4.Translate(new Vector3(position.x, position.y, 0f)) *
                     Matrix4x4.Rotate(Quaternion.Euler(0f, 0f, rotation));
            if (math.abs(skew) > 0.0001f)
            {
                Matrix4x4 axis = Matrix4x4.Rotate(Quaternion.Euler(0f, 0f, skewAxis));
                Matrix4x4 inverseAxis = Matrix4x4.Rotate(Quaternion.Euler(0f, 0f, -skewAxis));
                Matrix4x4 shear = Matrix4x4.identity;
                shear.m01 = math.tan(-math.radians(skew));
                matrix = matrix * axis * shear * inverseAxis;
            }
            matrix = matrix *
                     Matrix4x4.Scale(new Vector3(scale.x * 0.01f, scale.y * 0.01f, 1f)) *
                     Matrix4x4.Translate(new Vector3(-anchor.x, -anchor.y, 0f));
            return IsFinite(matrix);
        }

        private static bool TryOptionalPropertyWrapper(
            JObject owner,
            string field,
            out JObject wrapper)
        {
            JToken token = owner?[field];
            if (token == null)
            {
                wrapper = null;
                return true;
            }
            wrapper = token as JObject;
            return wrapper != null && wrapper["k"] != null;
        }

        private static float2 ReadStaticFloat2(
            JObject wrapper,
            float2 fallback,
            out bool valid)
        {
            if (wrapper == null)
            {
                valid = true;
                return fallback;
            }
            JToken token = wrapper["k"];
            while (token is JArray nested && nested.Count == 1 && nested[0] is JArray)
                token = nested[0];
            if (token is not JArray values || values.Count < 2 ||
                !TryFinite(values[0], out float x) || !TryFinite(values[1], out float y))
            {
                valid = false;
                return fallback;
            }
            valid = true;
            return new float2(x, y);
        }

        private static float ReadStaticScalar(JObject wrapper, float fallback, out bool valid)
        {
            if (wrapper == null)
            {
                valid = true;
                return fallback;
            }
            JToken token = wrapper["k"];
            while (token is JArray values && values.Count > 0)
                token = values[0];
            if (!TryFinite(token, out float value))
            {
                valid = false;
                return fallback;
            }
            valid = true;
            return value;
        }

        private static bool IsAnimated(JObject wrapper)
        {
            if (wrapper == null)
                return false;
            if (wrapper.Value<int?>("a") == 1)
                return true;
            return wrapper["k"] is JArray { Count: > 0 } values &&
                   values[0] is JObject keyframe && keyframe["t"] != null;
        }

        private static bool StartsAtFullOpacity(JToken token, float compositionInFrame)
        {
            if (token == null)
                return true;
            if (token is not JObject wrapper || wrapper["k"] == null)
                return false;

            JToken value = wrapper["k"];
            if (IsAnimated(wrapper))
            {
                if (value is not JArray { Count: > 0 } keyframes ||
                    keyframes[0] is not JObject first ||
                    !TryFinite(first["t"], out float firstTime) ||
                    compositionInFrame > firstTime + 0.0001f)
                {
                    return false;
                }
                value = first["s"];
            }
            while (value is JArray { Count: > 0 } values)
                value = values[0];
            return TryFinite(value, out float opacity) &&
                   math.abs(opacity - 100f) <= 0.0001f;
        }

        private static JObject UnwrapPath(JToken token)
        {
            while (token is JArray array && array.Count > 0)
                token = array[0];
            return token as JObject;
        }

        private static bool TryReadHandle(JObject value, float2 fallback, out float2 handle)
        {
            if (value == null)
            {
                handle = fallback;
                return true;
            }
            if (!TryHandleComponent(value["x"], fallback.x, out float x) ||
                !TryHandleComponent(value["y"], fallback.y, out float y) ||
                x < 0f || x > 1f)
            {
                handle = default;
                return false;
            }
            handle = new float2(x, y);
            return true;
        }

        private static bool TryHandleComponent(JToken token, float fallback, out float value)
        {
            if (token == null)
            {
                value = fallback;
                return true;
            }
            while (token is JArray values && values.Count > 0)
                token = values[0];
            return TryFinite(token, out value);
        }

        private static bool TryReadFloat2(JToken token, out float2 value)
        {
            if (token is JArray values && values.Count >= 2 &&
                TryFinite(values[0], out float x) && TryFinite(values[1], out float y))
            {
                value = new float2(x, y);
                return true;
            }
            value = default;
            return false;
        }

        private static bool TryFinite(JToken token, out float value)
        {
            if (token?.Type is JTokenType.Integer or JTokenType.Float)
            {
                value = token.Value<float>();
                return math.isfinite(value);
            }
            value = 0f;
            return false;
        }

        private static bool TryRequiredPropertyId(JToken token, string pointer, out ulong propertyId)
        {
            if (token is not JObject wrapper || wrapper["k"] == null)
            {
                propertyId = 0;
                return false;
            }
            propertyId = PropertyId(pointer);
            return true;
        }

        private static ulong OptionalPropertyId(JToken token, string pointer)
        {
            return token is JObject wrapper && wrapper["k"] != null ? PropertyId(pointer) : 0;
        }

        private static ulong PropertyId(string pointer)
        {
            return LottiePropertyIr.ComputePropertyId(pointer.AsSpan());
        }

        private static int FindGradientSelector(in LottieBakedMeshFrame frame)
        {
            if (frame.GradientVertices == null || frame.LayerOwners == null)
                return 0;
            for (var index = 0; index < frame.GradientVertices.Length; index++)
            {
                if (frame.LayerOwners[index] == 0 && frame.GradientVertices[index].Selector != 0)
                    return frame.GradientVertices[index].Selector;
            }
            return 0;
        }

        private static int ReadEnum(
            JToken token,
            int fallback,
            int minimum,
            int maximum,
            out bool valid)
        {
            if (token == null)
            {
                valid = true;
                return fallback;
            }
            if (token.Type == JTokenType.Integer)
            {
                int value = token.Value<int>();
                valid = value >= minimum && value <= maximum;
                return value;
            }
            valid = false;
            return fallback;
        }

        private static bool HasStaticLayerTiming(
            JObject layer,
            float compositionInFrame,
            float compositionOutFrame)
        {
            return IsDefaultNumber(layer["st"], 0f) &&
                   IsDefaultNumber(layer["sr"], 1f) &&
                   IsDefaultNumber(layer["ip"], compositionInFrame) &&
                   IsDefaultNumber(layer["op"], compositionOutFrame);
        }

        private static bool IsDefaultNumber(JToken token, float expected)
        {
            return token == null ||
                   TryFinite(token, out float value) && math.abs(value - expected) <= 0.0001f;
        }

        private static bool HasNonZero(JToken token)
        {
            return HasValue(token) &&
                   (!TryFinite(token, out float value) || math.abs(value) > 0.0001f);
        }

        private static bool HasValue(JToken token)
        {
            return token != null && token.Type is not JTokenType.Null and not JTokenType.Undefined;
        }

        private static bool IsFinite(Matrix4x4 matrix)
        {
            for (var row = 0; row < 4; row++)
            {
                for (var column = 0; column < 4; column++)
                {
                    if (!math.isfinite(matrix[row, column]))
                        return false;
                }
            }
            return true;
        }

        private static void WriteFloat2(byte[] bytes, int offset, float2 value)
        {
            WriteSingle(bytes, offset, value.x);
            WriteSingle(bytes, offset + 4, value.y);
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
            WriteUInt32(bytes, offset, math.asuint(value));
        }

        private static void WriteUInt32(byte[] bytes, int offset, uint value)
        {
            bytes[offset] = (byte)value;
            bytes[offset + 1] = (byte)(value >> 8);
            bytes[offset + 2] = (byte)(value >> 16);
            bytes[offset + 3] = (byte)(value >> 24);
        }

        private sealed class MorphPlan
        {
            internal LottieMorphFlags Flags;
            internal int LayerOwner;
            internal int ControlPointCount;
            internal List<PathKeyframe> Keyframes;
            internal int MaximumFlattenedPointCount;
            internal int MaximumVertexCount;
            internal int MaximumIndexCount;
            internal int FillGradientSelector;
            internal int StrokeGradientSelector;
            internal int FillRule;
            internal int LineCap;
            internal int LineJoin;
            internal float FlattenTolerance;
            internal float2 TransformRow0;
            internal float TransformTranslateX;
            internal float2 TransformRow1;
            internal float TransformTranslateY;
            internal ulong LayerOpacityPropertyId;
            internal ulong FillColorPropertyId;
            internal ulong FillOpacityPropertyId;
            internal ulong FillGradientStartPropertyId;
            internal ulong FillGradientEndPropertyId;
            internal ulong FillGradientHighlightLengthPropertyId;
            internal ulong FillGradientHighlightAnglePropertyId;
            internal ulong StrokeColorPropertyId;
            internal ulong StrokeOpacityPropertyId;
            internal ulong StrokeGradientStartPropertyId;
            internal ulong StrokeGradientEndPropertyId;
            internal ulong StrokeGradientHighlightLengthPropertyId;
            internal ulong StrokeGradientHighlightAnglePropertyId;
            internal ulong StrokeWidthPropertyId;
            internal ulong StrokeMiterLimitPropertyId;
            internal ulong TrimStartPropertyId;
            internal ulong TrimEndPropertyId;
            internal ulong TrimOffsetPropertyId;
            internal ulong DashOffsetPropertyId;
            internal readonly List<ulong> DashPropertyIds = new List<ulong>();

            internal bool HasStroke => (Flags & LottieMorphFlags.Stroke) != 0;
        }

        private readonly struct PathKeyframe
        {
            internal readonly float Time;
            internal readonly bool Hold;
            internal readonly float2 OutHandle;
            internal readonly float2 InHandle;
            internal readonly PathData Path;

            internal PathKeyframe(
                float time,
                bool hold,
                float2 outHandle,
                float2 inHandle,
                PathData path)
            {
                Time = time;
                Hold = hold;
                OutHandle = outHandle;
                InHandle = inHandle;
                Path = path;
            }
        }

        private readonly struct PathData
        {
            internal readonly float2[] Positions;
            internal readonly float2[] InTangents;
            internal readonly float2[] OutTangents;
            internal readonly bool Closed;

            internal PathData(
                float2[] positions,
                float2[] inTangents,
                float2[] outTangents,
                bool closed)
            {
                Positions = positions;
                InTangents = inTangents;
                OutTangents = outTangents;
                Closed = closed;
            }
        }
    }
}
