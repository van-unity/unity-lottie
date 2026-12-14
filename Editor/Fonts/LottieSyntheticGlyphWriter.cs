using System;
using System.Collections.Generic;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static BabyCheese.Lottie.Editor.LottieTextPlanBaker;

namespace BabyCheese.Lottie.Editor
{
    /// <summary>
    /// Adapts HarfBuzz output to ThorVG's local Lottie-glyph input. ThorVG 1.0.7 does not
    /// perform GSUB/GPOS or bidi on its SFNT text path, so static parity depends on this rewrite.
    /// </summary>
    internal static class LottieSyntheticGlyphWriter
    {
        private const int NormalizedFontSize = 100;
        private const uint FirstPrivateUse = 0xE000u;
        private const uint LastBmpPrivateUse = 0xF8FFu;
        private const uint FirstSupplementaryPrivateUse = 0xF0000u;
        private const uint LastSupplementaryPrivateUse = 0x10FFFDu;

        internal static bool TryRewrite(
            LayerSource layer,
            IReadOnlyList<BakedDocument> documents,
            ReadOnlySpan<LottieTextAnimatorPlan> animators,
            JArray fontList,
            JArray globalCharacters,
            out string diagnostic)
        {
            diagnostic = string.Empty;
            if (documents == null || documents.Count == 0)
            {
                diagnostic = "The layer has no parsed text documents.";
                return false;
            }

            string syntheticId =
                $"__bc_shaped_{layer.CompositionSlot}_{layer.SourceArraySlot}";
            string syntheticFamily = syntheticId;
            var tokens = new Dictionary<GlyphKey, string>();
            var tokenKeys = new Dictionary<string, GlyphKey>(StringComparer.Ordinal);
            var pendingGlyphs = new List<JObject>();
            var rewrittenText = new string[documents.Count];
            uint nextToken = FirstPrivateUse;
            for (var documentIndex = 0; documentIndex < documents.Count; documentIndex++)
            {
                BakedDocument document = documents[documentIndex];
                if (document.Runs == null ||
                    document.Runs.Length == 0 && document.Source.Text.Length != 0)
                {
                    diagnostic =
                        $"Document frame {document.Source.Frame} has no shaped glyph runs.";
                    return false;
                }
                var selectorRuns = new LottieShapedRun[document.Runs.Length];
                for (var runIndex = 0; runIndex < document.Runs.Length; runIndex++)
                    selectorRuns[runIndex] = document.Runs[runIndex].Run;
                if (!LottieTextLayout.TryValidateSyntheticSelectorSemantics(
                        document.Source.Text,
                        selectorRuns,
                        animators,
                        out diagnostic))
                {
                    diagnostic =
                        $"Document frame {document.Source.Frame}: {diagnostic}";
                    return false;
                }
                if (!TryBuildDocumentText(
                        document,
                        syntheticFamily,
                        tokens,
                        tokenKeys,
                        pendingGlyphs,
                        ref nextToken,
                        out rewrittenText[documentIndex],
                        out diagnostic))
                {
                    return false;
                }
            }

            fontList.Add(new JObject
            {
                ["fName"] = syntheticId,
                ["fFamily"] = syntheticFamily,
                ["fStyle"] = "Regular",
                ["ascent"] = 75f,
                ["origin"] = 0
            });
            for (var index = 0; index < pendingGlyphs.Count; index++)
                globalCharacters.Add(pendingGlyphs[index]);
            for (var index = 0; index < documents.Count; index++)
            {
                JObject json = documents[index].Source.Json;
                json["f"] = syntheticId;
                json["t"] = rewrittenText[index];
                json["ca"] = 0;
            }
            return true;
        }

