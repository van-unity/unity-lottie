using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using Newtonsoft.Json.Linq;

namespace BabyCheese.Lottie.Editor
{
    internal static class LottieOptimizationExporter
    {
        private static readonly DateTimeOffset DeterministicZipTimestamp =
            new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        internal static byte[] Build(
            string extension,
            byte[] originalSource,
            IReadOnlyDictionary<string, byte[]> optimizedAnimations)
        {
            if (originalSource == null)
                throw new ArgumentNullException(nameof(originalSource));
            if (optimizedAnimations == null)
                throw new ArgumentNullException(nameof(optimizedAnimations));

            string normalizedExtension = NormalizeExtension(extension);
            LottieContainerContent original =
                LottieContainer.Read(normalizedExtension, originalSource);
            Dictionary<string, byte[]> replacements = PrepareReplacements(
                original,
                optimizedAnimations,
                out bool hasChanges);
            if (!hasChanges)
                return CloneBytes(originalSource);

            byte[] exported;
            switch (normalizedExtension)
            {
                case ".json":
                    exported = CloneBytes(replacements[original.Animations[0].Id]);
                    break;
                case ".tgs":
                    exported = BuildTgs(replacements[original.Animations[0].Id]);
                    break;
                case ".lottie":
                    exported = BuildDotLottie(originalSource, original, replacements);
                    break;
                default:
                    throw new FormatException(
                        $"Unsupported Lottie container extension '{normalizedExtension}'. " +
                        "Expected .json, .tgs, or .lottie.");
            }

            LottieContainerContent validated =
                LottieContainer.Read(normalizedExtension, exported);
            ValidateContainerIdentity(original, validated, replacements);
            return exported;
        }

        internal static void Export(
            string extension,
            byte[] originalSource,
            IReadOnlyDictionary<string, byte[]> optimizedAnimations,
            string destinationPath,
            byte[] expectedExistingBytes)
        {
            string normalizedExtension = NormalizeExtension(extension);
            string destination = ValidateDestinationPath(
                normalizedExtension,
                destinationPath);
            bool destinationExists = File.Exists(destination);
            if (destinationExists && expectedExistingBytes == null)
            {
                throw new IOException(
                    $"Export destination '{destination}' already exists. " +
                    "Explicit overwrite confirmation is required.");
            }
            if (!destinationExists && expectedExistingBytes != null)
            {
                throw new IOException(
                    $"Export destination '{destination}' disappeared after overwrite was confirmed. " +
                    "The optimized candidate was not committed.");
            }

            byte[] exported = Build(
                normalizedExtension,
                originalSource,
                optimizedAnimations);
            string temporaryPath = Path.Combine(
                Path.GetDirectoryName(destination),
                $".{Path.GetFileName(destination)}.{Guid.NewGuid():N}.tmp");
            try
            {
                using (var output = new FileStream(
                           temporaryPath,
                           FileMode.CreateNew,
                           FileAccess.Write,
                           FileShare.None))
                {
                    output.Write(exported, 0, exported.Length);
                    output.Flush(true);
                }

                byte[] written = File.ReadAllBytes(temporaryPath);
                if (!BytesEqual(exported, written))
                    throw new IOException("The temporary export did not match the validated bytes.");
                LottieContainer.Read(normalizedExtension, written);

                if (expectedExistingBytes != null)
                {
                    if (!File.Exists(destination))
                    {
                        throw new IOException(
                            $"Export destination '{destination}' disappeared while exporting. " +
                            "The optimized candidate was not committed.");
                    }
                    string displacedPath = Path.Combine(
                        Path.GetDirectoryName(destination),
                        $".{Path.GetFileName(destination)}.{Guid.NewGuid():N}.displaced");
                    File.Replace(temporaryPath, destination, displacedPath);
                    temporaryPath = null;
                    bool restorationAttempted = false;
                    try
                    {
                        byte[] displacedBytes = File.ReadAllBytes(displacedPath);
                        if (!BytesEqual(expectedExistingBytes, displacedBytes))
                        {
                            restorationAttempted = true;
                            RestoreDisplacedDestination(
                                destination,
                                displacedPath,
                                exported,
                                "The destination changed after overwrite confirmation");
                            throw new IOException(
                                "The export destination changed after overwrite confirmation. " +
                                "The concurrent replacement was restored byte-for-byte.");
                        }

                        File.Delete(displacedPath);
                    }
                    catch (Exception postReplaceFailure)
                    {
                        if (!restorationAttempted && File.Exists(displacedPath))
                        {
                            try
                            {
                                RestoreDisplacedDestination(
                                    destination,
                                    displacedPath,
                                    exported,
                                    "The export failed after atomically displacing the prior destination");
                            }
                            catch (Exception restoreFailure)
                            {
                                throw new InvalidOperationException(
                                    "The export failed after atomic replacement, and automatic " +
                                    "recovery could not complete. " + restoreFailure.Message,
                                    new AggregateException(postReplaceFailure, restoreFailure));
                            }
                            throw new IOException(
                                "The export failed after atomic replacement. The exact displaced " +
                                "destination was restored and the candidate was not retained. Cause: " +
                                postReplaceFailure.Message,
                                postReplaceFailure);
                        }
                        throw;
                    }
                }
                else
                {
                    File.Move(temporaryPath, destination);
                    temporaryPath = null;
                }
            }
            finally
            {
                if (temporaryPath != null && File.Exists(temporaryPath))
                    File.Delete(temporaryPath);
            }
        }

