using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using UnityEditor.PackageManager;

namespace BabyCheese.Lottie.Editor
{
    /// <summary>
    /// Owns the pinned editor-only Noto fallback payload and verifies it before import. A hash
    /// mismatch is a hard import error so package corruption cannot silently change typography.
    /// </summary>
    internal static class LottieBundledNotoCatalog
    {
        private static readonly Definition[] Definitions =
        {
            new Definition(
                "__bc_noto_sans",
                "Noto Sans",
                "Regular",
                "NotoSans-VF.ttf.bytes",
                "bfb7bb691513f12e734dc346c03a03f784912432d7e3fa8e56efcf906fe86b3d"),
            new Definition(
                "__bc_noto_sans_arabic",
                "Noto Sans Arabic",
                "Regular",
                "NotoSansArabic-VF.ttf.bytes",
                "63111b5b2e074dd48cc67692e0a2726d86ee94c1c37fe8598257b7b4e87e869e"),
            new Definition(
                "__bc_noto_sans_devanagari",
                "Noto Sans Devanagari",
                "Regular",
                "NotoSansDevanagari-VF.ttf.bytes",
                "9ce7b04f60e363d8870e5997744cf85cf69d38a4d7d129d364d92a3b14b461d7"),
            new Definition(
                "__bc_noto_sans_sc",
                "Noto Sans SC",
                "Regular",
                "NotoSansSC-VF.ttf.bytes",
                "a3041811a78c361b1de50f953c805e0244951c21c5bd412f7232ef0d899af0da"),
            new Definition(
                "__bc_noto_emoji",
                "Noto Emoji",
                "Regular",
                "NotoEmoji-VF.ttf.bytes",
                "de6c18832938afc99caf132b39d6a30a19bac7f2e812e28db2535b4608d27551")
        };

        private static LottieBundledFont[] cached;

        internal static IReadOnlyList<LottieBundledFont> Load()
        {
            if (cached != null)
                return cached;
            string packageRoot = ResolvePackageRoot();
            var loaded = new LottieBundledFont[Definitions.Length];
            for (var index = 0; index < Definitions.Length; index++)
            {
                Definition definition = Definitions[index];
                string relative = $"Editor/Fonts/Bundled/{definition.FileName}";
                string path = Path.Combine(packageRoot, relative);
                byte[] bytes;
                try
                {
                    bytes = File.ReadAllBytes(path);
                }
                catch (Exception exception) when (
                    exception is IOException ||
                    exception is UnauthorizedAccessException)
                {
                    throw new InvalidDataException(
                        $"Bundled font '{relative}' could not be read: {exception.Message}",
                        exception);
                }
                string actual = Sha256(bytes);
                if (!string.Equals(actual, definition.Sha256, StringComparison.Ordinal))
                {
                    throw new InvalidDataException(
                        $"Bundled font '{relative}' failed its pinned SHA-256 check. " +
                        $"Expected {definition.Sha256}, found {actual}.");
                }
                loaded[index] = new LottieBundledFont(
                    definition.Id,
                    definition.Family,
                    definition.Style,
                    $"com.babycheese.lottie/{relative}",
                    bytes);
            }
            cached = loaded;
            return cached;
        }

        private static string ResolvePackageRoot()
        {
            PackageInfo package = PackageInfo.FindForAssembly(Assembly.GetExecutingAssembly());
            if (package != null && !string.IsNullOrEmpty(package.resolvedPath))
                return package.resolvedPath;
            string fallback = Path.GetFullPath("Packages/com.babycheese.lottie");
            if (Directory.Exists(fallback))
                return fallback;
            throw new DirectoryNotFoundException(
                "Could not resolve the com.babycheese.lottie package root for bundled fonts.");
        }

        private static string Sha256(byte[] bytes)
        {
            using SHA256 hash = SHA256.Create();
            byte[] digest = hash.ComputeHash(bytes);
            var characters = new char[digest.Length * 2];
            const string digits = "0123456789abcdef";
            for (var index = 0; index < digest.Length; index++)
            {
                characters[index * 2] = digits[digest[index] >> 4];
                characters[index * 2 + 1] = digits[digest[index] & 0x0F];
            }
            return new string(characters);
        }

        private readonly struct Definition
        {
            internal string Id { get; }
            internal string Family { get; }
            internal string Style { get; }
            internal string FileName { get; }
            internal string Sha256 { get; }

            internal Definition(
                string id,
                string family,
                string style,
                string fileName,
                string sha256)
            {
                Id = id;
                Family = family;
                Style = style;
                FileName = fileName;
                Sha256 = sha256;
            }
        }
    }

    internal readonly struct LottieBundledFont
    {
        internal string Id { get; }
        internal string Family { get; }
        internal string Style { get; }
        internal string SourceReference { get; }
        internal byte[] Bytes { get; }

        internal LottieBundledFont(
            string id,
            string family,
            string style,
            string sourceReference,
            byte[] bytes)
        {
            Id = id;
            Family = family;
            Style = style;
            SourceReference = sourceReference;
            Bytes = bytes;
        }
    }
}