        private static bool TryBuildDocumentText(
            in BakedDocument document,
            string family,
            Dictionary<GlyphKey, string> tokens,
            Dictionary<string, GlyphKey> tokenKeys,
            List<JObject> pendingGlyphs,
            ref uint nextToken,
            out string text,
            out string diagnostic)
        {
            diagnostic = string.Empty;
            var output = new StringBuilder();
            List<Paragraph> paragraphs = FindParagraphs(document.Source.Text);
            for (var paragraphIndex = 0; paragraphIndex < paragraphs.Count; paragraphIndex++)
            {
                Paragraph paragraph = paragraphs[paragraphIndex];
                for (var runIndex = 0; runIndex < document.Runs.Length; runIndex++)
                {
                    ShapedRun shaped = document.Runs[runIndex];
                    int runStart = shaped.Run.TextOffset;
                    int runEnd = checked(runStart + shaped.Run.TextLength);
                    if (runEnd <= paragraph.Start || runStart >= paragraph.SeparatorEnd)
                        continue;
                    ReadOnlySpan<LottieShapedGlyph> glyphs = shaped.Run.Glyphs;
                    for (var glyphIndex = 0; glyphIndex < glyphs.Length; glyphIndex++)
                    {
                        LottieShapedGlyph glyph = glyphs[glyphIndex];
                        if (glyph.Cluster < paragraph.Start || glyph.Cluster >= paragraph.ContentEnd)
                            continue;
                        if (!TryGetClusterCodepoint(
                                document.Source.Text,
                                glyph.Cluster,
                                out uint codepoint))
                        {
                            diagnostic =
                                $"HarfBuzz returned invalid UTF-16 cluster {glyph.Cluster}.";
                            text = string.Empty;
                            return false;
                        }
                        int pixelSize = Mathf.Clamp(
                            Mathf.RoundToInt(document.Source.FontSize),
                            1,
                            16384);
                        float normalization = (float)NormalizedFontSize / pixelSize;
                        var key = new GlyphKey(
                            shaped.Font,
                            glyph.GlyphId,
                            pixelSize,
                            glyph.XAdvance * normalization,
                            glyph.XOffset * normalization,
                            glyph.YOffset * normalization,
                            codepoint == 0x20u);
                        if (!tokens.TryGetValue(key, out string token))
                        {
                            if (codepoint == 0x20u &&
                                tokenKeys.TryGetValue(" ", out GlyphKey existingSpace) &&
                                !existingSpace.Equals(key))
                            {
                                diagnostic =
                                    "The layer shapes literal spaces with incompatible font or " +
                                    "metric instances. ThorVG character/word selectors require one " +
                                    "stable literal-space glyph per synthetic layer.";
                                text = string.Empty;
                                return false;
                            }
                            token = SelectToken(codepoint, tokenKeys, ref nextToken);
                            if (token == null)
                            {
                                diagnostic =
                                    "The layer exceeds the Unicode private-use token space for " +
                                    "unique shaped glyph instances.";
                                text = string.Empty;
                                return false;
                            }
                            if (!TryBuildGlyph(
                                    shaped.Font,
                                    glyph,
                                    pixelSize,
                                    token,
                                    family,
                                    out JObject glyphJson,
                                    out diagnostic))
                            {
                                text = string.Empty;
                                return false;
                            }
                            tokens.Add(key, token);
                            tokenKeys.Add(token, key);
                            pendingGlyphs.Add(glyphJson);
                        }
                        output.Append(token);
                    }
                }
                if (paragraph.SeparatorEnd > paragraph.ContentEnd)
                    output.Append('\r');
            }
            text = output.ToString();
            return true;
        }