        private static void RestoreDisplacedDestination(
            string destination,
            string displacedPath,
            byte[] expectedCandidateBytes,
            string reason)
        {
            if (!File.Exists(destination))
            {
                throw new IOException(
                    reason + ". The candidate destination disappeared; the exact displaced " +
                    $"destination remains at '{displacedPath}'.");
            }

            string currentRecoveryPath = Path.Combine(
                Path.GetDirectoryName(destination),
                $".{Path.GetFileName(destination)}.{Guid.NewGuid():N}.current-recovery");
            File.Move(destination, currentRecoveryPath);
            byte[] currentBytes;
            try
            {
                currentBytes = File.ReadAllBytes(currentRecoveryPath);
            }
            catch (Exception readFailure)
            {
                try
                {
                    File.Move(currentRecoveryPath, destination);
                    currentRecoveryPath = null;
                }
                catch (Exception restoreFailure)
                {
                    throw new IOException(
                        reason + ". The current destination could not be inspected or restored. " +
                        $"Its bytes remain at '{currentRecoveryPath}', and the exact displaced " +
                        $"destination remains at '{displacedPath}'.",
                        new AggregateException(readFailure, restoreFailure));
                }
                throw new IOException(
                    reason + ". The current destination could not be inspected, so it was " +
                    "restored without changing the displaced recovery.",
                    readFailure);
            }

            if (!BytesEqual(currentBytes, expectedCandidateBytes))
            {
                try
                {
                    File.Move(currentRecoveryPath, destination);
                    currentRecoveryPath = null;
                }
                catch (Exception restoreFailure) when (
                    restoreFailure is IOException ||
                    restoreFailure is UnauthorizedAccessException)
                {
                    throw new IOException(
                        reason + ". A newer writer changed the destination again and was not " +
                        $"overwritten. Its displaced bytes remain at '{currentRecoveryPath}', " +
                        $"and the earlier displaced destination remains at '{displacedPath}'.",
                        restoreFailure);
                }
                throw new IOException(
                    reason + ". A newer writer changed the destination again; its exact bytes " +
                    "were restored and the earlier displaced destination remains in recovery at '" +
                    displacedPath + "'.");
            }

            try
            {
                File.Move(displacedPath, destination);
            }
            catch (Exception restoreFailure) when (
                restoreFailure is IOException ||
                restoreFailure is UnauthorizedAccessException)
            {
                throw new IOException(
                    reason + ". The exact displaced destination could not be restored. The " +
                    $"optimizer candidate remains at '{currentRecoveryPath}', the displaced " +
                    $"destination remains at '{displacedPath}', and any newer destination was " +
                    "left untouched.",
                    restoreFailure);
            }

            try
            {
                File.Delete(currentRecoveryPath);
            }
            catch (Exception cleanupFailure) when (
                cleanupFailure is IOException ||
                cleanupFailure is UnauthorizedAccessException)
            {
                throw new IOException(
                    reason + ". The exact displaced destination was restored, but the optimizer " +
                    $"candidate recovery remains at '{currentRecoveryPath}'.",
                    cleanupFailure);
            }
        }

