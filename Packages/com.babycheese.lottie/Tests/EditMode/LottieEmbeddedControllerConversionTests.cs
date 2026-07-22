using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using BabyCheese.Lottie.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BabyCheese.Lottie.Tests
{
    public sealed class LottieEmbeddedControllerConversionTests
    {
        private const string SourcePath = "Assets/__DotLottieEmbeddedControllers.lottie";
        private const string ExtractedPath = "Assets/__DotLottieExtractedController.asset";
        private const string KitchenSinkPath =
            "Packages/com.babycheese.lottie/Tests/Fixtures/DotLottieV2StateMachineKitchenSink.lottie";

        [SetUp]
        public void DeletePreviousFixtures()
        {
            Undo.ClearAll();
            AssetDatabase.DeleteAsset(ExtractedPath);
            AssetDatabase.DeleteAsset(SourcePath);
        }

        [TearDown]
        public void DeleteFixtures()
        {
            Undo.ClearAll();
            AssetDatabase.DeleteAsset(ExtractedPath);
            AssetDatabase.DeleteAsset(SourcePath);
        }

        [Test]
        public void ProjectOwnedKitchenSinkFixtureImportsForHumanInspection()
        {
            AssetDatabase.ImportAsset(
                KitchenSinkPath,
                ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);

            LottieAsset main = AssetDatabase.LoadAssetAtPath<LottieAsset>(KitchenSinkPath);
            Assert.That(main, Is.Not.Null);
            Assert.That(main.IsValid, Is.True, main.ImportDiagnostic);
            Assert.That(main.EmbeddedControllers.Length, Is.EqualTo(1));
            LottieAnimatorController controller = main.EmbeddedControllers[0];
            Assert.That(controller.MachineId, Is.EqualTo("kitchen-sink"));
            Assert.That(controller.IsManifestInitial, Is.True);
            Assert.That(controller.States.Length, Is.EqualTo(3));
            Assert.That(controller.Parameters.Length, Is.EqualTo(7));
            Assert.That(controller.Transitions.Length, Is.EqualTo(3));
            Assert.That(controller.Interactions.Length, Is.EqualTo(8));
            Assert.That(controller.IsRunnable, Is.True, controller.ExecutionDiagnostic);
            Assert.That(controller.TryValidate(out string failure), Is.True, failure);
            Assert.That(LottieAnimatorWindow.IsImporterOwnedController(controller), Is.True);
        }

        [Test]
        public void ImportCreatesStableControllerAndAnimationSubassetsWithDefaultMainAsset()
        {
            WriteSource("First Display", "Second Display", Machine("one", false));
            ImportSource();

            LottieAsset main = AssetDatabase.LoadAssetAtPath<LottieAsset>(SourcePath);
            Assert.That(main, Is.Not.Null);
            Assert.That(main.IsValid, Is.True, main.ImportDiagnostic);
            Assert.That(main.AnimationId, Is.EqualTo("two"));
            Assert.That(main.EmbeddedControllers.Length, Is.EqualTo(2));
            Assert.That(main.EmbeddedControllers[0].MachineId, Is.EqualTo("first"));
            Assert.That(main.InitialEmbeddedController, Is.SameAs(main.EmbeddedControllers[1]));

            Object[] subassets = AssetDatabase.LoadAllAssetsAtPath(SourcePath);
            Assert.That(subassets.OfType<LottieAsset>().Count(), Is.EqualTo(2));
            Assert.That(subassets.OfType<LottieAnimatorController>().Count(), Is.EqualTo(2));
            LottieAnimatorController first = main.EmbeddedControllers[0];
            Assert.That(first.States[0].Motion, Is.Not.Null);
            Assert.That(first.States[0].Motion.AnimationId, Is.EqualTo("one"));
            Assert.That(first.TryValidate(out string failure), Is.True, failure);
            Assert.That(first.IsRunnable, Is.True, first.ExecutionDiagnostic);
            Assert.That(LottieAnimatorWindow.IsImporterOwnedController(first), Is.True);

            Assert.That(
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(first, out string guid, out long localId),
                Is.True);
            Assert.That(
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(
                    first.States[0].Motion,
                    out string motionGuid,
                    out long motionLocalId),
                Is.True);
            Assert.That(
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(
                    main,
                    out string mainGuid,
                    out long mainLocalId),
                Is.True);

            AssetDatabase.ImportAsset(SourcePath, ImportAssetOptions.ForceSynchronousImport);
            main = AssetDatabase.LoadAssetAtPath<LottieAsset>(SourcePath);
            first = main.EmbeddedControllers[0];
            Assert.That(
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(first, out string reimportGuid, out long reimportLocalId),
                Is.True);
            Assert.That(reimportGuid, Is.EqualTo(guid));
            Assert.That(reimportLocalId, Is.EqualTo(localId));
            Assert.That(
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(
                    first.States[0].Motion,
                    out string reimportMotionGuid,
                    out long reimportMotionLocalId),
                Is.True);
            Assert.That(reimportMotionGuid, Is.EqualTo(motionGuid));
            Assert.That(reimportMotionLocalId, Is.EqualTo(motionLocalId));

            WriteSource(
                "First Display",
                "Second Display",
                Machine("one", false),
                true);
            ImportSource();
            main = AssetDatabase.LoadAssetAtPath<LottieAsset>(SourcePath);
            first = main.EmbeddedControllers[0];
            Assert.That(main.AnimationId, Is.EqualTo("two"));
            Assert.That(
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(
                    main,
                    out string reorderedMainGuid,
                    out long reorderedMainLocalId),
                Is.True);
            Assert.That(reorderedMainGuid, Is.EqualTo(mainGuid));
            Assert.That(reorderedMainLocalId, Is.EqualTo(mainLocalId));
            Assert.That(
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(
                    first.States[0].Motion,
                    out string reorderedMotionGuid,
                    out long reorderedMotionLocalId),
                Is.True);
            Assert.That(reorderedMotionGuid, Is.EqualTo(motionGuid));
            Assert.That(reorderedMotionLocalId, Is.EqualTo(motionLocalId));

            WriteSource("Renamed Display", "Second Display", Machine("one", false));
            ImportSource();
            main = AssetDatabase.LoadAssetAtPath<LottieAsset>(SourcePath);
            first = main.EmbeddedControllers[0];
            Assert.That(first.MachineName, Is.EqualTo("Renamed Display"));
            Assert.That(
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(first, out _, out long renamedLocalId),
                Is.True);
            Assert.That(renamedLocalId, Is.EqualTo(localId));
            Assert.That(first.States[0].Motion.AnimationId, Is.EqualTo("one"));
        }

        [Test]
        public void ExtractionIsDeepAtomicIndependentAndSurvivesSourceReimport()
        {
            WriteSource("First Display", "Second Display", Machine("one", false));
            ImportSource();
            LottieAsset main = AssetDatabase.LoadAssetAtPath<LottieAsset>(SourcePath);
            LottieAnimatorController imported = main.EmbeddedControllers[0];
            string importedHash = imported.SourceHash;

            Assert.That(
                LottieAnimatorWindow.TryExtractEditableCopy(
                    imported,
                    ExtractedPath,
                    out LottieAnimatorController extracted,
                    out string failure),
                Is.True,
                failure);
            Assert.That(extracted, Is.Not.Null);
            Assert.That(AssetDatabase.IsMainAsset(extracted), Is.True);
            Assert.That(extracted.IsImporterOwned, Is.False);
            Assert.That(LottieAnimatorWindow.IsImporterOwnedController(extracted), Is.False);
            Assert.That(extracted.SemanticMode, Is.EqualTo(LottieAnimatorSemanticMode.DotLottieV2));
            Assert.That(extracted.SourceHash, Is.EqualTo(importedHash));
            Assert.That(extracted.States.Length, Is.EqualTo(imported.States.Length));
            Assert.That(extracted.States[0], Is.Not.SameAs(imported.States[0]));
            Assert.That(extracted.States[0].Motion, Is.SameAs(imported.States[0].Motion));
            Assert.That(extracted.States[0].EntryActions.Length, Is.EqualTo(2));
            Assert.That(
                extracted.States[0].EntryActions[0],
                Is.Not.SameAs(imported.States[0].EntryActions[0]));
            Assert.That(extracted.TryValidate(out failure), Is.True, failure);

            Resources.UnloadAsset(extracted);
            extracted = AssetDatabase.LoadAssetAtPath<LottieAnimatorController>(ExtractedPath);
            Assert.That(extracted.SourceHash, Is.EqualTo(importedHash));
            Assert.That(extracted.IsImporterOwned, Is.False);
            Assert.That(extracted.States[0].V2Speed, Is.EqualTo(-1e100d));
            Assert.That(extracted.Parameters[0].DefaultNumeric, Is.EqualTo(1e100d));
            Assert.That(
                extracted.States[0].EntryActions[0].Type,
                Is.EqualTo(LottieAnimatorActionType.SetNumeric));
            Assert.That(
                extracted.States[0].EntryActions[1].Type,
                Is.EqualTo(LottieAnimatorActionType.FireCustomEvent));
            Assert.That(
                extracted.Interactions[0].Actions[0].Type,
                Is.EqualTo(LottieAnimatorActionType.Fire));

            Vector2 originalPosition = extracted.States[0].Position;
            Vector2 movedPosition = originalPosition + new Vector2(73f, 41f);
            LottieAnimatorWindow window = ScriptableObject.CreateInstance<LottieAnimatorWindow>();
            var serializedWindow = new SerializedObject(window);
            serializedWindow.FindProperty("controller").objectReferenceValue = extracted;
            serializedWindow.ApplyModifiedPropertiesWithoutUndo();
            try
            {
                window.SetStatePosition(extracted.States[0].Id, movedPosition);
                Assert.That(extracted.States[0].Position, Is.EqualTo(movedPosition));
                Undo.PerformUndo();
                Assert.That(extracted.States[0].Position, Is.EqualTo(originalPosition));
                Assert.That(
                    extracted.States[0].EntryActions[0].Type,
                    Is.EqualTo(LottieAnimatorActionType.SetNumeric));
                Undo.PerformRedo();
                Assert.That(extracted.States[0].Position, Is.EqualTo(movedPosition));
                Assert.That(
                    extracted.States[0].EntryActions[1].Type,
                    Is.EqualTo(LottieAnimatorActionType.FireCustomEvent));
            }
            finally
            {
                Object.DestroyImmediate(window);
            }

            WriteSource("Changed Import", "Second Display", Machine("one", true));
            ImportSource();
            main = AssetDatabase.LoadAssetAtPath<LottieAsset>(SourcePath);
            imported = main.EmbeddedControllers[0];
            Assert.That(imported.SourceHash, Is.Not.EqualTo(importedHash));
            extracted = AssetDatabase.LoadAssetAtPath<LottieAnimatorController>(ExtractedPath);
            Assert.That(extracted.SourceHash, Is.EqualTo(importedHash));
            Assert.That(extracted.States[0].HasFinal, Is.True);
            Assert.That(extracted.States[0].Final, Is.False);

            Assert.That(
                LottieAnimatorWindow.TryExtractEditableCopy(
                    imported,
                    string.Empty,
                    out LottieAnimatorController cancelled,
                    out failure),
                Is.False);
            Assert.That(cancelled, Is.Null);
            Assert.That(AssetDatabase.LoadAssetAtPath<LottieAnimatorController>(
                "Assets/__CancelledExtraction.asset"), Is.Null);
            Assert.That(
                LottieAnimatorWindow.TryExtractEditableCopy(
                    imported,
                    ExtractedPath,
                    out LottieAnimatorController duplicate,
                    out failure),
                Is.False);
            Assert.That(duplicate, Is.Null);
            StringAssert.Contains("already exists", failure);
        }

        [Test]
        public void ImportedWindowMutationEntrypointsLeaveTheGraphUnchanged()
        {
            WriteSource("First Display", "Second Display", Machine("one", false));
            ImportSource();
            LottieAnimatorController imported =
                AssetDatabase.LoadAssetAtPath<LottieAsset>(SourcePath).EmbeddedControllers[0];
            int stateCount = imported.States.Length;
            int transitionCount = imported.Transitions.Length;
            Vector2 position = imported.States[0].Position;

            LottieAnimatorWindow window = ScriptableObject.CreateInstance<LottieAnimatorWindow>();
            var serializedWindow = new SerializedObject(window);
            serializedWindow.FindProperty("controller").objectReferenceValue = imported;
            serializedWindow.ApplyModifiedPropertiesWithoutUndo();
            try
            {
                window.AddState(imported.States[0].Motion, Vector2.one * 300f);
                window.AddTransition(imported.States[0].Id, imported.States[0].Id);
                window.SetStatePosition(imported.States[0].Id, Vector2.one * 500f);
                window.SetEntryPosition(Vector2.one * 500f);
                window.RemoveState(imported.States[0].Id);
                window.RemoveTransition(
                    imported.Transitions.Length > 0 ? imported.Transitions[0].Id : "missing");

                Assert.That(imported.States.Length, Is.EqualTo(stateCount));
                Assert.That(imported.Transitions.Length, Is.EqualTo(transitionCount));
                Assert.That(imported.States[0].Position, Is.EqualTo(position));
                Assert.That(LottieAnimatorWindow.IsImporterOwnedController(imported), Is.True);
            }
            finally
            {
                Object.DestroyImmediate(window);
            }
        }

        [Test]
        public void ExtractedDotLottieUsesSerializedUndoAndRejectsUnityGraphStructureCommands()
        {
            WriteSource("First Display", "Second Display", Machine("one", false));
            ImportSource();
            LottieAnimatorController imported =
                AssetDatabase.LoadAssetAtPath<LottieAsset>(SourcePath).EmbeddedControllers[0];
            Assert.That(
                LottieAnimatorWindow.TryExtractEditableCopy(
                    imported,
                    ExtractedPath,
                    out LottieAnimatorController extracted,
                    out string failure),
                Is.True,
                failure);

            LottieAnimatorWindow window = ScriptableObject.CreateInstance<LottieAnimatorWindow>();
            var serializedWindow = new SerializedObject(window);
            serializedWindow.FindProperty("controller").objectReferenceValue = extracted;
            serializedWindow.ApplyModifiedPropertiesWithoutUndo();
            try
            {
                Assert.That(window.IsReadOnly, Is.False);
                Assert.That(window.CanEditGraphStructure, Is.False);
                int stateCount = extracted.States.Length;
                int transitionCount = extracted.Transitions.Length;
                string initialState = extracted.DefaultStateId;

                window.AddState(extracted.States[0].Motion, Vector2.one * 300f);
                window.AddTransition(extracted.States[0].Id, extracted.States[0].Id);
                window.RemoveState(extracted.States[0].Id);
                window.RemoveTransition("missing");
                window.SetDefaultState("missing");

                Assert.That(extracted.States.Length, Is.EqualTo(stateCount));
                Assert.That(extracted.Transitions.Length, Is.EqualTo(transitionCount));
                Assert.That(extracted.DefaultStateId, Is.EqualTo(initialState));

                Vector2 originalPosition = extracted.States[0].Position;
                Vector2 movedPosition = originalPosition + new Vector2(25f, 40f);
                window.SetStatePosition(extracted.States[0].Id, movedPosition);
                Assert.That(extracted.States[0].Position, Is.EqualTo(movedPosition));
                Undo.PerformUndo();
                Assert.That(extracted.States[0].Position, Is.EqualTo(originalPosition));
                Undo.PerformRedo();
                Assert.That(extracted.States[0].Position, Is.EqualTo(movedPosition));

                Undo.ClearAll();
                var serializedController = new SerializedObject(extracted);
                SerializedProperty state = serializedController
                    .FindProperty("states")
                    .GetArrayElementAtIndex(0);
                SerializedProperty interaction = serializedController
                    .FindProperty("interactions")
                    .GetArrayElementAtIndex(0);
                state.FindPropertyRelative("hasAutoplay").boolValue = true;
                state.FindPropertyRelative("autoplay").boolValue = true;
                interaction.FindPropertyRelative("type").enumValueIndex =
                    (int)LottieAnimatorInteractionType.PointerDown;
                Assert.That(serializedController.ApplyModifiedProperties(), Is.True);
                Assert.That(extracted.States[0].HasAutoplay, Is.True);
                Assert.That(extracted.States[0].Autoplay, Is.True);
                Assert.That(
                    extracted.Interactions[0].Type,
                    Is.EqualTo(LottieAnimatorInteractionType.PointerDown));

                Undo.PerformUndo();
                Assert.That(extracted.States[0].HasAutoplay, Is.False);
                Assert.That(
                    extracted.Interactions[0].Type,
                    Is.EqualTo(LottieAnimatorInteractionType.Click));
                Undo.PerformRedo();
                Assert.That(extracted.States[0].HasAutoplay, Is.True);
                Assert.That(
                    extracted.Interactions[0].Type,
                    Is.EqualTo(LottieAnimatorInteractionType.PointerDown));
                Assert.That(extracted.TryValidate(out failure), Is.True, failure);
            }
            finally
            {
                Object.DestroyImmediate(window);
            }
        }

        [Test]
        public void MalformedDeclaredMachineUsesVisibleInvalidMainAssetInsteadOfPartialAnimations()
        {
            WriteSource(
                "First Display",
                "Second Display",
                "{\"initial\":\"idle\",\"states\":[{\"name\":\"idle\",\"type\":\"Unknown\"}]}");
            LogAssert.Expect(
                LogType.Error,
                new System.Text.RegularExpressions.Regex(
                    "unknown state discriminator 'Unknown'"));
            ImportSource();

            LottieAsset main = AssetDatabase.LoadAssetAtPath<LottieAsset>(SourcePath);
            Assert.That(main, Is.Not.Null);
            Assert.That(main.IsValid, Is.False);
            StringAssert.Contains("s/first.json", main.ImportDiagnostic);
            StringAssert.Contains("/states/0/type", main.ImportDiagnostic);
            Assert.That(main.EmbeddedControllers.Length, Is.Zero);
            Assert.That(
                AssetDatabase.LoadAllAssetsAtPath(SourcePath)
                    .OfType<LottieAnimatorController>()
                    .Count(),
                Is.Zero);
        }

        private static void ImportSource()
        {
            AssetDatabase.ImportAsset(
                SourcePath,
                ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
        }

        private static void WriteSource(
            string firstDisplayName,
            string secondDisplayName,
            string firstMachine,
            bool reverseAnimations = false)
        {
            string animations = reverseAnimations
                ? "[{\"id\":\"two\"},{\"id\":\"one\"}]"
                : "[{\"id\":\"one\"},{\"id\":\"two\"}]";
            string manifest =
                "{\"version\":\"2\",\"initial\":{\"animation\":\"two\",\"stateMachine\":\"second\"}," +
                "\"animations\":" + animations + ",\"stateMachines\":[" +
                "{\"id\":\"first\",\"name\":\"" + firstDisplayName + "\"}," +
                "{\"id\":\"second\",\"name\":\"" + secondDisplayName + "\"}]}";
            byte[] archive = CreateZip(
                manifest,
                "a/one.json", Animation("One"),
                "a/two.json", Animation("Two"),
                "s/first.json", firstMachine,
                "s/second.json", Machine("two", false));
            File.WriteAllBytes(SourcePath, archive);
        }

        private static string Machine(string animationId, bool final)
        {
            return
                "{\"initial\":\"idle\",\"states\":[{\"name\":\"idle\",\"type\":\"PlaybackState\"," +
                "\"animation\":\"" + animationId + "\",\"final\":" +
                (final ? "true" : "false") + ",\"speed\":-1e100," +
                "\"entryActions\":[{\"type\":\"SetNumeric\",\"inputName\":\"count\",\"value\":2}," +
                "{\"type\":\"FireCustomEvent\",\"value\":\"entered\"}]," +
                "\"exitActions\":[{\"type\":\"Reset\",\"inputName\":\"count\"}],\"transitions\":[]}]," +
                "\"inputs\":[{\"type\":\"Numeric\",\"name\":\"count\",\"value\":1e100}," +
                "{\"type\":\"Event\",\"name\":\"pressed\"}]," +
                "\"interactions\":[{\"type\":\"Click\",\"actions\":[{\"type\":\"Fire\",\"inputName\":\"pressed\"}]}]}";
        }

        private static string Animation(string name)
        {
            return
                "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":30,\"w\":32,\"h\":32," +
                "\"nm\":\"" + name + "\",\"layers\":[]}";
        }

        private static byte[] CreateZip(string manifest, params string[] pathAndContent)
        {
            using (var output = new MemoryStream())
            {
                using (var archive = new ZipArchive(output, ZipArchiveMode.Create, true))
                {
                    WriteEntry(archive, "manifest.json", manifest);
                    for (var index = 0; index < pathAndContent.Length; index += 2)
                        WriteEntry(archive, pathAndContent[index], pathAndContent[index + 1]);
                }
                return output.ToArray();
            }
        }

        private static void WriteEntry(ZipArchive archive, string path, string content)
        {
            ZipArchiveEntry entry = archive.CreateEntry(
                path,
                System.IO.Compression.CompressionLevel.Optimal);
            byte[] bytes = Encoding.UTF8.GetBytes(content);
            using (Stream stream = entry.Open())
                stream.Write(bytes, 0, bytes.Length);
        }
    }
}
