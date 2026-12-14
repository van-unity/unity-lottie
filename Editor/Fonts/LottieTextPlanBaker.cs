using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace BabyCheese.Lottie.Editor
{
    internal readonly struct LottieTextBakeResult
    {
        internal LottieTextPlan Plan { get; }
        internal JObject RenderRoot { get; }
        internal bool RequiresDedicatedRuntimeText { get; }
        internal bool StaticRewriteFailed { get; }

        internal LottieTextBakeResult(
            LottieTextPlan plan,
            JObject renderRoot,
            bool requiresDedicatedRuntimeText,
            bool staticRewriteFailed = false)
        {
            Plan = plan;
            RenderRoot = renderRoot;
            RequiresDedicatedRuntimeText = requiresDedicatedRuntimeText;
            StaticRewriteFailed = staticRewriteFailed;
        }
    }

    /// <summary>
    /// Resolves and validates fonts, shapes every text-document keyframe, subsets static fonts,
    /// and rewrites static documents into ThorVG local glyphs. The returned root is an owned clone.
    /// </summary>
    internal static class LottieTextPlanBaker
    {
        private const int DefaultPixelSize = 100;
        // Current fixtures have only a handful of documents and short strings. These ceilings
        // leave generous import headroom while bounding every managed text-derived allocation.
        internal const int MaximumTextDocumentKeyframes = 4096;
        internal const int MaximumDocumentUtf16Length = 65536;
        internal const int MaximumAggregateTextUtf16Length = 262144;
        internal const int MaximumAggregateShapedRuns = 65536;
        internal const int MaximumAggregateShapedGlyphs = 262144;

        internal static LottieTextBakeResult Bake(
            string animationId,
            JObject sourceRoot,
            IReadOnlyList<LottieContainerResource> embeddedFonts,
            LottieFontMapAsset fontMap = null,
            IReadOnlyList<LottieBinding> runtimeBindings = null,
            bool? nativeTextAvailable = null,
            Func<float, string, bool> cancellation = null)
        {
            if (sourceRoot == null)
                throw new ArgumentNullException(nameof(sourceRoot));
            embeddedFonts ??= Array.Empty<LottieContainerResource>();
            runtimeBindings ??= Array.Empty<LottieBinding>();
            string resolvedAnimationId = animationId ?? string.Empty;
            var textDocumentCount = 0;
            var aggregateTextUtf16Length = 0;
            ThrowIfCancelled(cancellation, 0f, "Cloning imported text data");
            var renderRoot = (JObject)sourceRoot.DeepClone();
            ThrowIfCancelled(cancellation, 0.03f, "Scanning imported text layers");
            List<LayerSource> textLayers = FindTextLayers(renderRoot);
            if (textLayers.Count == 0)
            {
                var emptyDiagnostics = new List<string>();
                var mappedBindings = new HashSet<string>(StringComparer.Ordinal);
                var emptyComplete = true;
                ValidateRuntimeTextBindings(
                    runtimeBindings,
                    mappedBindings,
                    emptyDiagnostics,
                    ref emptyComplete);
                ThrowIfCancelled(cancellation, 1f, "Text preparation complete");
                return new LottieTextBakeResult(
                    new LottieTextPlan(
                        Array.Empty<LottieTextFontPlan>(),
                        Array.Empty<LottieTextLayerPlan>(),
                        emptyDiagnostics.ToArray(),
                        emptyComplete),
                    renderRoot,
                    false);
            }

            if (!(nativeTextAvailable ?? LottieTextNative.IsSupportedPlatform))
            {
                var fallbackDiagnostics = new List<string>();
                var structurallyComplete = true;
                ParseFontRequests(renderRoot, fallbackDiagnostics, ref structurallyComplete);
                var mappedRuntimeTextBindings = new HashSet<string>(StringComparer.Ordinal);
                for (var layerIndex = 0; layerIndex < textLayers.Count; layerIndex++)
                {
                    ThrowIfCancelled(
                        cancellation,
                        Progress(0.08f, 0.9f, layerIndex, textLayers.Count),
                        "Validating text while the native text ABI is unavailable");
                    LayerSource layer = textLayers[layerIndex];
                    string layerName = ReadString(layer.Json["nm"]);
                    int importedLayerIndex = ReadInt(layer.Json["ind"], -1);
                    string dynamicKey = string.Empty;
                    bool fontMapDynamic = fontMap != null && fontMap.TryGetDynamicKey(
                        layerName,
                        importedLayerIndex,
                        out dynamicKey);
                    ResolveDynamicTextBinding(
                        layer,
                        layerName,
                        importedLayerIndex,
                        fontMapDynamic,
                        runtimeBindings,
                        mappedRuntimeTextBindings,
                        fallbackDiagnostics,
                        ref structurallyComplete,
                        ref dynamicKey);
                    ParseDocuments(
                        layer,
                        ref textDocumentCount,
                        ref aggregateTextUtf16Length,
                        fallbackDiagnostics,
                        ref structurallyComplete);
                    ParseAnimators(layer.Json["t"]?["a"], fallbackDiagnostics, layerName);
                }
                ValidateRuntimeTextBindings(
                    runtimeBindings,
                    mappedRuntimeTextBindings,
                    fallbackDiagnostics,
                    ref structurallyComplete);
                fallbackDiagnostics.Add(
                    "The BabyCheese native text ABI is unavailable on this editor " +
                    "platform. Text shaping, glyph fallback, font subsetting, and " +
                    "ThorVG local-glyph conversion were skipped. The original text " +
                    "source was retained, but native playback is disabled for this " +
                    "variant; the renderer will use only the managed mesh-able subset. " +
                    "Reimport in an editor where the native text ABI is packaged to " +
                    "enable text rendering.");
                ThrowIfCancelled(cancellation, 1f, "Text fallback preparation complete");
                return new LottieTextBakeResult(
                    new LottieTextPlan(
                        Array.Empty<LottieTextFontPlan>(),
                        Array.Empty<LottieTextLayerPlan>(),
                        fallbackDiagnostics.ToArray(),
                        false,
                        importedNativePreparationUnavailable: structurallyComplete),
                    renderRoot,
                    false);
            }

            string runtimeMarkerPrefix = BuildRuntimeMarkerPrefix(
                resolvedAnimationId,
                renderRoot);
            string runtimeFontMarker = runtimeMarkerPrefix + "_fonts";
            string runtimeGlyphMarker = runtimeMarkerPrefix + "_glyphs";

            var diagnostics = new List<string>();
            var complete = true;
            var requiresDedicatedRuntime = false;
            var staticRewriteFailed = false;
            var hasRuntimeTemplate = false;
            ThrowIfCancelled(cancellation, 0.06f, "Parsing imported font declarations");
            List<FontRequest> requests = ParseFontRequests(renderRoot, diagnostics, ref complete);
            var resolvedFonts = new List<ResolvedFont>();
            var resolvedById = new Dictionary<string, ResolvedFont>(StringComparer.Ordinal);
            var bundled = new List<ResolvedFont>();
            try
            {
                for (var index = 0; index < requests.Count; index++)
                {
                    ThrowIfCancelled(
                        cancellation,
                        Progress(0.08f, 0.2f, index, requests.Count),
                        "Resolving imported fonts");
                    FontRequest request = requests[index];
                    if (!TryResolveRequest(
                            resolvedAnimationId,
                            request,
                            embeddedFonts,
                            fontMap,
                            out byte[] bytes,
                            out int faceIndex,
                            out string sourceReference,
                            out LottieFontSource source,
                            out string resolutionDiagnostic))
                    {
                        if (!string.IsNullOrEmpty(resolutionDiagnostic))
                        {
                            diagnostics.Add(
                                $"Font '{request.Id}' mapping was not usable: " +
                                resolutionDiagnostic);
                        }
                        diagnostics.Add(
                            $"Font '{request.Id}' ({request.Family} {request.Style}) is not " +
                            "embedded or developer-mapped; bundled Noto fallback will be used. " +
                            "Assign it in a Lottie Font Map to preserve the authored typeface.");
                        continue;
                    }
                    if (!TryCreateResolved(
                            request.Id,
                            request.Family,
                            request.Style,
                            sourceReference,
                            source,
                            bytes,
                            faceIndex,
                            out ResolvedFont resolved,
                            out string nativeDiagnostic))
                    {
                        diagnostics.Add(
                            $"Font '{request.Id}' from '{sourceReference}' is invalid: " +
                            $"{nativeDiagnostic} Bundled Noto fallback will be used.");
                        continue;
                    }
                    if (resolvedById.ContainsKey(resolved.Id))
                    {
                        resolved.Dispose();
                        diagnostics.Add(
                            $"Duplicate Lottie font id '{resolved.Id}' was ignored after its " +
                            "first declaration.");
                        continue;
                    }
                    resolvedFonts.Add(resolved);
                    resolvedById.Add(resolved.Id, resolved);
                }

                IReadOnlyList<LottieBundledFont> bundledDefinitions;
                try
                {
                    ThrowIfCancelled(cancellation, 0.2f, "Loading bundled font fallbacks");
                    bundledDefinitions = LottieBundledNotoCatalog.Load(
                        (progress, stage) => cancellation != null && cancellation(
                            0.2f + 0.04f * Math.Max(0f, Math.Min(1f, progress)),
                            stage));
                    ThrowIfCancelled(cancellation, 0.24f, "Loaded bundled font fallbacks");
                }
                catch (Exception exception) when (
                    exception is InvalidDataException ||
                    exception is DirectoryNotFoundException)
                {
                    diagnostics.Add(exception.Message);
                    complete = false;
                    return Finish(
                        renderRoot,
                        Array.Empty<LottieTextLayerPlan>(),
                        diagnostics,
                        complete,
                        true);
                }
                for (var index = 0; index < bundledDefinitions.Count; index++)
                {
                    ThrowIfCancelled(
                        cancellation,
                        Progress(0.24f, 0.3f, index, bundledDefinitions.Count),
                        "Preparing bundled font fallbacks");
                    LottieBundledFont definition = bundledDefinitions[index];
                    if (!TryCreateResolved(
                            definition.Id,
                            definition.Family,
                            definition.Style,
                            definition.SourceReference,
                            LottieFontSource.BundledNoto,
                            definition.Bytes,
                            0,
                            out ResolvedFont resolved,
                            out string nativeDiagnostic))
                    {
                        diagnostics.Add(
                            $"Bundled fallback '{definition.Family}' could not be loaded: " +
                            nativeDiagnostic);
                        complete = false;
                        continue;
                    }
                    resolvedFonts.Add(resolved);
                    resolvedById.Add(resolved.Id, resolved);
                    bundled.Add(resolved);
                }
                if (bundled.Count == 0)
                {
                    diagnostics.Add("No bundled Noto fallback font could be loaded.");
                    complete = false;
                }

                var usage = new Dictionary<ResolvedFont, FontUsage>();
                var layerPlans = new List<LottieTextLayerPlan>();
                var shapedRunCount = 0;
                var shapedGlyphCount = 0;
                var mappedRuntimeTextBindings = new HashSet<string>(StringComparer.Ordinal);
                var syntheticCharacters = renderRoot["chars"] as JArray ?? new JArray();
                if (renderRoot["chars"] == null)
                    renderRoot["chars"] = syntheticCharacters;
                JObject fontsObject = renderRoot["fonts"] as JObject;
                if (fontsObject == null)
                {
                    fontsObject = new JObject();
                    renderRoot["fonts"] = fontsObject;
                }
                JArray renderFontList = fontsObject["list"] as JArray;
                if (renderFontList == null)
                {
                    renderFontList = new JArray();
                    fontsObject["list"] = renderFontList;
                }

                for (var layerNumber = 0; layerNumber < textLayers.Count; layerNumber++)
                {
                    float layerStart = Progress(
                        0.3f,
                        0.8f,
                        layerNumber,
                        textLayers.Count);
                    float layerEnd = Progress(
                        0.3f,
                        0.8f,
                        layerNumber + 1,
                        textLayers.Count);
                    ThrowIfCancelled(
                        cancellation,
                        layerStart,
                        $"Preparing text layer {layerNumber + 1} of {textLayers.Count}");
                    LayerSource layer = textLayers[layerNumber];
                    string layerName = ReadString(layer.Json["nm"]);
                    int layerIndex = ReadInt(layer.Json["ind"], -1);
                    string dynamicKey = string.Empty;
                    bool fontMapDynamic = fontMap != null && fontMap.TryGetDynamicKey(
                        layerName,
                        layerIndex,
                        out dynamicKey);
                    bool dynamic = ResolveDynamicTextBinding(
                        layer,
                        layerName,
                        layerIndex,
                        fontMapDynamic,
                        runtimeBindings,
                        mappedRuntimeTextBindings,
                        diagnostics,
                        ref complete,
                        ref dynamicKey);

                    List<DocumentSource> documents = ParseDocuments(
                        layer,
                        ref textDocumentCount,
                        ref aggregateTextUtf16Length,
                        diagnostics,
                        ref complete);
                    LottieTextAnimatorPlan[] animators = ParseAnimators(
                        layer.Json["t"]?["a"],
                        diagnostics,
                        layerName);
                    var bakedDocuments = new List<BakedDocument>(documents.Count);
                    for (var documentIndex = 0; documentIndex < documents.Count; documentIndex++)
                    {
                        float documentProgress = Progress(
                            layerStart,
                            layerEnd,
                            documentIndex,
                            Math.Max(1, documents.Count));
                        ThrowIfCancelled(
                            cancellation,
                            documentProgress,
                            $"Shaping text document {documentIndex + 1} of {documents.Count}");
                        DocumentSource document = documents[documentIndex];
                        string runtimeTextMarker = runtimeMarkerPrefix + "_text_" +
                            layer.CompositionSlot.ToString(CultureInfo.InvariantCulture) + "_" +
                            layer.SourceArraySlot.ToString(CultureInfo.InvariantCulture) + "_" +
                            documentIndex.ToString(CultureInfo.InvariantCulture);
                        ResolvedFont primary = ResolvePrimary(
                            document.FontId,
                            requests,
                            resolvedById,
                            bundled);
                        List<ResolvedFont> chain = BuildFallbackChain(primary, bundled);
                        if (chain.Count == 0)
                        {
                            diagnostics.Add(
                                $"Text layer '{layerName}' frame {document.Frame.ToString(CultureInfo.InvariantCulture)} " +
                                "has no usable font fallback chain.");
                            complete = false;
                            bakedDocuments.Add(new BakedDocument(
                                document,
                                document.ToPlan(
                                    Array.Empty<LottieTextBakedRun>(),
                                    string.Empty,
                                    runtimeTextMarker),
                                Array.Empty<ShapedRun>()));
                            continue;
                        }

                        var nativeChain = new LottieNativeFont[chain.Count];
                        for (var index = 0; index < chain.Count; index++)
                            nativeChain[index] = chain[index].Native;
                        int pixelSize = Mathf.Clamp(
                            Mathf.RoundToInt(document.FontSize),
                            1,
                            16384);
                        if (!LottieTextLayout.TryShapeWithFallback(
                                document.Text,
                                pixelSize,
                                LottieTextDirection.Auto,
                                document.Language,
                                nativeChain,
                                out LottieShapedRun[] runs,
                                out string shapingDiagnostic))
                        {
                            diagnostics.Add(
                                $"Text layer '{layerName}' frame {document.Frame.ToString(CultureInfo.InvariantCulture)} " +
                                $"could not be shaped: {shapingDiagnostic}");
                            complete = false;
                            bakedDocuments.Add(new BakedDocument(
                                document,
                                document.ToPlan(
                                    Array.Empty<LottieTextBakedRun>(),
                                    primary.Id,
                                    runtimeTextMarker),
                                Array.Empty<ShapedRun>()));
                            continue;
                        }
                        ThrowIfCancelled(
                            cancellation,
                            documentProgress,
                            $"Shaped text document {documentIndex + 1} of {documents.Count}");

                        if (!TryReserveShapedText(
                                runs,
                                ref shapedRunCount,
                                ref shapedGlyphCount,
                                out string boundsDiagnostic))
                        {
                            diagnostics.Add(
                                $"Text layer '{layerName}' frame {document.Frame.ToString(CultureInfo.InvariantCulture)} " +
                                $"could not be shaped: {boundsDiagnostic}");
                            complete = false;
                            bakedDocuments.Add(new BakedDocument(
                                document,
                                document.ToPlan(
                                    Array.Empty<LottieTextBakedRun>(),
                                    primary.Id,
                                    runtimeTextMarker),
                                Array.Empty<ShapedRun>()));
                            continue;
                        }

                        var shaped = new ShapedRun[runs.Length];
                        var planRuns = new LottieTextBakedRun[runs.Length];
                        for (var runIndex = 0; runIndex < runs.Length; runIndex++)
                        {
                            if ((runIndex & 31) == 0)
                            {
                                ThrowIfCancelled(
                                    cancellation,
                                    documentProgress,
                                    "Recording shaped text runs and glyph usage");
                            }
                            ResolvedFont runFont = chain[runs[runIndex].FontIndex];
                            shaped[runIndex] = new ShapedRun(runFont, runs[runIndex]);
                            planRuns[runIndex] = new LottieTextBakedRun(runFont.Id, runs[runIndex]);
                            FontUsage runUsage = GetUsage(usage, runFont);
                            AddRunUsage(document.Text, runs[runIndex], runUsage);
                        }
                        if (dynamic)
                        {
                            for (var chainIndex = 0; chainIndex < chain.Count; chainIndex++)
                                GetUsage(usage, chain[chainIndex]).Dynamic = true;
                        }
                        bakedDocuments.Add(new BakedDocument(
                            document,
                            document.ToPlan(
                                planRuns,
                                primary.Id,
                                runtimeTextMarker),
                            shaped));
                    }

                    string syntheticFontId = runtimeMarkerPrefix + "_font_" +
                        layer.CompositionSlot.ToString(CultureInfo.InvariantCulture) + "_" +
                        layer.SourceArraySlot.ToString(CultureInfo.InvariantCulture);
                    bool runtimeGenerated = dynamic;
                    if (dynamic)
                    {
                        requiresDedicatedRuntime = true;
                        hasRuntimeTemplate = true;
                        diagnostics.Add(
                            $"Text layer '{layerName}' is dynamic under key '{dynamicKey}'. It " +
                            "retains full fallback fonts and uses the dedicated HarfBuzz/FreeType " +
                            "local-glyph template at runtime; ThorVG's raw SFNT path is never used.");
                    }
                    else if (!LottieSyntheticGlyphWriter.TryRewrite(
                                 layer,
                                 bakedDocuments,
                                 animators,
                                 renderFontList,
                                 syntheticCharacters,
                                 out string rewriteDiagnostic))
                    {
                        requiresDedicatedRuntime = true;
                        staticRewriteFailed = true;
                        diagnostics.Add(
                            $"Static text layer '{layerName}' could not be converted to ThorVG " +
                            $"local glyphs: {rewriteDiagnostic}");
                    }
                    ThrowIfCancelled(
                        cancellation,
                        layerEnd,
                        $"Prepared text layer {layerNumber + 1} of {textLayers.Count}");

                    if (runtimeGenerated)
                    {
                        for (var documentIndex = 0;
                             documentIndex < bakedDocuments.Count;
                             documentIndex++)
                        {
                            JObject documentJson = bakedDocuments[documentIndex].Source.Json;
                            documentJson["f"] = syntheticFontId;
                            documentJson["t"] = bakedDocuments[documentIndex].Plan.RuntimeTextMarker;
                            documentJson["ca"] = 0;
                        }
                    }

                    var documentPlans = new LottieTextDocumentKeyframe[bakedDocuments.Count];
                    for (var index = 0; index < bakedDocuments.Count; index++)
                        documentPlans[index] = bakedDocuments[index].Plan;
                    layerPlans.Add(new LottieTextLayerPlan(
                        layer.CompositionSlot,
                        layer.SourceArraySlot,
                        layerIndex,
                        layerName,
                        dynamicKey,
                        dynamic,
                        documentPlans,
                        animators,
                        runtimeGenerated ? syntheticFontId : string.Empty,
                        runtimeGenerated));
                }

                ThrowIfCancelled(cancellation, 0.81f, "Validating prepared text bindings");
                ValidateRuntimeTextBindings(
                    runtimeBindings,
                    mappedRuntimeTextBindings,
                    diagnostics,
                    ref complete);

                ThrowIfCancelled(cancellation, 0.83f, "Pruning unused render fonts");
                PruneUnusedRenderFonts(renderRoot, renderFontList, syntheticCharacters);
                if (hasRuntimeTemplate)
                {
                    renderFontList.Add(runtimeFontMarker);
                    syntheticCharacters.Add(runtimeGlyphMarker);
                }

                LottieTextFontPlan[] fontPlans = BakeFontPlans(
                    resolvedFonts,
                    usage,
                    diagnostics,
                    cancellation);
                ThrowIfCancelled(cancellation, 1f, "Text and font preparation complete");
                return new LottieTextBakeResult(
                    new LottieTextPlan(
                        fontPlans,
                        layerPlans.ToArray(),
                        diagnostics.ToArray(),
                        complete,
                        hasRuntimeTemplate ? runtimeFontMarker : string.Empty,
                        hasRuntimeTemplate ? runtimeGlyphMarker : string.Empty),
                    renderRoot,
                    requiresDedicatedRuntime,
                    staticRewriteFailed);
            }
            finally
            {
                for (var index = 0; index < resolvedFonts.Count; index++)
                    resolvedFonts[index].Dispose();
            }
        }

        private static LottieTextBakeResult Finish(
            JObject renderRoot,
            LottieTextLayerPlan[] layers,
            List<string> diagnostics,
            bool complete,
            bool requiresDedicated)
        {
            return new LottieTextBakeResult(
                new LottieTextPlan(
                    Array.Empty<LottieTextFontPlan>(),
                    layers,
                    diagnostics.ToArray(),
                    complete),
                renderRoot,
                requiresDedicated);
        }

        private static bool TryResolveRequest(
            string animationId,
            FontRequest request,
            IReadOnlyList<LottieContainerResource> resources,
            LottieFontMapAsset fontMap,
            out byte[] bytes,
            out int faceIndex,
            out string sourceReference,
            out LottieFontSource source,
            out string diagnostic)
        {
            bytes = Array.Empty<byte>();
            faceIndex = request.FaceIndex;
            sourceReference = string.Empty;
            source = LottieFontSource.Unresolved;
            diagnostic = string.Empty;
            if (!string.IsNullOrEmpty(request.InlineData))
            {
                if (!TryDecodeDataUri(request.InlineData, out bytes, out diagnostic))
                    return false;
                sourceReference = "embedded:data-uri";
                source = LottieFontSource.Embedded;
                return true;
            }

            int bestScore = -1;
            var bestIndex = -1;
            for (var index = 0; index < resources.Count; index++)
            {
                LottieContainerResource resource = resources[index];
                if (!AppliesTo(resource, animationId))
                    continue;
                int score = ResourceMatchScore(resource, request);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestIndex = index;
                }
            }
            if (bestIndex >= 0 && bestScore > 0)
            {
                LottieContainerResource resource = resources[bestIndex];
                bytes = resource.Bytes;
                sourceReference = $"dotlottie:{resource.Path}";
                source = LottieFontSource.Embedded;
                return true;
            }

            if (fontMap != null)
            {
                if (fontMap.TryResolve(
                        request.Id,
                        request.Family,
                        request.Style,
                        out LottieMappedFont mapped,
                        out diagnostic))
                {
                    bytes = mapped.Bytes;
                    faceIndex = mapped.FaceIndex;
                    sourceReference = mapped.SourceReference;
                    source = mapped.Source;
                    return true;
                }
                if (!string.IsNullOrEmpty(diagnostic))
                    return false;
            }
            return false;
        }

        private static bool TryCreateResolved(
            string id,
            string family,
            string style,
            string sourceReference,
            LottieFontSource source,
            byte[] bytes,
            int faceIndex,
            out ResolvedFont resolved,
            out string diagnostic)
        {
            resolved = null;
            if (!LottieNativeFont.TryCreate(bytes, faceIndex, out LottieNativeFont native, out diagnostic))
                return false;
            resolved = new ResolvedFont(
                id,
                family,
                style,
                sourceReference,
                source,
                bytes,
                faceIndex,
                native);
            return true;
        }

        private static List<FontRequest> ParseFontRequests(
            JObject root,
            List<string> diagnostics,
            ref bool complete)
        {
            var result = new List<FontRequest>();
            if (root["fonts"]?["list"] is not JArray list)
                return result;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var index = 0; index < list.Count; index++)
            {
                if (list[index] is not JObject font)
                {
                    diagnostics.Add($"Font declaration {index} must be an object.");
                    complete = false;
                    continue;
                }
                string id = ReadString(font["fName"]);
                string family = ReadString(font["fFamily"]);
                string style = ReadString(font["fStyle"]);
                if (string.IsNullOrWhiteSpace(id))
                    id = !string.IsNullOrWhiteSpace(family) ? family : $"font-{index}";
                if (!seen.Add(id))
                {
                    diagnostics.Add($"Duplicate Lottie font id '{id}' was ignored.");
                    continue;
                }
                string path = ReadString(font["fPath"]);
                string inline = path.StartsWith("data:", StringComparison.OrdinalIgnoreCase)
                    ? path
                    : ReadString(font["fData"] ?? font["data"]);
                result.Add(new FontRequest(
                    id,
                    family,
                    style,
                    path,
                    inline,
                    Math.Max(0, ReadInt(font["faceIndex"], 0))));
            }
            return result;
        }

        private static List<LayerSource> FindTextLayers(JObject root)
        {
            var result = new List<LayerSource>();
            AddTextLayers(root["layers"] as JArray, 0, "$", result);
            if (root["assets"] is JArray assets)
            {
                var compositionSlot = 1;
                for (var index = 0; index < assets.Count; index++)
                {
                    if (assets[index] is JObject asset && asset["layers"] is JArray layers)
                    {
                        AddTextLayers(
                            layers,
                            compositionSlot++,
                            "$/assets/" + index.ToString(CultureInfo.InvariantCulture),
                            result);
                    }
                }
            }
            return result;
        }

        private static bool ResolveDynamicTextBinding(
            in LayerSource layer,
            string layerName,
            int layerIndex,
            bool fontMapDynamic,
            IReadOnlyList<LottieBinding> runtimeBindings,
            HashSet<string> mappedBindings,
            List<string> diagnostics,
            ref bool complete,
            ref string dynamicKey)
        {
            LottieBinding expressionBinding = null;
            string documentPath = layer.Pointer + "/t/d";
            for (var index = 0; index < runtimeBindings.Count; index++)
            {
                LottieBinding binding = runtimeBindings[index];
                if (binding == null || binding.ValueKind != LottieBindingValueKind.Text ||
                    IsGeneratedTextBindingPath(binding.PropertyPath) ||
                    !IsPathWithin(binding.PropertyPath, documentPath))
                {
                    continue;
                }

                mappedBindings.Add(binding.Id);
                if (expressionBinding == null)
                {
                    expressionBinding = binding;
                    continue;
                }
                if (string.Equals(expressionBinding.Id, binding.Id, StringComparison.Ordinal))
                    continue;

                diagnostics.Add(
                    $"Text layer '{layerName}' ({layer.Pointer}) has multiple runtime text " +
                    $"bindings ('{expressionBinding.Id}' and '{binding.Id}'). A layer can have " +
                    "one source-text owner; combine the expressions under one binding id.");
                complete = false;
            }

            if (expressionBinding == null)
                return fontMapDynamic;
            if (string.IsNullOrWhiteSpace(expressionBinding.Id))
            {
                diagnostics.Add(
                    $"Text layer '{layerName}' ({layer.Pointer}) has a runtime text binding " +
                    "with an empty id.");
                complete = false;
                return fontMapDynamic;
            }
            if (fontMapDynamic &&
                !string.Equals(dynamicKey, expressionBinding.Id, StringComparison.Ordinal))
            {
                diagnostics.Add(
                    $"Text layer '{layerName}' (index {layerIndex.ToString(CultureInfo.InvariantCulture)}) " +
                    $"is assigned Font Map key '{dynamicKey}' and expression binding " +
                    $"'{expressionBinding.Id}'. Give both sources the same key or remove one owner.");
                complete = false;
                return true;
            }

            dynamicKey = expressionBinding.Id;
            return true;
        }

        private static void ValidateRuntimeTextBindings(
            IReadOnlyList<LottieBinding> runtimeBindings,
            HashSet<string> mappedBindings,
            List<string> diagnostics,
            ref bool complete)
        {
            for (var index = 0; index < runtimeBindings.Count; index++)
            {
                LottieBinding binding = runtimeBindings[index];
                if (binding == null || binding.ValueKind != LottieBindingValueKind.Text ||
                    IsGeneratedTextBindingPath(binding.PropertyPath) ||
                    mappedBindings.Contains(binding.Id))
                {
                    continue;
                }
                diagnostics.Add(
                    $"Runtime text binding '{binding.Id}' at '{binding.PropertyPath}' does not " +
                    "target a text layer's source-document property. Dynamic text bindings must " +
                    "resolve below a canonical '$/.../layers/<index>/t/d' path.");
                complete = false;
            }
        }

        private static bool IsGeneratedTextBindingPath(string path)
        {
            return !string.IsNullOrEmpty(path) &&
                   path.StartsWith("$text/", StringComparison.Ordinal);
        }

        private static bool IsPathWithin(string path, string owner)
        {
            return string.Equals(path, owner, StringComparison.Ordinal) ||
                   (!string.IsNullOrEmpty(path) && path.StartsWith(owner + "/", StringComparison.Ordinal));
        }

        private static void PruneUnusedRenderFonts(
            JObject root,
            JArray fontList,
            JArray characters)
        {
            var usedNames = new HashSet<string>(StringComparer.Ordinal);
            List<LayerSource> layers = FindTextLayers(root);
            for (var layerIndex = 0; layerIndex < layers.Count; layerIndex++)
            {
                JToken keys = layers[layerIndex].Json["t"]?["d"]?["k"];
                if (keys is JArray keyframes)
                {
                    for (var index = 0; index < keyframes.Count; index++)
                    {
                        if (keyframes[index] is JObject key && key["s"] is JObject document)
                            usedNames.Add(ReadString(document["f"]));
                    }
                }
                else if (keys is JObject staticKey)
                {
                    JObject document = staticKey["s"] as JObject ?? staticKey;
                    usedNames.Add(ReadString(document["f"]));
                }
            }

            var usedFaces = new HashSet<string>(StringComparer.Ordinal);
            for (var index = fontList.Count - 1; index >= 0; index--)
            {
                if (fontList[index] is not JObject font)
                {
                    fontList.RemoveAt(index);
                    continue;
                }
                string name = ReadString(font["fName"]);
                if (!usedNames.Contains(name))
                {
                    fontList.RemoveAt(index);
                    continue;
                }
                usedFaces.Add(
                    ReadString(font["fFamily"]) + "\n" + ReadString(font["fStyle"]));
            }
            for (var index = characters.Count - 1; index >= 0; index--)
            {
                if (characters[index] is not JObject glyph ||
                    !usedFaces.Contains(
                        ReadString(glyph["fFamily"]) + "\n" + ReadString(glyph["style"])))
                {
                    characters.RemoveAt(index);
                }
            }
        }

        private static void AddTextLayers(
            JArray layers,
            int compositionSlot,
            string compositionPointer,
            List<LayerSource> result)
        {
            if (layers == null)
                return;
            for (var index = 0; index < layers.Count; index++)
            {
                if (layers[index] is JObject layer && ReadInt(layer["ty"], -1) == 5)
                {
                    result.Add(new LayerSource(
                        compositionSlot,
                        index,
                        compositionPointer + "/layers/" +
                        index.ToString(CultureInfo.InvariantCulture),
                        layer));
                }
            }
        }

        private static List<DocumentSource> ParseDocuments(
            LayerSource layer,
            ref int textDocumentCount,
            ref int aggregateTextUtf16Length,
            List<string> diagnostics,
            ref bool complete)
        {
            var result = new List<DocumentSource>();
            JToken keys = layer.Json["t"]?["d"]?["k"];
            if (keys is JArray keyframes)
            {
                if (keyframes.Count > MaximumTextDocumentKeyframes ||
                    textDocumentCount > MaximumTextDocumentKeyframes - keyframes.Count)
                {
                    diagnostics.Add(
                        $"Text layer '{ReadString(layer.Json["nm"])}' exceeds the supported " +
                        "text document keyframe limit.");
                    complete = false;
                    return result;
                }
                textDocumentCount += keyframes.Count;
                for (var index = 0; index < keyframes.Count; index++)
                {
                    if (keyframes[index] is not JObject keyframe)
                    {
                        diagnostics.Add(
                            $"Text layer '{ReadString(layer.Json["nm"])}' document keyframe " +
                            $"{index} must be an object.");
                        complete = false;
                        continue;
                    }
                    JObject document = keyframe["s"] as JObject;
                    if (document == null && keyframe["t"]?.Type == JTokenType.String)
                        document = keyframe;
                    if (document == null)
                    {
                        diagnostics.Add(
                            $"Text layer '{ReadString(layer.Json["nm"])}' document keyframe " +
                            $"{index} has no document object 's'.");
                        complete = false;
                        continue;
                    }
                    if (!TryParseBoundedDocument(
                            layer,
                            ReadFloat(keyframe["t"], 0f),
                            document,
                            ref aggregateTextUtf16Length,
                            diagnostics,
                            ref complete,
                            out DocumentSource parsed))
                    {
                        continue;
                    }
                    result.Add(parsed);
                }
            }
            else if (keys is JObject staticKey)
            {
                JObject document = staticKey["s"] as JObject ?? staticKey;
                if (textDocumentCount >= MaximumTextDocumentKeyframes)
                {
                    diagnostics.Add("The imported animation exceeds the supported text document keyframe limit.");
                    complete = false;
                }
                else if (TryParseBoundedDocument(
                             layer,
                             0f,
                             document,
                             ref aggregateTextUtf16Length,
                             diagnostics,
                             ref complete,
                             out DocumentSource parsed))
                {
                    result.Add(parsed);
                }
                textDocumentCount++;
            }
            else
            {
                diagnostics.Add(
                    $"Text layer '{ReadString(layer.Json["nm"])}' has no supported text-document keys.");
                complete = false;
            }
            result.Sort((left, right) => left.Frame.CompareTo(right.Frame));
            return result;
        }

        private static bool TryParseBoundedDocument(
            LayerSource layer,
            float frame,
            JObject document,
            ref int aggregateTextUtf16Length,
            List<string> diagnostics,
            ref bool complete,
            out DocumentSource parsed)
        {
            string text = ReadString(document["t"]);
            parsed = default;
            if (text.Length > MaximumDocumentUtf16Length)
            {
                diagnostics.Add(
                    $"Text layer '{ReadString(layer.Json["nm"])}' frame " +
                    $"{frame.ToString(CultureInfo.InvariantCulture)} exceeds the per-document UTF-16 limit.");
                complete = false;
                return false;
            }
            if (aggregateTextUtf16Length > MaximumAggregateTextUtf16Length - text.Length)
            {
                diagnostics.Add("The imported animation exceeds the aggregate text UTF-16 limit.");
                complete = false;
                return false;
            }

            aggregateTextUtf16Length += text.Length;
            parsed = ParseDocument(frame, document);
            return true;
        }

        private static bool TryReserveShapedText(
            LottieShapedRun[] runs,
            ref int shapedRunCount,
            ref int shapedGlyphCount,
            out string diagnostic)
        {
            diagnostic = string.Empty;
            if (runs.Length > MaximumAggregateShapedRuns - shapedRunCount)
            {
                diagnostic = "The aggregate shaped-run limit was exceeded.";
                return false;
            }

            var glyphs = 0;
            for (var index = 0; index < runs.Length; index++)
            {
                int count = runs[index].Glyphs.Length;
                if (count > MaximumAggregateShapedGlyphs - glyphs ||
                    glyphs > MaximumAggregateShapedGlyphs - shapedGlyphCount - count)
                {
                    diagnostic = "The aggregate shaped-glyph limit was exceeded.";
                    return false;
                }
                glyphs += count;
            }

            shapedRunCount += runs.Length;
            shapedGlyphCount += glyphs;
            return true;
        }

        private static DocumentSource ParseDocument(float frame, JObject document)
        {
            float size = Math.Max(0.01f, ReadFloat(document["s"], DefaultPixelSize));
            return new DocumentSource(
                frame,
                ReadString(document["t"]),
                ReadString(document["f"]),
                size,
                ReadFloat(document["lh"], size * 1.2f),
                ReadFloat(document["tr"], 0f),
                ReadFloat(document["ls"], 0f),
                ParseJustification(ReadInt(document["j"], 0)),
                ReadColor(document["fc"], Color.black),
                ReadColor(document["sc"], Color.clear),
                ReadFloat(document["sw"], 0f),
                ReadBool(document["of"], false),
                ReadVector2(document["ps"]),
                ReadVector2(document["sz"]),
                ReadString(document["locale"] ?? document["lang"]),
                document);
        }

        private static LottieTextAnimatorPlan[] ParseAnimators(
            JToken token,
            List<string> diagnostics,
            string layerName)
        {
            if (token is not JArray array || array.Count == 0)
                return Array.Empty<LottieTextAnimatorPlan>();
            var result = new List<LottieTextAnimatorPlan>(array.Count);
            for (var index = 0; index < array.Count; index++)
            {
                if (array[index] is not JObject animator || animator["s"] is not JObject selector)
                {
                    diagnostics.Add(
                        $"Text layer '{layerName}' animator {index} has no range selector; it was ignored.");
                    continue;
                }
                JObject properties = animator["a"] as JObject ?? new JObject();
                var selectorPlan = new LottieTextSelectorPlan(
                    EnumValue(ReadInt(selector["r"], 1), LottieTextSelectorUnits.Percentage),
                    EnumValue(ReadInt(selector["b"], 1), LottieTextSelectorBasedOn.Characters),
                    EnumValue(ReadInt(selector["sh"], 1), LottieTextSelectorShape.Square),
                    ReadInt(selector["rn"], 0) != 0,
                    ReadInt(selector["seed"], 0),
                    ParseTrack(selector["s"], 1),
                    ParseTrack(selector["e"], 1),
                    ParseTrack(selector["o"], 1),
                    ParseTrack(selector["a"], 1),
                    ParseTrack(selector["sm"], 1),
                    ParseTrack(selector["xe"], 1),
                    ParseTrack(selector["ne"], 1));
                result.Add(new LottieTextAnimatorPlan(
                    ReadString(animator["nm"]),
                    selectorPlan,
                    ParseTrack(properties["p"], 3),
                    ParseTrack(properties["s"], 3),
                    ParseTrack(properties["r"], 1),
                    ParseTrack(properties["o"], 1),
                    ParseTrack(properties["fc"], 4),
                    ParseTrack(properties["sc"], 4),
                    ParseTrack(properties["sw"], 1),
                    ParseTrack(properties["t"], 1)));
            }
            return result.ToArray();
        }

        private static LottieTextTrack ParseTrack(JToken property, int dimensions)
        {
            if (property == null || property.Type == JTokenType.Null)
                return null;
            JToken value = property is JObject objectProperty && objectProperty["k"] != null
                ? objectProperty["k"]
                : property;
            if (value is JArray keyframes && keyframes.Count != 0 &&
                keyframes[0] is JObject first && first["t"] != null)
            {
                var parsed = new LottieTextTrackKeyframe[keyframes.Count];
                Vector4 previousEnd = Vector4.zero;
                for (var index = 0; index < keyframes.Count; index++)
                {
                    JObject keyframe = keyframes[index] as JObject ?? new JObject();
                    Vector4 start = keyframe["s"] != null
                        ? ReadVector4(keyframe["s"])
                        : previousEnd;
                    if (keyframe["e"] != null)
                        previousEnd = ReadVector4(keyframe["e"]);
                    else
                        previousEnd = start;
                    Vector2 incoming = index == 0 || keyframes[index - 1] is not JObject previous
                        ? new Vector2(1f, 1f)
                        : ReadEase(previous["i"], new Vector2(1f, 1f));
                    parsed[index] = new LottieTextTrackKeyframe(
                        ReadFloat(keyframe["t"], index),
                        start,
                        ReadInt(keyframe["h"], 0) == 1,
                        ReadEase(keyframe["o"], Vector2.zero),
                        incoming);
                }
                return new LottieTextTrack(dimensions, parsed);
            }
            return new LottieTextTrack(
                dimensions,
                new[]
                {
                    new LottieTextTrackKeyframe(
                        0f,
                        ReadVector4(value),
                        true,
                        Vector2.zero,
                        Vector2.one)
                });
        }

        private static LottieTextFontPlan[] BakeFontPlans(
            List<ResolvedFont> fonts,
            Dictionary<ResolvedFont, FontUsage> usage,
            List<string> diagnostics,
            Func<float, string, bool> cancellation)
        {
            var result = new List<LottieTextFontPlan>();
            for (var index = 0; index < fonts.Count; index++)
            {
                float fontProgress = Progress(0.85f, 0.99f, index, fonts.Count);
                ThrowIfCancelled(
                    cancellation,
                    fontProgress,
                    $"Preparing font payload {index + 1} of {fonts.Count}");
                ResolvedFont font = fonts[index];
                if (!usage.TryGetValue(font, out FontUsage used))
                    continue;
                byte[] output = font.Bytes;
                var subsetted = false;
                if (!used.Dynamic)
                {
                    uint[] codepoints = new uint[used.Codepoints.Count];
                    used.Codepoints.CopyTo(codepoints);
                    Array.Sort(codepoints);
                    string subsetDiagnostic;
                    string verifyDiagnostic = string.Empty;
                    if (font.Native.TrySubset(
                            codepoints,
                            out byte[] subset,
                            out subsetDiagnostic) &&
                        VerifySubset(
                            font.Bytes,
                            font.FaceIndex,
                            subset,
                            0,
                            used.GlyphIds,
                            out verifyDiagnostic))
                    {
                        output = subset;
                        subsetted = true;
                    }
                    else
                    {
                        if (string.IsNullOrEmpty(subsetDiagnostic))
                            subsetDiagnostic = verifyDiagnostic;
                        diagnostics.Add(
                            $"Font '{font.Id}' could not be safely subset ({subsetDiagnostic}); the " +
                            "full font was retained so rendering remains correct.");
                    }
                    ThrowIfCancelled(
                        cancellation,
                        fontProgress,
                        $"Prepared font payload {index + 1} of {fonts.Count}");
                }
                result.Add(new LottieTextFontPlan(
                    font.Id,
                    font.Family,
                    font.Style,
                    font.SourceReference,
                    font.Source,
                    subsetted,
                    used.Dynamic,
                    output,
                    subsetted ? 0 : font.FaceIndex));
            }
            return result.ToArray();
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

        private static void ThrowIfCancelled(
            Func<float, string, bool> cancellation,
            float progress,
            string stage)
        {
            if (cancellation != null && cancellation(
                    Math.Max(0f, Math.Min(1f, progress)),
                    stage))
            {
                throw new OperationCanceledException("Lottie text and font preparation was cancelled.");
            }
        }

        private static bool VerifySubset(
            byte[] sourceBytes,
            int sourceFaceIndex,
            byte[] bytes,
            int faceIndex,
            HashSet<uint> glyphIds,
            out string diagnostic)
        {
            if (!LottieNativeFont.TryCreate(bytes, faceIndex, out LottieNativeFont subset, out diagnostic))
                return false;
            using (subset)
            {
                foreach (uint glyphId in glyphIds)
                {
                    if (!subset.TryGetOutline(
                            glyphId,
                            DefaultPixelSize,
                            out _,
                            out diagnostic))
                    {
                        return false;
                    }
                }
            }
            if (!TryReadSfntNameIds(
                    sourceBytes,
                    sourceFaceIndex,
                    out HashSet<ushort> sourceNameIds,
                    out diagnostic) ||
                !TryReadSfntNameIds(
                    bytes,
                    faceIndex,
                    out HashSet<ushort> subsetNameIds,
                    out diagnostic))
            {
                return false;
            }
            ushort[] complianceNameIds = { 0, 13, 14 };
            for (var index = 0; index < complianceNameIds.Length; index++)
            {
                ushort nameId = complianceNameIds[index];
                if (sourceNameIds.Contains(nameId) && !subsetNameIds.Contains(nameId))
                {
                    diagnostic =
                        $"the subset dropped required name-table record {nameId}";
                    return false;
                }
            }
            diagnostic = string.Empty;
            return true;
        }

        internal static bool TryReadSfntNameIds(
            byte[] bytes,
            int faceIndex,
            out HashSet<ushort> nameIds,
            out string diagnostic)
        {
            nameIds = new HashSet<ushort>();
            diagnostic = string.Empty;
            if (bytes == null || bytes.Length < 12 || faceIndex < 0)
            {
                diagnostic = "font bytes or face index are invalid";
                return false;
            }

            int faceOffset;
            if (ReadTag(bytes, 0) == 0x74746366u)
            {
                long faceRecordOffset = 12L + (long)faceIndex * 4L;
                if (!TryReadUInt32(bytes, 8, out uint faceCount) ||
                    (uint)faceIndex >= faceCount ||
                    faceRecordOffset > int.MaxValue ||
                    !TryReadUInt32(bytes, (int)faceRecordOffset, out uint rawFaceOffset) ||
                    rawFaceOffset > int.MaxValue)
                {
                    diagnostic = "font collection face directory is invalid";
                    return false;
                }
                faceOffset = (int)rawFaceOffset;
            }
            else
            {
                if (faceIndex != 0)
                {
                    diagnostic = "single-face font was opened with a non-zero face index";
                    return false;
                }
                faceOffset = 0;
            }

            if (faceOffset > bytes.Length - 12 ||
                !TryReadUInt16(bytes, faceOffset + 4, out ushort tableCount))
            {
                diagnostic = "font table directory is truncated";
                return false;
            }
            int recordsOffset = faceOffset + 12;
            for (var tableIndex = 0; tableIndex < tableCount; tableIndex++)
            {
                long rawRecordOffset = recordsOffset + (long)tableIndex * 16L;
                if (rawRecordOffset > bytes.Length - 16)
                {
                    diagnostic = "font table directory is truncated";
                    return false;
                }
                int recordOffset = (int)rawRecordOffset;
                if (!TryReadUInt32(bytes, recordOffset, out uint tag) ||
                    !TryReadUInt32(bytes, recordOffset + 8, out uint rawTableOffset) ||
                    !TryReadUInt32(bytes, recordOffset + 12, out uint rawTableLength))
                {
                    diagnostic = "font table directory is truncated";
                    return false;
                }
                if (tag != 0x6e616d65u)
                    continue;
                if (rawTableOffset > int.MaxValue || rawTableLength > int.MaxValue)
                {
                    diagnostic = "font name table exceeds supported bounds";
                    return false;
                }
                int nameOffset = (int)rawTableOffset;
                int nameLength = (int)rawTableLength;
                if (nameOffset < 0 || nameLength < 6 ||
                    nameOffset > bytes.Length - nameLength ||
                    !TryReadUInt16(bytes, nameOffset + 2, out ushort recordCount))
                {
                    diagnostic = "font name table is truncated";
                    return false;
                }
                int nameRecords = nameOffset + 6;
                if (recordCount > (nameLength - 6) / 12)
                {
                    diagnostic = "font name records exceed the table bounds";
                    return false;
                }
                for (var recordIndex = 0; recordIndex < recordCount; recordIndex++)
                {
                    int nameRecord = nameRecords + recordIndex * 12;
                    if (!TryReadUInt16(bytes, nameRecord + 6, out ushort nameId))
                    {
                        diagnostic = "font name record is truncated";
                        return false;
                    }
                    nameIds.Add(nameId);
                }
                return true;
            }

            // Fonts without a name table are legal inputs; there is no metadata to preserve.
            return true;
        }

        private static uint ReadTag(byte[] bytes, int offset)
        {
            return TryReadUInt32(bytes, offset, out uint value) ? value : 0u;
        }

        private static bool TryReadUInt16(byte[] bytes, int offset, out ushort value)
        {
            value = 0;
            if (offset < 0 || offset > bytes.Length - 2)
                return false;
            value = (ushort)((bytes[offset] << 8) | bytes[offset + 1]);
            return true;
        }

        private static bool TryReadUInt32(byte[] bytes, int offset, out uint value)
        {
            value = 0u;
            if (offset < 0 || offset > bytes.Length - 4)
                return false;
            value = ((uint)bytes[offset] << 24) |
                    ((uint)bytes[offset + 1] << 16) |
                    ((uint)bytes[offset + 2] << 8) |
                    bytes[offset + 3];
            return true;
        }

        private static FontUsage GetUsage(
            Dictionary<ResolvedFont, FontUsage> usage,
            ResolvedFont font)
        {
            if (!usage.TryGetValue(font, out FontUsage found))
            {
                found = new FontUsage();
                usage.Add(font, found);
            }
            return found;
        }

        private static void AddRunUsage(
            string text,
            in LottieShapedRun run,
            FontUsage usage)
        {
            int end = checked(run.TextOffset + run.TextLength);
            for (int index = run.TextOffset; index < end;)
            {
                LottieUnicode.ReadScalar(text, index, out uint codepoint, out int width);
                usage.Codepoints.Add(codepoint);
                index += width;
            }
            ReadOnlySpan<LottieShapedGlyph> glyphs = run.Glyphs;
            for (var index = 0; index < glyphs.Length; index++)
                usage.GlyphIds.Add(glyphs[index].GlyphId);
        }

        private static ResolvedFont ResolvePrimary(
            string id,
            List<FontRequest> requests,
            Dictionary<string, ResolvedFont> resolvedById,
            List<ResolvedFont> bundled)
        {
            if (!string.IsNullOrEmpty(id) && resolvedById.TryGetValue(id, out ResolvedFont exact))
                return exact;
            for (var index = 0; index < requests.Count; index++)
            {
                FontRequest request = requests[index];
                if ((string.Equals(request.Family, id, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(request.Id, id, StringComparison.OrdinalIgnoreCase)) &&
                    resolvedById.TryGetValue(request.Id, out ResolvedFont matched))
                {
                    return matched;
                }
            }
            return bundled.Count == 0 ? null : bundled[0];
        }

        private static List<ResolvedFont> BuildFallbackChain(
            ResolvedFont primary,
            List<ResolvedFont> bundled)
        {
            var result = new List<ResolvedFont>(bundled.Count + 1);
            if (primary != null)
                result.Add(primary);
            for (var index = 0; index < bundled.Count; index++)
            {
                if (!ReferenceEquals(primary, bundled[index]))
                    result.Add(bundled[index]);
            }
            return result;
        }

        private static int ResourceMatchScore(
            LottieContainerResource resource,
            FontRequest request)
        {
            string resourceId = NormalizePath(resource.Id);
            string resourcePath = NormalizePath(resource.Path);
            string requestedPath = NormalizePath(request.Path);
            if (!string.IsNullOrEmpty(requestedPath))
            {
                if (string.Equals(resourceId, requestedPath, StringComparison.Ordinal))
                    return 200;
                if (resourcePath.EndsWith("/" + requestedPath, StringComparison.Ordinal) ||
                    string.Equals(resourcePath, requestedPath, StringComparison.Ordinal))
                {
                    return 180;
                }
                if (string.Equals(
                        Path.GetFileName(resourceId),
                        Path.GetFileName(requestedPath),
                        StringComparison.Ordinal))
                {
                    return 160;
                }
            }
            if (string.Equals(resourceId, request.Id, StringComparison.Ordinal))
                return 120;
            string fileName = Path.GetFileNameWithoutExtension(resourceId);
            if (string.Equals(fileName, request.Id, StringComparison.OrdinalIgnoreCase))
                return 100;
            return 0;
        }

        private static bool AppliesTo(LottieContainerResource resource, string animationId)
        {
            if (resource.AnimationIds.Count == 0 || string.IsNullOrEmpty(animationId))
                return true;
            for (var index = 0; index < resource.AnimationIds.Count; index++)
            {
                if (string.Equals(
                        resource.AnimationIds[index],
                        animationId,
                        StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool TryDecodeDataUri(
            string dataUri,
            out byte[] bytes,
            out string diagnostic)
        {
            bytes = Array.Empty<byte>();
            diagnostic = string.Empty;
            int comma = dataUri.IndexOf(',');
            if (!dataUri.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || comma < 0 ||
                dataUri.IndexOf(";base64", 5, comma - 5, StringComparison.OrdinalIgnoreCase) < 0)
            {
                diagnostic = "Embedded font data must be a base64 data URI.";
                return false;
            }
            try
            {
                bytes = Convert.FromBase64String(dataUri.Substring(comma + 1));
            }
            catch (FormatException exception)
            {
                diagnostic = $"Embedded font base64 is malformed: {exception.Message}";
                return false;
            }
            if (bytes.Length == 0)
            {
                diagnostic = "Embedded font data is empty.";
                return false;
            }
            return true;
        }

        private static string NormalizePath(string value)
        {
            return string.IsNullOrWhiteSpace(value)
                ? string.Empty
                : value.Trim().Replace('\\', '/').TrimStart('/');
        }

        private static string BuildRuntimeMarkerPrefix(string animationId, JObject root)
        {
            const ulong offset = 14695981039346656037ul;
            const ulong prime = 1099511628211ul;
            ulong hash = offset;
            HashText(animationId ?? string.Empty, ref hash, prime);
            string canonical = root.ToString(Newtonsoft.Json.Formatting.None);
            HashText(canonical, ref hash, prime);
            string prefix = "__bc_runtime_text_" + hash.ToString("x16");
            while (canonical.IndexOf(prefix, StringComparison.Ordinal) >= 0)
                prefix += "_x";
            return prefix;
        }

        private static void HashText(string value, ref ulong hash, ulong prime)
        {
            for (var index = 0; index < value.Length; index++)
            {
                char character = value[index];
                hash = (hash ^ (byte)character) * prime;
                hash = (hash ^ (byte)(character >> 8)) * prime;
            }
        }

        private static LottieTextJustification ParseJustification(int value)
        {
            return value >= 0 && value <= 6
                ? (LottieTextJustification)value
                : LottieTextJustification.Left;
        }

        private static T EnumValue<T>(int value, T fallback) where T : struct, Enum
        {
            return Enum.IsDefined(typeof(T), value) ? (T)(object)value : fallback;
        }

        private static Vector2 ReadEase(JToken token, Vector2 fallback)
        {
            if (token is not JObject ease)
                return fallback;
            return new Vector2(
                ReadFirstFloat(ease["x"], fallback.x),
                ReadFirstFloat(ease["y"], fallback.y));
        }

        private static float ReadFirstFloat(JToken token, float fallback)
        {
            while (token is JArray array && array.Count != 0)
                token = array[0];
            return ReadFloat(token, fallback);
        }

        private static Vector2 ReadVector2(JToken token)
        {
            Vector4 value = ReadVector4(token);
            return new Vector2(value.x, value.y);
        }

        private static Vector4 ReadVector4(JToken token)
        {
            while (token is JArray wrapper && wrapper.Count == 1 && wrapper[0] is JArray)
                token = wrapper[0];
            if (token is JArray values)
            {
                return new Vector4(
                    ReadFloat(values.Count > 0 ? values[0] : null, 0f),
                    ReadFloat(values.Count > 1 ? values[1] : null, 0f),
                    ReadFloat(values.Count > 2 ? values[2] : null, 0f),
                    ReadFloat(values.Count > 3 ? values[3] : null, 0f));
            }
            return new Vector4(ReadFloat(token, 0f), 0f, 0f, 0f);
        }

        private static Color ReadColor(JToken token, Color fallback)
        {
            if (token is not JArray values || values.Count < 3)
                return fallback;
            return new Color(
                ReadFloat(values[0], fallback.r),
                ReadFloat(values[1], fallback.g),
                ReadFloat(values[2], fallback.b),
                ReadFloat(values.Count > 3 ? values[3] : null, fallback.a));
        }

        private static string ReadString(JToken token)
        {
            return token?.Type == JTokenType.String ? token.Value<string>() ?? string.Empty : string.Empty;
        }

        private static int ReadInt(JToken token, int fallback)
        {
            return token?.Type is JTokenType.Integer or JTokenType.Float
                ? token.Value<int>()
                : fallback;
        }

        private static float ReadFloat(JToken token, float fallback)
        {
            if (token?.Type is not (JTokenType.Integer or JTokenType.Float))
                return fallback;
            float value = token.Value<float>();
            return float.IsNaN(value) || float.IsInfinity(value) ? fallback : value;
        }

        private static bool ReadBool(JToken token, bool fallback)
        {
            if (token?.Type == JTokenType.Boolean)
                return token.Value<bool>();
            if (token?.Type == JTokenType.Integer)
                return token.Value<int>() != 0;
            return fallback;
        }

        internal sealed class ResolvedFont : IDisposable
        {
            internal string Id { get; }
            internal string Family { get; }
            internal string Style { get; }
            internal string SourceReference { get; }
            internal LottieFontSource Source { get; }
            internal byte[] Bytes { get; }
            internal int FaceIndex { get; }
            internal LottieNativeFont Native { get; }

            internal ResolvedFont(
                string id,
                string family,
                string style,
                string sourceReference,
                LottieFontSource source,
                byte[] bytes,
                int faceIndex,
                LottieNativeFont native)
            {
                Id = id;
                Family = family;
                Style = style;
                SourceReference = sourceReference;
                Source = source;
                Bytes = bytes;
                FaceIndex = faceIndex;
                Native = native;
            }

            public void Dispose()
            {
                Native.Dispose();
            }
        }

        internal readonly struct LayerSource
        {
            internal int CompositionSlot { get; }
            internal int SourceArraySlot { get; }
            internal string Pointer { get; }
            internal JObject Json { get; }

            internal LayerSource(
                int compositionSlot,
                int sourceArraySlot,
                string pointer,
                JObject json)
            {
                CompositionSlot = compositionSlot;
                SourceArraySlot = sourceArraySlot;
                Pointer = pointer;
                Json = json;
            }
        }

        internal sealed class DocumentSource
        {
            internal float Frame { get; }
            internal string Text { get; }
            internal string FontId { get; }
            internal float FontSize { get; }
            internal string Language { get; }
            internal JObject Json { get; }
            private readonly float lineHeight;
            private readonly float tracking;
            private readonly float baselineShift;
            private readonly LottieTextJustification justification;
            private readonly Color fillColor;
            private readonly Color strokeColor;
            private readonly float strokeWidth;
            private readonly bool strokeOverFill;
            private readonly Vector2 boxPosition;
            private readonly Vector2 boxSize;

            internal DocumentSource(
                float frame,
                string text,
                string fontId,
                float fontSize,
                float importedLineHeight,
                float importedTracking,
                float importedBaselineShift,
                LottieTextJustification importedJustification,
                Color importedFillColor,
                Color importedStrokeColor,
                float importedStrokeWidth,
                bool importedStrokeOverFill,
                Vector2 importedBoxPosition,
                Vector2 importedBoxSize,
                string language,
                JObject json)
            {
                Frame = frame;
                Text = text ?? string.Empty;
                FontId = fontId ?? string.Empty;
                FontSize = fontSize;
                lineHeight = importedLineHeight;
                tracking = importedTracking;
                baselineShift = importedBaselineShift;
                justification = importedJustification;
                fillColor = importedFillColor;
                strokeColor = importedStrokeColor;
                strokeWidth = importedStrokeWidth;
                strokeOverFill = importedStrokeOverFill;
                boxPosition = importedBoxPosition;
                boxSize = importedBoxSize;
                Language = language ?? string.Empty;
                Json = json;
            }

            internal LottieTextDocumentKeyframe ToPlan(
                LottieTextBakedRun[] runs,
                string resolvedFontId,
                string runtimeTextMarker)
            {
                return new LottieTextDocumentKeyframe(
                    Frame,
                    Text,
                    FontId,
                    FontSize,
                    lineHeight,
                    tracking,
                    baselineShift,
                    justification,
                    fillColor,
                    strokeColor,
                    strokeWidth,
                    strokeOverFill,
                    boxPosition,
                    boxSize,
                    runs,
                    resolvedFontId,
                    Language,
                    runtimeTextMarker);
            }
        }

        internal readonly struct ShapedRun
        {
            internal ResolvedFont Font { get; }
            internal LottieShapedRun Run { get; }

            internal ShapedRun(ResolvedFont font, in LottieShapedRun run)
            {
                Font = font;
                Run = run;
            }
        }

        internal readonly struct BakedDocument
        {
            internal DocumentSource Source { get; }
            internal LottieTextDocumentKeyframe Plan { get; }
            internal ShapedRun[] Runs { get; }

            internal BakedDocument(
                DocumentSource source,
                LottieTextDocumentKeyframe plan,
                ShapedRun[] runs)
            {
                Source = source;
                Plan = plan;
                Runs = runs;
            }
        }

        private readonly struct FontRequest
        {
            internal string Id { get; }
            internal string Family { get; }
            internal string Style { get; }
            internal string Path { get; }
            internal string InlineData { get; }
            internal int FaceIndex { get; }

            internal FontRequest(
                string id,
                string family,
                string style,
                string path,
                string inlineData,
                int faceIndex)
            {
                Id = id;
                Family = family;
                Style = style;
                Path = path ?? string.Empty;
                InlineData = inlineData ?? string.Empty;
                FaceIndex = faceIndex;
            }
        }

        private sealed class FontUsage
        {
            internal HashSet<uint> Codepoints { get; } = new HashSet<uint>();
            internal HashSet<uint> GlyphIds { get; } = new HashSet<uint>();
            internal bool Dynamic { get; set; }
        }
    }
}