        internal static void RollbackCommittedExport(
            string destinationPath,
            byte[] committedBytes,
            byte[] previousBytes)
        {
            if (string.IsNullOrWhiteSpace(destinationPath))
            {
                throw new ArgumentException(
                    "An export rollback destination path is required.",
                    nameof(destinationPath));
            }
            if (committedBytes == null)
                throw new ArgumentNullException(nameof(committedBytes));

            string destination = Path.GetFullPath(destinationPath);
            string directory = Path.GetDirectoryName(destination);
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
            {
                throw new DirectoryNotFoundException(
                    $"Export rollback directory '{directory}' does not exist.");
            }
            if (!File.Exists(destination))
            {
                throw new IOException(
                    $"Export destination '{destination}' disappeared before rollback. " +
                    "No file was recreated because ownership could not be established.");
            }

            string quarantinePath = Path.Combine(
                directory,
                $".{Path.GetFileName(destination)}.{Guid.NewGuid():N}.rollback");
            string restorePath = null;
            if (previousBytes != null)
            {
                restorePath = Path.Combine(
                    directory,
                    $".{Path.GetFileName(destination)}.{Guid.NewGuid():N}.restore");
                try
                {
                    using (var output = new FileStream(
                               restorePath,
                               FileMode.CreateNew,
                               FileAccess.Write,
                               FileShare.None))
                    {
                        output.Write(previousBytes, 0, previousBytes.Length);
                        output.Flush(true);
                    }
                    if (!BytesEqual(previousBytes, File.ReadAllBytes(restorePath)))
                    {
                        throw new IOException(
                            "The temporary rollback file did not match the prior bytes.");
                    }
                }
                catch
                {
                    if (File.Exists(restorePath))
                        File.Delete(restorePath);
                    throw;
                }
            }

            File.Move(destination, quarantinePath);
            byte[] displacedBytes;
            try
            {
                displacedBytes = File.ReadAllBytes(quarantinePath);
            }
            catch (Exception readFailure)
            {
                try
                {
                    File.Move(quarantinePath, destination);
                    quarantinePath = null;
                }
                catch (Exception restoreFailure)
                {
                    throw new IOException(
                        "The committed destination could not be inspected or restored. Its exact " +
                        $"bytes remain at '{quarantinePath}'" +
                        (restorePath == null
                            ? "."
                            : $", and the prior-byte recovery remains at '{restorePath}'."),
                        new AggregateException(readFailure, restoreFailure));
                }
                if (restorePath != null && File.Exists(restorePath))
                    File.Delete(restorePath);
                throw new IOException(
                    "The committed destination could not be inspected, so its exact bytes were " +
                    "restored without applying the prior snapshot.",
                    readFailure);
            }

            if (!BytesEqual(displacedBytes, committedBytes))
            {
                try
                {
                    File.Move(quarantinePath, destination);
                    quarantinePath = null;
                }
                catch (Exception restoreFailure) when (
                    restoreFailure is IOException ||
                    restoreFailure is UnauthorizedAccessException)
                {
                    throw new IOException(
                        "The export destination changed after commit. A newer destination was " +
                        $"left untouched, the displaced bytes remain at '{quarantinePath}'" +
                        (restorePath == null
                            ? "."
                            : $", and the prior-byte recovery remains at '{restorePath}'."),
                        restoreFailure);
                }
                if (restorePath != null && File.Exists(restorePath))
                    File.Delete(restorePath);
                throw new IOException(
                    "The export destination changed after commit. The newer destination was " +
                    "restored byte-for-byte and the prior destination was not overwritten.");
            }

            if (previousBytes == null)
            {
                try
                {
                    File.Delete(quarantinePath);
                }
                catch (Exception removalFailure)
                {
                    throw new IOException(
                        "The committed candidate could not be removed during rollback. It remains " +
                        $"at the recovery path '{quarantinePath}'.",
                        removalFailure);
                }
                return;
            }

            try
            {
                File.Move(restorePath, destination);
                restorePath = null;
            }
            catch (Exception restoreFailure) when (
                restoreFailure is IOException ||
                restoreFailure is UnauthorizedAccessException)
            {
                throw new IOException(
                    "The prior destination could not be atomically restored. The optimizer's " +
                    $"candidate remains at '{quarantinePath}', the prior-byte recovery remains " +
                    $"at '{restorePath}', and any newer destination was left untouched.",
                    restoreFailure);
            }

            try
            {
                File.Delete(quarantinePath);
            }
            catch (Exception cleanupFailure) when (
                cleanupFailure is IOException ||
                cleanupFailure is UnauthorizedAccessException)
            {
                throw new IOException(
                    "The prior destination was restored, but the optimizer's committed candidate " +
                    $"recovery remains at '{quarantinePath}'.",
                    cleanupFailure);
            }
        }

