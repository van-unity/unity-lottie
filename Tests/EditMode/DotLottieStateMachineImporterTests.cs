using System;
using System.Collections.Generic;
using System.Text;
using BabyCheese.Lottie.Editor;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BabyCheese.Lottie.Tests
{
    public sealed class DotLottieStateMachineImporterTests
    {
        private readonly List<Object> created = new();

        [TearDown]
        public void DestroyCreatedObjects()
        {
            for (var index = created.Count - 1; index >= 0; index--)
            {
                if (created[index] != null)
                    Object.DestroyImmediate(created[index]);
            }
            created.Clear();
        }

        [Test]
        public void KitchenSinkPreservesEveryNormativeFieldAndDeclarationOrder()
        {
            string json = KitchenSinkJson();
            LottieAnimatorController controller = Import(json);

            Assert.That(controller.SemanticMode, Is.EqualTo(LottieAnimatorSemanticMode.DotLottieV2));
            Assert.That(controller.MachineId, Is.EqualTo("machine"));
            Assert.That(controller.MachineName, Is.EqualTo("Machine Name"));
            Assert.That(controller.IsImporterOwned, Is.True);
            Assert.That(controller.IsManifestInitial, Is.True);
            Assert.That(controller.SourcePath, Is.EqualTo("s/machine.json"));
            Assert.That(controller.SourceHash, Has.Length.EqualTo(64));
            Assert.That(controller.SourceJsonUtf8.ToArray(), Is.EqualTo(Encoding.UTF8.GetBytes(json)));
            Assert.That(controller.TryValidate(out string failure), Is.True, failure);
            Assert.That(controller.IsRunnable, Is.True, controller.ExecutionDiagnostic);
            Assert.That(controller.ExecutionDiagnostic, Is.Empty);

            Assert.That(controller.States.Length, Is.EqualTo(3));
            Assert.That(controller.States[0].Name, Is.EqualTo("global"));
            Assert.That(controller.States[0].Kind, Is.EqualTo(LottieAnimatorStateKind.Global));
            Assert.That(controller.States[1].Name, Is.EqualTo("idle"));
            LottieAnimatorState idle = controller.States[1];
            Assert.That(idle.AnimationId, Is.EqualTo("one"));
            Assert.That(idle.Motion.AnimationId, Is.EqualTo("one"));
            Assert.That(idle.HasLoop, Is.True);
            Assert.That(idle.Loop, Is.True);
            Assert.That(idle.HasLoopCount, Is.True);
            Assert.That(idle.LoopCount, Is.EqualTo(2));
            Assert.That(idle.HasAutoplay, Is.True);
            Assert.That(idle.Autoplay, Is.False);
            Assert.That(idle.HasFinal, Is.True);
            Assert.That(idle.Final, Is.False);
            Assert.That(idle.PlaybackMode, Is.EqualTo(LottieAnimatorPlaybackMode.ReverseBounce));
            Assert.That(idle.V2Speed, Is.EqualTo(-1.25d));
            Assert.That(idle.Segment, Is.EqualTo("marker"));
            Assert.That(idle.BackgroundColor, Is.EqualTo(uint.MaxValue));
            Assert.That(idle.EntryActions.Length, Is.EqualTo(13));
            Assert.That(idle.EntryActions[0].Type, Is.EqualTo(LottieAnimatorActionType.OpenUrl));
            Assert.That(idle.EntryActions[0].Url.Kind, Is.EqualTo(LottieAnimatorOperandKind.InputReference));
            Assert.That(idle.EntryActions[1].Type, Is.EqualTo(LottieAnimatorActionType.SetTheme));
            Assert.That(idle.EntryActions[2].Value.InputName, Is.EqualTo("otherNumber"));
            Assert.That(idle.EntryActions[3].HasValue, Is.False);
            Assert.That(idle.EntryActions[3].Value.NumericValue, Is.EqualTo(1d));
            Assert.That(idle.EntryActions[12].Type, Is.EqualTo(LottieAnimatorActionType.FireCustomEvent));
            Assert.That(idle.ExitActions[0].HasValue, Is.False);
            Assert.That(idle.ExitActions[0].Value.NumericValue, Is.Zero);

            Assert.That(controller.Parameters.Length, Is.EqualTo(7));
            Assert.That(controller.Parameters[0].Type, Is.EqualTo(LottieAnimatorParameterType.Numeric));
            Assert.That(controller.Parameters[0].DefaultNumeric, Is.EqualTo(1.5d));
            Assert.That(controller.Parameters[2].DefaultString, Is.EqualTo("hello"));
            Assert.That(controller.Parameters[4].DefaultBool, Is.True);
            Assert.That(controller.Parameters[6].Type, Is.EqualTo(LottieAnimatorParameterType.Event));

            Assert.That(controller.Transitions.Length, Is.EqualTo(3));
            Assert.That(controller.Transitions[0].SourceStateId, Is.EqualTo("global"));
            Assert.That(controller.Transitions[1].Conditions.Length, Is.EqualTo(4));
            Assert.That(
                controller.Transitions[1].Conditions[0].Comparison,
                Is.EqualTo(LottieAnimatorComparison.GreaterThanOrEqual));
            Assert.That(
                controller.Transitions[1].Conditions[1].CompareTo.InputName,
                Is.EqualTo("otherText"));
            Assert.That(controller.Transitions[2].Kind, Is.EqualTo(LottieAnimatorTransitionKind.Tweened));
            Assert.That(controller.Transitions[2].Duration, Is.EqualTo(0.25d));
            Assert.That(
                controller.Transitions[2].Easing.ToArray(),
                Is.EqualTo(new[] { 0.1d, 0.2d, 0.3d, 0.4d }));

            Assert.That(controller.Interactions.Length, Is.EqualTo(8));
            Assert.That(controller.Interactions[0].Type, Is.EqualTo(LottieAnimatorInteractionType.PointerUp));
            Assert.That(controller.Interactions[0].LayerName, Is.EqualTo("Button"));
            Assert.That(controller.Interactions[3].Type, Is.EqualTo(LottieAnimatorInteractionType.PointerMove));
            Assert.That(controller.Interactions[6].StateName, Is.EqualTo("active"));
            Assert.That(controller.Interactions[7].Type, Is.EqualTo(LottieAnimatorInteractionType.OnLoopComplete));

            StringAssert.Contains("GlobalState", controller.SourceDiagnostic);
            StringAssert.Contains("PointerMove", controller.SourceDiagnostic);
            StringAssert.Contains("SetNumeric defaults to 0", controller.SourceDiagnostic);
        }

        [Test]
        public void OfficialCompatibilityFormsAreExplicitWarningsNotSilentRepairs()
        {
            string json =
                "{\"initial\":\"idle\",\"inputs\":[{\"type\":\"Boolean\",\"name\":\"ready\",\"value\":false}]," +
                "\"states\":[{\"name\":\"idle\",\"type\":\"PlaybackState\",\"animation\":\"\"," +
                "\"entryActions\":[{\"type\":\"SetBoolean\",\"inputName\":\"ready\"}]}," +
                "{\"name\":\"global\",\"type\":\"GlobalState\",\"transitions\":[{\"type\":\"Transition\",\"toState\":\"idle\"," +
                "\"guards\":[{\"type\":\"Boolean\",\"inputName\":\"ready\",\"conditionType\":\"equals\",\"compareTo\":true}]}]}]," +
                "\"interactions\":[{\"type\":\"PointerMove\",\"layerName\":\"Layer\",\"actions\":[]}]}";

            LottieAnimatorController controller = Import(json);

            Assert.That(controller.States[0].AnimationId, Is.Empty);
            Assert.That(controller.States[0].EntryActions[0].HasValue, Is.False);
            Assert.That(controller.States[0].EntryActions[0].Value.BooleanValue, Is.True);
            StringAssert.Contains("empty animation", controller.SourceDiagnostic);
            StringAssert.Contains("omitted transitions", controller.SourceDiagnostic);
            StringAssert.Contains("SetBoolean defaults to true", controller.SourceDiagnostic);
            StringAssert.Contains("PointerMove", controller.SourceDiagnostic);
            StringAssert.Contains("casing 'equals'", controller.SourceDiagnostic);
        }

        [Test]
        public void ImportedNamesMayCollideByHashButHashLookupFailsSafely()
        {
            const string first = "nbVEtMiBg";
            const string second = "nBfgqvbq3";
            Assert.That(
                LottieAnimatorController.StringToHash(first),
                Is.EqualTo(LottieAnimatorController.StringToHash(second)));
            string json =
                "{\"initial\":\"" + first + "\",\"states\":[" +
                "{\"name\":\"" + first + "\",\"type\":\"PlaybackState\",\"animation\":\"one\",\"transitions\":[]}," +
                "{\"name\":\"" + second + "\",\"type\":\"PlaybackState\",\"animation\":\"one\",\"transitions\":[]}]," +
                "\"inputs\":[{\"type\":\"Event\",\"name\":\"" + first + "\"},{\"type\":\"Event\",\"name\":\"" + second + "\"}]}";

            LottieAnimatorController controller = Import(json);

            Assert.That(controller.TryValidate(out string failure), Is.True, failure);
            Assert.That(controller.HasState(first), Is.True);
            Assert.That(controller.HasState(second), Is.True);
            Assert.That(
                controller.HasState(LottieAnimatorController.StringToHash(first)),
                Is.False);
            Assert.That(
                controller.IndexOfParameterHash(LottieAnimatorController.StringToHash(first)),
                Is.EqualTo(-1));
        }

        [TestCase("{", "/", "malformed JSON")]
        [TestCase("[]", "/", "JSON object")]
        [TestCase("{\"initial\":\"idle\",\"states\":[],\"extra\":1}", "/extra", "unknown property")]
        [TestCase("{\"initial\":\"idle\",\"states\":[{\"name\":\"idle\",\"type\":\"Mystery\"}]}", "/states/0/type", "unknown state discriminator")]
        public void MalformedRootsUnknownPropertiesAndUnionTagsHaveExactDiagnostics(
            string json,
            string pointer,
            string expected)
        {
            FormatException error = Assert.Throws<FormatException>(() => Import(json));

            StringAssert.Contains("machine", error.Message);
            StringAssert.Contains("s/machine.json", error.Message);
            StringAssert.Contains(pointer, error.Message);
            StringAssert.Contains(expected, error.Message);
        }

        [Test]
        public void ReferencesAndTypedOperandsAreExactAndCaseSensitive()
        {
            string brokenState =
                "{\"initial\":\"Idle\",\"states\":[{\"name\":\"idle\",\"type\":\"PlaybackState\",\"animation\":\"one\",\"transitions\":[]}]}";
            StringAssert.Contains(
                "/initial",
                Assert.Throws<FormatException>(() => Import(brokenState)).Message);

            string brokenInput =
                "{\"initial\":\"idle\",\"inputs\":[{\"type\":\"String\",\"name\":\"text\",\"value\":\"x\"}]," +
                "\"states\":[{\"name\":\"idle\",\"type\":\"PlaybackState\",\"animation\":\"one\"," +
                "\"entryActions\":[{\"type\":\"SetNumeric\",\"inputName\":\"text\",\"value\":1}],\"transitions\":[]}]}";
            FormatException inputError = Assert.Throws<FormatException>(() => Import(brokenInput));
            StringAssert.Contains("/states/0/entryActions/0/inputName", inputError.Message);
            StringAssert.Contains("expected Numeric", inputError.Message);

            string brokenDestination =
                "{\"initial\":\"idle\",\"states\":[{\"name\":\"idle\",\"type\":\"PlaybackState\",\"animation\":\"one\"," +
                "\"transitions\":[{\"type\":\"Transition\",\"toState\":\"Idle\"}]}]}";
            FormatException destinationError = Assert.Throws<FormatException>(() => Import(brokenDestination));
            StringAssert.Contains("/states/0/transitions/0/toState", destinationError.Message);
            StringAssert.Contains("does not resolve", destinationError.Message);

            string unscopedTheme =
                "{\"initial\":\"idle\",\"states\":[{\"name\":\"idle\",\"type\":\"PlaybackState\",\"animation\":\"one\"," +
                "\"entryActions\":[{\"type\":\"SetTheme\",\"value\":\"theme\"}],\"transitions\":[]}]}";
            FormatException themeError = Assert.Throws<FormatException>(() =>
                Import(unscopedTheme, Array.Empty<string>()));
            StringAssert.Contains("/states/0/entryActions/0/value", themeError.Message);
            StringAssert.Contains("declared and compatible", themeError.Message);
        }

        [Test]
        public void FiniteDoubleValuesPreservePrecisionBeyondFloatRange()
        {
            string json =
                "{\"initial\":\"idle\",\"inputs\":[{\"type\":\"Numeric\",\"name\":\"large\",\"value\":1e100}]," +
                "\"states\":[{\"name\":\"idle\",\"type\":\"PlaybackState\",\"animation\":\"one\"," +
                "\"speed\":-1e100,\"transitions\":[{\"type\":\"Tweened\",\"toState\":\"idle\"," +
                "\"duration\":1e50,\"easing\":[0.12345678901234568,0.2,0.3,0.4]}]}]}";

            LottieAnimatorController controller = Import(json);

            Assert.That(controller.Parameters[0].DefaultNumeric, Is.EqualTo(1e100d));
            Assert.That(controller.States[0].V2Speed, Is.EqualTo(-1e100d));
            Assert.That(controller.Transitions[0].Duration, Is.EqualTo(1e50d));
            Assert.That(
                controller.Transitions[0].Easing[0],
                Is.EqualTo(0.12345678901234568d));
        }

        [Test]
        public void NumericEasingDepthAndCollectionBudgetsFailClosed()
        {
            string easing =
                "{\"initial\":\"idle\",\"states\":[{\"name\":\"idle\",\"type\":\"PlaybackState\",\"animation\":\"one\"," +
                "\"transitions\":[{\"type\":\"Tweened\",\"toState\":\"idle\",\"duration\":0.2,\"easing\":[0,1,2]}]}]}";
            StringAssert.Contains(
                "/states/0/transitions/0/easing",
                Assert.Throws<FormatException>(() => Import(easing)).Message);

            var oversizedInputs = new StringBuilder(
                "{\"initial\":\"idle\",\"states\":[{\"name\":\"idle\",\"type\":\"PlaybackState\",\"animation\":\"one\",\"transitions\":[]}],\"inputs\":[");
            for (var index = 0; index < 257; index++)
            {
                if (index > 0)
                    oversizedInputs.Append(',');
                oversizedInputs.Append("{\"type\":\"Event\",\"name\":\"e")
                    .Append(index).Append("\"}");
            }
            oversizedInputs.Append("]}");
            StringAssert.Contains(
                "maximum is 256",
                Assert.Throws<FormatException>(() => Import(oversizedInputs.ToString())).Message);

            string deep = "{\"initial\":\"idle\",\"states\":[]" +
                          new string('[', 70) + new string(']', 70) + "}";
            StringAssert.Contains(
                "malformed JSON",
                Assert.Throws<FormatException>(() => Import(deep)).Message);
        }

        private LottieAnimatorController Import(
            string json,
            string[] compatibleThemeAnimationIds = null)
        {
            LottieAsset animation = CreateMotion("one");
            var animations = new Dictionary<string, LottieAsset>(StringComparer.Ordinal)
            {
                ["one"] = animation
            };
            var themes = new[]
            {
                new LottieContainerResource(
                    "theme",
                    "t/theme.json",
                    Encoding.UTF8.GetBytes("{}"),
                    compatibleThemeAnimationIds ?? new[] { "one" })
            };
            var source = new LottieContainerStateMachine(
                "machine",
                "Machine Name",
                "s/machine.json",
                Encoding.UTF8.GetBytes(json));
            LottieAnimatorController controller = DotLottieStateMachineImporter.Import(
                source,
                true,
                animations,
                themes);
            created.Add(controller);
            return controller;
        }

        private LottieAsset CreateMotion(string id)
        {
            var vertices = new[]
            {
                new Vector3(-0.5f, -0.5f),
                new Vector3(0.5f, -0.5f),
                new Vector3(0.5f, 0.5f)
            };
            var colors = new[]
            {
                new Color32(255, 255, 255, 255),
                new Color32(255, 255, 255, 255),
                new Color32(255, 255, 255, 255)
            };
            byte[] baked = LottieBakedIrWriter.Write(new[]
            {
                new LottieBakedMeshFrame(
                    vertices,
                    colors,
                    new[] { 0, 1, 2 },
                    new Bounds(Vector3.zero, new Vector3(1f, 1f, 0f)))
            });
            var animation = ScriptableObject.CreateInstance<LottieAsset>();
            animation.SetImportedData(
                id,
                id,
                "5.12.1",
                32,
                32,
                30f,
                0f,
                30f,
                RenderPath.Mesh,
                LottieFeature.None,
                string.Empty,
                string.Empty,
                baked,
                Encoding.UTF8.GetBytes("{}"),
                Array.Empty<LottieMarker>());
            created.Add(animation);
            return animation;
        }

        private static string KitchenSinkJson()
        {
            return
                "{\"initial\":\"idle\",\"states\":[" +
                "{\"name\":\"global\",\"type\":\"GlobalState\",\"animation\":\"\",\"loop\":false," +
                "\"entryActions\":[],\"exitActions\":[],\"transitions\":[{\"type\":\"Transition\",\"toState\":\"idle\"}]}," +
                "{\"name\":\"idle\",\"type\":\"PlaybackState\",\"animation\":\"one\",\"loop\":true,\"loopCount\":2," +
                "\"autoplay\":false,\"final\":false,\"mode\":\"ReverseBounce\",\"speed\":-1.25,\"segment\":\"marker\"," +
                "\"backgroundColor\":4294967295,\"entryActions\":[" +
                "{\"type\":\"OpenUrl\",\"url\":\"$text\",\"target\":\"_blank\"}," +
                "{\"type\":\"SetTheme\",\"value\":\"theme\"}," +
                "{\"type\":\"Increment\",\"inputName\":\"number\",\"value\":\"$otherNumber\"}," +
                "{\"type\":\"Decrement\",\"inputName\":\"number\"}," +
                "{\"type\":\"Toggle\",\"inputName\":\"flag\"}," +
                "{\"type\":\"SetBoolean\",\"inputName\":\"flag\",\"value\":\"$otherFlag\"}," +
                "{\"type\":\"SetString\",\"inputName\":\"text\",\"value\":\"$otherText\"}," +
                "{\"type\":\"SetNumeric\",\"inputName\":\"number\",\"value\":\"$otherNumber\"}," +
                "{\"type\":\"Fire\",\"inputName\":\"event\"}," +
                "{\"type\":\"Reset\",\"inputName\":\"text\"}," +
                "{\"type\":\"SetFrame\",\"value\":\"$number\"}," +
                "{\"type\":\"SetProgress\",\"value\":0.5}," +
                "{\"type\":\"FireCustomEvent\",\"value\":\"custom\"}]," +
                "\"exitActions\":[{\"type\":\"SetNumeric\",\"inputName\":\"number\"}]," +
                "\"transitions\":[{\"type\":\"Transition\",\"toState\":\"active\",\"guards\":[" +
                "{\"type\":\"Numeric\",\"inputName\":\"number\",\"conditionType\":\"GreaterThanOrEqual\",\"compareTo\":\"$otherNumber\"}," +
                "{\"type\":\"String\",\"inputName\":\"text\",\"conditionType\":\"Equal\",\"compareTo\":\"$otherText\"}," +
                "{\"type\":\"Boolean\",\"inputName\":\"flag\",\"conditionType\":\"NotEqual\",\"compareTo\":false}," +
                "{\"type\":\"Event\",\"inputName\":\"event\"}]}]}," +
                "{\"name\":\"active\",\"type\":\"PlaybackState\",\"animation\":\"one\"," +
                "\"transitions\":[{\"type\":\"Tweened\",\"toState\":\"idle\",\"duration\":0.25,\"easing\":[0.1,0.2,0.3,0.4]}]}]," +
                "\"interactions\":[" +
                "{\"type\":\"PointerUp\",\"layerName\":\"Button\",\"actions\":[]}," +
                "{\"type\":\"PointerDown\",\"actions\":[]}," +
                "{\"type\":\"PointerEnter\",\"actions\":[]}," +
                "{\"type\":\"PointerMove\",\"layerName\":\"Button\",\"actions\":[]}," +
                "{\"type\":\"PointerExit\",\"actions\":[]}," +
                "{\"type\":\"Click\",\"actions\":[]}," +
                "{\"type\":\"OnComplete\",\"stateName\":\"active\",\"actions\":[]}," +
                "{\"type\":\"OnLoopComplete\",\"stateName\":\"idle\",\"actions\":[]}]," +
                "\"inputs\":[" +
                "{\"type\":\"Numeric\",\"name\":\"number\",\"value\":1.5}," +
                "{\"type\":\"Numeric\",\"name\":\"otherNumber\",\"value\":2}," +
                "{\"type\":\"String\",\"name\":\"text\",\"value\":\"hello\"}," +
                "{\"type\":\"String\",\"name\":\"otherText\",\"value\":\"world\"}," +
                "{\"type\":\"Boolean\",\"name\":\"flag\",\"value\":true}," +
                "{\"type\":\"Boolean\",\"name\":\"otherFlag\",\"value\":false}," +
                "{\"type\":\"Event\",\"name\":\"event\"}]}";
        }
    }
}
