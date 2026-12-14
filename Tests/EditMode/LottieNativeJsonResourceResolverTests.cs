using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using BabyCheese.Lottie.Editor;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace BabyCheese.Lottie.Tests
{
    public sealed class LottieNativeJsonResourceResolverTests
    {
        [Test]
        public void V1ImageBecomesDataUriWithCanonicalDeterministicJson()
        {
            const string firstJson =
                "{\"nm\":\"Café \\\"ball\\\"\",\"assets\":[{" +
                "\"p\":\"shared.png\",\"u\":\"images/\",\"id\":\"image\"}]," +
                "\"layers\":[],\"op\":1,\"ip\":0,\"fr\":30,\"v\":\"5.12.1\"}";
            const string reorderedJson =
                "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":1," +
                "\"layers\":[],\"assets\":[{\"id\":\"image\"," +
                "\"u\":\"images/\",\"p\":\"shared.png\"}]," +
                "\"nm\":\"Café \\\"ball\\\"\"}";
            byte[] png =
            {
                0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a,
                0x00, 0x00, 0x00, 0x00
            };
            LottieContainerContent content = Content(
                "one",
                Utf8(firstJson),
                Resource("shared.png", "images/shared.png", png, "one"));

            byte[] first = LottieNativeJsonResourceResolver.Resolve(
                "one",
                Utf8(firstJson),
                content,
                out string[] referencedPaths);
            byte[] reordered = LottieNativeJsonResourceResolver.Resolve(
                "one",
                Utf8(reorderedJson),
                content);

            CollectionAssert.AreEqual(first, reordered);
            CollectionAssert.AreEqual(new[] { "images/shared.png" }, referencedPaths);
            string normalizedJson = Encoding.UTF8.GetString(first);
            StringAssert.Contains("Caf\\u00e9", normalizedJson);

            AssetRoot root = JsonUtility.FromJson<AssetRoot>(normalizedJson);
            AssetRecord image = root.assets[0];
            Assert.That(
                image.p,
                Is.EqualTo("data:image/png;base64," + Convert.ToBase64String(png)));
            Assert.That(image.u, Is.Empty);
            Assert.That(image.e, Is.EqualTo(1));
            Assert.That(root.nm, Is.EqualTo("Café \"ball\""));
        }

        [Test]
        public void V2AliasesAndSignatureInferenceSelectAnimationResource()
        {
            const string json =
                "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":1," +
                "\"layers\":[],\"assets\":[" +
                "{\"id\":\"first\",\"u\":\"images/\",\"p\":\"shared.blob\"}," +
                "{\"id\":\"second\",\"u\":\"\",\"p\":\"i/shared.blob\"}]}";
            byte[] webp =
            {
                0x52, 0x49, 0x46, 0x46, 0x04, 0x00, 0x00, 0x00,
                0x57, 0x45, 0x42, 0x50
            };
            byte[] png =
            {
                0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a
            };
            LottieContainerContent content = Content(
                "alpha",
                Utf8(json),
                Resource("legacy", "images/shared.blob", png, "beta"),
                Resource("compact", "i/shared.blob", webp, "alpha"));

            byte[] normalized = LottieNativeJsonResourceResolver.Resolve(
                "alpha",
                Utf8(json),
                content,
                out string[] referencedPaths);

            AssetRecord[] assets = JsonUtility.FromJson<AssetRoot>(
                Encoding.UTF8.GetString(normalized)).assets;
            string expected = "data:image/webp;base64," + Convert.ToBase64String(webp);
            Assert.That(assets[0].p, Is.EqualTo(expected));
            Assert.That(assets[1].p, Is.EqualTo(expected));
            CollectionAssert.AreEqual(new[] { "i/shared.blob" }, referencedPaths);
        }

        [Test]
        public void ExistingDataAndHttpReferencesRemainExternal()
        {
            const string dataUri = "data:image/png;base64,iVBORw0KGgo=";
            const string json =
                "{\"assets\":[" +
                "{\"id\":\"data\",\"u\":\"\",\"p\":\"" + dataUri + "\",\"e\":1}," +
                "{\"id\":\"direct\",\"p\":\"https://cdn.example/image.webp\"}," +
                "{\"id\":\"base\",\"u\":\"http://cdn.example/\",\"p\":\"image.png\"}" +
                "]}";
            LottieContainerContent content = Content("external", Utf8(json));

            byte[] normalized = LottieNativeJsonResourceResolver.Resolve(
                "external",
                Utf8(json),
                content,
                out string[] referencedPaths);

            AssetRecord[] assets = JsonUtility.FromJson<AssetRoot>(
                Encoding.UTF8.GetString(normalized)).assets;
            Assert.That(assets[0].p, Is.EqualTo(dataUri));
            Assert.That(
                assets[1].p,
                Is.EqualTo("https://cdn.example/image.webp"));
            Assert.That(
                assets[2].u,
                Is.EqualTo("http://cdn.example/"));
            Assert.That(referencedPaths, Is.Empty);
        }

        [Test]
        public void MissingAndUnsafeReferencesNameAnimationAndJsonPath()
        {
            const string missingJson =
                "{\"assets\":[{\"id\":\"image\",\"u\":\"images/\"," +
                "\"p\":\"missing.png\"}]}";
            LottieContainerContent empty = Content("hero", Utf8(missingJson));
            FormatException missing = Assert.Throws<FormatException>(() =>
                LottieNativeJsonResourceResolver.Resolve("hero", Utf8(missingJson), empty));
            StringAssert.Contains("animation 'hero'", missing.Message);
            StringAssert.Contains("JSON path '$.assets[0].p'", missing.Message);
            StringAssert.Contains("i/missing.png", missing.Message);
            StringAssert.Contains("images/missing.png", missing.Message);

            const string unsafeJson =
                "{\"assets\":[{\"id\":\"image\",\"p\":\"../escape.png\"}]}";
            FormatException unsafePath = Assert.Throws<FormatException>(() =>
                LottieNativeJsonResourceResolver.Resolve("hero", Utf8(unsafeJson), empty));
            StringAssert.Contains("animation 'hero'", unsafePath.Message);
            StringAssert.Contains("JSON path '$.assets[0].p'", unsafePath.Message);
            StringAssert.Contains("unsafe path", unsafePath.Message);
        }

        [Test]
        public void AmbiguousReferenceListsCanonicalCandidates()
        {
            const string json =
                "{\"assets\":[{\"id\":\"image\",\"p\":\"shared.png\"}]}";
            byte[] png =
            {
                0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a
            };
            LottieContainerContent content = Content(
                "hero",
                Utf8(json),
                Resource("legacy", "images/shared.png", png, "hero"),
                Resource("compact", "i/shared.png", png, "hero"));

            FormatException error = Assert.Throws<FormatException>(() =>
                LottieNativeJsonResourceResolver.Resolve("hero", Utf8(json), content));

            StringAssert.Contains("animation 'hero'", error.Message);
            StringAssert.Contains("JSON path '$.assets[0].p'", error.Message);
            StringAssert.Contains("ambiguous", error.Message);
            StringAssert.Contains("images/shared.png", error.Message);
            StringAssert.Contains("i/shared.png", error.Message);
        }

        [Test]
        public void MimeExtensionMustAgreeWithImageSignature()
        {
            const string json =
                "{\"assets\":[{\"id\":\"image\",\"p\":\"wrong.png\"}]}";
            byte[] jpeg = { 0xff, 0xd8, 0xff, 0xe0 };
            LottieContainerContent content = Content(
                "hero",
                Utf8(json),
                Resource("wrong.png", "i/wrong.png", jpeg, "hero"));

            FormatException error = Assert.Throws<FormatException>(() =>
                LottieNativeJsonResourceResolver.Resolve("hero", Utf8(json), content));

            StringAssert.Contains("animation 'hero'", error.Message);
            StringAssert.Contains("JSON path '$.assets[0].p'", error.Message);
            StringAssert.Contains("'image/png'", error.Message);
            StringAssert.Contains("'image/jpeg'", error.Message);
        }

        [Test]
        public void FormatsAbsentFromBundledThorVgLoadersAreRejectedPrecisely()
        {
            const string json =
                "{\"assets\":[{\"id\":\"image\",\"p\":\"animated.gif\"}]}";
            byte[] gif = Encoding.ASCII.GetBytes("GIF89a");
            LottieContainerContent content = Content(
                "hero",
                Utf8(json),
                Resource("animated.gif", "images/animated.gif", gif, "hero"));

            FormatException error = Assert.Throws<FormatException>(() =>
                LottieNativeJsonResourceResolver.Resolve("hero", Utf8(json), content));

            StringAssert.Contains("animation 'hero'", error.Message);
            StringAssert.Contains("JSON path '$.assets[0].p'", error.Message);
            StringAssert.Contains("PNG, JPEG, WebP, or SVG", error.Message);
            StringAssert.Contains("bundled ThorVG build", error.Message);
        }

        [Test]
        public void ProjectJsonImageBecomesSelfContainedAndReturnsItsUnityDependency()
        {
            const string folder = "Assets/__BabyCheeseProjectImage";
            const string imageFolder = folder + "/images";
            const string assetPath = folder + "/animation.json";
            const string imagePath = imageFolder + "/pixel.png";
            const string animation =
                "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":1," +
                "\"w\":1,\"h\":1,\"assets\":[{\"id\":\"image\",\"w\":1,\"h\":1," +
                "\"u\":\"images/\",\"p\":\"pixel.png\",\"e\":0}]," +
                "\"layers\":[{\"ty\":2,\"ind\":1,\"refId\":\"image\"," +
                "\"ip\":0,\"op\":1,\"ks\":{" +
                "\"o\":{\"a\":0,\"k\":100},\"r\":{\"a\":0,\"k\":0}," +
                "\"p\":{\"a\":0,\"k\":[0.5,0.5,0]}," +
                "\"a\":{\"a\":0,\"k\":[0.5,0.5,0]}," +
                "\"s\":{\"a\":0,\"k\":[100,100,100]}}}]}";
            byte[] png = Convert.FromBase64String(
                "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");

            try
            {
                Directory.CreateDirectory(imageFolder);
                File.WriteAllBytes(imagePath, png);
                File.WriteAllBytes(assetPath, Utf8(animation));
                AssetDatabase.ImportAsset(
                    imagePath,
                    ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);

                byte[] resolved = LottieNativeJsonResourceResolver.ResolveProjectImages(
                    "animation",
                    Utf8(animation),
                    assetPath,
                    out string[] referencedPaths);
                CollectionAssert.AreEqual(new[] { imagePath }, referencedPaths);
                AssetRecord directImage = JsonUtility.FromJson<AssetRoot>(
                    Encoding.UTF8.GetString(resolved)).assets[0];
                Assert.That(
                    directImage.p,
                    Is.EqualTo("data:image/png;base64," + Convert.ToBase64String(png)));
                Assert.That(directImage.u, Is.Empty);
                Assert.That(directImage.e, Is.EqualTo(1));

                AssetDatabase.ImportAsset(
                    imagePath,
                    ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                AssetDatabase.ImportAsset(
                    assetPath,
                    ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);

                var imported = AssetDatabase.LoadAssetAtPath<LottieAsset>(assetPath);
                Assert.That(imported, Is.Not.Null);
                Assert.That(imported.IsValid, Is.True, imported.ImportDiagnostic);
                AssetRecord importedImage = JsonUtility.FromJson<AssetRoot>(
                    Encoding.UTF8.GetString(imported.SourceJsonUtf8)).assets[0];
                Assert.That(importedImage.p, Does.StartWith("data:image/png;base64,"));

#if UNITY_EDITOR_OSX || UNITY_EDITOR_WIN || UNITY_EDITOR_LINUX
                var renderObject = new GameObject("Plain JSON Image Native Test");
                try
                {
                    var renderer = renderObject.AddComponent<LottieRenderer>();
                    renderer.BackendPreference = LottieBackendPreference.Native;
                    renderer.Asset = imported;
                    Assert.That(renderer.ActiveRenderPath, Is.EqualTo(RenderPath.Native));
                    var texture = renderer.OutputTexture as Texture2D;
                    Assert.That(texture, Is.Not.Null);
                    Assert.That(
                        Array.Exists(texture.GetPixels32(), pixel => pixel.a != 0),
                        Is.True,
                        "ThorVG produced no visible pixels for the embedded plain-JSON image.");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(renderObject);
                }
#endif

                var updatedPng = new byte[png.Length + 1];
                Array.Copy(png, updatedPng, png.Length);
                updatedPng[updatedPng.Length - 1] = 0x7f;
                File.WriteAllBytes(imagePath, updatedPng);
                AssetDatabase.ImportAsset(
                    imagePath,
                    ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

                imported = AssetDatabase.LoadAssetAtPath<LottieAsset>(assetPath);
                importedImage = JsonUtility.FromJson<AssetRoot>(
                    Encoding.UTF8.GetString(imported.SourceJsonUtf8)).assets[0];
                Assert.That(
                    importedImage.p,
                    Is.EqualTo(
                        "data:image/png;base64," + Convert.ToBase64String(updatedPng)),
                    "Changing the registered source image did not reimport the Lottie asset.");
            }
            finally
            {
                if (AssetDatabase.IsValidFolder(folder))
                    AssetDatabase.DeleteAsset(folder);
                else if (Directory.Exists(folder))
                    Directory.Delete(folder, true);
            }
        }

        [Test]
        public void CreatingMissingProjectImageReimportsOnlyItsDependentLottie()
        {
            const string folder = "Assets/__BabyCheeseMissingProjectImage";
            const string imageFolder = folder + "/images";
            const string assetPath = folder + "/animation.json";
            const string missingImagePath = imageFolder + "/missing.png";
            const string unrelatedImagePath = imageFolder + "/unrelated.png";
            const string animation =
                "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":1," +
                "\"w\":1,\"h\":1,\"assets\":[{\"id\":\"image\",\"w\":1,\"h\":1," +
                "\"u\":\"images/\",\"p\":\"missing.png\",\"e\":0}]," +
                "\"layers\":[{\"ty\":2,\"ind\":1,\"refId\":\"image\"," +
                "\"ip\":0,\"op\":1,\"ks\":{" +
                "\"o\":{\"a\":0,\"k\":100},\"r\":{\"a\":0,\"k\":0}," +
                "\"p\":{\"a\":0,\"k\":[0.5,0.5,0]}," +
                "\"a\":{\"a\":0,\"k\":[0.5,0.5,0]}," +
                "\"s\":{\"a\":0,\"k\":[100,100,100]}}}]}";
            byte[] png = Convert.FromBase64String(
                "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");

            LottieImporterTestImportObserver.Watch(assetPath);
            try
            {
                Directory.CreateDirectory(imageFolder);
                File.WriteAllBytes(assetPath, Utf8(animation));
                LogAssert.Expect(
                    LogType.Error,
                    "Lottie animation 'animation' JSON path '$.assets[0].p': " +
                    "project-local image reference 'images/missing.png' did not resolve " +
                    "to a Unity asset at requested path '" + missingImagePath + "'.");
                AssetDatabase.ImportAsset(
                    assetPath,
                    ImportAssetOptions.ForceSynchronousImport |
                    ImportAssetOptions.ForceUpdate);

                LottieAsset imported = AssetDatabase.LoadAssetAtPath<LottieAsset>(assetPath);
                Assert.That(imported, Is.Not.Null);
                Assert.That(imported.IsValid, Is.False);
                StringAssert.Contains(missingImagePath, imported.ImportDiagnostic);

                LottieImporterTestImportObserver.ResetCount();
                File.WriteAllBytes(unrelatedImagePath, png);
                AssetDatabase.ImportAsset(
                    unrelatedImagePath,
                    ImportAssetOptions.ForceSynchronousImport |
                    ImportAssetOptions.ForceUpdate);
                Assert.That(
                    LottieImporterTestImportObserver.ImportCount,
                    Is.Zero,
                    "Creating an unrelated project image reimported the Lottie asset.");

                File.WriteAllBytes(missingImagePath, png);
                AssetDatabase.ImportAsset(
                    missingImagePath,
                    ImportAssetOptions.ForceSynchronousImport |
                    ImportAssetOptions.ForceUpdate);

                Assert.That(
                    LottieImporterTestImportObserver.ImportCount,
                    Is.GreaterThan(0),
                    "Creating the exact missing dependency did not reimport the Lottie asset.");
                imported = AssetDatabase.LoadAssetAtPath<LottieAsset>(assetPath);
                Assert.That(imported, Is.Not.Null);
                Assert.That(imported.IsValid, Is.True, imported.ImportDiagnostic);
                AssetRecord importedImage = JsonUtility.FromJson<AssetRoot>(
                    Encoding.UTF8.GetString(imported.SourceJsonUtf8)).assets[0];
                Assert.That(
                    importedImage.p,
                    Is.EqualTo("data:image/png;base64," + Convert.ToBase64String(png)));
            }
            finally
            {
                LottieImporterTestImportObserver.StopWatching();
                if (AssetDatabase.IsValidFolder(folder))
                    AssetDatabase.DeleteAsset(folder);
                else if (Directory.Exists(folder))
                    Directory.Delete(folder, true);
            }
        }

        [Test]
        public void MissingProjectJsonImageNamesTheSourcePathAndJsonPointer()
        {
            const string json =
                "{\"assets\":[{\"id\":\"image\",\"u\":\"images/\"," +
                "\"p\":\"missing.png\"}]}";
            var dependencies = new System.Collections.Generic.List<string>();

            FormatException error = Assert.Throws<FormatException>(() =>
                LottieNativeJsonResourceResolver.ResolveProjectImages(
                    "hero",
                    Utf8(json),
                    "Assets/Animation/hero.json",
                    out _,
                    null,
                    dependencies.Add));

            StringAssert.Contains("animation 'hero'", error.Message);
            StringAssert.Contains("JSON path '$.assets[0].p'", error.Message);
            StringAssert.Contains("Assets/Animation/images/missing.png", error.Message);
            CollectionAssert.AreEqual(
                new[] { "Assets/Animation/images/missing.png" },
                dependencies);
        }

        [Test]
        public void ProjectJsonFontIsEmbeddedSelectedAndRegisteredForReimport()
        {
            const string folder = "Assets/__BabyCheeseProjectFont";
            const string fontFolder = folder + "/fonts";
            const string assetPath = folder + "/animation.json";
            const string fontPath = fontFolder + "/Project.ttf";
            const string latinFont =
                "Packages/com.babycheese.lottie/Editor/Fonts/Bundled/NotoSans-VF.ttf.bytes";
            const string replacementFont =
                "Packages/com.babycheese.lottie/Editor/Fonts/Bundled/NotoSansSC-VF.ttf.bytes";
            const string animation =
                "{\"v\":\"5.12.2\",\"fr\":30,\"ip\":0,\"op\":2,\"w\":64,\"h\":64," +
                "\"fonts\":{\"list\":[{\"fName\":\"Project\",\"fFamily\":\"Project\"," +
                "\"fStyle\":\"Regular\",\"fPath\":\"fonts/Project.ttf\"}]}," +
                "\"layers\":[{\"ddd\":0,\"ty\":5,\"ind\":1,\"nm\":\"Text\",\"sr\":1," +
                "\"st\":0,\"ip\":0,\"op\":2,\"ks\":{\"o\":{\"a\":0,\"k\":100}," +
                "\"r\":{\"a\":0,\"k\":0},\"p\":{\"a\":0,\"k\":[8,32,0]}," +
                "\"a\":{\"a\":0,\"k\":[0,0,0]},\"s\":{\"a\":0,\"k\":[100,100,100]}}," +
                "\"t\":{\"d\":{\"k\":[{\"t\":0,\"s\":{\"s\":32,\"f\":\"Project\"," +
                "\"t\":\"A\",\"j\":0,\"tr\":0,\"lh\":38.4,\"ls\":0," +
                "\"fc\":[1,1,1],\"sc\":[0,0,0],\"sw\":0,\"of\":false}}]},\"a\":[]}}]}";

            try
            {
                Directory.CreateDirectory(fontFolder);
                File.Copy(latinFont, fontPath, true);
                File.WriteAllBytes(assetPath, Utf8(animation));
                AssetDatabase.ImportAsset(
                    fontPath,
                    ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);

                byte[] resolved = LottieNativeJsonResourceResolver.ResolveProjectImages(
                    "animation",
                    Utf8(animation),
                    assetPath,
                    out string[] referencedPaths);
                CollectionAssert.AreEqual(new[] { fontPath }, referencedPaths);
                string dataUri = JObject.Parse(Encoding.UTF8.GetString(resolved))
                    ["fonts"]?["list"]?[0]?.Value<string>("fPath");
                Assert.That(dataUri, Does.StartWith("data:font/ttf;base64,"));
                int comma = dataUri.IndexOf(',');
                CollectionAssert.AreEqual(
                    File.ReadAllBytes(latinFont),
                    Convert.FromBase64String(dataUri.Substring(comma + 1)));

                AssetDatabase.ImportAsset(
                    fontPath,
                    ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                AssetDatabase.ImportAsset(
                    assetPath,
                    ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                var imported = AssetDatabase.LoadAssetAtPath<LottieAsset>(assetPath);
                Assert.That(imported, Is.Not.Null);
                Assert.That(imported.IsValid, Is.True, imported.ImportDiagnostic);
                LottieTextFontPlan firstPlan = FindFontPlan(imported.TextPlan, "Project");
                Assert.That(firstPlan, Is.Not.Null);
                Assert.That(firstPlan.Source, Is.EqualTo(LottieFontSource.Embedded));
                Assert.That(firstPlan.SourceReference, Is.EqualTo("embedded:data-uri"));
                byte[] firstSubset = firstPlan.Bytes.ToArray();

                File.Copy(replacementFont, fontPath, true);
                AssetDatabase.ImportAsset(
                    fontPath,
                    ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

                imported = AssetDatabase.LoadAssetAtPath<LottieAsset>(assetPath);
                Assert.That(imported, Is.Not.Null);
                LottieTextFontPlan replacementPlan = FindFontPlan(imported.TextPlan, "Project");
                Assert.That(replacementPlan, Is.Not.Null);
                CollectionAssert.AreNotEqual(
                    firstSubset,
                    replacementPlan.Bytes.ToArray(),
                    "Changing the registered source font did not reimport the Lottie asset.");
            }
            finally
            {
                if (AssetDatabase.IsValidFolder(folder))
                    AssetDatabase.DeleteAsset(folder);
                else if (Directory.Exists(folder))
                    Directory.Delete(folder, true);
            }
        }

        [Test]
        public void MissingAndUnsafeProjectJsonFontsNameTheSourceAndJsonPath()
        {
            const string missing =
                "{\"fonts\":{\"list\":[{\"fName\":\"Missing\"," +
                "\"fPath\":\"fonts/missing.ttf\"}]}}";
            var dependencies = new System.Collections.Generic.List<string>();
            FormatException missingError = Assert.Throws<FormatException>(() =>
                LottieNativeJsonResourceResolver.ResolveProjectImages(
                    "hero",
                    Utf8(missing),
                    "Assets/Animation/hero.json",
                    out _,
                    null,
                    dependencies.Add));
            StringAssert.Contains("animation 'hero'", missingError.Message);
            StringAssert.Contains("JSON path '$.fonts.list[0].fPath'", missingError.Message);
            StringAssert.Contains("Assets/Animation/fonts/missing.ttf", missingError.Message);
            CollectionAssert.AreEqual(
                new[] { "Assets/Animation/fonts/missing.ttf" },
                dependencies);

            const string unsafeJson =
                "{\"fonts\":{\"list\":[{\"fName\":\"Unsafe\"," +
                "\"fPath\":\"../escape.ttf\"}]}}";
            FormatException unsafeError = Assert.Throws<FormatException>(() =>
                LottieNativeJsonResourceResolver.ResolveProjectImages(
                    "hero",
                    Utf8(unsafeJson),
                    "Assets/Animation/hero.json",
                    out _));
            StringAssert.Contains("animation 'hero'", unsafeError.Message);
            StringAssert.Contains("JSON path '$.fonts.list[0].fPath'", unsafeError.Message);
            StringAssert.Contains("unsafe path", unsafeError.Message);
        }

        [Test]
        public void ExistingProjectResourcesRequireOrdinalPathCasing()
        {
            const string folder = "Assets/__BabyCheeseProjectResourceCasing";
            const string imageFolder = folder + "/Images";
            const string fontFolder = folder + "/Fonts";
            const string imagePath = imageFolder + "/Pixel.png";
            const string fontPath = fontFolder + "/Project.ttf";
            const string bundledFont =
                "Packages/com.babycheese.lottie/Editor/Fonts/Bundled/NotoSans-VF.ttf.bytes";
            byte[] png = Convert.FromBase64String(
                "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");

            try
            {
                Directory.CreateDirectory(imageFolder);
                Directory.CreateDirectory(fontFolder);
                File.WriteAllBytes(imagePath, png);
                File.Copy(bundledFont, fontPath, true);
                AssetDatabase.ImportAsset(
                    imagePath,
                    ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                AssetDatabase.ImportAsset(
                    fontPath,
                    ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);

                const string imageJson =
                    "{\"assets\":[{\"id\":\"image\",\"u\":\"images/\"," +
                    "\"p\":\"pixel.png\"}]}";
                FormatException imageError = Assert.Throws<FormatException>(() =>
                    LottieNativeJsonResourceResolver.ResolveProjectImages(
                        "image-case",
                        Utf8(imageJson),
                        folder + "/animation.json",
                        out _));
                StringAssert.Contains(
                    folder + "/images/pixel.png",
                    imageError.Message);
                StringAssert.Contains(imagePath, imageError.Message);
                StringAssert.Contains("casing must match exactly", imageError.Message);

                const string fontJson =
                    "{\"fonts\":{\"list\":[{\"fName\":\"Project\"," +
                    "\"fPath\":\"fonts/project.ttf\"}]}}";
                FormatException fontError = Assert.Throws<FormatException>(() =>
                    LottieNativeJsonResourceResolver.ResolveProjectImages(
                        "font-case",
                        Utf8(fontJson),
                        folder + "/animation.json",
                        out _));
                StringAssert.Contains(
                    folder + "/fonts/project.ttf",
                    fontError.Message);
                StringAssert.Contains(fontPath, fontError.Message);
                StringAssert.Contains("casing must match exactly", fontError.Message);
            }
            finally
            {
                if (AssetDatabase.IsValidFolder(folder))
                    AssetDatabase.DeleteAsset(folder);
                else if (Directory.Exists(folder))
                    Directory.Delete(folder, true);
            }
        }

        [Test]
        public void ProjectFontsRejectUnsupportedTypeSignatureAndOversizedFileBeforeEmbedding()
        {
            const string folder = "Assets/__BabyCheeseProjectFontSafety";
            const string json =
                "{\"fonts\":{\"list\":[{\"fName\":\"Unsafe\",\"fPath\":\"fonts/Unsafe.__EXT__\"}]}}";
            const string bundledFont =
                "Packages/com.babycheese.lottie/Editor/Fonts/Bundled/NotoSans-VF.ttf.bytes";
            string fontFolder = folder + "/fonts";
            try
            {
                Directory.CreateDirectory(fontFolder);

                string unknownPath = fontFolder + "/Unsafe.bin";
                File.WriteAllBytes(unknownPath, Encoding.ASCII.GetBytes("OTTO"));
                FormatException typeError = Assert.Throws<FormatException>(() =>
                    LottieNativeJsonResourceResolver.ResolveProjectImages(
                        "font-type",
                        Utf8(json.Replace(".__EXT__", ".bin")),
                        folder + "/animation.json",
                        out _));
                StringAssert.Contains("must use .ttf, .otf, .ttc, .otc, .woff, or .woff2", typeError.Message);

                string fakePath = fontFolder + "/Unsafe.ttf";
                File.Copy(bundledFont, fakePath, true);
                AssetDatabase.ImportAsset(
                    fakePath,
                    ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                File.WriteAllBytes(fakePath, Encoding.ASCII.GetBytes("NOPE"));
                FormatException signatureError = Assert.Throws<FormatException>(() =>
                    LottieNativeJsonResourceResolver.ResolveProjectImages(
                        "font-signature",
                        Utf8(json.Replace(".__EXT__", ".ttf")),
                        folder + "/animation.json",
                        out _));
                StringAssert.Contains("signature required by '.ttf'", signatureError.Message);

                using (var stream = new FileStream(fakePath, FileMode.Create, FileAccess.Write))
                {
                    stream.Write(new byte[] { 0x00, 0x01, 0x00, 0x00 }, 0, 4);
                    stream.SetLength(32L * 1024L * 1024L + 1L);
                }
                FormatException sizeError = Assert.Throws<FormatException>(() =>
                    LottieNativeJsonResourceResolver.ResolveProjectImages(
                        "font-size",
                        Utf8(json.Replace(".__EXT__", ".ttf")),
                        folder + "/animation.json",
                        out _));
                StringAssert.Contains("per-resource", sizeError.Message);
            }
            finally
            {
                if (AssetDatabase.IsValidFolder(folder))
                    AssetDatabase.DeleteAsset(folder);
                else if (Directory.Exists(folder))
                    Directory.Delete(folder, true);
            }
        }

        [Test]
        public void DotLottieImporterStoresSelfContainedNativeJsonForEmbeddedImages()
        {
            const string assetPath = "Assets/__BabyCheeseEmbeddedImage.lottie";
            const string manifest =
                "{\"version\":\"1\",\"activeAnimationId\":\"hero\"," +
                "\"animations\":[{\"id\":\"hero\"}]}";
            const string animation =
                "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":1," +
                "\"w\":1,\"h\":1,\"assets\":[{\"id\":\"image\"," +
                "\"u\":\"images/\",\"p\":\"pixel.png\",\"e\":0}]," +
                "\"layers\":[{\"ty\":2,\"ind\":1,\"refId\":\"image\"," +
                "\"ip\":0,\"op\":1,\"ks\":{}}]}";
            byte[] png = Convert.FromBase64String(
                "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");

            try
            {
                File.WriteAllBytes(
                    assetPath,
                    CreateZip(
                        ("manifest.json", Utf8(manifest)),
                        ("animations/hero.json", Utf8(animation)),
                        ("images/pixel.png", png)));
                AssetDatabase.ImportAsset(
                    assetPath,
                    ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);

                var imported = AssetDatabase.LoadAssetAtPath<LottieAsset>(assetPath);
                Assert.That(imported, Is.Not.Null);
                Assert.That(imported.IsValid, Is.True, imported.ImportDiagnostic);
                AssetRoot root = JsonUtility.FromJson<AssetRoot>(
                    Encoding.UTF8.GetString(imported.SourceJsonUtf8));
                AssetRecord image = root.assets[0];
                Assert.That(image.p, Does.StartWith("data:image/png;base64,"));
                Assert.That(image.u, Is.Empty);
                Assert.That(image.e, Is.EqualTo(1));
            }
            finally
            {
                if (File.Exists(assetPath))
                {
                    AssetDatabase.ClearImporterOverride(assetPath);
                    AssetDatabase.DeleteAsset(assetPath);
                }
            }
        }

        [Test]
        public void RepeatedResourcesUseOneAggregatePayloadAllowanceBeforeBase64Encoding()
        {
            const int resourceBytes = 32 * 1024 * 1024;
            const string json =
                "{\"assets\":[{\"id\":\"first\",\"p\":\"first.png\"}," +
                "{\"id\":\"again\",\"p\":\"first.png\"}," +
                "{\"id\":\"second\",\"p\":\"second.png\"}]}";
            byte[] first = PngBytes(resourceBytes);
            byte[] second = PngBytes(resourceBytes);

            byte[] resolved = LottieNativeJsonResourceResolver.Resolve(
                "hero",
                Utf8(json),
                Content(
                    "hero",
                    Utf8(json),
                    Resource("first", "i/first.png", first, "hero"),
                    Resource("second", "i/second.png", second, "hero")));
            Assert.That(resolved.Length, Is.GreaterThan(resourceBytes));

            second = PngBytes(resourceBytes + 1);
            FormatException error = Assert.Throws<FormatException>(() =>
                LottieNativeJsonResourceResolver.Resolve(
                    "hero",
                    Utf8(json),
                    Content(
                        "hero",
                        Utf8(json),
                        Resource("first", "i/first.png", first, "hero"),
                        Resource("second", "i/second.png", second, "hero"))));
            StringAssert.Contains("aggregate limit", error.Message);
        }

        [Test]
        public void DuplicateImageReferencesReuseOneEncodedPayload()
        {
            const int resourceBytes = 4 * 1024 * 1024;
            const int referenceCount = 8;
            var uniqueEntries = new StringBuilder("{\"assets\":[");
            var sharedEntries = new StringBuilder("{\"assets\":[");
            for (var index = 0; index < referenceCount; index++)
            {
                if (index > 0)
                {
                    uniqueEntries.Append(',');
                    sharedEntries.Append(',');
                }
                uniqueEntries.Append("{\"id\":\"a").Append(index)
                    .Append("\",\"p\":\"img").Append(index).Append(".png\"}");
                sharedEntries.Append("{\"id\":\"a").Append(index)
                    .Append("\",\"p\":\"img0.png\"}");
            }
            uniqueEntries.Append("]}");
            sharedEntries.Append("]}");

            var uniqueImages = new LottieContainerResource[referenceCount];
            for (var index = 0; index < referenceCount; index++)
            {
                uniqueImages[index] = Resource(
                    "img" + index,
                    "i/img" + index + ".png",
                    PngBytes(resourceBytes),
                    "hero");
            }

            var uniqueEncodes = 0;
            string uniqueJson = uniqueEntries.ToString();
            byte[] uniqueResolved = LottieNativeJsonResourceResolver.Resolve(
                "hero",
                Utf8(uniqueJson),
                Content("hero", Utf8(uniqueJson), uniqueImages),
                out _,
                (progress, stage) =>
                {
                    if (stage.StartsWith("Encoding image resource", StringComparison.Ordinal))
                        uniqueEncodes++;
                    return false;
                });

            var sharedEncodes = 0;
            string sharedJson = sharedEntries.ToString();
            byte[] sharedResolved = LottieNativeJsonResourceResolver.Resolve(
                "hero",
                Utf8(sharedJson),
                Content("hero", Utf8(sharedJson), uniqueImages[0]),
                out _,
                (progress, stage) =>
                {
                    if (stage.StartsWith("Encoding image resource", StringComparison.Ordinal))
                        sharedEncodes++;
                    return false;
                });

            // Both runs embed eight identically sized payloads, but the duplicate
            // references must reuse one encode so reference count cannot multiply
            // live base64 memory.
            Assert.That(uniqueEncodes, Is.EqualTo(referenceCount));
            Assert.That(sharedEncodes, Is.EqualTo(1));
            Assert.That(sharedResolved.Length, Is.EqualTo(uniqueResolved.Length));
        }

        private static LottieContainerContent Content(
            string animationId,
            byte[] jsonUtf8,
            params LottieContainerResource[] images)
        {
            return new LottieContainerContent(
                animationId,
                new[] { new LottieContainerAnimation(animationId, jsonUtf8) },
                images,
                Array.Empty<LottieContainerResource>(),
                Array.Empty<LottieContainerResource>());
        }

        private static LottieContainerResource Resource(
            string id,
            string path,
            byte[] bytes,
            params string[] animationIds)
        {
            return new LottieContainerResource(id, path, bytes, animationIds);
        }

        private static byte[] Utf8(string value)
        {
            return Encoding.UTF8.GetBytes(value);
        }

        private static byte[] PngBytes(int length)
        {
            var bytes = new byte[length];
            bytes[0] = 0x89;
            bytes[1] = 0x50;
            bytes[2] = 0x4e;
            bytes[3] = 0x47;
            bytes[4] = 0x0d;
            bytes[5] = 0x0a;
            bytes[6] = 0x1a;
            bytes[7] = 0x0a;
            return bytes;
        }

        private static LottieTextFontPlan FindFontPlan(LottieTextPlan plan, string id)
        {
            if (plan == null)
                return null;
            ReadOnlySpan<LottieTextFontPlan> fonts = plan.Fonts;
            for (var index = 0; index < fonts.Length; index++)
            {
                if (fonts[index] != null &&
                    string.Equals(fonts[index].Id, id, StringComparison.Ordinal))
                {
                    return fonts[index];
                }
            }
            return null;
        }

        private static byte[] CreateZip(params (string Path, byte[] Bytes)[] entries)
        {
            using (var output = new MemoryStream())
            {
                using (var archive = new ZipArchive(output, ZipArchiveMode.Create, true))
                {
                    for (var index = 0; index < entries.Length; index++)
                    {
                        ZipArchiveEntry entry = archive.CreateEntry(entries[index].Path);
                        using (Stream stream = entry.Open())
                            stream.Write(entries[index].Bytes, 0, entries[index].Bytes.Length);
                    }
                }
                return output.ToArray();
            }
        }

        [Serializable]
        private sealed class AssetRoot
        {
            public string nm;
            public AssetRecord[] assets;
        }

        [Serializable]
        private sealed class AssetRecord
        {
            public string p;
            public string u;
            public int e;
        }
    }
}