        internal static void EnsureCommittedExportMatches(
            string destinationPath,
            byte[] committedBytes)
        {
            if (string.IsNullOrWhiteSpace(destinationPath))
            {
                throw new ArgumentException(
                    "An export destination path is required.",
                    nameof(destinationPath));
            }
            if (committedBytes == null)
                throw new ArgumentNullException(nameof(committedBytes));

            string destination = Path.GetFullPath(destinationPath);
            if (!File.Exists(destination) ||
                !BytesEqual(committedBytes, File.ReadAllBytes(destination)))
            {
                throw new IOException(
                    "The export destination changed after the validated candidate was committed. " +
                    "The replacement will not be accepted as optimizer output.");
            }
        }

        private static Dictionary<string, byte[]> PrepareReplacements(
            LottieContainerContent original,
            IReadOnlyDictionary<string, byte[]> optimizedAnimations,
            out bool hasChanges)
        {
            var originalsById = new Dictionary<string, LottieContainerAnimation>(
                original.Animations.Count,
                StringComparer.Ordinal);
            for (var index = 0; index < original.Animations.Count; index++)
            {
                LottieContainerAnimation animation = original.Animations[index];
                originalsById.Add(animation.Id, animation);
            }

            var replacements = new Dictionary<string, byte[]>(
                optimizedAnimations.Count,
                StringComparer.Ordinal);
            hasChanges = false;
            foreach (KeyValuePair<string, byte[]> pair in optimizedAnimations)
            {
                if (pair.Key == null || !originalsById.TryGetValue(
                        pair.Key,
                        out LottieContainerAnimation originalAnimation))
                {
                    throw new ArgumentException(
                        $"Optimized animation id '{pair.Key ?? "<null>"}' is not present in the source container.",
                        nameof(optimizedAnimations));
                }
                if (pair.Value == null || pair.Value.Length == 0)
                {
                    throw new ArgumentException(
                        $"Optimized animation '{pair.Key}' has no JSON payload.",
                        nameof(optimizedAnimations));
                }

                byte[] normalizedJson;
                try
                {
                    LottieContainerContent candidate = LottieContainer.Read(".json", pair.Value);
                    normalizedJson = CloneBytes(candidate.Animations[0].JsonUtf8);
                }
                catch (FormatException exception)
                {
                    throw new FormatException(
                        $"Optimized animation '{pair.Key}' is not valid Lottie JSON: {exception.Message}",
                        exception);
                }

                replacements.Add(pair.Key, normalizedJson);
                hasChanges |= !BytesEqual(originalAnimation.JsonUtf8, normalizedJson);
            }

            return replacements;
        }

