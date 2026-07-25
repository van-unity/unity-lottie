using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace BabyCheese.Lottie.Editor
{
    /// <summary>
    /// Optional companion asset for fonts that are referenced but not embedded. Asset-backed
    /// mappings are deterministic on every target. System paths require an explicit opt-in and
    /// are resolved only during import.
    /// </summary>
    [CreateAssetMenu(
        fileName = "LottieFontMap",
        menuName = "BabyCheese/Lottie Font Map",
        order = 220)]
    public sealed class LottieFontMapAsset : ScriptableObject
    {
        [SerializeField] private LottieFontMapping[] mappings =
            Array.Empty<LottieFontMapping>();
        [SerializeField] private LottieDynamicTextBinding[] dynamicTextLayers =
            Array.Empty<LottieDynamicTextBinding>();
        [SerializeField] private bool markAllTextDynamic;

        internal bool HasSystemFontMappings()
        {
            LottieFontMapping[] available = mappings ?? Array.Empty<LottieFontMapping>();
            for (var index = 0; index < available.Length; index++)
            {
                if (available[index] != null && available[index].UsesSystemFont)
                    return true;
            }
            return false;
        }

        internal bool TryGetSystemFontCustomDependencyName(out string dependencyName)
        {
            dependencyName = string.Empty;
            if (!HasSystemFontMappings())
                return false;

            string assetPath = AssetDatabase.GetAssetPath(this);
            if (string.IsNullOrEmpty(assetPath))
                return false;
            string guid = AssetDatabase.AssetPathToGUID(assetPath);
            if (string.IsNullOrEmpty(guid))
                return false;
            dependencyName = LottieSystemFontDependencies.DependencyPrefix + guid;
            return true;
        }

        internal string GetSystemFontDependencyFingerprint()
        {
            LottieFontMapping[] available = mappings ?? Array.Empty<LottieFontMapping>();
            var fingerprint = new StringBuilder();
            for (var index = 0; index < available.Length; index++)
            {
                LottieFontMapping mapping = available[index];
                if (mapping == null || !mapping.UsesSystemFont)
                    continue;

                string configuredPath = mapping.SystemFontPath;
                fingerprint.Append(index).Append(':').Append(configuredPath).Append(':');
                try
                {
                    string fullPath = Path.GetFullPath(configuredPath);
                    fingerprint.Append(fullPath).Append(':');
                    if (mapping.TryReadDependencyHash(out byte[] hash))
                    {
                        fingerprint.Append(Convert.ToBase64String(hash));
                    }
                    else
                    {
                        fingerprint.Append("unavailable");
                    }
                }
                catch (Exception exception)
                {
                    fingerprint.Append("unavailable:").Append(exception.GetType().FullName);
                }
                fingerprint.Append('\n');
            }
            return fingerprint.ToString();
        }

        internal bool TryResolve(
            string fontName,
            string family,
            string style,
            out LottieMappedFont mapped,
            out string diagnostic)
        {
            mapped = default;
            diagnostic = string.Empty;
            LottieFontMapping selected = null;
            var selectedScore = -1;
            LottieFontMapping[] availableMappings = mappings ?? Array.Empty<LottieFontMapping>();
            for (var index = 0; index < availableMappings.Length; index++)
            {
                LottieFontMapping candidate = availableMappings[index];
                if (candidate == null ||
                    !candidate.TryMatch(fontName, family, style, out int score) ||
                    score <= selectedScore)
                {
                    continue;
                }
                selected = candidate;
                selectedScore = score;
            }
            if (selected == null)
                return false;

            if (!selected.TryRead(out byte[] bytes, out string source, out diagnostic))
                return false;
            mapped = new LottieMappedFont(
                bytes,
                selected.FaceIndex,
                source,
                selected.UsesSystemFont ? LottieFontSource.SystemOptIn :
                    LottieFontSource.DeveloperMapped);
            return true;
        }

        internal bool TryGetDynamicKey(
            string layerName,
            int layerIndex,
            out string dynamicKey)
        {
            if (markAllTextDynamic)
            {
                dynamicKey = string.IsNullOrWhiteSpace(layerName)
                    ? $"layer-{layerIndex}"
                    : layerName;
                return true;
            }
            LottieDynamicTextBinding[] bindings =
                dynamicTextLayers ?? Array.Empty<LottieDynamicTextBinding>();
            for (var index = 0; index < bindings.Length; index++)
            {
                LottieDynamicTextBinding binding = bindings[index];
                if (binding != null && binding.Matches(layerName, layerIndex))
                {
                    dynamicKey = binding.ResolveKey(layerName, layerIndex);
                    return true;
                }
            }
            dynamicKey = string.Empty;
            return false;
        }

        internal UnityEngine.Object GetAssignedFontAsset(string fontName)
        {
            LottieFontMapping[] available = mappings ?? Array.Empty<LottieFontMapping>();
            for (var index = 0; index < available.Length; index++)
            {
                if (available[index] != null && available[index].MatchesFontName(fontName))
                    return available[index].FontAsset;
            }
            return null;
        }

        internal void AssignFontAsset(string fontName, UnityEngine.Object fontAsset)
        {
            if (string.IsNullOrWhiteSpace(fontName))
                throw new ArgumentException("Lottie font name must be non-empty.", nameof(fontName));

            LottieFontMapping[] available = mappings ?? Array.Empty<LottieFontMapping>();
            for (var index = 0; index < available.Length; index++)
            {
                if (available[index] == null || !available[index].MatchesFontName(fontName))
                    continue;
                if (fontAsset == null)
                {
                    for (var moveIndex = index;
                         moveIndex < available.Length - 1;
                         moveIndex++)
                    {
                        available[moveIndex] = available[moveIndex + 1];
                    }
                    Array.Resize(ref available, available.Length - 1);
                    mappings = available;
                    return;
                }
                available[index].AssignAsset(fontAsset);
                mappings = available;
                return;
            }

            if (fontAsset == null)
                return;

            Array.Resize(ref available, available.Length + 1);
            available[available.Length - 1] = new LottieFontMapping(fontName, fontAsset);
            mappings = available;
        }
    }

    internal static class LottieSystemFontDependencies
    {
        internal const string DependencyPrefix =
            "com.babycheese.lottie/system-font-map/";
        internal const double PollIntervalSeconds = 1d;

        internal const string SessionKeyPrefix =
            "BabyCheese.Lottie.RegisteredSystemFontHash:";

        private static readonly List<LottieFontMapAsset> TrackedMaps =
            new List<LottieFontMapAsset>();
        private static bool rescanPending = true;
        private static bool refreshPending;
        private static int nextMapIndex;
        private static double nextPollTime;

        [InitializeOnLoadMethod]
        private static void Initialize()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess())
                return;
            EditorApplication.update -= Update;
            EditorApplication.update += Update;
            EditorApplication.projectChanged -= ScheduleRescan;
            EditorApplication.projectChanged += ScheduleRescan;
            rescanPending = true;
        }

        private static void ScheduleRescan()
        {
            rescanPending = true;
        }

        private static void Update()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess() ||
                EditorApplication.isCompiling ||
                EditorApplication.isUpdating ||
                EditorApplication.isPlayingOrWillChangePlaymode)
            {
                return;
            }

            if (refreshPending)
            {
                AssetDatabase.Refresh();
                refreshPending = false;
                return;
            }

            if (rescanPending)
            {
                RebuildTrackedMaps();
                rescanPending = false;
                nextPollTime = 0d;
            }

            double now = EditorApplication.timeSinceStartup;
            if (TrackedMaps.Count == 0 || now < nextPollTime)
                return;
            nextPollTime = now + PollIntervalSeconds;

            if (nextMapIndex >= TrackedMaps.Count)
                nextMapIndex = 0;
            LottieFontMapAsset map = TrackedMaps[nextMapIndex++];
            if (map == null ||
                !map.TryGetSystemFontCustomDependencyName(out string dependencyName))
            {
                rescanPending = true;
                return;
            }

            Hash128 currentHash = Hash128.Compute(
                map.GetSystemFontDependencyFingerprint());
            if (EnsureRegistered(dependencyName, currentHash))
                refreshPending = true;
        }

        /// <summary>
        /// Registers the dependency hash unless the identical value was already registered
        /// this editor session. The session record survives domain reloads, so a reload does
        /// not re-register or schedule a refresh for unchanged fonts. Returns whether the
        /// registered value changed and dependents need an asset database refresh.
        /// </summary>
        internal static bool EnsureRegistered(string dependencyName, Hash128 currentHash)
        {
            string sessionKey = SessionKeyPrefix + dependencyName;
            string currentValue = currentHash.ToString();
            if (string.Equals(
                    SessionState.GetString(sessionKey, string.Empty),
                    currentValue,
                    StringComparison.Ordinal))
            {
                return false;
            }
            AssetDatabase.RegisterCustomDependency(dependencyName, currentHash);
            SessionState.SetString(sessionKey, currentValue);
            return true;
        }

        private static void RebuildTrackedMaps()
        {
            string[] guids = AssetDatabase.FindAssets("t:LottieFontMapAsset");
            Array.Sort(guids, StringComparer.Ordinal);
            TrackedMaps.Clear();
            for (var index = 0; index < guids.Length; index++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[index]);
                LottieFontMapAsset map =
                    AssetDatabase.LoadAssetAtPath<LottieFontMapAsset>(path);
                if (map != null && map.HasSystemFontMappings())
                    TrackedMaps.Add(map);
            }
            nextMapIndex = 0;
        }
    }

    [Serializable]
    public sealed class LottieFontMapping
    {
        // Bounds a single opted-in font read; large enough for real CJK .ttc collections
        // (110-190 MB), still a hard cap on import memory (~2x file size transient).
        internal const long MaximumMappedFontBytes = 256L * 1024L * 1024L;
        private const int FontReadBufferBytes = 64 * 1024;
        [Tooltip("Exact Lottie fName. Leave empty to match by family/style.")]
        [SerializeField] private string lottieFontName;
        [SerializeField] private string family;
        [SerializeField] private string style;
        [Tooltip("A .ttf, .otf, .ttc, or raw .bytes asset. This is the portable option.")]
        [SerializeField] private UnityEngine.Object fontAsset;
        [SerializeField, Min(0)] private int faceIndex;
        [Tooltip("Opt in to a machine-local font. This path is read at import and never used at runtime.")]
        [SerializeField] private bool allowSystemFont;
        [SerializeField] private string systemFontPath;

        // Dependency-hash cache for the once-per-second editor poll. A full stream+SHA256
        // happens only when the file's length or last-write time differs from this stat;
        // a byte change that preserves both goes undetected until either moves.
        [NonSerialized] private string cachedHashPath;
        [NonSerialized] private long cachedHashLength = -1;
        [NonSerialized] private long cachedHashWriteTimeUtcTicks;
        [NonSerialized] private byte[] cachedHash;

        internal int FaceIndex => faceIndex;
        internal bool UsesSystemFont => fontAsset == null && allowSystemFont;
        internal string SystemFontPath => systemFontPath ?? string.Empty;
        internal UnityEngine.Object FontAsset => fontAsset;

        public LottieFontMapping()
        {
        }

        internal LottieFontMapping(string fontName, UnityEngine.Object assignedAsset)
        {
            lottieFontName = fontName?.Trim() ?? string.Empty;
            family = string.Empty;
            style = string.Empty;
            fontAsset = assignedAsset;
            faceIndex = 0;
            allowSystemFont = false;
            systemFontPath = string.Empty;
        }

        internal bool MatchesFontName(string fontName)
        {
            return !string.IsNullOrWhiteSpace(lottieFontName) &&
                   Same(lottieFontName, fontName);
        }

        internal void AssignAsset(UnityEngine.Object assignedAsset)
        {
            fontAsset = assignedAsset;
            faceIndex = 0;
            allowSystemFont = false;
            systemFontPath = string.Empty;
        }

        internal bool TryMatch(
            string fontName,
            string requestedFamily,
            string requestedStyle,
            out int score)
        {
            score = 0;
            bool hasName = !string.IsNullOrWhiteSpace(lottieFontName);
            bool hasFamily = !string.IsNullOrWhiteSpace(family);
            bool hasStyle = !string.IsNullOrWhiteSpace(style);
            if (!hasName && !hasFamily)
                return false;
            if (hasName)
            {
                if (!Same(lottieFontName, fontName))
                    return false;
                score += 100;
            }
            if (hasFamily)
            {
                if (!Same(family, requestedFamily))
                    return false;
                score += 20;
            }
            if (hasStyle)
            {
                if (!Same(style, requestedStyle))
                    return false;
                score += 5;
            }
            return true;
        }

        internal bool TryRead(
            out byte[] bytes,
            out string source,
            out string diagnostic)
        {
            bytes = Array.Empty<byte>();
            source = string.Empty;
            diagnostic = string.Empty;
            string path;
            if (fontAsset != null)
            {
                path = AssetDatabase.GetAssetPath(fontAsset);
                if (string.IsNullOrEmpty(path))
                {
                    diagnostic = $"Mapped font asset '{fontAsset.name}' has no asset path.";
                    return false;
                }
                path = Path.GetFullPath(path);
                source = AssetDatabase.GetAssetPath(fontAsset);
            }
            else if (allowSystemFont)
            {
                if (string.IsNullOrWhiteSpace(systemFontPath) ||
                    !Path.IsPathRooted(systemFontPath))
                {
                    diagnostic = "An opted-in system font path must be absolute.";
                    return false;
                }
                path = Path.GetFullPath(systemFontPath);
                source = path;
            }
            else
            {
                diagnostic = "The matching font slot has no asset assigned.";
                return false;
            }

            return TryReadMappedFont(
                path,
                retainBytes: true,
                requireFontSignature: true,
                out bytes,
                out _,
                out diagnostic);
        }

        internal bool TryReadDependencyHash(out byte[] hash)
        {
            hash = Array.Empty<byte>();
            if (!UsesSystemFont || string.IsNullOrWhiteSpace(systemFontPath) ||
                !Path.IsPathRooted(systemFontPath))
            {
                return false;
            }

            string fullPath;
            long length;
            long writeTimeUtcTicks;
            try
            {
                fullPath = Path.GetFullPath(systemFontPath);
                var info = new FileInfo(fullPath);
                length = info.Length;
                writeTimeUtcTicks = info.LastWriteTimeUtc.Ticks;
            }
            catch (Exception exception) when (
                exception is IOException ||
                exception is UnauthorizedAccessException ||
                exception is ArgumentException ||
                exception is NotSupportedException)
            {
                cachedHash = null;
                return false;
            }

            if (cachedHash != null &&
                string.Equals(cachedHashPath, fullPath, StringComparison.Ordinal) &&
                cachedHashLength == length &&
                cachedHashWriteTimeUtcTicks == writeTimeUtcTicks)
            {
                hash = cachedHash;
                return true;
            }

            if (!TryReadMappedFont(
                    fullPath,
                    retainBytes: false,
                    requireFontSignature: false,
                    out _,
                    out hash,
                    out _))
            {
                cachedHash = null;
                return false;
            }

            // If the file changed between the stat and the read, the stale stat makes the
            // next poll re-hash and self-correct.
            cachedHashPath = fullPath;
            cachedHashLength = length;
            cachedHashWriteTimeUtcTicks = writeTimeUtcTicks;
            cachedHash = hash;
            return true;
        }

        private static bool TryReadMappedFont(
            string path,
            bool retainBytes,
            bool requireFontSignature,
            out byte[] bytes,
            out byte[] hash,
            out string diagnostic)
        {
            bytes = Array.Empty<byte>();
            hash = Array.Empty<byte>();
            diagnostic = string.Empty;
            try
            {
                var info = new FileInfo(path);
                long expectedLength = info.Length;
                if (expectedLength == 0)
                {
                    diagnostic = $"Mapped font '{path}' is empty.";
                    return false;
                }
                if (expectedLength > MaximumMappedFontBytes)
                {
                    diagnostic =
                        $"Mapped font '{path}' exceeds the " +
                        $"{MaximumMappedFontBytes / (1024L * 1024L)} MiB size limit.";
                    return false;
                }

                using (var stream = new FileStream(
                           path,
                           FileMode.Open,
                           FileAccess.Read,
                           FileShare.Read))
                using (SHA256 sha256 = SHA256.Create())
                using (var output = retainBytes
                           ? new MemoryStream(checked((int)expectedLength))
                           : null)
                {
                    var buffer = new byte[FontReadBufferBytes];
                    var signature = new byte[4];
                    var signatureLength = 0;
                    long total = 0;
                    int read;
                    while ((read = stream.Read(buffer, 0, buffer.Length)) != 0)
                    {
                        if (read > expectedLength - total)
                        {
                            diagnostic = $"Mapped font '{path}' changed while it was read.";
                            return false;
                        }
                        int signatureCopy = Math.Min(4 - signatureLength, read);
                        if (signatureCopy > 0)
                        {
                            Buffer.BlockCopy(buffer, 0, signature, signatureLength, signatureCopy);
                            signatureLength += signatureCopy;
                        }
                        sha256.TransformBlock(buffer, 0, read, buffer, 0);
                        output?.Write(buffer, 0, read);
                        total += read;
                    }
                    sha256.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                    if (total != expectedLength)
                    {
                        diagnostic = $"Mapped font '{path}' is truncated.";
                        return false;
                    }
                    if (requireFontSignature && !HasFontSignature(signature, signatureLength))
                    {
                        diagnostic = $"Mapped font '{path}' does not have a supported font signature.";
                        return false;
                    }
                    hash = sha256.Hash;
                    bytes = output?.ToArray() ?? Array.Empty<byte>();
                    return true;
                }
            }
            catch (Exception exception) when (
                exception is IOException ||
                exception is UnauthorizedAccessException ||
                exception is ArgumentException ||
                exception is NotSupportedException)
            {
                diagnostic = $"Mapped font '{path}' could not be read: {exception.Message}";
                return false;
            }
        }

        private static bool HasFontSignature(byte[] signature, int length)
        {
            if (length != 4)
                return false;
            return (signature[0] == 0 && signature[1] == 1 &&
                    signature[2] == 0 && signature[3] == 0) ||
                   (signature[0] == (byte)'O' && signature[1] == (byte)'T' &&
                    signature[2] == (byte)'T' && signature[3] == (byte)'O') ||
                   (signature[0] == (byte)'t' && signature[1] == (byte)'t' &&
                    signature[2] == (byte)'c' && signature[3] == (byte)'f') ||
                   (signature[0] == (byte)'t' && signature[1] == (byte)'r' &&
                    signature[2] == (byte)'u' && signature[3] == (byte)'e');
        }

        private static bool Same(string left, string right)
        {
            return string.Equals(
                left?.Trim(),
                right?.Trim(),
                StringComparison.OrdinalIgnoreCase);
        }
    }

    [Serializable]
    public sealed class LottieDynamicTextBinding
    {
        [SerializeField] private string layerName;
        [SerializeField] private bool matchLayerIndex;
        [SerializeField] private int layerIndex;
        [SerializeField] private string runtimeKey;

        internal bool Matches(string candidateName, int candidateIndex)
        {
            if (matchLayerIndex && layerIndex != candidateIndex)
                return false;
            if (!string.IsNullOrWhiteSpace(layerName) &&
                !string.Equals(
                    layerName.Trim(),
                    candidateName?.Trim(),
                    StringComparison.Ordinal))
            {
                return false;
            }
            return matchLayerIndex || !string.IsNullOrWhiteSpace(layerName);
        }

        internal string ResolveKey(string candidateName, int candidateIndex)
        {
            if (!string.IsNullOrWhiteSpace(runtimeKey))
                return runtimeKey.Trim();
            return string.IsNullOrWhiteSpace(candidateName)
                ? $"layer-{candidateIndex}"
                : candidateName;
        }
    }

    internal readonly struct LottieMappedFont
    {
        internal byte[] Bytes { get; }
        internal int FaceIndex { get; }
        internal string SourceReference { get; }
        internal LottieFontSource Source { get; }

        internal LottieMappedFont(
            byte[] bytes,
            int faceIndex,
            string sourceReference,
            LottieFontSource source)
        {
            Bytes = bytes;
            FaceIndex = faceIndex;
            SourceReference = sourceReference;
            Source = source;
        }
    }
}
