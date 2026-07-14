using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

[assembly: InternalsVisibleTo("BabyCheese.Lottie.Tests.EditMode")]

namespace BabyCheese.Lottie.Editor
{
    internal readonly struct LottieContainerResource
    {
        private readonly string[] animationIds;

        internal string Id { get; }
        internal string Path { get; }
        internal byte[] Bytes { get; }
        internal IReadOnlyList<string> AnimationIds =>
            animationIds ?? Array.Empty<string>();

        internal LottieContainerResource(
            string id,
            string path,
            byte[] bytes,
            string[] animationIds)
        {
            Id = id;
            Path = path;
            Bytes = CloneBytes(bytes);
            this.animationIds = CloneStrings(animationIds);
        }

        private static byte[] CloneBytes(byte[] source)
        {
            var copy = new byte[source.Length];
            Buffer.BlockCopy(source, 0, copy, 0, source.Length);
            return copy;
        }

        private static string[] CloneStrings(string[] source)
        {
            var copy = new string[source.Length];
            Array.Copy(source, copy, source.Length);
            return copy;
        }
    }

    internal readonly struct LottieContainerAnimation
    {
        private readonly string[] themeIds;

        internal string Id { get; }
        internal byte[] JsonUtf8 { get; }
        internal string InitialThemeId { get; }
        internal IReadOnlyList<string> ThemeIds => themeIds ?? Array.Empty<string>();

        internal LottieContainerAnimation(string id, byte[] jsonUtf8)
            : this(id, jsonUtf8, null, Array.Empty<string>())
        {
        }

        internal LottieContainerAnimation(
            string id,
            byte[] jsonUtf8,
            string initialThemeId,
            string[] themeIds)
        {
            Id = id;
            JsonUtf8 = CloneBytes(jsonUtf8);
            InitialThemeId = initialThemeId;
            this.themeIds = CloneStrings(themeIds);
        }

        private static byte[] CloneBytes(byte[] source)
        {
            var copy = new byte[source.Length];
            Buffer.BlockCopy(source, 0, copy, 0, source.Length);
            return copy;
        }

        private static string[] CloneStrings(string[] source)
        {
            var copy = new string[source.Length];
            Array.Copy(source, copy, source.Length);
            return copy;
        }
    }

    internal sealed class LottieContainerContent
    {
        private readonly LottieContainerAnimation[] animations;
        private readonly LottieContainerResource[] images;
        private readonly LottieContainerResource[] themes;
        private readonly LottieContainerResource[] fonts;

        internal string DefaultAnimationId { get; }
        internal IReadOnlyList<LottieContainerAnimation> Animations => animations;
        internal IReadOnlyList<LottieContainerResource> Images => images;
        internal IReadOnlyList<LottieContainerResource> Themes => themes;
        internal IReadOnlyList<LottieContainerResource> Fonts => fonts;

        internal LottieContainerContent(
            string defaultAnimationId,
            LottieContainerAnimation[] animations)
            : this(
                defaultAnimationId,
                animations,
                Array.Empty<LottieContainerResource>(),
                Array.Empty<LottieContainerResource>(),
                Array.Empty<LottieContainerResource>())
        {
        }

        internal LottieContainerContent(
            string defaultAnimationId,
            LottieContainerAnimation[] animations,
            LottieContainerResource[] images,
            LottieContainerResource[] themes,
            LottieContainerResource[] fonts)
        {
            DefaultAnimationId = defaultAnimationId;
            this.animations = animations;
            this.images = images;
            this.themes = themes;
            this.fonts = fonts;
        }
    }

    internal static class LottieContainer
    {
        private const long MaximumTgsDecodedBytes = 64L * 1024L * 1024L;
        private const int MaximumArchiveEntryCount = 2048;
        private const long MaximumArchiveEntryBytes = 64L * 1024L * 1024L;
        private const long MaximumArchiveDecodedBytes = 256L * 1024L * 1024L;
        private const int MaximumCompressionRatio = 512;
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        internal static LottieContainerContent Read(string extension, byte[] sourceBytes)
        {
            string normalizedExtension = NormalizeExtension(extension);
            if (sourceBytes == null || sourceBytes.Length == 0)
                throw new FormatException($"Lottie {normalizedExtension} source is empty.");

            switch (normalizedExtension)
            {
                case ".json":
                    return ReadSingleAnimation(sourceBytes, "Lottie JSON");
                case ".tgs":
                    return ReadTgs(sourceBytes);
                case ".lottie":
                    return ReadDotLottie(sourceBytes);
                default:
                    throw new FormatException(
                        $"Unsupported Lottie container extension '{normalizedExtension}'. " +
                        "Expected .json, .tgs, or .lottie.");
            }
        }

