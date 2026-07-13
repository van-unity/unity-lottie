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
    internal readonly struct LottieContainerAnimation
    {
        internal string Id { get; }
        internal byte[] JsonUtf8 { get; }

        internal LottieContainerAnimation(string id, byte[] jsonUtf8)
        {
            Id = id;
            JsonUtf8 = CloneBytes(jsonUtf8);
        }

        private static byte[] CloneBytes(byte[] source)
        {
            var copy = new byte[source.Length];
            Buffer.BlockCopy(source, 0, copy, 0, source.Length);
            return copy;
        }
    }

    internal sealed class LottieContainerContent
    {
        private readonly LottieContainerAnimation[] animations;

        internal string DefaultAnimationId { get; }
        internal IReadOnlyList<LottieContainerAnimation> Animations => animations;

        internal LottieContainerContent(
            string defaultAnimationId,
            LottieContainerAnimation[] animations)
        {
            DefaultAnimationId = defaultAnimationId;
            this.animations = animations;
        }
    }

    internal static class LottieContainer
    {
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
                using (var output = new MemoryStream())
                {
                    gzip.CopyTo(output);
                    jsonUtf8 = output.ToArray();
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
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                if (!IsSafeArchivePath(entry.FullName))
                {
                    throw new FormatException(
                        $"dotLottie ZIP entry '{entry.FullName}' uses an unsafe path.");
                }

                if (entries.ContainsKey(entry.FullName))
                {
                    throw new FormatException(
                        $"dotLottie ZIP contains duplicate entry '{entry.FullName}'.");
                }

                entries.Add(entry.FullName, entry);
            }

            if (!entries.TryGetValue("manifest.json", out ZipArchiveEntry manifestEntry))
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
                if (!entries.TryGetValue(entryPath, out ZipArchiveEntry animationEntry))
                {
                    throw new FormatException(
                        $"dotLottie animation '{id}' is missing required ZIP entry '{entryPath}'.");
                }

                byte[] animationJson = RemoveUtf8Bom(ReadEntry(animationEntry));
                ParseLottieObject(animationJson, $"dotLottie animation entry '{entryPath}'");
                animations[index] = new LottieContainerAnimation(id, animationJson);
            }

            string defaultAnimationId = ReadDefaultAnimationId(manifest, version, animations[0].Id);
            if (!ids.Contains(defaultAnimationId))
            {
                throw new FormatException(
                    $"dotLottie manifest default animation '{defaultAnimationId}' is not declared in 'animations'.");
            }

            return new LottieContainerContent(defaultAnimationId, animations);
        }

        private static string ReadManifestVersion(JObject manifest)
        {
            JToken versionToken = manifest["version"];
            if (versionToken == null || versionToken.Type != JTokenType.String)
                throw new FormatException("dotLottie manifest property 'version' must be string '1' or '2'.");

            string version = versionToken.Value<string>();
            if (version != "1" && version != "2")
            {
                throw new FormatException(
                    $"dotLottie manifest version '{version}' is unsupported; expected '1' or '2'.");
            }

            return version;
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
            if (entry.Length > int.MaxValue)
                throw new FormatException($"dotLottie ZIP entry '{entry.FullName}' is too large to import.");

            try
            {
                using (Stream input = entry.Open())
                using (var output = new MemoryStream((int)entry.Length))
                {
                    input.CopyTo(output);
                    return output.ToArray();
                }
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

        private static bool IsSafeArchivePath(string path)
        {
            if (string.IsNullOrEmpty(path) || path[0] == '/' ||
                path.IndexOf('\\') >= 0 || path.IndexOf(':') >= 0 || path.IndexOf('\0') >= 0)
            {
                return false;
            }

            string trimmed = path.EndsWith("/", StringComparison.Ordinal)
                ? path.Substring(0, path.Length - 1)
                : path;
            if (trimmed.Length == 0)
                return false;

            string[] segments = trimmed.Split('/');
            foreach (string segment in segments)
            {
                if (segment.Length == 0 || segment == "." || segment == "..")
                    return false;
            }

            return true;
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
