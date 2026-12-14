#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BabyCheese.Lottie.Tests
{
    public sealed class DotLottieInteractionTests
    {
        [OneTimeTearDown]
        public void DeleteGeneratedGoldenFixture()
        {
            GoldenTestAsset.DeleteGeneratedFixture();
        }

        [UnityTest]
        public IEnumerator PointerRoutingCapturesCancelsAndSynthesizesExactlyOneClick()
        {
            LottieAsset motion = DotLottieEmbeddedPlaybackTests.CreateMotion("pointer-routing");
            LottieAnimatorState idle = DotLottieEmbeddedPlaybackTests.PlaybackState(
                "idle",
                motion,
                false,
                0,
                false,
                LottieAnimatorPlaybackMode.Forward,
                Array.Empty<LottieAnimatorAction>(),
                Array.Empty<LottieAnimatorAction>());
            var interactions = new[]
            {
                Interaction(LottieAnimatorInteractionType.PointerMove, "move"),
                Interaction(LottieAnimatorInteractionType.PointerEnter, "enter"),
                Interaction(LottieAnimatorInteractionType.PointerExit, "exit"),
                Interaction(LottieAnimatorInteractionType.PointerDown, "down"),
                Interaction(LottieAnimatorInteractionType.PointerUp, "up"),
                Interaction(LottieAnimatorInteractionType.Click, "click")
            };
            LottieAnimatorController controller = DotLottieEmbeddedPlaybackTests.Controller(
                "pointer-routing-machine",
                "idle",
                new[] { idle },
                Array.Empty<LottieAnimatorParameter>(),
                Array.Empty<LottieAnimatorTransition>(),
                interactions);
            LottieRenderer renderer = DotLottieEmbeddedPlaybackTests.CreateRenderer(
                controller,
                "pointer routing renderer",
                false);
            var events = new List<string>();
            try
            {
                renderer.StateMachineCustomEvent += events.Add;
                Assert.That(renderer.StartStateMachine(), Is.True);

                Assert.That(renderer.PostStateMachinePointer(
                    7, LottiePointerPhase.Move, new Vector2(16f, 16f), true), Is.True);
                Assert.That(renderer.PostStateMachinePointer(
                    7, LottiePointerPhase.Down, new Vector2(16f, 16f), true), Is.True);
                Assert.That(renderer.PostStateMachinePointer(
                    7, LottiePointerPhase.Move, new Vector2(40f, 40f), false), Is.True);
                Assert.That(renderer.PostStateMachinePointer(
                    7, LottiePointerPhase.Up, new Vector2(40f, 40f), false), Is.True);

                Assert.That(renderer.PostStateMachinePointer(
                    7, LottiePointerPhase.Move, new Vector2(16f, 16f), true), Is.True);
                Assert.That(renderer.PostStateMachinePointer(
                    7, LottiePointerPhase.Down, new Vector2(16f, 16f), true), Is.True);
                Assert.That(renderer.PostStateMachinePointer(
                    7, LottiePointerPhase.Up, new Vector2(16f, 16f), true), Is.True);
                Assert.That(renderer.PostStateMachinePointer(
                    7, LottiePointerPhase.Up, new Vector2(16f, 16f), true), Is.True);

                Assert.That(renderer.PostStateMachinePointer(
                    7, LottiePointerPhase.Down, new Vector2(16f, 16f), true), Is.True);
                Assert.That(renderer.PostStateMachinePointer(
                    7, LottiePointerPhase.Cancel, new Vector2(16f, 16f), false), Is.True);

                Assert.That(events, Is.EqualTo(new[]
                {
                    "move", "enter", "down", "move", "exit", "up",
                    "move", "enter", "down", "up", "click", "up", "down", "exit"
                }));
            }
            finally
            {
                DotLottieEmbeddedPlaybackTests.Destroy(renderer, controller, motion);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator OpenUrlRequiresCurrentTrustedDownOrClickAndPolicyIsReentrant()
        {
            LottieAsset motion = DotLottieEmbeddedPlaybackTests.CreateMotion("url-provenance");
            var openUrl = new LottieAnimatorAction(
                LottieAnimatorActionType.OpenUrl,
                string.Empty,
                false,
                null,
                DotLottieEmbeddedPlaybackTests.StringOperand("https://example.com/path"),
                "_blank");
            LottieAnimatorState idle = DotLottieEmbeddedPlaybackTests.PlaybackState(
                "idle",
                motion,
                false,
                0,
                false,
                LottieAnimatorPlaybackMode.Forward,
                new[] { openUrl },
                Array.Empty<LottieAnimatorAction>());
            var interactions = new[]
            {
                new LottieAnimatorInteraction(
                    LottieAnimatorInteractionType.PointerDown,
                    false,
                    string.Empty,
                    string.Empty,
                    new[] { openUrl })
            };
            LottieAnimatorController controller = DotLottieEmbeddedPlaybackTests.Controller(
                "url-provenance-machine",
                "idle",
                new[] { idle },
                Array.Empty<LottieAnimatorParameter>(),
                Array.Empty<LottieAnimatorTransition>(),
                interactions);
            LottieRenderer renderer = DotLottieEmbeddedPlaybackTests.CreateRenderer(
                controller,
                "url provenance renderer",
                false);
            var blocked = new List<LottieOpenUrlRequest>();
            var requested = new List<LottieOpenUrlRequest>();
            try
            {
                Assert.That(renderer.ConfigureOpenUrlPolicy(
                    true,
                    new[] { "https://example.com/*" },
                    out string failure), Is.True, failure);
                renderer.OpenUrlBlocked += blocked.Add;
                renderer.OpenUrlRequested += request =>
                {
                    requested.Add(request);
                    Assert.That(renderer.ConfigureOpenUrlPolicy(
                        true,
                        Array.Empty<string>(),
                        out string callbackFailure), Is.True, callbackFailure);
                };

                LogAssert.Expect(LogType.Error, new Regex("requires a trusted user interaction"));
                Assert.That(renderer.StartStateMachine(), Is.True);
                Assert.That(blocked.Count, Is.EqualTo(1));
                Assert.That(blocked[0].IsAllowed, Is.False);
                Assert.That(blocked[0].HadTrustedUserInteraction, Is.False);

                LogAssert.Expect(LogType.Error, new Regex("requires a trusted user interaction"));
                Assert.That(renderer.PostStateMachineEvent(
                    LottieAnimatorInteractionType.PointerDown,
                    Vector2.zero), Is.True);
                Assert.That(blocked.Count, Is.EqualTo(2));
                Assert.That(requested, Is.Empty);

                Assert.That(renderer.PostTrustedStateMachinePointer(
                    11,
                    LottiePointerPhase.Down,
                    new Vector2(16f, 16f),
                    true), Is.True);
                Assert.That(requested.Count, Is.EqualTo(1));
                Assert.That(requested[0].IsAllowed, Is.True);
                Assert.That(requested[0].HadTrustedUserInteraction, Is.True);
                Assert.That(requested[0].Target, Is.EqualTo("_blank"));
                Assert.That(requested[0].Url, Is.EqualTo("https://example.com/path"));

                Assert.That(renderer.PostTrustedStateMachinePointer(
                    11,
                    LottiePointerPhase.Cancel,
                    new Vector2(16f, 16f),
                    false), Is.True);
                LogAssert.Expect(LogType.Error, new Regex("allowlist is empty"));
                Assert.That(renderer.PostTrustedStateMachinePointer(
                    11,
                    LottiePointerPhase.Down,
                    new Vector2(16f, 16f),
                    true), Is.True);
                Assert.That(requested.Count, Is.EqualTo(1));
                Assert.That(blocked.Count, Is.EqualTo(3));
                Assert.That(blocked[2].HadTrustedUserInteraction, Is.True);
            }
            finally
            {
                DotLottieEmbeddedPlaybackTests.Destroy(renderer, controller, motion);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator OpenUrlProvenanceMatrixBlocksEveryNonPointerSource()
        {
            LottieAsset motion = DotLottieEmbeddedPlaybackTests.CreateMotion("url-source-matrix");
            LottieAnimatorAction entryUrl = OpenUrlAction("entry");
            LottieAnimatorAction exitUrl = OpenUrlAction("exit");
            LottieAnimatorState idle = DotLottieEmbeddedPlaybackTests.PlaybackState(
                "idle",
                motion,
                false,
                0,
                false,
                LottieAnimatorPlaybackMode.Forward,
                new[] { entryUrl },
                new[] { exitUrl });
            LottieAnimatorState complete = DotLottieEmbeddedPlaybackTests.PlaybackState(
                "complete",
                motion,
                false,
                0,
                true,
                LottieAnimatorPlaybackMode.Forward,
                Array.Empty<LottieAnimatorAction>(),
                Array.Empty<LottieAnimatorAction>());
            LottieAnimatorState loop = DotLottieEmbeddedPlaybackTests.PlaybackState(
                "loop",
                motion,
                true,
                0,
                true,
                LottieAnimatorPlaybackMode.Forward,
                Array.Empty<LottieAnimatorAction>(),
                Array.Empty<LottieAnimatorAction>());
            var go = new LottieAnimatorParameter(
                "go",
                "go",
                LottieAnimatorParameterType.Event);
            var transition = new LottieAnimatorTransition("go", "idle", "complete");
            transition.SetDotLottieV2Data(
                LottieAnimatorTransitionKind.Immediate,
                0d,
                Array.Empty<double>(),
                new[]
                {
                    new LottieAnimatorCondition(
                        LottieAnimatorGuardKind.Event,
                        "go",
                        LottieAnimatorComparison.Equal,
                        null)
                });
            var interactions = new[]
            {
                new LottieAnimatorInteraction(
                    LottieAnimatorInteractionType.OnComplete,
                    false,
                    string.Empty,
                    "complete",
                    new[] { OpenUrlAction("complete") }),
                new LottieAnimatorInteraction(
                    LottieAnimatorInteractionType.OnLoopComplete,
                    false,
                    string.Empty,
                    "loop",
                    new[] { OpenUrlAction("loop") }),
                new LottieAnimatorInteraction(
                    LottieAnimatorInteractionType.PointerDown,
                    false,
                    string.Empty,
                    string.Empty,
                    new[] { OpenUrlAction("down") }),
                new LottieAnimatorInteraction(
                    LottieAnimatorInteractionType.Click,
                    false,
                    string.Empty,
                    string.Empty,
                    new[] { OpenUrlAction("click") })
            };
            LottieAnimatorController controller = DotLottieEmbeddedPlaybackTests.Controller(
                "url-source-matrix-machine",
                "idle",
                new[] { idle, complete, loop },
                new[] { go },
                new[] { transition },
                interactions);
            LottieRenderer renderer = DotLottieEmbeddedPlaybackTests.CreateRenderer(
                controller,
                "url source matrix renderer",
                false);
            var blocked = new List<LottieOpenUrlRequest>();
            var requested = new List<LottieOpenUrlRequest>();
            try
            {
                Assert.That(renderer.ConfigureOpenUrlPolicy(
                    true,
                    new[] { "https://example.com/*" },
                    out string failure), Is.True, failure);
                renderer.OpenUrlBlocked += blocked.Add;
                renderer.OpenUrlRequested += requested.Add;

                ExpectBlockedOpenUrlLog();
                Assert.That(renderer.StartStateMachine(), Is.True);
                ExpectBlockedOpenUrlLog();
                Assert.That(renderer.FireEvent("go"), Is.True);
                ExpectBlockedOpenUrlLog();
                renderer.Advance(motion.DurationSeconds + 0.1f);
                Assert.That(renderer.OverrideState("loop"), Is.True);
                ExpectBlockedOpenUrlLog();
                renderer.Advance(motion.DurationSeconds + 0.1f);
                ExpectBlockedOpenUrlLog();
                Assert.That(renderer.PostStateMachineEvent(
                    LottieAnimatorInteractionType.PointerDown,
                    new Vector2(16f, 16f)), Is.True);

                Assert.That(renderer.PostTrustedStateMachinePointer(
                    31,
                    LottiePointerPhase.Down,
                    new Vector2(16f, 16f),
                    true), Is.True);
                Assert.That(renderer.PostTrustedStateMachinePointer(
                    31,
                    LottiePointerPhase.Up,
                    new Vector2(16f, 16f),
                    true), Is.True);

                Assert.That(blocked.Count, Is.EqualTo(5));
                Assert.That(blocked.ConvertAll(value => value.Url), Is.EqualTo(new[]
                {
                    "https://example.com/entry",
                    "https://example.com/exit",
                    "https://example.com/complete",
                    "https://example.com/loop",
                    "https://example.com/down"
                }));
                for (var index = 0; index < blocked.Count; index++)
                    Assert.That(blocked[index].HadTrustedUserInteraction, Is.False);
                Assert.That(requested.ConvertAll(value => value.Url), Is.EqualTo(new[]
                {
                    "https://example.com/down",
                    "https://example.com/click"
                }));
                for (var index = 0; index < requested.Count; index++)
                    Assert.That(requested[index].HadTrustedUserInteraction, Is.True);
            }
            finally
            {
                DotLottieEmbeddedPlaybackTests.Destroy(renderer, controller, motion);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator PublicReleaseCannotUpgradeATrustedDownIntoATrustedClick()
        {
            LottieAsset motion = DotLottieEmbeddedPlaybackTests.CreateMotion("mixed-trust-click");
            var openUrl = new LottieAnimatorAction(
                LottieAnimatorActionType.OpenUrl,
                string.Empty,
                false,
                null,
                DotLottieEmbeddedPlaybackTests.StringOperand("https://example.com/click"),
                "_blank");
            LottieAnimatorState idle = DotLottieEmbeddedPlaybackTests.PlaybackState(
                "idle",
                motion,
                false,
                0,
                false,
                LottieAnimatorPlaybackMode.Forward,
                Array.Empty<LottieAnimatorAction>(),
                Array.Empty<LottieAnimatorAction>());
            var interactions = new[]
            {
                new LottieAnimatorInteraction(
                    LottieAnimatorInteractionType.Click,
                    false,
                    string.Empty,
                    string.Empty,
                    new[] { openUrl })
            };
            LottieAnimatorController controller = DotLottieEmbeddedPlaybackTests.Controller(
                "mixed-trust-click-machine",
                "idle",
                new[] { idle },
                Array.Empty<LottieAnimatorParameter>(),
                Array.Empty<LottieAnimatorTransition>(),
                interactions);
            LottieRenderer renderer = DotLottieEmbeddedPlaybackTests.CreateRenderer(
                controller,
                "mixed trust click renderer",
                false);
            var blocked = new List<LottieOpenUrlRequest>();
            var requested = new List<LottieOpenUrlRequest>();
            try
            {
                Assert.That(renderer.ConfigureOpenUrlPolicy(
                    true,
                    new[] { "https://example.com/*" },
                    out string failure), Is.True, failure);
                renderer.OpenUrlBlocked += blocked.Add;
                renderer.OpenUrlRequested += requested.Add;
                Assert.That(renderer.StartStateMachine(), Is.True);

                Assert.That(renderer.PostTrustedStateMachinePointer(
                    41,
                    LottiePointerPhase.Down,
                    new Vector2(16f, 16f),
                    true), Is.True);
                LogAssert.Expect(LogType.Error, new Regex("requires a trusted user interaction"));
                Assert.That(renderer.PostStateMachinePointer(
                    41,
                    LottiePointerPhase.Up,
                    new Vector2(16f, 16f),
                    true), Is.True);
                Assert.That(requested, Is.Empty);
                Assert.That(blocked.Count, Is.EqualTo(1));
                Assert.That(blocked[0].HadTrustedUserInteraction, Is.False);

                Assert.That(renderer.PostTrustedStateMachinePointer(
                    41,
                    LottiePointerPhase.Down,
                    new Vector2(16f, 16f),
                    true), Is.True);
                Assert.That(renderer.PostTrustedStateMachinePointer(
                    41,
                    LottiePointerPhase.Up,
                    new Vector2(16f, 16f),
                    true), Is.True);
                Assert.That(requested.Count, Is.EqualTo(1));
                Assert.That(requested[0].HadTrustedUserInteraction, Is.True);
            }
            finally
            {
                DotLottieEmbeddedPlaybackTests.Destroy(renderer, controller, motion);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator PointerFinalExecutesPreselectedActionsThenDropsStaleCapture()
        {
            LottieAsset motion = DotLottieEmbeddedPlaybackTests.CreateMotion("pointer-final");
            var finish = new LottieAnimatorParameter(
                "finish",
                "finish",
                LottieAnimatorParameterType.Boolean);
            finish.SetDefault(false);
            LottieAnimatorState idle = DotLottieEmbeddedPlaybackTests.PlaybackState(
                "idle",
                motion,
                false,
                0,
                false,
                LottieAnimatorPlaybackMode.Forward,
                Array.Empty<LottieAnimatorAction>(),
                Array.Empty<LottieAnimatorAction>());
            LottieAnimatorState done = FinalPlaybackState("done", motion);
            var condition = new LottieAnimatorCondition(
                LottieAnimatorGuardKind.Boolean,
                "finish",
                LottieAnimatorComparison.Equal,
                new LottieAnimatorOperand(
                    LottieAnimatorOperandKind.BooleanLiteral,
                    0d,
                    string.Empty,
                    true,
                    string.Empty));
            var transition = new LottieAnimatorTransition("finish", "idle", "done");
            transition.SetDotLottieV2Data(
                LottieAnimatorTransitionKind.Immediate,
                0d,
                Array.Empty<double>(),
                new[] { condition });
            var setFinish = new LottieAnimatorAction(
                LottieAnimatorActionType.SetBoolean,
                "finish",
                true,
                new LottieAnimatorOperand(
                    LottieAnimatorOperandKind.BooleanLiteral,
                    0d,
                    string.Empty,
                    true,
                    string.Empty),
                null,
                string.Empty);
            var interactions = new[]
            {
                new LottieAnimatorInteraction(
                    LottieAnimatorInteractionType.PointerDown,
                    false,
                    string.Empty,
                    string.Empty,
                    new[] { setFinish }),
                Interaction(LottieAnimatorInteractionType.PointerDown, "after-final"),
                Interaction(LottieAnimatorInteractionType.Click, "stale-click")
            };
            LottieAnimatorController controller = DotLottieEmbeddedPlaybackTests.Controller(
                "pointer-final-machine",
                "idle",
                new[] { idle, done },
                new[] { finish },
                new[] { transition },
                interactions);
            LottieRenderer renderer = DotLottieEmbeddedPlaybackTests.CreateRenderer(
                controller,
                "pointer final renderer",
                false);
            var events = new List<string>();
            try
            {
                renderer.StateMachineCustomEvent += events.Add;
                Assert.That(renderer.StartStateMachine(), Is.True);
                bool downResult = true;
                Assert.DoesNotThrow(() => downResult = renderer.PostStateMachinePointer(
                    51,
                    LottiePointerPhase.Down,
                    new Vector2(16f, 16f),
                    true));
                Assert.That(downResult, Is.False);
                Assert.That(renderer.StateMachineStatus, Is.EqualTo(LottieStateMachineStatus.Stopped));

                bool upResult = true;
                Assert.DoesNotThrow(() => upResult = renderer.PostStateMachinePointer(
                    51,
                    LottiePointerPhase.Up,
                    new Vector2(16f, 16f),
                    true));
                Assert.That(upResult, Is.False);
                Assert.That(events, Is.EqualTo(new[] { "after-final" }));
            }
            finally
            {
                DotLottieEmbeddedPlaybackTests.Destroy(renderer, controller, motion);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator SemanticEventsAfterStopOrFinalDoNotRunInteractionActions()
        {
            LottieAsset motion = DotLottieEmbeddedPlaybackTests.CreateMotion("semantic-ingress");
            var flag = new LottieAnimatorParameter(
                "flag", "flag", LottieAnimatorParameterType.Boolean);
            flag.SetDefault(false);
            LottieAnimatorState idle = DotLottieEmbeddedPlaybackTests.PlaybackState(
                "idle", motion, false, 0, false, LottieAnimatorPlaybackMode.Forward,
                Array.Empty<LottieAnimatorAction>(), Array.Empty<LottieAnimatorAction>());
            LottieAnimatorState final = FinalPlaybackState("final", motion);
            var setFlag = new LottieAnimatorAction(
                LottieAnimatorActionType.SetBoolean,
                "flag",
                true,
                new LottieAnimatorOperand(
                    LottieAnimatorOperandKind.BooleanLiteral,
                    0d,
                    string.Empty,
                    true,
                    string.Empty),
                null,
                string.Empty);
            LottieAnimatorController controller = DotLottieEmbeddedPlaybackTests.Controller(
                "semantic-ingress-machine",
                "idle",
                new[] { idle, final },
                new[] { flag },
                Array.Empty<LottieAnimatorTransition>(),
                new[]
                {
                    new LottieAnimatorInteraction(
                        LottieAnimatorInteractionType.PointerDown,
                        false,
                        string.Empty,
                        string.Empty,
                        new[]
                        {
                            setFlag,
                            DotLottieEmbeddedPlaybackTests.CustomEventAction("unexpected"),
                            OpenUrlAction("unexpected")
                        })
                });
            LottieRenderer renderer = DotLottieEmbeddedPlaybackTests.CreateRenderer(
                controller,
                "semantic ingress renderer",
                false);
            var customEvents = new List<string>();
            var requests = new List<LottieOpenUrlRequest>();
            try
            {
                Assert.That(renderer.ConfigureOpenUrlPolicy(
                    false,
                    new[] { "https://example.com/*" },
                    out string failure), Is.True, failure);
                renderer.StateMachineCustomEvent += customEvents.Add;
                renderer.OpenUrlRequested += requests.Add;
                Assert.That(renderer.StartStateMachine(), Is.True);
                renderer.StopStateMachine();
                Assert.That(renderer.PostStateMachineEvent(
                    LottieAnimatorInteractionType.PointerDown, Vector2.zero), Is.False);

                Assert.That(renderer.StartStateMachine(), Is.True);
                Assert.That(renderer.OverrideState("final"), Is.True);
                Assert.That(renderer.StateMachineStatus, Is.EqualTo(LottieStateMachineStatus.Stopped));
                Assert.That(renderer.PostStateMachineEvent(
                    LottieAnimatorInteractionType.PointerDown, Vector2.zero), Is.False);
                Assert.That(renderer.TryGetBooleanInput("flag", out bool value), Is.True);
                Assert.That(value, Is.False);
                Assert.That(customEvents, Is.Empty);
                Assert.That(requests, Is.Empty);
            }
            finally
            {
                DotLottieEmbeddedPlaybackTests.Destroy(renderer, controller, motion);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator ControllerRevisionInvalidatesCapturedPointerSnapshots()
        {
            LottieAsset motion = DotLottieEmbeddedPlaybackTests.CreateMotion("pointer-revision");
            LottieAnimatorState idle = DotLottieEmbeddedPlaybackTests.PlaybackState(
                "idle",
                motion,
                false,
                0,
                false,
                LottieAnimatorPlaybackMode.Forward,
                Array.Empty<LottieAnimatorAction>(),
                Array.Empty<LottieAnimatorAction>());
            LottieAnimatorController controller = DotLottieEmbeddedPlaybackTests.Controller(
                "pointer-revision-machine",
                "idle",
                new[] { idle },
                Array.Empty<LottieAnimatorParameter>(),
                Array.Empty<LottieAnimatorTransition>(),
                new[] { Interaction(LottieAnimatorInteractionType.Click, "old-click") });
            LottieRenderer renderer = DotLottieEmbeddedPlaybackTests.CreateRenderer(
                controller,
                "pointer revision renderer",
                false);
            var events = new List<string>();
            try
            {
                renderer.StateMachineCustomEvent += events.Add;
                Assert.That(renderer.StartStateMachine(), Is.True);
                Assert.That(renderer.PostStateMachinePointer(
                    61,
                    LottiePointerPhase.Down,
                    new Vector2(16f, 16f),
                    true), Is.True);

                controller.SetDotLottieV2ImportedData(
                    "pointer-revision-machine",
                    "pointer-revision-machine",
                    true,
                    "s/pointer-revision-machine.json",
                    "revised-hash",
                    new byte[] { 2 },
                    string.Empty,
                    new[] { idle },
                    Array.Empty<LottieAnimatorParameter>(),
                    Array.Empty<LottieAnimatorTransition>(),
                    new[] { Interaction(LottieAnimatorInteractionType.Click, "new-click") },
                    "idle");

                Assert.That(renderer.PostStateMachinePointer(
                    61,
                    LottiePointerPhase.Up,
                    new Vector2(16f, 16f),
                    true), Is.True);
                Assert.That(events, Is.Empty);
                Assert.That(renderer.StateMachineStatus,
                    Is.EqualTo(LottieStateMachineStatus.Running));
            }
            finally
            {
                DotLottieEmbeddedPlaybackTests.Destroy(renderer, controller, motion);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator BackgroundUsesRgbaAndChangesOnlyWhenTweenCompletesThenRestores()
        {
            LottieAsset motion = DotLottieEmbeddedPlaybackTests.CreateMotion("background");
            LottieAsset replacementMotion =
                DotLottieEmbeddedPlaybackTests.CreateMotion("background-replacement");
            LottieAnimatorParameter go = NumericInput("go", 0d);
            LottieAnimatorState idle = DotLottieEmbeddedPlaybackTests.PlaybackState(
                "idle",
                motion,
                false,
                0,
                false,
                LottieAnimatorPlaybackMode.Forward,
                Array.Empty<LottieAnimatorAction>(),
                Array.Empty<LottieAnimatorAction>());
            LottieAnimatorState colored = DotLottieEmbeddedPlaybackTests.PlaybackState(
                "colored",
                motion,
                false,
                0,
                false,
                LottieAnimatorPlaybackMode.Forward,
                Array.Empty<LottieAnimatorAction>(),
                Array.Empty<LottieAnimatorAction>(),
                string.Empty,
                true,
                0x11223344u);
            LottieAnimatorTransition transition =
                DotLottieEmbeddedPlaybackTests.NumericTransition(
                    "idle",
                    "colored",
                    "go",
                    LottieAnimatorComparison.GreaterThan,
                    0d,
                    true);
            LottieAnimatorController controller = DotLottieEmbeddedPlaybackTests.Controller(
                "background-machine",
                "idle",
                new[] { idle, colored },
                new[] { go },
                new[] { transition });
            LottieRenderer renderer = DotLottieEmbeddedPlaybackTests.CreateRenderer(
                controller,
                "background renderer",
                false);
            Color componentDefault = new Color(0.8f, 0.3f, 0.6f, 0.5f);
            try
            {
                renderer.BackgroundColor = componentDefault;
                Assert.That(renderer.StartStateMachine(), Is.True);
                AssertColor(renderer.EffectiveBackgroundColor, componentDefault);

                Assert.That(renderer.SetNumericInput("go", 1d), Is.True);
                Assert.That(renderer.StateMachineStatus, Is.EqualTo(LottieStateMachineStatus.Tweening));
                AssertColor(renderer.EffectiveBackgroundColor, componentDefault);
                renderer.Advance(0.5f);
                AssertColor(renderer.EffectiveBackgroundColor, componentDefault);
                renderer.Advance(0.5f);
                Assert.That(renderer.StateMachineStatus, Is.EqualTo(LottieStateMachineStatus.Running));
                AssertColor(
                    renderer.EffectiveBackgroundColor,
                    new Color32(0x11, 0x22, 0x33, 0x44));

                MeshRenderer[] renderers = renderer.GetComponentsInChildren<MeshRenderer>(true);
                Assert.That(renderers.Length, Is.EqualTo(2));
                MeshRenderer background = renderers[0] == renderer.MeshRenderer
                    ? renderers[1]
                    : renderers[0];
                Assert.That(background.enabled, Is.True);
                Assert.That(background.sortingOrder, Is.EqualTo(renderer.SortingOrder - 1));
                Color32[] colors = background.GetComponent<MeshFilter>().sharedMesh.colors32;
                Assert.That(colors.Length, Is.EqualTo(4));
                Assert.That(colors[0], Is.EqualTo(new Color32(0x11, 0x22, 0x33, 0x44)));

                renderer.StopStateMachine();
                AssertColor(renderer.EffectiveBackgroundColor, componentDefault);
                renderer.gameObject.SetActive(false);
                AssertColor(renderer.EffectiveBackgroundColor, componentDefault);
                renderer.gameObject.SetActive(true);
                AssertColor(renderer.EffectiveBackgroundColor, componentDefault);

                Assert.That(renderer.StartStateMachine(), Is.True);
                Assert.That(renderer.SetNumericInput("go", 1d), Is.True);
                renderer.Advance(1f);
                AssertColor(
                    renderer.EffectiveBackgroundColor,
                    new Color32(0x11, 0x22, 0x33, 0x44));
                renderer.Controller = null;
                AssertColor(renderer.EffectiveBackgroundColor, componentDefault);
                renderer.Asset = replacementMotion;
                AssertColor(renderer.EffectiveBackgroundColor, componentDefault);

                renderer.BackgroundColor = Color.clear;
                Assert.That(renderer.EffectiveBackgroundColor.a, Is.Zero);
                MeshRenderer[] transparentRenderers =
                    renderer.GetComponentsInChildren<MeshRenderer>(true);
                for (var index = 0; index < transparentRenderers.Length; index++)
                {
                    if (transparentRenderers[index] != renderer.MeshRenderer)
                        Assert.That(transparentRenderers[index].enabled, Is.False);
                }
            }
            finally
            {
                DotLottieEmbeddedPlaybackTests.Destroy(
                    renderer,
                    controller,
                    motion,
                    replacementMotion);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator WarmedPointerRoutingAllocatesZeroManagedBytes()
        {
            LottieAsset motion = DotLottieEmbeddedPlaybackTests.CreateMotion("pointer-allocation");
            LottieAnimatorState idle = DotLottieEmbeddedPlaybackTests.PlaybackState(
                "idle",
                motion,
                false,
                0,
                false,
                LottieAnimatorPlaybackMode.Forward,
                Array.Empty<LottieAnimatorAction>(),
                Array.Empty<LottieAnimatorAction>());
            var interactions = new[]
            {
                new LottieAnimatorInteraction(
                    LottieAnimatorInteractionType.PointerMove,
                    false,
                    string.Empty,
                    string.Empty,
                    Array.Empty<LottieAnimatorAction>())
            };
            LottieAnimatorController controller = DotLottieEmbeddedPlaybackTests.Controller(
                "pointer-allocation-machine",
                "idle",
                new[] { idle },
                Array.Empty<LottieAnimatorParameter>(),
                Array.Empty<LottieAnimatorTransition>(),
                interactions);
            LottieRenderer renderer = DotLottieEmbeddedPlaybackTests.CreateRenderer(
                controller,
                "pointer allocation renderer",
                false);
            try
            {
                Assert.That(renderer.StartStateMachine(), Is.True);
                var point = new Vector2(16f, 16f);
                for (var index = 0; index < 32; index++)
                {
                    Assert.That(renderer.PostStateMachinePointer(
                        3,
                        LottiePointerPhase.Move,
                        point,
                        true), Is.True);
                    Assert.That(renderer.PostStateMachinePointer(
                        1000 + index,
                        LottiePointerPhase.Down,
                        point,
                        false), Is.True);
                    Assert.That(renderer.PostStateMachinePointer(
                        1000 + index,
                        LottiePointerPhase.Up,
                        point,
                        false), Is.True);
                }

                long before = GC.GetAllocatedBytesForCurrentThread();
                for (var index = 0; index < 2048; index++)
                {
                    renderer.PostStateMachinePointer(3, LottiePointerPhase.Move, point, true);
                    renderer.PostStateMachinePointer(
                        2000 + index,
                        LottiePointerPhase.Down,
                        point,
                        false);
                    renderer.PostStateMachinePointer(
                        2000 + index,
                        LottiePointerPhase.Up,
                        point,
                        false);
                }
                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

                LottieGcAccounting.AssertZeroAllocations(
                    allocated,
                    "Warmed state-machine pointer routing allocated managed memory.");
            }
            finally
            {
                DotLottieEmbeddedPlaybackTests.Destroy(renderer, controller, motion);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator RayProjectionHandlesRotationNonUniformAndMirroredScale()
        {
            LottieAsset motion = DotLottieEmbeddedPlaybackTests.CreateMotion("ray-projection");
            var gameObject = new GameObject("ray projection renderer");
            LottieRenderer renderer = null;
            try
            {
                renderer = gameObject.AddComponent<LottieRenderer>();
                renderer.BackendPreference = LottieBackendPreference.Managed;
                renderer.Asset = motion;
                renderer.transform.SetPositionAndRotation(
                    new Vector3(3f, -2f, 5f),
                    Quaternion.Euler(17f, 31f, -23f));
                renderer.transform.localScale = new Vector3(-2f, 3f, 0.5f);
                var expected = new Vector2(7.25f, 24.5f);
                Vector3 localPoint = new Vector3(
                    (expected.x - motion.Width * 0.5f) / 100f,
                    (motion.Height * 0.5f - expected.y) / 100f,
                    0f);
                Vector3 worldOrigin = renderer.transform.TransformPoint(
                    localPoint + new Vector3(0f, 0f, -2f));
                Vector3 worldDirection = renderer.transform.TransformVector(Vector3.forward);

                Assert.That(renderer.TryProjectPointerRay(
                    new Ray(worldOrigin, worldDirection),
                    out Vector2 actual), Is.True);
                Assert.That(actual.x, Is.EqualTo(expected.x).Within(0.0001f));
                Assert.That(actual.y, Is.EqualTo(expected.y).Within(0.0001f));
            }
            finally
            {
                if (renderer != null)
                    Object.Destroy(renderer.gameObject);
                Object.Destroy(motion);
            }
            yield return null;
        }

        private static LottieAnimatorInteraction Interaction(
            LottieAnimatorInteractionType type,
            string customEvent)
        {
            return new LottieAnimatorInteraction(
                type,
                false,
                string.Empty,
                string.Empty,
                new[] { DotLottieEmbeddedPlaybackTests.CustomEventAction(customEvent) });
        }

        private static LottieAnimatorAction OpenUrlAction(string path)
        {
            return new LottieAnimatorAction(
                LottieAnimatorActionType.OpenUrl,
                string.Empty,
                false,
                null,
                DotLottieEmbeddedPlaybackTests.StringOperand(
                    "https://example.com/" + path),
                "_blank");
        }

        private static void ExpectBlockedOpenUrlLog()
        {
            LogAssert.Expect(LogType.Error, new Regex("requires a trusted user interaction"));
        }

        private static LottieAnimatorParameter NumericInput(string name, double value)
        {
            var input = new LottieAnimatorParameter(
                name,
                name,
                LottieAnimatorParameterType.Numeric);
            input.SetDotLottieDefault(value);
            return input;
        }

        private static LottieAnimatorState FinalPlaybackState(
            string name,
            LottieAsset motion)
        {
            var state = new LottieAnimatorState(name, name, motion, Vector2.zero);
            state.SetDotLottieV2Data(
                LottieAnimatorStateKind.Playback,
                motion.AnimationId,
                motion,
                true,
                false,
                false,
                0,
                true,
                false,
                true,
                true,
                true,
                LottieAnimatorPlaybackMode.Forward,
                true,
                1d,
                false,
                string.Empty,
                false,
                0u,
                Array.Empty<LottieAnimatorAction>(),
                Array.Empty<LottieAnimatorAction>());
            return state;
        }

        private static void AssertColor(Color actual, Color expected)
        {
            Assert.That(actual.r, Is.EqualTo(expected.r).Within(1f / 255f));
            Assert.That(actual.g, Is.EqualTo(expected.g).Within(1f / 255f));
            Assert.That(actual.b, Is.EqualTo(expected.b).Within(1f / 255f));
            Assert.That(actual.a, Is.EqualTo(expected.a).Within(1f / 255f));
        }
    }
}
#endif