        internal static bool LooksLikeLottieJson(byte[] sourceBytes)
        {
            if (sourceBytes == null || sourceBytes.Length == 0)
                return false;

            string json;
            try
            {
                json = StrictUtf8.GetString(sourceBytes);
            }
            catch (DecoderFallbackException)
            {
                return false;
            }

            try
            {
                if (JToken.Parse(json) is JObject root)
                {
                    var signatureCount = 0;
                    if (root["v"] != null)
                        signatureCount++;
                    if (root["fr"] != null)
                        signatureCount++;
                    if (root["ip"] != null)
                        signatureCount++;
                    if (root["op"] != null)
                        signatureCount++;
                    if (root["layers"] != null)
                        signatureCount++;
                    return signatureCount >= 4 ||
                           root["layers"] != null && signatureCount >= 3;
                }
            }
            catch (JsonReaderException)
            {
                // A truncated Lottie file can still be recognized by its root property names.
            }

            var rawSignatureCount = 0;
            var hasVersion = json.IndexOf("\"v\"", StringComparison.Ordinal) >= 0;
            var hasFrameRate = json.IndexOf("\"fr\"", StringComparison.Ordinal) >= 0;
            if (hasVersion)
                rawSignatureCount++;
            if (hasFrameRate)
                rawSignatureCount++;
            if (json.IndexOf("\"ip\"", StringComparison.Ordinal) >= 0)
                rawSignatureCount++;
            if (json.IndexOf("\"op\"", StringComparison.Ordinal) >= 0)
                rawSignatureCount++;
            if (json.IndexOf("\"layers\"", StringComparison.Ordinal) >= 0)
                rawSignatureCount++;
            return rawSignatureCount >= 4 ||
                   hasVersion && hasFrameRate && rawSignatureCount >= 3;
        }

        private static string NormalizeExtension(string extension)
        {
            if (string.IsNullOrWhiteSpace(extension))
                return string.Empty;

            string normalized = extension.Trim();
            if (normalized[0] != '.')
                normalized = "." + normalized;
            return normalized.ToLowerInvariant();
        }

        private static LottieContainerContent ReadSingleAnimation(byte[] jsonUtf8, string context)
        {
            jsonUtf8 = RemoveUtf8Bom(jsonUtf8);
            ParseLottieObject(jsonUtf8, context);
            var animation = new LottieContainerAnimation("animation", jsonUtf8);
            return new LottieContainerContent("animation", new[] { animation });
        }

        private static LottieContainerContent ReadTgs(byte[] sourceBytes)
        {
            if (sourceBytes.Length < 2 || sourceBytes[0] != 0x1f || sourceBytes[1] != 0x8b)
            {
                throw new FormatException(
                    "TGS source is not gzip data; expected gzip magic bytes 1F 8B.");
            }

            byte[] jsonUtf8;
            try
            {
                using (var input = new MemoryStream(sourceBytes, false))
                using (var gzip = new GZipStream(input, CompressionMode.Decompress, false))
                {
                    long ratioLimit = Math.Min(
                        MaximumTgsDecodedBytes,
                        Math.Max(1L, sourceBytes.LongLength) * MaximumCompressionRatio);
                    jsonUtf8 = ReadBounded(
                        gzip,
                        ratioLimit,
                        "TGS gzip payload exceeds the decoded-size or compression-ratio safety limit.");
                }
            }
            catch (InvalidDataException exception)
            {
                throw new FormatException("TGS gzip payload is invalid or truncated.", exception);
            }
            catch (IOException exception)
            {
                throw new FormatException("TGS gzip payload could not be read.", exception);
            }

            if (jsonUtf8.Length == 0)
                throw new FormatException("TGS gzip payload is empty.");

            return ReadSingleAnimation(jsonUtf8, "TGS animation JSON");
        }

