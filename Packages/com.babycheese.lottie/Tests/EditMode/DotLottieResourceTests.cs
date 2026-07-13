using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using BabyCheese.Lottie.Editor;
using NUnit.Framework;

namespace BabyCheese.Lottie.Tests
{
    public sealed class DotLottieResourceTests
    {
        [Test]
        public void V1PreservesCanonicalImagesThemesAndSharedReferences()
        {
            const string manifest =
                "{\"version\":\"1\",\"activeAnimationId\":\"second\"," +
                "\"animations\":[" +
                "{\"id\":\"second\",\"themes\":[\"night\",\"day\"]," +
                "\"initialTheme\":\"night\"}," +
                "{\"id\":\"first\",\"themes\":[\"day\"]," +
                "\"initialTheme\":\"day\"}]," +
                "\"themes\":[{\"id\":\"night\"},{\"id\":\"day\"}]}";
            byte[] sharedImage = { 0x89, 0x50, 0x4e, 0x47 };
            byte[] archive = CreateZip(
                manifest,
                new[]
                {
                    "themes/night.json",
                    "images/z.png",
                    "animations/second.json",
                    "images/shared.png",
                    "themes/day.json",
                    "images/a.png",
                    "animations/first.json"
                },
                new[]
                {
                    Utf8("{\"rules\":[]}"),
                    new byte[] { 0x7a },
                    Utf8(AnimationJson("Second", "images/", "shared.png", null)),
                    sharedImage,
                    Utf8("{\"rules\":[]}"),
                    new byte[] { 0x61 },
                    Utf8(AnimationJson("First", "images/", "shared.png", null))
                });

            LottieContainerContent content = LottieContainer.Read(".lottie", archive);

            Assert.That(content.DefaultAnimationId, Is.EqualTo("second"));
            Assert.That(content.Animations[0].Id, Is.EqualTo("second"));
            Assert.That(content.Animations[0].InitialThemeId, Is.EqualTo("night"));
            CollectionAssert.AreEqual(
                new[] { "day", "night" },
                content.Animations[0].ThemeIds);

            Assert.That(content.Images.Count, Is.EqualTo(3));
            Assert.That(content.Images[0].Path, Is.EqualTo("images/a.png"));
            Assert.That(content.Images[1].Path, Is.EqualTo("images/shared.png"));
            Assert.That(content.Images[2].Path, Is.EqualTo("images/z.png"));
            CollectionAssert.AreEqual(sharedImage, content.Images[1].Bytes);
            CollectionAssert.AreEqual(
                new[] { "first", "second" },
                content.Images[1].AnimationIds);

            Assert.That(content.Themes.Count, Is.EqualTo(2));
            Assert.That(content.Themes[0].Id, Is.EqualTo("day"));
            Assert.That(content.Themes[0].Path, Is.EqualTo("themes/day.json"));
            CollectionAssert.AreEqual(
                new[] { "first", "second" },
                content.Themes[0].AnimationIds);
            Assert.That(content.Themes[1].Id, Is.EqualTo("night"));
            CollectionAssert.AreEqual(
                new[] { "second" },
                content.Themes[1].AnimationIds);
            Assert.That(content.Fonts, Is.Empty);
        }