        private static string SelectToken(
            uint sourceCodepoint,
            Dictionary<string, GlyphKey> used,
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

        private static bool TryBuildGlyph(
            ResolvedFont font,
            in LottieShapedGlyph glyph,
            int pixelSize,
            string token,
            string family,
            out JObject json,
            out string diagnostic)
        {
            json = null;
            float normalization = (float)NormalizedFontSize / pixelSize;
            if (!TryValidateFiniteShapedMetrics(
                    glyph.XAdvance,
                    glyph.XOffset,
                    glyph.YOffset,
                    normalization,
                    out diagnostic))
            {
                diagnostic = $"Font '{font.Id}' glyph {glyph.GlyphId}: {diagnostic}";
                return false;
            }
            if (!font.Native.TryGetOutline(
                    glyph.GlyphId,
                    pixelSize,
                    out LottieGlyphOutlineCommand[] commands,
                    out diagnostic))
            {
                diagnostic =
                    $"Font '{font.Id}' glyph {glyph.GlyphId} outline failed: {diagnostic}";
                return false;
            }
            if (!TryBuildPaths(
                    commands,
                    glyph.XOffset,
                    glyph.YOffset,
                    normalization,
                    out JArray paths,
                    out diagnostic))
            {
                diagnostic = $"Font '{font.Id}' glyph {glyph.GlyphId}: {diagnostic}";
                return false;
            }
            var shapes = new JArray();
            if (paths.Count != 0)
            {
                shapes.Add(new JObject
                {
                    ["ty"] = "gr",
                    ["nm"] = $"glyph-{glyph.GlyphId}",
                    ["it"] = paths
                });
            }
            json = new JObject
            {
                ["ch"] = token,
                ["size"] = NormalizedFontSize,
                ["style"] = "Regular",
                ["w"] = Math.Abs(glyph.XAdvance * normalization),
                ["fFamily"] = family,
                ["data"] = new JObject
                {
                    ["shapes"] = shapes
                }
            };
            return true;
        }

        internal static bool TryValidateFiniteShapedMetrics(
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

        private static bool TryBuildPaths(
            LottieGlyphOutlineCommand[] commands,
            float xOffset,
            float yOffset,
            float scale,
            out JArray paths,
            out string diagnostic)
        {
            paths = new JArray();
            diagnostic = string.Empty;
            try
            {
                Contour contour = null;
                for (var index = 0; index < commands.Length; index++)
                {
                    LottieGlyphOutlineCommand command = commands[index];
                    switch (command.Verb)
                    {
                        case LottieOutlineVerb.MoveTo:
                            if (contour != null && contour.Vertices.Count != 0)
                                AddContour(paths, contour);
                            contour = new Contour(Transform(
                                command.X1,
                                command.Y1,
                                xOffset,
                                yOffset,
                                scale));
                            break;
                        case LottieOutlineVerb.LineTo:
                            if (contour == null)
                            {
                                diagnostic = "An outline line appears before its move command.";
                                paths = new JArray();
                                return false;
                            }
                            contour.AddLine(Transform(
                                command.X1,
                                command.Y1,
                                xOffset,
                                yOffset,
                                scale));
                            break;
                        case LottieOutlineVerb.QuadraticTo:
                            if (contour == null)
                            {
                                diagnostic = "An outline quadratic curve appears before its move command.";
                                paths = new JArray();
                                return false;
                            }
                            contour.AddQuadratic(
                                Transform(command.X1, command.Y1, xOffset, yOffset, scale),
                                Transform(command.X2, command.Y2, xOffset, yOffset, scale));
                            break;
                        case LottieOutlineVerb.CubicTo:
                            if (contour == null)
                            {
                                diagnostic = "An outline cubic curve appears before its move command.";
                                paths = new JArray();
                                return false;
                            }
                            contour.AddCubic(
                                Transform(command.X1, command.Y1, xOffset, yOffset, scale),
                                Transform(command.X2, command.Y2, xOffset, yOffset, scale),
                                Transform(command.X3, command.Y3, xOffset, yOffset, scale));
                            break;
                        case LottieOutlineVerb.Close:
                            if (contour == null)
                            {
                                diagnostic = "An outline close appears before its move command.";
                                paths = new JArray();
                                return false;
                            }
                            contour.Closed = true;
                            AddContour(paths, contour);
                            contour = null;
                            break;
                        default:
                            diagnostic = $"Unsupported outline verb {(byte)command.Verb}.";
                            paths = new JArray();
                            return false;
                    }
                }
                if (contour != null && contour.Vertices.Count != 0)
                    AddContour(paths, contour);
                return true;
            }
            catch (InvalidOperationException exception)
            {
                paths = new JArray();
                diagnostic = exception.Message;
                return false;
            }
        }

        private static Vector2 Transform(
            float x,
            float y,
            float xOffset,
            float yOffset,
            float scale)
        {
            if (!TryTransformFiniteOutlineCoordinate(
                    x,
                    y,
                    xOffset,
                    yOffset,
                    scale,
                    out Vector2 transformed,
                    out string diagnostic))
                throw new InvalidOperationException(diagnostic);
            return transformed;
        }

        internal static bool TryTransformFiniteOutlineCoordinate(
            float x,
            float y,
            float xOffset,
            float yOffset,
            float scale,
            out Vector2 transformed,
            out string diagnostic)
        {
            transformed = new Vector2(
                (x + xOffset) * scale,
                -(y + yOffset) * scale);
            if (!IsFinite(x) || !IsFinite(y) || !IsFinite(xOffset) ||
                !IsFinite(yOffset) || !IsFinite(scale) ||
                !IsFinite(transformed.x) || !IsFinite(transformed.y))
            {
                transformed = Vector2.zero;
                diagnostic = "FreeType produced a non-finite glyph coordinate.";
                return false;
            }
            diagnostic = string.Empty;
            return true;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static void AddContour(JArray paths, Contour contour)
        {
            if (contour.Vertices.Count < 2)
                return;
            var vertices = new JArray();
            var incoming = new JArray();
            var outgoing = new JArray();
            for (var index = 0; index < contour.Vertices.Count; index++)
            {
                Vertex vertex = contour.Vertices[index];
                vertices.Add(Point(vertex.Position));
                incoming.Add(Point(vertex.Incoming));
                outgoing.Add(Point(vertex.Outgoing));
            }
            paths.Add(new JObject
            {
                ["ty"] = "sh",
                ["nm"] = "outline",
                ["ks"] = new JObject
                {
                    ["a"] = 0,
                    ["k"] = new JObject
                    {
                        ["i"] = incoming,
                        ["o"] = outgoing,
                        ["v"] = vertices,
                        ["c"] = contour.Closed
                    }
                }
            });
        }

        private static JArray Point(Vector2 point)
        {
            return new JArray(point.x, point.y);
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

        private readonly struct GlyphKey : IEquatable<GlyphKey>
        {
            private readonly ResolvedFont font;
            private readonly uint glyphId;
            private readonly int pixelSize;
            private readonly float advance;
            private readonly float xOffset;
            private readonly float yOffset;
            private readonly bool selectorSpace;

            internal GlyphKey(
                ResolvedFont font,
                uint glyphId,
                int pixelSize,
                float advance,
                float xOffset,
                float yOffset,
                bool selectorSpace)
            {
                this.font = font;
                this.glyphId = glyphId;
                this.pixelSize = pixelSize;
                this.advance = advance;
                this.xOffset = xOffset;
                this.yOffset = yOffset;
                this.selectorSpace = selectorSpace;
            }

            public bool Equals(GlyphKey other)
            {
                return ReferenceEquals(font, other.font) &&
                       glyphId == other.glyphId &&
                       pixelSize == other.pixelSize &&
                       advance.Equals(other.advance) &&
                       xOffset.Equals(other.xOffset) &&
                       yOffset.Equals(other.yOffset) &&
                       selectorSpace == other.selectorSpace;
            }

            public override bool Equals(object obj)
            {
                return obj is GlyphKey other && Equals(other);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    int hash = font == null ? 0 : font.GetHashCode();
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
