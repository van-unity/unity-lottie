using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BabyCheese.Lottie.Editor
{
    internal static class LottieNativeJsonResourceResolver
    {
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        internal static byte[] Resolve(
            string animationId,
            byte[] animationJsonUtf8,
            LottieContainerContent content)
        {
            return Resolve(
                animationId,
                animationJsonUtf8,
                content,
                out _);
        }

        internal static byte[] Resolve(
            string animationId,
            byte[] animationJsonUtf8,
            LottieContainerContent content,
            out string[] referencedImagePaths)
        {
            if (string.IsNullOrWhiteSpace(animationId))
                throw new ArgumentException("Animation id must be non-empty.", nameof(animationId));
            if (animationJsonUtf8 == null)
                throw new ArgumentNullException(nameof(animationJsonUtf8));
            if (content == null)
                throw new ArgumentNullException(nameof(content));

            JObject root = ParseAnimation(animationId, animationJsonUtf8);
            var referencedPaths = new HashSet<string>(StringComparer.Ordinal);
            NormalizeAssetArrays(root, animationId, content.Images, referencedPaths);

            referencedImagePaths = new string[referencedPaths.Count];
            referencedPaths.CopyTo(referencedImagePaths);
            Array.Sort(referencedImagePaths, StringComparer.Ordinal);
            return SerializeCanonical(root);
        }

        private static JObject ParseAnimation(string animationId, byte[] jsonUtf8)
        {
            if (jsonUtf8.Length == 0)
                throw At(animationId, "$", "animation JSON is empty.");

            string json;
            try
            {
                json = StrictUtf8.GetString(jsonUtf8);
            }
            catch (DecoderFallbackException exception)
            {
                throw At(animationId, "$", "animation JSON is not valid UTF-8.", exception);
            }

            try
            {
                using (var textReader = new StringReader(json))
                using (var jsonReader = new JsonTextReader(textReader)
                {
                    Culture = CultureInfo.InvariantCulture,
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal
                })
                {
                    JToken token = JToken.ReadFrom(
                        jsonReader,
                        new JsonLoadSettings
                        {
                            CommentHandling = CommentHandling.Ignore,
                            DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error,
                            LineInfoHandling = LineInfoHandling.Ignore
                        });
                    if (jsonReader.Read())
                        throw At(animationId, "$", "animation JSON contains multiple root values.");
                    if (!(token is JObject root))
                        throw At(animationId, "$", "animation JSON root must be an object.");
                    return root;
                }
            }
            catch (JsonReaderException exception)
            {
                string path = JsonPath(exception.Path);
                throw At(
                    animationId,
                    path,
                    $"animation JSON is malformed: {exception.Message}",
                    exception);
            }
        }

        private static void NormalizeAssetArrays(
            JToken token,
            string animationId,
            IReadOnlyList<LottieContainerResource> images,
            HashSet<string> referencedPaths)
        {
            if (token is JObject objectToken)
            {
                foreach (JProperty property in objectToken.Properties())
                {
                    if (property.Name == "assets")
                    {
                        if (!(property.Value is JArray assets))
                        {
                            throw At(
                                animationId,
                                JsonPath(property.Value),
                                "property 'assets' must be an array when present.");
                        }
                        NormalizeAssets(assets, animationId, images, referencedPaths);
                    }

                    NormalizeAssetArrays(
                        property.Value,
                        animationId,
                        images,
                        referencedPaths);
                }
                return;
            }

            if (token is JArray arrayToken)
            {
                for (var index = 0; index < arrayToken.Count; index++)
                {
                    NormalizeAssetArrays(
                        arrayToken[index],
                        animationId,
                        images,
                        referencedPaths);
                }
            }
        }

        private static void NormalizeAssets(
            JArray assets,
            string animationId,
            IReadOnlyList<LottieContainerResource> images,
            HashSet<string> referencedPaths)
        {
            for (var index = 0; index < assets.Count; index++)
            {
                if (!(assets[index] is JObject asset))
                {
                    throw At(
                        animationId,
                        JsonPath(assets[index]),
                        "animation asset must be an object.");
                }

                JToken pathToken = asset["p"];
                if (pathToken == null)
                    continue;
                if (pathToken.Type != JTokenType.String ||
                    string.IsNullOrWhiteSpace(pathToken.Value<string>()))
                {
                    throw At(
                        animationId,
                        JsonPath(pathToken),
                        "image property 'p' must be a non-empty string.");
                }

                string file = pathToken.Value<string>();
                JToken locationToken = asset["u"];
                if (locationToken != null &&
                    locationToken.Type != JTokenType.Null &&
                    locationToken.Type != JTokenType.String)
                {
                    throw At(
                        animationId,
                        JsonPath(locationToken),
                        "image property 'u' must be a string when present.");
                }

                string location = locationToken?.Value<string>();
                if (IsEmbedded(asset, file) ||
                    IsExternalLocation(file) ||
                    IsExternalLocation(location))
                {
                    continue;
                }

                string jsonPath = JsonPath(pathToken);
                LottieContainerResource image = ResolveImage(
                    animationId,
                    jsonPath,
                    location,
                    file,
                    images);
                string mimeType = InferMimeType(animationId, jsonPath, image);
                string dataUri = "data:" + mimeType + ";base64," +
                                 Convert.ToBase64String(image.Bytes);

                asset["p"] = dataUri;
                asset["u"] = string.Empty;
                asset["e"] = 1;
                referencedPaths.Add(image.Path);
            }
        }

        private static LottieContainerResource ResolveImage(
            string animationId,
            string jsonPath,
            string location,
            string file,
            IReadOnlyList<LottieContainerResource> images)
        {
            string combined;
            if (string.IsNullOrEmpty(location))
            {
                combined = file;
            }
            else if (location.EndsWith("/", StringComparison.Ordinal))
            {
                combined = location + file;
            }
            else
            {
                combined = location + "/" + file;
            }

            if (!TryCanonicalizeLocalPath(combined, out string canonicalPath) ||
                combined.EndsWith("/", StringComparison.Ordinal))
            {
                throw At(
                    animationId,
                    jsonPath,
                    $"archive-local image reference '{combined}' uses an unsafe path.");
            }

            string relativePath = canonicalPath;
            if (relativePath.StartsWith("images/", StringComparison.Ordinal))
                relativePath = relativePath.Substring("images/".Length);
            else if (relativePath.StartsWith("i/", StringComparison.Ordinal))
                relativePath = relativePath.Substring("i/".Length);
            if (relativePath.Length == 0)
            {
                throw At(
                    animationId,
                    jsonPath,
                    $"archive-local image reference '{combined}' does not identify a file.");
            }

            var candidatePaths = new HashSet<string>(StringComparer.Ordinal)
            {
                canonicalPath,
                "images/" + relativePath,
                "i/" + relativePath
            };
            var matches = new List<LottieContainerResource>();
            for (var index = 0; index < images.Count; index++)
            {
                LottieContainerResource image = images[index];
                if (candidatePaths.Contains(image.Path) && AppliesToAnimation(image, animationId))
                    matches.Add(image);
            }
            matches.Sort(CompareResources);

            if (matches.Count == 0)
            {
                string[] triedPaths = new string[candidatePaths.Count];
                candidatePaths.CopyTo(triedPaths);
                Array.Sort(triedPaths, StringComparer.Ordinal);
                throw At(
                    animationId,
                    jsonPath,
                    $"archive-local image reference '{combined}' did not match a retained image " +
                    $"resource; tried '{string.Join("', '", triedPaths)}'.");
            }
            if (matches.Count > 1)
            {
                var descriptions = new string[matches.Count];
                for (var index = 0; index < matches.Count; index++)
                    descriptions[index] = $"{matches[index].Path} (id {matches[index].Id})";
                throw At(
                    animationId,
                    jsonPath,
                    $"archive-local image reference '{combined}' is ambiguous between " +
                    $"'{string.Join("', '", descriptions)}'.");
            }
            if (matches[0].Bytes == null || matches[0].Bytes.Length == 0)
            {
                throw At(
                    animationId,
                    jsonPath,
                    $"image resource '{matches[0].Path}' is empty.");
            }

            return matches[0];
        }

        private static bool AppliesToAnimation(
            LottieContainerResource resource,
            string animationId)
        {
            if (resource.AnimationIds.Count == 0)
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

        private static int CompareResources(
            LottieContainerResource left,
            LottieContainerResource right)
        {
            int pathComparison = string.Compare(left.Path, right.Path, StringComparison.Ordinal);
            return pathComparison != 0
                ? pathComparison
                : string.Compare(left.Id, right.Id, StringComparison.Ordinal);
        }

        private static string InferMimeType(
            string animationId,
            string jsonPath,
            LottieContainerResource resource)
        {
            string signatureMimeType = DetectMimeType(resource.Bytes);
            string extensionMimeType = MimeTypeFromExtension(resource.Path);
            if (signatureMimeType == null)
            {
                throw At(
                    animationId,
                    jsonPath,
                    $"image resource '{resource.Path}' has no supported image signature" +
                    (extensionMimeType == null
                        ? "."
                        : $" for declared MIME type '{extensionMimeType}'."));
            }
            if (extensionMimeType != null && extensionMimeType != signatureMimeType)
            {
                throw At(
                    animationId,
                    jsonPath,
                    $"image resource '{resource.Path}' extension declares '{extensionMimeType}', " +
                    $"but its bytes identify '{signatureMimeType}'.");
            }
            return signatureMimeType;
        }

        private static string DetectMimeType(byte[] bytes)
        {
            if (bytes.Length >= 8 &&
                bytes[0] == 0x89 && bytes[1] == 0x50 &&
                bytes[2] == 0x4e && bytes[3] == 0x47 &&
                bytes[4] == 0x0d && bytes[5] == 0x0a &&
                bytes[6] == 0x1a && bytes[7] == 0x0a)
            {
                return "image/png";
            }
            if (bytes.Length >= 3 &&
                bytes[0] == 0xff && bytes[1] == 0xd8 && bytes[2] == 0xff)
            {
                return "image/jpeg";
            }
            if (HasAscii(bytes, 0, "GIF87a") || HasAscii(bytes, 0, "GIF89a"))
                return "image/gif";
            if (bytes.Length >= 12 &&
                HasAscii(bytes, 0, "RIFF") && HasAscii(bytes, 8, "WEBP"))
            {
                return "image/webp";
            }
            if (bytes.Length >= 2 && bytes[0] == 0x42 && bytes[1] == 0x4d)
                return "image/bmp";
            if (bytes.Length >= 4 &&
                bytes[0] == 0x00 && bytes[1] == 0x00 &&
                bytes[2] == 0x01 && bytes[3] == 0x00)
            {
                return "image/vnd.microsoft.icon";
            }
            if (IsAvif(bytes))
                return "image/avif";
            if (IsSvg(bytes))
                return "image/svg+xml";
            return null;
        }

        private static bool IsAvif(byte[] bytes)
        {
            if (bytes.Length < 12 || !HasAscii(bytes, 4, "ftyp"))
                return false;
            for (var offset = 8; offset + 4 <= bytes.Length; offset += 4)
            {
                if (HasAscii(bytes, offset, "avif") || HasAscii(bytes, offset, "avis"))
                    return true;
            }
            return false;
        }

        private static bool IsSvg(byte[] bytes)
        {
            string text;
            try
            {
                text = StrictUtf8.GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                return false;
            }

            int offset = 0;
            while (offset < text.Length &&
                   (char.IsWhiteSpace(text[offset]) || text[offset] == '\uFEFF'))
            {
                offset++;
            }
            if (StartsWithSvgElement(text, offset))
                return true;
            if (!text.Substring(offset).StartsWith("<?xml", StringComparison.OrdinalIgnoreCase))
                return false;

            int declarationEnd = text.IndexOf("?>", offset, StringComparison.Ordinal);
            if (declarationEnd < 0)
                return false;
            offset = declarationEnd + 2;
            while (offset < text.Length && char.IsWhiteSpace(text[offset]))
                offset++;
            return StartsWithSvgElement(text, offset);
        }

        private static bool StartsWithSvgElement(string text, int offset)
        {
            if (offset + 4 > text.Length ||
                string.Compare(text, offset, "<svg", 0, 4, StringComparison.OrdinalIgnoreCase) != 0)
            {
                return false;
            }
            if (offset + 4 == text.Length)
                return true;
            char next = text[offset + 4];
            return char.IsWhiteSpace(next) || next == '>' || next == '/';
        }

        private static bool HasAscii(byte[] bytes, int offset, string expected)
        {
            if (offset < 0 || offset + expected.Length > bytes.Length)
                return false;
            for (var index = 0; index < expected.Length; index++)
            {
                if (bytes[offset + index] != expected[index])
                    return false;
            }
            return true;
        }

        private static string MimeTypeFromExtension(string path)
        {
            if (string.IsNullOrEmpty(path))
                return null;
            int slash = path.LastIndexOf('/');
            int dot = path.LastIndexOf('.');
            if (dot <= slash)
                return null;

            switch (path.Substring(dot).ToLowerInvariant())
            {
                case ".png":
                case ".apng":
                    return "image/png";
                case ".jpg":
                case ".jpeg":
                case ".jpe":
                    return "image/jpeg";
                case ".gif":
                    return "image/gif";
                case ".webp":
                    return "image/webp";
                case ".bmp":
                    return "image/bmp";
                case ".ico":
                    return "image/vnd.microsoft.icon";
                case ".avif":
                    return "image/avif";
                case ".svg":
                    return "image/svg+xml";
                default:
                    return null;
            }
        }

        private static bool IsEmbedded(JObject asset, string path)
        {
            if (path.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                return true;
            JToken embedded = asset["e"];
            return embedded != null &&
                   (embedded.Type == JTokenType.Integer && embedded.Value<int>() == 1 ||
                    embedded.Type == JTokenType.Boolean && embedded.Value<bool>());
        }

        private static bool IsExternalLocation(string path)
        {
            if (string.IsNullOrEmpty(path))
                return false;
            return path.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ||
                   path.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                   path.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                   path.StartsWith("//", StringComparison.Ordinal);
        }

        private static bool TryCanonicalizeLocalPath(string path, out string canonicalPath)
        {
            canonicalPath = null;
            if (string.IsNullOrEmpty(path) || path[0] == '/' ||
                path.IndexOf('\\') >= 0 || path.IndexOf(':') >= 0 || path.IndexOf('\0') >= 0)
            {
                return false;
            }

            string normalized = path.EndsWith("/", StringComparison.Ordinal)
                ? path.Substring(0, path.Length - 1)
                : path;
            if (normalized.Length == 0)
                return false;

            string[] segments = normalized.Split('/');
            for (var index = 0; index < segments.Length; index++)
            {
                if (segments[index].Length == 0 ||
                    segments[index] == "." ||
                    segments[index] == "..")
                {
                    return false;
                }
            }

            canonicalPath = normalized;
            return true;
        }

        private static byte[] SerializeCanonical(JToken token)
        {
            JToken canonical = Canonicalize(token);
            var builder = new StringBuilder();
            using (var textWriter = new StringWriter(builder, CultureInfo.InvariantCulture))
            using (var jsonWriter = new JsonTextWriter(textWriter)
            {
                CloseOutput = false,
                Culture = CultureInfo.InvariantCulture,
                Formatting = Formatting.None,
                StringEscapeHandling = StringEscapeHandling.EscapeNonAscii
            })
            {
                canonical.WriteTo(jsonWriter);
                jsonWriter.Flush();
            }
            return StrictUtf8.GetBytes(builder.ToString());
        }

        private static JToken Canonicalize(JToken token)
        {
            if (token is JObject objectToken)
            {
                var properties = new List<JProperty>();
                foreach (JProperty property in objectToken.Properties())
                    properties.Add(property);
                properties.Sort((left, right) =>
                    string.Compare(left.Name, right.Name, StringComparison.Ordinal));

                var result = new JObject();
                for (var index = 0; index < properties.Count; index++)
                {
                    result.Add(
                        properties[index].Name,
                        Canonicalize(properties[index].Value));
                }
                return result;
            }

            if (token is JArray arrayToken)
            {
                var result = new JArray();
                for (var index = 0; index < arrayToken.Count; index++)
                    result.Add(Canonicalize(arrayToken[index]));
                return result;
            }

            return token.DeepClone();
        }

        private static string JsonPath(JToken token)
        {
            return token == null ? "$" : JsonPath(token.Path);
        }

        private static string JsonPath(string path)
        {
            if (string.IsNullOrEmpty(path))
                return "$";
            return path[0] == '[' ? "$" + path : "$." + path;
        }

        private static FormatException At(
            string animationId,
            string jsonPath,
            string message,
            Exception innerException = null)
        {
            return new FormatException(
                $"Lottie animation '{animationId}' JSON path '{jsonPath}': {message}",
                innerException);
        }
    }
}
