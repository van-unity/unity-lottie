using System;
using System.Collections.Generic;
using System.Text;
using BabyCheese.Lottie.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BabyCheese.Lottie.Tests
{
    public sealed class DotLottieStateMachineRuntimeTests
    {
        private const string GoldenTracePath =
            "Packages/com.babycheese.lottie/Tests/Fixtures/DotLottieV2RuntimeGoldenTraces.json";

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
        public void GoldenTracePinsOfficialRuntimeCommitAndCompatibilityDecisions()
        {
            TextAsset trace = AssetDatabase.LoadAssetAtPath<TextAsset>(GoldenTracePath);
            Assert.That(trace, Is.Not.Null);
            StringAssert.Contains("b098d84dbe5e1d24114c655d17d0469afe500069", trace.text);
            StringAssert.Contains("immediate-fallthrough-no-crossfade", trace.text);
            StringAssert.Contains("accepted-pending-last-write-wins", trace.text);
            StringAssert.Contains("non-positive-set_speed-is-ignored", trace.text);
        }

        [Test]
        public void GlobalGuardedTransitionWinsBeforeFallbackAndLocalTransitions()
        {
            LottieAnimatorController controller = Import(
                "{\"initial\":\"idle\",\"inputs\":[{\"type\":\"Numeric\",\"name\":\"n\",\"value\":2}]," +
                "\"states\":[" +
                State("idle", "[{\"type\":\"Transition\",\"toState\":\"local\"}]") + "," +
                "{\"name\":\"global\",\"type\":\"GlobalState\",\"transitions\":[" +
                "{\"type\":\"Transition\",\"toState\":\"globalGuarded\",\"guards\":[" +
                "{\"type\":\"Numeric\",\"inputName\":\"n\",\"conditionType\":\"Equal\",\"compareTo\":2}]}," +
                "{\"type\":\"Transition\",\"toState\":\"globalFallback\"}]}," +
                State("local") + "," + State("globalGuarded") + "," +
                State("globalFallback") + "]}");
            var runtime = new LottieAnimatorRuntime(controller);
            runtime.ResetForStart();

            Assert.That(
                runtime.TrySelectDotLottieTransition(
                    out LottieAnimatorState destination,
                    out _,
                    out bool fromGlobal),
                Is.True);
            Assert.That(fromGlobal, Is.True);
            Assert.That(destination.Name, Is.EqualTo("globalGuarded"));

            Assert.That(runtime.SetNumeric("n", 0d), Is.True);
            Assert.That(
                runtime.TrySelectDotLottieTransition(out destination, out _, out fromGlobal),
                Is.True);
            Assert.That(fromGlobal, Is.True);
            Assert.That(destination.Name, Is.EqualTo("globalFallback"));
        }

        [TestCase("Equal", 2d, 2d, true)]
        [TestCase("NotEqual", 2d, 3d, true)]
        [TestCase("LessThan", 2d, 3d, true)]
        [TestCase("LessThanOrEqual", 2d, 2d, true)]
        [TestCase("GreaterThan", 3d, 2d, true)]
        [TestCase("GreaterThanOrEqual", 2d, 2d, true)]
        [TestCase("GreaterThan", 2d, 2d, false)]
        public void NumericGuardsImplementEveryOperator(
            string comparison,
            double value,
            double compareTo,
            bool expected)
        {
            LottieAnimatorController controller = Import(
                "{\"initial\":\"idle\",\"inputs\":[{\"type\":\"Numeric\",\"name\":\"n\",\"value\":" +
                value.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}]," +
                "\"states\":[" + State(
                    "idle",
                    "[{\"type\":\"Transition\",\"toState\":\"target\",\"guards\":[" +
                    "{\"type\":\"Numeric\",\"inputName\":\"n\",\"conditionType\":\"" +
                    comparison + "\",\"compareTo\":" +
                    compareTo.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}]}]") +
                "," + State("target") + "]}");
            var runtime = new LottieAnimatorRuntime(controller);
            runtime.ResetForStart();

            Assert.That(
                runtime.TrySelectDotLottieTransition(out _, out _, out _),
                Is.EqualTo(expected));
        }

        [Test]
        public void TypedReferenceGuardsAreAndedAndStringsRemainCaseSensitive()
        {
            LottieAnimatorController controller = Import(
                "{\"initial\":\"idle\",\"inputs\":[" +
                "{\"type\":\"String\",\"name\":\"left\",\"value\":\"Exact\"}," +
                "{\"type\":\"String\",\"name\":\"right\",\"value\":\"Exact\"}," +
                "{\"type\":\"Boolean\",\"name\":\"a\",\"value\":true}," +
                "{\"type\":\"Boolean\",\"name\":\"b\",\"value\":true}]," +
                "\"states\":[" + State(
                    "idle",
                    "[{\"type\":\"Transition\",\"toState\":\"target\",\"guards\":[" +
                    "{\"type\":\"String\",\"inputName\":\"left\",\"conditionType\":\"Equal\",\"compareTo\":\"$right\"}," +
                    "{\"type\":\"Boolean\",\"inputName\":\"a\",\"conditionType\":\"Equal\",\"compareTo\":\"$b\"}]}]") +
                "," + State("target") + "]}");
            var runtime = new LottieAnimatorRuntime(controller);
            runtime.ResetForStart();

            Assert.That(runtime.TrySelectDotLottieTransition(out _, out _, out _), Is.True);
            Assert.That(runtime.SetString("right", "exact"), Is.True);
            Assert.That(runtime.TrySelectDotLottieTransition(out _, out _, out _), Is.False);
            Assert.That(runtime.SetString("right", "Exact"), Is.True);
            Assert.That(runtime.SetBoolean("b", false), Is.True);
            Assert.That(runtime.TrySelectDotLottieTransition(out _, out _, out _), Is.False);
        }

        [Test]
        public void EventSlotIsLastWriteWinsAndConsumptionIsExplicitlyTransactional()
        {
            LottieAnimatorController controller = Import(
                "{\"initial\":\"idle\",\"inputs\":[" +
                "{\"type\":\"Event\",\"name\":\"first\"},{\"type\":\"Event\",\"name\":\"second\"}]," +
                "\"states\":[" + State(
                    "idle",
                    "[{\"type\":\"Transition\",\"toState\":\"one\",\"guards\":[{\"type\":\"Event\",\"inputName\":\"first\"}]}," +
                    "{\"type\":\"Transition\",\"toState\":\"two\",\"guards\":[{\"type\":\"Event\",\"inputName\":\"second\"}]}]") +
                "," + State("one") + "," + State("two") + "]}");
            var runtime = new LottieAnimatorRuntime(controller);
            runtime.ResetForStart();

            Assert.That(runtime.FireEvent("first"), Is.True);
            Assert.That(runtime.FireEvent("second"), Is.True);
            Assert.That(runtime.PendingEventName, Is.EqualTo("second"));
            Assert.That(
                runtime.TrySelectDotLottieTransition(
                    out LottieAnimatorState destination,
                    out _,
                    out _),
                Is.True);
            Assert.That(destination.Name, Is.EqualTo("two"));
            Assert.That(runtime.PendingEventName, Is.EqualTo("second"));

            runtime.ConsumePendingEvent();
            Assert.That(runtime.HasPendingEvent, Is.False);
        }

        [Test]
        public void InputActionsApplyDefaultsReferencesResetAndOrderedFire()
        {
            LottieAnimatorController controller = Import(
                "{\"initial\":\"idle\",\"inputs\":[" +
                "{\"type\":\"Numeric\",\"name\":\"n\",\"value\":2}," +
                "{\"type\":\"Numeric\",\"name\":\"amount\",\"value\":3}," +
                "{\"type\":\"String\",\"name\":\"text\",\"value\":\"old\"}," +
                "{\"type\":\"String\",\"name\":\"source\",\"value\":\"new\"}," +
                "{\"type\":\"Boolean\",\"name\":\"flag\",\"value\":false}," +
                "{\"type\":\"Event\",\"name\":\"go\"}]," +
                "\"states\":[{\"name\":\"idle\",\"type\":\"PlaybackState\",\"animation\":\"one\"," +
                "\"entryActions\":[" +
                "{\"type\":\"Increment\",\"inputName\":\"n\"}," +
                "{\"type\":\"Decrement\",\"inputName\":\"n\",\"value\":\"$amount\"}," +
                "{\"type\":\"Toggle\",\"inputName\":\"flag\"}," +
                "{\"type\":\"SetString\",\"inputName\":\"text\",\"value\":\"$source\"}," +
                "{\"type\":\"SetNumeric\",\"inputName\":\"n\",\"value\":7}," +
                "{\"type\":\"Reset\",\"inputName\":\"n\"}," +
                "{\"type\":\"Fire\",\"inputName\":\"go\"}],\"transitions\":[]}]}");
            var runtime = new LottieAnimatorRuntime(controller);
            runtime.ResetForStart();

            ReadOnlySpan<LottieAnimatorAction> actions = controller.DefaultState.EntryActions;
            for (var index = 0; index < actions.Length; index++)
            {
                Assert.That(
                    runtime.TryApplyInputAction(actions[index], out _, out _, out _),
                    Is.True,
                    actions[index].Type.ToString());
            }

            Assert.That(runtime.TryGetNumeric("n", out double numeric), Is.True);
            Assert.That(numeric, Is.EqualTo(2d));
            Assert.That(runtime.TryGetBoolean("flag", out bool flag), Is.True);
            Assert.That(flag, Is.True);
            Assert.That(runtime.TryGetString("text", out string text), Is.True);
            Assert.That(text, Is.EqualTo("new"));
            Assert.That(runtime.PendingEventName, Is.EqualTo("go"));
        }

        [Test]
        public void SetActionsUsePublishedCompatibilityDefaults()
        {
            LottieAnimatorController controller = Import(
                "{\"initial\":\"idle\",\"inputs\":[" +
                "{\"type\":\"Numeric\",\"name\":\"number\",\"value\":4}," +
                "{\"type\":\"String\",\"name\":\"text\",\"value\":\"old\"}," +
                "{\"type\":\"Boolean\",\"name\":\"flag\",\"value\":false}]," +
                "\"states\":[{\"name\":\"idle\",\"type\":\"PlaybackState\"," +
                "\"animation\":\"one\",\"entryActions\":[" +
                "{\"type\":\"SetNumeric\",\"inputName\":\"number\"}," +
                "{\"type\":\"SetString\",\"inputName\":\"text\"}," +
                "{\"type\":\"SetBoolean\",\"inputName\":\"flag\"}]," +
                "\"transitions\":[]}]}" );
            var runtime = new LottieAnimatorRuntime(controller);
            runtime.ResetForStart();

            ReadOnlySpan<LottieAnimatorAction> actions = controller.DefaultState.EntryActions;
            for (var index = 0; index < actions.Length; index++)
                Assert.That(runtime.TryApplyInputAction(actions[index], out _, out _, out _), Is.True);

            Assert.That(runtime.TryGetNumeric("number", out double number), Is.True);
            Assert.That(number, Is.Zero);
            Assert.That(runtime.TryGetString("text", out string text), Is.True);
            Assert.That(text, Is.Empty);
            Assert.That(runtime.TryGetBoolean("flag", out bool flag), Is.True);
            Assert.That(flag, Is.True);
        }

        [Test]
        public void ExactStringApisRemainCanonicalWhenRuntimeHashesCollide()
        {
            const string first = "input-539599";
            const string second = "input-722382";
            Assert.That(
                LottieAnimatorController.StringToHash(first),
                Is.EqualTo(LottieAnimatorController.StringToHash(second)));
            LottieAnimatorController controller = Import(
                "{\"initial\":\"" + first + "\",\"inputs\":[" +
                "{\"type\":\"Numeric\",\"name\":\"" + first + "\",\"value\":1}," +
                "{\"type\":\"Numeric\",\"name\":\"" + second + "\",\"value\":2}]," +
                "\"states\":[" + State(first) + "," + State(second) + "]}");
            var runtime = new LottieAnimatorRuntime(controller);
            runtime.ResetForStart();

            Assert.That(runtime.SetNumeric(first, 11d), Is.True);
            Assert.That(runtime.SetNumeric(second, 22d), Is.True);
            Assert.That(runtime.TryGetNumeric(first, out double firstValue), Is.True);
            Assert.That(runtime.TryGetNumeric(second, out double secondValue), Is.True);
            Assert.That(firstValue, Is.EqualTo(11d));
            Assert.That(secondValue, Is.EqualTo(22d));
            Assert.That(controller.HasState(first), Is.True);
            Assert.That(
                controller.HasState(LottieAnimatorController.StringToHash(first)),
                Is.False,
                "ambiguous hash lookup must fail without rejecting exact v2 names");
        }

        [Test]
        public void TweenLocksScalarInputsButRetainsPendingEventsAndUsesCubicTiming()
        {
            LottieAnimatorController controller = Import(
                "{\"initial\":\"idle\",\"inputs\":[" +
                "{\"type\":\"Numeric\",\"name\":\"n\",\"value\":0}," +
                "{\"type\":\"Event\",\"name\":\"go\"}],\"states\":[" +
                State("idle") + "," + State("target") + "]}");
            var runtime = new LottieAnimatorRuntime(controller);
            runtime.ResetForStart();
            var transition = new LottieAnimatorTransition("t", "idle", "target");
            transition.SetDotLottieV2Data(
                LottieAnimatorTransitionKind.Tweened,
                1d,
                new[] { 0d, 0d, 1d, 1d },
                Array.Empty<LottieAnimatorCondition>());

            Assert.That(
                runtime.BeginTween(
                    controller.FindStateByName("target"),
                    transition,
                    0f,
                    1f,
                    true),
                Is.True);
            Assert.That(runtime.SetNumeric("n", 1d), Is.False);
            Assert.That(runtime.FireEvent("go"), Is.True);
            Assert.That(runtime.PendingEventName, Is.EqualTo("go"));
            Assert.That(runtime.AdvanceTween(0.5f, out float time, out bool completed), Is.True);
            Assert.That(completed, Is.False);
            Assert.That(time, Is.EqualTo(0.5f).Within(0.0001f));
            Assert.That(runtime.AdvanceTween(0.5f, out time, out completed), Is.True);
            Assert.That(completed, Is.True);
            Assert.That(time, Is.EqualTo(1f));
        }

        [Test]
        public void WarmedTransitionEvaluationAllocatesNoManagedMemory()
        {
            LottieAnimatorController controller = Import(
                "{\"initial\":\"idle\",\"inputs\":[{\"type\":\"Numeric\",\"name\":\"n\",\"value\":0}]," +
                "\"states\":[" + State(
                    "idle",
                    "[{\"type\":\"Transition\",\"toState\":\"target\",\"guards\":[" +
                    "{\"type\":\"Numeric\",\"inputName\":\"n\",\"conditionType\":\"GreaterThan\",\"compareTo\":1}]}]") +
                "," + State("target") + "]}");
            var runtime = new LottieAnimatorRuntime(controller);
            runtime.ResetForStart();
            for (var index = 0; index < 16; index++)
                runtime.TrySelectDotLottieTransition(out _, out _, out _);

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (var index = 0; index < 2048; index++)
                runtime.TrySelectDotLottieTransition(out _, out _, out _);
            long after = GC.GetAllocatedBytesForCurrentThread();

            LottieGcAccounting.AssertZeroAllocations(
                after - before,
                "Warmed dotLottie transition selection allocated managed memory.");
        }

        [Test]
        public void MultipleGlobalStatesFailWithPinnedCompatibilityDiagnostic()
        {
            FormatException exception = Assert.Throws<FormatException>(() => Import(
                "{\"initial\":\"one\",\"states\":[" +
                "{\"name\":\"one\",\"type\":\"GlobalState\",\"transitions\":[]}," +
                "{\"name\":\"two\",\"type\":\"GlobalState\",\"transitions\":[]}]}"));
            StringAssert.Contains("/states/1/type", exception.Message);
            StringAssert.Contains("multiple GlobalState", exception.Message);
            StringAssert.Contains("dotlottie-rs", exception.Message);
        }

        [TestCase("Forward", true)]
        [TestCase("Reverse", false)]
        [TestCase("Bounce", true)]
        [TestCase("ReverseBounce", false)]
        public void NegativeStateSpeedIsIgnoredForEveryPinnedPlaybackMode(
            string mode,
            bool expectedForward)
        {
            LottieAnimatorController controller = Import(
                "{\"initial\":\"idle\",\"states\":[{\"name\":\"idle\"," +
                "\"type\":\"PlaybackState\",\"animation\":\"one\",\"mode\":\"" + mode +
                "\",\"speed\":-2,\"transitions\":[]}]}" );
            var runtime = new LottieAnimatorRuntime(controller);
            runtime.ResetForStart();

            Assert.That(runtime.EffectivePlaybackSpeed, Is.EqualTo(1d));
            Assert.That(runtime.PlaybackForward, Is.EqualTo(expectedForward));
        }

        [Test]
        public void StateEntrySpeedDoesNotLeakAcrossMissingInvalidOrTweenedStates()
        {
            LottieAnimatorController controller = Import(
                "{\"initial\":\"fast\",\"states\":[" +
                "{\"name\":\"fast\",\"type\":\"PlaybackState\",\"animation\":\"one\",\"speed\":2,\"transitions\":[]}," +
                "{\"name\":\"missing\",\"type\":\"PlaybackState\",\"animation\":\"one\",\"transitions\":[]}," +
                "{\"name\":\"invalid\",\"type\":\"PlaybackState\",\"animation\":\"one\",\"speed\":0,\"transitions\":[]}]}");
            var runtime = new LottieAnimatorRuntime(controller);
            LottieAnimatorState fast = controller.FindStateByName("fast");
            LottieAnimatorState missing = controller.FindStateByName("missing");
            LottieAnimatorState invalid = controller.FindStateByName("invalid");

            runtime.ResetForStart();
            Assert.That(runtime.EffectivePlaybackSpeed, Is.EqualTo(2d));
            runtime.SetCurrentState(missing);
            runtime.ResetPlaybackForState(missing);
            Assert.That(runtime.EffectivePlaybackSpeed, Is.EqualTo(1d));
            runtime.SetCurrentState(fast);
            runtime.ResetPlaybackForState(fast);
            Assert.That(runtime.EffectivePlaybackSpeed, Is.EqualTo(2d));
            runtime.SetCurrentState(invalid);
            runtime.ResetPlaybackForState(invalid);
            Assert.That(runtime.EffectivePlaybackSpeed, Is.EqualTo(1d));

            runtime.SetCurrentState(fast);
            runtime.ResetPlaybackForState(fast);
            var transition = new LottieAnimatorTransition("fast-missing", "fast", "missing");
            transition.SetDotLottieV2Data(
                LottieAnimatorTransitionKind.Tweened,
                1d,
                new[] { 0d, 0d, 1d, 1d },
                Array.Empty<LottieAnimatorCondition>());
            Assert.That(runtime.BeginTween(missing, transition, 0f, 1f, true), Is.True);
            Assert.That(runtime.CompleteTween(), Is.SameAs(missing));
            Assert.That(runtime.EffectivePlaybackSpeed, Is.EqualTo(1d));
        }

        [Test]
        public void GlobalStateCanBeInitialAndDestinationWithoutLosingItsLifetime()
        {
            LottieAnimatorController controller = Import(
                "{\"initial\":\"global\",\"inputs\":[{\"type\":\"Boolean\",\"name\":\"route\",\"value\":true}]," +
                "\"states\":[" +
                "{\"name\":\"global\",\"type\":\"GlobalState\",\"transitions\":[" +
                "{\"type\":\"Transition\",\"toState\":\"playback\",\"guards\":[" +
                "{\"type\":\"Boolean\",\"inputName\":\"route\",\"conditionType\":\"Equal\",\"compareTo\":true}]}]}," +
                State("playback", "[{\"type\":\"Transition\",\"toState\":\"global\"}]") + "]}");
            var runtime = new LottieAnimatorRuntime(controller);
            runtime.ResetForStart();

            Assert.That(runtime.CurrentState.Name, Is.EqualTo("global"));
            Assert.That(
                runtime.TrySelectDotLottieTransition(
                    out LottieAnimatorState playback,
                    out _,
                    out bool fromGlobal),
                Is.True);
            Assert.That(fromGlobal, Is.True);
            Assert.That(playback.Name, Is.EqualTo("playback"));

            runtime.SetCurrentState(playback);
            runtime.SetBoolean("route", false);
            Assert.That(
                runtime.TrySelectDotLottieTransition(
                    out LottieAnimatorState global,
                    out _,
                    out fromGlobal),
                Is.True);
            Assert.That(fromGlobal, Is.False);
            Assert.That(global.Name, Is.EqualTo("global"));
            Assert.That(runtime.GlobalState.Name, Is.EqualTo("global"));
        }

        private LottieAnimatorController Import(string json)
        {
            LottieAsset motion = CreateMotion("one");
            var animations = new Dictionary<string, LottieAsset>(StringComparer.Ordinal)
            {
                ["one"] = motion
            };
            var source = new LottieContainerStateMachine(
                "runtime-machine",
                "Runtime Machine",
                "s/runtime-machine.json",
                Encoding.UTF8.GetBytes(json));
            LottieAnimatorController controller = DotLottieStateMachineImporter.Import(
                source,
                true,
                animations,
                Array.Empty<LottieContainerResource>());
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
            var motion = ScriptableObject.CreateInstance<LottieAsset>();
            motion.SetImportedData(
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
            created.Add(motion);
            return motion;
        }

        private static string State(string name, string transitions = "[]")
        {
            return "{\"name\":\"" + name +
                   "\",\"type\":\"PlaybackState\",\"animation\":\"one\",\"transitions\":" +
                   transitions + "}";
        }
    }
}