        private static LottieContainerContent ReadDotLottie(byte[] sourceBytes)
        {
            try
            {
                using (var input = new MemoryStream(sourceBytes, false))
                using (var archive = new ZipArchive(input, ZipArchiveMode.Read, false))
                    return ReadDotLottieArchive(archive);
            }
            catch (InvalidDataException exception)
            {
                throw new FormatException("dotLottie source is not a valid ZIP archive.", exception);
            }
            catch (IOException exception)
            {
                throw new FormatException("dotLottie ZIP archive could not be read.", exception);
            }
        }

        private static LottieContainerContent ReadDotLottieArchive(ZipArchive archive)
        {
            var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.Ordinal);
            long decodedBytes = 0L;
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                if (entries.Count >= MaximumArchiveEntryCount)
                {
                    throw new FormatException(
                        $"dotLottie ZIP contains more than {MaximumArchiveEntryCount} entries.");
                }
                if (!TryCanonicalizeArchivePath(entry.FullName, out string canonicalPath))
                {
                    throw new FormatException(
                        $"dotLottie ZIP entry '{entry.FullName}' uses an unsafe path.");
                }

                if (entries.TryGetValue(canonicalPath, out ZipArchiveEntry previousEntry))
                {
                    throw new FormatException(
                        $"dotLottie ZIP entries '{previousEntry.FullName}' and '{entry.FullName}' " +
                        $"have duplicate canonical path '{canonicalPath}'.");
                }

                if (!IsDirectoryEntry(entry))
                {
                    ValidateEntryBudget(entry);
                    if (decodedBytes > MaximumArchiveDecodedBytes - entry.Length)
                    {
                        throw new FormatException(
                            $"dotLottie ZIP exceeds the {MaximumArchiveDecodedBytes} byte aggregate decoded-size limit.");
                    }
                    decodedBytes += entry.Length;
                }

                entries.Add(canonicalPath, entry);
            }

            if (!entries.TryGetValue("manifest.json", out ZipArchiveEntry manifestEntry) ||
                IsDirectoryEntry(manifestEntry))
                throw new FormatException("dotLottie ZIP is missing root entry 'manifest.json'.");

            byte[] manifestUtf8 = ReadEntry(manifestEntry);
            JObject manifest = ParseObject(manifestUtf8, "dotLottie manifest 'manifest.json'");
            string version = ReadManifestVersion(manifest);
            JArray descriptors = manifest["animations"] as JArray;
            if (descriptors == null || descriptors.Count == 0)
            {
                throw new FormatException(
                    "dotLottie manifest property 'animations' must be a non-empty array.");
            }