        private static byte[] BuildTgs(byte[] jsonUtf8)
        {
            byte[] result;
            using (var output = new MemoryStream())
            {
                using (var gzip = new GZipStream(
                           output,
                           CompressionLevel.Optimal,
                           true))
                {
                    gzip.Write(jsonUtf8, 0, jsonUtf8.Length);
                }
                result = output.ToArray();
            }

            if (result.Length < 10 || result[0] != 0x1f || result[1] != 0x8b ||
                result[2] != 0x08)
            {
                throw new InvalidOperationException(
                    "The platform gzip encoder did not produce a standard gzip header.");
            }
            Array.Clear(result, 4, 4);
            result[8] = 0;
            result[9] = 0xff;
            return result;
        }

        private static byte[] BuildDotLottie(
            byte[] originalSource,
            LottieContainerContent original,
            Dictionary<string, byte[]> replacements)
        {
            using (var sourceStream = new MemoryStream(originalSource, false))
            using (var sourceArchive = new ZipArchive(
                       sourceStream,
                       ZipArchiveMode.Read,
                       false))
            using (var output = new MemoryStream())
            {
                string animationDirectory = ReadAnimationDirectory(sourceArchive);
                var replacementsByPath = new Dictionary<string, byte[]>(
                    replacements.Count,
                    StringComparer.Ordinal);
                for (var index = 0; index < original.Animations.Count; index++)
                {
                    LottieContainerAnimation animation = original.Animations[index];
                    if (replacements.TryGetValue(animation.Id, out byte[] replacement))
                    {
                        replacementsByPath.Add(
                            animationDirectory + animation.Id + ".json",
                            replacement);
                    }
                }

                using (var destinationArchive = new ZipArchive(
                           output,
                           ZipArchiveMode.Create,
                           true))
                {
                    foreach (ZipArchiveEntry sourceEntry in sourceArchive.Entries)
                    {
                        bool isDirectory = sourceEntry.FullName.EndsWith(
                            "/",
                            StringComparison.Ordinal);
                        CompressionLevel compression = isDirectory || sourceEntry.Length == 0
                            ? CompressionLevel.NoCompression
                            : CompressionLevel.Optimal;
                        ZipArchiveEntry destinationEntry = destinationArchive.CreateEntry(
                            sourceEntry.FullName,
                            compression);
                        destinationEntry.LastWriteTime = DeterministicZipTimestamp;
                        destinationEntry.ExternalAttributes = sourceEntry.ExternalAttributes;

                        using (Stream destinationEntryStream = destinationEntry.Open())
                        {
                            if (replacementsByPath.TryGetValue(
                                    sourceEntry.FullName,
                                    out byte[] replacement))
                            {
                                destinationEntryStream.Write(
                                    replacement,
                                    0,
                                    replacement.Length);
                            }
                            else if (!isDirectory)
                            {
                                using (Stream sourceEntryStream = sourceEntry.Open())
                                    sourceEntryStream.CopyTo(destinationEntryStream);
                            }
                        }
                    }
                }
                return output.ToArray();
            }
        }

        private static string ReadAnimationDirectory(ZipArchive sourceArchive)
        {
            ZipArchiveEntry manifestEntry = null;
            foreach (ZipArchiveEntry entry in sourceArchive.Entries)
            {
                if (string.Equals(entry.FullName, "manifest.json", StringComparison.Ordinal))
                {
                    manifestEntry = entry;
                    break;
                }
            }
            if (manifestEntry == null)
                throw new FormatException("dotLottie ZIP is missing root entry 'manifest.json'.");

            JObject manifest;
            using (Stream input = manifestEntry.Open())
            using (var reader = new StreamReader(
                       input,
                       StrictUtf8,
                       true,
                       1024,
                       false))
            {
                manifest = JObject.Parse(reader.ReadToEnd());
            }
            return string.Equals(
                manifest["version"]?.Value<string>(),
                "2",
                StringComparison.Ordinal)
                ? "a/"
                : "animations/";
        }

