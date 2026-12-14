using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;

namespace BabyCheese.Lottie.Editor
{
    internal static class LottieNativeJsonResourceResolver
    {
        private const long MaximumProjectResourceBytes = 32L * 1024L * 1024L;
        private const long MaximumProjectResourceAggregateBytes = 64L * 1024L * 1024L;
        // A 64 MiB source can legitimately grow when distinct resources are base64 encoded
        // and an authored asset repeats a resource reference. 192 MiB preserves that case
        // while still bounding hostile JSON strings and escaping expansion.
        private const long MaximumResolvedJsonBytes = 192L * 1024L * 1024L;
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
                out _,
                null);
        }

        internal static byte[] Resolve(
            string animationId,
            byte[] animationJsonUtf8,
            LottieContainerContent content,
            out string[] referencedImagePaths,
            Func<float, string, bool> cancellation = null)
        {
            if (string.IsNullOrWhiteSpace(animationId))
                throw new ArgumentException("Animation id must be non-empty.", nameof(animationId));
            if (animationJsonUtf8 == null)
                throw new ArgumentNullException(nameof(animationJsonUtf8));
            if (content == null)
                throw new ArgumentNullException(nameof(content));

            ThrowIfCancelled(cancellation, 0f, "Parsing animation resources");
            JObject root = ParseAnimation(animationId, animationJsonUtf8);
            ThrowIfCancelled(cancellation, 0.2f, "Resolving archive image resources");
            var referencedPaths = new HashSet<string>(StringComparer.Ordinal);
            var resolvedResources = new Dictionary<string, string>(StringComparer.Ordinal);
            var visitedTokens = 0;
            long resolvedResourceBytes = 0L;
            NormalizeAssetArrays(
                root,
                animationId,
                content.Images,
                referencedPaths,
                cancellation,
                ref visitedTokens,
                0.2f,
                resolvedResources,
                ref resolvedResourceBytes);

            referencedImagePaths = new string[referencedPaths.Count];
            referencedPaths.CopyTo(referencedImagePaths);
            Array.Sort(referencedImagePaths, StringComparer.Ordinal);
            ThrowIfCancelled(cancellation, 0.95f, "Encoding resolved animation resources");
            byte[] resolved = SerializeCanonical(root, animationId);
            ThrowIfCancelled(cancellation, 1f, "Animation resources are resolved");
            return resolved;
        }

        internal static byte[] ResolveProjectImages(
            string animationId,
            byte[] animationJsonUtf8,
            string sourceAssetPath,
            out string[] referencedAssetPaths,
            Func<float, string, bool> cancellation = null,
            Action<string> registerDependency = null)
        {
            if (string.IsNullOrWhiteSpace(animationId))
                throw new ArgumentException("Animation id must be non-empty.", nameof(animationId));
            if (animationJsonUtf8 == null)
                throw new ArgumentNullException(nameof(animationJsonUtf8));
            if (string.IsNullOrWhiteSpace(sourceAssetPath))
                throw new ArgumentException("Source asset path must be non-empty.", nameof(sourceAssetPath));

            string normalizedSourcePath = sourceAssetPath.Replace('\\', '/');
            if (Path.IsPathRooted(normalizedSourcePath) ||
                !normalizedSourcePath.StartsWith("Assets/", StringComparison.Ordinal) &&
                !normalizedSourcePath.StartsWith("Packages/", StringComparison.Ordinal))
            {
                throw new ArgumentException(
                    $"Source asset path '{sourceAssetPath}' is not a Unity project asset path.",
                    nameof(sourceAssetPath));
            }

            ThrowIfCancelled(cancellation, 0f, "Parsing project-local animation resources");
            JObject root = ParseAnimation(animationId, animationJsonUtf8);
            string sourceDirectory = Path.GetDirectoryName(normalizedSourcePath)?.Replace(
                '\\', '/') ?? string.Empty;
            var referencedPaths = new HashSet<string>(StringComparer.Ordinal);
            var retainedImages = new Dictionary<string, LottieContainerResource>(
                StringComparer.Ordinal);
            var resolvedResources = new Dictionary<string, string>(StringComparer.Ordinal);
            var visitedTokens = 0;
            long projectResourceBytes = 0L;
            long resolvedResourceBytes = 0L;
            CollectProjectImages(
                root,
                animationId,
                sourceDirectory,
                retainedImages,
                cancellation,
                ref visitedTokens,
                ref projectResourceBytes,
                registerDependency);
            EmbedProjectFonts(
                root,
                animationId,
                sourceDirectory,
                referencedPaths,
                cancellation,
                ref projectResourceBytes,
                registerDependency);

            var images = new List<LottieContainerResource>(retainedImages.Values);
            images.Sort(CompareResources);
            visitedTokens = 0;
            NormalizeAssetArrays(
                root,
                animationId,
                images,
                referencedPaths,
                cancellation,
                ref visitedTokens,
                0.6f,
                resolvedResources,
                ref resolvedResourceBytes);

            referencedAssetPaths = new string[referencedPaths.Count];
            var referencedIndex = 0;
            foreach (string referencedPath in referencedPaths)
            {
                referencedAssetPaths[referencedIndex++] =
                    sourceDirectory + "/" + referencedPath;
            }
            Array.Sort(referencedAssetPaths, StringComparer.Ordinal);
            ThrowIfCancelled(cancellation, 0.95f, "Encoding project-local resources");
            byte[] resolved = SerializeCanonical(root, animationId);
            ThrowIfCancelled(cancellation, 1f, "Project-local resources are resolved");
            return resolved;
        }

        private static void CollectProjectImages(
            JToken token,
            string animationId,
            string sourceDirectory,
            Dictionary<string, LottieContainerResource> retainedImages,
            Func<float, string, bool> cancellation,
            ref int visitedTokens,
            ref long projectResourceBytes,
            Action<string> registerDependency)
        {
            visitedTokens++;
            if ((visitedTokens & 255) == 0)
                ThrowIfCancelled(cancellation, 0.25f, "Scanning project-local image references");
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
                        for (var assetIndex = 0; assetIndex < assets.Count; assetIndex++)
                        {
                            if (assets[assetIndex] is JObject asset && asset["p"] != null)
                            {
                                RetainProjectImage(
                                    asset,
                                    animationId,
                                    sourceDirectory,
                                    retainedImages,
                                    cancellation,
                                    ref projectResourceBytes,
                                    registerDependency);
                            }
                            CollectProjectImages(
                                assets[assetIndex],
                                animationId,
                                sourceDirectory,
                                retainedImages,
                                cancellation,
                                ref visitedTokens,
                                ref projectResourceBytes,
                                registerDependency);
                        }
                    }
                    else
                    {
                        CollectProjectImages(
                            property.Value,
                            animationId,
                            sourceDirectory,
                            retainedImages,
                            cancellation,
                            ref visitedTokens,
                            ref projectResourceBytes,
                            registerDependency);
                    }
                }
                return;
            }

            if (!(token is JArray arrayToken))
                return;

            for (var index = 0; index < arrayToken.Count; index++)
            {
                CollectProjectImages(
                    arrayToken[index],
                    animationId,
                    sourceDirectory,
                    retainedImages,
                    cancellation,
                    ref visitedTokens,
                    ref projectResourceBytes,
                    registerDependency);
            }
        }

        private static void RetainProjectImage(
            JObject asset,
            string animationId,
            string sourceDirectory,
            Dictionary<string, LottieContainerResource> retainedImages,
            Func<float, string, bool> cancellation,
            ref long projectResourceBytes,
            Action<string> registerDependency)
        {
            JToken pathToken = asset["p"];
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
                return;
            }

            string combined = string.IsNullOrEmpty(location)
                ? file
                : location.EndsWith("/", StringComparison.Ordinal)
                    ? location + file
                    : location + "/" + file;
            if (!TryCanonicalizeLocalPath(combined, out string canonicalPath) ||
                combined.EndsWith("/", StringComparison.Ordinal))
            {
                throw At(
                    animationId,
                    JsonPath(pathToken),
                    $"project-local image reference '{combined}' uses an unsafe path.");
            }
            string requestedProjectPath = sourceDirectory + "/" + canonicalPath;
            registerDependency?.Invoke(requestedProjectPath);
            if (retainedImages.ContainsKey(canonicalPath))
                return;

            string projectPath = ResolveProjectAssetPath(
                requestedProjectPath,
                animationId,
                JsonPath(pathToken),
                "image",
                combined);
            byte[] bytes;
            try
            {
                bytes = ReadProjectResource(
                    projectPath,
                    RemainingProjectResourceBudget(projectResourceBytes),
                    cancellation,
                    "Reading a project-local image resource");
            }
            catch (Exception exception) when (
                exception is FileNotFoundException ||
                exception is DirectoryNotFoundException ||
                exception is IOException ||
                exception is UnauthorizedAccessException ||
                exception is NotSupportedException)
            {
                throw At(
                    animationId,
                    JsonPath(pathToken),
                    $"project-local image reference '{combined}' could not be read from " +
                    $"'{projectPath}': {exception.Message}",
                    exception);
            }
            if (bytes.Length == 0)
            {
                throw At(
                    animationId,
                    JsonPath(pathToken),
                    $"project-local image resource '{projectPath}' is empty.");
            }
            projectResourceBytes += bytes.LongLength;

            retainedImages.Add(
                canonicalPath,
                new LottieContainerResource(
                    canonicalPath,
                    canonicalPath,
                    bytes,
                    new[] { animationId }));
        }

        private static void EmbedProjectFonts(
            JObject root,
            string animationId,
            string sourceDirectory,
            HashSet<string> referencedPaths,
            Func<float, string, bool> cancellation,
            ref long projectResourceBytes,
            Action<string> registerDependency)
        {
            if (root["fonts"]?["list"] is not JArray fonts)
                return;

            for (var index = 0; index < fonts.Count; index++)
            {
                ThrowIfCancelled(
                    cancellation,
                    0.4f + 0.15f * index / Math.Max(1, fonts.Count),
                    "Resolving project-local font resources");
                if (fonts[index] is not JObject font)
                    continue;
                JToken pathToken = font["fPath"];
                if (pathToken == null || pathToken.Type == JTokenType.Null)
                    continue;
                if (pathToken.Type != JTokenType.String)
                {
                    throw At(
                        animationId,
                        JsonPath(pathToken),
                        "font property 'fPath' must be a string when present.");
                }

                string path = pathToken.Value<string>();
                if (string.IsNullOrWhiteSpace(path) || IsExternalLocation(path))
                    continue;
                if (!TryCanonicalizeLocalPath(path, out string canonicalPath) ||
                    path.EndsWith("/", StringComparison.Ordinal))
                {
                    throw At(
                        animationId,
                        JsonPath(pathToken),
                        $"project-local font reference '{path}' uses an unsafe path.");
                }

                string requestedProjectPath = sourceDirectory + "/" + canonicalPath;
                registerDependency?.Invoke(requestedProjectPath);
                string mimeType = FontMimeType(canonicalPath);
                if (mimeType == null)
                {
                    throw At(
                        animationId,
                        JsonPath(pathToken),
                        $"project-local font reference '{path}' must use .ttf, .otf, .ttc, .otc, .woff, or .woff2.");
                }
                string projectPath = ResolveProjectAssetPath(
                    requestedProjectPath,
                    animationId,
                    JsonPath(pathToken),
                    "font",
                    path);
                byte[] bytes;
                try
                {
                    bytes = ReadProjectFontResource(
                        projectPath,
                        Path.GetExtension(canonicalPath).ToLowerInvariant(),
                        RemainingProjectResourceBudget(projectResourceBytes),
                        cancellation,
                        "Reading a project-local font resource");
                }
                catch (Exception exception) when (
                    exception is FileNotFoundException ||
                    exception is DirectoryNotFoundException ||
                    exception is IOException ||
                    exception is UnauthorizedAccessException ||
                    exception is NotSupportedException)
                {
                    throw At(
                        animationId,
                        JsonPath(pathToken),
                        $"project-local font reference '{path}' could not be read from " +
                        $"'{projectPath}': {exception.Message}",
                        exception);
                }
                if (bytes.Length == 0)
                {
                    throw At(
                        animationId,
                        JsonPath(pathToken),
                        $"project-local font resource '{projectPath}' is empty.");
                }
                projectResourceBytes += bytes.LongLength;

                font["fPath"] = "data:" + mimeType + ";base64," +
                                Convert.ToBase64String(bytes);
                referencedPaths.Add(canonicalPath);
            }
        }

        private static string FontMimeType(string path)
        {
            string extension = Path.GetExtension(path)?.ToLowerInvariant();
            return extension switch
            {
                ".ttf" => "font/ttf",
                ".otf" => "font/otf",
                ".ttc" or ".otc" => "font/collection",
                ".woff" => "font/woff",
                ".woff2" => "font/woff2",
                _ => null
            };
        }

        private static string ResolveProjectAssetPath(
            string requestedPath,
            string animationId,
            string jsonPath,
            string resourceKind,
            string authoredPath)
        {
            string guid = AssetDatabase.AssetPathToGUID(requestedPath);
            if (string.IsNullOrEmpty(guid))
            {
                throw At(
                    animationId,
                    jsonPath,
                    $"project-local {resourceKind} reference '{authoredPath}' did not resolve " +
                    $"to a Unity asset at requested path '{requestedPath}'.");
            }

            string canonicalPath = AssetDatabase.GUIDToAssetPath(guid)?.Replace('\\', '/');
            if (string.IsNullOrEmpty(canonicalPath))
            {
                throw At(
                    animationId,
                    jsonPath,
                    $"project-local {resourceKind} reference '{authoredPath}' at requested " +
                    $"path '{requestedPath}' resolved to GUID '{guid}', but that GUID has no asset path.");
            }
            if (!string.Equals(requestedPath, canonicalPath, StringComparison.Ordinal))
            {
                throw At(
                    animationId,
                    jsonPath,
                    $"project-local {resourceKind} reference '{authoredPath}' requested Unity " +
                    $"asset path '{requestedPath}', but its canonical path is '{canonicalPath}'; " +
                    "path casing must match exactly.");
            }
            return canonicalPath;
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
            HashSet<string> referencedPaths,
            Func<float, string, bool> cancellation,
            ref int visitedTokens,
            float progress,
            Dictionary<string, string> resolvedResources,
            ref long resolvedResourceBytes)
        {
            visitedTokens++;
            if ((visitedTokens & 255) == 0)
                ThrowIfCancelled(cancellation, progress, "Embedding resolved image resources");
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
                        NormalizeAssets(
                            assets,
                            animationId,
                            images,
                            referencedPaths,
                            cancellation,
                            progress,
                            resolvedResources,
                            ref resolvedResourceBytes);
                    }

                    NormalizeAssetArrays(
                        property.Value,
                        animationId,
                        images,
                        referencedPaths,
                        cancellation,
                        ref visitedTokens,
                        progress,
                        resolvedResources,
                        ref resolvedResourceBytes);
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
                        referencedPaths,
                        cancellation,
                        ref visitedTokens,
                        progress,
                        resolvedResources,
                        ref resolvedResourceBytes);
                }
            }
        }

        private static void NormalizeAssets(
            JArray assets,
            string animationId,
            IReadOnlyList<LottieContainerResource> images,
            HashSet<string> referencedPaths,
            Func<float, string, bool> cancellation,
            float progress,
            Dictionary<string, string> resolvedResources,
            ref long resolvedResourceBytes)
        {
            for (var index = 0; index < assets.Count; index++)
            {
                ThrowIfCancelled(
                    cancellation,
                    progress,
                    $"Embedding image resource {index + 1} of {assets.Count}");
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
                // Duplicate references share one encoded payload so reference
                // count cannot multiply live memory past the aggregate budget.
                if (!resolvedResources.TryGetValue(image.Path, out string dataUri))
                {
                    string mimeType = InferMimeType(animationId, jsonPath, image);
                    ConsumeResolvedResourceBudget(
                        animationId,
                        jsonPath,
                        image.Bytes.LongLength,
                        ref resolvedResourceBytes);
                    ThrowIfCancelled(
                        cancellation,
                        progress,
                        $"Encoding image resource '{image.Path}'");
                    dataUri = "data:" + mimeType + ";base64," +
                              Convert.ToBase64String(image.Bytes);
                    resolvedResources.Add(image.Path, dataUri);
                }
                ThrowIfCancelled(
                    cancellation,
                    progress,
                    $"Embedded image resource {index + 1} of {assets.Count}");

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
                    $"image resource '{resource.Path}' is not PNG, JPEG, WebP, or SVG, the " +
                    "image formats enabled in the bundled ThorVG build" +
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
            if (bytes.Length >= 12 &&
                HasAscii(bytes, 0, "RIFF") && HasAscii(bytes, 8, "WEBP"))
            {
                return "image/webp";
            }
            if (IsSvg(bytes))
                return "image/svg+xml";
            return null;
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
                case ".webp":
                    return "image/webp";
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

        private static long RemainingProjectResourceBudget(long consumedBytes)
        {
            long aggregateRemaining = MaximumProjectResourceAggregateBytes - consumedBytes;
            return Math.Max(0L, Math.Min(MaximumProjectResourceBytes, aggregateRemaining));
        }

        private static byte[] ReadProjectResource(
            string path,
            long maximumBytes,
            Func<float, string, bool> cancellation,
            string stage)
        {
            using (var input = new FileStream(
                       path,
                       FileMode.Open,
                       FileAccess.Read,
                       FileShare.ReadWrite | FileShare.Delete))
            {
                if (input.Length > maximumBytes)
                {
                    throw new IOException(
                        $"Project resource '{path}' exceeds the {MaximumProjectResourceBytes} byte per-resource " +
                        $"or {MaximumProjectResourceAggregateBytes} byte aggregate limit.");
                }
                var bytes = new byte[(int)input.Length];
                var offset = 0;
                while (offset < bytes.Length)
                {
                    ThrowIfCancelled(cancellation, 0.5f, stage);
                    int read = input.Read(
                        bytes,
                        offset,
                        Math.Min(64 * 1024, bytes.Length - offset));
                    if (read == 0)
                    {
                        throw new EndOfStreamException(
                            $"Project resource '{path}' changed while it was being read.");
                    }
                    offset += read;
                }
                if (input.ReadByte() >= 0)
                {
                    throw new IOException(
                        $"Project resource '{path}' changed while it was being read.");
                }
                ThrowIfCancelled(cancellation, 0.55f, stage);
                return bytes;
            }
        }

        private static byte[] ReadProjectFontResource(
            string path,
            string extension,
            long maximumBytes,
            Func<float, string, bool> cancellation,
            string stage)
        {
            using (var input = new FileStream(
                       path,
                       FileMode.Open,
                       FileAccess.Read,
                       FileShare.ReadWrite | FileShare.Delete))
            {
                if (input.Length > maximumBytes)
                {
                    throw new IOException(
                        $"Project font '{path}' exceeds the {MaximumProjectResourceBytes} byte per-resource " +
                        $"or {MaximumProjectResourceAggregateBytes} byte aggregate limit.");
                }
                if (input.Length < 4L)
                    throw new IOException($"Project font '{path}' has no supported font signature.");

                var signature = new byte[4];
                if (input.Read(signature, 0, signature.Length) != signature.Length ||
                    !IsFontSignature(extension, signature))
                {
                    throw new IOException(
                        $"Project font '{path}' does not contain the signature required by '{extension}'.");
                }

                var bytes = new byte[(int)input.Length];
                Buffer.BlockCopy(signature, 0, bytes, 0, signature.Length);
                var offset = signature.Length;
                while (offset < bytes.Length)
                {
                    ThrowIfCancelled(cancellation, 0.5f, stage);
                    int read = input.Read(
                        bytes,
                        offset,
                        Math.Min(64 * 1024, bytes.Length - offset));
                    if (read == 0)
                    {
                        throw new EndOfStreamException(
                            $"Project font '{path}' changed while it was being read.");
                    }
                    offset += read;
                }
                if (input.ReadByte() >= 0)
                    throw new IOException($"Project font '{path}' changed while it was being read.");
                ThrowIfCancelled(cancellation, 0.55f, stage);
                return bytes;
            }
        }

        private static bool IsFontSignature(string extension, byte[] bytes)
        {
            return extension switch
            {
                ".ttf" =>
                    bytes[0] == 0x00 && bytes[1] == 0x01 && bytes[2] == 0x00 && bytes[3] == 0x00 ||
                    HasAscii(bytes, 0, "true"),
                ".otf" => HasAscii(bytes, 0, "OTTO"),
                ".ttc" or ".otc" => HasAscii(bytes, 0, "ttcf"),
                ".woff" => HasAscii(bytes, 0, "wOFF"),
                ".woff2" => HasAscii(bytes, 0, "wOF2"),
                _ => false
            };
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
                throw new OperationCanceledException("Lottie resource preparation was cancelled.");
            }
        }

        private static void ConsumeResolvedResourceBudget(
            string animationId,
            string jsonPath,
            long resourceBytes,
            ref long consumedBytes)
        {
            if (resourceBytes > MaximumProjectResourceAggregateBytes - consumedBytes)
            {
                throw At(
                    animationId,
                    jsonPath,
                    $"resolved resource payload exceeds the {MaximumProjectResourceAggregateBytes} byte aggregate limit.");
            }
            consumedBytes += resourceBytes;
        }

        private static byte[] SerializeCanonical(JToken token, string animationId)
        {
            JToken canonical = Canonicalize(token);
            using (var textWriter = new BoundedStringWriter(MaximumResolvedJsonBytes))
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
                return StrictUtf8.GetBytes(textWriter.ToString());
            }
        }

        private sealed class BoundedStringWriter : StringWriter
        {
            private readonly long maximumCharacters;
            private long charactersWritten;

            internal BoundedStringWriter(long maximumCharacters)
                : base(CultureInfo.InvariantCulture)
            {
                this.maximumCharacters = maximumCharacters;
            }

            public override void Write(char value)
            {
                Reserve(1);
                base.Write(value);
            }

            public override void Write(string value)
            {
                Reserve(value?.Length ?? 0);
                base.Write(value);
            }

            public override void Write(char[] buffer, int index, int count)
            {
                Reserve(count);
                base.Write(buffer, index, count);
            }

            private void Reserve(int count)
            {
                if (count > maximumCharacters - charactersWritten)
                {
                    throw new FormatException(
                        $"Lottie animation canonical JSON exceeds the {maximumCharacters} byte output limit.");
                }
                charactersWritten += count;
            }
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
