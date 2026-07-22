using System;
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

        internal string GetSystemFontDependencyFingerprint()
        {
            LottieFontMapping[] available = mappings ?? Array.Empty<LottieFontMapping>();
            var fingerprint = new StringBuilder();
            using (SHA256 sha256 = SHA256.Create())
            {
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
                        fingerprint.Append(Convert.ToBase64String(
                            sha256.ComputeHash(File.ReadAllBytes(fullPath))));
                    }
                    catch (Exception exception)
                    {
                        fingerprint.Append("unavailable:").Append(exception.GetType().FullName);
                    }
                    fingerprint.Append('\n');
                }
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

    [Serializable]
    public sealed class LottieFontMapping
    {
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

            try
            {
                bytes = File.ReadAllBytes(path);
            }
            catch (Exception exception) when (
                exception is IOException ||
                exception is UnauthorizedAccessException)
            {
                diagnostic = $"Mapped font '{path}' could not be read: {exception.Message}";
                return false;
            }
            if (bytes.Length == 0)
            {
                diagnostic = $"Mapped font '{path}' is empty.";
                return false;
            }
            return true;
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