        [Test]
        public void V2PreservesCompactResourcesInCanonicalOrder()
        {
            const string manifest =
                "{\"version\":\"2\",\"initial\":{\"animation\":\"beta\"}," +
                "\"animations\":[" +
                "{\"id\":\"beta\",\"themes\":[\"brand\"]," +
                "\"initialTheme\":\"brand\"}," +
                "{\"id\":\"alpha\",\"themes\":[\"brand\"]," +
                "\"initialTheme\":\"brand\"}]," +
                "\"themes\":[{\"id\":\"brand\"}]}";
            byte[] sharedFont = { 0x00, 0x01, 0x00, 0x00 };
            byte[] archive = CreateZip(
                manifest,
                new[]
                {
                    "t/brand.json",
                    "f/z.ttf",
                    "a/beta.json",
                    "i/shared.webp",
                    "f/shared.ttf",
                    "a/alpha.json",
                    "f/a.ttf"
                },
                new[]
                {
                    Utf8("{\"rules\":[]}"),
                    new byte[] { 0x7a },
                    Utf8(AnimationJson("Beta", "images/", "shared.webp", "fonts/shared.ttf")),
                    new byte[] { 0x52, 0x49, 0x46, 0x46 },
                    sharedFont,
                    Utf8(AnimationJson("Alpha", string.Empty, "i/shared.webp", "f/shared.ttf")),
                    new byte[] { 0x61 }
                });

            LottieContainerContent content = LottieContainer.Read(".lottie", archive);

            Assert.That(content.Images.Count, Is.EqualTo(1));
            Assert.That(content.Images[0].Id, Is.EqualTo("shared.webp"));
            Assert.That(content.Images[0].Path, Is.EqualTo("i/shared.webp"));
            CollectionAssert.AreEqual(
                new[] { "alpha", "beta" },
                content.Images[0].AnimationIds);

            Assert.That(content.Themes.Count, Is.EqualTo(1));
            Assert.That(content.Themes[0].Path, Is.EqualTo("t/brand.json"));
            CollectionAssert.AreEqual(
                new[] { "alpha", "beta" },
                content.Themes[0].AnimationIds);

            Assert.That(content.Fonts.Count, Is.EqualTo(3));
            Assert.That(content.Fonts[0].Path, Is.EqualTo("f/a.ttf"));
            Assert.That(content.Fonts[1].Path, Is.EqualTo("f/shared.ttf"));
            Assert.That(content.Fonts[2].Path, Is.EqualTo("f/z.ttf"));
            CollectionAssert.AreEqual(sharedFont, content.Fonts[1].Bytes);
            CollectionAssert.AreEqual(
                new[] { "alpha", "beta" },
                content.Fonts[1].AnimationIds);
        }

        [Test]
        public void RejectsUnsafeAbsoluteAndDuplicateCanonicalArchivePaths()
        {
            const string manifest = "{\"version\":\"2\",\"animations\":[{\"id\":\"safe\"}]}";
            byte[] absolute = CreateZip(
                manifest,
                new[] { "a/safe.json", "/absolute.png" },
                new[] { Utf8(AnimationJson("Safe", null, null, null)), new byte[] { 1 } });
            FormatException absoluteError = Assert.Throws<FormatException>(() =>
                LottieContainer.Read(".lottie", absolute));
            StringAssert.Contains("'/absolute.png' uses an unsafe path", absoluteError.Message);

            byte[] duplicate = CreateZip(
                manifest,
                new[] { "a/safe.json", "i/shared.png", "i/shared.png/" },
                new[]
                {
                    Utf8(AnimationJson("Safe", null, null, null)),
                    new byte[] { 1 },
                    new byte[] { 2 }
                });
            FormatException duplicateError = Assert.Throws<FormatException>(() =>
                LottieContainer.Read(".lottie", duplicate));
            StringAssert.Contains("duplicate canonical path 'i/shared.png'", duplicateError.Message);
        }

        [Test]
        public void RejectsDuplicateManifestThemeIds()
        {
            const string duplicateDeclaration =
                "{\"version\":\"2\",\"animations\":[{\"id\":\"safe\"}]," +
                "\"themes\":[{\"id\":\"night\"},{\"id\":\"night\"}]}";
            byte[] duplicateTheme = CreateZip(
                duplicateDeclaration,
                new[] { "a/safe.json", "t/night.json" },
                new[]
                {
                    Utf8(AnimationJson("Safe", null, null, null)),
                    Utf8("{\"rules\":[]}")
                });
            FormatException declarationError = Assert.Throws<FormatException>(() =>
                LottieContainer.Read(".lottie", duplicateTheme));
            StringAssert.Contains("duplicate theme id 'night'", declarationError.Message);

            const string duplicateCompatibility =
                "{\"version\":\"2\",\"animations\":[{" +
                "\"id\":\"safe\",\"themes\":[\"night\",\"night\"]}]," +
                "\"themes\":[{\"id\":\"night\"}]}";
            byte[] duplicateReference = CreateZip(
                duplicateCompatibility,
                new[] { "a/safe.json", "t/night.json" },
                new[]
                {
                    Utf8(AnimationJson("Safe", null, null, null)),
                    Utf8("{\"rules\":[]}")
                });
            FormatException referenceError = Assert.Throws<FormatException>(() =>
                LottieContainer.Read(".lottie", duplicateReference));
            StringAssert.Contains("contains duplicate theme id 'night'", referenceError.Message);
        }

