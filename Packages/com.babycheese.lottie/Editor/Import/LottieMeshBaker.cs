using System;
using System.Collections.Generic;
using BabyCheese.Lottie;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace BabyCheese.Lottie.Editor
{
    /// <summary>Bakes Lottie shape layers into deterministic frame geometry for the runtime IR.</summary>
    internal sealed class LottieMeshBaker
    {
        private const float PixelsPerUnit = 100f;
        private const float CurveTolerance = 0.45f;

        private readonly JObject composition;
        private readonly JArray layers;
        private readonly Dictionary<int, JObject> layersByIndex = new Dictionary<int, JObject>();
        private readonly List<string> warnings = new List<string>();
        private readonly int width;
        private readonly int height;

        private LottieMeshBaker(JObject composition)
        {
            this.composition = composition;
            layers = composition["layers"] as JArray ?? new JArray();
            width = composition.Value<int?>("w") ?? 0;
            height = composition.Value<int?>("h") ?? 0;

            for (var i = 0; i < layers.Count; i++)
            {
                if (layers[i] is not JObject layer)
                    continue;
                var index = layer.Value<int?>("ind");
                if (index.HasValue)
                    layersByIndex[index.Value] = layer;
            }
        }

        internal static LottieBakedMeshFrame[] Bake(
            JObject composition,
            out string diagnostic)
        {
            if (composition == null)
                throw new ArgumentNullException(nameof(composition));

            var baker = new LottieMeshBaker(composition);
            var frames = baker.BakeFrames();
            diagnostic = string.Join("\n", baker.warnings);
            return frames;
        }

        private LottieBakedMeshFrame[] BakeFrames()
        {
            var inFrame = composition.Value<float?>("ip") ?? 0f;
            var outFrame = composition.Value<float?>("op") ?? inFrame;
            var frameCount = Mathf.Max(0, Mathf.CeilToInt(outFrame - inFrame));
            var frames = new LottieBakedMeshFrame[frameCount];

            for (var i = 0; i < frameCount; i++)
                frames[i] = BakeFrame(inFrame + i);
            return frames;
        }

        private LottieBakedMeshFrame BakeFrame(float compositionFrame)
        {
            var vertices = new List<Vector3>(1024);
            var colors = new List<Color32>(1024);
            var triangles = new List<int>(2048);

            // Lottie stores the front-most layer first. Emit back-to-front for alpha blending.
            for (var i = layers.Count - 1; i >= 0; i--)
            {
                if (layers[i] is not JObject layer)
                {
                    AddWarning("Managed mesh bake skipped a malformed layer payload.");
                    continue;
                }
                if (layer.Value<bool?>("hd") == true)
                    continue;
                ReportUnsupportedLayerFallback(layer);
                if ((layer.Value<int?>("td") ?? 0) != 0)
                    continue; // A matte provider is not directly visible.
                if (compositionFrame < (layer.Value<float?>("ip") ?? float.MinValue) ||
                    compositionFrame >= (layer.Value<float?>("op") ?? float.MaxValue))
                    continue;

                int? layerType = TryReadInteger(layer["ty"], out var parsedLayerType)
                    ? parsedLayerType
                    : null;
                if (layerType == 3)
                    continue; // Null layers only contribute through parent transforms.
                if (layerType != 4)
                {
                    AddWarning($"Managed mesh bake skipped layer type {layerType?.ToString() ?? "missing"}.");
                    continue;
                }

                var matrix = EvaluateLayerWorldMatrix(layer, compositionFrame, 0, out var opacity);
                var localFrame = LayerFrame(layer, compositionFrame);
                if (layer["shapes"] is not JArray shapeItems)
                {
                    AddWarning("Managed mesh bake skipped a shape layer with a missing item array.");
                    continue;
                }
                RenderItems(
                    shapeItems,
                    localFrame,
                    matrix,
                    opacity,
                    null,
                    null,
                    vertices,
                    colors,
                    triangles);
            }

            return new LottieBakedMeshFrame(
                vertices.ToArray(),
                colors.ToArray(),
                triangles.ToArray(),
                CalculateBounds(vertices));
        }

        private static Bounds CalculateBounds(List<Vector3> vertices)
        {
            if (vertices.Count == 0)
                return new Bounds(Vector3.zero, Vector3.zero);

            var minimum = vertices[0];
            var maximum = vertices[0];
            for (var i = 1; i < vertices.Count; i++)
            {
                minimum = Vector3.Min(minimum, vertices[i]);
                maximum = Vector3.Max(maximum, vertices[i]);
            }

            var bounds = new Bounds();
            bounds.SetMinMax(minimum, maximum);
            return bounds;
        }

        private void RenderItems(
            JArray items,
            float frame,
            Matrix4x4 parentMatrix,
            float parentOpacity,
            JObject inheritedFill,
            JObject inheritedStroke,
            List<Vector3> vertices,
            List<Color32> colors,
            List<int> triangles)
        {
            if (items == null)
                return;

            var matrix = parentMatrix;
            var opacity = parentOpacity;
            JObject fill = null;
            JObject stroke = null;
            var hasTransform = false;
            var drawableCount = 0;

            if (HasUnsafePaintOrder(items))
                AddWarning("Managed mesh bake approximated unsupported shape-paint ordering.");

            for (var i = 0; i < items.Count; i++)
            {
                if (items[i] is not JObject item || item.Value<bool?>("hd") == true)
                    continue;
                switch (item.Value<string>("ty"))
                {
                    case "tr":
                        if (hasTransform)
                        {
                            AddWarning("Managed mesh bake skipped an additional transform in one shape group.");
                        }
                        else
                        {
                            matrix = parentMatrix * EvaluateTransform(item, frame, out var transformOpacity);
                            opacity = parentOpacity * transformOpacity;
                            hasTransform = true;
                        }
                        break;
                    case "fl":
                        if (fill == null)
                            fill = item;
                        else
                            AddWarning("Managed mesh bake skipped an additional fill style in one shape group.");
                        if (IsInteger(item["r"], 2))
                            AddWarning("Managed mesh bake ignored an even-odd fill rule.");
                        break;
                    case "st":
                        if (stroke == null)
                            stroke = item;
                        else
                            AddWarning("Managed mesh bake skipped an additional stroke style in one shape group.");

                        JToken dashPattern = item["d"];
                        if (dashPattern != null &&
                            (dashPattern is not JArray dashArray || dashArray.Count > 0))
                        {
                            AddWarning("Managed mesh bake rendered a dashed stroke as a solid stroke.");
                        }

                        TryReadInteger(item["lj"], out var lineJoin);
                        if (lineJoin == 2)
                            AddWarning("Managed mesh bake approximated round stroke joins without join arcs.");
                        else if (lineJoin == 3)
                            AddWarning("Managed mesh bake approximated bevel stroke joins.");
                        if (HasValue(item["ml2"]))
                            AddWarning("Managed mesh bake ignored an animated miter limit.");
                        if (!IsOptionalStrokeEnumValid(item["lc"]) ||
                            !IsOptionalStrokeEnumValid(item["lj"]))
                        {
                            AddWarning("Managed mesh bake replaced an invalid stroke cap or join with defaults.");
                        }
                        break;
                    case "gr":
                    case "sh":
                    case "el":
                    case "rc":
                    case "sr":
                        drawableCount++;
                        if (PropertyMayBeNonZero(item["os"]) ||
                            PropertyMayBeNonZero(item["is"]))
                        {
                            AddWarning("Managed mesh bake ignored polystar roundness.");
                        }
                        break;
                }
            }

            if (drawableCount > 1 &&
                (fill != null || stroke != null || inheritedFill != null || inheritedStroke != null))
            {
                AddWarning(
                    "Managed mesh bake rendered multiple shapes independently instead of as one compound paint scope.");
            }

            fill ??= inheritedFill;
            stroke ??= inheritedStroke;

            // Lottie stores front-most shape contents first, just like layers.
            for (var i = items.Count - 1; i >= 0; i--)
            {
                if (items[i] is not JObject item)
                {
                    AddWarning("Managed mesh bake skipped a malformed shape item.");
                    continue;
                }
                if (item.Value<bool?>("hd") == true)
                    continue;

                switch (item.Value<string>("ty"))
                {
                    case "gr":
                        if (item["it"] is JArray groupItems)
                            RenderItems(groupItems, frame, matrix, opacity, fill, stroke, vertices, colors, triangles);
                        else
                            AddWarning("Managed mesh bake skipped a shape group with a missing item array.");
                        break;
                    case "sh":
                    {
                        var path = EvaluatePath(item["ks"] as JObject, frame);
                        if (path.IsValid)
                            RenderPath(path, fill, stroke, frame, matrix, opacity, vertices, colors, triangles);
                        else
                            AddWarning("Managed mesh bake skipped a shape path with invalid geometry.");
                        break;
                    }
                    case "el":
                    {
                        var position = EvaluateVector(item["p"] as JObject, frame, Vector4.zero);
                        var size = EvaluateVector(item["s"] as JObject, frame, Vector4.zero);
                        var path = EllipsePath(new Vector2(position.x, position.y), new Vector2(size.x, size.y));
                        RenderPolyline(path, true, fill, stroke, frame, matrix, opacity, vertices, colors, triangles);
                        break;
                    }
                    case "rc":
                    {
                        var position = EvaluateVector(item["p"] as JObject, frame, Vector4.zero);
                        var size = EvaluateVector(item["s"] as JObject, frame, Vector4.zero);
                        var radius = EvaluateScalar(item["r"] as JObject, frame, 0f);
                        var path = RectanglePath(new Vector2(position.x, position.y), new Vector2(size.x, size.y), radius);
                        RenderPolyline(path, true, fill, stroke, frame, matrix, opacity, vertices, colors, triangles);
                        break;
                    }
                    case "sr":
                    {
                        var path = PolystarPath(item, frame);
                        RenderPolyline(path, true, fill, stroke, frame, matrix, opacity, vertices, colors, triangles);
                        break;
                    }
                    case "tr":
                    case "fl":
                    case "st":
                        break;
                    case "gf":
                        AddWarning("Managed mesh bake skipped a gradient fill style.");
                        break;
                    case "gs":
                        AddWarning("Managed mesh bake skipped a gradient stroke style.");
                        break;
                    case "tm":
                        AddWarning("Managed mesh bake skipped a trim-path modifier.");
                        break;
                    case "rp":
                        AddWarning("Managed mesh bake skipped a repeater modifier.");
                        break;
                    case "mm":
                        AddWarning("Managed mesh bake skipped a merge-path modifier.");
                        break;
                    case null:
                    case "":
                        AddWarning("Managed mesh bake skipped a shape item with a missing type.");
                        break;
                    default:
                        AddWarning($"Managed mesh bake skipped shape item type '{item.Value<string>("ty")}'.");
                        break;
                }
            }
        }

        private void RenderPath(
            PathSample path,
            JObject fill,
            JObject stroke,
            float frame,
            Matrix4x4 matrix,
            float opacity,
            List<Vector3> vertices,
            List<Color32> colors,
            List<int> triangles)
        {
            var flattened = new List<Vector2>(path.Vertices.Length * 4);
            Flatten(path, flattened);
            RenderPolyline(flattened, path.Closed, fill, stroke, frame, matrix, opacity, vertices, colors, triangles);
        }

        private void RenderPolyline(
            List<Vector2> points,
            bool closed,
            JObject fill,
            JObject stroke,
            float frame,
            Matrix4x4 matrix,
            float opacity,
            List<Vector3> vertices,
            List<Color32> colors,
            List<int> triangles)
        {
            RemoveDuplicatePoints(points, closed);
            if (points.Count < 2)
                return;

            if (fill != null && points.Count >= 3)
            {
                var color = EvaluatePaintColor(fill, frame, opacity);
                AddFill(points, matrix, color, vertices, colors, triangles);
            }

            if (stroke != null)
            {
                var width = Mathf.Max(0f, EvaluateScalar(stroke["w"] as JObject, frame, 0f));
                if (width > 0f)
                {
                    var color = EvaluatePaintColor(stroke, frame, opacity);
                    var lineCap = ReadIntegerOrDefault(stroke["lc"], 1);
                    var lineJoin = ReadIntegerOrDefault(stroke["lj"], 1);
                    var miterLimit = stroke.Value<float?>("ml") ?? 4f;
                    AddStroke(points, closed, width, lineCap, lineJoin, miterLimit, matrix, color, vertices, colors, triangles);
                }
            }
        }

        private void AddFill(
            List<Vector2> points,
            Matrix4x4 matrix,
            Color32 color,
            List<Vector3> vertices,
            List<Color32> colors,
            List<int> triangles)
        {
            var localTriangles = Triangulate(points);
            var baseVertex = vertices.Count;
            for (var i = 0; i < points.Count; i++)
            {
                vertices.Add(ToUnityPoint(matrix.MultiplyPoint3x4(points[i])));
                colors.Add(color);
            }
            for (var i = 0; i < localTriangles.Count; i++)
                triangles.Add(baseVertex + localTriangles[i]);
        }

        private void AddStroke(
            List<Vector2> points,
            bool closed,
            float width,
            int lineCap,
            int lineJoin,
            float miterLimit,
            Matrix4x4 matrix,
            Color32 color,
            List<Vector3> vertices,
            List<Color32> colors,
            List<int> triangles)
        {
            var count = points.Count;
            if (count < 2)
                return;

            var halfWidth = width * 0.5f;
            var left = new Vector2[count];
            var right = new Vector2[count];
            for (var i = 0; i < count; i++)
            {
                var previousIndex = i == 0 ? (closed ? count - 1 : 0) : i - 1;
                var nextIndex = i == count - 1 ? (closed ? 0 : count - 1) : i + 1;
                var previousDirection = SafeDirection(points[i] - points[previousIndex]);
                var nextDirection = SafeDirection(points[nextIndex] - points[i]);
                if (!closed && i == 0)
                    previousDirection = nextDirection;
                if (!closed && i == count - 1)
                    nextDirection = previousDirection;

                var previousNormal = new Vector2(-previousDirection.y, previousDirection.x);
                var nextNormal = new Vector2(-nextDirection.y, nextDirection.x);
                var miter = SafeDirection(previousNormal + nextNormal);
                var denominator = Vector2.Dot(miter, nextNormal);
                var miterLength = Mathf.Abs(denominator) > 0.0001f ? halfWidth / denominator : halfWidth;
                if (lineJoin != 1 || Mathf.Abs(miterLength) > Mathf.Max(1f, miterLimit) * halfWidth)
                {
                    miter = nextNormal;
                    miterLength = halfWidth;
                }
                var offset = miter * miterLength;
                left[i] = points[i] + offset;
                right[i] = points[i] - offset;
            }

            if (!closed && lineCap == 3)
            {
                var startDirection = SafeDirection(points[1] - points[0]);
                var endDirection = SafeDirection(points[count - 1] - points[count - 2]);
                left[0] -= startDirection * halfWidth;
                right[0] -= startDirection * halfWidth;
                left[count - 1] += endDirection * halfWidth;
                right[count - 1] += endDirection * halfWidth;
            }

            var baseVertex = vertices.Count;
            for (var i = 0; i < count; i++)
            {
                vertices.Add(ToUnityPoint(matrix.MultiplyPoint3x4(left[i])));
                colors.Add(color);
                vertices.Add(ToUnityPoint(matrix.MultiplyPoint3x4(right[i])));
                colors.Add(color);
            }

            var segmentCount = closed ? count : count - 1;
            for (var i = 0; i < segmentCount; i++)
            {
                var next = (i + 1) % count;
                var leftA = baseVertex + i * 2;
                var rightA = leftA + 1;
                var leftB = baseVertex + next * 2;
                var rightB = leftB + 1;
                triangles.Add(leftA);
                triangles.Add(rightA);
                triangles.Add(leftB);
                triangles.Add(rightA);
                triangles.Add(rightB);
                triangles.Add(leftB);
            }

            if (!closed && lineCap == 2)
            {
                AddRoundCap(points[0], SafeDirection(points[0] - points[1]), halfWidth, matrix, color, vertices, colors, triangles);
                AddRoundCap(points[count - 1], SafeDirection(points[count - 1] - points[count - 2]), halfWidth, matrix, color, vertices, colors, triangles);
            }
        }

        private void AddRoundCap(
            Vector2 center,
            Vector2 outward,
            float radius,
            Matrix4x4 matrix,
            Color32 color,
            List<Vector3> vertices,
            List<Color32> colors,
            List<int> triangles)
        {
            const int segments = 8;
            var baseVertex = vertices.Count;
            vertices.Add(ToUnityPoint(matrix.MultiplyPoint3x4(center)));
            colors.Add(color);
            var baseAngle = Mathf.Atan2(outward.y, outward.x) - Mathf.PI * 0.5f;
            for (var i = 0; i <= segments; i++)
            {
                var angle = baseAngle + Mathf.PI * i / segments;
                var point = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                vertices.Add(ToUnityPoint(matrix.MultiplyPoint3x4(point)));
                colors.Add(color);
                if (i == 0)
                    continue;
                triangles.Add(baseVertex);
                triangles.Add(baseVertex + i);
                triangles.Add(baseVertex + i + 1);
            }
        }

        private List<int> Triangulate(List<Vector2> points)
        {
            var result = new List<int>((points.Count - 2) * 3);
            var remaining = new List<int>(points.Count);
            var area = SignedArea(points);
            if (Mathf.Abs(area) < 0.00001f)
                return result;
            if (area > 0f)
            {
                for (var i = 0; i < points.Count; i++)
                    remaining.Add(i);
            }
            else
            {
                for (var i = points.Count - 1; i >= 0; i--)
                    remaining.Add(i);
            }

            var guard = points.Count * points.Count;
            while (remaining.Count > 2 && guard-- > 0)
            {
                var earFound = false;
                for (var i = 0; i < remaining.Count; i++)
                {
                    var previous = remaining[(i + remaining.Count - 1) % remaining.Count];
                    var current = remaining[i];
                    var next = remaining[(i + 1) % remaining.Count];
                    if (Cross(points[current] - points[previous], points[next] - points[current]) <= 0.000001f)
                        continue;

                    var containsPoint = false;
                    for (var j = 0; j < remaining.Count; j++)
                    {
                        var candidate = remaining[j];
                        if (candidate == previous || candidate == current || candidate == next)
                            continue;
                        if (PointInTriangle(points[candidate], points[previous], points[current], points[next]))
                        {
                            containsPoint = true;
                            break;
                        }
                    }
                    if (containsPoint)
                        continue;

                    result.Add(previous);
                    result.Add(current);
                    result.Add(next);
                    remaining.RemoveAt(i);
                    earFound = true;
                    break;
                }

                if (!earFound)
                    break;
            }

            if (remaining.Count > 2)
            {
                AddWarning("Managed triangulation encountered a non-simple contour; emitted a conservative fan fallback.");
                result.Clear();
                for (var i = 1; i < points.Count - 1; i++)
                {
                    result.Add(0);
                    result.Add(i);
                    result.Add(i + 1);
                }
            }
            return result;
        }

        private Matrix4x4 EvaluateLayerWorldMatrix(JObject layer, float compositionFrame, int depth, out float opacity)
        {
            if (depth > 32)
                throw new FormatException("Layer parenting exceeds 32 levels or contains a cycle.");

            var localFrame = LayerFrame(layer, compositionFrame);
            var local = EvaluateTransform(layer["ks"] as JObject, localFrame, out var localOpacity);
            opacity = localOpacity;

            var parentIndex = layer.Value<int?>("parent");
            if (!parentIndex.HasValue || !layersByIndex.TryGetValue(parentIndex.Value, out var parent))
                return local;

            var parentMatrix = EvaluateLayerWorldMatrix(parent, compositionFrame, depth + 1, out _);
            return parentMatrix * local;
        }

        private static float LayerFrame(JObject layer, float compositionFrame)
        {
            var stretch = layer.Value<float?>("sr") ?? 1f;
            if (Mathf.Abs(stretch) < 0.00001f)
                stretch = 1f;
            return (compositionFrame - (layer.Value<float?>("st") ?? 0f)) / stretch;
        }

        private static Matrix4x4 EvaluateTransform(JObject transform, float frame, out float opacity)
        {
            if (transform == null)
            {
                opacity = 1f;
                return Matrix4x4.identity;
            }

            var anchorValue = EvaluateVector(transform["a"] as JObject, frame, Vector4.zero);
            var positionValue = EvaluatePosition(transform["p"] as JObject, frame);
            var scaleValue = EvaluateVector(transform["s"] as JObject, frame, new Vector4(100f, 100f, 100f, 0f));
            var rotation = EvaluateScalar((transform["r"] ?? transform["rz"]) as JObject, frame, 0f);
            var skew = EvaluateScalar(transform["sk"] as JObject, frame, 0f);
            var skewAxis = EvaluateScalar(transform["sa"] as JObject, frame, 0f);
            opacity = Mathf.Clamp01(EvaluateScalar(transform["o"] as JObject, frame, 100f) * 0.01f);

            var anchor = new Vector3(anchorValue.x, anchorValue.y, 0f);
            var position = new Vector3(positionValue.x, positionValue.y, 0f);
            var scale = new Vector3(scaleValue.x * 0.01f, scaleValue.y * 0.01f, 1f);
            var matrix = Matrix4x4.Translate(position) * Matrix4x4.Rotate(Quaternion.Euler(0f, 0f, rotation));
            if (Mathf.Abs(skew) > 0.0001f)
            {
                var axis = Matrix4x4.Rotate(Quaternion.Euler(0f, 0f, skewAxis));
                var inverseAxis = Matrix4x4.Rotate(Quaternion.Euler(0f, 0f, -skewAxis));
                var shear = Matrix4x4.identity;
                shear.m01 = Mathf.Tan(-skew * Mathf.Deg2Rad);
                matrix = matrix * axis * shear * inverseAxis;
            }
            return matrix * Matrix4x4.Scale(scale) * Matrix4x4.Translate(-anchor);
        }

        private static Vector4 EvaluatePosition(JObject property, float frame)
        {
            if (property?.Value<bool?>("s") == true)
            {
                return new Vector4(
                    EvaluateScalar(property["x"] as JObject, frame, 0f),
                    EvaluateScalar(property["y"] as JObject, frame, 0f),
                    EvaluateScalar(property["z"] as JObject, frame, 0f),
                    0f);
            }
            return EvaluateVector(property, frame, Vector4.zero);
        }

        private static float EvaluateScalar(JObject property, float frame, float fallback)
        {
            return EvaluateVector(property, frame, new Vector4(fallback, 0f, 0f, 0f)).x;
        }

        private static Vector4 EvaluateVector(JObject property, float frame, Vector4 fallback)
        {
            if (property == null)
                return fallback;
            var animated = property.Value<int?>("a") == 1;
            var value = property["k"];
            if (!animated)
                return TokenToVector(value, fallback);
            if (value is not JArray keyframes || keyframes.Count == 0)
                return fallback;

            if (keyframes[0] is not JObject first)
                return fallback;
            if (frame <= (first.Value<float?>("t") ?? frame))
                return TokenToVector(first["s"], fallback);

            for (var i = 0; i < keyframes.Count - 1; i++)
            {
                if (keyframes[i] is not JObject start || keyframes[i + 1] is not JObject next)
                    continue;
                var startTime = start.Value<float?>("t") ?? 0f;
                var endTime = next.Value<float?>("t") ?? startTime;
                if (frame >= endTime)
                    continue;

                var startValue = TokenToVector(start["s"], fallback);
                if (start.Value<int?>("h") == 1 || endTime <= startTime)
                    return startValue;
                var endValue = TokenToVector(start["e"] ?? next["s"], startValue);
                var progress = Mathf.Clamp01((frame - startTime) / (endTime - startTime));
                var easedX = Ease(start, progress, 0);
                var easedY = Ease(start, progress, 1);
                var easedZ = Ease(start, progress, 2);
                var easedW = Ease(start, progress, 3);

                var spatialOut = TokenToVector(start["to"], Vector4.zero);
                var spatialIn = TokenToVector(start["ti"], Vector4.zero);
                if (spatialOut != Vector4.zero || spatialIn != Vector4.zero)
                {
                    var x = Cubic(startValue.x, startValue.x + spatialOut.x, endValue.x + spatialIn.x, endValue.x, easedX);
                    var y = Cubic(startValue.y, startValue.y + spatialOut.y, endValue.y + spatialIn.y, endValue.y, easedX);
                    var z = Cubic(startValue.z, startValue.z + spatialOut.z, endValue.z + spatialIn.z, endValue.z, easedX);
                    return new Vector4(x, y, z, Mathf.LerpUnclamped(startValue.w, endValue.w, easedW));
                }

                return new Vector4(
                    Mathf.LerpUnclamped(startValue.x, endValue.x, easedX),
                    Mathf.LerpUnclamped(startValue.y, endValue.y, easedY),
                    Mathf.LerpUnclamped(startValue.z, endValue.z, easedZ),
                    Mathf.LerpUnclamped(startValue.w, endValue.w, easedW));
            }

            return TokenToVector(((JObject)keyframes[keyframes.Count - 1])["s"], fallback);
        }

        private static float Ease(JObject keyframe, float progress, int component)
        {
            var outX = HandleComponent(keyframe["o"]?["x"], component, 0.333333f);
            var outY = HandleComponent(keyframe["o"]?["y"], component, 0f);
            var inX = HandleComponent(keyframe["i"]?["x"], component, 0.666667f);
            var inY = HandleComponent(keyframe["i"]?["y"], component, 1f);
            return LottieMath.CubicBezierEasing(progress, outX, outY, inX, inY);
        }

        private static float HandleComponent(JToken token, int component, float fallback)
        {
            if (token is JArray array)
            {
                if (array.Count == 0)
                    return fallback;
                return array[Mathf.Min(component, array.Count - 1)].Value<float>();
            }
            return token?.Value<float>() ?? fallback;
        }

        private static Vector4 TokenToVector(JToken token, Vector4 fallback)
        {
            if (token == null)
                return fallback;
            if (token.Type is JTokenType.Float or JTokenType.Integer)
                return new Vector4(token.Value<float>(), fallback.y, fallback.z, fallback.w);
            if (token is not JArray array || array.Count == 0)
                return fallback;
            if (array[0] is JArray nested)
                array = nested;

            return new Vector4(
                array.Count > 0 ? array[0].Value<float>() : fallback.x,
                array.Count > 1 ? array[1].Value<float>() : fallback.y,
                array.Count > 2 ? array[2].Value<float>() : fallback.z,
                array.Count > 3 ? array[3].Value<float>() : fallback.w);
        }

        private PathSample EvaluatePath(JObject property, float frame)
        {
            if (property == null)
                return default;
            var animated = property.Value<int?>("a") == 1;
            if (!animated)
                return ReadPath(UnwrapPath(property["k"]));
            if (property["k"] is not JArray keyframes || keyframes.Count == 0)
                return default;

            if (keyframes[0] is not JObject first)
                return default;
            if (frame <= (first.Value<float?>("t") ?? frame))
                return ReadPath(UnwrapPath(first["s"]));

            for (var i = 0; i < keyframes.Count - 1; i++)
            {
                if (keyframes[i] is not JObject start || keyframes[i + 1] is not JObject next)
                    continue;
                var startTime = start.Value<float?>("t") ?? 0f;
                var endTime = next.Value<float?>("t") ?? startTime;
                if (frame >= endTime)
                    continue;

                var startPath = ReadPath(UnwrapPath(start["s"]));
                if (start.Value<int?>("h") == 1 || endTime <= startTime)
                    return startPath;
                var endPath = ReadPath(UnwrapPath(start["e"] ?? next["s"]));
                if (!startPath.IsValid || !endPath.IsValid || startPath.Vertices.Length != endPath.Vertices.Length)
                {
                    AddWarning("A morphing path changed topology; managed fallback holds the previous topology.");
                    return startPath;
                }

                var progress = Mathf.Clamp01((frame - startTime) / (endTime - startTime));
                var eased = Ease(start, progress, 0);
                return PathSample.Lerp(startPath, endPath, eased);
            }

            return ReadPath(UnwrapPath(((JObject)keyframes[keyframes.Count - 1])["s"]));
        }

        private static JObject UnwrapPath(JToken token)
        {
            while (token is JArray array && array.Count > 0)
                token = array[0];
            return token as JObject;
        }

        private static PathSample ReadPath(JObject path)
        {
            if (path?["v"] is not JArray vertices || path["i"] is not JArray inTangents || path["o"] is not JArray outTangents)
                return default;
            var count = Mathf.Min(vertices.Count, Mathf.Min(inTangents.Count, outTangents.Count));
            if (count < 2)
                return default;

            var sampledVertices = new Vector2[count];
            var sampledIn = new Vector2[count];
            var sampledOut = new Vector2[count];
            for (var i = 0; i < count; i++)
            {
                sampledVertices[i] = TokenToVector2(vertices[i]);
                sampledIn[i] = TokenToVector2(inTangents[i]);
                sampledOut[i] = TokenToVector2(outTangents[i]);
            }
            return new PathSample(sampledVertices, sampledIn, sampledOut, path.Value<bool?>("c") == true);
        }

        private static Vector2 TokenToVector2(JToken token)
        {
            if (token is not JArray array)
                return Vector2.zero;
            return new Vector2(
                array.Count > 0 ? array[0].Value<float>() : 0f,
                array.Count > 1 ? array[1].Value<float>() : 0f);
        }

        private static void Flatten(PathSample path, List<Vector2> points)
        {
            points.Add(path.Vertices[0]);
            var segmentCount = path.Closed ? path.Vertices.Length : path.Vertices.Length - 1;
            for (var i = 0; i < segmentCount; i++)
            {
                var next = (i + 1) % path.Vertices.Length;
                var p0 = path.Vertices[i];
                var p1 = p0 + path.OutTangents[i];
                var p3 = path.Vertices[next];
                var p2 = p3 + path.InTangents[next];
                FlattenCubic(p0, p1, p2, p3, CurveTolerance * CurveTolerance, 0, points);
            }
        }

        private static void FlattenCubic(
            Vector2 p0,
            Vector2 p1,
            Vector2 p2,
            Vector2 p3,
            float toleranceSquared,
            int depth,
            List<Vector2> points)
        {
            if (depth >= 12 || CubicFlatnessSquared(p0, p1, p2, p3) <= toleranceSquared)
            {
                points.Add(p3);
                return;
            }

            var p01 = (p0 + p1) * 0.5f;
            var p12 = (p1 + p2) * 0.5f;
            var p23 = (p2 + p3) * 0.5f;
            var p012 = (p01 + p12) * 0.5f;
            var p123 = (p12 + p23) * 0.5f;
            var middle = (p012 + p123) * 0.5f;
            FlattenCubic(p0, p01, p012, middle, toleranceSquared, depth + 1, points);
            FlattenCubic(middle, p123, p23, p3, toleranceSquared, depth + 1, points);
        }

        private static float CubicFlatnessSquared(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3)
        {
            var chord = p3 - p0;
            var lengthSquared = chord.sqrMagnitude;
            if (lengthSquared < 0.000001f)
                return Mathf.Max((p1 - p0).sqrMagnitude, (p2 - p0).sqrMagnitude);
            var d1 = Cross(chord, p1 - p0);
            var d2 = Cross(chord, p2 - p0);
            return Mathf.Max(d1 * d1, d2 * d2) / lengthSquared;
        }

        private static List<Vector2> EllipsePath(Vector2 center, Vector2 size)
        {
            const int segments = 32;
            var points = new List<Vector2>(segments);
            var radius = size * 0.5f;
            for (var i = 0; i < segments; i++)
            {
                var angle = -Mathf.PI * 2f * i / segments;
                points.Add(center + new Vector2(Mathf.Cos(angle) * radius.x, Mathf.Sin(angle) * radius.y));
            }
            return points;
        }

        private static List<Vector2> RectanglePath(Vector2 center, Vector2 size, float radius)
        {
            radius = Mathf.Clamp(radius, 0f, Mathf.Min(Mathf.Abs(size.x), Mathf.Abs(size.y)) * 0.5f);
            if (radius <= 0.001f)
            {
                var half = size * 0.5f;
                return new List<Vector2>(4)
                {
                    center + new Vector2(-half.x, -half.y),
                    center + new Vector2(half.x, -half.y),
                    center + new Vector2(half.x, half.y),
                    center + new Vector2(-half.x, half.y)
                };
            }

            const int cornerSegments = 4;
            var result = new List<Vector2>(cornerSegments * 4);
            var x = Mathf.Abs(size.x) * 0.5f - radius;
            var y = Mathf.Abs(size.y) * 0.5f - radius;
            for (var corner = 0; corner < 4; corner++)
            {
                var cornerCenter = center + new Vector2(corner is 0 or 3 ? -x : x, corner < 2 ? -y : y);
                var startAngle = -Mathf.PI + corner * Mathf.PI * 0.5f;
                for (var i = 0; i < cornerSegments; i++)
                {
                    var angle = startAngle + i * Mathf.PI * 0.5f / (cornerSegments - 1);
                    result.Add(cornerCenter + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius);
                }
            }
            return result;
        }

        private static List<Vector2> PolystarPath(JObject shape, float frame)
        {
            var pointsValue = Mathf.Max(2f, EvaluateScalar(shape["pt"] as JObject, frame, 5f));
            var pointCount = Mathf.Max(2, Mathf.RoundToInt(pointsValue));
            var position = EvaluateVector(shape["p"] as JObject, frame, Vector4.zero);
            var rotation = (EvaluateScalar(shape["r"] as JObject, frame, 0f) - 90f) * Mathf.Deg2Rad;
            var outerRadius = EvaluateScalar(shape["or"] as JObject, frame, 0f);
            var innerRadius = EvaluateScalar(shape["ir"] as JObject, frame, outerRadius * 0.5f);
            var isStar = (shape.Value<int?>("sy") ?? 1) == 1;
            var vertexCount = isStar ? pointCount * 2 : pointCount;
            var result = new List<Vector2>(vertexCount);
            for (var i = 0; i < vertexCount; i++)
            {
                var radius = !isStar || (i & 1) == 0 ? outerRadius : innerRadius;
                var angle = rotation + Mathf.PI * 2f * i / vertexCount;
                result.Add(new Vector2(position.x, position.y) + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius);
            }
            return result;
        }

        private static Color32 EvaluatePaintColor(JObject paint, float frame, float inheritedOpacity)
        {
            var color = EvaluateVector(paint["c"] as JObject, frame, Vector4.one);
            var paintOpacity = Mathf.Clamp01(EvaluateScalar(paint["o"] as JObject, frame, 100f) * 0.01f);
            return (Color32)new Color(
                Mathf.Clamp01(color.x),
                Mathf.Clamp01(color.y),
                Mathf.Clamp01(color.z),
                Mathf.Clamp01(color.w * paintOpacity * inheritedOpacity));
        }

        private Vector3 ToUnityPoint(Vector3 lottiePoint)
        {
            return new Vector3(
                (lottiePoint.x - width * 0.5f) / PixelsPerUnit,
                (height * 0.5f - lottiePoint.y) / PixelsPerUnit,
                0f);
        }

        private static void RemoveDuplicatePoints(List<Vector2> points, bool closed)
        {
            for (var i = points.Count - 1; i > 0; i--)
            {
                if ((points[i] - points[i - 1]).sqrMagnitude < 0.000001f)
                    points.RemoveAt(i);
            }
            if (closed && points.Count > 2 && (points[0] - points[points.Count - 1]).sqrMagnitude < 0.000001f)
                points.RemoveAt(points.Count - 1);
        }

        private void ReportUnsupportedLayerFallback(JObject layer)
        {
            if (HasValue(layer["tm"]))
                AddWarning("Managed mesh bake ignored layer time remapping.");
            if (TokenIsNonZero(layer["ddd"]))
                AddWarning("Managed mesh bake ignored 3D layer transforms.");
            if (TokenIsNonZero(layer["ao"]))
                AddWarning("Managed mesh bake ignored layer auto-orient.");
            if (TokenIsNonZero(layer["mb"]))
                AddWarning("Managed mesh bake ignored layer motion blur.");
            if (HasContent(layer["sy"]))
                AddWarning("Managed mesh bake skipped layer styles.");
            if (TryReadInteger(layer["ty"], out var layerType) &&
                layerType == 4 && layer["shapes"] is not JArray)
            {
                AddWarning("Managed mesh bake skipped a shape layer with a missing item array.");
            }
        }

        private static bool HasUnsafePaintOrder(JArray items)
        {
            var remainingDrawables = 0;
            var firstFillIndex = -1;
            var firstStrokeIndex = -1;
            for (var itemIndex = 0; itemIndex < items.Count; itemIndex++)
            {
                JToken token = items[itemIndex];
                if (token is JObject item && item.Value<bool?>("hd") != true &&
                    IsDrawableType(item.Value<string>("ty")))
                {
                    remainingDrawables++;
                }
                if (token is not JObject paint || paint.Value<bool?>("hd") == true)
                    continue;
                string paintType = paint.Value<string>("ty");
                if (firstFillIndex < 0 && paintType == "fl")
                    firstFillIndex = itemIndex;
                if (firstStrokeIndex < 0 && paintType == "st")
                    firstStrokeIndex = itemIndex;
            }

            if (firstFillIndex >= 0 &&
                firstStrokeIndex >= 0 &&
                firstFillIndex < firstStrokeIndex)
            {
                return true;
            }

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
                    return true;
                }
            }
            return false;
        }

        private static bool PropertyMayBeNonZero(JToken property)
        {
            if (property is JObject objectProperty)
                return ValueMayBeNonZero(objectProperty["k"]);
            return ValueMayBeNonZero(property);
        }

        private static bool ValueMayBeNonZero(JToken token)
        {
            if (!HasValue(token))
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
            return !HasValue(token) || TryReadInteger(token, out var value) && value is >= 1 and <= 3;
        }

        private static int ReadIntegerOrDefault(JToken token, int fallback)
        {
            return TryReadInteger(token, out var value) ? value : fallback;
        }

        private static bool TryReadInteger(JToken token, out int value)
        {
            if (token?.Type == JTokenType.Integer)
            {
                value = token.Value<int>();
                return true;
            }
            value = 0;
            return false;
        }

        private static bool IsInteger(JToken token, int expected)
        {
            return TryReadInteger(token, out var value) && value == expected;
        }

        private static bool TokenIsNonZero(JToken token)
        {
            if (token?.Type == JTokenType.Boolean)
                return token.Value<bool>();
            return token?.Type is JTokenType.Integer or JTokenType.Float && token.Value<double>() != 0d;
        }

        private static bool HasContent(JToken token)
        {
            return HasValue(token) && (token is not JArray array || array.Count > 0);
        }

        private static bool HasValue(JToken token)
        {
            return token != null && token.Type is not JTokenType.Null and not JTokenType.Undefined;
        }

        private static bool IsDrawableType(string type)
        {
            return type is "gr" or "sh" or "el" or "rc" or "sr";
        }

        private static bool IsPaintType(string type)
        {
            return type is "fl" or "gf" or "st" or "gs";
        }

        private void AddWarning(string warning)
        {
            if (!warnings.Contains(warning))
                warnings.Add(warning);
        }

        private static Vector2 SafeDirection(Vector2 value)
        {
            var magnitude = value.magnitude;
            return magnitude > 0.00001f ? value / magnitude : Vector2.right;
        }

        private static float SignedArea(List<Vector2> points)
        {
            var area = 0f;
            for (var i = 0; i < points.Count; i++)
            {
                var next = (i + 1) % points.Count;
                area += points[i].x * points[next].y - points[next].x * points[i].y;
            }
            return area * 0.5f;
        }

        private static bool PointInTriangle(Vector2 point, Vector2 a, Vector2 b, Vector2 c)
        {
            const float epsilon = 0.000001f;
            var ab = Cross(b - a, point - a);
            var bc = Cross(c - b, point - b);
            var ca = Cross(a - c, point - c);
            return ab >= -epsilon && bc >= -epsilon && ca >= -epsilon;
        }

        private static float Cross(Vector2 a, Vector2 b)
        {
            return a.x * b.y - a.y * b.x;
        }

        private static float Cubic(float p0, float p1, float p2, float p3, float t)
        {
            var inverse = 1f - t;
            return inverse * inverse * inverse * p0 +
                   3f * inverse * inverse * t * p1 +
                   3f * inverse * t * t * p2 +
                   t * t * t * p3;
        }

        private readonly struct PathSample
        {
            internal readonly Vector2[] Vertices;
            internal readonly Vector2[] InTangents;
            internal readonly Vector2[] OutTangents;
            internal readonly bool Closed;

            internal bool IsValid => Vertices != null && InTangents != null && OutTangents != null && Vertices.Length > 1;

            internal PathSample(Vector2[] vertices, Vector2[] inTangents, Vector2[] outTangents, bool closed)
            {
                Vertices = vertices;
                InTangents = inTangents;
                OutTangents = outTangents;
                Closed = closed;
            }

            internal static PathSample Lerp(PathSample start, PathSample end, float progress)
            {
                var count = start.Vertices.Length;
                var vertices = new Vector2[count];
                var inTangents = new Vector2[count];
                var outTangents = new Vector2[count];
                for (var i = 0; i < count; i++)
                {
                    vertices[i] = Vector2.LerpUnclamped(start.Vertices[i], end.Vertices[i], progress);
                    inTangents[i] = Vector2.LerpUnclamped(start.InTangents[i], end.InTangents[i], progress);
                    outTangents[i] = Vector2.LerpUnclamped(start.OutTangents[i], end.OutTangents[i], progress);
                }
                return new PathSample(vertices, inTangents, outTangents, start.Closed);
            }
        }
    }
}
