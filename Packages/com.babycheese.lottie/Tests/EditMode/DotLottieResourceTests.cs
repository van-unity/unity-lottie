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
                new[] { "night", "day" },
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

        [Test]
        public void ManifestAnimationAndThemeBoundsAcceptTheBoundaryAndRejectTheNextItem()
        {
            LottieContainerContent maximumAnimations = LottieContainer.Read(
                ".lottie",
                ArchiveWithAnimations(64));
            Assert.That(maximumAnimations.Animations.Count, Is.EqualTo(64));

            FormatException animationError = Assert.Throws<FormatException>(() =>
                LottieContainer.Read(".lottie", ArchiveWithAnimations(65)));
            StringAssert.Contains("animations", animationError.Message);

            LottieContainerContent maximumThemes = LottieContainer.Read(
                ".lottie",
                ArchiveWithThemes(32));
            Assert.That(maximumThemes.Animations[0].ThemeIds.Count, Is.EqualTo(32));

            FormatException themeError = Assert.Throws<FormatException>(() =>
                LottieContainer.Read(".lottie", ArchiveWithThemes(33)));
            StringAssert.Contains("themes", themeError.Message);

            LottieContainerContent maximumVariants = LottieContainer.Read(
                ".lottie",
                ArchiveWithVariantCount(31));
            Assert.That(maximumVariants.Animations.Count, Is.EqualTo(8));

            FormatException variantError = Assert.Throws<FormatException>(() =>
                LottieContainer.Read(".lottie", ArchiveWithVariantCount(32)));
            StringAssert.Contains("variants", variantError.Message);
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

        private static byte[] ArchiveWithAnimations(int count)
        {
            var manifest = new StringBuilder("{\"version\":\"2\",\"animations\":[");
            var paths = new string[count];
            var contents = new byte[count][];
            for (var index = 0; index < count; index++)
            {
                if (index > 0)
                    manifest.Append(',');
                string id = "animation" + index;
                manifest.Append("{\"id\":\"").Append(id).Append("\"}");
                paths[index] = "a/" + id + ".json";
                contents[index] = Utf8(AnimationJson(id, null, null, null));
            }
            manifest.Append("]}");
            return CreateZip(manifest.ToString(), paths, contents);
        }

        private static byte[] ArchiveWithThemes(int count)
        {
            var manifest = new StringBuilder(
                "{\"version\":\"2\",\"animations\":[{\"id\":\"main\",\"themes\":[");
            var paths = new string[count + 1];
            var contents = new byte[count + 1][];
            paths[0] = "a/main.json";
            contents[0] = Utf8(AnimationJson("Main", null, null, null));
            for (var index = 0; index < count; index++)
            {
                if (index > 0)
                    manifest.Append(',');
                string id = "theme" + index;
                manifest.Append('"').Append(id).Append('"');
                paths[index + 1] = "t/" + id + ".json";
                contents[index + 1] = Utf8("{\"rules\":[]}");
            }
            manifest.Append("]}],\"themes\":[");
            for (var index = 0; index < count; index++)
            {
                if (index > 0)
                    manifest.Append(',');
                manifest.Append("{\"id\":\"theme").Append(index).Append("\"}");
            }
            manifest.Append("]}");
            return CreateZip(manifest.ToString(), paths, contents);
        }

        private static byte[] ArchiveWithVariantCount(int themesPerAnimation)
        {
            var manifest = new StringBuilder("{\"version\":\"2\",\"animations\":[");
            var paths = new string[8 + themesPerAnimation];
            var contents = new byte[paths.Length][];
            for (var animationIndex = 0; animationIndex < 8; animationIndex++)
            {
                if (animationIndex > 0)
                    manifest.Append(',');
                manifest.Append("{\"id\":\"animation").Append(animationIndex)
                    .Append("\",\"themes\":[");
                for (var themeIndex = 0; themeIndex < themesPerAnimation; themeIndex++)
                {
                    if (themeIndex > 0)
                        manifest.Append(',');
                    manifest.Append("\"theme").Append(themeIndex).Append("\"");
                }
                manifest.Append("]}");
                paths[animationIndex] = "a/animation" + animationIndex + ".json";
                contents[animationIndex] = Utf8(AnimationJson("Animation", null, null, null));
            }
            manifest.Append("],\"themes\":[");
            for (var themeIndex = 0; themeIndex < themesPerAnimation; themeIndex++)
            {
                if (themeIndex > 0)
                    manifest.Append(',');
                manifest.Append("{\"id\":\"theme").Append(themeIndex).Append("\"}");
                paths[8 + themeIndex] = "t/theme" + themeIndex + ".json";
                contents[8 + themeIndex] = Utf8("{\"rules\":[]}");
            }
            manifest.Append("]}");
            return CreateZip(manifest.ToString(), paths, contents);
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
