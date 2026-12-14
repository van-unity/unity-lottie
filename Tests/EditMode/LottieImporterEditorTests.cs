using System;
using BabyCheese.Lottie.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BabyCheese.Lottie.Tests
{
    public sealed class LottieImporterEditorTests
    {
        [Test]
        public void MissingFontSlotNamesOnlyReferencesResolvedThroughBundledFallback()
        {
            var bundled = new LottieTextFontPlan(
                "NotoSans",
                "Noto Sans",
                "Regular",
                "bundled:NotoSans",
                LottieFontSource.BundledNoto,
                false,
                true,
                new byte[] { 1 });
            var mapped = new LottieTextFontPlan(
                "MappedFace",
                "Mapped Face",
                "Regular",
                "Assets/Mapped.ttf",
                LottieFontSource.DeveloperMapped,
                false,
                false,
                new byte[] { 2 });
            var documents = new[]
            {
                Document("MissingFace", "NotoSans"),
                Document("MissingFace", "NotoSans"),
                Document("MappedFace", "MappedFace")
            };
            var plan = new LottieTextPlan(
                new[] { bundled, mapped },
                new[]
                {
                    new LottieTextLayerPlan(
                        0,
                        0,
                        1,
                        "Text",
                        string.Empty,
                        false,
                        documents,
                        Array.Empty<LottieTextAnimatorPlan>())
                },
                Array.Empty<string>(),
                true);

            CollectionAssert.AreEqual(
                new[] { "MissingFace" },
                LottieImporterEditor.FindMissingFonts(plan));
        }

        [Test]
        public void AssigningAFontUpdatesOnePersistentExactNameSlot()
        {
            const string firstPath =
                "Packages/com.babycheese.lottie/Editor/Fonts/Bundled/NotoSans-VF.ttf.bytes";
            const string secondPath =
                "Packages/com.babycheese.lottie/Editor/Fonts/Bundled/NotoSansArabic-VF.ttf.bytes";
            TextAsset first = AssetDatabase.LoadAssetAtPath<TextAsset>(firstPath);
            TextAsset second = AssetDatabase.LoadAssetAtPath<TextAsset>(secondPath);
            Assert.That(first, Is.Not.Null, firstPath);
            Assert.That(second, Is.Not.Null, secondPath);
            var map = ScriptableObject.CreateInstance<LottieFontMapAsset>();
            try
            {
                map.AssignFontAsset("MissingFace", first);
                Assert.That(map.GetAssignedFontAsset("missingface"), Is.SameAs(first));
                map.AssignFontAsset("missingface", second);
                Assert.That(map.GetAssignedFontAsset("MissingFace"), Is.SameAs(second));

                var serialized = new SerializedObject(map);
                Assert.That(serialized.FindProperty("mappings").arraySize, Is.EqualTo(1));
                map.AssignFontAsset("MISSINGFACE", null);
                serialized.Update();
                Assert.That(serialized.FindProperty("mappings").arraySize, Is.Zero);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(map);
            }
        }

        [Test]
        public void ExistingJsonDiscoveryIsBoundedResumableAndCompletesOnlyAtTheEnd()
        {
            bool previousCompletion = SessionState.GetBool(
                LottieJsonImporterSelector.ExistingJsonScanSessionKey,
                false);
            try
            {
                const string harmlessAssetPath =
                    "Packages/com.babycheese.lottie/Editor/Import/LottieImporter.cs";
                string guid = AssetDatabase.AssetPathToGUID(harmlessAssetPath);
                Assert.That(guid, Is.Not.Empty, harmlessAssetPath);
                var guids = new string[
                    LottieJsonImporterSelector.ExistingJsonScanBatchSize * 2 + 1];
                for (var index = 0; index < guids.Length; index++)
                    guids[index] = guid;

                SessionState.SetBool(
                    LottieJsonImporterSelector.ExistingJsonScanSessionKey,
                    false);
                LottieJsonImporterSelector.BeginExistingJsonScan(guids);

                Assert.That(
                    LottieJsonImporterSelector.ProcessExistingJsonScanBatch(
                        double.PositiveInfinity),
                    Is.EqualTo(LottieJsonImporterSelector.ExistingJsonScanBatchSize));
                Assert.That(
                    SessionState.GetBool(
                        LottieJsonImporterSelector.ExistingJsonScanSessionKey,
                        false),
                    Is.False);

                Assert.That(
                    LottieJsonImporterSelector.ProcessExistingJsonScanBatch(
                        EditorApplication.timeSinceStartup - 1d),
                    Is.EqualTo(1),
                    "An elapsed time slice must still make bounded forward progress.");
                Assert.That(
                    SessionState.GetBool(
                        LottieJsonImporterSelector.ExistingJsonScanSessionKey,
                        false),
                    Is.False);

                Assert.That(
                    LottieJsonImporterSelector.ProcessExistingJsonScanBatch(
                        double.PositiveInfinity),
                    Is.EqualTo(LottieJsonImporterSelector.ExistingJsonScanBatchSize));
                Assert.That(
                    SessionState.GetBool(
                        LottieJsonImporterSelector.ExistingJsonScanSessionKey,
                        false),
                    Is.True);
            }
            finally
            {
                LottieJsonImporterSelector.BeginExistingJsonScan(
                    Array.Empty<string>());
                LottieJsonImporterSelector.ProcessExistingJsonScanBatch(
                    double.PositiveInfinity);
                SessionState.SetBool(
                    LottieJsonImporterSelector.ExistingJsonScanSessionKey,
                    previousCompletion);
                if (!previousCompletion)
                    LottieJsonImporterSelector.ScheduleExistingJsonScan();
            }
        }

        private static LottieTextDocumentKeyframe Document(
            string requestedFont,
            string resolvedFont)
        {
            return new LottieTextDocumentKeyframe(
                0f,
                "Text",
                requestedFont,
                24f,
                28f,
                0f,
                0f,
                LottieTextJustification.Left,
                Color.white,
                Color.clear,
                0f,
                false,
                Vector2.zero,
                Vector2.zero,
                Array.Empty<LottieTextBakedRun>(),
                resolvedFont);
        }
    }
}