            string animationDirectory = version == "1" ? "animations/" : "a/";
            string imageDirectory = version == "1" ? "images/" : "i/";
            string themeDirectory = version == "1" ? "themes/" : "t/";
            string fontDirectory = version == "1" ? null : "f/";
            Dictionary<string, string> themePathsById =
                ReadDeclaredThemes(manifest, themeDirectory, entries);
            var themeIdsByPath = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, string> pair in themePathsById)
                themeIdsByPath.Add(pair.Value, pair.Key);

            var imageReferences = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            var themeReferences = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            var fontReferences = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var animations = new LottieContainerAnimation[descriptors.Count];
            for (int index = 0; index < descriptors.Count; index++)
            {
                JObject descriptor = descriptors[index] as JObject;
                if (descriptor == null)
                {
                    throw new FormatException(
                        $"dotLottie manifest animation at index {index} must be an object.");
                }

                string id = ReadAnimationId(descriptor, index);
                if (!ids.Add(id))
                    throw new FormatException($"dotLottie manifest contains duplicate animation id '{id}'.");

                string entryPath = animationDirectory + id + ".json";
                if (!entries.TryGetValue(entryPath, out ZipArchiveEntry animationEntry) ||
                    IsDirectoryEntry(animationEntry))
                {
                    throw new FormatException(
                        $"dotLottie animation '{id}' is missing required ZIP entry '{entryPath}'.");
                }

                byte[] animationJson = RemoveUtf8Bom(ReadEntry(animationEntry));
                JObject animationRoot =
                    ParseLottieObject(animationJson, $"dotLottie animation entry '{entryPath}'");
                string[] themeIds = ReadAnimationThemeIds(
                    descriptor,
                    index,
                    id,
                    themePathsById);
                string initialThemeId = ReadInitialThemeId(descriptor, index, id, themeIds);
                for (var themeIndex = 0; themeIndex < themeIds.Length; themeIndex++)
                    AddResourceReference(themeReferences, themePathsById[themeIds[themeIndex]], id);

                CollectImageReferences(
                    animationRoot,
                    id,
                    imageDirectory,
                    entries,
                    imageReferences);
                if (fontDirectory != null)
                {
                    CollectFontReferences(
                        animationRoot,
                        id,
                        fontDirectory,
                        entries,
                        fontReferences);
                }

                animations[index] = new LottieContainerAnimation(
                    id,
                    animationJson,
                    initialThemeId,
                    themeIds);
            }

            string defaultAnimationId = ReadDefaultAnimationId(manifest, version, animations[0].Id);
            if (!ids.Contains(defaultAnimationId))
            {
                throw new FormatException(
                    $"dotLottie manifest default animation '{defaultAnimationId}' is not declared in 'animations'.");
            }

            LottieContainerResource[] images = ReadResources(
                entries,
                imageDirectory,
                "image",
                imageReferences,
                null,
                false);
            LottieContainerResource[] themes = ReadResources(
                entries,
                themeDirectory,
                "theme",
                themeReferences,
                themeIdsByPath,
                true);
            LottieContainerResource[] fonts = fontDirectory == null
                ? Array.Empty<LottieContainerResource>()
                : ReadResources(
                    entries,
                    fontDirectory,
                    "font",
                    fontReferences,
                    null,
                    false);
            return new LottieContainerContent(
                defaultAnimationId,
                animations,
                images,
                themes,
                fonts);
        }

        private static string ReadManifestVersion(JObject manifest)
        {
            JToken versionToken = manifest["version"];
            if (versionToken == null || versionToken.Type != JTokenType.String)
                throw new FormatException(
                    "dotLottie manifest property 'version' must be string '1', '1.0', or '2'.");

            string version = versionToken.Value<string>();
            if (version == "1.0")
                return "1";

            if (version != "1" && version != "2")
            {
                throw new FormatException(
                    $"dotLottie manifest version '{version}' is unsupported; expected '1', '1.0', or '2'.");
            }

            return version;
        }

        private static Dictionary<string, string> ReadDeclaredThemes(
            JObject manifest,
            string themeDirectory,
            Dictionary<string, ZipArchiveEntry> entries)
        {
            var pathsById = new Dictionary<string, string>(StringComparer.Ordinal);
            JToken themesToken = manifest["themes"];
            if (themesToken == null || themesToken.Type == JTokenType.Null)
                return pathsById;

            JArray descriptors = themesToken as JArray;
            if (descriptors == null)
                throw new FormatException("dotLottie manifest property 'themes' must be an array.");

            for (var index = 0; index < descriptors.Count; index++)
            {
                JObject descriptor = descriptors[index] as JObject;
                if (descriptor == null)
                {
                    throw new FormatException(
                        $"dotLottie manifest theme at index {index} must be an object.");
                }

                JToken idToken = descriptor["id"];
                if (idToken == null || idToken.Type != JTokenType.String)
                {
                    throw new FormatException(
                        $"dotLottie manifest theme at index {index} requires a string 'id'.");
                }

                string id = idToken.Value<string>();
                if (!IsSafeAnimationId(id))
                {
                    throw new FormatException(
                        $"dotLottie manifest theme id '{id}' is not a safe filename identifier.");
                }
                if (pathsById.ContainsKey(id))
                    throw new FormatException($"dotLottie manifest contains duplicate theme id '{id}'.");

                string path = themeDirectory + id + ".json";
                if (!entries.TryGetValue(path, out ZipArchiveEntry entry) ||
                    IsDirectoryEntry(entry))
                {
                    throw new FormatException(
                        $"dotLottie theme '{id}' is missing required ZIP entry '{path}'.");
                }

                pathsById.Add(id, path);
            }

            return pathsById;
        }

        private static string[] ReadAnimationThemeIds(
            JObject descriptor,
            int descriptorIndex,
            string animationId,
            Dictionary<string, string> declaredThemePaths)
        {
            JToken themesToken = descriptor["themes"];
            if (themesToken == null || themesToken.Type == JTokenType.Null)
                return Array.Empty<string>();

            JArray themeTokens = themesToken as JArray;
            if (themeTokens == null)
            {
                throw new FormatException(
                    $"dotLottie manifest animation '{animationId}' at index {descriptorIndex} " +
                    "property 'themes' must be an array.");
            }

            var ids = new HashSet<string>(StringComparer.Ordinal);
            for (var index = 0; index < themeTokens.Count; index++)
            {
                JToken idToken = themeTokens[index];
                if (idToken.Type != JTokenType.String ||
                    string.IsNullOrWhiteSpace(idToken.Value<string>()))
                {
                    throw new FormatException(
                        $"dotLottie manifest animation '{animationId}' theme at index {index} " +
                        "must be a non-empty string id.");
                }

                string id = idToken.Value<string>();
                if (!IsSafeAnimationId(id))
                {
                    throw new FormatException(
                        $"dotLottie manifest animation '{animationId}' theme id '{id}' " +
                        "is not a safe filename identifier.");
                }
                if (!ids.Add(id))
                {
                    throw new FormatException(
                        $"dotLottie manifest animation '{animationId}' contains duplicate theme id '{id}'.");
                }
                if (!declaredThemePaths.ContainsKey(id))
                {
                    throw new FormatException(
                        $"dotLottie manifest animation '{animationId}' references theme '{id}', " +
                        "which is not declared in manifest property 'themes'.");
                }
            }

            var sortedIds = new string[ids.Count];
            ids.CopyTo(sortedIds);
            Array.Sort(sortedIds, StringComparer.Ordinal);
            return sortedIds;
        }

        private static string ReadInitialThemeId(
            JObject descriptor,
            int descriptorIndex,
            string animationId,
            string[] themeIds)
        {
            JToken initialThemeToken = descriptor["initialTheme"];
            if (initialThemeToken == null || initialThemeToken.Type == JTokenType.Null)
                return null;
            if (initialThemeToken.Type != JTokenType.String ||
                string.IsNullOrWhiteSpace(initialThemeToken.Value<string>()))
            {
                throw new FormatException(
                    $"dotLottie manifest animation '{animationId}' at index {descriptorIndex} " +
                    "property 'initialTheme' must be a non-empty string id.");
            }

            string initialThemeId = initialThemeToken.Value<string>();
            if (Array.BinarySearch(themeIds, initialThemeId, StringComparer.Ordinal) < 0)
            {
                throw new FormatException(
                    $"dotLottie manifest animation '{animationId}' initial theme '{initialThemeId}' " +
                    "is not listed in its compatible 'themes'.");
            }

            return initialThemeId;
        }

        private static void CollectImageReferences(
            JObject animation,
            string animationId,
            string imageDirectory,
            Dictionary<string, ZipArchiveEntry> entries,
            Dictionary<string, HashSet<string>> references)
        {
            JArray assets = animation["assets"] as JArray;
            if (assets == null)
                return;

            for (var index = 0; index < assets.Count; index++)
            {
                JObject asset = assets[index] as JObject;
                JToken pathToken = asset?["p"];
                if (pathToken == null)
                    continue;
                if (pathToken.Type != JTokenType.String ||
                    string.IsNullOrWhiteSpace(pathToken.Value<string>()))
                {
                    throw new FormatException(
                        $"dotLottie animation '{animationId}' image asset at index {index} " +
                        "property 'p' must be a non-empty string.");
                }

                string file = pathToken.Value<string>();
                if (IsEmbeddedResource(asset, file))
                    continue;

                JToken locationToken = asset["u"];
                if (locationToken != null && locationToken.Type != JTokenType.Null &&
                    locationToken.Type != JTokenType.String)
                {
                    throw new FormatException(
                        $"dotLottie animation '{animationId}' image asset at index {index} " +
                        "property 'u' must be a string when present.");
                }

                string path = ResolveResourcePath(
                    imageDirectory,
                    "image",
                    animationId,
                    locationToken?.Value<string>(),
                    file);
                if (path == null)
                    continue;

                RequireReferencedResource(entries, path, animationId, "image");
                AddResourceReference(references, path, animationId);
            }
        }

        private static void CollectFontReferences(
            JObject animation,
            string animationId,
            string fontDirectory,
            Dictionary<string, ZipArchiveEntry> entries,
            Dictionary<string, HashSet<string>> references)
        {
            JObject fonts = animation["fonts"] as JObject;
            JArray list = fonts?["list"] as JArray;
            if (list == null)
                return;

            for (var index = 0; index < list.Count; index++)
            {
                JObject font = list[index] as JObject;
                JToken pathToken = font?["fPath"];
                if (pathToken == null || pathToken.Type == JTokenType.Null)
                    continue;
                if (pathToken.Type != JTokenType.String)
                {
                    throw new FormatException(
                        $"dotLottie animation '{animationId}' font at index {index} " +
                        "property 'fPath' must be a string.");
                }

                string file = pathToken.Value<string>();
                if (string.IsNullOrWhiteSpace(file))
                    continue;

                string path = ResolveResourcePath(
                    fontDirectory,
                    "font",
                    animationId,
                    null,
                    file);
                if (path == null)
                    continue;

                RequireReferencedResource(entries, path, animationId, "font");
                AddResourceReference(references, path, animationId);
            }
        }

        private static LottieContainerResource[] ReadResources(
            Dictionary<string, ZipArchiveEntry> entries,
            string directory,
            string kind,
            Dictionary<string, HashSet<string>> references,
            Dictionary<string, string> declaredIdsByPath,
            bool trimJsonExtension)
        {
            var paths = new List<string>();
            foreach (KeyValuePair<string, ZipArchiveEntry> pair in entries)
            {
                if (!IsDirectoryEntry(pair.Value) &&
                    pair.Key.Length > directory.Length &&
                    pair.Key.StartsWith(directory, StringComparison.Ordinal))
                {
                    paths.Add(pair.Key);
                }
            }
            paths.Sort(StringComparer.Ordinal);

            var resources = new LottieContainerResource[paths.Count];
            var resourceIds = new HashSet<string>(StringComparer.Ordinal);
            for (var index = 0; index < paths.Count; index++)
            {
                string path = paths[index];
                string relativePath = path.Substring(directory.Length);
                string id;
                if (declaredIdsByPath != null &&
                    declaredIdsByPath.TryGetValue(path, out string declaredId))
                {
                    id = declaredId;
                }
                else if (trimJsonExtension &&
                         relativePath.EndsWith(".json", StringComparison.Ordinal))
                {
                    id = relativePath.Substring(0, relativePath.Length - ".json".Length);
                }
                else
                {
                    id = relativePath;
                }

                if (!resourceIds.Add(id))
                {
                    throw new FormatException(
                        $"dotLottie {kind} resources contain duplicate id '{id}'.");
                }

                string[] animationIds = Array.Empty<string>();
                if (references.TryGetValue(path, out HashSet<string> referencingAnimations))
                {
                    animationIds = new string[referencingAnimations.Count];
                    referencingAnimations.CopyTo(animationIds);
                    Array.Sort(animationIds, StringComparer.Ordinal);
                }

                resources[index] = new LottieContainerResource(
                    id,
                    path,
                    ReadEntry(entries[path]),
                    animationIds);
            }

            return resources;
        }

        private static bool IsEmbeddedResource(JObject asset, string path)
        {
            if (path.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                return true;

            JToken embeddedToken = asset["e"];
            return embeddedToken != null &&
                   (embeddedToken.Type == JTokenType.Integer && embeddedToken.Value<int>() == 1 ||
                    embeddedToken.Type == JTokenType.Boolean && embeddedToken.Value<bool>());
        }

        private static string ResolveResourcePath(
            string resourceDirectory,
            string kind,
            string animationId,
            string location,
            string file)
        {
            if (IsExternalResourceLocation(location) || IsExternalResourceLocation(file))
                return null;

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

            if (!TryCanonicalizeArchivePath(combined, out string canonicalPath) ||
                combined.EndsWith("/", StringComparison.Ordinal))
            {
                throw new FormatException(
                    $"dotLottie animation '{animationId}' {kind} reference '{combined}' " +
                    "uses an unsafe path.");
            }

            string relativePath = canonicalPath;
            if (kind == "image")
            {
                relativePath = RemoveResourceDirectory(relativePath, "images/");
                relativePath = RemoveResourceDirectory(relativePath, "i/");
            }
            else
            {
                relativePath = RemoveResourceDirectory(relativePath, "fonts/");
                relativePath = RemoveResourceDirectory(relativePath, "f/");
            }

            if (relativePath.Length == 0)
            {
                throw new FormatException(
                    $"dotLottie animation '{animationId}' {kind} reference '{combined}' " +
                    "does not identify a resource file.");
            }
            return resourceDirectory + relativePath;
        }

        private static string RemoveResourceDirectory(string path, string directory)
        {
            return path.StartsWith(directory, StringComparison.Ordinal)
                ? path.Substring(directory.Length)
                : path;
        }

        private static bool IsExternalResourceLocation(string path)
        {
            if (string.IsNullOrEmpty(path))
                return false;
            return path.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ||
                   path.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                   path.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                   path.StartsWith("//", StringComparison.Ordinal);
        }

        private static void RequireReferencedResource(
            Dictionary<string, ZipArchiveEntry> entries,
            string path,
            string animationId,
            string kind)
        {
            if (!entries.TryGetValue(path, out ZipArchiveEntry entry) ||
                IsDirectoryEntry(entry))
            {
                throw new FormatException(
                    $"dotLottie animation '{animationId}' references missing {kind} ZIP entry '{path}'.");
            }
        }

        private static void AddResourceReference(
            Dictionary<string, HashSet<string>> references,
            string path,
            string animationId)
        {
            if (!references.TryGetValue(path, out HashSet<string> animationIds))
            {
                animationIds = new HashSet<string>(StringComparer.Ordinal);
                references.Add(path, animationIds);
            }
            animationIds.Add(animationId);
        }

        private static string ReadAnimationId(JObject descriptor, int index)
        {
            JToken idToken = descriptor["id"];
            if (idToken == null || idToken.Type != JTokenType.String)
            {
                throw new FormatException(
                    $"dotLottie manifest animation at index {index} requires a string 'id'.");
            }

            string id = idToken.Value<string>();
            if (!IsSafeAnimationId(id))
            {
                throw new FormatException(
                    $"dotLottie manifest animation id '{id}' is not a safe filename identifier.");
            }

            return id;
        }

        private static string ReadDefaultAnimationId(
            JObject manifest,
            string version,
            string firstAnimationId)
        {
            JToken defaultToken;
            if (version == "1")
            {
                defaultToken = manifest["activeAnimationId"];
            }
            else
            {
                JToken initialToken = manifest["initial"];
                if (initialToken == null || initialToken.Type == JTokenType.Null)
                    return firstAnimationId;

                JObject initial = initialToken as JObject;
                if (initial == null)
                    throw new FormatException("dotLottie v2 manifest property 'initial' must be an object.");
                defaultToken = initial["animation"];
            }

            if (defaultToken == null || defaultToken.Type == JTokenType.Null)
                return firstAnimationId;
            if (defaultToken.Type != JTokenType.String ||
                string.IsNullOrWhiteSpace(defaultToken.Value<string>()))
            {
                string property = version == "1" ? "activeAnimationId" : "initial.animation";
                throw new FormatException(
                    $"dotLottie manifest property '{property}' must be a non-empty string.");
            }

            return defaultToken.Value<string>();
        }

        private static byte[] ReadEntry(ZipArchiveEntry entry)
        {
            if (entry.Length <= 0)
                throw new FormatException($"dotLottie ZIP entry '{entry.FullName}' is empty.");
            ValidateEntryBudget(entry);

            try
            {
                using (Stream input = entry.Open())
                    return ReadBounded(
                        input,
                        entry.Length,
                        $"dotLottie ZIP entry '{entry.FullName}' exceeds its declared decoded size.",
                        (int)entry.Length);
            }
            catch (InvalidDataException exception)
            {
                throw new FormatException(
                    $"dotLottie ZIP entry '{entry.FullName}' is corrupt.", exception);
            }
            catch (IOException exception)
            {
                throw new FormatException(
                    $"dotLottie ZIP entry '{entry.FullName}' could not be read.", exception);
            }
        }

        private static void ValidateEntryBudget(ZipArchiveEntry entry)
        {
            if (entry.Length < 0L || entry.Length > MaximumArchiveEntryBytes)
            {
                throw new FormatException(
                    $"dotLottie ZIP entry '{entry.FullName}' exceeds the " +
                    $"{MaximumArchiveEntryBytes} byte decoded-size limit.");
            }
            if (entry.Length == 0L)
                return;
            long minimumCompressedLength = entry.Length / MaximumCompressionRatio;
            if (entry.Length % MaximumCompressionRatio != 0L)
                minimumCompressedLength++;
            if (entry.CompressedLength <= 0L ||
                entry.CompressedLength < minimumCompressedLength)
            {
                throw new FormatException(
                    $"dotLottie ZIP entry '{entry.FullName}' exceeds the " +
                    $"{MaximumCompressionRatio}:1 compression-ratio limit.");
            }
        }

        private static byte[] ReadBounded(
            Stream input,
            long maximumBytes,
            string limitMessage,
            int initialCapacity = 0)
        {
            var buffer = new byte[81920];
            using (var output = initialCapacity > 0
                ? new MemoryStream(initialCapacity)
                : new MemoryStream())
            {
                while (true)
                {
                    int read = input.Read(buffer, 0, buffer.Length);
                    if (read == 0)
                        return output.ToArray();
                    if (output.Length > maximumBytes - read)
                        throw new FormatException(limitMessage);
                    output.Write(buffer, 0, read);
                }
            }
        }

        private static JObject ParseLottieObject(byte[] jsonUtf8, string context)
        {
            JObject root = ParseObject(jsonUtf8, context);
            RequireString(root, "v", context);
            double frameRate = RequireNumber(root, "fr", context);
            double inFrame = RequireNumber(root, "ip", context);
            double outFrame = RequireNumber(root, "op", context);

            if (frameRate <= 0d)
                throw new FormatException($"{context} property 'fr' must be greater than zero.");
            if (outFrame <= inFrame)
                throw new FormatException($"{context} property 'op' must be greater than 'ip'.");
            if (!(root["layers"] is JArray))
                throw new FormatException($"{context} property 'layers' must be an array.");

            return root;
        }

        private static byte[] RemoveUtf8Bom(byte[] jsonUtf8)
        {
            if (jsonUtf8.Length < 3 || jsonUtf8[0] != 0xef || jsonUtf8[1] != 0xbb || jsonUtf8[2] != 0xbf)
                return jsonUtf8;

            var normalized = new byte[jsonUtf8.Length - 3];
            Buffer.BlockCopy(jsonUtf8, 3, normalized, 0, normalized.Length);
            return normalized;
        }

        private static JObject ParseObject(byte[] jsonUtf8, string context)
        {
            string json;
            try
            {
                json = StrictUtf8.GetString(jsonUtf8);
                if (json.Length > 0 && json[0] == '\uFEFF')
                    json = json.Substring(1);
            }
            catch (DecoderFallbackException exception)
            {
                throw new FormatException($"{context} is not valid UTF-8.", exception);
            }

            JToken token;
            try
            {
                token = JToken.Parse(json);
            }
            catch (JsonReaderException exception)
            {
                throw new FormatException($"{context} is malformed JSON: {exception.Message}", exception);
            }

            JObject root = token as JObject;
            if (root == null)
                throw new FormatException($"{context} must contain a JSON object at its root.");
            return root;
        }

        private static void RequireString(JObject root, string propertyName, string context)
        {
            JToken token = root[propertyName];
            if (token == null || token.Type != JTokenType.String ||
                string.IsNullOrWhiteSpace(token.Value<string>()))
            {
                throw new FormatException(
                    $"{context} property '{propertyName}' must be a non-empty string.");
            }
        }

        private static double RequireNumber(JObject root, string propertyName, string context)
        {
            JToken token = root[propertyName];
            if (token == null ||
                (token.Type != JTokenType.Integer && token.Type != JTokenType.Float))
            {
                throw new FormatException($"{context} property '{propertyName}' must be a number.");
            }

            double value = token.Value<double>();
            if (double.IsNaN(value) || double.IsInfinity(value))
                throw new FormatException($"{context} property '{propertyName}' must be finite.");
            return value;
        }

        private static bool TryCanonicalizeArchivePath(string path, out string canonicalPath)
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
            foreach (string segment in segments)
            {
                if (segment.Length == 0 || segment == "." || segment == "..")
                    return false;
            }

            canonicalPath = normalized;
            return true;
        }

        private static bool IsDirectoryEntry(ZipArchiveEntry entry)
        {
            return entry.FullName.EndsWith("/", StringComparison.Ordinal);
        }

        private static bool IsSafeAnimationId(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || id == "." || id == "..")
                return false;

            foreach (char character in id)
            {
                bool allowed = character >= 'a' && character <= 'z' ||
                               character >= 'A' && character <= 'Z' ||
                               character >= '0' && character <= '9' ||
                               character == '.' || character == '_' ||
                               character == '-' || character == ' ';
                if (!allowed)
                    return false;
            }

            return true;
        }
    }
}