        [Test]
        public void RejectsMissingDeclaredOrReferencedResources()
        {
            const string missingThemeManifest =
                "{\"version\":\"2\",\"animations\":[{\"id\":\"safe\"}]," +
                "\"themes\":[{\"id\":\"missing\"}]}";
            byte[] missingTheme = CreateZip(
                missingThemeManifest,
                new[] { "a/safe.json" },
                new[] { Utf8(AnimationJson("Safe", null, null, null)) });
            FormatException themeError = Assert.Throws<FormatException>(() =>
                LottieContainer.Read(".lottie", missingTheme));
            StringAssert.Contains("'t/missing.json'", themeError.Message);

            const string manifest = "{\"version\":\"2\",\"animations\":[{\"id\":\"safe\"}]}";
            byte[] missingImage = CreateZip(
                manifest,
                new[] { "a/safe.json" },
                new[] { Utf8(AnimationJson("Safe", string.Empty, "missing.png", null)) });
            FormatException imageError = Assert.Throws<FormatException>(() =>
                LottieContainer.Read(".lottie", missingImage));
            StringAssert.Contains("missing image ZIP entry 'i/missing.png'", imageError.Message);

            byte[] missingFont = CreateZip(
                manifest,
                new[] { "a/safe.json" },
                new[] { Utf8(AnimationJson("Safe", null, null, "missing.ttf")) });
            FormatException fontError = Assert.Throws<FormatException>(() =>
                LottieContainer.Read(".lottie", missingFont));
            StringAssert.Contains("missing font ZIP entry 'f/missing.ttf'", fontError.Message);
        }

        [Test]
        public void RejectsInitialThemeOutsideCompatibleThemes()
        {
            const string manifest =
                "{\"version\":\"2\",\"animations\":[{" +
                "\"id\":\"safe\",\"themes\":[\"day\"],\"initialTheme\":\"night\"}]," +
                "\"themes\":[{\"id\":\"day\"},{\"id\":\"night\"}]}";
            byte[] archive = CreateZip(
                manifest,
                new[] { "a/safe.json", "t/day.json", "t/night.json" },
                new[]
                {
                    Utf8(AnimationJson("Safe", null, null, null)),
                    Utf8("{\"rules\":[]}"),
                    Utf8("{\"rules\":[]}")
                });

            FormatException error = Assert.Throws<FormatException>(() =>
                LottieContainer.Read(".lottie", archive));

            StringAssert.Contains("initial theme 'night'", error.Message);
            StringAssert.Contains("compatible 'themes'", error.Message);
        }

        private static string AnimationJson(
            string name,
            string imageLocation,
            string imagePath,
            string fontPath)
        {
            string assets = imagePath == null
                ? string.Empty
                : ",\"assets\":[{\"id\":\"image\",\"u\":\"" + imageLocation +
                  "\",\"p\":\"" + imagePath + "\",\"e\":0}]";
            string fonts = fontPath == null
                ? string.Empty
                : ",\"fonts\":{\"list\":[{\"fName\":\"Shared\",\"fPath\":\"" +
                  fontPath + "\"}]}";
            return
                "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":48," +
                "\"w\":64,\"h\":64,\"layers\":[],\"nm\":\"" + name + "\"" +
                assets + fonts + "}";
        }

        private static byte[] CreateZip(
            string manifest,
            string[] paths,
            byte[][] contents)
        {
            if (paths.Length != contents.Length)
                throw new ArgumentException("ZIP paths and contents must have equal lengths.");

            using (var output = new MemoryStream())
            {
                using (var archive = new ZipArchive(output, ZipArchiveMode.Create, true))
                {
                    WriteEntry(archive, "manifest.json", Utf8(manifest));
                    for (var index = 0; index < paths.Length; index++)
                        WriteEntry(archive, paths[index], contents[index]);
                }
                return output.ToArray();
            }
        }

        private static void WriteEntry(ZipArchive archive, string path, byte[] contents)
        {
            ZipArchiveEntry entry = archive.CreateEntry(path, CompressionLevel.Optimal);
            using (Stream stream = entry.Open())
                stream.Write(contents, 0, contents.Length);
        }

        private static byte[] Utf8(string value)
        {
            return Encoding.UTF8.GetBytes(value);
        }
    }
}