        private static void ValidateContainerIdentity(
            LottieContainerContent original,
            LottieContainerContent exported,
            Dictionary<string, byte[]> replacements)
        {
            if (!string.Equals(
                    original.DefaultAnimationId,
                    exported.DefaultAnimationId,
                    StringComparison.Ordinal) ||
                original.Animations.Count != exported.Animations.Count)
            {
                throw new InvalidOperationException(
                    "Export validation changed the container animation selection or count.");
            }

            for (var index = 0; index < original.Animations.Count; index++)
            {
                LottieContainerAnimation before = original.Animations[index];
                LottieContainerAnimation after = exported.Animations[index];
                if (!string.Equals(before.Id, after.Id, StringComparison.Ordinal) ||
                    !string.Equals(
                        before.InitialThemeId,
                        after.InitialThemeId,
                        StringComparison.Ordinal) ||
                    !StringsEqual(before.ThemeIds, after.ThemeIds))
                {
                    throw new InvalidOperationException(
                        $"Export validation changed manifest metadata for animation '{before.Id}'.");
                }

                byte[] expected = replacements.TryGetValue(before.Id, out byte[] replacement)
                    ? replacement
                    : before.JsonUtf8;
                if (!BytesEqual(expected, after.JsonUtf8))
                {
                    throw new InvalidOperationException(
                        $"Export validation did not retain the expected JSON for animation '{before.Id}'.");
                }
            }
        }

        private static string ValidateDestinationPath(
            string normalizedExtension,
            string destinationPath)
        {
            if (string.IsNullOrWhiteSpace(destinationPath))
                throw new ArgumentException("An export destination path is required.", nameof(destinationPath));

            string destination = Path.GetFullPath(destinationPath);
            if (!string.Equals(
                    Path.GetExtension(destination),
                    normalizedExtension,
                    StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException(
                    $"Export destination must keep the source '{normalizedExtension}' extension.",
                    nameof(destinationPath));
            }

            string directory = Path.GetDirectoryName(destination);
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
            {
                throw new DirectoryNotFoundException(
                    $"Export destination directory '{directory}' does not exist.");
            }
            return destination;
        }

        private static string NormalizeExtension(string extension)
        {
            if (string.IsNullOrWhiteSpace(extension))
                throw new FormatException("A Lottie container extension is required.");

            string normalized = extension.Trim();
            if (normalized[0] != '.')
                normalized = "." + normalized;
            normalized = normalized.ToLowerInvariant();
            if (normalized != ".json" && normalized != ".tgs" &&
                normalized != ".lottie")
            {
                throw new FormatException(
                    $"Unsupported Lottie container extension '{normalized}'. " +
                    "Expected .json, .tgs, or .lottie.");
            }
            return normalized;
        }

        private static bool StringsEqual(
            IReadOnlyList<string> left,
            IReadOnlyList<string> right)
        {
            if (left.Count != right.Count)
                return false;
            for (var index = 0; index < left.Count; index++)
            {
                if (!string.Equals(left[index], right[index], StringComparison.Ordinal))
                    return false;
            }
            return true;
        }

        private static bool BytesEqual(byte[] left, byte[] right)
        {
            if (ReferenceEquals(left, right))
                return true;
            if (left == null || right == null || left.Length != right.Length)
                return false;
            for (var index = 0; index < left.Length; index++)
            {
                if (left[index] != right[index])
                    return false;
            }
            return true;
        }

        private static byte[] CloneBytes(byte[] source)
        {
            var copy = new byte[source.Length];
            Buffer.BlockCopy(source, 0, copy, 0, source.Length);
            return copy;
        }
    }
}
