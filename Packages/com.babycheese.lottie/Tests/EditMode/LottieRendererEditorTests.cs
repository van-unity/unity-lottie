using System;
using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BabyCheese.Lottie.Tests
{
    public sealed class LottieRendererEditorTests
    {
        private GameObject gameObject;
        private LottieAsset asset;
        private LottieAsset replacementAsset;
        private LottieAnimatorController first;
        private LottieAnimatorController second;
        private LottieAnimatorController explicitController;

        [TearDown]
        public void TearDown()
        {
            if (gameObject != null)
                Object.DestroyImmediate(gameObject);
            if (asset != null)
                Object.DestroyImmediate(asset);
            if (replacementAsset != null)
                Object.DestroyImmediate(replacementAsset);
            if (first != null)
                Object.DestroyImmediate(first);
            if (second != null)
                Object.DestroyImmediate(second);
            if (explicitController != null)
                Object.DestroyImmediate(explicitController);
        }

        [Test]
        public void EmbeddedSelectorKeepsManifestOrderAndMarksTheInitialMachine()
        {
            CreateStateMachineSource();

            string[] labels = BabyCheese.Lottie.Editor.LottieRendererEditor.BuildEmbeddedMachineOptions(
                asset,
                out string[] ids);

            Assert.That(labels, Is.EqualTo(new[]
            {
                "Direct Animation (No State Machine)",
                "First Machine (first)",
                "Second Machine (second) — Initial"
            }));
            Assert.That(ids, Is.EqualTo(new[] { string.Empty, "first", "second" }));
        }

        [Test]
        public void InspectorSelectionHonorsDirectOptOutAndExplicitControllerPrecedence()
        {
            CreateStateMachineSource();
            gameObject = new GameObject("Renderer Inspector Test");
            gameObject.SetActive(false);
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.Asset = asset;

            Assert.That(
                BabyCheese.Lottie.Editor.LottieRendererEditor.ApplyEmbeddedMachineSelection(
                    renderer,
                    "second"),
                Is.True);
            Assert.That(renderer.SelectedEmbeddedStateMachineId, Is.EqualTo("second"));
            Assert.That(renderer.DebugController, Is.SameAs(second));

            renderer.Controller = explicitController;
            Assert.That(
                BabyCheese.Lottie.Editor.LottieRendererEditor.ApplyEmbeddedMachineSelection(
                    renderer,
                    "first"),
                Is.True);
            Assert.That(renderer.SelectedEmbeddedStateMachineId, Is.EqualTo("first"));
            Assert.That(renderer.DebugController, Is.SameAs(explicitController));

            Assert.That(
                BabyCheese.Lottie.Editor.LottieRendererEditor.ApplyEmbeddedMachineSelection(
                    renderer,
                    string.Empty),
                Is.True);
            Assert.That(renderer.SelectedEmbeddedStateMachineId, Is.Empty);
            Assert.That(renderer.DebugController, Is.SameAs(explicitController));

            renderer.Controller = null;
            Assert.That(renderer.DebugController, Is.Null);
            Assert.That(renderer.Asset, Is.SameAs(asset));
        }

        [UnityTest]
        public IEnumerator SerializedAssetSwapClearsThePreviousEmbeddedController()
        {
            CreateStateMachineSource();
            replacementAsset = ScriptableObject.CreateInstance<LottieAsset>();
            gameObject = new GameObject("Renderer Inspector Asset Swap Test");
            gameObject.SetActive(false);
            var renderer = gameObject.AddComponent<LottieRenderer>();
            renderer.Asset = asset;
            Assert.That(
                BabyCheese.Lottie.Editor.LottieRendererEditor.ApplyEmbeddedMachineSelection(
                    renderer,
                    "second"),
                Is.True);

            var serialized = new SerializedObject(renderer);
            serialized.FindProperty("asset").objectReferenceValue = replacementAsset;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            bool validationCycleCompleted = false;
            void MarkValidationCycleCompleted() => validationCycleCompleted = true;
            EditorApplication.delayCall += MarkValidationCycleCompleted;
            try
            {
                double validationDeadline = EditorApplication.timeSinceStartup + 5d;
                while (!validationCycleCompleted &&
                       EditorApplication.timeSinceStartup < validationDeadline)
                    yield return null;
                Assert.That(validationCycleCompleted, Is.True, "The editor validation callback did not run.");
            }
            finally
            {
                EditorApplication.delayCall -= MarkValidationCycleCompleted;
            }

            Assert.That(renderer.Asset, Is.SameAs(replacementAsset));
            Assert.That(renderer.SelectedEmbeddedStateMachineId, Is.Empty);
            Assert.That(renderer.DebugController, Is.Null);
        }

        [Test]
        public void CustomInspectorCanBindTheTaskThreeSerializedState()
        {
            gameObject = new GameObject("Renderer Inspector Binding Test");
            gameObject.SetActive(false);
            var renderer = gameObject.AddComponent<LottieRenderer>();
            UnityEditor.Editor inspector = UnityEditor.Editor.CreateEditor(
                renderer,
                typeof(BabyCheese.Lottie.Editor.LottieRendererEditor));
            try
            {
                Assert.That(
                    inspector,
                    Is.TypeOf<BabyCheese.Lottie.Editor.LottieRendererEditor>());
                var serialized = new SerializedObject(renderer);
                Assert.That(serialized.FindProperty("backgroundColor"), Is.Not.Null);
                Assert.That(serialized.FindProperty("embeddedStateMachineId"), Is.Not.Null);
                Assert.That(serialized.FindProperty("openUrlPolicy"), Is.Not.Null);
                Assert.That(
                    serialized.FindProperty("openUrlPolicy.requireUserInteraction"),
                    Is.Not.Null);
                Assert.That(serialized.FindProperty("openUrlPolicy.allowedPatterns"), Is.Not.Null);
            }
            finally
            {
                if (inspector != null)
                    Object.DestroyImmediate(inspector);
            }
        }

        private void CreateStateMachineSource()
        {
            asset = ScriptableObject.CreateInstance<LottieAsset>();
            first = CreateController("first", "First Machine", false);
            second = CreateController("second", "Second Machine", true);
            explicitController = CreateController("explicit", "Explicit Machine", false);
            asset.SetEmbeddedControllers(new[] { first, second }, second);
        }

        private static LottieAnimatorController CreateController(
            string id,
            string name,
            bool manifestInitial)
        {
            var controller = ScriptableObject.CreateInstance<LottieAnimatorController>();
            controller.SetDotLottieV2ImportedData(
                id,
                name,
                manifestInitial,
                $"s/{id}.json",
                "editor-test",
                Array.Empty<byte>(),
                string.Empty,
                Array.Empty<LottieAnimatorState>(),
                Array.Empty<LottieAnimatorParameter>(),
                Array.Empty<LottieAnimatorTransition>(),
                Array.Empty<LottieAnimatorInteraction>(),
                string.Empty);
            return controller;
        }
    }
}
