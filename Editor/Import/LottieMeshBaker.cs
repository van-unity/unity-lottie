using System;
using System.Collections.Generic;
using BabyCheese.Lottie;
using LibTessDotNet;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace BabyCheese.Lottie.Editor
{
    /// <summary>Bakes Lottie shape layers into deterministic frame geometry for the runtime IR.</summary>
    internal sealed class LottieMeshBaker
    {
        private const float PixelsPerUnit = 100f;
        private const float CurveTolerance = 0.45f;
        private const int MaximumBakedFrameCount = 10000;
        private const int MaximumPolystarPoints = 4096;
        private const int MaximumFlattenedPointsPerShape = 65536;
        private const int MaximumVerticesPerFrame = LottieMorphIr.MaximumOutputVertices;
        private const int MaximumIndicesPerFrame = LottieMorphIr.MaximumOutputIndices;
        private const long MaximumAggregateVertices = 4L * 1024L * 1024L;
        private const long MaximumAggregateIndices = 12L * 1024L * 1024L;
        private const long MaximumMatteTriangleComparisons = 1000000L;

        private readonly JObject composition;
        private readonly JArray layers;
        private readonly Dictionary<int, JObject> layersByIndex = new Dictionary<int, JObject>();
        private readonly List<string> warnings = new List<string>();
        private readonly List<LottieBakedGradient> fragmentGradients =
            new List<LottieBakedGradient>();
        private readonly int width;
        private readonly int height;
        private readonly Func<bool> cancellation;
        private List<LottieBakedGradient> activeGradients;
        private Dictionary<List<Vector3>, List<LottieBakedGradientVertex>> activeGradientVertices;
        private HashSet<List<Vector3>> activeCpuGradientDestinations;
        private bool sawSupportedAlphaMatte;
        private bool sawUnsupportedTrackMatte;

        private LottieMeshBaker(JObject composition, Func<bool> cancellation)
        {
            this.composition = composition;
            this.cancellation = cancellation;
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
            return Bake(composition, out diagnostic, out _);
        }

        internal static LottieBakedMeshFrame[] Bake(
            JObject composition,
            out string diagnostic,
            out LottieFeature handledParityFeatures)
        {
            return Bake(
                composition,
                out diagnostic,
                out handledParityFeatures,
                null);
        }

        internal static LottieBakedMeshFrame[] Bake(
            JObject composition,
            out string diagnostic,
            out LottieFeature handledParityFeatures,
            Func<bool> cancellation)
        {
            if (composition == null)
                throw new ArgumentNullException(nameof(composition));

            var baker = new LottieMeshBaker(composition, cancellation);
            var frames = baker.BakeFrames();
            if (baker.sawSupportedAlphaMatte)
            {
                baker.AddWarning(
                    "Managed fallback baked alpha shape track-matte composition.");
            }
            diagnostic = string.Join("\n", baker.warnings);
            handledParityFeatures = baker.sawSupportedAlphaMatte &&
                                    !baker.sawUnsupportedTrackMatte
                ? LottieFeature.TrackMattes
                : LottieFeature.None;
            return frames;
        }

        private LottieBakedMeshFrame[] BakeFrames()
        {
            double inFrame = composition.Value<double?>("ip") ?? 0d;
            double outFrame = composition.Value<double?>("op") ?? inFrame;
            double duration = outFrame - inFrame;
            if (double.IsNaN(duration) || double.IsInfinity(duration) || duration <= 0d ||
                Math.Ceiling(duration) > MaximumBakedFrameCount)
            {
                throw new FormatException(
                    $"Managed mesh bake requires 1 through {MaximumBakedFrameCount} source frames.");
            }
            int frameCount = (int)Math.Ceiling(duration);
            var frames = new LottieBakedMeshFrame[frameCount];
            long aggregateVertices = 0L;
            long aggregateIndices = 0L;

            for (var i = 0; i < frameCount; i++)
            {
                ThrowIfCancelled();
                LottieBakedMeshFrame frame = BakeFrame((float)(inFrame + i));
                if (frame.Vertices.Length > MaximumVerticesPerFrame ||
                    frame.Indices.Length > MaximumIndicesPerFrame)
                {
                    throw new FormatException(
                        $"Managed mesh bake frame {i} exceeds the {MaximumVerticesPerFrame} vertex or " +
                        $"{MaximumIndicesPerFrame} index limit.");
                }
                aggregateVertices += frame.Vertices.Length;
                aggregateIndices += frame.Indices.Length;
                if (aggregateVertices > MaximumAggregateVertices ||
                    aggregateIndices > MaximumAggregateIndices)
                {
                    throw new FormatException(
                        $"Managed mesh bake exceeds the {MaximumAggregateVertices} aggregate vertex or " +
                        $"{MaximumAggregateIndices} aggregate index limit.");
                }
                frames[i] = frame;
            }
            return frames;
        }

        private LottieBakedMeshFrame BakeFrame(float compositionFrame)
        {
            var vertices = new List<Vector3>(1024);
            var colors = new List<Color32>(1024);
            var gradientVertices = new List<LottieBakedGradientVertex>(1024);
            var layerOwners = new List<int>(1024);
            var triangles = new List<int>(2048);
            activeGradients = new List<LottieBakedGradient>();
            activeGradientVertices =
                new Dictionary<List<Vector3>, List<LottieBakedGradientVertex>>();
            activeCpuGradientDestinations = new HashSet<List<Vector3>>();
            RegisterGradientDestination(vertices, gradientVertices, false);

            try
            {
                // Lottie stores the front-most layer first. Emit back-to-front for alpha blending.
                for (var i = layers.Count - 1; i >= 0; i--)
                {
                    ThrowIfCancelled();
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

                    int matteType = ReadIntegerOrDefault(layer["tt"], 0);
                    JObject matteLayer = i > 0 ? layers[i - 1] as JObject : null;
                    bool supportedAlphaMatte = matteType == 1 &&
                                               matteLayer != null &&
                                               IsInteger(matteLayer["ty"], 4) &&
                                               matteLayer["shapes"] is JArray;
                    if (matteType != 0 && !supportedAlphaMatte)
                        sawUnsupportedTrackMatte = true;
                    if (supportedAlphaMatte)
                    {
                        sawSupportedAlphaMatte = true;
                        var contentVertices = new List<Vector3>();
                        var contentColors = new List<Color32>();
                        var contentGradientVertices = new List<LottieBakedGradientVertex>();
                        var contentTriangles = new List<int>();
                        var matteVertices = new List<Vector3>();
                        var matteColors = new List<Color32>();
                        var matteGradientVertices = new List<LottieBakedGradientVertex>();
                        var matteTriangles = new List<int>();
                        RegisterGradientDestination(
                            contentVertices,
                            contentGradientVertices,
                            false);
                        RegisterGradientDestination(
                            matteVertices,
                            matteGradientVertices,
                            true);
                        RenderShapeLayer(
                            layer,
                            compositionFrame,
                            contentVertices,
                            contentColors,
                            contentTriangles);
                        RenderShapeLayer(
                            matteLayer,
                            compositionFrame,
                            matteVertices,
                            matteColors,
                            matteTriangles);
                        int firstClippedVertex = vertices.Count;
                        AppendAlphaMatte(
                            contentVertices,
                            contentColors,
                            contentGradientVertices,
                            contentTriangles,
                            matteVertices,
                            matteColors,
                            matteTriangles,
                            vertices,
                            colors,
                            gradientVertices,
                            triangles);
                        AppendLayerOwners(layerOwners, vertices.Count - firstClippedVertex, -1);
                        continue;
                    }

                    int firstLayerVertex = vertices.Count;
                    RenderShapeLayer(layer, compositionFrame, vertices, colors, triangles);
                    AppendLayerOwners(layerOwners, vertices.Count - firstLayerVertex, i);
                }

                return new LottieBakedMeshFrame(
                    vertices.ToArray(),
                    colors.ToArray(),
                    layerOwners.ToArray(),
                    gradientVertices.ToArray(),
                    activeGradients.ToArray(),
                    triangles.ToArray(),
                    CalculateBounds(vertices));
            }
            finally
            {
                activeCpuGradientDestinations = null;
                activeGradientVertices = null;
                activeGradients = null;
            }
        }

        private void ThrowIfCancelled()
        {
            if (cancellation != null && cancellation())
                throw new OperationCanceledException("Lottie mesh baking was cancelled.");
        }

        private void RegisterGradientDestination(
            List<Vector3> vertices,
            List<LottieBakedGradientVertex> gradientVertices,
            bool evaluateOnCpu)
        {
            activeGradientVertices.Add(vertices, gradientVertices);
            if (evaluateOnCpu)
                activeCpuGradientDestinations.Add(vertices);
        }

        private static void AppendLayerOwners(List<int> destination, int count, int owner)
        {
            for (var index = 0; index < count; index++)
                destination.Add(owner);
        }

        private void RenderShapeLayer(
            JObject layer,
            float compositionFrame,
            List<Vector3> vertices,
            List<Color32> colors,
            List<int> triangles)
        {
            if (layer == null || layer.Value<bool?>("hd") == true ||
                compositionFrame < (layer.Value<float?>("ip") ?? float.MinValue) ||
                compositionFrame >= (layer.Value<float?>("op") ?? float.MaxValue))
            {
                return;
            }

            int? layerType = TryReadInteger(layer["ty"], out var parsedLayerType)
                ? parsedLayerType
                : null;
            if (layerType == 3)
                return;
            if (layerType != 4)
            {
                AddWarning($"Managed mesh bake skipped layer type {layerType?.ToString() ?? "missing"}.");
                return;
            }

            Matrix4x4 matrix = EvaluateLayerWorldMatrix(layer, compositionFrame, 0, out float opacity);
            if (layer["shapes"] is not JArray shapeItems)
            {
                AddWarning("Managed mesh bake skipped a shape layer with a missing item array.");
                return;
            }
            RenderItems(
                shapeItems,
                compositionFrame,
                matrix,
                opacity,
                null,
                null,
                null,
                vertices,
                colors,
                triangles);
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

        private static void AppendAlphaMatte(
            List<Vector3> contentVertices,
            List<Color32> contentColors,
            List<LottieBakedGradientVertex> contentGradientVertices,
            List<int> contentTriangles,
            List<Vector3> matteVertices,
            List<Color32> matteColors,
            List<int> matteTriangles,
            List<Vector3> destinationVertices,
            List<Color32> destinationColors,
            List<LottieBakedGradientVertex> destinationGradientVertices,
            List<int> destinationTriangles)
        {
            if (contentTriangles.Count < 3 || matteTriangles.Count < 3)
                return;
            long comparisons = (long)(contentTriangles.Count / 3) * (matteTriangles.Count / 3);
            if (comparisons > MaximumMatteTriangleComparisons)
            {
                throw new FormatException(
                    $"Managed alpha-matte bake exceeds the {MaximumMatteTriangleComparisons} triangle-comparison limit.");
            }

            for (var contentIndex = 0;
                 contentIndex + 2 < contentTriangles.Count;
                 contentIndex += 3)
            {
                int contentA = contentTriangles[contentIndex];
                int contentB = contentTriangles[contentIndex + 1];
                int contentC = contentTriangles[contentIndex + 2];
                var sourceTriangle = new List<MatteClipVertex>(3)
                {
                    new MatteClipVertex(
                        contentVertices[contentA],
                        contentColors[contentA],
                        contentGradientVertices[contentA]),
                    new MatteClipVertex(
                        contentVertices[contentB],
                        contentColors[contentB],
                        contentGradientVertices[contentB]),
                    new MatteClipVertex(
                        contentVertices[contentC],
                        contentColors[contentC],
                        contentGradientVertices[contentC])
                };

                for (var matteIndex = 0;
                     matteIndex + 2 < matteTriangles.Count;
                     matteIndex += 3)
                {
                    int matteA = matteTriangles[matteIndex];
                    int matteB = matteTriangles[matteIndex + 1];
                    int matteC = matteTriangles[matteIndex + 2];
                    Vector3 first = matteVertices[matteA];
                    Vector3 second = matteVertices[matteB];
                    Vector3 third = matteVertices[matteC];
                    List<MatteClipVertex> clipped = ClipToTriangle(
                        sourceTriangle,
                        first,
                        second,
                        third);
                    if (clipped.Count < 3 || Mathf.Abs(SignedArea(clipped)) <= 0.00000001f)
                        continue;

                    var baseVertex = destinationVertices.Count;
                    for (var vertexIndex = 0; vertexIndex < clipped.Count; vertexIndex++)
                    {
                        if (destinationVertices.Count >= MaximumVerticesPerFrame)
                        {
                            throw new FormatException(
                                $"Managed mesh bake exceeds the {MaximumVerticesPerFrame} vertex-per-frame limit.");
                        }
                        MatteClipVertex vertex = clipped[vertexIndex];
                        float matteAlpha = SampleTriangleAlpha(
                            vertex.Position,
                            first,
                            second,
                            third,
                            matteColors[matteA].a,
                            matteColors[matteB].a,
                            matteColors[matteC].a);
                        Color32 color = vertex.Color;
                        color.a = (byte)Mathf.Clamp(
                            Mathf.RoundToInt(color.a * matteAlpha),
                            0,
                            byte.MaxValue);
                        destinationVertices.Add(vertex.Position);
                        destinationColors.Add(color);
                        // Alpha-matte coverage is baked into the clipped vertex alpha. Keep the
                        // existing CPU-sampled gradient fallback for this parity-only composition.
                        destinationGradientVertices.Add(LottieBakedGradientVertex.None);
                    }

                    for (var fanIndex = 1; fanIndex + 1 < clipped.Count; fanIndex++)
                    {
                        destinationTriangles.Add(baseVertex);
                        destinationTriangles.Add(baseVertex + fanIndex);
                        destinationTriangles.Add(baseVertex + fanIndex + 1);
                    }
                }
            }
        }

        private static List<MatteClipVertex> ClipToTriangle(
            List<MatteClipVertex> polygon,
            Vector3 first,
            Vector3 second,
            Vector3 third)
        {
            float orientation = Cross(second - first, third - first);
            if (Mathf.Abs(orientation) <= 0.00000001f)
                return new List<MatteClipVertex>();

            List<MatteClipVertex> result = polygon;
            result = ClipToEdge(result, first, second, orientation);
            result = ClipToEdge(result, second, third, orientation);
            result = ClipToEdge(result, third, first, orientation);
            return result;
        }

        private static List<MatteClipVertex> ClipToEdge(
            List<MatteClipVertex> polygon,
            Vector3 edgeStart,
            Vector3 edgeEnd,
            float orientation)
        {
            var result = new List<MatteClipVertex>(polygon.Count + 1);
            if (polygon.Count == 0)
                return result;

            Vector3 edge = edgeEnd - edgeStart;
            MatteClipVertex previous = polygon[polygon.Count - 1];
            bool previousInside = orientation *
                                  Cross(edge, previous.Position - edgeStart) >= -0.00000001f;
            for (var index = 0; index < polygon.Count; index++)
            {
                MatteClipVertex current = polygon[index];
                bool currentInside = orientation *
                                     Cross(edge, current.Position - edgeStart) >= -0.00000001f;
                if (currentInside)
                {
                    if (!previousInside)
                        result.Add(IntersectClipEdge(previous, current, edgeStart, edge));
                    result.Add(current);
                }
                else if (previousInside)
                {
                    result.Add(IntersectClipEdge(previous, current, edgeStart, edge));
                }
                previous = current;
                previousInside = currentInside;
            }
            return result;
        }

        private static MatteClipVertex IntersectClipEdge(
            MatteClipVertex start,
            MatteClipVertex end,
            Vector3 edgeStart,
            Vector3 edge)
        {
            Vector3 direction = end.Position - start.Position;
            float denominator = Cross(edge, direction);
            float progress = Mathf.Abs(denominator) > 0.00000001f
                ? Cross(edge, edgeStart - start.Position) / denominator
                : 0f;
            progress = Mathf.Clamp01(progress);
            Color color = Color.LerpUnclamped((Color)start.Color, (Color)end.Color, progress);
            if (start.Gradient.Selector != end.Gradient.Selector)
            {
                throw new InvalidOperationException(
                    "A managed gradient triangle contained inconsistent gradient selectors.");
            }
            return new MatteClipVertex(
                Vector3.LerpUnclamped(start.Position, end.Position, progress),
                (Color32)color,
                new LottieBakedGradientVertex(
                    Vector2.LerpUnclamped(
                        start.Gradient.Coordinate,
                        end.Gradient.Coordinate,
                        progress),
                    start.Gradient.Selector));
        }

        private static float SampleTriangleAlpha(
            Vector3 point,
            Vector3 first,
            Vector3 second,
            Vector3 third,
            byte firstAlpha,
            byte secondAlpha,
            byte thirdAlpha)
        {
            float denominator = Cross(second - first, third - first);
            if (Mathf.Abs(denominator) <= 0.00000001f)
                return 0f;
            float firstWeight = Cross(second - point, third - point) / denominator;
            float secondWeight = Cross(third - point, first - point) / denominator;
            float thirdWeight = 1f - firstWeight - secondWeight;
            return Mathf.Clamp01(
                (firstWeight * firstAlpha + secondWeight * secondAlpha +
                 thirdWeight * thirdAlpha) / byte.MaxValue);
        }

        private static float SignedArea(List<MatteClipVertex> polygon)
        {
            float area = 0f;
            for (var index = 0; index < polygon.Count; index++)
            {
                Vector3 current = polygon[index].Position;
                Vector3 next = polygon[(index + 1) % polygon.Count].Position;
                area += current.x * next.y - next.x * current.y;
            }
            return area * 0.5f;
        }

        private static float Cross(Vector3 first, Vector3 second)
        {
            return first.x * second.y - first.y * second.x;
        }

        private void RenderItems(
            JArray items,
            float frame,
            Matrix4x4 parentMatrix,
            float parentOpacity,
            JObject inheritedFill,
            JObject inheritedStroke,
            JObject inheritedTrim,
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
            JObject trim = null;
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
                    case "gf":
                        if (fill == null)
                            fill = item;
                        else
                            AddWarning("Managed mesh bake skipped an additional fill style in one shape group.");
                        break;
                    case "st":
                    case "gs":
                        if (stroke == null)
                            stroke = item;
                        else
                            AddWarning("Managed mesh bake skipped an additional stroke style in one shape group.");
                        if (!IsOptionalStrokeEnumValid(item["lc"]) ||
                            !IsOptionalStrokeEnumValid(item["lj"]))
                        {
                            AddWarning("Managed mesh bake replaced an invalid stroke cap or join with defaults.");
                        }
                        break;
                    case "tm":
                        if (trim == null)
                            trim = item;
                        else
                            AddWarning("Managed mesh bake skipped an additional trim-path modifier in one shape group.");
                        break;
                    case "sh":
                    case "el":
                    case "rc":
                    case "sr":
                        drawableCount++;
                        break;
                }
            }

            fill ??= inheritedFill;
            stroke ??= inheritedStroke;
            trim ??= inheritedTrim;

            bool compoundFill = drawableCount > 1 && fill != null;
            if (compoundFill)
            {
                var contours = new List<PolylineSample>(drawableCount);
                for (var itemIndex = 0; itemIndex < items.Count; itemIndex++)
                {
                    if (items[itemIndex] is not JObject item || item.Value<bool?>("hd") == true ||
                        !TryGetPolyline(item, frame, out List<Vector2> contour, out bool closed))
                    {
                        continue;
                    }

                    RemoveDuplicatePoints(contour, closed);
                    List<PolylineSample> trimmed = ApplyTrim(contour, closed, trim, frame);
                    for (var trimIndex = 0; trimIndex < trimmed.Count; trimIndex++)
                    {
                        if (trimmed[trimIndex].Closed && trimmed[trimIndex].Points.Count >= 3)
                            contours.Add(trimmed[trimIndex]);
                    }
                }

                if (contours.Count > 0)
                {
                    AddCompoundFill(
                        contours,
                        IsInteger(fill["r"], 2),
                        matrix,
                        EvaluatePaint(fill, frame, opacity),
                        vertices,
                        colors,
                        triangles);
                }
            }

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
                            RenderItems(
                                groupItems,
                                frame,
                                matrix,
                                opacity,
                                fill,
                                stroke,
                                trim,
                                vertices,
                                colors,
                                triangles);
                        else
                            AddWarning("Managed mesh bake skipped a shape group with a missing item array.");
                        break;
                    case "sh":
                    {
                        var path = EvaluatePath(item["ks"] as JObject, frame);
                        if (path.IsValid)
                            RenderPath(path, compoundFill ? null : fill, stroke, trim, frame, matrix, opacity, vertices, colors, triangles);
                        else
                            AddWarning("Managed mesh bake skipped a shape path with invalid geometry.");
                        break;
                    }
                    case "el":
                    {
                        var position = EvaluateVector(item["p"] as JObject, frame, Vector4.zero);
                        var size = EvaluateVector(item["s"] as JObject, frame, Vector4.zero);
                        var path = EllipsePath(new Vector2(position.x, position.y), new Vector2(size.x, size.y));
                        RenderPolyline(path, true, compoundFill ? null : fill, stroke, trim, frame, matrix, opacity, vertices, colors, triangles);
                        break;
                    }
                    case "rc":
                    {
                        var position = EvaluateVector(item["p"] as JObject, frame, Vector4.zero);
                        var size = EvaluateVector(item["s"] as JObject, frame, Vector4.zero);
                        var radius = EvaluateScalar(item["r"] as JObject, frame, 0f);
                        var path = RectanglePath(new Vector2(position.x, position.y), new Vector2(size.x, size.y), radius);
                        RenderPolyline(path, true, compoundFill ? null : fill, stroke, trim, frame, matrix, opacity, vertices, colors, triangles);
                        break;
                    }
                    case "sr":
                    {
                        var path = PolystarPath(item, frame);
                        RenderPolyline(path, true, compoundFill ? null : fill, stroke, trim, frame, matrix, opacity, vertices, colors, triangles);
                        break;
                    }
                    case "tr":
                    case "fl":
                    case "st":
                    case "gf":
                    case "gs":
                    case "tm":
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

        private bool TryGetPolyline(
            JObject item,
            float frame,
            out List<Vector2> points,
            out bool closed)
        {
            points = null;
            closed = false;
            switch (item?.Value<string>("ty"))
            {
                case "sh":
                    PathSample path = EvaluatePath(item["ks"] as JObject, frame);
                    if (!path.IsValid)
                        return false;
                    points = new List<Vector2>(path.Vertices.Length * 4);
                    Flatten(path, points);
                    closed = path.Closed;
                    return true;
                case "el":
                {
                    Vector4 position = EvaluateVector(item["p"] as JObject, frame, Vector4.zero);
                    Vector4 size = EvaluateVector(item["s"] as JObject, frame, Vector4.zero);
                    points = EllipsePath(
                        new Vector2(position.x, position.y),
                        new Vector2(size.x, size.y));
                    closed = true;
                    return true;
                }
                case "rc":
                {
                    Vector4 position = EvaluateVector(item["p"] as JObject, frame, Vector4.zero);
                    Vector4 size = EvaluateVector(item["s"] as JObject, frame, Vector4.zero);
                    float radius = EvaluateScalar(item["r"] as JObject, frame, 0f);
                    points = RectanglePath(
                        new Vector2(position.x, position.y),
                        new Vector2(size.x, size.y),
                        radius);
                    closed = true;
                    return true;
                }
                case "sr":
                    points = PolystarPath(item, frame);
                    closed = true;
                    return true;
                default:
                    return false;
            }
        }

        private void RenderPath(
            PathSample path,
            JObject fill,
            JObject stroke,
            JObject trim,
            float frame,
            Matrix4x4 matrix,
            float opacity,
            List<Vector3> vertices,
            List<Color32> colors,
            List<int> triangles)
        {
            var flattened = new List<Vector2>(path.Vertices.Length * 4);
            Flatten(path, flattened);
            RenderPolyline(
                flattened,
                path.Closed,
                fill,
                stroke,
                trim,
                frame,
                matrix,
                opacity,
                vertices,
                colors,
                triangles);
        }

        private void RenderPolyline(
            List<Vector2> points,
            bool closed,
            JObject fill,
            JObject stroke,
            JObject trim,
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

            List<PolylineSample> trimmedPaths = ApplyTrim(points, closed, trim, frame);
            if (fill != null)
            {
                PaintSample paint = EvaluatePaint(fill, frame, opacity);
                for (var pathIndex = 0; pathIndex < trimmedPaths.Count; pathIndex++)
                {
                    PolylineSample path = trimmedPaths[pathIndex];
                    if (path.Closed && path.Points.Count >= 3)
                    {
                        AddFill(
                            path.Points,
                            IsInteger(fill["r"], 2),
                            matrix,
                            paint,
                            vertices,
                            colors,
                            triangles);
                    }
                }
            }

            if (stroke != null)
            {
                var width = Mathf.Max(0f, EvaluateScalar(stroke["w"] as JObject, frame, 0f));
                if (width > 0f)
                {
                    PaintSample paint = EvaluatePaint(stroke, frame, opacity);
                    var lineCap = ReadIntegerOrDefault(stroke["lc"], 1);
                    var lineJoin = ReadIntegerOrDefault(stroke["lj"], 1);
                    var miterLimit = HasValue(stroke["ml2"])
                        ? EvaluateScalar(stroke["ml2"] as JObject, frame, 4f)
                        : stroke.Value<float?>("ml") ?? 4f;
                    for (var pathIndex = 0; pathIndex < trimmedPaths.Count; pathIndex++)
                    {
                        PolylineSample path = trimmedPaths[pathIndex];
                        List<PolylineSample> dashedPaths = ApplyDashes(
                            path.Points,
                            path.Closed,
                            stroke,
                            frame);
                        for (var dashIndex = 0; dashIndex < dashedPaths.Count; dashIndex++)
                        {
                            PolylineSample dash = dashedPaths[dashIndex];
                            AddStroke(
                                dash.Points,
                                dash.Closed,
                                width,
                                lineCap,
                                lineJoin,
                                miterLimit,
                                matrix,
                                paint,
                                vertices,
                                colors,
                                triangles);
                        }
                    }
                }
            }
        }

        private void AddFill(
            List<Vector2> points,
            bool evenOdd,
            Matrix4x4 matrix,
            PaintSample paint,
            List<Vector3> vertices,
            List<Color32> colors,
            List<int> triangles)
        {
            AddCompoundFill(
                new List<PolylineSample>(1) { new PolylineSample(points, true) },
                evenOdd,
                matrix,
                paint,
                vertices,
                colors,
                triangles);
        }

        private void AddCompoundFill(
            List<PolylineSample> contours,
            bool evenOdd,
            Matrix4x4 matrix,
            PaintSample paint,
            List<Vector3> vertices,
            List<Color32> colors,
            List<int> triangles)
        {
            var tessellator = new Tess { NoEmptyPolygons = true };
            for (var contourIndex = 0; contourIndex < contours.Count; contourIndex++)
            {
                List<Vector2> points = contours[contourIndex].Points;
                var contour = new ContourVertex[points.Count];
                for (var pointIndex = 0; pointIndex < points.Count; pointIndex++)
                {
                    Vector2 point = points[pointIndex];
                    contour[pointIndex].Position = new Vec3(point.x, point.y, 0f);
                }
                tessellator.AddContour(contour, ContourOrientation.Original);
            }

            tessellator.Tessellate(
                evenOdd ? WindingRule.EvenOdd : WindingRule.NonZero,
                ElementType.Polygons,
                3);
            if (tessellator.VertexCount == 0 || tessellator.ElementCount == 0)
                return;

            var baseVertex = vertices.Count;
            for (var vertexIndex = 0; vertexIndex < tessellator.VertexCount; vertexIndex++)
            {
                Vec3 position = tessellator.Vertices[vertexIndex].Position;
                var point = new Vector2(position.X, position.Y);
                AddVertex(point, matrix, paint, vertices, colors);
            }
            for (var elementIndex = 0;
                 elementIndex < tessellator.ElementCount * 3;
                 elementIndex++)
            {
                int localIndex = tessellator.Elements[elementIndex];
                if (localIndex != Tess.Undef)
                    triangles.Add(baseVertex + localIndex);
            }
        }

        private List<PolylineSample> ApplyTrim(
            List<Vector2> points,
            bool closed,
            JObject trim,
            float frame)
        {
            if (trim == null)
                return new List<PolylineSample>(1) { new PolylineSample(points, closed) };

            float startPercent = EvaluateScalar(trim["s"] as JObject, frame, 0f);
            float endPercent = EvaluateScalar(trim["e"] as JObject, frame, 100f);
            float offsetDegrees = EvaluateScalar(trim["o"] as JObject, frame, 0f);
            if (!IsFinite(startPercent) || !IsFinite(endPercent) || !IsFinite(offsetDegrees))
            {
                AddWarning("Managed mesh bake skipped a trim-path modifier with non-finite values.");
                return new List<PolylineSample>();
            }

            if (Mathf.Abs(endPercent - startPercent) >= 99.999f)
                return new List<PolylineSample>(1) { new PolylineSample(points, closed) };

            float offset = offsetDegrees / 360f;
            float start = Mathf.Repeat(startPercent * 0.01f + offset, 1f);
            float end = Mathf.Repeat(endPercent * 0.01f + offset, 1f);
            if (Mathf.Abs(start - end) <= 0.000001f)
                return new List<PolylineSample>();

            var result = new List<PolylineSample>(2);
            if (start < end)
            {
                AddRangeIfRenderable(result, ExtractPolylineRange(points, closed, start, end));
            }
            else
            {
                AddRangeIfRenderable(result, ExtractPolylineRange(points, closed, start, 1f));
                AddRangeIfRenderable(result, ExtractPolylineRange(points, closed, 0f, end));
            }
            return result;
        }

        private static List<PolylineSample> ApplyDashes(
            List<Vector2> points,
            bool closed,
            JObject stroke,
            float frame)
        {
            if (stroke?["d"] is not JArray dashItems || dashItems.Count == 0)
                return new List<PolylineSample>(1) { new PolylineSample(points, closed) };

            var pattern = new List<float>(dashItems.Count);
            float offset = 0f;
            foreach (JToken token in dashItems)
            {
                if (token is not JObject item)
                    continue;
                string name = item.Value<string>("n");
                float value = EvaluateScalar(item["v"] as JObject, frame, 0f);
                if (name == "o")
                    offset = value;
                else if (name is "d" or "g" || string.IsNullOrEmpty(name))
                    pattern.Add(value);
            }

            if (pattern.Count == 0)
                return new List<PolylineSample>(1) { new PolylineSample(points, closed) };
            for (var index = 0; index < pattern.Count; index++)
            {
                if (pattern[index] < 0f)
                    return new List<PolylineSample>(1) { new PolylineSample(points, closed) };
            }
            if ((pattern.Count & 1) != 0)
            {
                int originalCount = pattern.Count;
                for (var index = 0; index < originalCount; index++)
                    pattern.Add(pattern[index]);
            }

            float patternLength = 0f;
            for (var index = 0; index < pattern.Count; index++)
                patternLength += pattern[index];
            float pathLength = GetPolylineLength(points, closed);
            if (patternLength <= 0.00001f || pathLength <= 0.00001f)
                return new List<PolylineSample>(1) { new PolylineSample(points, closed) };

            float phase = Mathf.Repeat(offset, patternLength);
            var patternIndex = 0;
            var zeroGuard = pattern.Count * 2;
            while (phase >= pattern[patternIndex] && zeroGuard-- > 0)
            {
                phase -= pattern[patternIndex];
                patternIndex = (patternIndex + 1) % pattern.Count;
            }

            float remainingPattern = Mathf.Max(0f, pattern[patternIndex] - phase);
            float distance = 0f;
            var result = new List<PolylineSample>();
            var guard = Mathf.CeilToInt(pathLength / Mathf.Max(0.00001f, patternLength)) *
                        pattern.Count + pattern.Count * 2;
            while (distance < pathLength - 0.00001f && guard-- > 0)
            {
                if (remainingPattern <= 0.00001f)
                {
                    patternIndex = (patternIndex + 1) % pattern.Count;
                    remainingPattern = pattern[patternIndex];
                    continue;
                }

                float next = Mathf.Min(pathLength, distance + remainingPattern);
                if ((patternIndex & 1) == 0)
                {
                    AddRangeIfRenderable(
                        result,
                        ExtractPolylineRange(
                            points,
                            closed,
                            distance / pathLength,
                            next / pathLength));
                }
                remainingPattern -= next - distance;
                distance = next;
                if (remainingPattern <= 0.00001f)
                {
                    patternIndex = (patternIndex + 1) % pattern.Count;
                    remainingPattern = pattern[patternIndex];
                }
            }
            return result;
        }

        private static PolylineSample ExtractPolylineRange(
            List<Vector2> points,
            bool closed,
            float normalizedStart,
            float normalizedEnd)
        {
            float totalLength = GetPolylineLength(points, closed);
            if (totalLength <= 0.00001f || normalizedEnd <= normalizedStart)
                return default;

            float startDistance = Mathf.Clamp01(normalizedStart) * totalLength;
            float endDistance = Mathf.Clamp01(normalizedEnd) * totalLength;
            int segmentCount = closed ? points.Count : points.Count - 1;
            float traversed = 0f;
            var result = new List<Vector2>();
            for (var segmentIndex = 0; segmentIndex < segmentCount; segmentIndex++)
            {
                Vector2 first = points[segmentIndex];
                Vector2 second = points[(segmentIndex + 1) % points.Count];
                float segmentLength = Vector2.Distance(first, second);
                float segmentEnd = traversed + segmentLength;
                if (segmentLength <= 0.00001f || segmentEnd < startDistance - 0.00001f)
                {
                    traversed = segmentEnd;
                    continue;
                }
                if (traversed > endDistance + 0.00001f)
                    break;

                float localStart = Mathf.Clamp01((startDistance - traversed) / segmentLength);
                float localEnd = Mathf.Clamp01((endDistance - traversed) / segmentLength);
                if (localEnd >= localStart)
                {
                    AppendUnique(result, Vector2.LerpUnclamped(first, second, localStart));
                    AppendUnique(result, Vector2.LerpUnclamped(first, second, localEnd));
                }
                if (segmentEnd >= endDistance - 0.00001f)
                    break;
                traversed = segmentEnd;
            }

            bool resultClosed = closed && normalizedStart <= 0.000001f &&
                                normalizedEnd >= 0.999999f;
            return result.Count >= 2 ? new PolylineSample(result, resultClosed) : default;
        }

        private static float GetPolylineLength(List<Vector2> points, bool closed)
        {
            if (points == null || points.Count < 2)
                return 0f;
            int segmentCount = closed ? points.Count : points.Count - 1;
            float length = 0f;
            for (var index = 0; index < segmentCount; index++)
                length += Vector2.Distance(points[index], points[(index + 1) % points.Count]);
            return length;
        }

        private static void AppendUnique(List<Vector2> points, Vector2 point)
        {
            if (points.Count == 0 || (points[points.Count - 1] - point).sqrMagnitude > 0.000001f)
                points.Add(point);
        }

        private static void AddRangeIfRenderable(
            List<PolylineSample> destination,
            PolylineSample sample)
        {
            if (sample.Points != null && sample.Points.Count >= 2)
                destination.Add(sample);
        }

        private void AddStroke(
            List<Vector2> points,
            bool closed,
            float width,
            int lineCap,
            int lineJoin,
            float miterLimit,
            Matrix4x4 matrix,
            PaintSample paint,
            List<Vector3> vertices,
            List<Color32> colors,
            List<int> triangles)
        {
            var count = points.Count;
            if (count < 2)
                return;

            var halfWidth = width * 0.5f;
            var segmentCount = closed ? count : count - 1;
            for (var segmentIndex = 0; segmentIndex < segmentCount; segmentIndex++)
            {
                int nextIndex = (segmentIndex + 1) % count;
                Vector2 start = points[segmentIndex];
                Vector2 end = points[nextIndex];
                Vector2 direction = SafeDirection(end - start);
                if (!closed && lineCap == 3)
                {
                    if (segmentIndex == 0)
                        start -= direction * halfWidth;
                    if (segmentIndex == segmentCount - 1)
                        end += direction * halfWidth;
                }

                Vector2 normal = new Vector2(-direction.y, direction.x) * halfWidth;
                AddQuad(
                    start + normal,
                    start - normal,
                    end + normal,
                    end - normal,
                    matrix,
                    paint,
                    vertices,
                    colors,
                    triangles);
            }

            int firstJoin = closed ? 0 : 1;
            int joinLimit = closed ? count : count - 1;
            for (var pointIndex = firstJoin; pointIndex < joinLimit; pointIndex++)
            {
                int previousIndex = (pointIndex + count - 1) % count;
                int nextIndex = (pointIndex + 1) % count;
                Vector2 previousDirection = SafeDirection(points[pointIndex] - points[previousIndex]);
                Vector2 nextDirection = SafeDirection(points[nextIndex] - points[pointIndex]);
                float turn = Cross(previousDirection, nextDirection);
                if (Mathf.Abs(turn) <= 0.00001f)
                    continue;

                Vector2 previousNormal = new Vector2(-previousDirection.y, previousDirection.x);
                Vector2 nextNormal = new Vector2(-nextDirection.y, nextDirection.x);
                float outsideSign = turn > 0f ? -1f : 1f;
                Vector2 center = points[pointIndex];
                Vector2 previousOutside = center + previousNormal * (outsideSign * halfWidth);
                Vector2 nextOutside = center + nextNormal * (outsideSign * halfWidth);

                if (lineJoin == 2)
                {
                    AddRoundJoin(
                        center,
                        previousOutside,
                        nextOutside,
                        turn,
                        matrix,
                        paint,
                        vertices,
                        colors,
                        triangles);
                    continue;
                }

                if (lineJoin == 1 &&
                    TryLineIntersection(
                        previousOutside,
                        previousDirection,
                        nextOutside,
                        nextDirection,
                        out Vector2 miter) &&
                    (miter - center).magnitude <= Mathf.Max(1f, miterLimit) * halfWidth)
                {
                    AddTriangle(
                        previousOutside,
                        miter,
                        nextOutside,
                        matrix,
                        paint,
                        vertices,
                        colors,
                        triangles);
                }
                else
                {
                    AddTriangle(
                        previousOutside,
                        center,
                        nextOutside,
                        matrix,
                        paint,
                        vertices,
                        colors,
                        triangles);
                }
            }

            if (!closed && lineCap == 2)
            {
                AddRoundCap(
                    points[0],
                    SafeDirection(points[0] - points[1]),
                    halfWidth,
                    matrix,
                    paint,
                    vertices,
                    colors,
                    triangles);
                AddRoundCap(
                    points[count - 1],
                    SafeDirection(points[count - 1] - points[count - 2]),
                    halfWidth,
                    matrix,
                    paint,
                    vertices,
                    colors,
                    triangles);
            }
        }

        private void AddRoundCap(
            Vector2 center,
            Vector2 outward,
            float radius,
            Matrix4x4 matrix,
            PaintSample paint,
            List<Vector3> vertices,
            List<Color32> colors,
            List<int> triangles)
        {
            const int segments = 8;
            var baseVertex = vertices.Count;
            AddVertex(center, matrix, paint, vertices, colors);
            var baseAngle = Mathf.Atan2(outward.y, outward.x) - Mathf.PI * 0.5f;
            for (var i = 0; i <= segments; i++)
            {
                var angle = baseAngle + Mathf.PI * i / segments;
                var point = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                AddVertex(point, matrix, paint, vertices, colors);
                if (i == 0)
                    continue;
                triangles.Add(baseVertex);
                triangles.Add(baseVertex + i);
                triangles.Add(baseVertex + i + 1);
            }
        }

        private void AddRoundJoin(
            Vector2 center,
            Vector2 start,
            Vector2 end,
            float turn,
            Matrix4x4 matrix,
            PaintSample paint,
            List<Vector3> vertices,
            List<Color32> colors,
            List<int> triangles)
        {
            float startAngle = Mathf.Atan2(start.y - center.y, start.x - center.x);
            float endAngle = Mathf.Atan2(end.y - center.y, end.x - center.x);
            float delta = endAngle - startAngle;
            if (turn > 0f)
            {
                while (delta > 0f)
                    delta -= Mathf.PI * 2f;
            }
            else
            {
                while (delta < 0f)
                    delta += Mathf.PI * 2f;
            }

            int segmentCount = Mathf.Clamp(
                Mathf.CeilToInt(Mathf.Abs(delta) / (Mathf.PI / 8f)),
                1,
                16);
            var baseVertex = vertices.Count;
            AddVertex(center, matrix, paint, vertices, colors);
            for (var segmentIndex = 0; segmentIndex <= segmentCount; segmentIndex++)
            {
                float progress = segmentIndex / (float)segmentCount;
                float angle = startAngle + delta * progress;
                float radius = (start - center).magnitude;
                Vector2 point = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                AddVertex(point, matrix, paint, vertices, colors);
                if (segmentIndex == 0)
                    continue;
                triangles.Add(baseVertex);
                triangles.Add(baseVertex + segmentIndex);
                triangles.Add(baseVertex + segmentIndex + 1);
            }
        }

        private void AddQuad(
            Vector2 leftStart,
            Vector2 rightStart,
            Vector2 leftEnd,
            Vector2 rightEnd,
            Matrix4x4 matrix,
            PaintSample paint,
            List<Vector3> vertices,
            List<Color32> colors,
            List<int> triangles)
        {
            var baseVertex = vertices.Count;
            AddVertex(leftStart, matrix, paint, vertices, colors);
            AddVertex(rightStart, matrix, paint, vertices, colors);
            AddVertex(leftEnd, matrix, paint, vertices, colors);
            AddVertex(rightEnd, matrix, paint, vertices, colors);
            triangles.Add(baseVertex);
            triangles.Add(baseVertex + 1);
            triangles.Add(baseVertex + 2);
            triangles.Add(baseVertex + 1);
            triangles.Add(baseVertex + 3);
            triangles.Add(baseVertex + 2);
        }

        private void AddTriangle(
            Vector2 first,
            Vector2 second,
            Vector2 third,
            Matrix4x4 matrix,
            PaintSample paint,
            List<Vector3> vertices,
            List<Color32> colors,
            List<int> triangles)
        {
            var baseVertex = vertices.Count;
            AddVertex(first, matrix, paint, vertices, colors);
            AddVertex(second, matrix, paint, vertices, colors);
            AddVertex(third, matrix, paint, vertices, colors);
            triangles.Add(baseVertex);
            triangles.Add(baseVertex + 1);
            triangles.Add(baseVertex + 2);
        }

        private void AddVertex(
            Vector2 point,
            Matrix4x4 matrix,
            PaintSample paint,
            List<Vector3> vertices,
            List<Color32> colors)
        {
            if (activeGradientVertices == null ||
                !activeGradientVertices.TryGetValue(
                    vertices,
                    out List<LottieBakedGradientVertex> gradientVertices))
            {
                throw new InvalidOperationException(
                    "Managed mesh baking did not register its gradient vertex destination.");
            }

            if (vertices.Count >= MaximumVerticesPerFrame)
            {
                throw new FormatException(
                    $"Managed mesh bake exceeds the {MaximumVerticesPerFrame} vertex-per-frame limit.");
            }
            vertices.Add(ToUnityPoint(matrix.MultiplyPoint3x4(point)));
            bool evaluateOnCpu = activeCpuGradientDestinations.Contains(vertices) ||
                                 !paint.UsesFragmentGradient;
            colors.Add(paint.Evaluate(point));
            gradientVertices.Add(evaluateOnCpu
                ? LottieBakedGradientVertex.None
                : paint.CreateGradientVertex(point));
        }

        private static bool TryLineIntersection(
            Vector2 firstPoint,
            Vector2 firstDirection,
            Vector2 secondPoint,
            Vector2 secondDirection,
            out Vector2 intersection)
        {
            float denominator = Cross(firstDirection, secondDirection);
            if (Mathf.Abs(denominator) <= 0.00001f)
            {
                intersection = default;
                return false;
            }

            float distance = Cross(secondPoint - firstPoint, secondDirection) / denominator;
            intersection = firstPoint + firstDirection * distance;
            return IsFinite(intersection.x) && IsFinite(intersection.y);
        }

        private Matrix4x4 EvaluateLayerWorldMatrix(JObject layer, float compositionFrame, int depth, out float opacity)
        {
            if (depth > 32)
                throw new FormatException("Layer parenting exceeds 32 levels or contains a cycle.");

            var local = EvaluateTransform(
                layer["ks"] as JObject,
                compositionFrame,
                out var localOpacity);
            opacity = localOpacity;

            var parentIndex = layer.Value<int?>("parent");
            if (!parentIndex.HasValue || !layersByIndex.TryGetValue(parentIndex.Value, out var parent))
                return local;

            var parentMatrix = EvaluateLayerWorldMatrix(parent, compositionFrame, depth + 1, out _);
            return parentMatrix * local;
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
                var endValue = TokenToVector(next["s"] ?? start["e"], startValue);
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

            JObject finalKeyframe = (JObject)keyframes[keyframes.Count - 1];
            JToken finalValue = finalKeyframe["s"];
            if (finalValue == null && keyframes.Count > 1 &&
                keyframes[keyframes.Count - 2] is JObject previousKeyframe)
            {
                finalValue = previousKeyframe["e"];
            }
            return TokenToVector(finalValue, fallback);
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
                var endPath = ReadPath(UnwrapPath(next["s"] ?? start["e"]));
                if (!startPath.IsValid || !endPath.IsValid || startPath.Vertices.Length != endPath.Vertices.Length)
                {
                    AddWarning("A morphing path changed topology; managed fallback holds the previous topology.");
                    return startPath;
                }

                var progress = Mathf.Clamp01((frame - startTime) / (endTime - startTime));
                var eased = Ease(start, progress, 0);
                return PathSample.Lerp(startPath, endPath, eased);
            }

            JObject finalKeyframe = (JObject)keyframes[keyframes.Count - 1];
            JToken finalValue = finalKeyframe["s"];
            if (finalValue == null && keyframes.Count > 1 &&
                keyframes[keyframes.Count - 2] is JObject previousKeyframe)
            {
                finalValue = previousKeyframe["e"];
            }
            return ReadPath(UnwrapPath(finalValue));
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
            if (count > MaximumFlattenedPointsPerShape)
            {
                throw new FormatException(
                    $"Managed path geometry exceeds the {MaximumFlattenedPointsPerShape} control-point limit.");
            }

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
                if (points.Count >= MaximumFlattenedPointsPerShape)
                {
                    throw new FormatException(
                        $"Managed path flattening exceeds the {MaximumFlattenedPointsPerShape} point-work limit.");
                }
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
            if (!IsFinite(pointsValue) || pointsValue > MaximumPolystarPoints)
            {
                throw new FormatException(
                    $"Managed polystar geometry requires at most {MaximumPolystarPoints} points.");
            }
            var position = EvaluateVector(shape["p"] as JObject, frame, Vector4.zero);
            var rotation = (EvaluateScalar(shape["r"] as JObject, frame, 0f) - 90f) * Mathf.Deg2Rad;
            var outerRadius = EvaluateScalar(shape["or"] as JObject, frame, 0f);
            var innerRadius = EvaluateScalar(shape["ir"] as JObject, frame, outerRadius * 0.5f);
            var isStar = (shape.Value<int?>("sy") ?? 1) == 1;
            float vertexCountValue = pointsValue * (isStar ? 2f : 1f);
            var vertexCount = Mathf.Max(2, Mathf.CeilToInt(vertexCountValue));
            var result = new List<Vector2>(vertexCount);
            for (var i = 0; i < vertexCount; i++)
            {
                var radius = !isStar || (i & 1) == 0 ? outerRadius : innerRadius;
                var angle = rotation + Mathf.PI * 2f * i / vertexCountValue;
                result.Add(new Vector2(position.x, position.y) + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius);
            }

            float outerRoundness = Mathf.Clamp01(
                EvaluateScalar(shape["os"] as JObject, frame, 0f) * 0.01f);
            float innerRoundness = Mathf.Clamp01(
                EvaluateScalar(shape["is"] as JObject, frame, 0f) * 0.01f);
            if (outerRoundness <= 0.0001f && innerRoundness <= 0.0001f)
                return result;

            var rounded = new List<Vector2>(result.Count * 5);
            for (var pointIndex = 0; pointIndex < result.Count; pointIndex++)
            {
                Vector2 previous = result[(pointIndex + result.Count - 1) % result.Count];
                Vector2 current = result[pointIndex];
                Vector2 next = result[(pointIndex + 1) % result.Count];
                float roundness = !isStar || (pointIndex & 1) == 0
                    ? outerRoundness
                    : innerRoundness;
                float cornerDistance = Mathf.Min(
                    Vector2.Distance(previous, current),
                    Vector2.Distance(current, next)) * 0.25f * roundness;
                if (cornerDistance <= 0.0001f)
                {
                    AppendUnique(rounded, current);
                    continue;
                }

                Vector2 entry = current + SafeDirection(previous - current) * cornerDistance;
                Vector2 exit = current + SafeDirection(next - current) * cornerDistance;
                AppendUnique(rounded, entry);
                const int cornerSegments = 4;
                for (var segmentIndex = 1; segmentIndex <= cornerSegments; segmentIndex++)
                {
                    float progress = segmentIndex / (float)cornerSegments;
                    float inverse = 1f - progress;
                    Vector2 point = inverse * inverse * entry +
                                    2f * inverse * progress * current +
                                    progress * progress * exit;
                    AppendUnique(rounded, point);
                }
            }
            return rounded;
        }

        private PaintSample EvaluatePaint(JObject paint, float frame, float inheritedOpacity)
        {
            float paintOpacity = Mathf.Clamp01(
                EvaluateScalar(paint?["o"] as JObject, frame, 100f) * 0.01f) *
                Mathf.Clamp01(inheritedOpacity);
            string type = paint?.Value<string>("ty");
            if (type is not "gf" and not "gs")
            {
                Vector4 value = EvaluateVector(paint?["c"] as JObject, frame, Vector4.one);
                var solid = new Color(
                    Mathf.Clamp01(value.x),
                    Mathf.Clamp01(value.y),
                    Mathf.Clamp01(value.z),
                    Mathf.Clamp01(value.w * paintOpacity));
                return PaintSample.Solid(solid);
            }

            if (paint?["g"] is not JObject gradient ||
                gradient.Value<int?>("p") is not int declaredStopCount ||
                declaredStopCount <= 0)
            {
                AddWarning("Managed mesh bake replaced a malformed gradient with opaque white.");
                return PaintSample.Solid(new Color(1f, 1f, 1f, paintOpacity));
            }

            float[] packed = EvaluateNumberArray(gradient["k"] as JObject, frame);
            int colorStopCount = Mathf.Min(declaredStopCount, packed.Length / 4);
            if (colorStopCount <= 0)
            {
                AddWarning("Managed mesh bake replaced a gradient with no usable stops with opaque white.");
                return PaintSample.Solid(new Color(1f, 1f, 1f, paintOpacity));
            }

            var colorOffsets = new float[colorStopCount];
            var colorValues = new Color[colorStopCount];
            for (var stopIndex = 0; stopIndex < colorStopCount; stopIndex++)
            {
                int offset = stopIndex * 4;
                colorOffsets[stopIndex] = Mathf.Clamp01(packed[offset]);
                colorValues[stopIndex] = new Color(
                    Mathf.Clamp01(packed[offset + 1]),
                    Mathf.Clamp01(packed[offset + 2]),
                    Mathf.Clamp01(packed[offset + 3]),
                    1f);
            }
            SortStops(colorOffsets, colorValues);

            int opacityValueCount = packed.Length - colorStopCount * 4;
            int opacityStopCount = Mathf.Max(0, opacityValueCount / 2);
            var opacityOffsets = new float[opacityStopCount];
            var opacityValues = new float[opacityStopCount];
            for (var stopIndex = 0; stopIndex < opacityStopCount; stopIndex++)
            {
                int offset = colorStopCount * 4 + stopIndex * 2;
                opacityOffsets[stopIndex] = Mathf.Clamp01(packed[offset]);
                opacityValues[stopIndex] = Mathf.Clamp01(packed[offset + 1]);
            }
            SortStops(opacityOffsets, opacityValues);

            Vector4 startValue = EvaluateVector(paint["s"] as JObject, frame, Vector4.zero);
            Vector4 endValue = EvaluateVector(paint["e"] as JObject, frame, new Vector4(100f, 0f));
            bool radial = IsInteger(paint["t"], 2);
            Vector2 start = new Vector2(startValue.x, startValue.y);
            Vector2 end = new Vector2(endValue.x, endValue.y);
            Vector2 focalPoint = radial
                ? EvaluateRadialFocalPoint(paint, frame, start, end)
                : Vector2.zero;
            var selector = 0;
            if (colorStopCount <= LottieBakedIr.MaximumGradientStops &&
                opacityStopCount <= LottieBakedIr.MaximumGradientStops)
            {
                var bakedColorStops = new LottieBakedGradientColorStop[colorStopCount];
                for (var stopIndex = 0; stopIndex < colorStopCount; stopIndex++)
                {
                    bakedColorStops[stopIndex] = new LottieBakedGradientColorStop(
                        colorOffsets[stopIndex],
                        (Color32)colorValues[stopIndex]);
                }
                int bakedOpacityCount = Mathf.Max(1, opacityStopCount);
                var bakedOpacityStops = new LottieBakedGradientOpacityStop[bakedOpacityCount];
                if (opacityStopCount == 0)
                {
                    bakedOpacityStops[0] = new LottieBakedGradientOpacityStop(
                        0f,
                        ToByte(paintOpacity));
                }
                else
                {
                    for (var stopIndex = 0; stopIndex < opacityStopCount; stopIndex++)
                    {
                        bakedOpacityStops[stopIndex] = new LottieBakedGradientOpacityStop(
                            opacityOffsets[stopIndex],
                            ToByte(opacityValues[stopIndex] * paintOpacity));
                    }
                }

                var bakedGradient = new LottieBakedGradient(
                    focalPoint,
                    bakedColorStops,
                    bakedOpacityStops);
                if (TryReserveFragmentGradient(bakedGradient))
                {
                    int gradientIndex = activeGradients.Count;
                    activeGradients.Add(bakedGradient);
                    selector = radial ? -(gradientIndex + 1) : gradientIndex + 1;
                }
            }
            else
            {
                AddWarning(
                    $"Managed mesh bake vertex-sampled a gradient with more than " +
                    $"{LottieBakedIr.MaximumGradientStops} color or opacity stops; " +
                    "select the native backend for exact rendering.");
            }
            return PaintSample.Gradient(
                start,
                end,
                radial,
                focalPoint,
                colorOffsets,
                colorValues,
                opacityOffsets,
                opacityValues,
                paintOpacity,
                selector);
        }

        private bool TryReserveFragmentGradient(in LottieBakedGradient candidate)
        {
            for (var index = 0; index < fragmentGradients.Count; index++)
            {
                if (GradientEquals(fragmentGradients[index], candidate))
                    return true;
            }
            if (fragmentGradients.Count >= LottieBakedIr.MaximumGradientCount)
            {
                AddWarning(
                    $"Managed mesh bake vertex-sampled gradients after reaching the WebGL2-safe " +
                    $"limit of {LottieBakedIr.MaximumGradientCount} unique stop rows; " +
                    "select the native backend for exact rendering.");
                return false;
            }
            fragmentGradients.Add(candidate);
            return true;
        }

        private static bool GradientEquals(
            in LottieBakedGradient first,
            in LottieBakedGradient second)
        {
            if (LottieBakedIr.SingleToUInt32(first.FocalPoint.x) !=
                    LottieBakedIr.SingleToUInt32(second.FocalPoint.x) ||
                LottieBakedIr.SingleToUInt32(first.FocalPoint.y) !=
                    LottieBakedIr.SingleToUInt32(second.FocalPoint.y) ||
                first.ColorStops.Length != second.ColorStops.Length ||
                first.OpacityStops.Length != second.OpacityStops.Length)
            {
                return false;
            }
            for (var index = 0; index < first.ColorStops.Length; index++)
            {
                LottieBakedGradientColorStop left = first.ColorStops[index];
                LottieBakedGradientColorStop right = second.ColorStops[index];
                if (LottieBakedIr.SingleToUInt32(left.Offset) !=
                        LottieBakedIr.SingleToUInt32(right.Offset) ||
                    !left.Color.Equals(right.Color))
                {
                    return false;
                }
            }
            for (var index = 0; index < first.OpacityStops.Length; index++)
            {
                LottieBakedGradientOpacityStop left = first.OpacityStops[index];
                LottieBakedGradientOpacityStop right = second.OpacityStops[index];
                if (LottieBakedIr.SingleToUInt32(left.Offset) !=
                        LottieBakedIr.SingleToUInt32(right.Offset) ||
                    left.Opacity != right.Opacity)
                {
                    return false;
                }
            }
            return true;
        }

        private static Vector2 EvaluateRadialFocalPoint(
            JObject paint,
            float frame,
            Vector2 start,
            Vector2 end)
        {
            Vector2 direction = end - start;
            float radius = RadialGradientRadius(start, end);
            if (radius < 0.02f)
                return Vector2.zero;

            float baseAngle = Mathf.Atan2(direction.y, direction.x);
            float angle = baseAngle +
                          EvaluateScalar(paint?["a"] as JObject, frame, 0f) *
                          Mathf.Deg2Rad;
            float distance = EvaluateScalar(paint?["h"] as JObject, frame, 0f) * 0.01f;
            if (!IsFinite(angle) || !IsFinite(distance))
                return Vector2.zero;

            Vector2 focalPoint = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance;
            float focalDistance = focalPoint.magnitude;
            const float focalPrecision = 0.02f;
            if (radius * (1f - focalDistance) < focalPrecision)
            {
                focalPoint *= (1f - focalPrecision) /
                              Mathf.Max(focalDistance, focalPrecision);
            }
            return focalPoint;
        }

        private static float RadialGradientRadius(Vector2 start, Vector2 end)
        {
            Vector2 extent = end - start;
            float width = Mathf.Abs(extent.x);
            float height = Mathf.Abs(extent.y);
            return Mathf.Max(width, height) + 0.375f * Mathf.Min(width, height);
        }

        private static byte ToByte(float value)
        {
            return (byte)Mathf.Clamp(
                Mathf.RoundToInt(Mathf.Clamp01(value) * byte.MaxValue),
                0,
                byte.MaxValue);
        }

        private static float[] EvaluateNumberArray(JObject property, float frame)
        {
            if (property == null)
                return Array.Empty<float>();
            JToken value = property["k"];
            if (property.Value<int?>("a") != 1)
                return TokenToFloatArray(value);
            if (value is not JArray keyframes || keyframes.Count == 0 ||
                keyframes[0] is not JObject first)
            {
                return Array.Empty<float>();
            }

            if (frame <= (first.Value<float?>("t") ?? frame))
                return TokenToFloatArray(first["s"]);
            for (var keyframeIndex = 0; keyframeIndex < keyframes.Count - 1; keyframeIndex++)
            {
                if (keyframes[keyframeIndex] is not JObject start ||
                    keyframes[keyframeIndex + 1] is not JObject next)
                {
                    continue;
                }
                float startTime = start.Value<float?>("t") ?? 0f;
                float endTime = next.Value<float?>("t") ?? startTime;
                if (frame >= endTime)
                    continue;

                float[] startValues = TokenToFloatArray(start["s"]);
                if (start.Value<int?>("h") == 1 || endTime <= startTime)
                    return startValues;
                float[] endValues = TokenToFloatArray(next["s"] ?? start["e"]);
                int count = Mathf.Min(startValues.Length, endValues.Length);
                var result = new float[count];
                float progress = Mathf.Clamp01((frame - startTime) / (endTime - startTime));
                float eased = Ease(start, progress, 0);
                for (var valueIndex = 0; valueIndex < count; valueIndex++)
                    result[valueIndex] = Mathf.LerpUnclamped(startValues[valueIndex], endValues[valueIndex], eased);
                return result;
            }
            JObject finalKeyframe = (JObject)keyframes[keyframes.Count - 1];
            JToken finalValue = finalKeyframe["s"];
            if (finalValue == null && keyframes.Count > 1 &&
                keyframes[keyframes.Count - 2] is JObject previousKeyframe)
            {
                finalValue = previousKeyframe["e"];
            }
            return TokenToFloatArray(finalValue);
        }

        private static float[] TokenToFloatArray(JToken token)
        {
            while (token is JArray wrapper && wrapper.Count == 1 && wrapper[0] is JArray)
                token = wrapper[0];
            if (token is not JArray array)
                return Array.Empty<float>();

            var values = new float[array.Count];
            for (var index = 0; index < array.Count; index++)
            {
                if (array[index]?.Type is JTokenType.Float or JTokenType.Integer)
                    values[index] = array[index].Value<float>();
            }
            return values;
        }

        private static void SortStops(float[] offsets, Color[] values)
        {
            for (var index = 1; index < offsets.Length; index++)
            {
                float offset = offsets[index];
                Color value = values[index];
                var destination = index - 1;
                while (destination >= 0 && offsets[destination] > offset)
                {
                    offsets[destination + 1] = offsets[destination];
                    values[destination + 1] = values[destination];
                    destination--;
                }
                offsets[destination + 1] = offset;
                values[destination + 1] = value;
            }
        }

        private static void SortStops(float[] offsets, float[] values)
        {
            for (var index = 1; index < offsets.Length; index++)
            {
                float offset = offsets[index];
                float value = values[index];
                var destination = index - 1;
                while (destination >= 0 && offsets[destination] > offset)
                {
                    offsets[destination + 1] = offsets[destination];
                    values[destination + 1] = values[destination];
                    destination--;
                }
                offsets[destination + 1] = offset;
                values[destination + 1] = value;
            }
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

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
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

        private readonly struct PolylineSample
        {
            internal readonly List<Vector2> Points;
            internal readonly bool Closed;

            internal PolylineSample(List<Vector2> points, bool closed)
            {
                Points = points;
                Closed = closed;
            }
        }

        private readonly struct MatteClipVertex
        {
            internal readonly Vector3 Position;
            internal readonly Color32 Color;
            internal readonly LottieBakedGradientVertex Gradient;

            internal MatteClipVertex(
                Vector3 position,
                Color32 color,
                LottieBakedGradientVertex gradient)
            {
                Position = position;
                Color = color;
                Gradient = gradient;
            }
        }

        private readonly struct PaintSample
        {
            private readonly bool gradient;
            private readonly bool radial;
            private readonly Vector2 start;
            private readonly Vector2 end;
            private readonly Vector2 focalPoint;
            private readonly Color solid;
            private readonly float[] colorOffsets;
            private readonly Color[] colorValues;
            private readonly float[] opacityOffsets;
            private readonly float[] opacityValues;
            private readonly float opacity;
            private readonly int selector;

            internal bool UsesFragmentGradient => gradient && selector != 0;

            private PaintSample(Color color)
            {
                gradient = false;
                radial = false;
                start = default;
                end = default;
                focalPoint = default;
                solid = color;
                colorOffsets = null;
                colorValues = null;
                opacityOffsets = null;
                opacityValues = null;
                opacity = 1f;
                selector = 0;
            }

            private PaintSample(
                Vector2 start,
                Vector2 end,
                bool radial,
                Vector2 focalPoint,
                float[] colorOffsets,
                Color[] colorValues,
                float[] opacityOffsets,
                float[] opacityValues,
                float opacity,
                int selector)
            {
                gradient = true;
                this.radial = radial;
                this.start = start;
                this.end = end;
                this.focalPoint = focalPoint;
                solid = Color.white;
                this.colorOffsets = colorOffsets;
                this.colorValues = colorValues;
                this.opacityOffsets = opacityOffsets;
                this.opacityValues = opacityValues;
                this.opacity = opacity;
                this.selector = selector;
            }

            internal static PaintSample Solid(Color color)
            {
                return new PaintSample(color);
            }

            internal static PaintSample Gradient(
                Vector2 start,
                Vector2 end,
                bool radial,
                Vector2 focalPoint,
                float[] colorOffsets,
                Color[] colorValues,
                float[] opacityOffsets,
                float[] opacityValues,
                float opacity,
                int selector)
            {
                return new PaintSample(
                    start,
                    end,
                    radial,
                    focalPoint,
                    colorOffsets,
                    colorValues,
                    opacityOffsets,
                    opacityValues,
                    opacity,
                    selector);
            }

            internal LottieBakedGradientVertex CreateGradientVertex(Vector2 point)
            {
                if (!UsesFragmentGradient)
                    return LottieBakedGradientVertex.None;
                if (!radial)
                {
                    Vector2 direction = end - start;
                    float lengthSquared = direction.sqrMagnitude;
                    float progress = lengthSquared <= 0.000001f
                        ? 0f
                        : Vector2.Dot(point - start, direction) / lengthSquared;
                    return new LottieBakedGradientVertex(
                        new Vector2(progress, 0f),
                        selector);
                }

                float radius = RadialGradientRadius(start, end);
                Vector2 coordinate = radius < 0.02f
                    ? Vector2.zero
                    : (point - start) / radius;
                return new LottieBakedGradientVertex(coordinate, selector);
            }

            internal Color32 Evaluate(Vector2 point)
            {
                if (!gradient)
                    return (Color32)solid;

                float progress = GradientProgress(point);
                progress = Mathf.Clamp01(progress);

                Color color = SampleColor(colorOffsets, colorValues, progress);
                float alpha = opacityValues != null && opacityValues.Length > 0
                    ? SampleFloat(opacityOffsets, opacityValues, progress)
                    : 1f;
                color.a = Mathf.Clamp01(color.a * alpha * opacity);
                return (Color32)color;
            }

            private float GradientProgress(Vector2 point)
            {
                Vector2 direction = end - start;
                float lengthSquared = direction.sqrMagnitude;
                if (!radial)
                {
                    return lengthSquared <= 0.000001f
                        ? 0f
                        : Vector2.Dot(point - start, direction) / lengthSquared;
                }

                float radius = RadialGradientRadius(start, end);
                if (radius < 0.02f)
                    return 0f;
                Vector2 coordinate = (point - start) / radius;
                Vector2 ray = coordinate - focalPoint;
                float quadraticA = Vector2.Dot(ray, ray);
                if (quadraticA <= 0.0000001f)
                    return 0f;
                float quadraticB = 2f * Vector2.Dot(focalPoint, ray);
                float quadraticC = Vector2.Dot(focalPoint, focalPoint) - 1f;
                float discriminant = quadraticB * quadraticB -
                                     4f * quadraticA * quadraticC;
                float intersection =
                    (-quadraticB + Mathf.Sqrt(Mathf.Max(0f, discriminant))) /
                    (2f * quadraticA);
                return intersection > 0.0000001f ? 1f / intersection : 0f;
            }

            private static Color SampleColor(float[] offsets, Color[] values, float progress)
            {
                if (values == null || values.Length == 0)
                    return Color.white;
                if (values.Length == 1 || progress < offsets[0])
                    return values[0];
                for (var index = 1; index < values.Length; index++)
                {
                    if (progress >= offsets[index])
                        continue;
                    float range = offsets[index] - offsets[index - 1];
                    float local = range > 0f
                        ? (progress - offsets[index - 1]) / range
                        : 1f;
                    return Color.LerpUnclamped(values[index - 1], values[index], local);
                }
                return values[values.Length - 1];
            }

            private static float SampleFloat(float[] offsets, float[] values, float progress)
            {
                if (values == null || values.Length == 0)
                    return 1f;
                if (values.Length == 1 || progress < offsets[0])
                    return values[0];
                for (var index = 1; index < values.Length; index++)
                {
                    if (progress >= offsets[index])
                        continue;
                    float range = offsets[index] - offsets[index - 1];
                    float local = range > 0f
                        ? (progress - offsets[index - 1]) / range
                        : 1f;
                    return Mathf.LerpUnclamped(values[index - 1], values[index], local);
                }
                return values[values.Length - 1];
            }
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
