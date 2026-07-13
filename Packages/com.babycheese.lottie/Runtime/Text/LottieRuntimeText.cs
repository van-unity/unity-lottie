using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace BabyCheese.Lottie
{
    /// <summary>
    /// Owns the native fonts required by one ThorVG instance and materializes import-time text
    /// templates into local-glyph Lottie JSON. This path runs only while preparing or changing
    /// text; frame evaluation continues to use ThorVG's allocation-free prepared animation.
    /// </summary>
    internal sealed class LottieRuntimeText : IDisposable
    {
        private const int NormalizedFontSize = 100;
        private const uint FirstPrivateUse = 0xE000u;
        private const uint LastBmpPrivateUse = 0xF8FFu;
        private const uint FirstSupplementaryPrivateUse = 0xF0000u;
        private const uint LastSupplementaryPrivateUse = 0x10FFFDu;

        private static readonly Encoding StrictUtf8 =
            new UTF8Encoding(false, true);

        private readonly LottieTextPlan plan;
        private readonly LottieNativeFont[] fonts;

        private LottieRuntimeText(LottieTextPlan importedPlan, LottieNativeFont[] importedFonts)
        {
            plan = importedPlan;
            fonts = importedFonts;
        }

        internal static bool TryCreate(
            LottieTextPlan plan,
            out LottieRuntimeText runtimeText,
            out string diagnostic)
        {
            runtimeText = null;
            diagnostic = string.Empty;
            if (plan == null || !plan.IsComplete || !plan.HasRuntimeTemplate)
            {
                diagnostic = "The imported text plan has no complete runtime source template.";
                return false;
            }

            ReadOnlySpan<LottieTextFontPlan> fontPlans = plan.Fonts;
            if (fontPlans.Length == 0)
            {
                diagnostic = "The runtime text plan contains no resolved fonts.";
                return false;
            }

            var created = new LottieNativeFont[fontPlans.Length];
            for (var index = 0; index < fontPlans.Length; index++)
            {
                LottieTextFontPlan fontPlan = fontPlans[index];
                if (fontPlan == null || fontPlan.FaceIndex < 0 || fontPlan.Bytes.Length == 0)
                {
                    diagnostic = $"Runtime text font slot {index} is incomplete.";
                    DisposeFonts(created);
                    return false;
                }
                if (!LottieNativeFont.TryCreate(
                        fontPlan.BytesArray,
                        fontPlan.FaceIndex,
                        out created[index],
                        out diagnostic))
                {
                    diagnostic =
                        $"Runtime text font '{fontPlan.Id}' could not be opened: {diagnostic}";
                    DisposeFonts(created);
                    return false;
                }
            }

            runtimeText = new LottieRuntimeText(plan, created);
            return true;
        }

        internal bool TryBuild(
            ReadOnlySpan<byte> sourceTemplateUtf8,
            string[] layerOverrides,
            out byte[] sourceJsonUtf8,
            out string diagnostic)
        {
            try
            {
                return TryBuildCore(
                    sourceTemplateUtf8,
                    layerOverrides,
                    out sourceJsonUtf8,
                    out diagnostic);
            }
            catch (Exception exception) when (
                exception is InvalidOperationException ||
                exception is OverflowException ||
                exception is ArgumentException)
            {
                sourceJsonUtf8 = Array.Empty<byte>();
                diagnostic = "Runtime text glyph conversion failed: " + exception.Message;
                return false;
            }
        }

        private bool TryBuildCore(
            ReadOnlySpan<byte> sourceTemplateUtf8,
            string[] layerOverrides,
            out byte[] sourceJsonUtf8,
            out string diagnostic)
        {
            sourceJsonUtf8 = Array.Empty<byte>();
            diagnostic = string.Empty;
            ReadOnlySpan<LottieTextLayerPlan> layers = plan.Layers;
            if (layerOverrides != null && layerOverrides.Length != layers.Length)
            {
                diagnostic =
                    $"Runtime text override count {layerOverrides.Length} does not match " +
                    $"the imported layer count {layers.Length}.";
                return false;
            }

            string source;
            try
            {
                source = StrictUtf8.GetString(sourceTemplateUtf8.ToArray());
            }
            catch (DecoderFallbackException exception)
            {
                diagnostic = $"The imported runtime text template is not UTF-8: {exception.Message}";
                return false;
            }

            var fontJson = new StringBuilder(256);
            var glyphJson = new StringBuilder(4096);
            string firstSyntheticFamily = string.Empty;
            for (var layerIndex = 0; layerIndex < layers.Length; layerIndex++)
            {
                LottieTextLayerPlan layer = layers[layerIndex];
                if (layer == null || !layer.RequiresRuntimeGeneration)
                    continue;
                if (string.IsNullOrEmpty(layer.SyntheticFontId) || layer.Documents.Length == 0)
                {
                    diagnostic =
                        $"Runtime text layer {layerIndex} has no synthetic font id or documents.";
                    return false;
                }

                if (fontJson.Length != 0)
                    fontJson.Append(',');
                AppendSyntheticFont(fontJson, layer.SyntheticFontId);
                if (firstSyntheticFamily.Length == 0)
                    firstSyntheticFamily = layer.SyntheticFontId;

                string overrideText = layerOverrides != null
                    ? layerOverrides[layerIndex]
                    : null;
                if (!TryBuildLayer(
                        layer,
                        overrideText,
                        glyphJson,
                        ref source,
                        out diagnostic))
                {
                    return false;
                }
            }

            if (fontJson.Length == 0)
            {
                diagnostic = "The text template contains no runtime-generated layer.";
                return false;
            }
            if (glyphJson.Length == 0)
                AppendEmptyGlyph(glyphJson, firstSyntheticFamily);

            if (!TryReplaceMarker(
                    ref source,
                    plan.RuntimeFontMarker,
                    fontJson.ToString(),
                    "font list",
                    out diagnostic) ||
                !TryReplaceMarker(
                    ref source,
                    plan.RuntimeGlyphMarker,
                    glyphJson.ToString(),
                    "glyph list",
                    out diagnostic))
            {
                return false;
            }

            if (ContainsQuotedMarker(source, plan.RuntimeFontMarker) ||
                ContainsQuotedMarker(source, plan.RuntimeGlyphMarker))
            {
                diagnostic = "Runtime text generation left an unresolved global template marker.";
                return false;
            }
            for (var layerIndex = 0; layerIndex < layers.Length; layerIndex++)
            {
                LottieTextLayerPlan layer = layers[layerIndex];
                if (layer == null || !layer.RequiresRuntimeGeneration)
                    continue;
                ReadOnlySpan<LottieTextDocumentKeyframe> documents = layer.Documents;
                for (var documentIndex = 0; documentIndex < documents.Length; documentIndex++)
                {
                    if (!ContainsQuotedMarker(source, documents[documentIndex].RuntimeTextMarker))
                        continue;
                    diagnostic =
                        $"Runtime text generation left the marker for layer {layerIndex}, " +
                        $"document {documentIndex} unresolved.";
                    return false;
                }
            }

            sourceJsonUtf8 = StrictUtf8.GetBytes(source);
            return true;
        }

        public void Dispose()
        {
            DisposeFonts(fonts);
        }

        private bool TryBuildLayer(
            LottieTextLayerPlan layer,
            string overrideText,
            StringBuilder glyphJson,
            ref string source,
            out string diagnostic)
        {
            diagnostic = string.Empty;
            var tokens = new Dictionary<RuntimeGlyphKey, string>();
            var tokenKeys = new Dictionary<string, RuntimeGlyphKey>(StringComparer.Ordinal);
            uint nextToken = FirstPrivateUse;
            ReadOnlySpan<LottieTextDocumentKeyframe> documents = layer.Documents;
            for (var documentIndex = 0; documentIndex < documents.Length; documentIndex++)
            {
                LottieTextDocumentKeyframe document = documents[documentIndex];
                string text = layer.SupportsDynamicText && overrideText != null
                    ? overrideText
                    : document.Text;
                if (!LottieUnicode.TryValidate(text, out diagnostic))
                {
                    diagnostic =
                        $"Text layer '{layer.LayerName}' update is invalid: {diagnostic}";
                    return false;
                }
                if (!TryBuildFallbackChain(
                        document.ResolvedFontId,
                        out List<LottieNativeFont> fallback,
                        out List<int> planFontIndices,
                        out diagnostic))
                {
                    diagnostic =
                        $"Text layer '{layer.LayerName}' document {documentIndex}: {diagnostic}";
                    return false;
                }

                int pixelSize = Mathf.Clamp(Mathf.RoundToInt(document.FontSize), 1, 16384);
                if (!LottieTextLayout.TryShapeWithFallback(
                        text,
                        pixelSize,
                        LottieTextDirection.Auto,
                        document.Language,
                        fallback,
                        out LottieShapedRun[] runs,
                        out diagnostic))
                {
                    diagnostic =
                        $"Text layer '{layer.LayerName}' document {documentIndex} could not be " +
                        $"shaped: {diagnostic}";
                    return false;
                }
                if (!LottieTextLayout.TryValidateSyntheticSelectorSemantics(
                        text,
                        runs,
                        layer.Animators,
                        out diagnostic))
                {
                    diagnostic =
                        $"Text layer '{layer.LayerName}' document {documentIndex}: {diagnostic}";
                    return false;
                }
                if (!TryBuildDocumentText(
                        text,
                        pixelSize,
                        runs,
                        planFontIndices,
                        layer.SyntheticFontId,
                        tokens,
                        tokenKeys,
                        ref nextToken,
                        glyphJson,
                        out string rewritten,
                        out diagnostic))
                {
                    diagnostic =
                        $"Text layer '{layer.LayerName}' document {documentIndex}: {diagnostic}";
                    return false;
                }
                if (!TryReplaceMarker(
                        ref source,
                        document.RuntimeTextMarker,
                        JsonString(rewritten),
                        $"text layer '{layer.LayerName}' document {documentIndex}",
                        out diagnostic))
                {
                    return false;
                }
            }
            return true;
        }

        private bool TryBuildFallbackChain(
            string resolvedFontId,
            out List<LottieNativeFont> fallback,
            out List<int> planFontIndices,
            out string diagnostic)
        {
            fallback = new List<LottieNativeFont>();
            planFontIndices = new List<int>();
            diagnostic = string.Empty;
            ReadOnlySpan<LottieTextFontPlan> available = plan.Fonts;
            var primary = -1;
            for (var index = 0; index < available.Length; index++)
            {
                if (string.Equals(available[index].Id, resolvedFontId, StringComparison.Ordinal))
                {
                    primary = index;
                    break;
                }
            }
            if (primary < 0)
            {
                diagnostic = $"resolved primary font '{resolvedFontId}' is absent from the plan.";
                return false;
            }

            fallback.Add(fonts[primary]);
            planFontIndices.Add(primary);
            for (var index = 0; index < available.Length; index++)
            {
                if (index == primary || available[index].Source != LottieFontSource.BundledNoto)
                    continue;
                fallback.Add(fonts[index]);
                planFontIndices.Add(index);
            }
            return true;
        }

        private bool TryBuildDocumentText(
            string text,
            int pixelSize,
            LottieShapedRun[] runs,
            List<int> planFontIndices,
            string syntheticFamily,
            Dictionary<RuntimeGlyphKey, string> tokens,
            Dictionary<string, RuntimeGlyphKey> tokenKeys,
            ref uint nextToken,
            StringBuilder glyphJson,
            out string rewritten,
            out string diagnostic)
        {
            diagnostic = string.Empty;
            var output = new StringBuilder(Math.Max(16, text.Length));
            List<Paragraph> paragraphs = FindParagraphs(text);
            for (var paragraphIndex = 0; paragraphIndex < paragraphs.Count; paragraphIndex++)
            {
                Paragraph paragraph = paragraphs[paragraphIndex];
                for (var runIndex = 0; runIndex < runs.Length; runIndex++)
                {
                    LottieShapedRun run = runs[runIndex];
                    int runStart = run.TextOffset;
                    int runEnd = checked(runStart + run.TextLength);
                    if (runEnd <= paragraph.Start || runStart >= paragraph.SeparatorEnd)
                        continue;
                    if ((uint)run.FontIndex >= (uint)planFontIndices.Count)
                    {
                        rewritten = string.Empty;
                        diagnostic = "HarfBuzz returned an unknown fallback-font slot.";
                        return false;
                    }
                    int planFontIndex = planFontIndices[run.FontIndex];
                    ReadOnlySpan<LottieShapedGlyph> glyphs = run.Glyphs;
                    for (var glyphIndex = 0; glyphIndex < glyphs.Length; glyphIndex++)
                    {
                        LottieShapedGlyph glyph = glyphs[glyphIndex];
                        if (glyph.Cluster < paragraph.Start || glyph.Cluster >= paragraph.ContentEnd)
                            continue;
                        if (!TryGetClusterCodepoint(text, glyph.Cluster, out uint sourceCodepoint))
                        {
                            rewritten = string.Empty;
                            diagnostic =
                                $"HarfBuzz returned invalid UTF-16 cluster {glyph.Cluster}.";
                            return false;
                        }

                        float normalization = (float)NormalizedFontSize / pixelSize;
                        if (!TryValidateFiniteShapedMetrics(
                                glyph.XAdvance,
                                glyph.XOffset,
                                glyph.YOffset,
                                normalization,
                                out diagnostic))
                        {
                            rewritten = string.Empty;
                            return false;
                        }
                        var key = new RuntimeGlyphKey(
                            planFontIndex,
                            glyph.GlyphId,
                            pixelSize,
                            glyph.XAdvance * normalization,
                            glyph.XOffset * normalization,
                            glyph.YOffset * normalization,
                            sourceCodepoint == 0x20u);
                        if (!tokens.TryGetValue(key, out string token))
                        {
                            if (sourceCodepoint == 0x20u &&
                                tokenKeys.TryGetValue(" ", out RuntimeGlyphKey existingSpace) &&
                                !existingSpace.Equals(key))
                            {
                                rewritten = string.Empty;
                                diagnostic =
                                    "The layer shapes literal spaces with incompatible font or " +
                                    "metric instances. ThorVG character/word selectors require one " +
                                    "stable literal-space glyph per synthetic layer.";
                                return false;
                            }
                            token = SelectToken(
                                sourceCodepoint,
                                tokenKeys,
                                ref nextToken);
                            if (token == null)
                            {
                                rewritten = string.Empty;
                                diagnostic =
                                    "The shaped text exceeds the Unicode private-use token space.";
                                return false;
                            }
                            if (!TryAppendGlyph(
                                    glyphJson,
                                    fonts[planFontIndex],
                                    plan.Fonts[planFontIndex].Id,
                                    glyph,
                                    pixelSize,
                                    token,
                                    syntheticFamily,
                                    out diagnostic))
                            {
                                rewritten = string.Empty;
                                return false;
                            }
                            tokens.Add(key, token);
                            tokenKeys.Add(token, key);
                        }
                        output.Append(token);
                    }
                }
                if (paragraph.SeparatorEnd > paragraph.ContentEnd)
                    output.Append('\r');
            }
            rewritten = output.ToString();
            return true;
        }

        private static bool TryValidateFiniteShapedMetrics(
            float xAdvance,
            float xOffset,
            float yOffset,
            float scale,
            out string diagnostic)
        {
            if (!IsFinite(xAdvance) || !IsFinite(xOffset) || !IsFinite(yOffset) ||
                !IsFinite(scale) || !IsFinite(xAdvance * scale) ||
                !IsFinite(xOffset * scale) || !IsFinite(yOffset * scale))
            {
                diagnostic = "HarfBuzz produced a non-finite glyph advance or offset.";
                return false;
            }
            diagnostic = string.Empty;
            return true;
        }

        private static string SelectToken(
            uint sourceCodepoint,
            Dictionary<string, RuntimeGlyphKey> used,
            ref uint nextToken)
        {
            if (sourceCodepoint == 0x20u)
                return " ";

            while (nextToken <= LastSupplementaryPrivateUse)
            {
                if (nextToken > LastBmpPrivateUse && nextToken < FirstSupplementaryPrivateUse)
                    nextToken = FirstSupplementaryPrivateUse;
                string candidate = char.ConvertFromUtf32(checked((int)nextToken++));
                if (!used.ContainsKey(candidate))
                    return candidate;
            }
            return null;
        }

        private static bool TryAppendGlyph(
            StringBuilder json,
            LottieNativeFont font,
            string fontId,
            in LottieShapedGlyph glyph,
            int pixelSize,
            string token,
            string family,
            out string diagnostic)
        {
            if (!font.TryGetOutline(
                    glyph.GlyphId,
                    pixelSize,
                    out LottieGlyphOutlineCommand[] commands,
                    out diagnostic))
            {
                diagnostic = $"Font '{fontId}' glyph {glyph.GlyphId} outline failed: {diagnostic}";
                return false;
            }
            if (!TryReadContours(
                    commands,
                    glyph.XOffset,
                    glyph.YOffset,
                    (float)NormalizedFontSize / pixelSize,
                    out List<Contour> contours,
                    out diagnostic))
            {
                diagnostic = $"Font '{fontId}' glyph {glyph.GlyphId}: {diagnostic}";
                return false;
            }

            if (json.Length != 0)
                json.Append(',');
            json.Append("{\"ch\":");
            AppendJsonString(json, token);
            json.Append(",\"size\":100,\"style\":\"Regular\",\"w\":");
            AppendFinite(json, Math.Abs(glyph.XAdvance * NormalizedFontSize / pixelSize));
            json.Append(",\"fFamily\":");
            AppendJsonString(json, family);
            json.Append(",\"data\":{\"shapes\":[");
            if (contours.Count != 0)
            {
                json.Append("{\"ty\":\"gr\",\"nm\":\"glyph-")
                    .Append(glyph.GlyphId.ToString(CultureInfo.InvariantCulture))
                    .Append("\",\"it\":[");
                for (var index = 0; index < contours.Count; index++)
                {
                    if (index != 0)
                        json.Append(',');
                    AppendContour(json, contours[index]);
                }
                json.Append("]}");
            }
            json.Append("]}}");
            return true;
        }

        private static bool TryReadContours(
            LottieGlyphOutlineCommand[] commands,
            float xOffset,
            float yOffset,
            float scale,
            out List<Contour> contours,
            out string diagnostic)
        {
            contours = new List<Contour>();
            diagnostic = string.Empty;
            Contour contour = null;
            for (var index = 0; index < commands.Length; index++)
            {
                LottieGlyphOutlineCommand command = commands[index];
                switch (command.Verb)
                {
                    case LottieOutlineVerb.MoveTo:
                        AddContour(contours, contour);
                        contour = new Contour(Transform(
                            command.X1,
                            command.Y1,
                            xOffset,
                            yOffset,
                            scale));
                        break;
                    case LottieOutlineVerb.LineTo:
                        if (contour == null)
                            return FailContour("An outline line appears before its move command.", out diagnostic);
                        contour.AddLine(Transform(
                            command.X1,
                            command.Y1,
                            xOffset,
                            yOffset,
                            scale));
                        break;
                    case LottieOutlineVerb.QuadraticTo:
                        if (contour == null)
                            return FailContour("An outline quadratic appears before its move command.", out diagnostic);
                        contour.AddQuadratic(
                            Transform(command.X1, command.Y1, xOffset, yOffset, scale),
                            Transform(command.X2, command.Y2, xOffset, yOffset, scale));
                        break;
                    case LottieOutlineVerb.CubicTo:
                        if (contour == null)
                            return FailContour("An outline cubic appears before its move command.", out diagnostic);
                        contour.AddCubic(
                            Transform(command.X1, command.Y1, xOffset, yOffset, scale),
                            Transform(command.X2, command.Y2, xOffset, yOffset, scale),
                            Transform(command.X3, command.Y3, xOffset, yOffset, scale));
                        break;
                    case LottieOutlineVerb.Close:
                        if (contour == null)
                            return FailContour("An outline close appears before its move command.", out diagnostic);
                        contour.Closed = true;
                        AddContour(contours, contour);
                        contour = null;
                        break;
                    default:
                        return FailContour(
                            $"Unsupported outline verb {(byte)command.Verb}.",
                            out diagnostic);
                }
            }
            AddContour(contours, contour);
            return true;
        }

        private static bool FailContour(string message, out string diagnostic)
        {
            diagnostic = message;
            return false;
        }

        private static void AddContour(List<Contour> contours, Contour contour)
        {
            if (contour != null && contour.Vertices.Count >= 2)
                contours.Add(contour);
        }

        private static Vector2 Transform(
            float x,
            float y,
            float xOffset,
            float yOffset,
            float scale)
        {
            return new Vector2((x + xOffset) * scale, -(y + yOffset) * scale);
        }

        private static void AppendContour(StringBuilder json, Contour contour)
        {
            json.Append("{\"ty\":\"sh\",\"nm\":\"outline\",\"ks\":{\"a\":0,\"k\":{");
            AppendPoints(json, "i", contour.Vertices, 0);
            json.Append(',');
            AppendPoints(json, "o", contour.Vertices, 1);
            json.Append(',');
            AppendPoints(json, "v", contour.Vertices, 2);
            json.Append(",\"c\":").Append(contour.Closed ? "true" : "false").Append("}}}");
        }

        private static void AppendPoints(
            StringBuilder json,
            string name,
            List<Vertex> vertices,
            int component)
        {
            json.Append('\"').Append(name).Append("\":[");
            for (var index = 0; index < vertices.Count; index++)
            {
                if (index != 0)
                    json.Append(',');
                Vector2 value = component switch
                {
                    0 => vertices[index].Incoming,
                    1 => vertices[index].Outgoing,
                    _ => vertices[index].Position
                };
                json.Append('[');
                AppendFinite(json, value.x);
                json.Append(',');
                AppendFinite(json, value.y);
                json.Append(']');
            }
            json.Append(']');
        }

        private static void AppendSyntheticFont(StringBuilder json, string id)
        {
            json.Append("{\"fName\":");
            AppendJsonString(json, id);
            json.Append(",\"fFamily\":");
            AppendJsonString(json, id);
            json.Append(",\"fStyle\":\"Regular\",\"ascent\":75,\"origin\":0}");
        }

        private static void AppendEmptyGlyph(StringBuilder json, string family)
        {
            json.Append("{\"ch\":\"\\ue000\",\"size\":100,\"style\":\"Regular\",\"w\":0,")
                .Append("\"fFamily\":");
            AppendJsonString(json, family);
            json.Append(",\"data\":{\"shapes\":[]}}");
        }

        private static bool TryReplaceMarker(
            ref string source,
            string marker,
            string replacement,
            string context,
            out string diagnostic)
        {
            diagnostic = string.Empty;
            if (string.IsNullOrEmpty(marker))
            {
                diagnostic = $"The imported runtime {context} marker is empty.";
                return false;
            }
            string target = JsonString(marker);
            int first = source.IndexOf(target, StringComparison.Ordinal);
            if (first < 0)
            {
                diagnostic = $"The imported runtime {context} marker is missing from its template.";
                return false;
            }
            if (source.IndexOf(target, first + target.Length, StringComparison.Ordinal) >= 0)
            {
                diagnostic = $"The imported runtime {context} marker is ambiguous in its template.";
                return false;
            }

            source = source.Substring(0, first) + replacement +
                     source.Substring(first + target.Length);
            return true;
        }

        private static string JsonString(string value)
        {
            var result = new StringBuilder(value.Length + 2);
            AppendJsonString(result, value);
            return result.ToString();
        }

        private static bool ContainsQuotedMarker(string source, string marker)
        {
            return !string.IsNullOrEmpty(marker) &&
                   source.IndexOf(JsonString(marker), StringComparison.Ordinal) >= 0;
        }

        private static void AppendJsonString(StringBuilder json, string value)
        {
            json.Append('"');
            for (var index = 0; index < value.Length; index++)
            {
                char character = value[index];
                switch (character)
                {
                    case '"': json.Append("\\\""); break;
                    case '\\': json.Append("\\\\"); break;
                    case '\b': json.Append("\\b"); break;
                    case '\f': json.Append("\\f"); break;
                    case '\n': json.Append("\\n"); break;
                    case '\r': json.Append("\\r"); break;
                    case '\t': json.Append("\\t"); break;
                    default:
                        if (character < ' ')
                            json.Append("\\u").Append(((int)character).ToString("x4"));
                        else
                            json.Append(character);
                        break;
                }
            }
            json.Append('"');
        }

        private static void AppendFinite(StringBuilder json, float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                throw new InvalidOperationException("FreeType produced a non-finite glyph coordinate.");
            json.Append(value.ToString("R", CultureInfo.InvariantCulture));
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static bool TryGetClusterCodepoint(
            string text,
            int cluster,
            out uint codepoint)
        {
            codepoint = 0u;
            if (cluster < 0 || cluster >= text.Length ||
                cluster > 0 && char.IsLowSurrogate(text[cluster]))
            {
                return false;
            }
            char first = text[cluster];
            if (!char.IsSurrogate(first))
            {
                codepoint = first;
                return true;
            }
            if (!char.IsHighSurrogate(first) || cluster + 1 >= text.Length ||
                !char.IsLowSurrogate(text[cluster + 1]))
            {
                return false;
            }
            codepoint = (uint)char.ConvertToUtf32(first, text[cluster + 1]);
            return true;
        }

        private static List<Paragraph> FindParagraphs(string text)
        {
            var result = new List<Paragraph>();
            var start = 0;
            for (var index = 0; index < text.Length; index++)
            {
                char value = text[index];
                if (value != '\r' && value != '\n' && value != '\u0003')
                    continue;
                int separatorEnd = index + 1;
                if (value == '\r' && separatorEnd < text.Length && text[separatorEnd] == '\n')
                    separatorEnd++;
                result.Add(new Paragraph(start, index, separatorEnd));
                start = separatorEnd;
                index = separatorEnd - 1;
            }
            result.Add(new Paragraph(start, text.Length, text.Length));
            return result;
        }

        private static void DisposeFonts(LottieNativeFont[] ownedFonts)
        {
            if (ownedFonts == null)
                return;
            for (var index = 0; index < ownedFonts.Length; index++)
                ownedFonts[index]?.Dispose();
        }

        private readonly struct Paragraph
        {
            internal int Start { get; }
            internal int ContentEnd { get; }
            internal int SeparatorEnd { get; }

            internal Paragraph(int start, int contentEnd, int separatorEnd)
            {
                Start = start;
                ContentEnd = contentEnd;
                SeparatorEnd = separatorEnd;
            }
        }

        private readonly struct RuntimeGlyphKey : IEquatable<RuntimeGlyphKey>
        {
            private readonly int fontIndex;
            private readonly uint glyphId;
            private readonly int pixelSize;
            private readonly float advance;
            private readonly float xOffset;
            private readonly float yOffset;
            private readonly bool selectorSpace;

            internal RuntimeGlyphKey(
                int fontIndex,
                uint glyphId,
                int pixelSize,
                float advance,
                float xOffset,
                float yOffset,
                bool selectorSpace)
            {
                this.fontIndex = fontIndex;
                this.glyphId = glyphId;
                this.pixelSize = pixelSize;
                this.advance = advance;
                this.xOffset = xOffset;
                this.yOffset = yOffset;
                this.selectorSpace = selectorSpace;
            }

            public bool Equals(RuntimeGlyphKey other)
            {
                return fontIndex == other.fontIndex && glyphId == other.glyphId &&
                       pixelSize == other.pixelSize && advance.Equals(other.advance) &&
                       xOffset.Equals(other.xOffset) && yOffset.Equals(other.yOffset) &&
                       selectorSpace == other.selectorSpace;
            }

            public override bool Equals(object obj)
            {
                return obj is RuntimeGlyphKey other && Equals(other);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    int hash = fontIndex;
                    hash = hash * 397 ^ (int)glyphId;
                    hash = hash * 397 ^ pixelSize;
                    hash = hash * 397 ^ advance.GetHashCode();
                    hash = hash * 397 ^ xOffset.GetHashCode();
                    hash = hash * 397 ^ yOffset.GetHashCode();
                    hash = hash * 397 ^ selectorSpace.GetHashCode();
                    return hash;
                }
            }
        }

        private sealed class Contour
        {
            internal List<Vertex> Vertices { get; } = new List<Vertex>();
            internal bool Closed { get; set; }

            internal Contour(Vector2 start)
            {
                Vertices.Add(new Vertex(start));
            }

            internal void AddLine(Vector2 end)
            {
                Vertices.Add(new Vertex(end));
            }

            internal void AddQuadratic(Vector2 control, Vector2 end)
            {
                Vertex previous = Vertices[Vertices.Count - 1];
                previous.Outgoing = (control - previous.Position) * (2f / 3f);
                Vertices[Vertices.Count - 1] = previous;
                var next = new Vertex(end)
                {
                    Incoming = (control - end) * (2f / 3f)
                };
                Vertices.Add(next);
            }

            internal void AddCubic(Vector2 first, Vector2 second, Vector2 end)
            {
                Vertex previous = Vertices[Vertices.Count - 1];
                previous.Outgoing = first - previous.Position;
                Vertices[Vertices.Count - 1] = previous;
                var next = new Vertex(end)
                {
                    Incoming = second - end
                };
                Vertices.Add(next);
            }
        }

        private struct Vertex
        {
            internal Vector2 Position;
            internal Vector2 Incoming;
            internal Vector2 Outgoing;

            internal Vertex(Vector2 position)
            {
                Position = position;
                Incoming = Vector2.zero;
                Outgoing = Vector2.zero;
            }
        }
    }
}
