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

    internal readonly struct LottieContainerStateMachine
    {
        private readonly byte[] jsonUtf8;

        internal string Id { get; }
        internal string Name { get; }
        internal string Path { get; }
        internal byte[] JsonUtf8 => CloneBytes(jsonUtf8);

        internal LottieContainerStateMachine(
            string id,
            string name,
            string path,
            byte[] jsonUtf8)
        {
            Id = id;
            Name = name;
            Path = path;
            this.jsonUtf8 = CloneBytes(jsonUtf8);
        }

        private static byte[] CloneBytes(byte[] source)
        {
            if (source == null || source.Length == 0)
                return Array.Empty<byte>();
            var copy = new byte[source.Length];
            Buffer.BlockCopy(source, 0, copy, 0, source.Length);
            return copy;
        }
    }

    internal sealed class LottieContainerContent
    {
        private readonly LottieContainerAnimation[] animations;
        private readonly LottieContainerResource[] images;
        private readonly LottieContainerResource[] themes;
        private readonly LottieContainerResource[] fonts;
        private readonly LottieContainerStateMachine[] stateMachines;
        private readonly int packagedResourceCount;

        internal string DefaultAnimationId { get; }
        internal IReadOnlyList<LottieContainerAnimation> Animations => animations;
        internal IReadOnlyList<LottieContainerResource> Images => images;
        internal IReadOnlyList<LottieContainerResource> Themes => themes;
        internal IReadOnlyList<LottieContainerResource> Fonts => fonts;
        internal IReadOnlyList<LottieContainerStateMachine> StateMachines => stateMachines;
        internal string InitialStateMachineId { get; }
        internal int PackagedResourceCount => packagedResourceCount;

        internal LottieContainerContent(
            string defaultAnimationId,
            LottieContainerAnimation[] animations)
            : this(
                defaultAnimationId,
                animations,
                Array.Empty<LottieContainerResource>(),
                Array.Empty<LottieContainerResource>(),
                Array.Empty<LottieContainerResource>(),
                Array.Empty<LottieContainerStateMachine>(),
                null,
                0)
        {
        }

        internal LottieContainerContent(
            string defaultAnimationId,
            LottieContainerAnimation[] animations,
            LottieContainerResource[] images,
            LottieContainerResource[] themes,
            LottieContainerResource[] fonts)
            : this(
                defaultAnimationId,
                animations,
                images,
                themes,
                fonts,
                Array.Empty<LottieContainerStateMachine>(),
                null,
                checked(images.Length + themes.Length + fonts.Length))
        {
        }

        internal LottieContainerContent(
            string defaultAnimationId,
            LottieContainerAnimation[] animations,
            LottieContainerResource[] images,
            LottieContainerResource[] themes,
            LottieContainerResource[] fonts,
            LottieContainerStateMachine[] stateMachines,
            string initialStateMachineId,
            int packagedResourceCount)
        {
            DefaultAnimationId = defaultAnimationId;
            this.animations = animations;
            this.images = images;
            this.themes = themes;
            this.fonts = fonts;
            this.stateMachines = stateMachines;
            InitialStateMachineId = initialStateMachineId;
            this.packagedResourceCount = Math.Max(0, packagedResourceCount);
        }
    }

    internal static class LottieContainer
    {
        internal const long MaximumSourceBytes = 64L * 1024L * 1024L;
        private const long MaximumTgsDecodedBytes = 64L * 1024L * 1024L;
        private const int MaximumArchiveEntryCount = 2048;
        private const long MaximumArchiveEntryBytes = 64L * 1024L * 1024L;
        private const long MaximumArchiveDecodedBytes = 256L * 1024L * 1024L;
        private const int MaximumCompressionRatio = 512;
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        internal static LottieContainerContent Read(
            string extension,
            byte[] sourceBytes,
            Func<float, string, bool> cancellation = null)
        {
            string normalizedExtension = NormalizeExtension(extension);
            if (sourceBytes == null || sourceBytes.Length == 0)
                throw new FormatException($"Lottie {normalizedExtension} source is empty.");
            if (sourceBytes.LongLength > MaximumSourceBytes)
            {
                throw new FormatException(
                    $"Lottie {normalizedExtension} source exceeds the {MaximumSourceBytes} byte raw-source limit.");
            }

            ThrowIfCancelled(cancellation, 0f, "Opening the Lottie source container");

            switch (normalizedExtension)
            {
                case ".json":
                    return ReadSingleAnimation(
                        sourceBytes,
                        "Lottie JSON",
                        cancellation,
                        0f,
                        1f);
                case ".tgs":
                    return ReadTgs(sourceBytes, cancellation);
                case ".lottie":
                    return ReadDotLottie(sourceBytes, cancellation);
                default:
                    throw new FormatException(
                        $"Unsupported Lottie container extension '{normalizedExtension}'. " +
                        "Expected .json, .tgs, or .lottie.");
            }
        }

        internal static byte[] ReadSourceFile(string path)
        {
            using (var input = new FileStream(
                       path,
                       FileMode.Open,
                       FileAccess.Read,
                       FileShare.ReadWrite | FileShare.Delete))
            {
                if (input.Length <= 0L)
                    throw new FormatException($"Lottie source '{path}' is empty.");
                if (input.Length > MaximumSourceBytes)
                {
                    throw new FormatException(
                        $"Lottie source '{path}' exceeds the {MaximumSourceBytes} byte raw-source limit.");
                }

                var bytes = new byte[(int)input.Length];
                var offset = 0;
                while (offset < bytes.Length)
                {
                    int read = input.Read(bytes, offset, bytes.Length - offset);
                    if (read == 0)
                    {
                        throw new FormatException(
                            $"Lottie source '{path}' changed while it was being read.");
                    }
                    offset += read;
                }
                if (input.ReadByte() >= 0)
                {
                    throw new FormatException(
                        $"Lottie source '{path}' changed while it was being read or exceeds the " +
                        $"{MaximumSourceBytes} byte raw-source limit.");
                }
                return bytes;
            }
        }

        internal static bool LooksLikeLottieJson(byte[] sourceBytes)
        {
            if (sourceBytes == null || sourceBytes.Length == 0 ||
                sourceBytes.LongLength > MaximumSourceBytes)
                return false;

            var signatureCount = 0;
            var hasVersion = false;
            var hasFrameRate = false;
            var hasInFrame = false;
            var hasOutFrame = false;
            var hasLayers = false;
            try
            {
                using (var input = new MemoryStream(sourceBytes, false))
                using (var decoded = new StreamReader(input, StrictUtf8, true, 4096, false))
                using (var reader = new JsonTextReader(decoded) { MaxDepth = 64 })
                {
                    while (reader.Read())
                    {
                        if (reader.TokenType != JsonToken.PropertyName || reader.Depth != 1)
                            continue;
                        string property = (string)reader.Value;
                        switch (property)
                        {
                            case "v":
                                if (!hasVersion)
                                {
                                    hasVersion = true;
                                    signatureCount++;
                                }
                                break;
                            case "fr":
                                if (!hasFrameRate)
                                {
                                    hasFrameRate = true;
                                    signatureCount++;
                                }
                                break;
                            case "ip":
                                if (!hasInFrame)
                                {
                                    hasInFrame = true;
                                    signatureCount++;
                                }
                                break;
                            case "op":
                                if (!hasOutFrame)
                                {
                                    hasOutFrame = true;
                                    signatureCount++;
                                }
                                break;
                            case "layers":
                                if (!hasLayers)
                                {
                                    hasLayers = true;
                                    signatureCount++;
                                }
                                break;
                        }
                        if (signatureCount >= 4 ||
                            hasLayers && hasVersion && hasFrameRate && signatureCount >= 3)
                        {
                            return true;
                        }
                    }
                }
            }
            catch (Exception exception) when (
                exception is JsonReaderException || exception is DecoderFallbackException)
            {
                return signatureCount >= 4 ||
                       hasVersion && hasFrameRate &&
                       (signatureCount >= 3 ||
                        ContainsAscii(sourceBytes, "\"ip\"") ||
                        ContainsAscii(sourceBytes, "\"op\"") ||
                        ContainsAscii(sourceBytes, "\"layers\""));
            }
            return hasVersion && hasFrameRate &&
                   (signatureCount >= 3 ||
                    ContainsAscii(sourceBytes, "\"ip\"") ||
                    ContainsAscii(sourceBytes, "\"op\"") ||
                    ContainsAscii(sourceBytes, "\"layers\""));
        }

        private static bool ContainsAscii(byte[] bytes, string value)
        {
            for (var offset = 0; offset <= bytes.Length - value.Length; offset++)
            {
                var matches = true;
                for (var index = 0; index < value.Length; index++)
                {
                    if (bytes[offset + index] == value[index])
                        continue;
                    matches = false;
                    break;
                }
                if (matches)
                    return true;
            }
            return false;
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

        private static LottieContainerContent ReadSingleAnimation(
            byte[] jsonUtf8,
            string context,
            Func<float, string, bool> cancellation,
            float progressStart,
            float progressEnd)
        {
            jsonUtf8 = RemoveUtf8Bom(jsonUtf8);
            ParseLottieObject(
                jsonUtf8,
                context,
                cancellation,
                progressStart,
                progressEnd);
            var animation = new LottieContainerAnimation("animation", jsonUtf8);
            ThrowIfCancelled(cancellation, progressEnd, $"Validated {context}");
            return new LottieContainerContent("animation", new[] { animation });
        }

        private static LottieContainerContent ReadTgs(
            byte[] sourceBytes,
            Func<float, string, bool> cancellation)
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
                        "TGS gzip payload exceeds the decoded-size or compression-ratio safety limit.",
                        cancellation: cancellation,
                        progressStart: 0.02f,
                        progressEnd: 0.65f,
                        stage: "Decompressing the TGS animation payload");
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

            return ReadSingleAnimation(
                jsonUtf8,
                "TGS animation JSON",
                cancellation,
                0.65f,
                1f);
        }

        private static LottieContainerContent ReadDotLottie(
            byte[] sourceBytes,
            Func<float, string, bool> cancellation)
        {
            try
            {
                using (var input = new MemoryStream(sourceBytes, false))
                using (var archive = new ZipArchive(input, ZipArchiveMode.Read, false))
                    return ReadDotLottieArchive(archive, cancellation);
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

        private static LottieContainerContent ReadDotLottieArchive(
            ZipArchive archive,
            Func<float, string, bool> cancellation)
        {
            var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.Ordinal);
            var originalPathByCaseInsensitivePath =
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            long decodedBytes = 0L;
            var entryIndex = 0;
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                ThrowIfCancelled(
                    cancellation,
                    0.02f + 0.13f * entryIndex / Math.Max(1, archive.Entries.Count),
                    "Indexing dotLottie archive entries");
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
                if (originalPathByCaseInsensitivePath.TryGetValue(
                        canonicalPath,
                        out string caseAmbiguousPath))
                {
                    throw new FormatException(
                        $"dotLottie ZIP entries '{caseAmbiguousPath}' and '{entry.FullName}' " +
                        "are case-ambiguous archive paths.");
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
                originalPathByCaseInsensitivePath.Add(canonicalPath, entry.FullName);
                entryIndex++;
            }

            if (!entries.TryGetValue("manifest.json", out ZipArchiveEntry manifestEntry) ||
                IsDirectoryEntry(manifestEntry))
                throw new FormatException("dotLottie ZIP is missing root entry 'manifest.json'.");

            byte[] manifestUtf8 = ReadEntry(
                manifestEntry,
                cancellation,
                0.15f,
                0.2f,
                "Reading the dotLottie manifest");
            JObject manifest = ParseObject(
                manifestUtf8,
                "dotLottie manifest 'manifest.json'",
                cancellation,
                0.2f,
                0.25f);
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
            var animationEntryPaths = new HashSet<string>(StringComparer.Ordinal);
            var animations = new LottieContainerAnimation[descriptors.Count];
            for (int index = 0; index < descriptors.Count; index++)
            {
                float animationStart = 0.25f + 0.35f * index / descriptors.Count;
                float animationEnd = 0.25f + 0.35f * (index + 1) / descriptors.Count;
                ThrowIfCancelled(
                    cancellation,
                    animationStart,
                    "Validating dotLottie animation descriptors");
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
                animationEntryPaths.Add(entryPath);
                if (!entries.TryGetValue(entryPath, out ZipArchiveEntry animationEntry) ||
                    IsDirectoryEntry(animationEntry))
                {
                    throw new FormatException(
                        $"dotLottie animation '{id}' is missing required ZIP entry '{entryPath}'.");
                }

                float readEnd = animationStart + (animationEnd - animationStart) * 0.55f;
                float referenceStart = animationStart +
                    (animationEnd - animationStart) * 0.9f;
                byte[] animationJson = RemoveUtf8Bom(ReadEntry(
                    animationEntry,
                    cancellation,
                    animationStart,
                    readEnd,
                    $"Reading dotLottie animation '{id}'"));
                JObject animationRoot =
                    ParseLottieObject(
                        animationJson,
                        $"dotLottie animation entry '{entryPath}'",
                        cancellation,
                        readEnd,
                        referenceStart);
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
                    imageReferences,
                    cancellation,
                    referenceStart,
                    fontDirectory == null
                        ? animationEnd
                        : referenceStart + (animationEnd - referenceStart) * 0.5f);
                if (fontDirectory != null)
                {
                    CollectFontReferences(
                        animationRoot,
                        id,
                        fontDirectory,
                        entries,
                        fontReferences,
                        cancellation,
                        referenceStart + (animationEnd - referenceStart) * 0.5f,
                        animationEnd);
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

            LottieContainerStateMachine[] stateMachines = ReadStateMachines(
                manifest,
                version,
                entries,
                cancellation,
                out string initialStateMachineId);

            LottieContainerResource[] images = ReadResources(
                entries,
                imageDirectory,
                "image",
                imageReferences,
                null,
                false,
                cancellation,
                0.6f,
                0.74f);
            LottieContainerResource[] themes = ReadResources(
                entries,
                themeDirectory,
                "theme",
                themeReferences,
                themeIdsByPath,
                true,
                cancellation,
                0.74f,
                0.84f);
            LottieContainerResource[] fonts = fontDirectory == null
                ? CompleteEmptyResourcePhase(cancellation, 0.94f)
                : ReadResources(
                    entries,
                    fontDirectory,
                    "font",
                    fontReferences,
                    null,
                    false,
                    cancellation,
                    0.84f,
                    0.94f);
            var packagedResourceCount = 0;
            var packagedIndex = 0;
            foreach (KeyValuePair<string, ZipArchiveEntry> entry in entries)
            {
                ThrowIfCancelled(
                    cancellation,
                    0.94f + 0.05f * packagedIndex / Math.Max(1, entries.Count),
                    "Finalizing dotLottie packaged-resource metrics");
                if (!IsDirectoryEntry(entry.Value) &&
                    !string.Equals(entry.Key, "manifest.json", StringComparison.Ordinal) &&
                    !animationEntryPaths.Contains(entry.Key))
                {
                    packagedResourceCount++;
                }
                packagedIndex++;
            }
            ThrowIfCancelled(cancellation, 1f, "Validated the dotLottie archive");
            return new LottieContainerContent(
                defaultAnimationId,
                animations,
                images,
                themes,
                fonts,
                stateMachines,
                initialStateMachineId,
                packagedResourceCount);
        }

        private static LottieContainerStateMachine[] ReadStateMachines(
            JObject manifest,
            string version,
            Dictionary<string, ZipArchiveEntry> entries,
            Func<float, string, bool> cancellation,
            out string initialStateMachineId)
        {
            initialStateMachineId = null;
            if (version != "2")
                return Array.Empty<LottieContainerStateMachine>();

            JToken descriptorsToken = manifest["stateMachines"];
            JArray descriptors;
            if (descriptorsToken == null || descriptorsToken.Type == JTokenType.Null)
            {
                descriptors = new JArray();
            }
            else
            {
                descriptors = descriptorsToken as JArray ?? throw new FormatException(
                    "dotLottie v2 manifest property 'stateMachines' must be an array.");
            }

            var ids = new HashSet<string>(StringComparer.Ordinal);
            var names = new HashSet<string>(StringComparer.Ordinal);
            var declaredPaths = new HashSet<string>(StringComparer.Ordinal);
            var result = new LottieContainerStateMachine[descriptors.Count];
            for (var index = 0; index < descriptors.Count; index++)
            {
                ThrowIfCancelled(
                    cancellation,
                    ProgressBetween(0.58f, 0.6f, index, Math.Max(1, descriptors.Count)),
                    "Reading dotLottie v2 state-machine declarations");
                JObject descriptor = descriptors[index] as JObject ?? throw new FormatException(
                    $"dotLottie manifest state machine at index {index} must be an object.");
                RejectUnknownProperties(
                    descriptor,
                    new[] { "id", "name" },
                    $"dotLottie manifest state machine at index {index}");

                JToken idToken = descriptor["id"];
                if (idToken == null || idToken.Type != JTokenType.String)
                {
                    throw new FormatException(
                        $"dotLottie manifest state machine at index {index} requires a string 'id'.");
                }
                string id = idToken.Value<string>();
                if (!IsSafeAnimationId(id))
                {
                    throw new FormatException(
                        $"dotLottie manifest state-machine id '{id}' is not a safe filename identifier.");
                }
                if (!ids.Add(id))
                {
                    throw new FormatException(
                        $"dotLottie manifest contains duplicate state-machine id '{id}'.");
                }

                string displayName = null;
                JToken nameToken = descriptor["name"];
                if (nameToken != null && nameToken.Type != JTokenType.Null)
                {
                    if (nameToken.Type != JTokenType.String)
                    {
                        throw new FormatException(
                            $"dotLottie manifest state machine '{id}' property 'name' must be a string.");
                    }
                    displayName = nameToken.Value<string>();
                    if (!IsSafeDisplayName(displayName))
                    {
                        throw new FormatException(
                            $"dotLottie manifest state machine '{id}' has an invalid display name.");
                    }
                    if (!names.Add(displayName))
                    {
                        throw new FormatException(
                            $"dotLottie manifest contains duplicate state-machine name '{displayName}'.");
                    }
                }

                string path = "s/" + id + ".json";
                declaredPaths.Add(path);
                if (!entries.TryGetValue(path, out ZipArchiveEntry stateMachineEntry) ||
                    IsDirectoryEntry(stateMachineEntry))
                {
                    throw new FormatException(
                        $"dotLottie state machine '{id}' is missing required ZIP entry '{path}'.");
                }
                byte[] jsonUtf8 = ReadEntry(
                    stateMachineEntry,
                    cancellation,
                    ProgressBetween(0.58f, 0.6f, index, Math.Max(1, descriptors.Count)),
                    ProgressBetween(0.58f, 0.6f, index + 1, Math.Max(1, descriptors.Count)),
                    $"Reading dotLottie state machine '{id}'");
                ValidateStrictUtf8(jsonUtf8, $"dotLottie state machine '{id}' entry '{path}'");
                result[index] = new LottieContainerStateMachine(
                    id,
                    displayName,
                    path,
                    jsonUtf8);
            }

            foreach (KeyValuePair<string, ZipArchiveEntry> entry in entries)
            {
                if (!IsDirectoryEntry(entry.Value) &&
                    entry.Key.StartsWith("s/", StringComparison.Ordinal) &&
                    !declaredPaths.Contains(entry.Key))
                {
                    throw new FormatException(
                        $"dotLottie ZIP contains undeclared state-machine entry '{entry.Key}'.");
                }
            }

            JToken initialToken = manifest["initial"];
            if (initialToken != null && initialToken.Type != JTokenType.Null)
            {
                JObject initial = initialToken as JObject ?? throw new FormatException(
                    "dotLottie v2 manifest property 'initial' must be an object.");
                JToken stateMachineToken = initial["stateMachine"];
                if (stateMachineToken != null && stateMachineToken.Type != JTokenType.Null)
                {
                    if (stateMachineToken.Type != JTokenType.String ||
                        string.IsNullOrWhiteSpace(stateMachineToken.Value<string>()))
                    {
                        throw new FormatException(
                            "dotLottie manifest property 'initial.stateMachine' must be a non-empty string.");
                    }
                    initialStateMachineId = stateMachineToken.Value<string>();
                    if (!ids.Contains(initialStateMachineId))
                    {
                        throw new FormatException(
                            $"dotLottie manifest initial state machine '{initialStateMachineId}' " +
                            "is not declared in 'stateMachines'.");
                    }
                }
            }

            ThrowIfCancelled(cancellation, 0.6f, "Prepared dotLottie v2 state machines");
            return result;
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
            Dictionary<string, HashSet<string>> references,
            Func<float, string, bool> cancellation,
            float progressStart,
            float progressEnd)
        {
            JArray assets = animation["assets"] as JArray;
            if (assets == null)
                return;

            for (var index = 0; index < assets.Count; index++)
            {
                if ((index & 127) == 0)
                {
                    ThrowIfCancelled(
                        cancellation,
                        ProgressBetween(progressStart, progressEnd, index, assets.Count),
                        $"Scanning dotLottie image references for '{animationId}'");
                }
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
            ThrowIfCancelled(
                cancellation,
                progressEnd,
                $"Scanned dotLottie image references for '{animationId}'");
        }

        private static void CollectFontReferences(
            JObject animation,
            string animationId,
            string fontDirectory,
            Dictionary<string, ZipArchiveEntry> entries,
            Dictionary<string, HashSet<string>> references,
            Func<float, string, bool> cancellation,
            float progressStart,
            float progressEnd)
        {
            JObject fonts = animation["fonts"] as JObject;
            JArray list = fonts?["list"] as JArray;
            if (list == null)
                return;

            for (var index = 0; index < list.Count; index++)
            {
                if ((index & 127) == 0)
                {
                    ThrowIfCancelled(
                        cancellation,
                        ProgressBetween(progressStart, progressEnd, index, list.Count),
                        $"Scanning dotLottie font references for '{animationId}'");
                }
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
            ThrowIfCancelled(
                cancellation,
                progressEnd,
                $"Scanned dotLottie font references for '{animationId}'");
        }

        private static LottieContainerResource[] ReadResources(
            Dictionary<string, ZipArchiveEntry> entries,
            string directory,
            string kind,
            Dictionary<string, HashSet<string>> references,
            Dictionary<string, string> declaredIdsByPath,
            bool trimJsonExtension,
            Func<float, string, bool> cancellation,
            float progressStart,
            float progressEnd)
        {
            var paths = new List<string>();
            var entryIndex = 0;
            foreach (KeyValuePair<string, ZipArchiveEntry> pair in entries)
            {
                ThrowIfCancelled(
                    cancellation,
                    ProgressBetween(
                        progressStart,
                        progressStart + (progressEnd - progressStart) * 0.15f,
                        entryIndex,
                        entries.Count),
                    $"Indexing dotLottie {kind} resources");
                if (!IsDirectoryEntry(pair.Value) &&
                    pair.Key.Length > directory.Length &&
                    pair.Key.StartsWith(directory, StringComparison.Ordinal))
                {
                    paths.Add(pair.Key);
                }
                entryIndex++;
            }
            paths.Sort(StringComparer.Ordinal);

            var resources = new LottieContainerResource[paths.Count];
            var resourceIds = new HashSet<string>(StringComparer.Ordinal);
            for (var index = 0; index < paths.Count; index++)
            {
                float resourceStart = ProgressBetween(
                    progressStart + (progressEnd - progressStart) * 0.15f,
                    progressEnd,
                    index,
                    Math.Max(1, paths.Count));
                float resourceEnd = ProgressBetween(
                    progressStart + (progressEnd - progressStart) * 0.15f,
                    progressEnd,
                    index + 1,
                    Math.Max(1, paths.Count));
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
                    ReadEntry(
                        entries[path],
                        cancellation,
                        resourceStart,
                        resourceEnd,
                        $"Reading dotLottie {kind} resource '{path}'"),
                    animationIds);
            }

            ThrowIfCancelled(
                cancellation,
                progressEnd,
                $"Prepared dotLottie {kind} resources");
            return resources;
        }

        private static LottieContainerResource[] CompleteEmptyResourcePhase(
            Func<float, string, bool> cancellation,
            float progress)
        {
            ThrowIfCancelled(cancellation, progress, "Prepared dotLottie font resources");
            return Array.Empty<LottieContainerResource>();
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

        private static byte[] ReadEntry(
            ZipArchiveEntry entry,
            Func<float, string, bool> cancellation,
            float progressStart,
            float progressEnd,
            string stage)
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
                        (int)entry.Length,
                        cancellation,
                        progressStart,
                        progressEnd,
                        stage);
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
            int initialCapacity = 0,
            Func<float, string, bool> cancellation = null,
            float progressStart = 0f,
            float progressEnd = 1f,
            string stage = "Reading the Lottie container payload")
        {
            var buffer = new byte[81920];
            using (var output = initialCapacity > 0
                ? new MemoryStream(initialCapacity)
                : new MemoryStream())
            {
                while (true)
                {
                    ThrowIfCancelled(
                        cancellation,
                        ProgressBetween(
                            progressStart,
                            progressEnd,
                            output.Length,
                            maximumBytes),
                        stage);
                    int read = input.Read(buffer, 0, buffer.Length);
                    if (read == 0)
                    {
                        ThrowIfCancelled(cancellation, progressEnd, stage);
                        return output.ToArray();
                    }
                    if (output.Length > maximumBytes - read)
                        throw new FormatException(limitMessage);
                    output.Write(buffer, 0, read);
                }
            }
        }

        private static JObject ParseLottieObject(
            byte[] jsonUtf8,
            string context,
            Func<float, string, bool> cancellation,
            float progressStart,
            float progressEnd)
        {
            JObject root = ParseObject(
                jsonUtf8,
                context,
                cancellation,
                progressStart,
                progressEnd);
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

        private static JObject ParseObject(
            byte[] jsonUtf8,
            string context,
            Func<float, string, bool> cancellation,
            float progressStart,
            float progressEnd)
        {
            try
            {
                using (var input = new MemoryStream(jsonUtf8, false))
                using (var decoded = new StreamReader(
                           input,
                           StrictUtf8,
                           true,
                           4096,
                           false))
                using (var text = new CancellationTextReader(
                           decoded,
                           consumed => ThrowIfCancelled(
                               cancellation,
                               ProgressBetween(
                                   progressStart,
                                   progressEnd,
                                   consumed,
                                   jsonUtf8.LongLength),
                               $"Parsing {context}")))
                using (var reader = new JsonTextReader(text))
                {
                    JToken token = JToken.ReadFrom(reader);
                    if (reader.Read())
                        throw new FormatException($"{context} contains multiple root values.");
                    if (token is not JObject root)
                        throw new FormatException($"{context} must contain a JSON object at its root.");
                    ThrowIfCancelled(cancellation, progressEnd, $"Parsed {context}");
                    return root;
                }
            }
            catch (JsonReaderException exception)
            {
                throw new FormatException($"{context} is malformed JSON: {exception.Message}", exception);
            }
            catch (DecoderFallbackException exception)
            {
                throw new FormatException($"{context} is not valid UTF-8.", exception);
            }
        }

        private static void ValidateStrictUtf8(byte[] jsonUtf8, string context)
        {
            try
            {
                StrictUtf8.GetString(jsonUtf8);
            }
            catch (DecoderFallbackException exception)
            {
                throw new FormatException($"{context} is not valid UTF-8.", exception);
            }
        }

        private static void RejectUnknownProperties(
            JObject item,
            string[] allowed,
            string context)
        {
            foreach (JProperty property in item.Properties())
            {
                var accepted = false;
                for (var index = 0; index < allowed.Length; index++)
                {
                    if (string.Equals(property.Name, allowed[index], StringComparison.Ordinal))
                    {
                        accepted = true;
                        break;
                    }
                }
                if (!accepted)
                    throw new FormatException($"{context} has unknown property '{property.Name}'.");
            }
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

        private static bool IsSafeDisplayName(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length > 256)
                return false;
            for (var index = 0; index < value.Length; index++)
            {
                if (char.IsControl(value[index]))
                    return false;
            }
            return true;
        }

        private static float ProgressBetween(
            float start,
            float end,
            long completed,
            long total)
        {
            if (total <= 0L)
                return end;
            double ratio = Math.Max(0d, Math.Min(1d, completed / (double)total));
            return start + (end - start) * (float)ratio;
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
                throw new OperationCanceledException("Lottie container preparation was cancelled.");
            }
        }

        private sealed class CancellationTextReader : TextReader
        {
            private readonly TextReader source;
            private readonly Action<long> progress;
            private long consumed;

            internal CancellationTextReader(TextReader source, Action<long> progress)
            {
                this.source = source ?? throw new ArgumentNullException(nameof(source));
                this.progress = progress;
            }

            public override int Peek()
            {
                return source.Peek();
            }

            public override int Read()
            {
                int value = source.Read();
                if (value >= 0)
                    Report(1);
                return value;
            }

            public override int Read(char[] buffer, int index, int count)
            {
                int read = source.Read(buffer, index, count);
                Report(read);
                return read;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                    source.Dispose();
                base.Dispose(disposing);
            }

            private void Report(int read)
            {
                if (read <= 0)
                    return;
                consumed += read;
                progress?.Invoke(consumed);
            }
        }
    }
}
